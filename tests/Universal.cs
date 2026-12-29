using System;
using System.IO;
using System.Text;
using System.Net;
using System.Net.Sockets;
using System.Linq;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace SwitchDesk {
    internal static partial class Tests {
        const string fileYaml="mixed-port: 1\nallow-lan: true\nexternal-controller: 0.0.0.0:8080\ntun: {enable: true}\nproxies:\n"+
            "  - {name: Demo, type: http, server: proxy.example.invalid, port: 8080, username: usr, password: '00001234', dialer-proxy: NEVER}\n"+
            "  - {name: TLS, type: trojan, server: node.example.invalid, port: 443, password: sample, sni: server.example.invalid}\n"+
            "rules: ['MATCH,REJECT']\n";
        static string B64(string raw) {return Convert.ToBase64String(Encoding.UTF8.GetBytes(raw));}
        static Source Line(string title,string kind,int port) {return new Source{Title=title,Kind=kind,Port=port};}
        static void Universal(Config real,Catalog cat) {
            var original=real.Copy();
            var legacy=Config.Defaults();legacy.Primary="B";legacy.Items.Add(new Item("app","demo.exe","A"));
            legacy.Choices["B"]=real.Choices[real.Primary];var oldData=Catalog.Load(legacy);oldData.Migrate(legacy,true);legacy.Validate();
            Ok(legacy.Primary==real.Primary && legacy.Items.Last().To==real.Sources.Single(x=>x.Title=="Classical").Id,"v1 named rules mapped to stable dynamic identifiers");
            Ok(original.Keys.SequenceEqual(real.Keys) && real.Sources.Select(s=>s.Id).Distinct().Count()==real.Sources.Count,"independent copy retains stable IDs");
            var dir=Path.Combine(root,"fixtures");
            var verge=Path.Combine(dir,"io.github.clash-verge-rev.clash-verge-rev");
            var sub=Path.Combine(verge,"profiles");
            Directory.CreateDirectory(sub);
            var bare=Config.Defaults();bare.SyncClients=false;bare.OnlySelected=true;
            Ok(Catalog.Load(bare,dir).Nodes.Count==0 && Policy.Rules(bare).Last()=="MATCH,DIRECT","zero subscriptions + direct mode");
            bare.OnlySelected=false;
            Ok(Rejected(()=>Policy.Rules(bare)) && Rejected(()=>Policy.Required(bare)),"zero-source proxied startup fails closed");
            var c=Config.Defaults();
            var index=Path.Combine(verge,"profiles.yaml");
            File.WriteAllText(index,"current: r0\nitems:\n- {type: remote, name: Solo, uid: r0, file: r0.yaml}\n");
            var file=Path.Combine(sub,"r0.yaml");File.WriteAllText(file,fileYaml);
            var single=Catalog.Load(c,dir);c.Validate();
            string first=c.Primary;
            Ok(c.Sources.Count==1 && single.List(first).Length==2,"one newly discovered remote, no special name");
            var content=new StringBuilder("current: r0\nitems:\n- {type: merge, file: config.yaml}\n- {type: local, name: invalid, file: '../other.yaml'}\n");
            for(int i=0;i<19;i++){
                content.Append("- {type: "+(i%2==0?"remote":"local")+", name: Pool, uid: r"+i+", file: r"+i+".yaml}\n");
                File.WriteAllText(Path.Combine(sub,"r"+i+".yaml"),fileYaml);
            }
            File.WriteAllText(index,content.ToString());
            var many=Catalog.Load(c,dir);c.Validate();
            Ok(c.Sources.Count==19 && many.Nodes.Count==19 && c.Primary==first && c.Sources.Select(x=>x.Title).Distinct().Count()==19,"sync 19 remote/local profiles, deduplicate titles and skip helpers/traversal");
            string last=c.Keys.Last();string selection=c.Choices[last];
            c.Items.Add(new Item("web","domain.invalid",last));c.Sources.Last().Title="renamed";c.Sources.Reverse();
            Ok(Policy.Preview(c,"","domain.invalid").To==last && c.Choices[last]==selection && c.Name(last)=="renamed","rename and reorder do not retarget a rule or node");
            Ok(Rejected(()=>c.DeleteSource(last,false)) && c.Keys.Contains(last),"referenced source cannot silently disappear");
            c.DeleteSource(last,true);Catalog.Load(c,dir);
            Ok(c.Items.Last().To=="X" && !c.Keys.Contains(last) && c.Sources.Count==18,"remove auto source, block references and keep it hidden on rescan");
            c.Ignored.Clear();Catalog.Load(c,dir);Ok(c.Keys.Contains(last),"restore previously hidden auto source");
            var same=c.Sources.First().Clone();same.Title=c.Sources[1].Title;
            Ok(Rejected(()=>c.Upsert(same)),"conflicting name rejected");
            Ok(Rejected(()=>c.Upsert(Line("loop","http",c.Port))),"reject VPN-switch self-loop");
            var parsed=NodeReader.Read(fileYaml);
            Ok(parsed.Length==2 && (string)parsed[0].Args["password"]=="00001234" && !parsed[0].Args.ContainsKey("dialer-proxy"),"YAML projects only node fields and preserves numeric-looking passwords");
            string json="{\"proxies\":[{\"name\":\"sample\",\"type\":\"socks5\",\"server\":\"proxy.example.invalid\",\"port\":1080}]}";
            Ok(NodeReader.Read(json).Length==1,"Clash JSON");
            string merge="base: &p {type: http, server: alias.example.invalid, port: 8080}\nproxies:\n - {<<: *p, name: alias}";
            Ok(NodeReader.Read(merge).Length==1,"bounded YAML aliases");
            Ok(Rejected(()=>NodeReader.Read("proxies: &a [*a]")),"recursive aliases refused");
            var raw="trojan://demo@node.invalid:443?sni=tls.invalid#Trojan\n"+
                "ss://"+B64("aes-128-gcm:example")+"@node.invalid:443#SS\n"+
                "vmess://"+B64("{\"v\":\"2\",\"ps\":\"VMess\",\"add\":\"node.invalid\",\"port\":\"443\",\"id\":\"00000000-0000-4000-8000-000000000000\",\"net\":\"ws\",\"path\":\"/demo\",\"tls\":\"tls\"}")+"\n"+
                "vless://00000000-0000-4000-8000-000000000000@node.invalid:443?security=tls&type=ws&path=%2Fdemo#VLESS\n"+
                "hy2://demo@node.invalid:443#HY2\n"+
                "tuic://00000000-0000-4000-8000-000000000000:demo@node.invalid:443?congestion_control=bbr#TUIC";
            var links=NodeReader.Read(raw);
            Ok(links.Length==6 && NodeReader.Read(B64(raw)).Length==6,"six standard URI variants, plain and Base64 subscriptions");
            var script="proxy-providers:\n  remote:\n    type: http\n    url: https://ignored.example.invalid/file.yaml\n";
            Ok(NodeReader.Read(script).Length==0,"no recursive fetching from untrusted providers");
            Ok(Rejected(()=>Downloads.Validate("http://example.com/abc")) && Rejected(()=>Downloads.Validate("https://user:pass@example.com/")) &&
               Rejected(()=>Downloads.Validate("file:///D:/x")) && Downloads.Validate("https://sub.example.invalid/abc").Scheme=="https","restrict URL protocols and avoid URL-embedded login");
            var stop=new CancellationTokenSource();stop.Cancel();bool aborted=false;
            try{Downloads.Fetch("http://127.0.0.1:1/",stop.Token);}catch(OperationCanceledException){aborted=true;}
            Ok(aborted,"subscription cancellation stops before I/O");stop.Dispose();
            var t=new Source{Title="节点文本",Kind="text"};t.Import(B64(raw));var snap=t.Data;
            Ok(Rejected(()=>t.Import("<html>Not a subscription</html>")) && t.Data==snap,"invalid import preserves last good cache");
            var tmp=Config.Defaults();tmp.SyncClients=false;tmp.Upsert(t);
            var f=new Source{Kind="file",Title="本地 YAML",Location=file};tmp.Upsert(f);
            var mixed=Catalog.Load(tmp,dir);
            Ok(tmp.Keys.Length==2 && mixed.List(t.Id).Length==6 && mixed.List(f.Id).Length==2,"mixed text and local-file subscriptions");
            var backup=tmp.Choices[f.Id];File.WriteAllText(file,fileYaml.Replace("Demo,","Changed,"));
            mixed=Catalog.Load(tmp,dir);
            Ok(mixed.Current(tmp,f.Id)==null && tmp.Choices[f.Id]==backup && Rejected(()=>mixed.ReadSelected(tmp,new[]{f.Id})),"removed node requires manual reselection, no silent fallback");
            File.WriteAllText(file,fileYaml);
            using(var core=new Engine(Path.Combine(root,"types"))) {
                var payload=links.Select((x,i)=>{var a=new Dictionary<string,object>(x.Args);a["name"]="test"+i;return (object)a;}).ToList();
                var demo=Config.Defaults();demo.OnlySelected=true;
                foreach(var mock in payload){
                    var fakeBody=core.Pack(demo,new[]{mock}).Replace("\"silent\"","\"info\"");
                    try{core.Check(fakeBody);}catch{
                        var si=Child.Info(EngineForTests(),"-t -d \""+Path.Combine(root,"types")+"\" -f -",root);
                        using(var p=System.Diagnostics.Process.Start(si)){
                            Child.Write(p,fakeBody);var errors=p.StandardOutput.ReadToEnd();p.WaitForExit();
                            foreach(var line in errors.Split('\n').Where(l=>l.Contains("level=error") || l.Contains("level=fatal")))Console.WriteLine("Fixture only: "+line);
                        }
                        throw new Exception("Share fixture did not pass core validation: "+((Dictionary<string,object>)mock)["type"]);
                    }
                }
                payload.AddRange(cat.ReadSelected(real,real.Keys));
                var body=core.Pack(real,payload.ToArray());
                core.Check(body);Ok(true,"installed mihomo -t accepts all six parsed URI protocols plus real profiles");
            }
            NetworkSubscription(tmp);
            NodePresets(dir,file);
            ManyRoutes();
        }
        static void NodePresets(string dir,string file) {
            var cfg=Config.Defaults();cfg.SyncClients=false;
            var parent=new Source{Kind="file",Title="办公订阅",Location=file};
            cfg.Upsert(parent);
            var http=Line("本地代理","http",19876);cfg.Upsert(http);
            var cat=Catalog.Load(cfg,dir);
            var ns=cat.List(parent.Id);
            Ok(ns.Length==2,"preset parent loaded with two nodes");
            var pA=new Source{Id="pA",Kind="preset",Parent=parent.Id,Title="办公 · Demo"};
            var pB=new Source{Id="pB",Kind="preset",Parent=parent.Id,Title="办公 · TLS"};
            cfg.Upsert(pA);cfg.Upsert(pB);
            cfg.Choices[pA.Id]=ns[0].Id;cfg.Choices[pB.Id]=ns[1].Id;
            Ok(cfg.Sources.IndexOf(pA)==1 && cfg.Sources.IndexOf(pB)==2,"presets inserted directly beneath parent source");
            cat=Catalog.Load(cfg,dir);cfg.Validate();
            Ok(cat.Current(cfg,pA.Id).Title=="Demo" && cat.Current(cfg,pB.Id).Title=="TLS","catalog shares parent nodes across presets");
            Ok(Policy.Required(cfg).SequenceEqual(new[]{parent.Id}),"unused presets are not loaded into core");
            cfg.Items.Add(new Item("web","a.example.invalid",pA.Id));
            cfg.Items.Add(new Item("web","b.example.invalid",pB.Id));
            var req=Policy.Required(cfg);
            Ok(req.Contains(parent.Id) && req.Contains(pA.Id) && req.Contains(pB.Id),"referenced presets emit distinct required routes");
            var rules=Policy.Rules(cfg);
            Ok(rules.Contains("DOMAIN-SUFFIX,a.example.invalid,"+Policy.Out(pA.Id)) && rules.Contains("DOMAIN-SUFFIX,b.example.invalid,"+Policy.Out(pB.Id)),"distinct VS rules emitted for same-source presets");
            using(var core=new Engine(Path.Combine(root,"presets"))) {
                var nodes=cat.ReadSelected(cfg,req);
                core.Check(core.Pack(cfg,nodes));
                Ok(true,"mihomo -t accepts parent and multiple same-source presets together");
            }
            var badLocal=new Source{Id="pBad1",Kind="preset",Parent=http.Id,Title="BadLocal"};
            var badNest=new Source{Id="pBad2",Kind="preset",Parent=pA.Id,Title="BadNest"};
            var badMiss=new Source{Id="pBad3",Kind="preset",Parent="missing",Title="BadMiss"};
            Ok(Rejected(()=>cfg.Upsert(badLocal)) && Rejected(()=>cfg.Upsert(badNest)) && Rejected(()=>cfg.Upsert(badMiss)),"invalid preset parents rejected");
            Ok(Rejected(()=>pA.Read()),"preset cannot read independently");
            var store=new LocalStore(Path.Combine(root,"preset-store"));
            store.Put("universal",cfg);
            var reloaded=store.Get<Config>("universal");reloaded.Validate();
            Ok(reloaded.PresetsOf(parent.Id).Count()==2 && reloaded.Choices[pB.Id]==ns[1].Id,"DPAPI round-trip preserves preset parent and choices");
            store.Remove("universal");
            var originalYaml=File.ReadAllText(file);
            try {
                File.WriteAllText(file,originalYaml.Replace("Demo,","Removed,"));
                var after=Catalog.Load(cfg,dir);
                Ok(after.Current(cfg,pA.Id)==null && Rejected(()=>after.ReadSelected(cfg,new[]{pA.Id})) && after.Current(cfg,pB.Id).Title=="TLS","missing node invalidates only affected preset without silent fallback");
            } finally {File.WriteAllText(file,originalYaml);}
            cfg.DeleteSource(pA.Id,true);
            Ok(!cfg.Keys.Contains(pA.Id) && cfg.Items.First(x=>x.Value=="a.example.invalid").To=="X","deleting preset blocks only its referencing rules");
            cfg.Primary=pB.Id;
            Ok(Rejected(()=>cfg.DeleteSource(parent.Id,true)),"parent cannot be deleted while its preset is primary and another source exists");
            cfg.Primary=http.Id;
            cfg.DeleteSource(parent.Id,true);
            Ok(!cfg.Keys.Contains(parent.Id) && !cfg.Keys.Contains(pB.Id) && cfg.Items.First(x=>x.Value=="b.example.invalid").To=="X","deleting parent cascades to presets and blocks rules");
        }
        static string EngineForTests(){return CoreFinder.Resolve(null);}
        static void NetworkSubscription(Config source) {
            var listener=new TcpListener(IPAddress.Loopback,0);listener.Start();
            int port=((IPEndPoint)listener.LocalEndpoint).Port;
            int requests=0;
            var server=Task.Run(()=>{
                try {
                    while(requests<3)using(var tcp=listener.AcceptTcpClient()){
                        var stream=tcp.GetStream();ReadHeaders(stream);requests++;
                        string data=requests==1?fileYaml:requests==2?B64("trojan://sample@example.invalid:443#Updated"):"";
                        var bytes=Encoding.UTF8.GetBytes(data);
                        Send(stream,"HTTP/1.1 "+(requests==3?"403 Forbidden":"200 OK")+"\r\nContent-Type: text/plain\r\nConnection: close\r\nContent-Length: "+bytes.Length+"\r\n\r\n");
                        stream.Write(bytes,0,bytes.Length);
                    }
                }catch(SocketException){}
            });
            try {
                var s=new Source{Kind="url",Title="现场订阅",Location="http://127.0.0.1:"+port+"/sub?token=fixture-secret-84"};
                s.Import(Downloads.Fetch(s.Location));source.Upsert(s);
                Ok(s.Read().Length==2 && requests==1,"loopback subscription link downloaded and parsed");
                var data=Catalog.Load(source,root);
                Ok(data.List(s.Id).Length==2 && requests==1,"F5/local rescan never redownloads manual links");
                s.Import(Downloads.Fetch(s.Location));
                Ok(requests==2 && s.Read().Single().Title=="Updated","manual update handles Base64, no recurring traffic");
                var body=s.Data;string msg="";
                try {s.Import(Downloads.Fetch(s.Location));}catch(Exception ex){msg=ex.Message;}
                Ok(msg.Contains("403") && !msg.Contains("fixture-secret") && s.Data==body && server.Wait(2000),"failed HTTP update redacts secrets, retains cached nodes");
                var store=new LocalStore(Path.Combine(root,"private"));
                store.Put("universal",source);var bytes=File.ReadAllBytes(store.FileName("universal"));
                var saved=store.Get<Config>("universal");
                Ok(!Encoding.UTF8.GetString(bytes).Contains("fixture-secret") && saved.Sources.Last().Location==s.Location &&
                    saved.Sources.Last().Read().Single().Title=="Updated","encrypted URL, credentials and node cache survive relaunch");
                store.Remove("universal");
            }finally{listener.Stop();}
        }
        sealed class SocksMock:IDisposable {
            readonly TcpListener server;
            public readonly int Port;
            static byte[] Read(NetworkStream s,int n) {
                var b=new byte[n];int pos=0;while(pos<n){int k=s.Read(b,pos,n-pos);if(k<=0)throw new IOException();pos+=k;}return b;
            }
            public SocksMock() {
                server=new TcpListener(IPAddress.Loopback,0);server.Start();Port=((IPEndPoint)server.LocalEndpoint).Port;
                Task.Run(()=>{
                    try {
                        while(true) {
                            var client=server.AcceptTcpClient();
                            Task.Run(()=>{
                                using(client)try {
                                    client.ReceiveTimeout=8000;var s=client.GetStream();
                                    var header=Read(s,2);Read(s,header[1]);s.Write(new byte[]{5,0},0,2);
                                    var b=Read(s,4);Read(s,b[3]==3?s.ReadByte():b[3]==1?4:16);Read(s,2);
                                    s.Write(new byte[]{5,0,0,1,127,0,0,1,0,80},0,10);
                                    if(s.ReadByte()>=0)Send(s,"Z"+new string('.',8096));
                                    while(s.ReadByte()>=0){}
                                }catch{}
                            });
                        }
                    }catch{}
                });
            }
            public void Dispose(){server.Stop();}
        }
        static void ManyRoutes() {
            var cfg=Config.Defaults();cfg.SyncClients=false;
            var responders=new List<MockRoute>();var sockets=new List<TcpClient>();
            using(var socks=new SocksMock())
            using(var e=new Engine(Path.Combine(root,"parallel")))try {
                for(int i=0;i<7;i++) {
                    var r=new MockRoute(((char)('A'+i)).ToString());responders.Add(r);
                    var line=Line("HTTP "+(i+1),"http",r.Port);cfg.Upsert(line);
                    if(i!=0)cfg.Items.Add(new Item("web","route"+i+".invalid",line.Id));
                }
                var z=Line("SOCKS 8","socks5",socks.Port);cfg.Upsert(z);
                cfg.Items.Add(new Item("web","eight.invalid",z.Id));
                cfg.Port=GetPort();
                var list=Catalog.Load(cfg,root);var payload=e.Prepare(cfg,list);e.Start(cfg.Port,payload);
                for(int i=0;i<7;i++)sockets.Add(Connect(cfg.Port,"route"+i+".invalid:443",((char)('A'+i)).ToString()));
                sockets.Add(Connect(cfg.Port,"eight.invalid:443","Z"));
                Thread.Sleep(180);
                var meter=new Meter();meter.Bind(cfg);meter.Update(Sample(e),DateTime.UtcNow);
                Ok(meter.Active==8 && cfg.Keys.All(k=>meter.Sum(k)>=8097),"8 simultaneous distinct routes including SOCKS5: per-line bytes and connection count");
                Ok(meter.Rows(true,true,"",true,z.Id).Single().Route=="SOCKS 8","dynamic dashboard filter covers the eighth source");
                cfg.Sources.Reverse();cfg.Sources.First().Title="Renamed";meter.Bind(cfg);
                Ok(meter.Rows(true,true,"",true,z.Id).Single().Route=="Renamed" && meter.Sum(z.Id)>0,"history preserved across rename");
                cfg.Items.Insert(0,new Item("app","tests.exe",z.Id));e.Reload(e.Prepare(cfg,list));
                using(var s=Connect(cfg.Port,"new.invalid:443","Z"))Ok(true,"process routes to eighth source after live reload");
                cfg.Sources.First().Port=GetPort();
                var dead=Catalog.Load(cfg,root);
                Ok(Rejected(()=>e.Prepare(cfg,dead)) && e.OwnsPort(),"unavailable local upstream rejected before disrupting active engine");
            } finally {foreach(var s in sockets)s.Dispose();foreach(var r in responders)r.Dispose();}
        }
    }
}
