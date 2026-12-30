using System;
using System.IO;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace SwitchDesk {
    internal partial class Desk {
        public WindowOptions OptionsForTest {get{return windowOptions;}}
        public void TestWindowHooks() {TestTray=true;HookWindowActions();}
        public void TestExit() {RequestExit();}
    }

    internal static partial class Tests {
        static void WindowChecks(Catalog catalog,Config cfg) {
            var original=SynchronizationContext.Current;
            SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(Dispatcher.CurrentDispatcher));
            var store=new LocalStore(Path.Combine(root,"windows-"+Guid.NewGuid().ToString("N")));
            var fake=new MemoryProxy();var before=fake.Read();
            var desk=new Desk(store,fake,true);
            var w=desk.W;
            bool closed=false;
            w.Closed+=(s,e)=>closed=true;
            cfg.Port=GetPort();cfg.SystemMode=true;
            desk.Populate(cfg,catalog);desk.TestWindowHooks();
            w.ShowActivated=false;w.ShowInTaskbar=false;w.Opacity=0;w.WindowStartupLocation=WindowStartupLocation.Manual;
            w.Left=-5000;w.Top=-5000;
            try {
                w.Show();Pump();
                Ok(desk.OptionsForTest.CloseAction==0 && desk.OptionsForTest.ConfirmExit && !desk.OptionsForTest.HideOnStart && desk.OptionsForTest.Theme=="system",
                    "default close to tray, normal foreground launch, confirm before quitting active route, system theme");
                desk.ApplyTheme("light");
                Action<Action<Window>> options=act=>WithModal(()=>Click(desk.B("Preferences")),"PreferencesDialog",act);
                options(d=>{
                    DrawWindow(d,"window-options",532,680);
                    Ok(Find<ComboBox>(d,"Scope").IsEnabled && Find<TextBox>(d,"Port").IsEnabled && Find<Button>(d,"PickCore").IsEnabled,
                        "network and core options editable when stopped");
                    Find<CheckBox>(d,"LoginOption").IsChecked=true;
                    Find<ComboBox>(d,"CloseChoice").SelectedIndex=2;
                    Click(Find<Button>(d,"ThemeDark"));
                    Ok(Theme.IsDark,"theme switch live-previews dark mode");
                    DrawWindow(d,"window-options-dark",532,680);
                    Click(Find<Button>(d,"DiscardOptions"));
                });
                Ok(!Theme.IsDark,"discard reverts previewed theme");
                var login=new LoginShortcut(Path.Combine(store.Root,"startup-test"),System.Reflection.Assembly.GetExecutingAssembly().Location);
                Ok(desk.OptionsForTest.CloseAction==0 && desk.OptionsForTest.Theme=="system" && !File.Exists(store.FileName("window")) &&
                    login.Target()==null,"cancel leaves preferences, theme and login unchanged");
                bool guard=catalog.Guard;
                catalog.Guard=true;
                Click(desk.B("Power"));WaitFor(()=>desk.UI<Grid>("Shell").IsEnabled,"preferences test running");
                catalog.Guard=guard;
                Ok(desk.TestRunning && desk.UI<TextBlock>("Message").Text.Contains("代理守护"),"one-click start with non-modal conflict notice");
                Ok(desk.TestRunning && w.IsVisible && fake.Writes==1,"started isolated core with visible window");
                var active=desk.TestActive;var meter=desk.meter;
                w.Close();Pump();
                Ok(!closed && !w.IsVisible && desk.TestActive==active && desk.meter==meter && fake.Writes==1,"close to tray keeps core, meter and ownership");
                using(var dest=new MockRoute("D",true))
                using(var sock=Connect(active.Port,"127.0.0.1:"+dest.Port,"D")){}
                desk.RestoreWindow();Pump();
                Ok(w.IsVisible && !closed,"restore hidden window");
                var prior=File.ReadAllBytes(store.FileName("universal"));
                options(d=>{
                    Find<CheckBox>(d,"LoginOption").IsChecked=true;
                    Click(Find<Button>(d,"ApplyOptions"));
                });
                Ok(login.IsCurrent(login.Target()) && fake.Writes==1,"settings enables login without proxy change");
                options(d=>{
                    Find<CheckBox>(d,"LoginOption").IsChecked=false;
                    Click(Find<Button>(d,"ApplyOptions"));
                });
                Ok(login.Target()==null,"settings disables login shortcut");
                string oldPath=Path.Combine(store.Root,"previous.exe");
                File.Copy(System.Reflection.Assembly.GetExecutingAssembly().Location,oldPath);
                var previous=new LoginShortcut(Path.Combine(store.Root,"startup-test"),oldPath);
                previous.Set(true);
                options(d=>{
                    DrawWindow(d,"settings-upgrade",532,656);
                    Ok(!Find<ComboBox>(d,"Scope").IsEnabled && !Find<TextBox>(d,"Port").IsEnabled && !Find<Button>(d,"PickCore").IsEnabled,
                        "network and core options locked while running");
                    Click(Find<Button>(d,"UseCurrent"));
                    Click(Find<Button>(d,"DiscardOptions"));
                });
                Ok(previous.IsCurrent(login.Target()),"cancel preserves previous startup path");
                options(d=>{
                    Click(Find<Button>(d,"UseCurrent"));
                    Click(Find<Button>(d,"ApplyOptions"));
                });
                Ok(login.IsCurrent(login.Target()) && fake.Writes==1,"explicit startup path upgrade");
                File.Delete(oldPath);
                options(d=>{
                    Ok(Find<CheckBox>(d,"LoginOption").IsChecked==true,"settings reopen with updated login shortcut");
                    Find<CheckBox>(d,"LoginOption").IsChecked=false;
                    Find<ComboBox>(d,"CloseChoice").SelectedIndex=1;
                    Find<CheckBox>(d,"MinToTray").IsChecked=true;
                    Find<CheckBox>(d,"HideOnStart").IsChecked=true;
                    Click(Find<Button>(d,"ThemeDark"));
                    Click(Find<Button>(d,"ApplyOptions"));
                });
                var again=new Desk(store,fake,true);
                var saved=again.OptionsForTest;again.W.Close();
                Ok(saved.CloseAction==1 && saved.MinToTray && saved.HideOnStart && saved.ConfirmExit && saved.Theme=="dark" &&
                    System.Linq.Enumerable.SequenceEqual(prior,File.ReadAllBytes(store.FileName("universal"))) &&
                    desk.TestActive==active && fake.Writes==1,"window and theme settings persist separately, no routing reload");
                w.Close();Pump();
                Ok(w.IsVisible && w.WindowState==WindowState.Minimized && !closed,"close-to-taskbar independent of minimize preference");
                desk.RestoreWindow();Pump();w.WindowState=WindowState.Minimized;Pump();
                Ok(!w.IsVisible && desk.TestRunning,"minimize button hides to tray when selected");
                desk.RestoreWindow();Pump();
                options(d=>{
                    Find<ComboBox>(d,"CloseChoice").SelectedIndex=0;
                    Click(Find<Button>(d,"ApplyOptions"));
                });
                desk.TestTray=false;w.Close();Pump();
                Ok(w.IsVisible && w.WindowState==WindowState.Minimized && desk.TestRunning,"missing tray safely falls back to taskbar");
                desk.TestTray=true;desk.RestoreWindow();Pump();
                Click(desk.B("Power"));
                var savedProxy=fake.Read();
                fake.Current=new ProxyState{Flags=5,Server="",Bypass=""};
                Click(desk.B("Power"));WaitFor(()=>desk.UI<Grid>("Shell").IsEnabled,"PAC startup rejection");
                Ok(!desk.TestRunning && w.IsVisible && fake.Writes==2 && desk.UI<TextBlock>("Message").Text.Contains("PAC"),
                    "PAC still blocks takeover with inline error and no proxy write");
                fake.Current=savedProxy;
                desk.CheckFixture=cfg1=>"30 ms";
                WithModal(()=>Click(desk.B("PickProxy")),"ProxyPicker",d=>{
                    Click(Find<Button>(d,"ProxyApply"));WaitFor(()=>!d.IsVisible,"checked startup");
                });
                WaitFor(()=>desk.UI<Grid>("Shell").IsEnabled,"background start");
                Ok(desk.TestRunning && !w.IsVisible && fake.Writes==3,"successful manual start hides only when requested");
                desk.RestoreWindow();Pump();
                int prompts=0;desk.TestConfirm=msg=>{prompts++;return false;};
                desk.TestExit();Pump();
                Ok(prompts==1 && !closed && desk.TestRunning && fake.Writes==3,"cancelling exit preserves active session");
                desk.TestConfirm=msg=>true;
                options(d=>Click(Find<Button>(d,"ExitNow")));Pump();
                Ok(closed && !desk.TestRunning && fake.Writes==4 && fake.Read().Same(before),"settings exit bypasses minimize and restores mock proxy");
                var exitDesk=new Desk(store,fake,true);exitDesk.TestWindowHooks();
                bool exited=false;exitDesk.W.Closed+=(s,e)=>exited=true;
                WithModal(()=>Click(exitDesk.B("Preferences")),"PreferencesDialog",d=>{
                    Find<ComboBox>(d,"CloseChoice").SelectedIndex=2;
                    Click(Find<Button>(d,"ApplyOptions"));
                });
                exitDesk.W.Close();Pump();
                Ok(exited,"direct exit when close action set to quit");
            } finally {
                desk.Cleanup();if(!closed)w.Close();
                SynchronizationContext.SetSynchronizationContext(original);
            }
        }
    }
}
