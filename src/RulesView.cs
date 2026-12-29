using System;
using System.Linq;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace SwitchDesk {
    internal partial class Desk {
        void AddText() {
            Safe(()=>{AddItems(Inputs.Batch(T("Input").Text,CurrentAction));T("Input").Clear();});
        }
        internal void AddItems(List<Item> items) {
            var next=Draft.Copy();int unique=0;
            foreach(var r in items) {
                var old=next.Items.FirstOrDefault(v=>v.Key==r.Key);
                if(old!=null)next.Items.Remove(old);else unique++;
                next.Items.Insert(0,r);
            }
            next.Validate();
            Draft.Items=next.Items;Changed();
            SelectTab(0);RenderRules();
            UI<ScrollViewer>("ListScroll").ScrollToTop();
            Note("新增 "+unique+" 条，更新 "+(items.Count-unique)+" 条。"+(Running?"点击「保存并应用」后生效。":"启动时生效。"),false);
        }
        void ShowPreset(Preset p) {
            string apps=string.Join("、",p.Apps);string hosts=string.Join("、",p.Domains);
            MessageBox.Show(W,"程序\n"+(apps.Length==0?"无":apps)+"\n\n域名（含子域名）\n"+(hosts.Length==0?"无":hosts)+
                "\n\n自定义网站或程序规则可覆盖同类预设。阻止规则优先。",p.Name,MessageBoxButton.OK,MessageBoxImage.Information);
        }
        void RenderRules() {
            var panel=UI<StackPanel>("Rows");panel.Children.Clear();
            if(Draft.Items.Count==0) {
                var empty=Label("还没有规则。输入一个网址，或在「常用预设」里添加。",14,Muted);
                empty.Margin=new Thickness(16,45,20,0);empty.HorizontalAlignment=HorizontalAlignment.Center;panel.Children.Add(empty);return;
            }
            foreach(var rule in Draft.Items) {
                var row=Cols(63,84,0,174,71);
                var border=new Border{Child=row,Height=48,Margin=new Thickness(0,0,5,0),Padding=new Thickness(13,0,0,0),
                    BorderThickness=new Thickness(0,0,0,1),BorderBrush=Line};
                var toggle=new CheckBox{Style=Style("Switch"),HorizontalAlignment=HorizontalAlignment.Left,
                    IsChecked=rule.On,ToolTip="启用 / 暂停这条规则"};
                Put(row,toggle,0);
                var badge=new Border{HorizontalAlignment=HorizontalAlignment.Left,VerticalAlignment=VerticalAlignment.Center,
                    CornerRadius=new CornerRadius(5),Padding=new Thickness(8,3,8,3),Background=Brush(rule.Kind=="app"?"#E8EDFF":rule.Kind=="web"?"#E0F3F6":"#EDF2F6")};
                badge.Child=Label(rule.Kind=="app"?"程序":rule.Kind=="web"?"网站":"预设",12,Brush(rule.Kind=="app"?"#4257A1":rule.Kind=="web"?"#1A667A":"#4D6372"));
                Put(row,badge,1);
                var obj=Cols(-1,0);obj.Margin=new Thickness(0,0,9,0);
                if(rule.Kind=="set") {
                    var set=Presets.By(rule.Value);
                    var button=Button(set.Name,"Ghost");button.FontSize=13;button.Foreground=Ink;button.Padding=new Thickness(0,0,4,0);button.Height=28;
                    button.ToolTip=set.Description;button.Click+=(s,e)=>ShowPreset(set);Put(obj,button,0);
                    var sub=Label(set.Summary,12,Muted);sub.Margin=new Thickness(9,0,0,0);Put(obj,sub,1);
                } else {
                    var label=Label(rule.Label,14,Ink);label.ToolTip=rule.Label;Put(obj,label,1);
                }
                Put(row,obj,2);
                var target=new ComboBox{Height=31,ItemsSource=Draft.Targets.Select(LineLabel).ToArray(),
                    SelectedIndex=Array.IndexOf(Draft.Targets,rule.To),Margin=new Thickness(0,0,15,0)};
                Action style=()=>{
                    target.Foreground=rule.To=="D"?Teal:rule.To=="X"?Red:Brush("#405BAD");
                    target.Background=Brush(rule.To=="D"?"#F0FAF7":rule.To=="X"?"#FFF0EB":"#F0F3FE");
                    target.BorderBrush=Brush(rule.To=="D"?"#D5EDE6":rule.To=="X"?"#F2D3C9":"#D9E2FA");
                    obj.Opacity=target.Opacity=badge.Opacity=rule.On?1:.45;
                };
                style();toggle.Click+=(s,e)=>{rule.On=toggle.IsChecked==true;style();Changed();};
                target.SelectionChanged+=(s,e)=>{if(target.SelectedIndex<0)return;rule.To=Draft.Targets[target.SelectedIndex];rule.On=true;toggle.IsChecked=true;style();Changed();};
                Put(row,target,3);
                var remove=Button("移除","Ghost");remove.Height=29;remove.FontSize=12;remove.Margin=new Thickness(4,0,4,0);remove.Foreground=Muted;
                remove.Click+=(s,e)=>{Draft.Items.Remove(rule);RenderRules();Changed();};
                Put(row,remove,4);panel.Children.Add(border);
            }
        }
        void RenderPresets() {
            var host=UI<UniformGrid>("Presets");host.Children.Clear();
            foreach(var p in Presets.All) {
                var picked=Draft.Items.FirstOrDefault(x=>x.Kind=="set" && x.Value==p.Id);
                var row=Cols(0,-1);
                var title=Button(p.Name,"Ghost");title.FontSize=14;title.Foreground=Ink;title.Height=29;title.Padding=new Thickness(0,0,0,0);
                title.HorizontalAlignment=HorizontalAlignment.Left;title.ToolTip=p.Description;
                title.Click+=(s,e)=>ShowPreset(p);
                var stack=new StackPanel{VerticalAlignment=VerticalAlignment.Center};stack.Children.Add(title);
                stack.Children.Add(Label(p.Summary,12,Muted));Put(row,stack,0);
                var btn=Button(picked==null?"＋ 直连":picked.On?"已添加":"启用",picked==null?"Primary":null);btn.Height=32;
                btn.IsEnabled=picked==null || !picked.On;
                btn.Click+=(s,e)=>{
                    if(picked==null)Draft.Items.Insert(0,new Item("set",p.Id,"D"));else picked.On=true;
                    Changed();RenderPresets();RenderRules();
                };
                Put(row,btn,1);
                host.Children.Add(new Border{CornerRadius=new CornerRadius(8),BorderBrush=Line,BorderThickness=new Thickness(1),
                    Padding=new Thickness(14,7,13,9),Margin=new Thickness(5),Child=row});
            }
        }
        void Simulate() {
            try {
                var hit=Policy.Preview(Draft,T("TryApp").Text,T("TrySite").Text);
                string route=hit==null?Policy.Fallback(Draft):hit.To;
                L("Result").Text=Draft.Name(route);L("Result").Foreground=route=="X"?Red:Teal;
                L("Reason").Text=hit==null?"没有匹配到已启用的规则，使用默认策略。":
                    "命中"+(hit.Kind=="app"?"程序":"网站")+"："+hit.Value+(hit.Source.Kind=="set"?"\n来自预设「"+hit.Source.Label+"」":"");
                if(Draft.Keys.Contains(route)) {
                    var src=Draft.Sources.FirstOrDefault(x=>x.Id==route);
                    var node=CatalogData.List(route).FirstOrDefault(x=>Draft.Choices.ContainsKey(route) && x.Id==Draft.Choices[route]);
                    string origin=src!=null && src.IsPreset?"来自 "+Draft.Name(src.Parent)+" · ":"";
                    L("Reason").Text+="\n"+origin+(node==null?"当前节点不可用，请重选。":node.Title);
                }
            } catch(Exception ex){L("Result").Text="请检查输入";L("Reason").Text=ex.Message;}
        }
        readonly TextBlock[] values=new TextBlock[4];
        readonly TextBlock[] shares=new TextBlock[4];
        void SetupBoard() {
            string[] labels={"本次总流量","代理合计","直连","未归属"};
            string[] colors={"#00786D","#564CBA","#315E88","#576C7E"};
            string[] tints={"#E3F6F1","#F0EFFF","#E7F1FC","#EEF3F7"};
            for(int i=0;i<4;i++) {
                var stack=new StackPanel{VerticalAlignment=VerticalAlignment.Center};
                var color=Brush(colors[i]);
                var head=Cols(0,-1);
                Put(head,Label(labels[i],12,color),0);
                shares[i]=Label("",12,color);Put(head,shares[i],1);stack.Children.Add(head);
                values[i]=Label("0 B",18,color);values[i].FontFamily=new FontFamily("Segoe UI");values[i].FontWeight=FontWeights.SemiBold;
                values[i].Margin=new Thickness(0,2,0,0);stack.Children.Add(values[i]);
                UI<UniformGrid>("Totals").Children.Add(new Border{Background=Brush(tints[i]),Margin=new Thickness(5,0,5,0),Padding=new Thickness(13,0,10,0),CornerRadius=new CornerRadius(8),Child=stack});
            }
            C("Outlet").SelectionChanged+=(s,e)=>{
                if(syncFilter || C("Outlet").SelectedIndex<0)return;
                filterKey=filterKeys[C("Outlet").SelectedIndex];
                if(filterKey=="D") K("Proxied").IsChecked=false;
                UpdateBoard();
            };
            foreach(string k in new[]{"Detail","Live","Proxied"})K(k).Click+=(s,e)=>{if(K("Proxied").IsChecked==true && filterKey=="D")filterKey="";UpdateBoard();};
            T("Search").TextChanged+=(s,e)=>UpdateBoard();
            UI<DataGrid>("Traffic").SelectionChanged+=(s,e)=>SelectFlow();
            B("DirectApp").Click+=(s,e)=>Direct(true);
            B("DirectWeb").Click+=(s,e)=>Direct(false);
            B("ResetTotals").Click+=(s,e)=>{
                meter.ResetTotals();T("Search").Clear();UpdateBoard();
                if(Running)L("Speed").Text="↓ 0 B/s     ↑ 0 B/s      代理 0 B";
                Note("已清空本工具的本次统计，不影响服务商账单和当前连接。",false);
            };
        }
        void SelectFlow() {
            var flow=UI<DataGrid>("Traffic").SelectedItem as Flow;
            B("DirectApp").IsEnabled=flow!=null && flow.App!=Meter.Unknown && flow.App.EndsWith(".exe",StringComparison.OrdinalIgnoreCase);
            bool isWeb=false;
            if(flow!=null && K("Detail").IsChecked==true)try {Inputs.Domain(flow.Host);isWeb=true;}catch {}
            B("DirectWeb").IsEnabled=isWeb;
        }
        void Direct(bool app) {
            var row=UI<DataGrid>("Traffic").SelectedItem as Flow;
            if(row==null)return;
            Safe(()=>{
                AddItems(new List<Item>{app?new Item("app",Inputs.App(row.App),"D"):new Item("web",Inputs.Domain(row.Host),"D")});
                Note((app?"已添加程序直连。网站与阻止规则仍优先。":"已添加网站直连，含其子域名。")+(Running?"请保存并应用。":"请保存设置。"),false);
            });
        }
        bool syncFilter;
        string filterKey="";
        string[] filterKeys=new string[0];
        void UpdateOutlets(long total) {
            if(C("Outlet").IsDropDownOpen)return;
            var keys=new List<string>{"","D"};
            keys.AddRange(meter.Names.Keys.Concat(Draft==null?new string[0]:Draft.Keys).Distinct());
            if(!keys.Contains(filterKey))filterKey="";
            var captions=keys.Select(k=>{
                if(k=="")return "全部出口 · "+(keys.Count-2)+" 条线路";
                string name=k=="D"?"直连":meter.Names.ContainsKey(k)?meter.Names[k]:Draft.Name(k);
                long used=meter.Sum(k);
                return name+"   ·   "+Meter.Size(used)+(total>0?"   "+(100.0*used/total).ToString("0.#")+"%":"");
            }).ToArray();
            var old=C("Outlet").ItemsSource as string[];
            if(old!=null && captions.SequenceEqual(old) && filterKeys.SequenceEqual(keys) && C("Outlet").SelectedIndex==keys.IndexOf(filterKey))return;
            syncFilter=true;
            try {
                filterKeys=keys.ToArray();
                C("Outlet").ItemsSource=captions;C("Outlet").SelectedIndex=keys.IndexOf(filterKey);
                C("Outlet").ToolTip="选择出口查看该线路用量和明细";
            }finally{syncFilter=false;}
        }
        internal void UpdateBoard() {
            long[] data={meter.Total,meter.Proxied,meter.Sum("D"),meter.Other};
            long sum=meter.Total;UpdateOutlets(sum);
            for(int i=0;i<4;i++) {
                values[i].Text=Meter.Size(data[i]);
                double share=sum>0?100.0*data[i]/sum:0;
                shares[i].Text=i==0 || data[i]==0?"":share<0.1?"<0.1%":share.ToString("0.#")+"%";
            }
            var grid=UI<DataGrid>("Traffic");
            var selected=grid.SelectedItem as Flow;
            var rows=meter.Rows(K("Detail").IsChecked==true,K("Live").IsChecked==true,T("Search").Text,K("Proxied").IsChecked==true,filterKey);
            var scroll=grid.Template==null?null:grid.Template.FindName("DG_ScrollViewer",grid) as ScrollViewer;
            var offset=scroll==null?0:scroll.VerticalOffset;
            grid.ItemsSource=rows;
            if(selected!=null)grid.SelectedItem=rows.FirstOrDefault(r=>r.Line==selected.Line ||
                (K("Detail").IsChecked!=true && r.App==selected.App && r.Key==selected.Key));
            if(scroll!=null && offset>0)scroll.ScrollToVerticalOffset(offset);
            SelectFlow();
            L("TrafficEmpty").Visibility=rows.Length>0?Visibility.Collapsed:Visibility.Visible;
            L("TrafficEmpty").Text=!Running && meter.Total==0?"启动后，这里会显示经过 VPN-switch 的连接。":"暂时没有符合条件的连接";
            L("TrafficNote").Text="合计 "+Meter.Size(meter.Total)+"    ·    代理 "+Meter.Size(meter.Proxied)+"    ·    活跃 "+meter.Active+
                "    |    仅统计本入口；短连接可能未归属，不含套餐倍率。明细只留在内存。";
        }
    }
}
