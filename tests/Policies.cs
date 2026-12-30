using System;
using System.Linq;
using System.Windows;
using System.Collections.Generic;
using System.Text;
using System.IO;

namespace SwitchDesk {
    internal static partial class Tests {
        sealed class MemoryProxy:IProxy {
            public ProxyState Current=new ProxyState{Server="127.0.0.1:7897",Bypass="localhost;*.lan;10.*;*.example.invalid",Flags=3};
            public int Writes;
            public bool FailNext;
            public ProxyState Read(){return Current;}
            public void Write(ProxyState p){
                Writes++;Current=p;
                if(FailNext){FailNext=false;throw new IOException("simulated proxy write failure");}
            }
        }
        static bool Rejected(Action f){try{f();return false;}catch{return true;}}
        static void Policies(Catalog catalog) {
            var cfg=Fixture();catalog.Init(cfg);
            Ok(cfg.Primary=="B" && !cfg.OnlySelected && Policy.Rules(cfg).Last()=="MATCH,VS-B","default unmatched proxy via chosen source");
            cfg.Items.Add(new Item("app","chrome.exe","C"));
            Ok(Policy.Preview(cfg,"Chrome","example.org").To=="C","app process normalization");
            Ok(Policy.Preview(cfg,"chrome.exe","https://a.bilivideo.com/video?a=b").To=="D","video suffix before app");
            Ok(Policy.Preview(cfg,"chrome.exe","notbilivideo.com").To=="C","domain boundary");
            cfg.Items.Add(new Item("web","bilibili.com","A"));
            Ok(Policy.Preview(cfg,"chrome.exe","www.bilibili.com").To=="A","manual override of preset");
            cfg.Items.Add(new Item("web","www.bilibili.com","F"));
            Ok(Policy.Preview(cfg,"chrome.exe","www.bilibili.com").To=="B","more specific hostname follows primary");
            cfg.Items.Add(new Item("app","other.exe","X"));
            Ok(Policy.Preview(cfg,"other","www.bilibili.com").To=="X","blocked app wins over all website rules");
            cfg.Items[0].On=false;
            Ok(Policy.Preview(cfg,"chrome","bilivideo.com").To=="C","disabled presets do not match");
            cfg.OnlySelected=true;
            Ok(Policy.Rules(cfg).Last()=="MATCH,DIRECT","optional allowlist mode");
            Ok(Inputs.Domain("*.Example.COM.")=="example.com" && Inputs.Domain("https://例子.测试:443/?token=abc").StartsWith("xn--"),"punycode, leading wildcard and trailing dot");
            Ok(Inputs.App(@"""C:\Program Files\Demo App.EXE""")=="demo app.exe","quoted executable path");
            Ok(Inputs.Batch("example.org;foo.exe，test.org\nApp.exe","A").Count==4,"batch rule entry");
            Ok(Rejected(()=>Inputs.Domain("https://abc@target.example/")) && Rejected(()=>Inputs.Domain("ftp://server.example")) &&
               Rejected(()=>Inputs.Domain("192.168.0.1")) && Rejected(()=>Inputs.App("test,DIRECT.exe")) &&
               Rejected(()=>Inputs.Parse("foo\nMATCH,BLOCK","D")),"unsafe and invalid rules rejected");
            foreach(var p in Presets.All) {
                var all=Fixture();all.Items.Clear();all.Items.Add(new Item("set",p.Id,"D"));
                if(Policy.Compile(all).Count!=p.Domains.Length+p.Apps.Length)throw new Exception(p.Id);
            }
            Ok(true,"all bundled presets compile");
            var url=Path.Combine(root,"sample.url");
            File.WriteAllText(url,"[InternetShortcut]\r\nURL=https://images.example.invalid/movie/watch?test=discard\r\n");
            var exe=System.Diagnostics.Process.GetCurrentProcess().MainModule.FileName;
            var lnk=Path.Combine(root,"sample.lnk");
            dynamic shell=Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell",true));
            dynamic link=shell.CreateShortcut(lnk);link.TargetPath=exe;link.Save();
            var bag=new DataObject(DataFormats.FileDrop,new[]{exe,url,lnk});
            var dropped=Dropped.Get(bag,"D");
            Ok(dropped.Count==3 && dropped[0].Value=="tests.exe" && dropped[1].Value=="images.example.invalid" && dropped[2].Value=="tests.exe","drag .exe, .url + actual Windows .lnk, no execution");
            var browser=new DataObject("UniformResourceLocatorW",new MemoryStream(Encoding.Unicode.GetBytes("https://assets.example.invalid/videos/2\0")));
            Ok(Dropped.Get(browser,"D").Single().Value=="assets.example.invalid","browser drag format");
            var meter=new Meter();var now=DateTime.UtcNow;
            var w=new Wire{id="data",metadata=new NetMeta{processPath=@"C:\apps\app.exe",host="img.example.invalid"},chains=new[]{"VS-B"},download=210,upload=30};
            meter.Update(new Frame{downloadTotal=230,uploadTotal=30,connections=new[]{w}},now);
            w.download+=250;
            meter.Update(new Frame{downloadTotal=480,uploadTotal=45,connections=new[]{w}},now.AddSeconds(1));
            Ok(meter.Proxied==490 && meter.Other==35 && meter.RateDown==250 && meter.Total==525,"sampler delta, rate and short-connection residual");
            var zero=new Meter();
            zero.Update(new Frame{downloadTotal=460,uploadTotal=30,connections=new[]{w}},now);
            zero.ResetTotals();zero.Update(new Frame{downloadTotal=460,uploadTotal=30,connections=new[]{w}},now.AddSeconds(1));
            Ok(zero.Total==0 && zero.Proxied==0,"reset stats without counting a long-lived connection again");
            meter.Update(new Frame{downloadTotal=520,uploadTotal=50,connections=null},now.AddSeconds(2));
            Ok(meter.Rows(true,true,"",false).Length==0 && meter.Rows(false,false,"app",true).Single().Total==490 &&
                meter.Other==80,"closed connection retained in session totals");
            var utf=Encoding.UTF8.GetBytes("HTTP/1.1 200 OK\r\nTransfer-Encoding: chunked\r\n\r\n3\r\n路\r\n3\r\n由\r\n0\r\n\r\n");
            Ok(Engine.HttpBody(utf,utf.Length)=="路由","HTTP chunk handling including UTF-8");
        }
        static void Recovery() {
            var store=new LocalStore(Path.Combine(root,"demo-"+Guid.NewGuid().ToString("N")));
            var system=new MemoryProxy();
            var state=system.Read();
            var lease=new Lease(store,system);
            string id=null;
            lease.Acquire(17890,v=>id=v);
            Ok(lease.Pending && lease.Owns(17890) && id!=null,"mock takeover saved recoverable snapshot");
            Ok(!Encoding.UTF8.GetString(File.ReadAllBytes(store.FileName("restore"))).Contains("7897"),"DPAPI snapshot not plaintext");
            Ok(!lease.Restore("wrong-owner") && lease.Pending,"old watchdog cannot alter newer state");
            Ok(new Lease(store,system).Restore(id) && system.Read().Same(state) && !lease.Pending,"reopened backup restores proxy and bypass list");
            lease.Acquire(17890,v=>{});
            var replacement=new ProxyState{Flags=3,Server="127.0.0.1:5001",Bypass="<local>"};
            system.Current=replacement;
              int prior=system.Writes;
              Ok(!lease.Reclaim(17890,state,()=>true) && !lease.Reclaim(17890,replacement,()=>false) && system.Writes==prior,
                  "manual takeover refuses changed settings or missing local listener");
              system.Current=new ProxyState{Flags=5};
              Ok(!lease.Reclaim(17890,system.Current,()=>true) && system.Writes==prior,"takeover cannot override PAC");
              system.Current=replacement;
            Ok(!lease.Restore(null) && system.Read()==replacement && !lease.Pending,"do not overwrite another client's proxy");
            system.FailNext=true;
            Ok(Rejected(()=>lease.Acquire(17890,v=>{})) && system.Read().Same(replacement) && !lease.Pending,"rollback after simulated failed write");
            system.Current=new ProxyState{Flags=5,Server="",Bypass=""};int count=system.Writes;
            Ok(Rejected(()=>lease.Acquire(17890,v=>{})) && !lease.Pending && system.Writes==count,"PAC rejected before any change");
            system.Current=new ProxyState{Flags=9,Server="",Bypass=""};
            lease.Acquire(17890,v=>{});
            Ok(lease.Restore(null) && system.Current.Flags==9,"automatic detection flag restored");
            var cfg=Fixture();store.Put("settings",cfg);cfg.Primary="C";store.Put("settings",cfg);
            var loaded=store.Get<Config>("settings");loaded.Validate();
            Ok(loaded.Primary=="C" && loaded.Items.Count==8,"atomic encrypted settings roundtrip");
            store.Remove("settings");
            Directory.Delete(store.Root,false);
        }
    }
}
