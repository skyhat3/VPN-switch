using System;
using System.Linq;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace SwitchDesk {
    internal partial class Desk {
        void AddText() {
            Safe(()=>{AddItems(Inputs.Batch(T("Input").Text,CurrentAction));T("Input").Clear();});
        }
        int UpsertRuleItems(List<Item> items,bool focusRulesTab) {
            var next=Draft.Copy();int unique=0;
            foreach(var r in items) {
                var old=next.Items.FirstOrDefault(v=>v.Key==r.Key);
                if(old!=null)next.Items.Remove(old);else unique++;
                next.Items.Insert(0,r);
            }
            next.Validate();
            Draft.Items=next.Items;Changed();
            RenderRules();
            if(focusRulesTab) {
                SelectTab(0);
                UI<ScrollViewer>("ListScroll").ScrollToTop();
            } else SelectFlow();
            return unique;
        }
        internal void AddItems(List<Item> items) {
            int unique=UpsertRuleItems(items,true);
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
                var row=Cols(58,74,0,162,64);
                var border=new Border{Child=row,Height=46,Margin=new Thickness(0,0,4,0),Padding=new Thickness(12,0,0,0),
                    BorderThickness=new Thickness(0,0,0,1),BorderBrush=Line};
                var toggle=new CheckBox{Style=Style("Switch"),HorizontalAlignment=HorizontalAlignment.Left,
                    IsChecked=rule.On,ToolTip="启用 / 暂停这条规则"};
                Put(row,toggle,0);
                var badge=new Border{HorizontalAlignment=HorizontalAlignment.Left,VerticalAlignment=VerticalAlignment.Center,
                    CornerRadius=new CornerRadius(5.5),Padding=new Thickness(7,2.5,7,2.5),
                    Background=Res(rule.Kind=="app"?"IndigoSoft":rule.Kind=="web"?"SuccessSoft":"SurfaceInset")};
                badge.Child=Label(rule.Kind=="app"?"程序":rule.Kind=="web"?"网站":"预设",11,
                    Res(rule.Kind=="app"?"IndigoText":rule.Kind=="web"?"SuccessText":"LabelSecondary"));
                Put(row,badge,1);
                var obj=Cols(-1,0);obj.Margin=new Thickness(0,0,8,0);
                if(rule.Kind=="set") {
                    var set=Presets.By(rule.Value);
                    var button=Button(set.Name,"Ghost");button.FontSize=13;button.Foreground=Ink;button.Padding=new Thickness(0,0,4,0);button.Height=28;
                    button.ToolTip=set.Description;button.Click+=(s,e)=>ShowPreset(set);Put(obj,button,0);
                    var sub=Label(set.Summary,11.5,Muted);sub.Margin=new Thickness(7,0,0,0);Put(obj,sub,1);
                } else {
                    var label=Label(rule.Label,13,Ink);label.ToolTip=rule.Label;Put(obj,label,1);
                }
                Put(row,obj,2);
                var target=new ComboBox{Height=29,ItemsSource=Draft.Targets.Select(LineLabel).ToArray(),
                    SelectedIndex=Array.IndexOf(Draft.Targets,rule.To),Margin=new Thickness(0,0,10,0)};
                Action style=()=>{
                    target.Foreground=rule.To=="D"?Green:rule.To=="X"?Red:Teal;
                    target.Background=Res("SurfaceControl");
                    target.BorderBrush=rule.To=="D"?Res("SuccessBorder"):rule.To=="X"?Res("DangerBorder"):Res("ControlBorder");
                    obj.Opacity=target.Opacity=badge.Opacity=rule.On?1:.45;
                };
                style();toggle.Click+=(s,e)=>{rule.On=toggle.IsChecked==true;style();Changed();};
                target.SelectionChanged+=(s,e)=>{if(target.SelectedIndex<0)return;rule.To=Draft.Targets[target.SelectedIndex];rule.On=true;toggle.IsChecked=true;style();Changed();};
                Put(row,target,3);
                var remove=Button("移除","Ghost");remove.Height=28;remove.FontSize=12;remove.Margin=new Thickness(2,0,2,0);remove.Foreground=Muted;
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
                var btn=Button(picked==null?"＋ 直连":picked.On?"已添加":"启用",picked==null?"Tinted":null);btn.Height=29;
                btn.IsEnabled=picked==null || !picked.On;
                btn.Click+=(s,e)=>{
                    if(picked==null)Draft.Items.Insert(0,new Item("set",p.Id,"D"));else picked.On=true;
                    Changed();RenderPresets();RenderRules();
                };
                Put(row,btn,1);
                host.Children.Add(new Border{Background=Res("SurfaceInset"),CornerRadius=new CornerRadius(10),BorderBrush=Res("SurfaceCardBorder"),BorderThickness=new Thickness(1),
                    Padding=new Thickness(14,8,12,9),Margin=new Thickness(5),Child=row});
            }
        }
        void Simulate() {
            try {
                var hit=Policy.Preview(Draft,T("TryApp").Text,T("TrySite").Text);
                string route=hit==null?Policy.Fallback(Draft):hit.To;
                L("Result").Text=Draft.Name(route);L("Result").Foreground=route=="X"?Red:route=="D"?Green:Teal;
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
            string[] dotKeys={"Accent","IndigoText","SuccessDot","IconMutedBrush"};
            string[] valKeys={"LabelPrimary","LabelPrimary","SuccessText","LabelSecondary"};
            for(int i=0;i<4;i++) {
                var stack=new StackPanel{VerticalAlignment=VerticalAlignment.Center};
                var head=Cols(0,-1);
                var titleRow=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};
                var dot=new System.Windows.Shapes.Ellipse{Width=6,Height=6,Margin=new Thickness(0,0,5.5,0),VerticalAlignment=VerticalAlignment.Center};
                dot.SetResourceReference(System.Windows.Shapes.Shape.FillProperty,dotKeys[i]);
                var lbl=DynLabel(labels[i],11,"LabelSecondary");
                titleRow.Children.Add(dot);titleRow.Children.Add(lbl);
                Put(head,titleRow,0);
                shares[i]=DynLabel("",11,"LabelTertiary");Put(head,shares[i],1);stack.Children.Add(head);
                values[i]=DynLabel("0 B",16.5,valKeys[i]);
                values[i].FontWeight=FontWeights.SemiBold;
                values[i].Margin=new Thickness(0,2,0,0);stack.Children.Add(values[i]);
                var card=new Border{Margin=new Thickness(4,0,4,0),Padding=new Thickness(12,0,10,0),CornerRadius=new CornerRadius(9),BorderThickness=new Thickness(1),Child=stack};
                card.SetResourceReference(Border.BackgroundProperty,"SurfaceInset");
                card.SetResourceReference(Border.BorderBrushProperty,"SurfaceCardBorder");
                UI<UniformGrid>("Totals").Children.Add(card);
            }
            C("Outlet").SelectionChanged+=(s,e)=>{
                if(syncFilter || C("Outlet").SelectedIndex<0)return;
                filterKey=filterKeys[C("Outlet").SelectedIndex];
                if(filterKey=="D") K("Proxied").IsChecked=false;
                UpdateBoard();
            };
            foreach(string k in new[]{"Detail","Live","Proxied"})K(k).Click+=(s,e)=>{if(K("Proxied").IsChecked==true && filterKey=="D")filterKey="";UpdateBoard();};
            T("Search").TextChanged+=(s,e)=>UpdateBoard();
            C("BoardTarget").SelectionChanged+=(s,e)=>{
                if(!loading && !syncBoardTarget){StyleBoardTarget();SelectFlow();}
            };
            UI<DataGrid>("Traffic").SelectionChanged+=(s,e)=>SelectFlow();
            var grid=UI<DataGrid>("Traffic");
            grid.PreviewMouseRightButtonDown+=(s,e)=>{
                var dep=e.OriginalSource as DependencyObject;
                while(dep!=null && !(dep is DataGridRow))dep=VisualTreeHelper.GetParent(dep);
                var row=dep as DataGridRow;
                if(row!=null){row.IsSelected=true;grid.SelectedItem=row.Item;}
            };
            grid.ContextMenu=new ContextMenu();
            grid.ContextMenuOpening+=(s,e)=>OpenTrafficMenu(grid,e);
            B("DirectApp").Click+=async(s,e)=>await ApplySelectedBoardRule(true);
            B("DirectWeb").Click+=async(s,e)=>await ApplySelectedBoardRule(false);
            B("ResetTotals").Click+=(s,e)=>{
                meter.ResetTotals();T("Search").Clear();UpdateBoard();
                if(Running)L("Speed").Text="↓ 0 B/s     ↑ 0 B/s      代理 0 B";
                Note("已清空本工具的本次统计，不影响服务商账单和当前连接。",false);
            };
        }
        bool syncBoardTarget;
        string CurrentBoardTarget {
            get {
                int i=C("BoardTarget").SelectedIndex;
                return i>=0 && i<actions.Length?actions[i]:"D";
            }
        }
        void StyleBoardTarget() {
            var box=C("BoardTarget");
            string to=CurrentBoardTarget;
            box.Foreground=to=="D"?Green:to=="X"?Red:Teal;
            box.Background=Res("SurfaceControl");
            box.BorderBrush=to=="D"?Res("SuccessBorder"):to=="X"?Res("DangerBorder"):Res("ControlBorder");
        }
        void OpenTrafficMenu(DataGrid grid,ContextMenuEventArgs e) {
            var flow=grid.SelectedItem as Flow;
            bool canApp=flow!=null && flow.App!=Meter.Unknown && flow.App.EndsWith(".exe",StringComparison.OrdinalIgnoreCase);
            string host=null;
            if(flow!=null && K("Detail").IsChecked==true)try {host=Inputs.Domain(flow.Host);}catch {}
            bool canWeb=host!=null;
            if(!canApp && !canWeb){e.Handled=true;return;}
            var menu=grid.ContextMenu;
            menu.Items.Clear();
            Action<bool,string> addSection=(isApp,val)=>{
                string kind=isApp?"app":"web";
                var existing=Draft.Items.FirstOrDefault(x=>x.Kind==kind && x.Value.Equals(val,StringComparison.OrdinalIgnoreCase));
                var sub=new MenuItem{Header=(isApp?"程序 (":"网站 (")+val+") 改走"};
                foreach(var t in Draft.Targets) {
                    string target=t;
                    var item=new MenuItem{Header=LineLabel(target),IsChecked=existing!=null && existing.On && existing.To==target};
                    item.Click+=async(o,ev)=>await ApplyBoardRule(isApp,val,target);
                    sub.Items.Add(item);
                }
                menu.Items.Add(sub);
                if(existing!=null) {
                    var rm=new MenuItem{Header=(isApp?"移除程序规则 (":"移除网站规则 (")+val+")",Foreground=Red};
                    rm.Click+=async(o,ev)=>await RemoveBoardRule(kind,val);
                    menu.Items.Add(rm);
                }
            };
            if(canApp)addSection(true,flow.App);
            if(canApp && canWeb)menu.Items.Add(new Separator());
            if(canWeb)addSection(false,host);
        }
        void SelectFlow() {
            var flow=UI<DataGrid>("Traffic").SelectedItem as Flow;
            bool canApp=flow!=null && flow.App!=Meter.Unknown && flow.App.EndsWith(".exe",StringComparison.OrdinalIgnoreCase);
            string host=null;
            if(flow!=null && K("Detail").IsChecked==true)try {host=Inputs.Domain(flow.Host);}catch {}
            bool canWeb=host!=null;
            B("DirectApp").IsEnabled=canApp;
            B("DirectWeb").IsEnabled=canWeb;
            string targetName=Draft==null?"直连":Draft.Name(CurrentBoardTarget);
            B("DirectApp").ToolTip=canApp?"将程序 "+flow.App+" 改走「"+targetName+"」":"请先选中有效的程序连接";
            B("DirectWeb").ToolTip=canWeb?"将网站 "+host+"（含子域名）改走「"+targetName+"」":"请开启「按网站展开」并选中域名连接";
            var bar=UI<Border>("RuleActionBar");
            if(bar!=null) {
                bar.BorderBrush=flow!=null?Res("AccentBorder"):Res("SurfaceCardBorder");
                bar.Background=flow!=null?Res("AccentSoft"):Res("SurfaceInset");
            }
            var hint=L("FlowRuleHint");
            hint.Foreground=flow!=null?Ink:Muted;
            if(flow==null) {
                hint.Text="选中连接后可一键修改出口，也支持右键菜单";
                hint.ToolTip=hint.Text;return;
            }
            string obj=canApp && canWeb?flow.App+" · "+host:canApp?flow.App:canWeb?host:flow.Host;
            string eff="";
            if(Draft!=null && (canApp || canWeb)) {
                try {
                    var hit=Policy.Preview(Draft,canApp?flow.App:"",canWeb?host:"");
                    string route=hit==null?Policy.Fallback(Draft):hit.To;
                    eff=hit==null?"   ·   当前默认："+Draft.Name(route):"   ·   当前预计："+Draft.Name(route);
                } catch {}
            }
            hint.Text="已选："+obj+eff;
            hint.ToolTip=hint.Text;
        }
        async Task ApplySelectedBoardRule(bool app) {
            var row=UI<DataGrid>("Traffic").SelectedItem as Flow;
            if(row==null)return;
            await ApplyBoardRule(app,app?row.App:row.Host,CurrentBoardTarget);
        }
        async Task ApplyBoardRule(bool app,string rawValue,string to) {
            if(busy || Draft==null || closing)return;
            if(Policy.IsLine(to) && CatalogData.Current(Draft,to)==null) {
                Note("「"+Draft.Name(to)+"」所选节点不可用，请先在「线路管理」重选。",true);return;
            }
            bool quick=Running && !dirty;
            Item item;
            try {
                item=app?new Item("app",Inputs.App(rawValue),"D"):new Item("web",Inputs.Domain(rawValue),"D");
                item.To=to;
            } catch(Exception ex){Note(ex.Message,true);return;}
            UpsertRuleItems(new List<Item>{item},false);
            string objLabel=(app?"程序 ":"网站 ")+item.Value;
            string routeLabel=Draft.Name(to);
            if(quick) {
                await SaveOrStart(false);
                if(!dirty)Note("已将"+objLabel+"改走「"+routeLabel+"」并立即生效，旧连接已断开。"+(app?"（网站与阻止规则仍优先）":""),false);
            } else {
                Note("已将 "+objLabel+" 改为「"+routeLabel+"」。"+(app?"网站与阻止规则仍优先。":"含其子域名。")+(Running?"当前有其他未保存改动，请点击「保存并应用」。":"请保存设置或启动分流。"),false);
            }
        }
        async Task RemoveBoardRule(string kind,string value) {
            if(busy || Draft==null || closing)return;
            var old=Draft.Items.FirstOrDefault(x=>x.Kind==kind && x.Value.Equals(value,StringComparison.OrdinalIgnoreCase));
            if(old==null)return;
            bool quick=Running && !dirty;
            Draft.Items.Remove(old);Changed();RenderRules();SelectFlow();
            string label=(kind=="app"?"程序 ":"网站 ")+old.Value;
            if(quick) {
                await SaveOrStart(false);
                if(!dirty)Note("已移除"+label+"的分流规则并立即生效。",false);
            } else {
                Note("已移除"+label+"的分流规则。"+(Running?"当前有其他未保存改动，请点击「保存并应用」。":"请保存设置或启动分流。"),false);
            }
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
            var rows=meter.Rows(K("Detail").IsChecked==true,K("Live").IsChecked==true,T("Search").Text,K("Proxied").IsChecked==true,filterKey);
            if(grid.ContextMenu==null || !grid.ContextMenu.IsOpen) {
                var selected=grid.SelectedItem as Flow;
                var scroll=grid.Template==null?null:grid.Template.FindName("DG_ScrollViewer",grid) as ScrollViewer;
                var offset=scroll==null?0:scroll.VerticalOffset;
                grid.ItemsSource=rows;
                if(selected!=null)grid.SelectedItem=rows.FirstOrDefault(r=>r.Line==selected.Line ||
                    (K("Detail").IsChecked!=true && r.App==selected.App && r.Key==selected.Key));
                if(scroll!=null && offset>0)scroll.ScrollToVerticalOffset(offset);
                SelectFlow();
            }
            L("TrafficEmpty").Visibility=rows.Length>0?Visibility.Collapsed:Visibility.Visible;
            L("TrafficEmpty").Text=!Running && meter.Total==0?"启动后，这里会显示经过 VPN-switch 的连接。":"暂时没有符合条件的连接";
            L("TrafficNote").Text="活跃 "+meter.Active+" 条连接   ·   仅统计经由本机入口的会话流量，不含服务商倍率（明细仅留内存）";
        }
    }
}
