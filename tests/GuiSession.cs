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
        public Task TestFollow(){ticks=1;return Tick();}
        public Task LoadTest() {return ReadCatalog(false);}
    }
    internal static partial class Tests {
        static void WaitFor(Func<bool> done,string what) {
            var timer=System.Diagnostics.Stopwatch.StartNew();
            while(!done() && timer.ElapsedMilliseconds<15000){Pump();Thread.Sleep(20);}
            if(!done())throw new Exception("Timeout: "+what);
        }
        // Explicit opt-in only: exercise the actual selector and delay endpoint, not a fixture.
        static void PickerSmoke(Catalog data,Config c,string source,string title) {
            var line=c.Sources.Single(x=>x.Title==source);
            var node=data.List(line.Id).Single(x=>x.Title==title);
            c.Port=GetPort();c.Primary=line.Id;c.Choices[line.Id]=node.Id;
            if(Application.Current==null)new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
            SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(Dispatcher.CurrentDispatcher));
            var fake=new MemoryProxy();
            var desk=new Desk(new LocalStore(Path.Combine(root,"probe-ui")),fake,true);
            try {
                desk.Populate(c,data);
                WithModal(()=>Click(desk.B("PickProxy")),"ProxyPicker",d=>{
                    var feedback=Find<TextBlock>(d,"ProxyFeedback");
                    Ok(feedback.Text.Contains(title) && feedback.Text.Contains(source),"requested node is preselected");
                    Click(Find<Button>(d,"ProxyApply"));WaitFor(()=>!d.IsVisible || feedback.Text.Contains("未切换"),"real node check");
                    if(d.IsVisible)throw new Exception(feedback.Text);
                });
                WaitFor(()=>desk.UI<Grid>("Shell").IsEnabled,"selector start");
                Ok(desk.TestRunning && desk.TestActive.Primary==line.Id && desk.TestActive.Choices[line.Id]==node.Id &&
                    fake.Writes==1,"real picker probe and isolated launch / mock system: "+desk.B("TestNode").Content);
                Click(desk.B("Power"));
            } finally {desk.Cleanup();desk.W.Close();}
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
                Action<int,int> setNet=(scope,port)=>WithModal(()=>Click(desk.B("Preferences")),"PreferencesDialog",d=>{
                    Find<ComboBox>(d,"Scope").SelectedIndex=scope;
                    Find<TextBox>(d,"Port").Text=port.ToString();
                    Click(Find<Button>(d,"ApplyOptions"));
                });
                setNet(1,GetPort());
                Click(desk.B("Power"));WaitFor(()=>desk.UI<Grid>("Shell").IsEnabled,"local launch");
                Ok(desk.TestRunning && !desk.TestActive.SystemMode && fake.Writes==2,"local-only start");
                Click(desk.B("Power"));
                Ok(!desk.TestRunning && fake.Writes==2,"local-only stop never writes proxy");
                using(var occupied=new MockRoute("A")){
                    setNet(1,occupied.Port);Click(desk.B("Power"));
                    WaitFor(()=>desk.UI<Grid>("Shell").IsEnabled,"collision check");
                    Ok(!desk.TestRunning && fake.Writes==2 && desk.UI<TextBlock>("Message").Text.Contains("占用"),"occupied port rejected without takeover");
                }
                var refresh=desk.LoadTest();WaitFor(()=>refresh.IsCompleted,"reread");
                Ok(desk.CatalogData.List(c.Keys[1]).Length>0 && desk.Draft.Items[0].Value=="domain.invalid","manual reload keeps local rules");
                setNet(0,GetPort());
                Click(desk.B("Power"));WaitFor(()=>desk.UI<Grid>("Shell").IsEnabled,"auto-resume launch");
                int writes=fake.Writes;
                Action followTick=()=>{var step=desk.TestFollow();WaitFor(()=>step.IsCompleted,"follow");};
                using(var other=new MockRoute("Y")){
                    fake.Current=new ProxyState{Flags=3,Server="127.0.0.1:"+other.Port,Bypass=""};
                    followTick();followTick();
                    Ok(desk.TestRunning && fake.Writes==writes && desk.UI<TextBlock>("State").Text=="等待恢复","yield without proxy writes or engine shutdown");
                    using(var dest=new MockRoute("D",true))
                    using(var sock=Connect(desk.TestActive.Port,"127.0.0.1:"+dest.Port,"D")){}
                }
                for(int i=0;i<6;i++)followTick();
                Ok(fake.Writes==writes+1 && desk.TestRunning,"dead upstream automatic recovery");
                fake.Current=new ProxyState{Flags=5,Server="",Bypass=""};
                followTick();followTick();
                Ok(fake.Writes==writes+1,"PAC preserved");
                fake.Current=new ProxyState{Flags=1,Server="",Bypass=""};
                followTick();followTick();
                Ok(fake.Writes==writes+2 && desk.TestRunning,"disabled proxy automatic recovery");
                var old=desk.TestActive;
                var key=old.Keys.First(k=>k!=old.Primary && !old.Sources.Single(s=>s.Id==k).IsPreset);
                var node=data.Current(old,key);
                fake.Current=before;followTick();
                WithModal(()=>Click(desk.B("PickProxy")),"ProxyPicker",d=>{
                    var search=Find<TextBox>(d,"ProxyFind");var list=Find<ListBox>(d,"ProxyList");
                    var apply=Find<Button>(d,"ProxyApply");var check=Find<Button>(d,"ProxyCheck");
                    var take=Find<CheckBox>(d,"ProxyTake");
                    Ok(take.IsVisible && take.IsChecked!=true,"takeover opt-in only");
                    search.Text="unavailable-99d7a40b";
                    Ok(!apply.IsEnabled && list.Items.Count==0,"empty search cannot activate");
                    search.Text=old.Name(key)+" "+node.Title;Pump();
                    Ok(list.Items.Count>0 && apply.IsEnabled,"search across source and node");
                    DrawWindow(d,"picker",738,545);
                    desk.CheckFixture=cfg=>{throw new Exception("fake timeout");};
                    Click(apply);WaitFor(()=>apply.IsEnabled,"test failure");
                    Ok(desk.TestActive==old && desk.Draft.Primary==old.Primary && fake.Writes==writes+2 &&
                        Find<TextBlock>(d,"ProxyFeedback").Text.Contains("未切换"),"unreachable node leaves active route and proxy intact");
                    desk.CheckFixture=cfg=>cfg.Primary==key && cfg.Choices[key]==node.Id && cfg.Items.Count==0?"123 ms":"unexpected";
                    Click(check);WaitFor(()=>apply.IsEnabled,"test only");
                    Ok(desk.TestActive==old && fake.Writes==writes+2 && Find<TextBlock>(d,"ProxyFeedback").Text.Contains("123 ms"),
                        "isolated test does not activate route");
                    take.IsChecked=true;Click(apply);WaitFor(()=>!d.IsVisible,"commit checked node");
                });
                WaitFor(()=>desk.UI<Grid>("Shell").IsEnabled,"picker apply");
                Ok(desk.TestActive.Primary==key && desk.TestActive.Choices[key]==node.Id && desk.TestActive.Items.Count==old.Items.Count &&
                    store.Get<Config>("universal").Primary==key,"picker hot reload saves selected node and retains rules");
                Ok(fake.Writes==writes+3 && fake.Current.Server=="127.0.0.1:"+desk.TestActive.Port,"confirmed one-time takeover");
                writes++;
                fake.Current=before;followTick();Click(desk.B("Power"));followTick();
                Ok(fake.Current.Same(before) && !desk.TestRunning && fake.Writes==writes+2,"manual stop cancels recovery");
            } finally {
                desk.Cleanup();desk.W.Close();
                SynchronizationContext.SetSynchronizationContext(original);
            }
        }
    }
}
