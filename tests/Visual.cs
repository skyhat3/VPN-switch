using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;

namespace SwitchDesk {
    internal static partial class Tests {
        static void Draw(Desk desk,string filename,int width=1092,int height=760) {
            DrawWindow(desk.W,filename,width,height);
        }
        static void DrawWindow(Window window,string filename,int width,int height) {
            var visual=(FrameworkElement)window.Content;
            visual.Measure(new Size(width,height));
            visual.Arrange(new Rect(0,0,width,height));visual.UpdateLayout();
            Pump();
            var bitmap=new RenderTargetBitmap(width,height,96,96,PixelFormats.Pbgra32);
            var s=new DrawingVisual();
            using(var dc=s.RenderOpen())dc.DrawRectangle(window.Background,null,new Rect(0,0,width,height));
            bitmap.Render(s);bitmap.Render(visual);
            var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(bitmap));
            using(var stream=File.Create(Path.Combine(root,filename+".png")))png.Save(stream);
        }
        static void Pump() {
            var f=new DispatcherFrame();
            Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.Background,new Action(()=>f.Continue=false));
            Dispatcher.PushFrame(f);
        }
        static void Click(Button b) {b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Pump();}
        static void Visual(Catalog cat,Config cfg) {
            if(Application.Current==null)new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
            var os=new WindowsProxy();
            var desk=new Desk(new LocalStore(Path.Combine(root,"visual")),os,true);
            desk.Populate(cfg,cat);
            desk.ApplyTheme("light");
            desk.meter.Bind(cfg);desk.SelectTab(4);
            desk.UI<TextBlock>("Message").Text="已读取 "+cfg.Sources.Count+" 条线路。切换主线路请用上方列表，订阅链接仅手动更新。";
            Draw(desk,"home",1076,890);
            Draw(desk,"small",940,628);desk.SelectTab(0);Draw(desk,"rules");
            Ok(desk.UI<StackPanel>("Rows").Children.Count==8,"8 default direct presets rendered");
            desk.SelectTab(2);Draw(desk,"presets");
            desk.SelectTab(3);
            desk.UI<TextBox>("TryApp").Text="chrome.exe";desk.UI<TextBox>("TrySite").Text="https://www.bilibili.com/video/test";
            Click(desk.B("Simulate"));Draw(desk,"preview");
            Ok(desk.UI<TextBlock>("Result").Text=="直连","preview confirms Bilibili direct");
            desk.SelectTab(0);
            desk.UI<TextBox>("Input").Text="chrome.exe\nhttps://example.org/path?not-stored=yes";
            desk.UI<ComboBox>("Action").SelectedIndex=3;
            Click(desk.B("Add"));
            Ok(desk.Draft.Items[0].Value=="example.org" && !Json.Encode(desk.Draft).Contains("not-stored"),"multiline add discards URL paths");
            Draw(desk,"added");
            desk.SelectTab(1);Draw(desk,"empty");
            var stamp=new DateTime(2026,12,29,13,20,0,DateTimeKind.Utc);
            desk.meter.Update(new Frame {uploadTotal=24576,downloadTotal=12100000,connections=new[]{
                new Wire{id="1",upload=8330,download=7299324,chains=new[]{"DIRECT"},metadata=new NetMeta{process="chrome.exe",host="media.example.invalid"}},
                new Wire{id="2",upload=4315,download=3032000,chains=new[]{Policy.Out(cfg.Keys[0])},metadata=new NetMeta{process="chrome.exe",host="docs.example.invalid"}},
                new Wire{id="3",upload=6580,download=1402570,chains=new[]{Policy.Out(cfg.Keys[1])},metadata=new NetMeta{process="client.exe",host="api.example.invalid"}},
                new Wire{id="4",upload=4475,download=335774,chains=new[]{Policy.Out(cfg.Keys[2])},metadata=new NetMeta{process="msedge.exe",host="sample.example.invalid"}}
            }},stamp);
            desk.UpdateBoard();var table=desk.UI<DataGrid>("Traffic");table.SelectedIndex=1;
            desk.UI<TextBlock>("Message").Text="示例数据 · 模拟程序与域名，仅用于展示看板布局。";
            Draw(desk,"synthetic");
            Ok(desk.B("DirectApp").IsEnabled && desk.B("DirectWeb").IsEnabled,"board direct actions enabled");
            Click(desk.B("DirectWeb"));
            Ok(desk.Draft.Items.First().Value=="docs.example.invalid" && desk.Draft.Items.First().To=="D","board to domain exception");
            // Dark Mode visual captures
            desk.ApplyTheme("dark");
            desk.SelectTab(1);desk.UpdateBoard();
            Draw(desk,"synthetic-dark");
            desk.SelectTab(4);
            Draw(desk,"home-dark",1076,890);
            desk.SelectTab(0);
            Draw(desk,"rules-dark");
            desk.ApplyTheme("light");
            desk.W.Close();
        }
    }
}
