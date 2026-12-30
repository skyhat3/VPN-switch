using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Markup;
using System.Windows.Media.Imaging;
using System.Reflection;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Windows.Threading;
using Forms=System.Windows.Forms;

namespace SwitchDesk {
    internal partial class Desk {
        internal readonly Window W;
        internal Config Draft;
        internal Catalog CatalogData;
        readonly LocalStore store;
        readonly IProxy os;
        readonly Lease lease;
        Config active;
        Engine engine;
        bool dirty,busy,loading,sampling,closing,delayAsked;
        readonly bool test;
        int tab;
        readonly DispatcherTimer timer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(700)};
        Forms.NotifyIcon tray;
        internal Meter meter=new Meter();
        internal T UI<T>(string key) where T:class {return (T)W.FindName(key);}
        internal Button B(string key) {return UI<Button>(key);}
        TextBlock L(string key){return UI<TextBlock>(key);}
        TextBox T(string key){return UI<TextBox>(key);}
        ComboBox C(string key){return UI<ComboBox>(key);}
        CheckBox K(string key){return UI<CheckBox>(key);}
        Style Style(string key){return (Style)W.Resources[key];}
        internal static SolidColorBrush Brush(string hex) {
            var b=new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));b.Freeze();return b;
        }
        internal Brush Res(string key){return (Brush)W.FindResource(key);}
        static void Bind(FrameworkElement el,DependencyProperty prop,string key){el.SetResourceReference(prop,key);}
        Brush Ink{get{return Res("LabelPrimary");}}
        Brush Muted{get{return Res("LabelSecondary");}}
        Brush Teal{get{return Res("AccentText");}}
        Brush Green{get{return Res("SuccessText");}}
        Brush Line{get{return Res("Separator");}}
        Brush Red{get{return Res("DangerText");}}
        internal static TextBlock Label(string s,double size,Brush color) {
            return new TextBlock{Text=s,FontSize=size,Foreground=color,VerticalAlignment=VerticalAlignment.Center,TextTrimming=TextTrimming.CharacterEllipsis};
        }
        internal static TextBlock DynLabel(string s,double size,string brushKey) {
            var tb=new TextBlock{Text=s,FontSize=size,VerticalAlignment=VerticalAlignment.Center,TextTrimming=TextTrimming.CharacterEllipsis};
            tb.SetResourceReference(TextBlock.ForegroundProperty,brushKey);
            return tb;
        }
        Button Button(string caption,string style) {
            var b=new Button{Content=caption};
            if(style!=null)b.Style=Style(style);
            return b;
        }
        static void Put(Grid grid,UIElement element,int col) {Grid.SetColumn(element,col);grid.Children.Add(element);}
        static Grid Cols(params int[] widths) {
            var grid=new Grid();
            foreach(int width in widths)grid.ColumnDefinitions.Add(new ColumnDefinition {Width=width<0?GridLength.Auto:width==0?new GridLength(1,GridUnitType.Star):new GridLength(width)});
            return grid;
        }
        static string Host(Config c) {return "127.0.0.1:"+c.Port;}
        string CurrentAction {get{return Draft.Targets[Math.Max(0,C("Action").SelectedIndex)];}}
        bool Running {get{return engine!=null;}}
        internal Desk(LocalStore data,IProxy proxy,bool testing) {
            store=data;os=proxy;test=testing;lease=new Lease(store,os);
            LoadWindowOptions();
            Theme.SetMode(windowOptions.Theme);
            using(var r=Assembly.GetExecutingAssembly().GetManifestResourceStream("Main.xaml"))W=(Window)XamlReader.Load(r);
            Theme.Apply(W);
            if(!test) {
                W.Height=Math.Max(W.MinHeight,Math.Min(930,SystemParameters.WorkArea.Height-45));
                W.Width=Math.Max(W.MinWidth,Math.Min(W.Width,SystemParameters.WorkArea.Width-30));
            }
            using(var icon=Assembly.GetExecutingAssembly().GetManifestResourceStream("switch.ico")) {
                if(icon!=null)W.Icon=BitmapFrame.Create(icon,BitmapCreateOptions.PreservePixelFormat,BitmapCacheOption.OnLoad);
            }
            loading=true;
            C("Mode").ItemsSource=new[]{"默认走代理","默认直连"};
            SetupSources();
            C("Mode").SelectionChanged+=(s,e)=>{if(!loading){Draft.OnlySelected=C("Mode").SelectedIndex==1;Changed();}};
            T("Input").PreviewKeyDown+=(s,e)=>{
                if(e.Key==Key.Enter && (Keyboard.Modifiers&ModifierKeys.Shift)==0){e.Handled=true;AddText();}
            };
            B("Copy").Click+=(s,e)=>Safe(()=>{
                ReadPort();Clipboard.SetText(Host(Draft));Note("已复制 "+Host(Draft)+"，可填入支持 HTTP 或 SOCKS5 的应用。",false);
            });
            B("Power").Click+=async(s,e)=>{if(Running)Stop(false);else await SaveOrStart(true);};
            B("Save").Click+=async(s,e)=>await SaveOrStart(false);
            B("Pick").Click+=(s,e)=>Safe(Pick);
            B("Add").Click+=(s,e)=>AddText();
            B("Simulate").Click+=(s,e)=>Simulate();
            B("Help").Click+=(s,e)=>Safe(Help);
            B("Preferences").Click+=(s,e)=>Safe(OpenPreferences);
            B("Reload").Click+=async(s,e)=>await ReadCatalog(false);
            foreach(var k in new[]{"TryApp","TrySite"}) {
                T(k).KeyDown+=(s,e)=>{if(e.Key==Key.Enter)Simulate();};
                T(k).TextChanged+=(s,e)=>{L("Result").Text="等待试算";L("Reason").Text="按「查看匹配结果」运行本地试算。";};
            }
            for(int i=0;i<5;i++) {
                var n=i;UI<RadioButton>("Tab"+i).Checked+=(s,e)=>SelectTab(n);
            }
            W.PreviewDragOver+=(s,e)=>{e.Effects=!busy && Dropped.Accept(e.Data)?DragDropEffects.Copy:DragDropEffects.None;e.Handled=true;};
            W.PreviewDrop+=(s,e)=>{e.Handled=true;if(!busy)Safe(()=>HandleDrop(e.Data));};
            W.PreviewKeyDown+=async(s,e)=>{
                if(busy)return;
                if(e.Key==Key.Q && Keyboard.Modifiers==ModifierKeys.Control){e.Handled=true;RequestExit();return;}
                if(e.Key==Key.S && Keyboard.Modifiers==ModifierKeys.Control){e.Handled=true;await SaveOrStart(false);}
                else if(e.Key==Key.F5){e.Handled=true;await ReadCatalog(false);}
            };
            SetupBoard();
            if(!test) {
                bool initialized=false;
                W.Loaded+=async(s,e)=>{if(initialized)return;initialized=true;PrepareTray();await ReadCatalog(true);};
                HookWindowActions();
                Microsoft.Win32.SystemEvents.UserPreferenceChanged+=OnUserPreferenceChanged;
                timer.Tick+=async(s,e)=>await Tick();
            }
        }
        void OnUserPreferenceChanged(object sender,Microsoft.Win32.UserPreferenceChangedEventArgs e) {
            if(e.Category==Microsoft.Win32.UserPreferenceCategory.General && windowOptions!=null && windowOptions.Theme=="system") {
                if(!W.Dispatcher.HasShutdownStarted)
                    W.Dispatcher.BeginInvoke(new Action(()=>ApplyTheme("system")));
            }
        }
        internal void ApplyTheme(string mode) {
            Theme.SetMode(mode);
            Theme.Apply(W);
            foreach(Window owned in W.OwnedWindows)Theme.ApplyTitleBar(owned);
            if(Draft!=null && CatalogData!=null) {
                RenderSources();RenderRules();RenderPresets();StyleBoardTarget();UpdateBoard();
            }
            Status();
        }
        internal void Populate(Config config,Catalog data) {
            loading=true;
            Draft=config;CatalogData=data;data.Init(config);
            SetActions(null);
            C("Mode").SelectedIndex=Draft.OnlySelected?1:0;
            RenderSources();RenderRules();RenderPresets();UpdateBoard();
            loading=false;Status();Hints();
        }
        async Task ReadCatalog(bool initial) {
            if(busy)return;
            if(!initial)try{ReadPort();}catch(Exception ex){Note(ex.Message,true);return;}
            Lock(true);Note("正在从本机缓存读取节点…",false);string warn=null;
            bool first=false,legacy=false;
            if(initial) {
                try { if(lease.Pending && lease.Restore(null))warn="已恢复上次异常退出前的系统代理。"; }
                catch {warn="上次系统代理恢复失败，请先运行「恢复系统代理」。";}
                try {
                    Draft=store.Get<Config>("universal");
                    if(Draft==null) {
                        first=true;Draft=store.Get<Config>("settings");legacy=Draft!=null;
                        if(Draft==null)Draft=Config.Defaults();
                    } else Draft.Validate();
                } catch {Draft=Config.Defaults();warn="保存的设置无法读取，暂用出厂预设。";}
            }
            try {
                var candidate=Draft.Copy();
                var sources=await Task.Run(()=>Catalog.Load(candidate));
                if(first)sources.Migrate(candidate,legacy);
                candidate.Validate();
                if(!initial)probeResults.Clear();
                Populate(candidate,sources);
                if(initial)SelectTab(4);
                if(sources.SyncWarning!=null)warn=sources.SyncWarning;
                if(sources.Tun || sources.Guard)warn="Clash Verge 配置启用了 TUN 或代理守护，使用前请先关闭，避免二次代理。";
                int missing=Draft.Keys.Count(k=>sources.Current(Draft,k)==null);
                if(missing>0)warn=missing+" 条线路缺少配置或原节点，请在「线路管理」中检查。";
                if(Draft.Sources.Count==0)warn="未发现线路，点「添加线路」导入订阅链接、配置文件或其他客户端端口。";
                Note(warn??(initial?"已读取 "+Draft.Sources.Count+" 条线路。切换主线路请用上方列表，订阅链接仅手动更新。":"已重读本机缓存。"+(Running?"点击「保存并应用」更新内核。":"未请求远程订阅。")),warn!=null);
                if(!initial && Running)dirty=true;
            } catch {
                if(CatalogData==null)Populate(Config.Defaults(),new Catalog());
                Note("未能读取全部配置，已保留可编辑状态。请检查文件格式或移除无效项。",true);
            } finally {loading=false;Lock(false);if(initial)timer.Start();}
        }
        void Scenario() {
            L("Result").Text="等待试算";L("Reason").Text="填写程序、域名或两者。试算只使用编辑中的规则，不会访问网络。";
        }
        void Changed() {
            if(loading)return;
            dirty=true;Status();Hints();Scenario();
            Note(Running?"当前仍使用原设置，点击「保存并应用」后生效，现有连接将重新建立。":"更改待保存。启动时会一并保存，或按 Ctrl + S。",false);
        }
        internal void SelectTab(int i) {
            tab=i;
            for(int j=0;j<5;j++)UI<FrameworkElement>("View"+j).Visibility=j==i?Visibility.Visible:Visibility.Collapsed;
            if(UI<RadioButton>("Tab"+i).IsChecked!=true)UI<RadioButton>("Tab"+i).IsChecked=true;
            var title=UI<TextBlock>("ViewTitle");
            if(title!=null)title.Text=new[]{"分流规则","流量看板","常用预设","规则试算","线路管理"}[i];
            if(i==1)UpdateBoard();
            B("Distribution").Visibility=i==1?Visibility.Visible:Visibility.Collapsed;
            B("ResetTotals").Visibility=i==1?Visibility.Visible:Visibility.Collapsed;
            if(i==2)RenderPresets();
            if(i==4)RenderFeedRows();
            Hints();
        }
        void Hints() {
            if(Draft==null)return;
            int realCount=Draft.Sources.Count(x=>!x.IsPreset);
            int presetCount=Draft.Sources.Count-realCount;
            L("TabHint").Text=new[]{
                "已启用 "+Draft.Items.Count(r=>r.On)+" 条   ·   网站优先于程序，阻止优先",
                "按累计流量降序",
                "点击名称查看范围，添加后可在分流规则中改出口",
                "使用编辑中的规则   ·   不消耗订阅流量",
                (presetCount>0?realCount+" 条来源 · "+presetCount+" 个预设":Draft.Sources.Count+" 条线路")+"   ·   可拖入 YAML 或 TXT 文件"}[tab];
        }
        void Note(string msg,bool error) {
            L("Message").Text=msg;L("Message").ToolTip=msg;
            L("Message").Foreground=error?Red:Muted;
        }
        void Safe(Action f) { try {f();}catch(Exception ex){Note(ex.Message,true);} }
        bool Ask(string question) {
            return MessageBox.Show(W,question,"VPN-switch",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)==MessageBoxResult.Yes;
        }
        void Lock(bool flag) {busy=flag;UI<Grid>("Shell").IsEnabled=!flag;W.Cursor=flag?Cursors.Wait:null;Status();}
        void ReadPort() {
            if(Draft==null || Draft.Port<1024 || Draft.Port>65535)
                throw new Exception("端口需为 1024 到 65535 之间的数字。请在「设置」中修改。");
        }
        void Status() {
            bool on=Running;
            bool waiting=on && active.SystemMode && lease.Waiting;
            L("State").Text=waiting?"等待恢复":on?(active.SystemMode?"运行中":"仅本地"):"未启动";
            L("State").Foreground=waiting?Res("WarningText"):on?Green:Muted;
            UI<Border>("StatusBox").Background=Res(waiting?"WarningSoft":on?"SuccessSoft":"SurfaceInset");
            UI<System.Windows.Shapes.Ellipse>("Dot").Fill=waiting?Res("WarningDot"):on?Res("SuccessDot"):Res("IconMutedBrush");
            var cfgRef=on?active:Draft;
            if(cfgRef!=null) {
                B("Copy").Content=(cfgRef.SystemMode?"系统":"本地")+" · "+Host(cfgRef);
                B("Copy").ToolTip="点击复制本地代理入口 "+Host(cfgRef)+"（可在「设置」中修改）";
            }
            try{
                L("OsLabel").Text=waiting?"仅本地 · 系统代理已让位":on?"默认 "+activeRoute:"Windows "+os.Read().Describe();
                L("OsLabel").ToolTip=on?"本地入口 "+Host(active)+"  ·  默认 "+activeRoute+"。接管状态不代表节点连通。":L("OsLabel").Text;
            }catch{L("OsLabel").Text="系统代理状态未知";}
            B("Power").Content=on?(active.SystemMode && !waiting?"停止并恢复":"停止分流"):"启动分流";
            B("Power").Background=on?Res("DangerSoft"):Res("AccentGradient");
            B("Power").Foreground=on?Red:Brushes.White;
            B("Power").BorderBrush=on?Res("DangerBorder"):Brush("#28FFFFFF");
            var save=B("Save");
            if(dirty && on) {
                save.Content="应用 •";save.Background=Res("WarningSoft");save.Foreground=Res("WarningText");save.BorderBrush=Res("WarningBorder");
            } else if(dirty) {
                save.Content="保存 •";save.Background=Res("AccentSoft");save.Foreground=Teal;save.BorderBrush=Res("AccentBorder");
            } else {
                save.Content=on?"已应用":"保存";save.Background=Res("SurfaceInset");save.Foreground=Muted;save.BorderBrush=Brushes.Transparent;
            }
            if(tray!=null) {
                string tt="VPN-switch · "+(waiting?"等待恢复":on?(active.OnlySelected?"默认直连":active.Name(active.Primary)):"未启动");
                tray.Text=tt.Length>63?tt.Substring(0,63):tt;
            }
            if(!on)L("Speed").Text="仅统计经由本机入口的流量";
        }
        async Task Choose(string key,bool viaTray) {
            if(busy || picking || Draft==null)return;
            if(CatalogData.Current(Draft,key)==null){RenderSources();Note("请先在「线路管理」中为该线路选择有效节点。",true);return;}
            if(key==Draft.Primary && !viaTray)return;
            if(viaTray && dirty){Show();Note("请先保存当前改动，再从托盘切换。",true);return;}
            var quick=Running && !dirty;
            Draft.Primary=key;if(viaTray) {Draft.OnlySelected=false;C("Mode").SelectedIndex=0;}
            RenderSources();Changed();
            if(quick || viaTray)await SaveOrStart(false);
        }
        async Task Probe(string key,Button control) {
            if(busy)return;
            if(!delayAsked && !Ask("通过所选节点向 www.gstatic.com/generate_204 发送一次小型连通性请求？会消耗少量流量，不会自动重复。"))return;
            delayAsked=true;Lock(true);control.Content="检测中";
            try {
                var cfg=Draft.Copy();cfg.Primary=key;
                string result=await CheckProxy(cfg);
                probeResults[key]=result;control.Content=result;Note(Draft.Name(key)+" 测试目标响应："+result+"。仅代表这一次测试。",false);
            }catch(Exception ex){probeResults[key]="未连通";control.Content="未连通";Note("检测失败："+ex.Message,true);}
            finally{RenderSources();Lock(false);}
        }
    }
}
