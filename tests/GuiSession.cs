using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;

namespace SwitchDesk {
    internal partial class Desk {
        public bool TestRunning {get{return Running;}}
        public Config TestActive {get{return active;}}
        public Task TestChange(string key) {return Choose(key,false);}
        public void TestSyncActions() {SetActions(null);}
        public Task TestRemoveBoardRule(string kind,string value) {return RemoveBoardRule(kind,value);}
        public Task SampleNow(){return Tick();}
        public Task LoadTest() {return ReadCatalog(false);}
    }
    internal static partial class Tests {
        static void WaitFor(Func<bool> done,string what) {
            var timer=System.Diagnostics.Stopwatch.StartNew();
            while(!done() && timer.ElapsedMilliseconds<15000){Pump();Thread.Sleep(20);}
            if(!done())throw new Exception("Timeout: "+what);
        }
        static void UiSession(Catalog data,Config c) {
            var original=SynchronizationContext.Current;
            SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(Dispatcher.CurrentDispatcher));
            var store=new LocalStore(Path.Combine(root,"gui"));
            var fake=new MemoryProxy();var before=fake.Read();
            var desk=new Desk(store,fake,true);
            c.Port=GetPort();string alt=c.Keys.Last(k=>k!=c.Primary);
            desk.Populate(c,data);desk.SelectTab(1);
            try {
                Click(desk.B("Power"));WaitFor(()=>desk.UI<Grid>("Shell").IsEnabled,"WPF launch");
                Ok(desk.TestRunning && fake.Current.Server=="127.0.0.1:"+c.Port && fake.Writes==1,"WPF Power to real engine and mock Windows ("+desk.UI<TextBlock>("Message").Text+")");
                using(var direct=new MockRoute("D",true))
                using(var sock=Connect(c.Port,"127.0.0.1:"+direct.Port,"D")) {
                    Thread.Sleep(120);
                    var poll=desk.SampleNow();WaitFor(()=>poll.IsCompleted,"snapshot");
                    desk.UpdateBoard();
                    Ok(desk.meter.Sum("D")>=8097 && desk.UI<DataGrid>("Traffic").Items.Count==1,"UI populated from live local-only traffic");
                    Draw(desk,"local-traffic");
                    var sw=desk.TestChange(alt);WaitFor(()=>sw.IsCompleted,"quick switch");
                    Ok(desk.TestActive.Primary==alt && fake.Writes==1,"live master route switch, no second Windows write");
                }
                desk.UI<ComboBox>("Action").SelectedIndex=2;
                desk.UI<TextBox>("Input").Text="domain.invalid";Click(desk.B("Add"));
                Click(desk.B("Save"));WaitFor(()=>desk.UI<Grid>("Shell").IsEnabled,"save rules");
                Ok(desk.TestActive.Items.First().To==c.Keys[0] && desk.TestActive.Items.First().Value=="domain.invalid","apply WPF rule to running core");
                var parent=desk.Draft.Sources.First(s=>!s.IsPreset && !s.LocalPort && desk.CatalogData.List(s.Id).Length>0);
                var pNodes=desk.CatalogData.List(parent.Id);
                var livePreset=new Source{Id="plive1",Kind="preset",Parent=parent.Id,Title="热切预设"};
                desk.Draft.Upsert(livePreset);
                desk.Draft.Choices[livePreset.Id]=pNodes[pNodes.Length>1?1:0].Id;
                desk.CatalogData.LoadPreset(livePreset);
                desk.TestSyncActions();
                Click(desk.B("Save"));WaitFor(()=>desk.UI<Grid>("Shell").IsEnabled,"save live preset");
                var psw=desk.TestChange(livePreset.Id);WaitFor(()=>psw.IsCompleted,"preset hot switch");
                Ok(desk.TestActive.Primary==livePreset.Id && fake.Writes==1,"live preset switch hot-reloads without extra proxy write");
                desk.SelectTab(1);desk.UpdateBoard();
                var tgrid=desk.UI<DataGrid>("Traffic");tgrid.SelectedIndex=0;
                desk.UI<ComboBox>("BoardTarget").SelectedIndex=Array.IndexOf(desk.Draft.Targets,livePreset.Id);
                Click(desk.B("DirectApp"));WaitFor(()=>desk.UI<Grid>("Shell").IsEnabled,"board live app rule");
                Ok(desk.UI<RadioButton>("Tab1").IsChecked==true && desk.TestActive.Items.First().Kind=="app" &&
                   desk.TestActive.Items.First().Value=="tests.exe" && desk.TestActive.Items.First().To==livePreset.Id && fake.Writes==1,
                   "traffic board live app rule hot-reloads on same tab without proxy write");
                var rm=desk.TestRemoveBoardRule("app","tests.exe");WaitFor(()=>rm.IsCompleted,"board remove rule");
                Ok(!desk.TestActive.Items.Any(x=>x.Kind=="app" && x.Value=="tests.exe") && fake.Writes==1,
                   "traffic board rule removal hot-reloads without extra proxy write");
                Click(desk.B("Power"));
                Ok(!desk.TestRunning && fake.Current.Same(before) && fake.Writes==2,"WPF stop restores test state");
                desk.UI<ComboBox>("Scope").SelectedIndex=1;
                desk.UI<TextBox>("Port").Text=GetPort().ToString();
                Click(desk.B("Power"));WaitFor(()=>desk.UI<Grid>("Shell").IsEnabled,"local launch");
                Ok(desk.TestRunning && !desk.TestActive.SystemMode && fake.Writes==2,"local-only start");
                Click(desk.B("Power"));
                Ok(!desk.TestRunning && fake.Writes==2,"local-only stop never writes proxy");
                using(var occupied=new MockRoute("A")){
                    desk.UI<TextBox>("Port").Text=occupied.Port.ToString();Click(desk.B("Power"));
                    WaitFor(()=>desk.UI<Grid>("Shell").IsEnabled,"collision check");
                    Ok(!desk.TestRunning && fake.Writes==2 && desk.UI<TextBlock>("Message").Text.Contains("占用"),"occupied port rejected without takeover");
                }
                var refresh=desk.LoadTest();WaitFor(()=>refresh.IsCompleted,"reread");
                Ok(desk.CatalogData.List(c.Keys[1]).Length>0 && desk.Draft.Items[0].Value=="domain.invalid","manual reload keeps local rules");
            } finally {
                desk.Cleanup();desk.W.Close();
                SynchronizationContext.SetSynchronizationContext(original);
            }
        }
    }
}
