using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Threading.Tasks;
using Microsoft.Win32;

namespace SwitchDesk {
    internal partial class Desk {
        readonly Dictionary<string,string> probeResults=new Dictionary<string,string>();
        bool syncing;
        string[] actions=new string[0];
        string LineLabel(string key) {
            var s=Draft==null?null:Draft.Sources.FirstOrDefault(x=>x.Id==key);
            return s!=null && s.IsPreset?"↳ "+s.Title:Draft.Name(key);
        }
        void SetActions(string preferred) {
            var oldBoard=C("BoardTarget");
            string prevBoard=oldBoard!=null && oldBoard.SelectedIndex>=0 && oldBoard.SelectedIndex<actions.Length?actions[oldBoard.SelectedIndex]:"D";
            actions=Draft.Targets;
            var captions=actions.Select(LineLabel).ToArray();
            C("Action").ItemsSource=captions;
            C("Action").SelectedIndex=Math.Max(0,Array.IndexOf(actions,preferred));
            if(oldBoard!=null) {
                syncBoardTarget=true;
                try {
                    oldBoard.ItemsSource=captions;
                    int idx=Array.IndexOf(actions,prevBoard);
                    oldBoard.SelectedIndex=idx>=0?idx:Math.Max(0,Array.IndexOf(actions,"D"));
                } finally {syncBoardTarget=false;}
                StyleBoardTarget();
            }
        }
        void SetupSources() {
            B("PickProxy").Click+=async(s,e)=>{
                try {await PickProxy();} catch(Exception ex){Note(ex.Message,true);}
            };
            B("AddSource").Click+=(s,e)=>Safe(()=>SourceDialog(null));
            B("TestNode").Click+=async(s,e)=>{if(Draft.Primary!=null)await Probe(Draft.Primary,B("TestNode"));};
            C("PrimaryLine").SelectionChanged+=async(s,e)=>{
                int index=C("PrimaryLine").SelectedIndex;
                if(loading || syncing || index<0 || index>=Draft.Sources.Count)return;
                await Choose(Draft.Sources[index].Id,false);
            };
            C("PrimaryNode").SelectionChanged+=(s,e)=>{
                if(loading || syncing)return;
                var n=C("PrimaryNode").SelectedItem as Node;if(n!=null)ChooseNode(Draft.Primary,n);
            };
            T("FindSource").TextChanged+=(s,e)=>{if(Draft!=null && CatalogData!=null)RenderFeedRows();};
            K("AutoSync").Click+=async(s,e)=>{
                Draft.SyncClients=K("AutoSync").IsChecked==true;Changed();
                if(Draft.SyncClients)await ReadCatalog(false);
            };
            B("RecoverSources").Click+=async(s,e)=>{
                Draft.Ignored.Clear();Draft.SyncClients=true;Changed();await ReadCatalog(false);
            };
            B("ImportFiles").Click+=(s,e)=>Safe(()=>{
                var d=FilePicker(true);if(d.ShowDialog(W)==true)BatchImport(d.FileNames);
            });
            B("UpdateFeeds").Click+=async(s,e)=>await UpdateLinks(null);
            B("Distribution").Click+=(s,e)=>Safe(Distribution);
        }
        void RenderSources() {
            syncing=true;
            try {
                var line=C("PrimaryLine");var node=C("PrimaryNode");
                line.ItemsSource=Draft.Sources.Select(s=>LineLabel(s.Id)).ToArray();line.SelectedIndex=Array.IndexOf(Draft.Keys,Draft.Primary);
                line.IsEnabled=Draft.Sources.Count!=0;
                if(!line.IsEnabled)line.Text="请先添加线路";
                line.ToolTip=Draft.Primary==null?"未选择":Draft.Name(Draft.Primary);
                FillNode(node,Draft.Primary);
                string k=Draft.Primary;
                B("TestNode").Content=k!=null && probeResults.ContainsKey(k)?probeResults[k]:"检测";
                B("TestNode").IsEnabled=CatalogData.Current(Draft,k)!=null;
                K("AutoSync").IsChecked=Draft.SyncClients;
                B("RecoverSources").Visibility=Draft.Ignored.Count>0?Visibility.Visible:Visibility.Collapsed;
                B("UpdateFeeds").IsEnabled=Draft.Sources.Any(s=>s.Kind=="url");
                RenderPresetBar();
                RenderFeedRows();
            } finally {syncing=false;}
        }
        void RenderPresetBar() {
            var bar=UI<Border>("PresetBar");
            var chips=UI<WrapPanel>("PresetChips");
            chips.Children.Clear();
            var parent=Draft.RootOf(Draft.Primary);
            if(parent==null || parent.LocalPort) {bar.Visibility=Visibility.Collapsed;return;}
            bar.Visibility=Visibility.Visible;
            L("PresetTitle").Text=parent.Title+" · 预设";
            L("PresetTitle").ToolTip=parent.Title+" 的预设节点（无未保存改动时点击立即生效）";
            var presets=Draft.PresetsOf(parent.Id).ToArray();
            Func<Source,bool,Button> makeChip=(src,isDefault)=>{
                var current=CatalogData.Current(Draft,src.Id);
                bool active=Draft.Primary==src.Id;
                var label=new TextBlock{Text=isDefault?"默认":src.Title,MaxWidth=175,TextTrimming=TextTrimming.CharacterEllipsis};
                var btn=new Button{Content=label,Height=26,Padding=new Thickness(10,0,10,0),Margin=new Thickness(0,0,6,5),FontSize=12};
                btn.FontWeight=active?FontWeights.SemiBold:FontWeights.Medium;
                btn.Background=current==null?Res("DangerSoft"):active?Res("AccentSoft"):Res("SurfaceInset");
                btn.BorderBrush=current==null?Res("DangerBorder"):active?Res("AccentBorder"):Res("SurfaceCardBorder");
                btn.Foreground=current==null?Red:active?Teal:Ink;
                btn.IsEnabled=current!=null;
                btn.ToolTip=(isDefault?parent.Title+"（默认）":src.Title)+"\n节点："+(current==null?"原节点已失效，请重选":current.Title)+
                    (isDefault?"\n点击切换回该来源默认节点":"\n点击切换为主线路，右键可编辑、检测或移除");
                string targetId=src.Id;
                btn.Click+=async(s,e)=>await Choose(targetId,false);
                if(!isDefault) {
                    var menu=new ContextMenu{PlacementTarget=btn,Placement=System.Windows.Controls.Primitives.PlacementMode.Bottom};
                    var edit=new MenuItem{Header="编辑预设"};
                    edit.Click+=(o,e)=>Safe(()=>PresetDialog(parent,src,true));menu.Items.Add(edit);
                    var testItem=new MenuItem{Header="检测连通性",IsEnabled=current!=null};
                    testItem.Click+=async(o,e)=>await Probe(targetId,B("TestNode"));menu.Items.Add(testItem);
                    var remove=new MenuItem{Header="移除预设",Foreground=Red};
                    remove.Click+=(o,e)=>Safe(()=>DeleteSource(src));menu.Items.Add(remove);
                    btn.ContextMenu=menu;
                }
                return btn;
            };
            bool canAdd=CatalogData.List(parent.Id).Length>0;
            if(presets.Length==0) {
                var add=Button("＋ 存为预设","Tinted");add.Height=26;add.Padding=new Thickness(10,0,10,0);
                add.Margin=new Thickness(0,0,0,2);add.FontSize=11.5;
                add.ToolTip="将当前来源的常用节点存为预设，支持一键切换或独立分流";
                add.IsEnabled=canAdd;add.Click+=(s,e)=>Safe(()=>PresetDialog(parent,null,true));
                chips.Children.Add(add);
            } else {
                chips.Children.Add(makeChip(parent,true));
                foreach(var p in presets)chips.Children.Add(makeChip(p,false));
                var add=Button("＋ 添加预设","Tinted");add.Height=26;add.Padding=new Thickness(10,0,10,0);
                add.Margin=new Thickness(0,0,0,5);add.FontSize=11.5;
                add.IsEnabled=canAdd;add.Click+=(s,e)=>Safe(()=>PresetDialog(parent,null,true));
                chips.Children.Add(add);
            }
        }
        void FillNode(ComboBox combo,string k) {
            var nodes=CatalogData.List(k);
            var selected=CatalogData.Current(Draft,k);
            combo.DisplayMemberPath="Title";combo.IsTextSearchEnabled=true;TextSearch.SetTextPath(combo,"Title");
            combo.ItemsSource=nodes;combo.SelectedItem=selected;combo.IsEnabled=nodes.Length>0;
            if(selected==null) {
                combo.Text=k==null?"暂无节点":nodes.Length==0?"未读取到节点":"原节点已失效，请重选";
                combo.Foreground=Muted;
            }else combo.Foreground=Ink;
            combo.ToolTip=selected==null?combo.Text:selected.Title;
        }
        void ChooseNode(string key,Node n) {
            if(string.IsNullOrEmpty(key) || n==null)return;
            Draft.Choices[key]=n.Id;probeResults.Remove(key);
            Changed();RenderSources();
        }
        void RenderFeedRows() {
            var rows=UI<StackPanel>("FeedRows");
            rows.Children.Clear();var filter=T("FindSource").Text.Trim();
            Action<Source,Source> addRow=(src,parent)=>{
                string key=src.Id;
                bool isPreset=parent!=null;
                bool chosen=Draft.Primary==key;
                var nodes=CatalogData.List(key);
                var current=CatalogData.Current(Draft,key);
                var grid=Cols(180,0,78,72,62);
                var title=new StackPanel{VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(0,0,8,0)};
                var label=Label(isPreset?"↳ "+src.Title:src.Title,isPreset?12.5:13,chosen?Teal:Ink);
                label.ToolTip=src.Title;label.FontWeight=FontWeights.SemiBold;
                title.Children.Add(label);
                string subText;
                if(isPreset)subText="预设 · "+parent.Title+(current==null?" · 待检查":"");
                else {
                    int pc=Draft.PresetsOf(key).Count();
                    subText=src.KindText+" · "+(current==null?"待检查":nodes.Length+" 节点")+(pc>0?" · "+pc+" 预设":"");
                }
                var detail=Label(subText,11,current==null?Red:Muted);
                detail.Margin=new Thickness(0,2,0,0);
                detail.ToolTip=CatalogData.Problems.ContainsKey(key)?CatalogData.Problems[key]:
                    isPreset?"与「"+parent.Title+"」共享节点数据":
                    src.Kind=="file" || src.Auto?src.Location:
                    src.Updated!=null?"最近导入："+src.Updated:src.KindText;
                title.Children.Add(detail);
                if(isPreset) {
                    var wrap=Cols(-1,0);
                    Put(wrap,new Border{Width=2.5,CornerRadius=new CornerRadius(1.25),Background=Res(chosen?"Accent":"AccentBorder"),Margin=new Thickness(4,9,8,9)},0);
                    Put(wrap,title,1);Put(grid,wrap,0);
                } else Put(grid,title,0);
                var box=new ComboBox{Height=isPreset?29:30,Margin=new Thickness(0,0,8,0)};
                FillNode(box,key);
                box.SelectionChanged+=(s,e)=>{if(!syncing && !loading)ChooseNode(key,box.SelectedItem as Node);};Put(grid,box,1);
                var button=Button(chosen?"✓ 主线路":"设为主线","Ghost");button.Height=26;button.Padding=new Thickness(6,0,6,0);
                button.FontSize=11.5;button.Foreground=chosen?Green:Muted;button.Margin=new Thickness(3,0,3,0);
                button.Background=chosen?Res("SuccessSoft"):Res("SurfaceInset");
                button.BorderBrush=chosen?Res("SuccessBorder"):Brushes.Transparent;
                button.Click+=async(s,e)=>await Choose(key,false);button.IsEnabled=current!=null;Put(grid,button,2);
                var check=Button(probeResults.ContainsKey(key)?probeResults[key]:"检测","Ghost");check.Height=26;check.FontSize=11.5;
                check.Padding=new Thickness(4,0,4,0);check.IsEnabled=current!=null;check.Foreground=Teal;
                check.Click+=async(s,e)=>await Probe(key,check);Put(grid,check,3);
                var more=Button("管理 ▾","Ghost");more.Padding=new Thickness(4,0,4,0);more.Height=26;more.FontSize=11.5;
                more.Click+=(s,e)=>OpenMenu(src,more);Put(grid,more,4);
                rows.Children.Add(new Border{Child=grid,Height=isPreset?48:54,
                    Background=chosen?Res("AccentSoft"):isPreset?Res("RowAltHover"):Brushes.Transparent,
                    BorderBrush=Line,BorderThickness=new Thickness(0,0,0,1),
                    Padding=new Thickness(10,0,8,0)});
            };
            foreach(var p in Draft.Sources.Where(x=>!x.IsPreset)) {
                var children=Draft.PresetsOf(p.Id).ToArray();
                bool parentMatch=filter=="" || (p.Title+" "+p.KindText).IndexOf(filter,StringComparison.OrdinalIgnoreCase)>=0;
                if(parentMatch) {
                    addRow(p,null);
                    foreach(var c in children)addRow(c,p);
                } else {
                    foreach(var c in children) {
                        var cur=CatalogData.Current(Draft,c.Id);
                        string hay=c.Title+" "+c.KindText+" "+p.Title+" "+(cur==null?"":cur.Title);
                        if(hay.IndexOf(filter,StringComparison.OrdinalIgnoreCase)>=0)addRow(c,p);
                    }
                }
            }
            if(rows.Children.Count==0) {
                var empty=Label(filter!=""?"未找到匹配线路":"点「＋ 添加线路」，或把本地订阅文件拖进窗口。",14,Muted);
                empty.Margin=new Thickness(0,48,0,0);empty.HorizontalAlignment=HorizontalAlignment.Center;rows.Children.Add(empty);
            }
        }
        void OpenMenu(Source s,Button where) {
            var menu=new ContextMenu{PlacementTarget=where,Placement=System.Windows.Controls.Primitives.PlacementMode.Bottom};
            if(s.IsPreset) {
                var edit=new MenuItem{Header="编辑预设"};
                edit.Click+=(o,e)=>Safe(()=>PresetDialog(Draft.RootOf(s.Id),s,false));menu.Items.Add(edit);
                var remove=new MenuItem{Header="移除预设",Foreground=Red};
                remove.Click+=(o,e)=>Safe(()=>DeleteSource(s));menu.Items.Add(remove);
            } else {
                if(!s.LocalPort) {
                    var addPreset=new MenuItem{Header="＋ 添加预设节点",IsEnabled=CatalogData.List(s.Id).Length>0};
                    addPreset.Click+=(o,e)=>Safe(()=>PresetDialog(s,null,false));menu.Items.Add(addPreset);
                }
                var edit=new MenuItem{Header=s.Auto?"修改名称":"编辑线路"};
                edit.Click+=(o,e)=>Safe(()=>SourceDialog(s));menu.Items.Add(edit);
                if(s.Kind=="url") {
                    var update=new MenuItem{Header="更新此订阅"};
                    update.Click+=async(o,e)=>await UpdateLinks(s);menu.Items.Add(update);
                } else if(s.Auto || s.Kind=="file") {
                    var update=new MenuItem{Header="重读本地文件"};
                    update.Click+=async(o,e)=>await ReadCatalog(false);menu.Items.Add(update);
                }
                var remove=new MenuItem{Header="移除线路",Foreground=Red};remove.Click+=(o,e)=>Safe(()=>DeleteSource(s));menu.Items.Add(remove);
            }
            where.ContextMenu=menu;menu.IsOpen=true;
        }
        void SourceChanged(string note,bool showSourcesTab=true) {
            string old=C("Action").SelectedIndex>=0 && C("Action").SelectedIndex<actions.Length?actions[C("Action").SelectedIndex]:null;
            SetActions(old);
            RenderSources();RenderRules();RenderPresets();Changed();
            if(showSourcesTab) {T("FindSource").Clear();SelectTab(4);}
            Note(note+(Running?"  点击「保存并应用」生效。":"  点击「保存设置」或启动分流。"),false);
        }
        void DeleteSource(Source s) {
            var children=s.IsPreset?new Source[0]:Draft.PresetsOf(s.Id).ToArray();
            var victimIds=new HashSet<string>(new[]{s.Id}.Concat(children.Select(x=>x.Id)));
            if(victimIds.Contains(Draft.Primary) && Draft.Sources.Count>victimIds.Count)
                throw new Exception("这条线路或下属预设正在作为主线，请先选择其他主线路。");
            int references=Draft.Items.Count(x=>victimIds.Contains(x.To));
            string childWarn=children.Length==0?"":("\n\n同时会移除其下 "+children.Length+" 个预设节点。");
            string warning=childWarn+(references==0?"":("\n\n有 "+references+" 条指定线路的规则将改为「阻止」，避免自动切换到其他出口。可取消并先手动改规则。"));
            if(!Ask("确定移除「"+s.Title+"」？不会删除客户端或原文件。"+warning))return;
            Draft.DeleteSource(s.Id,true);
            foreach(var vid in victimIds) {CatalogData.Nodes.Remove(vid);CatalogData.Problems.Remove(vid);probeResults.Remove(vid);}
            SourceChanged("已从本工具移除「"+s.Title+"」。",tab==4);
        }
        async Task UpdateLinks(Source one) {
            var feeds=Draft.Sources.Where(x=>x.Kind=="url" && (one==null || x.Id==one.Id)).ToArray();
            if(feeds.Length==0 || busy)return;
            if(!Ask("现在通过系统网络设置请求 "+feeds.Length+" 条订阅链接？将更新缓存，不做节点测速；下载失败时保留旧数据。"))return;
            int ok=0;var failed=new List<string>();
            var progress=Dialog("更新链接订阅",486,192);
            var body=new StackPanel{Margin=new Thickness(22,20,22,13)};
            var status=Label("正在检查订阅…",14,Ink);body.Children.Add(status);
            var bar=new ProgressBar{Height=7,Margin=new Thickness(0,15,0,16),Foreground=Teal,Minimum=0,Maximum=feeds.Length};
            body.Children.Add(bar);
            var cancel=Button("取消更新",null);cancel.HorizontalAlignment=HorizontalAlignment.Right;body.Children.Add(cancel);
            var stop=new System.Threading.CancellationTokenSource();
            progress.Content=body;bool done=false;
            Action requestStop=()=>{stop.Cancel();cancel.IsEnabled=false;status.Text="正在停止更新…";};
            cancel.Click+=(o,e)=>requestStop();
            progress.Closing+=(o,e)=>{if(!done){e.Cancel=true;requestStop();}};
            Lock(true);
            try {
                progress.Show();
                foreach(var f in feeds) {
                    if(stop.IsCancellationRequested)break;
                    status.Text="正在更新 "+(ok+failed.Count+1)+" / "+feeds.Length+"  ·  "+f.Title;
                    try {
                        var next=f.Clone();
                        await Task.Run(()=>next.Import(Downloads.Fetch(next.Location,stop.Token)));
                        if(stop.IsCancellationRequested)break;
                        CommitSource(next);ok++;
                    } catch(OperationCanceledException){break;}
                    catch(Exception ex){failed.Add(f.Title+"："+(ex.Message.Contains("://")?"更新失败":ex.Message));}
                    bar.Value=ok+failed.Count;
                }
                done=true;progress.Close();
                if(ok>0)SourceChanged("已更新 "+ok+" 条订阅。");
                if(stop.IsCancellationRequested)Note("已取消。已更新 "+ok+" 条，未完成的订阅保留原缓存。",false);
                if(failed.Count>0){
                    Note("已更新 "+ok+" 条，失败 "+failed.Count+" 条。失败的订阅仍使用以前的缓存。",true);
                    MessageBox.Show(W,string.Join("\n",failed.Take(10)),"订阅更新结果");
                }
            } finally{done=true;if(progress.IsVisible)progress.Close();stop.Dispose();Lock(false);}
        }
        void CommitPreset(Source item,string nodeId) {
            var parentNodes=CatalogData.List(item.Parent);
            if(!parentNodes.Any(n=>n.Id==nodeId))throw new Exception("所选节点在来源中不存在。");
            var c=Draft.Copy();c.Upsert(item);c.Choices[item.Id]=nodeId;c.Validate();
            Draft=c;CatalogData.LoadPreset(item);probeResults.Remove(item.Id);
        }
        void CommitSource(Source item) {
            var list=item.Read();
            if(list.Length==0)throw new Exception("未找到可导入的节点，原配置已保留。");
            var c=Draft.Copy();c.Upsert(item);c.Validate();
            var prev=Draft.Sources.FirstOrDefault(s=>s.Id==item.Id);
            if(prev!=null && prev.Kind!=item.Kind)c.Choices.Remove(item.Id);
            Draft=c;CatalogData.Nodes[item.Id]=list;CatalogData.Problems.Remove(item.Id);probeResults.Remove(item.Id);
            CatalogData.RefreshPresets(Draft,item.Id);
            foreach(var p in Draft.PresetsOf(item.Id))probeResults.Remove(p.Id);
            CatalogData.Init(Draft);
        }
        static OpenFileDialog FilePicker(bool many) {
            return new OpenFileDialog{Filter="订阅文件|*.yaml;*.yml;*.json;*.txt;*.conf|所有文件|*.*",Multiselect=many,CheckFileExists=true};
        }
        void BatchImport(string[] files) {
            if(files.Length==0)return;
            var fail=new List<string>();int ok=0;
            foreach(var file in files) {
                try {
                    string basic=Source.Clean(Path.GetFileNameWithoutExtension(file),"本地线路");
                    if(basic.Length>33)basic=basic.Substring(0,33);
                    var name=basic;int i=2;
                    while(Draft.Sources.Any(s=>s.Title.Equals(name,StringComparison.OrdinalIgnoreCase)))name=basic+" ("+(i++)+")";
                    CommitSource(new Source{Kind="file",Title=name,Location=Path.GetFullPath(file)});ok++;
                }catch{fail.Add(Path.GetFileName(file));}
            }
            if(ok>0)SourceChanged("已导入 "+ok+" 个本地文件。");
            if(fail.Count>0)Note("成功 "+ok+" 个，无法解析："+string.Join("、",fail.Take(5))+"。请选择含节点的配置文件。",true);
        }
        void HandleDrop(IDataObject obj) {
            var files=obj.GetData(DataFormats.FileDrop) as string[];
            if(files!=null && files.Length>0 && files.All(p=>new[]{".yaml",".yml",".json",".txt",".conf"}.Contains(Path.GetExtension(p).ToLowerInvariant()))) {
                BatchImport(files);return;
            }
            if(tab==4 && files==null) {
                var text=obj.GetData(DataFormats.UnicodeText) as string;
                if(!string.IsNullOrWhiteSpace(text)){SourceDialog(null,text.Trim());return;}
                Note("请粘贴订阅链接或拖入本地文件。",true);return;
            }
            AddItems(Dropped.Get(obj,CurrentAction));
        }
    }
}
