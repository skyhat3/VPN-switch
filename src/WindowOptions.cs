using System;
using System.ComponentModel;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;

namespace SwitchDesk {
    public sealed class WindowOptions {
        // 0 = tray, 1 = taskbar, 2 = quit.
        public int CloseAction {get;set;}
        public bool MinToTray {get;set;}
        public bool HideOnStart {get;set;}
        public bool ConfirmExit {get;set;}
        public WindowOptions(){ConfirmExit=true;}
    }

    internal partial class Desk {
        WindowOptions windowOptions;
        bool preferencesOpen,exitRequested,taskbarRequested;
#if CHECKS
        internal bool TestTray;
        internal Func<string,bool> TestConfirm;
#endif
        bool CanHide {
            get {
#if CHECKS
                if(test)return TestTray;
#endif
                return tray!=null && tray.Visible;
            }
        }
        void LoadWindowOptions() {
            try {windowOptions=store.Get<WindowOptions>("window");}
            catch {windowOptions=null;}
            if(windowOptions==null || windowOptions.CloseAction<0 || windowOptions.CloseAction>2)
                windowOptions=new WindowOptions();
        }
        void RemoveTray() {
            var old=tray;tray=null;
            if(old!=null)try{old.Visible=false;old.Dispose();}catch {}
        }
        internal void RestoreWindow() {
            if(closing)return;
            var modal=W.OwnedWindows.OfType<Window>().LastOrDefault(x=>x.IsVisible);
            if(modal!=null){modal.Activate();return;}
            Show();
        }
        void BackgroundWindow(bool toTray) {
            if(closing)return;
            if(toTray && CanHide) {W.Hide();return;}
            // An explicit taskbar choice wins over the ordinary minimize-button preference.
            taskbarRequested=true;
            try {W.WindowState=WindowState.Minimized;}
            finally {taskbarRequested=false;}
        }
        void HookWindowActions() {
            W.Closing+=OnWindowClosing;
            W.StateChanged+=(s,e)=>{
                if(closing || taskbarRequested || W.WindowState!=WindowState.Minimized ||
                   !windowOptions.MinToTray || !CanHide)return;
                W.Dispatcher.BeginInvoke(new Action(()=>{
                    if(!closing && W.WindowState==WindowState.Minimized && CanHide)W.Hide();
                }));
            };
        }
        void RequestExit() {
            if(closing || exitRequested || preferencesOpen || picking)return;
            if(!W.IsVisible || W.WindowState==WindowState.Minimized)Show();
            exitRequested=true;
            try {W.Close();}
            finally {exitRequested=false;}
        }
        bool ConfirmClose(string message) {
#if CHECKS
            if(test)return TestConfirm!=null && TestConfirm(message);
#endif
            return Ask(message);
        }
        void OnWindowClosing(object sender,CancelEventArgs e) {
            if(closing)return;
            e.Cancel=true;
            if(preferencesOpen || picking)return;
            if(!exitRequested && windowOptions.CloseAction!=2) {
                bool hide=windowOptions.CloseAction==0;
                // WPF does not permit changing visibility during a pending close.
                W.Dispatcher.BeginInvoke(new Action(()=>BackgroundWindow(hide)));
                return;
            }
            if(busy){Note("请先完成当前操作再退出。",true);return;}
            if(dirty || (Running && windowOptions.ConfirmExit)) {
                string reason=(dirty?"未保存的更改将丢失。":"")+(Running?"退出将停止分流并断开现有连接。":"");
                if(!ConfirmClose(reason+"\n\n确定退出 VPN-switch 吗？"))return;
            }
            if(!Stop(true))return;
            timer.Stop();closing=true;RemoveTray();e.Cancel=false;
        }
        void OpenPreferences() {
            if(busy || closing || preferencesOpen || picking)return;
            var dialog=Dialog("VPN-switch · 设置",524,586);
            dialog.Name="PreferencesDialog";
            Grid form;
            using(var stream=Assembly.GetExecutingAssembly().GetManifestResourceStream("Preferences.xaml"))
                form=(Grid)XamlReader.Load(stream);
            dialog.Content=form;
            var choice=(ComboBox)form.FindName("CloseChoice");
            var hint=(TextBlock)form.FindName("CloseHint");
            var note=(TextBlock)form.FindName("PreferencesNote");
            var login=(CheckBox)form.FindName("LoginOption");
            var loginHint=(TextBlock)form.FindName("LoginHint");
            var useCurrent=(Button)form.FindName("UseCurrent");
            LoginShortcut entry=null;
            string previous=null;
            bool rebind=false;
            try {
                string folder=test?System.IO.Path.Combine(store.Root,"startup-test"):
                    Environment.GetFolderPath(Environment.SpecialFolder.Startup,Environment.SpecialFolderOption.DoNotVerify);
                entry=new LoginShortcut(folder,Assembly.GetExecutingAssembly().Location);
                previous=entry.Target();
                login.IsChecked=previous!=null;
                if(previous!=null && !entry.IsCurrent(previous)) {
                    loginHint.ToolTip=previous;
                    Action update=()=>{
                        bool on=login.IsChecked==true;
                        useCurrent.Visibility=on && !rebind?Visibility.Visible:Visibility.Collapsed;
                        loginHint.Text=!on?"保存后关闭开机启动。":rebind?"保存后改用当前版本，只打开主窗口。":"启动项仍指向旧路径，只打开主窗口。";
                    };
                    update();
                    useCurrent.Click+=(s,e)=>{rebind=true;update();};
                    login.Click+=(s,e)=>{rebind=login.IsChecked==true;update();};
                }
            } catch(Exception ex) {
                login.IsEnabled=false;login.IsChecked=null;loginHint.Text="启动项不可用，悬停查看原因。";loginHint.ToolTip=ex.Message;
            }
            var minimize=(CheckBox)form.FindName("MinToTray");
            var start=(CheckBox)form.FindName("HideOnStart");
            var confirm=(CheckBox)form.FindName("ConfirmExit");
            choice.ItemsSource=new[]{"收至系统托盘（默认）","最小化到任务栏","退出并恢复代理"};
            var tips=new[]{"隐藏窗口，保持分流和流量统计。","保留任务栏图标，分流和流量统计继续运行。","停止分流并退出，尝试恢复原系统代理。"};
            choice.SelectionChanged+=(s,e)=>{if(choice.SelectedIndex>=0)hint.Text=tips[choice.SelectedIndex];};
            choice.SelectedIndex=windowOptions.CloseAction;
            minimize.IsChecked=windowOptions.MinToTray;
            start.IsChecked=windowOptions.HideOnStart;
            confirm.IsChecked=windowOptions.ConfirmExit;
            if(!CanHide)note.Text="托盘不可用，关闭时将用任务栏代替托盘。";
            bool quit=false;
            ((Button)form.FindName("ExitNow")).Click+=(s,e)=>{quit=true;dialog.Close();};
            ((Button)form.FindName("ApplyOptions")).Click+=(s,e)=>{
                var next=new WindowOptions{CloseAction=choice.SelectedIndex,MinToTray=minimize.IsChecked==true,
                    HideOnStart=start.IsChecked==true,ConfirmExit=confirm.IsChecked==true};
                bool changeLogin=login.IsEnabled && (rebind || (login.IsChecked==true)!=(previous!=null));
                try {
                    if(changeLogin && !string.Equals(entry.Target(),previous,StringComparison.OrdinalIgnoreCase))
                        throw new InvalidOperationException("启动项已变化，请重新打开设置。");
                    store.Put("window",next);
                    if(changeLogin) {
                        try {entry.Set(login.IsChecked==true,rebind?previous:null);}
                        catch {store.Put("window",windowOptions);throw;}
                    }
                } catch(Exception ex) {
                    note.Text="保存失败："+ex.Message;note.ToolTip=ex.Message;note.Foreground=Red;return;
                }
                windowOptions=next;
                dialog.DialogResult=true;
            };
            preferencesOpen=true;
            bool saved;
            try {saved=dialog.ShowDialog()==true;}
            finally {preferencesOpen=false;}
            if(quit)RequestExit();
            else if(saved)Note("窗口设置已保存。"+(dirty?"分流设置仍有未应用的更改。":"当前分流状态未改变。"),false);
        }
    }
}
