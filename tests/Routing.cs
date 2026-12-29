using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.IO;

namespace SwitchDesk {
    internal static partial class Tests {
        // These are dummy loopback HTTP CONNECT responders, not external servers.
        sealed class MockRoute : IDisposable {
            readonly TcpListener listen;
            public int Port;
            public MockRoute(string id,bool direct=false) {
                listen=new TcpListener(IPAddress.Loopback,0);
                listen.Start(); Port=((IPEndPoint)listen.LocalEndpoint).Port;
                Task.Run(()=>{
                    try {
                        while(true) {
                            var socket=listen.AcceptTcpClient();
                            Task.Run(()=> {
                                using(socket) try {
                                    socket.ReceiveTimeout=6000;
                                    var s=socket.GetStream();
                                    if(!direct) {ReadHeaders(s);Send(s,"HTTP/1.1 200 OK\r\n\r\n");}
                                    int a=s.ReadByte();
                                    if(a<0)return;
                                    Send(s,id+new string('.',8096));
                                    while(s.ReadByte()>=0){}
                                } catch(IOException){} catch(SocketException) {}
                            });
                        }
                    } catch(SocketException){} catch(ObjectDisposedException){}
                });
            }
            public void Dispose(){listen.Stop();}
            public object Node(string id) {return new {name="VS-"+id,type="http",server="127.0.0.1",port=Port};}
        }
        static void Send(NetworkStream s,string data) {var b=Encoding.ASCII.GetBytes(data);s.Write(b,0,b.Length);}
        static void ReadHeaders(NetworkStream s) {
            string tail="";
            for(int i=0;i<16384;i++) {
                int b=s.ReadByte();if(b<0)throw new IOException("eof");
                tail+=(char)b;if(tail.Length>4)tail=tail.Substring(1);
                if(tail=="\r\n\r\n")return;
            }
            throw new IOException("header limit");
        }
        static TcpClient Connect(int port,string host,string expected) {
            var client=new TcpClient{ReceiveTimeout=5000,SendTimeout=5000};client.Connect(IPAddress.Loopback,port);
            try {
                var stream=client.GetStream();
                Send(stream,"CONNECT "+host+" HTTP/1.1\r\nHost: "+host+"\r\n\r\n");
                ReadHeaders(stream); Send(stream,"test-payload");
                int got=stream.ReadByte();
                Ok(got==expected[0],"local CONNECT "+host+" -> "+expected+" (observed "+(got<0?"closed":((char)got).ToString())+")");
                return client;
            } catch {client.Close();throw;}
        }
        static Frame Sample(Engine e) {return Json.Parse<Frame>(e.Request("GET","/connections",null,1500));}
        static void Routing() {
            var c=Fixture();c.Primary="A";
            c.Items.Add(new Item("web","beta.invalid","B"));
            c.Items.Add(new Item("web","gamma.invalid","C"));
            c.Items.Add(new Item("web","blocked.invalid","X"));
            using(var a=new MockRoute("A"))
            using(var b=new MockRoute("B"))
            using(var g=new MockRoute("C"))
            using(var d=new MockRoute("D",true))
            using(var e=new Engine(Path.Combine(root,"routing"))) {
                c.Port=GetPort();
                var nodes=new[]{a.Node("A"),b.Node("B"),g.Node("C")};
                string raw=e.Pack(c,nodes);
                e.Check(raw);e.Start(c.Port,raw);
                using(var a1=Connect(c.Port,"alpha.invalid:443","A"))
                using(var b1=Connect(c.Port,"www.beta.invalid:443","B"))
                using(var g1=Connect(c.Port,"gamma.invalid:443","C"))
                using(var d1=Connect(c.Port,"127.0.0.1:"+d.Port,"D")) {
                    Thread.Sleep(220);
                    var t=Sample(e);
                    foreach(var x in t.connections)Console.WriteLine("Local snapshot: process="+x.metadata.process+" host="+x.metadata.host+" via="+string.Join(",",x.chains)+" up="+x.upload+" down="+x.download);
                    var meter=new Meter();
                    meter.Update(t,DateTime.UtcNow);
                    Ok(t.connections.Length==4,"four parallel connections in isolated core");
                    Ok(meter.Rows(true,true,"tests.exe",false).Length==4,"real process attribution");
                    Ok(new[]{"A","B","C","D"}.All(k=>meter.Sum(k)>=8097),"by-route bytes match local responders");
                    Ok(meter.Rows(true,false,"",true).Length==3,"proxy-only dashboard filter");
                    long sum=meter.Total;meter.Update(Sample(e),DateTime.UtcNow.AddSeconds(1));
                    Ok(meter.Total==sum,"no double counting");
                    bool blocked=false;
                    try {
                        using(var reject=new TcpClient("127.0.0.1",c.Port)) {
                            reject.ReceiveTimeout=3000;var s=reject.GetStream();
                            Send(s,"CONNECT blocked.invalid:443 HTTP/1.1\r\nHost: blocked.invalid:443\r\n\r\nx");
                            ReadHeaders(s);blocked=s.ReadByte()==-1;
                        }
                    } catch(IOException ex){var cause=ex.InnerException as SocketException;blocked=cause==null || cause.SocketErrorCode!=SocketError.TimedOut;}
                    Ok(blocked,"reject rule closes the tunnel");
                    c.Items.Add(new Item("app","tests.exe","C"));
                    e.Reload(e.Pack(c,nodes));
                    Thread.Sleep(180);
                    var after=Sample(e);
                    Ok(after.connections==null || after.connections.Length==0,"previous tunnels closed on switch");
                    using(var p1=Connect(c.Port,"alpha.invalid:443","C"))
                    using(var p2=Connect(c.Port,"www.beta.invalid:443","B")) {
                        Ok(Sample(e).connections.Length==2,"process rule + website override");
                    }
                }
            }
        }
    }
}
