using System;
using System.Windows;
using System.Threading;
namespace SwitchDesk {
    internal static class Program {
        internal const string MutexId=@"Local\VPN-switch-Desk-1308";
        const string ShowId=MutexId+"-show";
        static bool RequestShow() {
            try {using(var signal=EventWaitHandle.OpenExisting(ShowId)){return signal.Set();}}
            catch(WaitHandleCannotBeOpenedException){return false;}
            catch(UnauthorizedAccessException){return false;}
        }
        [STAThread]
        static int Main(string[] args) {
            Embedded.Init();
            System.Net.ServicePointManager.SecurityProtocol=System.Net.SecurityProtocolType.SystemDefault;
            if(args.Length>0 && args[0]=="--watch")return Lease.WatchMain(args);
            using(var mutex=new Mutex(false,MutexId)) {
                try {if(!mutex.WaitOne(0)){
                    if(args.Length==1 && args[0]==LoginShortcut.Argument)return 0;
                    if(args.Length==0 && RequestShow())return 0;
                    MessageBox.Show("VPN-switch 已在运行。请从任务栏或通知区域打开，先停止分流再恢复。","VPN-switch");return 0;
                }}catch(AbandonedMutexException){}
                Desk main=null;
                try {
                    var data=LocalStore.User();
                    var os=new WindowsProxy();
                    if(args.Length==1 && args[0]=="--restore") {
                        bool restored=new Lease(data,os).Restore(null);
                        MessageBox.Show(restored?"已恢复原来的系统代理。":"没有待恢复的代理，或系统代理已被切换。未改动当前设置。","VPN-switch");
                        return 0;
                    }
                    var application=new Application();
                    main=new Desk(data,os,false);
                    application.SessionEnding+=(s,e)=>main.Cleanup();
                    using(var signal=new EventWaitHandle(false,EventResetMode.AutoReset,ShowId)) {
                        var watch=ThreadPool.RegisterWaitForSingleObject(signal,(state,timedOut)=>{
                            if(!application.Dispatcher.HasShutdownStarted)
                                application.Dispatcher.BeginInvoke(new Action(main.RestoreWindow));
                        },null,Timeout.Infinite,false);
                        try {return application.Run(main.W);}
                        finally {watch.Unregister(null);}
                    }
                } catch(Exception ex) {
                    MessageBox.Show("操作未完成。请检查本机权限或运行「恢复系统代理.cmd」。\n"+ex.Message,"VPN-switch",MessageBoxButton.OK,MessageBoxImage.Warning);
                    return 1;
                } finally {
                    if(main!=null)main.Cleanup();
                    mutex.ReleaseMutex();
                }
            }
        }
    }
}
