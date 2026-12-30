using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace SwitchDesk {
    internal partial class Desk {
        bool picking;
        sealed class ProxyOption {
            public string Key,Id;
            public string Line {get;set;}
            public string Title {get;set;}
            public string Result {get;set;}
            public string Description {get{return Line+"  ·  "+Title;}}
        }
#if CHECKS
        internal Func<Config,string> CheckFixture;
#endif
        Task<string> CheckProxy(Config cfg) {
            cfg.Items.Clear();cfg.OnlySelected=false;
            var catalog=CatalogData;
            return Task.Run(()=>{
                cfg.Validate();
                catalog.ReadSelected(cfg,new[]{cfg.Primary}); // Reject a loop to the real port before using a test port.
#if CHECKS
                if(test && CheckFixture!=null)return CheckFixture(cfg);
#endif
                cfg.Port=Engine.FreePort();
                using(var service=new Engine(Path.Combine(store.Root,"probe"),cfg.CorePath)) {
                    service.Start(cfg.Port,service.Prepare(cfg,catalog));
                    return service.Delay(cfg.Primary);
                }
            });
        }
        async Task PickProxy() {
            if(busy || picking || Draft==null || closing)return;
            ReadPort();
            var options=new List<ProxyOption>();
            foreach(var source in Draft.Sources.OrderByDescending(s=>s.Id==Draft.Primary)) {
                var current=CatalogData.Current(Draft,source.Id);
                foreach(var node in CatalogData.List(source.Id).OrderByDescending(n=>n==current)) {
                    if(source.IsPreset && node!=current)continue;
                    options.Add(new ProxyOption{Key=source.Id,Id=node.Id,Title=node.Title,Line=LineLabel(source.Id),
                        Result=node==current && source.Id==Draft.Primary?"已选":""});
                }
            }
            if(options.Count==0){SelectTab(4);Note("没有可用节点。请添加线路，或重读本机配置。",true);return;}
            var previous=engine;
            var dialog=Dialog("选择代理",754,588);dialog.Name="ProxyPicker";
            var body=new DockPanel{Margin=new Thickness(22,16,22,19)};
            dialog.Content=body;
            var top=new StackPanel();DockPanel.SetDock(top,Dock.Top);body.Children.Add(top);
            var head=Cols(0,-1);
            var title=Label("选择代理",21,Ink);title.FontWeight=FontWeights.SemiBold;
            Put(head,title,0);
            var counter=Label("",13,Muted);Put(head,counter,1);top.Children.Add(head);
            var info=Label(Running?"本地入口 "+Host(active)+"   ·   当前默认："+activeRoute:"尚未启动   ·   "+(Draft.SystemMode?"启动时将接管 Windows 系统代理":"仅使用本地端口，不接管 Windows"),13,Muted);
            info.ToolTip=info.Text;info.Margin=new Thickness(0,6,0,12);top.Children.Add(info);
            var search=new TextBox{Name="ProxyFind",Tag="搜索线路、预设或节点，例如：日本 S",Margin=new Thickness(0,0,0,10)};
            top.Children.Add(search);
            var footer=new StackPanel();DockPanel.SetDock(footer,Dock.Bottom);body.Children.Add(footer);
            var list=new ListBox{Name="ProxyList",ItemTemplate=(DataTemplate)W.Resources["ProxyRow"],ItemContainerStyle=Style("ProxyOption"),
                HorizontalContentAlignment=HorizontalAlignment.Stretch};
            list.SetResourceReference(Control.BackgroundProperty,"SurfaceCard");
            list.SetResourceReference(Control.BorderBrushProperty,"SurfaceCardBorder");
            ScrollViewer.SetHorizontalScrollBarVisibility(list,ScrollBarVisibility.Disabled);
            body.Children.Add(list);
            var result=Label("",13,Muted);result.Name="ProxyFeedback";result.Margin=new Thickness(1,9,0,5);
            footer.Children.Add(result);
            var useDefault=new CheckBox{Content="未匹配规则的流量走这个代理",IsChecked=!Draft.OnlySelected,Margin=new Thickness(0,2,0,6)};
            footer.Children.Add(useDefault);
            ProxyState external=null;
            var take=new CheckBox{Name="ProxyTake",Visibility=Visibility.Collapsed,Margin=new Thickness(0,0,0,6)};
            if(Running && active.SystemMode) {
                var now=os.Read();
                if((now.Flags&6)==2 && now.Server!=Host(active)) {
                    external=now;take.Visibility=Visibility.Visible;
                    take.Content="同时接管 Windows（当前："+now.Describe()+"）。不勾选则等待对方释放。";
                    take.ToolTip="只接管一次，停止时沿用启动前的恢复点。建议关闭其他客户端的系统代理。";
                } else if((now.Flags&4)!=0) {
                    take.Visibility=Visibility.Visible;take.IsEnabled=false;take.Content="当前使用 PAC 脚本，只更新本地分流。";
                }
            }
            footer.Children.Add(take);
            var hint=Label("每次检测请求 www.gstatic.com/generate_204。"+(dirty?"应用时也会保存其他未应用的更改。":"应用时保存选择，沿用分流规则。"),12,Muted);
            footer.Children.Add(hint);
            var actions=Cols(0,-1,-1,-1);actions.Margin=new Thickness(0,12,0,0);footer.Children.Add(actions);
            var cancel=Button("取消",null);cancel.IsCancel=true;Put(actions,cancel,1);
            var check=Button("只检测",null);check.Name="ProxyCheck";check.Margin=new Thickness(8,0,10,0);Put(actions,check,2);
            var apply=Button(Running?"检测并应用":"检测并启动","Primary");apply.Name="ProxyApply";Put(actions,apply,3);
            bool testing=false;
            dialog.Closing+=(s,e)=>{if(testing)e.Cancel=true;};
            Action<string,bool> message=(text,error)=>{result.Text=text;result.ToolTip=text;result.Foreground=error?Red:Teal;};
            list.SelectionChanged+=(s,e)=>{
                var row=list.SelectedItem as ProxyOption;
                check.IsEnabled=apply.IsEnabled=row!=null;
                message(row==null?"没有匹配项，请更换关键词。":row.Description,row==null);
            };
            Action filter=()=>{
                var terms=search.Text.Split((char[])null,StringSplitOptions.RemoveEmptyEntries);
                var matches=options.Where(x=>terms.All(q=>x.Description.IndexOf(q,StringComparison.OrdinalIgnoreCase)>=0)).ToList();
                counter.Text=matches.Count+" / "+options.Count+" 个选项";
                list.ItemsSource=matches;
                if(matches.Count>0){list.SelectedIndex=0;list.ScrollIntoView(matches[0]);}
            };
            search.TextChanged+=(s,e)=>filter();
            filter();dialog.Loaded+=(s,e)=>search.Focus();
            ProxyOption approved=null;
            Func<bool,Task> run=async commit=>{
                var row=list.SelectedItem as ProxyOption;
                if(testing || row==null)return;
                testing=true;actions.IsEnabled=list.IsEnabled=search.IsEnabled=useDefault.IsEnabled=false;
                if(external!=null)take.IsEnabled=false;
                message("正在检测 "+row.Description+"，当前线路不变…",false);
                try {
                    var cfg=Draft.Copy();cfg.Primary=row.Key;cfg.Choices[row.Key]=row.Id;
                    row.Result=await CheckProxy(cfg);
                    message("测试通过 · "+row.Result+"   "+row.Description,false);
                    if(commit)approved=row;
                } catch(Exception ex) {
                    row.Result="未连通";message("未切换，请换一个节点重试。"+ex.Message,true);
                } finally {
                    testing=false;actions.IsEnabled=list.IsEnabled=search.IsEnabled=useDefault.IsEnabled=true;
                    if(external!=null)take.IsEnabled=true;
                    list.Items.Refresh();
                }
                if(approved!=null)dialog.DialogResult=true;
            };
            check.Click+=async(s,e)=>await run(false);
            apply.Click+=async(s,e)=>await run(true);
            picking=true;
            try {if(dialog.ShowDialog()!=true || approved==null)return;}
            finally {picking=false;}
            if(previous!=engine || closing){Note("运行状态已变化，请重新选择。",true);return;}
            Draft.Primary=approved.Key;Draft.Choices[approved.Key]=approved.Id;
            C("Mode").SelectedIndex=useDefault.IsChecked==true?0:1;
            probeResults[approved.Key]=approved.Result;
            RenderSources();Changed();
            await SaveOrStart(!Running,take.IsChecked==true?external:null);
        }
    }
}
