using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Diagnostics;

namespace SwitchDesk {
    internal static partial class Tests {
        static int n;
        static readonly string root=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"run");
        static void Ok(bool pass,string label) {
            if(!pass)throw new Exception("FAIL "+label);
            Console.WriteLine("PASS "+(++n)+" "+label);
        }
        [STAThread]
        static int Main(string[] args) {
            try {
                Directory.CreateDirectory(root);
                var now=new WindowsProxy().Read();
                Console.WriteLine("Read-only Windows proxy: "+now.Describe()+" flags="+now.Flags+" exceptions-length="+now.Bypass.Length);
                Embedded.Init();
                var c=Config.Defaults();
                var catalog=Catalog.Load(c); catalog.Migrate(c,false); c.Validate();
                if(args.Length==3 && args[0]=="--probe-node") {
                    PickerSmoke(catalog,c,args[1],args[2]);
                    Ok(now.Same(new WindowsProxy().Read()),"actual Windows proxy unchanged");
                    return 0;
                }
                Console.WriteLine("Automatically discovered: "+c.Sources.Count+" lines / available nodes: "+string.Join("/",c.Keys.Select(k=>catalog.List(k).Length)));
                foreach(var line in c.Sources)if(catalog.Problems.ContainsKey(line.Id))Console.WriteLine("Problem "+line.Kind+" "+catalog.Problems[line.Id]);
                if(!string.IsNullOrEmpty(catalog.SyncWarning))Console.WriteLine(catalog.SyncWarning);
                Ok(c.Sources.Count>=3 && c.Choices.Count>=3,"installed client auto-import with embedded parser");
                Ok(c.Keys.All(k=>catalog.Current(c,k)!=null),"node selected per source");
                if(args.Contains("--compare-v1")){LegacyCheck(c,catalog);return 0;}
                Visual(catalog,c.Copy());
                if(args.Contains("--visual"))return 0;
                LoginChecks(catalog,c.Copy());
                Policies(catalog);
                Recovery();
                Universal(c,catalog);
                Dialogs(c.Copy());
                c.Port=GetPort();
                using(var core=new Engine(Path.Combine(root,"core"))) {
                    var data=core.Pack(c,catalog.ReadSelected(c,c.Keys));
                    core.Check(data);
                    Ok(true,"real three-node in-memory config -t");
                    core.Start(c.Port,data);
                    Ok(core.OwnsPort(),"port bound by isolated core");
                    Console.WriteLine("Control: "+core.Request("GET","/version",null,3000));
                    core.Reload(data);
                    Ok(core.OwnsPort(),"hot update over verified pipe");
                    var r=core.Request("GET","/connections",null,1500);
                    Ok(r.Contains("uploadTotal"),"connection stats");
                }
                Routing();
                UiSession(catalog,c.Copy());
                WindowChecks(catalog,c.Copy());
                Ok(now.Same(new WindowsProxy().Read()),"actual Windows proxy unchanged");
                Console.WriteLine("ALL PASSED: "+n);return 0;
            } catch(Exception ex) {Console.Error.WriteLine(ex);return 1;}
        }
        static Config Fixture() {
            var c=Config.Defaults();c.SyncClients=false;
            foreach(string k in new[]{"A","B","C"})c.Upsert(new Source{Id=k,Title="Testing "+k,Kind="http",Port=19000+(int)k[0]});
            c.Primary="B";return c;
        }
        static int GetPort() {return Engine.FreePort();}
    }
}
