using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Microsoft.Win32;

namespace SwitchDesk {
    internal static class Dropped {
        internal static Item FileRule(string path,string to) {
            if(!Path.IsPathRooted(path) || path.StartsWith(@"\\") || path.StartsWith("//") || path.IndexOf(':',2)>=0)
                throw new Exception("请拖入本机磁盘上的程序或快捷方式。");
            if(new DriveInfo(Path.GetPathRoot(path)).DriveType==DriveType.Network)
                throw new Exception("不读取网络盘快捷方式。");
            string ext=Path.GetExtension(path).ToLowerInvariant();
            if(ext==".exe")return new Item("app",Inputs.App(path),to);
            if(ext!=".lnk" && ext!=".url")throw new Exception("只支持 .exe、.lnk、.url 或网页地址。");
            if(!File.Exists(path) || new FileInfo(path).Length>1024*1024 || (File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0)
                throw new Exception("快捷方式不存在、过大或为重解析链接。");
            if(ext==".url") {
                var line=File.ReadLines(path).FirstOrDefault(v=>v.TrimStart().StartsWith("URL=",StringComparison.OrdinalIgnoreCase));
                if(line==null)throw new Exception("网页快捷方式里未找到网址。");
                return new Item("web",Inputs.Domain(line.Substring(line.IndexOf('=')+1)),to);
            }
            object shell=null,link=null;
            try {
                // Read only TargetPath. Never execute, follow command arguments, or save the shortcut.
                shell=Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell",true));
                link=((dynamic)shell).CreateShortcut(path);
                string target=((dynamic)link).TargetPath;
                if(string.IsNullOrWhiteSpace(target) || !target.EndsWith(".exe",StringComparison.OrdinalIgnoreCase) || target.StartsWith(@"\\"))
                    throw new Exception("请拖入指向本地 .exe 的快捷方式，或使用「选程序」。");
                return new Item("app",Inputs.App(target),to);
            } finally {
                if(link!=null)Marshal.FinalReleaseComObject(link);
                if(shell!=null)Marshal.FinalReleaseComObject(shell);
            }
        }
        internal static bool Accept(IDataObject o) {
            return new[]{DataFormats.FileDrop,"UniformResourceLocatorW","UniformResourceLocator",DataFormats.UnicodeText,DataFormats.Text}
                .Any(s=>o.GetDataPresent(s));
        }
        internal static List<Item> Get(IDataObject data,string to) {
            var files=data.GetData(DataFormats.FileDrop) as string[];
            if(files!=null && files.Length>0)return files.Select(p=>FileRule(p,to)).ToList();
            foreach(string type in new[]{"UniformResourceLocatorW","UniformResourceLocator",DataFormats.UnicodeText,DataFormats.Text}) {
                if(!data.GetDataPresent(type)) continue;
                var obj=data.GetData(type);
                var mem=obj as MemoryStream;
                var text=mem==null?obj as string:(type.EndsWith("W")?Encoding.Unicode:Encoding.UTF8).GetString(mem.ToArray());
                if(!string.IsNullOrWhiteSpace(text))return Inputs.Batch(text.TrimEnd('\0'),to);
            }
            throw new Exception("没有可识别的程序或网址。");
        }
    }

    internal partial class Desk {
        Window Dialog(string title,int width,int height) {
            var dialog=new Window{Owner=test?null:W,Title=title,Width=width,Height=height,WindowStartupLocation=WindowStartupLocation.CenterOwner,
                ShowInTaskbar=false,ResizeMode=ResizeMode.NoResize,FontFamily=W.FontFamily,FontSize=13,
                Resources=W.Resources,Icon=W.Icon,UseLayoutRounding=true,SnapsToDevicePixels=true};
            dialog.SetResourceReference(Control.BackgroundProperty,"WindowBg");
            dialog.SetResourceReference(Control.ForegroundProperty,"LabelPrimary");
            TextOptions.SetTextFormattingMode(dialog,TextFormattingMode.Ideal);
            TextOptions.SetTextRenderingMode(dialog,TextRenderingMode.Grayscale);
            Theme.ApplyTitleBar(dialog);
            if(test){dialog.Opacity=0;dialog.ShowActivated=false;dialog.WindowStartupLocation=WindowStartupLocation.Manual;dialog.Left=-9000;dialog.Top=-9000;}
            return dialog;
        }
        void Pick() {
            var dialog=Dialog("添加程序 · "+Draft.Name(CurrentAction),485,535);
            var panel=new DockPanel{Margin=new Thickness(20)};
            dialog.Content=panel;
            var text=new TextBox{Tag="筛选当前运行的程序，可按 Ctrl 多选",Margin=new Thickness(0,0,0,10)};
            DockPanel.SetDock(text,Dock.Top);panel.Children.Add(text);
            var footer=new DockPanel{Margin=new Thickness(0,14,0,0)};
            var browse=Button("浏览 .exe 或快捷方式",null);var add=Button("添加所选","Primary");
            browse.HorizontalAlignment=HorizontalAlignment.Left;add.HorizontalAlignment=HorizontalAlignment.Right;
            footer.Children.Add(browse);footer.Children.Add(add);
            DockPanel.SetDock(footer,Dock.Bottom);panel.Children.Add(footer);
            var list=new ListBox{SelectionMode=SelectionMode.Extended,Padding=new Thickness(4)};
            list.SetResourceReference(Control.BackgroundProperty,"SurfaceCard");
            list.SetResourceReference(Control.BorderBrushProperty,"SurfaceCardBorder");
            panel.Children.Add(list);
            var names=new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach(var p in Process.GetProcesses())using(p) {
                try {if(p.Id>4 && !string.IsNullOrEmpty(p.ProcessName))names.Add(Inputs.App(p.ProcessName+".exe"));} catch {}
            }
            list.ItemsSource=names;
            text.TextChanged+=(s,e)=>list.ItemsSource=names.Where(n=>n.IndexOf(text.Text.Trim(),StringComparison.OrdinalIgnoreCase)>=0).ToArray();
            Action addNames=()=>{
                if(list.SelectedItems.Count==0)return;
                try {
                    AddItems(list.SelectedItems.Cast<string>().Select(n=>new Item("app",n,CurrentAction)).ToList());
                    dialog.Close();
                }catch(Exception ex){MessageBox.Show(dialog,ex.Message,"无法添加");}
            };
            add.Click+=(s,e)=>addNames();
            list.MouseDoubleClick+=(s,e)=>addNames();
            browse.Click+=(s,e)=>{
                var picker=new OpenFileDialog{Filter="程序与快捷方式|*.exe;*.lnk;*.url",Multiselect=true,DereferenceLinks=false};
                if(picker.ShowDialog(dialog)==true)try {
                    AddItems(picker.FileNames.Select(p=>Dropped.FileRule(p,CurrentAction)).ToList());dialog.Close();
                }catch(Exception ex){MessageBox.Show(dialog,ex.Message,"无法添加");}
            };
            dialog.Loaded+=(s,e)=>text.Focus();
            dialog.ShowDialog();
        }
        void Help() {
            var d=Dialog("VPN-switch  ·  使用说明",664,611);
            var panel=new StackPanel{Margin=new Thickness(24,15,24,24)};
            d.Content=new ScrollViewer{Content=panel,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
            var cardStyle=Style("GroupCard");
            Action<string,string> section=(h,t)=>{
                var card=new Border{Style=cardStyle,Padding=new Thickness(16,12,16,12),Margin=new Thickness(0,0,0,10)};
                var inner=new StackPanel();
                var title=DynLabel(h,14,"AccentText");title.FontWeight=FontWeights.SemiBold;title.Margin=new Thickness(0,0,0,5);
                var desc=DynLabel(t,12.5,"LabelSecondary");desc.LineHeight=21;desc.TextWrapping=TextWrapping.Wrap;
                inner.Children.Add(title);inner.Children.Add(desc);
                card.Child=inner;
                panel.Children.Add(card);
            };
            section("01   添加线路，按需接管",
                "通过「添加线路」接入订阅链接、节点文本、配置文件或运行中的 HTTP / SOCKS5 本地端口。上方列表切换主线，各线路可独立选节点。同一来源还可以添加多个「预设节点」，在首页快捷栏或托盘一键热切换为主线路，也可在分流规则中单独指定出口。「启动分流」按当前接管范围直接启动，不再弹出确认框。应用新配置会断开本工具的旧连接，下载可能需要重试。");
            section("选代理：先检测，再应用",
                "用「选代理」搜索线路名或节点名，点「检测并启动」或「检测并应用」。仅通过所选节点向 www.gstatic.com/generate_204 发出一次测试，失败时保留原线路。使用普通节点下拉框则要点「保存并应用」。已接管系统只表示 Windows 指向本地端口。");
            section("管理订阅与端口",
                "订阅链接在添加、编辑链接或点击更新时才下载。更新失败保留原缓存。链接和认证信息随设置在当前用户下加密保存。自动发现只同步 Clash Verge 和艾可云本地缓存；移除不删除原文件。选择其他客户端端口时，需要保持那个客户端运行。");
            section("02   让大流量应用直连",
                "未匹配流量默认走代理。可粘贴网址、拖入程序或快捷方式、从运行中选择。域名含子域名，不按 URL 路径区分。阻止优先，再看局域网、网站、程序、默认策略。点击预设名称可查看覆盖范围。");
            section("03   用看板找出耗流量的程序",
                "按程序和出口分组，展开后可看域名。选中一行后可在上方快捷栏选择任意出口或预设节点（直连、跟随主线路、指定线路、阻止）一键改规则，也可右键连接行快捷切换或移除已有规则。运行中且无其他待保存改动时会立即热重载生效。每约 0.7 秒在本机采样，短连接可能无法归属。数字不含服务商倍率、协议开销，不是订阅账单。会话明细不写入磁盘。");
            section("04   适用范围",
                "系统代理只覆盖遵循 Windows 代理设置的连接。只想给个别应用用时，在「设置 → 网络与内核」选「仅本地端口」，并在应用里填写顶栏的本地入口（点击可直接复制）。自带代理、部分游戏、UDP 或绕开代理的流量可能不受控。不是防火墙，也不做整机隔离。直连不会隐藏原 IP。");
            section("05   与原客户端共存",
                "直接使用已导入的节点时，无需开启原客户端的系统代理。其他客户端接管时显示「等待恢复」，本地入口继续运行，对方释放后自动接管。也可在「选代理」中主动勾选一次接管。建议关闭其他客户端的 TUN 和代理守护。更新原客户端订阅后点「重读本机」再应用。");
            section("06   开机启动",
                "在「设置」里修改开机启动并保存。登录 Windows 时只打开主窗口，不自动分流。若启动项指向旧版，请在「设置」里点「改用当前版本」并保存。若没有自动打开，请检查任务管理器的启动应用。");
            section("07   窗口与退出",
                "默认点击 × 收至系统托盘，不停止分流。双击托盘图标或再次运行程序可以找回窗口。点「设置」可改为最小化到任务栏或退出。完全退出请在托盘或设置里点「退出并恢复」，也可在主窗口按 Ctrl + Q。若其他程序已接管代理，不会抢回。异常退出后可重开本工具或双击「恢复系统代理.cmd」。");
            d.ShowDialog();
        }
    }
}
