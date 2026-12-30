using System;
using System.IO;
using System.Runtime.InteropServices;

namespace SwitchDesk {
    // Current-user shortcut, independent of the proxy settings and recovery lease.
    internal sealed class LoginShortcut {
        internal const string Argument="--login";
        const string Description="VPN-switch · 登录后打开主窗口";
        readonly string folder,exe;
        internal LoginShortcut(string folder,string exe) {this.folder=folder;this.exe=exe;}
        internal string FileName {
            get {
                if(string.IsNullOrWhiteSpace(folder))throw new IOException("找不到当前用户的启动文件夹。");
                return Path.Combine(folder,"VPN-switch.lnk");
            }
        }
        internal string Target() {
            string path=FileName;
            if(!File.Exists(path))return null;
            if((File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0)throw Conflict();
            string target=null;
            WithLink(path,link=>{
                if(link.Description!=Description || link.Arguments!=Argument)throw Conflict();
                target=link.TargetPath;
                if(string.IsNullOrEmpty(target))throw Conflict();
            });
            return target;
        }
        static IOException Conflict() {
            return new IOException("启动文件夹有同名快捷方式，未覆盖。请在 shell:startup 中检查 VPN-switch.lnk。");
        }
        internal bool IsCurrent(string path) {return string.Equals(path,exe,StringComparison.OrdinalIgnoreCase);}
        internal void Set(bool enabled,string replaceTarget=null) {
            string target=Target();
            if(!enabled) {
                if(target!=null)File.Delete(FileName);
                if(Target()!=null)throw new IOException("未能移除开机启动快捷方式。");
                return;
            }
            if(IsCurrent(target))return;
            if(target!=null && !string.Equals(target,replaceTarget,StringComparison.OrdinalIgnoreCase))
                throw new IOException("启动项已发生变化，请先取消旧启动项。");
            if(!File.Exists(exe))throw new IOException("当前程序已移动，请从新位置重新打开。");
            Directory.CreateDirectory(folder);
            WithLink(FileName,link=>{
                link.TargetPath=exe;
                link.WorkingDirectory=Path.GetDirectoryName(exe);
                link.Arguments=Argument;
                link.Description=Description;
                link.WindowStyle=1;
                link.Save();
            });
            if(!IsCurrent(Target()))throw new IOException("未能确认启动项，请检查启动文件夹。");
        }
        static void WithLink(string path,Action<dynamic> action) {
            object shell=null,shortcut=null;
            try {
                shell=Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell",true));
                shortcut=((dynamic)shell).CreateShortcut(path);
                action(shortcut);
            } finally {
                if(shortcut!=null)Marshal.FinalReleaseComObject(shortcut);
                if(shell!=null)Marshal.FinalReleaseComObject(shell);
            }
        }
    }
}
