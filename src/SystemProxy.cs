using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace SwitchDesk {
    internal class LocalStore {
        public readonly string Root;
        public LocalStore(string dir) {Root=Path.GetFullPath(dir);}
        public static LocalStore User() {return new LocalStore(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"VPN-switch"));}
        public string FileName(string key) {return Path.Combine(Root,key+".bin");}
        public void Put(string key,object value) {
            Directory.CreateDirectory(Root);
            var blob=ProtectedData.Protect(Encoding.UTF8.GetBytes(Json.Encode(value)),Encoding.UTF8.GetBytes("VPN-switch.v1."+key),DataProtectionScope.CurrentUser);
            string target=FileName(key);
            string tmp=target+"."+Guid.NewGuid().ToString("N")+".tmp";
            try {
                using(var f=new FileStream(tmp,FileMode.CreateNew,FileAccess.Write,FileShare.None)) {f.Write(blob,0,blob.Length);f.Flush(true);}
                if(File.Exists(target))File.Replace(tmp,target,null);
                else File.Move(tmp,target);
            } finally { if(File.Exists(tmp))File.Delete(tmp); }
        }
        public T Get<T>(string key) where T:class {
            string path=FileName(key);
            if(!File.Exists(path))return null;
            byte[] blob=ProtectedData.Unprotect(File.ReadAllBytes(path),Encoding.UTF8.GetBytes("VPN-switch.v1."+key),DataProtectionScope.CurrentUser);
            return Json.Parse<T>(Encoding.UTF8.GetString(blob));
        }
        public void Remove(string key){File.Delete(FileName(key));}
    }
    public class ProxyState {
        public int Flags {get;set;}
        public string Server {get;set;}
        public string Bypass {get;set;}
        public bool Same(ProxyState other) {
            return other!=null && Flags==other.Flags && string.Equals(Server??"",other.Server??"",StringComparison.OrdinalIgnoreCase)
                && string.Equals(Bypass??"",other.Bypass??"",StringComparison.OrdinalIgnoreCase);
        }
        public string Describe() {
            if((Flags&4)>0) return "自动脚本";
            if((Flags&2)==0)return (Flags&8)>0?"自动检测":"未启用";
            if(Regex.IsMatch(Server??"",@"^(127\.0\.0\.1|localhost):\d+$")) return Server;
            return "手动代理";
        }
    }
    public class LeaseData {
        public string Id {get;set;}
        public ProxyState Original {get;set;}
        public ProxyState Active {get;set;}
    }
    internal interface IProxy {
        ProxyState Read();
        void Write(ProxyState state);
    }

    internal sealed class WindowsProxy : IProxy {
        [StructLayout(LayoutKind.Sequential)]
        struct Options {
            public int Size;
            public IntPtr Connection;
            public int Count,Error;
            public IntPtr Entries;
        }
        [DllImport("wininet.dll",EntryPoint="InternetQueryOptionW",SetLastError=true)]
        static extern bool Query(IntPtr h,int k,ref Options list,ref int size);
        [DllImport("wininet.dll",EntryPoint="InternetSetOptionW",SetLastError=true)]
        static extern bool Set(IntPtr h,int k,ref Options list,int size);
        [DllImport("wininet.dll",EntryPoint="InternetSetOptionW",SetLastError=true)]
        static extern bool Signal(IntPtr h,int k,IntPtr p,int size);
        [DllImport("kernel32.dll")] static extern IntPtr GlobalFree(IntPtr value);
        public ProxyState Read() {return Exchange(null);}
        public void Write(ProxyState s) {Exchange(s);}
        static ProxyState Exchange(ProxyState set) {
            if(IntPtr.Size!=8) throw new PlatformNotSupportedException("需要 64 位 Windows。");
            int size=Marshal.SizeOf(typeof(Options));
            var opts=new Options{Size=size,Count=3,Entries=Marshal.AllocHGlobal(48)};
            IntPtr items=opts.Entries;
            Marshal.Copy(new byte[48],0,items,48);
            try {
                // INTERNET_PER_CONN_FLAGS_UI (read), FLAGS (write), PROXY_SERVER, PROXY_BYPASS.
                Marshal.WriteInt32(items,0,set==null?10:1);
                Marshal.WriteInt32(items,16,2);Marshal.WriteInt32(items,32,3);
                if(set==null) {
                    if(!Query(IntPtr.Zero,75,ref opts,ref size))throw new Win32Exception(Marshal.GetLastWin32Error(),"读取 Windows 系统代理失败。");
                    return new ProxyState {
                        Flags=Marshal.ReadInt32(items,8),
                        Server=Marshal.PtrToStringUni(Marshal.ReadIntPtr(items,24))??"",
                        Bypass=Marshal.PtrToStringUni(Marshal.ReadIntPtr(items,40))??""
                    };
                }
                Marshal.WriteInt32(items,8,set.Flags);
                Marshal.WriteIntPtr(items,24,Marshal.StringToHGlobalUni(set.Server??""));
                Marshal.WriteIntPtr(items,40,Marshal.StringToHGlobalUni(set.Bypass??""));
                if(!Set(IntPtr.Zero,75,ref opts,size))throw new Win32Exception(Marshal.GetLastWin32Error(),"Windows 未接受代理设置。");
                Signal(IntPtr.Zero,39,IntPtr.Zero,0);
                Signal(IntPtr.Zero,37,IntPtr.Zero,0);
                return set;
            } finally {
                foreach(int off in new[]{24,40}) {
                    var p=Marshal.ReadIntPtr(items,off);
                    if(p!=IntPtr.Zero){if(set==null)GlobalFree(p);else Marshal.FreeHGlobal(p);}
                }
                Marshal.FreeHGlobal(items);
            }
        }
    }

    internal sealed class Lease {
        readonly IProxy os;
        readonly LocalStore store;
        const string Key="restore";
        public Lease(LocalStore store,IProxy os) {this.store=store;this.os=os;}
        public bool Pending {get{return File.Exists(store.FileName(Key));}}
        public bool Waiting {get;private set;}
        ProxyState released;
        string observed;
        int misses;
        static bool Listening(int port) {
            return System.Net.NetworkInformation.IPGlobalProperties.GetIPGlobalProperties()
                .GetActiveTcpListeners().Any(x=>x.Port==port);
        }
        public void Follow(int port,Func<bool> ready) {
            var now=os.Read();
            if((now.Flags&6)==2 && now.Server=="127.0.0.1:"+port) {
                Waiting=false;released=null;observed=null;misses=0;return;
            }
            Waiting=true;
            if((now.Flags&4)!=0){released=null;observed=null;misses=0;return;}
            bool stale=(now.Flags&2)!=0;
            if(stale) {
                var match=Regex.Match(now.Server??"",@"^(?:localhost|127\.0\.0\.1):(\d{1,5})$",RegexOptions.IgnoreCase);
                if(!match.Success){released=null;observed=null;misses=0;return;}
                int other=int.Parse(match.Groups[1].Value);
                if(Listening(other)){observed=now.Server;released=null;misses=0;return;}
                // Only treat a dead port as released if we saw it listening first.
                if(observed!=now.Server || ++misses<4){released=null;return;}
            } else {observed=null;misses=0;}
            if(!now.Same(released)){released=now;return;}
            released=null;
            var data=store.Get<LeaseData>(Key);
            if(data==null || data.Active.Server!="127.0.0.1:"+port || !ready() || !now.Same(os.Read()))return;
            // Never restore a dead upstream after stopping or crashing.
            data.Original=stale?new ProxyState{Flags=(now.Flags&~2)|1,Server="",Bypass=now.Bypass}:now;
            store.Put(Key,data);
            if(!now.Same(os.Read()) || (stale && Listening(int.Parse(now.Server.Split(':')[1]))))return;
            os.Write(data.Active);
            Waiting=!data.Active.Same(os.Read());
        }
        // One explicit takeover only. Keep the original restore point and watchdog.
        public bool Reclaim(int port,ProxyState expected,Func<bool> ready) {
            if(expected==null || (expected.Flags&4)!=0)return false;
            var data=store.Get<LeaseData>(Key);
            if(data==null || data.Active.Server!="127.0.0.1:"+port || !ready())return false;
            var now=os.Read();
            if(!data.Active.Same(now)) {
                if(!expected.Same(now))return false;
                os.Write(data.Active);
            }
            Waiting=!data.Active.Same(os.Read());
            released=null;observed=null;misses=0;
            return !Waiting;
        }
        public bool Owns(int port) {
            var state=os.Read();
            return (state.Flags&2)!=0 && state.Server=="127.0.0.1:"+port;
        }
        public static void Watch(string id) {
            using(var me=Process.GetCurrentProcess()) {
                var si=new ProcessStartInfo(me.MainModule.FileName,"--watch "+me.Id+" "+me.StartTime.ToUniversalTime().Ticks+" "+id) {
                    UseShellExecute=false,CreateNoWindow=true
                };
                using (var child=Process.Start(si)) {
                    if(child==null || child.WaitForExit(120))throw new Exception("未能启动异常退出恢复助手。");
                }
            }
        }
        public void Acquire(int port,Action<string> protect,ProxyState confirmed=null) {
            Waiting=false;released=null;observed=null;misses=0;
            if(Pending)throw new Exception("检测到上次代理备份，请先恢复。");
            var old=os.Read();
            if(confirmed!=null && !confirmed.Same(old))throw new Exception("启动过程中系统代理发生变化，未接管。请重新启动分流。");
            if((old.Flags&4)!=0)throw new Exception("当前有 PAC 自动脚本，请先手动停用或选择「仅本地端口」。");
            var target=new ProxyState{Flags=3,Server="127.0.0.1:"+port,Bypass="localhost;127.*;[::1];<local>"};
            if(old.Server==target.Server && (old.Flags&2)!=0)throw new Exception("系统原本已指向同一端口，请更换本地端口后再接管。");
            var data=new LeaseData{Id=Guid.NewGuid().ToString("N"),Original=old,Active=target};
            store.Put(Key,data);
            try {
                protect(data.Id);
                if(!old.Same(os.Read()))throw new Exception("其他程序刚刚更改了系统代理，已取消接管。");
                os.Write(target);
                if(!target.Same(os.Read()))throw new Exception("系统代理未生效，请关闭其他客户端的代理守护后重试。");
            } catch {Restore(data.Id);throw;}
        }
        public bool Restore(string expected) {
            var data=store.Get<LeaseData>(Key);
            if(data==null || (expected!=null && expected!=data.Id))return false;
            var current=os.Read();
            if(current.Server!=data.Active.Server || (current.Flags&6)!=2) {
                store.Remove(Key); return false;
            }
            os.Write(data.Original);
            if(!os.Read().Same(data.Original))
                throw new Exception("未能确认代理已恢复，已保留备份。请使用「恢复系统代理」重试。");
            store.Remove(Key);
            return true;
        }
        public static int WatchMain(string[] args) {
            try {
                if(args.Length!=4 || !Regex.IsMatch(args[3],"^[a-f0-9]{32}$")) return 2;
                try {
                    using(var parent=Process.GetProcessById(int.Parse(args[1]))) {
                        if(parent.StartTime.ToUniversalTime().Ticks==long.Parse(args[2])) {
                            // Exit after a normal stop too, not only when the UI exits.
                            // A later acquire creates its own independently identified backup.
                            var data=LocalStore.User();
                            DateTime first=File.GetLastWriteTimeUtc(data.FileName(Key));
                            while(!parent.WaitForExit(1500)) {
                                if(!File.Exists(data.FileName(Key)))return 0;
                                var changed=File.GetLastWriteTimeUtc(data.FileName(Key));
                                if(first==changed)continue;
                                var current=data.Get<LeaseData>(Key);
                                if(current==null || current.Id!=args[3])return 0;
                                first=changed;
                            }
                        }
                    }
                } catch(ArgumentException) {} catch(InvalidOperationException) {}
                using(var mutex=new Mutex(false,Program.MutexId)) {
                    try {if(!mutex.WaitOne(5000))return 0;} catch(AbandonedMutexException) {}
                    try {new Lease(LocalStore.User(),new WindowsProxy()).Restore(args[3]);}
                    finally{mutex.ReleaseMutex();}
                }
                return 0;
            } catch {return 1;}
        }
    }
}
