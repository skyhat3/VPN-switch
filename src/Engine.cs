using System;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Collections.Generic;
using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32.SafeHandles;

namespace SwitchDesk {
    static class Child {
        internal static ProcessStartInfo Info(string exe,string args,string dir) {
            var si=new ProcessStartInfo(exe,args){
                UseShellExecute=false,CreateNoWindow=true,WorkingDirectory=dir,RedirectStandardInput=true,
                RedirectStandardOutput=true,RedirectStandardError=true,
                StandardErrorEncoding=Encoding.UTF8,StandardOutputEncoding=Encoding.UTF8
            };
            foreach(string k in si.EnvironmentVariables.Keys.Cast<string>().ToArray()) {
                if(k.StartsWith("CLASH_",StringComparison.OrdinalIgnoreCase) || k.StartsWith("MIHOMO_",StringComparison.OrdinalIgnoreCase)
                    || new[]{"HTTP_PROXY","HTTPS_PROXY","ALL_PROXY","NO_PROXY"}.Contains(k,StringComparer.OrdinalIgnoreCase))
                    si.EnvironmentVariables.Remove(k);
            }
            return si;
        }
        internal static void Write(Process p,string text) {
            byte[] bytes=new UTF8Encoding(false).GetBytes(text);
            try {
                var stream=p.StandardInput.BaseStream;
                stream.Write(bytes,0,bytes.Length);stream.Flush();stream.Close();
            } finally {Array.Clear(bytes,0,bytes.Length);}
        }
        internal static void Kill(Process p) {
            if (p==null) return;
            try { if(!p.HasExited){p.Kill();p.WaitForExit(2000);} } catch {}
        }
    }

    // A job handle owned by this process closes all its child cores even after a crash.
    internal sealed class Job : IDisposable {
        [DllImport("kernel32.dll", CharSet=CharSet.Unicode, SetLastError=true)]
        static extern IntPtr CreateJobObject(IntPtr sa,string name);
        [DllImport("kernel32.dll", SetLastError=true)]
        static extern bool SetInformationJobObject(IntPtr h,int kind,IntPtr data,uint length);
        [DllImport("kernel32.dll", SetLastError=true)]
        static extern bool AssignProcessToJobObject(IntPtr job,IntPtr child);
        [DllImport("kernel32.dll")]static extern bool CloseHandle(IntPtr h);
        private IntPtr handle;
        internal Job(Process p) {
            handle=CreateJobObject(IntPtr.Zero,null);
            // Windows x64 JOBOBJECT_EXTENDED_LIMIT_INFORMATION; LimitFlags at offset 16.
            IntPtr buf=Marshal.AllocHGlobal(144);
            try {
                Marshal.Copy(new byte[144],0,buf,144);
                Marshal.WriteInt32(buf,16,0x2000);
                if (handle==IntPtr.Zero || !SetInformationJobObject(handle,9,buf,144) || !AssignProcessToJobObject(handle,p.Handle)) {
                    Dispose(); throw new Exception("无法绑定独立内核的生命周期，已取消启动。");
                }
            } finally {Marshal.FreeHGlobal(buf);}
        }
        public void Dispose(){if(handle!=IntPtr.Zero){CloseHandle(handle);handle=IntPtr.Zero;}}
    }

    internal sealed class Engine : IDisposable {
        readonly string Exe;
        readonly string dir,pipe;
        readonly string secret=Guid.NewGuid().ToString("N")+Guid.NewGuid().ToString("N");
        Process core;
        Job job;
        public bool Alive {get{try{return core!=null && !core.HasExited;} catch{return false;}}}
        public int Port {get;private set;}
        internal Engine(string dir,string corePath=null) {
            Exe=CoreFinder.Resolve(corePath);
            this.dir=Path.GetFullPath(dir); Directory.CreateDirectory(this.dir);
            pipe="vpn-switch-"+Guid.NewGuid().ToString("N");
        }
        internal string Pack(Config cfg,object[] nodes) {
            var payload=new Dictionary<string,object>{
                {"mixed-port",cfg.Port},{"allow-lan",false},{"bind-address","127.0.0.1"},
                {"mode","rule"},{"log-level","silent"},{"ipv6",true},{"unified-delay",false},
                {"find-process-mode","always"},{"geo-auto-update",false},
                {"external-controller",""},{"external-controller-pipe",@"\\.\pipe\"+pipe},{"secret",secret},
                {"profile",new Dictionary<string,object>{{"store-selected",false},{"store-fake-ip",false}}},
                {"tun",new {enable=false}},{"dns",new {enable=false}},
                {"proxies",nodes},{"rules",Policy.Rules(cfg)}
            };
            return Json.Encode(payload);
        }
        internal string Prepare(Config cfg,Catalog catalog) {
            var required=Policy.Required(cfg);
            var endpoints=cfg.Sources.Where(x=>x.LocalPort && required.Contains(x.Id)).ToArray();
            if(endpoints.Length>0) {
                var listeners=System.Net.NetworkInformation.IPGlobalProperties.GetIPGlobalProperties().GetActiveTcpListeners();
                foreach(var s in endpoints)
                    if(!listeners.Any(ep=>ep.Port==s.Port && (ep.Address.Equals(IPAddress.Any) || ep.Address.Equals(IPAddress.Loopback) || ep.Address.Equals(IPAddress.IPv6Any))))
                        throw new Exception("「"+s.Title+"」的本机端口 "+s.Port+" 未监听。请先启动对应客户端或检查端口。");
            }
            var nodes=catalog.ReadSelected(cfg,required);
            var payload=Pack(cfg,nodes);
            Check(payload);
            return payload;
        }
        Process Spawn(bool check) {
            if(!File.Exists(Exe))throw new Exception("未找到 Mihomo。请到「线路管理」选择受信任的 mihomo.exe 或 verge-mihomo.exe。");
            var si=Child.Info(Exe,"-d \""+dir+"\" -f -"+(check?" -t":""),dir);
            var p=new Process{StartInfo=si};
            p.ErrorDataReceived+=(s,e)=>{}; p.OutputDataReceived+=(s,e)=>{};
            p.Start();p.BeginErrorReadLine();p.BeginOutputReadLine();return p;
        }
        internal void Check(string payload) {
            using(var p=Spawn(true)) {
                try {
                    Child.Write(p,payload);
                    if(!p.WaitForExit(8000) || p.ExitCode!=0)
                        throw new Exception("独立内核校验未通过，请重读订阅或更换节点。系统代理未切换。");
                } finally {Child.Kill(p);}
            }
        }
        internal static int FreePort() {
            // Windows can hand out many consecutive ephemeral TCP ports from a
            // range reserved for UDP (for example by Hyper-V). Probe both
            // protocols at dispersed, unprivileged ports, then recheck on Start.
            var pick=new Random(Guid.NewGuid().GetHashCode());
            for(int i=0;i<32;i++){
                int port=pick.Next(18000,49000);
                try{CheckPort(port);return port;}catch(Exception ex){if(!(ex.InnerException is SocketException))throw;}
            }
            throw new Exception("没有找到同时可用的本地 TCP 与 UDP 端口。");
        }
        internal static void CheckPort(int port) {
            try {
                using (var t=new Socket(AddressFamily.InterNetwork,SocketType.Stream,ProtocolType.Tcp))
                using (var u=new Socket(AddressFamily.InterNetwork,SocketType.Dgram,ProtocolType.Udp)) {
                    t.ExclusiveAddressUse=true; u.ExclusiveAddressUse=true;
                    var ep=new IPEndPoint(IPAddress.Loopback,port);
                    t.Bind(ep); u.Bind(ep);
                }
            } catch(SocketException ex) {throw new Exception("本地端口 "+port+" 已占用或被系统保留，请换一个端口。",ex);}
        }
        [DllImport("iphlpapi.dll")]
        static extern uint GetExtendedTcpTable(IntPtr table,ref int length,bool ordered,int family,int type,uint zero);
        internal bool OwnsPort() {
            if(!Alive)return false;
            int len=0;GetExtendedTcpTable(IntPtr.Zero,ref len,false,2,3,0);
            if(len<4 || len>8000000)return false;
            var ptr=Marshal.AllocHGlobal(len+24576);len+=24576;
            try {
                if(GetExtendedTcpTable(ptr,ref len,false,2,3,0)!=0)return false;
                int n=Marshal.ReadInt32(ptr);
                for(int i=0;i<n;i++) {
                    int offset=4+i*24;
                    int port=IPAddress.NetworkToHostOrder(Marshal.ReadInt16(ptr,offset+8)) & 65535;
                    if(port==Port && Marshal.ReadInt32(ptr,offset+4)==0x0100007f && Marshal.ReadInt32(ptr,offset+20)==core.Id) return true;
                }
                return false;
            } finally {Marshal.FreeHGlobal(ptr);}
        }
        [DllImport("kernel32.dll",SetLastError=true)]
        static extern bool GetNamedPipeServerProcessId(SafePipeHandle h,out uint pid);
        internal string Request(string method,string path,string body,int timeout) {
            if(!Alive) throw new Exception("独立内核未运行。");
            int id=core.Id;
            using(var client=new NamedPipeClientStream(".",pipe,PipeDirection.InOut,PipeOptions.Asynchronous,TokenImpersonationLevel.Identification)) {
                client.Connect(Math.Min(1000,timeout));
                uint owner;
                if(!GetNamedPipeServerProcessId(client.SafePipeHandle,out owner) || owner!=id)
                    throw new Exception("本地控制通道身份不匹配。");
                var content=Encoding.UTF8.GetBytes(body??"");
                var header=Encoding.ASCII.GetBytes(method+" "+path+" HTTP/1.1\r\nHost: localhost\r\nAuthorization: Bearer "+secret+
                    "\r\nConnection: close\r\nContent-Type: application/json\r\nContent-Length: "+content.Length+"\r\n\r\n");
                var io=Task.Run(()=>{
                    client.Write(header,0,header.Length);
                    if(content.Length>0)client.Write(content,0,content.Length);
                    client.Flush();
                    using(var buf=new MemoryStream()) {
                        byte[] part=new byte[16384]; int read;
                        while((read=client.Read(part,0,part.Length))>0) {
                            if(buf.Length+read>12000000)throw new IOException();
                            buf.Write(part,0,read);
                        }
                        return HttpBody(buf.GetBuffer(),(int)buf.Length);
                    }
                });
                try {
                    if(io.Wait(timeout))return io.Result;
                } catch(AggregateException) {throw new Exception("内核请求未成功，可能是目标不可达或配置不兼容。");}
                throw new TimeoutException("本地内核响应超时。");
            }
        }
        internal static string HttpBody(byte[] data,int len) {
            int pos=0;
            while(pos+3<len && !(data[pos]==13 && data[pos+1]==10 && data[pos+2]==13 && data[pos+3]==10))pos++;
            if(pos+3>=len)throw new IOException();
            string header=Encoding.ASCII.GetString(data,0,pos);
            if(!Regex.IsMatch(header,@"^HTTP/1\.[01] 2\d\d\b"))throw new IOException();
            pos+=4;
            if(header.IndexOf("Transfer-Encoding: chunked",StringComparison.OrdinalIgnoreCase)<0)return Encoding.UTF8.GetString(data,pos,len-pos);
            using(var body=new MemoryStream()) {
                while(pos+1<len) {
                    var end=Array.IndexOf(data,(byte)13,pos,len-pos);
                    if(end<0)throw new IOException();
                    int size=Convert.ToInt32(Encoding.ASCII.GetString(data,pos,end-pos).Split(';')[0],16);
                    pos=end+2;
                    if(size==0)return Encoding.UTF8.GetString(body.GetBuffer(),0,(int)body.Length);
                    if(size<0 || size>len-pos-2)throw new IOException();
                    body.Write(data,pos,size);pos+=size+2;
                }
            }
            throw new IOException();
        }
        internal void Start(int port,string payload) {
            if(core!=null) throw new InvalidOperationException();
            Port=port;CheckPort(port);
            try {
                core=Spawn(false);job=new Job(core);
                Child.Write(core,payload);
                var timer=Stopwatch.StartNew();
                while(timer.ElapsedMilliseconds<6000 && Alive) {
                    if(OwnsPort()) {
                        try {Request("GET","/version",null,800);return;} catch(IOException){} catch(TimeoutException){}
                    }
                    Thread.Sleep(60);
                }
                throw new Exception(!OwnsPort()?"本地端口未就绪，已取消接管。":"控制通道未就绪，已取消接管。");
            } catch {Dispose();throw;}
        }
        internal void Reload(string payload) {
            if(!OwnsPort())throw new Exception("本地端口已失效。");
            Request("PUT","/configs?force=true",Json.Encode(new {payload=payload}),5000);
            if(!OwnsPort()) throw new Exception("内核重载后端口不可用。");
            // Do not let long-lived downloads continue via a previous route.
            Request("DELETE","/connections",null,3000);
        }
        internal string Delay(string key) {
            if(!Policy.IsLine(key))throw new ArgumentException();
            string response=Request("GET","/proxies/"+Policy.Out(key)+"/delay?timeout=8000&expected=204&url=https%3A%2F%2Fwww.gstatic.com%2Fgenerate_204",null,10500);
            var m=Regex.Match(response,"\"delay\"\\s*:\\s*(\\d+)");
            if(!m.Success)throw new Exception("未取得延迟。");
            return m.Groups[1].Value+" ms";
        }
        public void Dispose() {
            if(job!=null){job.Dispose();job=null;}
            if(core!=null) {
                Child.Kill(core);core.Dispose();core=null;
            }
        }
    }
}
