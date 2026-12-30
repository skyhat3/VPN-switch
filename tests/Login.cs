using System;
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;

namespace SwitchDesk {
    internal static partial class Tests {
        static void LoginChecks(Catalog data,Config cfg) {
            var store=new LocalStore(Path.Combine(root,"开机 测试 "+Guid.NewGuid().ToString("N")));
            var folder=Path.Combine(store.Root,"startup-test");
            var exe=Assembly.GetExecutingAssembly().Location;
            var entry=new LoginShortcut(folder,exe);
            var fake=new MemoryProxy();
            var desk=new Desk(store,fake,true);
            desk.Populate(cfg,data);
            Action<Desk,Action<Window>> settings=(owner,action)=>
                WithModal(()=>Click(owner.B("Preferences")),"PreferencesDialog",action);
            Action<bool> toggle=on=>settings(desk,d=>{
                Find<CheckBox>(d,"LoginOption").IsChecked=on;
                Click(Find<Button>(d,"ApplyOptions"));
                if(d.IsVisible)throw new Exception(Find<TextBlock>(d,"PreferencesNote").Text);
            });
            try {
                Ok(desk.W.FindName("LoginStart")==null,"home has no duplicate startup checkbox");
                settings(desk,d=>{
                    var check=Find<CheckBox>(d,"LoginOption");
                    Ok(check.IsEnabled && check.IsChecked==false && !Directory.Exists(folder),"login startup defaults off; read creates nothing");
                });
                toggle(true);
                Ok(entry.IsCurrent(entry.Target()),"settings writes and reads a normal login shortcut in isolated directory");
                Ok(Directory.GetFiles(folder).Length==1 && !desk.TestRunning && fake.Writes==0 && !File.Exists(store.FileName("universal")),
                    "login option does not start routing or save draft");
                Draw(desk,"home-login-enabled",940,628);
                var again=new Desk(store,fake,true);
                try {
                    settings(again,d=>Ok(Find<CheckBox>(d,"LoginOption").IsChecked==true,"new settings window reads existing shortcut"));
                } finally {again.W.Close();}
                entry.Set(true);
                Ok(Directory.GetFiles(folder).Length==1,"repeated enable does not duplicate entry");
                toggle(false);
                Ok(!File.Exists(entry.FileName) && fake.Writes==0,"disable removes only startup shortcut");
                var moved=Path.Combine(store.Root,"旧路径 VPN-switch.exe");
                File.Copy(exe,moved);
                var prior=new LoginShortcut(folder,moved);
                prior.Set(true);
                Ok(!entry.IsCurrent(entry.Target()) && Rejected(()=>entry.Set(true)) && prior.IsCurrent(prior.Target()),
                    "moved installation: no silent replacement");
                toggle(false);toggle(true);
                Ok(entry.IsCurrent(entry.Target()),"toggle off and back on points to current executable");
                toggle(false);
                File.Delete(moved);
                File.WriteAllText(entry.FileName,"not a VPN-switch shortcut");
                Ok(Rejected(()=>entry.Set(true)) && Rejected(()=>entry.Set(false)) &&
                    File.ReadAllText(entry.FileName)=="not a VPN-switch shortcut","foreign startup item never changed");
                File.Delete(entry.FileName);
                Directory.Delete(folder);
                File.WriteAllText(folder,"not a directory");
                settings(desk,d=>{
                    Find<CheckBox>(d,"LoginOption").IsChecked=true;
                    Click(Find<Button>(d,"ApplyOptions"));
                    Ok(d.IsVisible && Find<TextBlock>(d,"PreferencesNote").Text.Contains("失败") && fake.Writes==0,
                        "failed startup registration reports inline without proxy change");
                });
                File.Delete(folder);
                settings(desk,d=>Ok(Find<CheckBox>(d,"LoginOption").IsChecked==false,"failed write leaves login off"));
            } finally {desk.W.Close();}
        }
    }
}
