using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Threading.Tasks;

namespace SwitchDesk {
    internal partial class Desk {
        static void Caption(Panel panel,string text) {
            var label=Label(text,13,Ink);label.Margin=new Thickness(0,12,0,6);label.FontWeight=FontWeights.SemiBold;panel.Children.Add(label);
        }
        static TextBlock Hint(Panel panel,string text) {
            var l=Label(text,12,Muted);l.LineHeight=21;l.TextWrapping=TextWrapping.Wrap;l.Margin=new Thickness(0,8,0,0);
            panel.Children.Add(l);return l;
        }
        static PasswordBox SecretBox() {
            return new PasswordBox{Height=36,Padding=new Thickness(9,0,9,0),BorderThickness=new Thickness(1),BorderBrush=Brush("#CDDCE5"),
                Background=Brushes.White,FontSize=14,VerticalContentAlignment=VerticalAlignment.Center,MaxLength=12000};
        }
        void SourceDialog(Source original,string dropped=null) {
            var d=Dialog(original==null?"添加线路 · VPN-switch":"编辑线路 · VPN-switch",600,595);
            d.Name="FeedDialog";
            var dock=new DockPanel{Margin=new Thickness(24,13,24,22)};d.Content=dock;
            var stack=new StackPanel();var bottom=new StackPanel();DockPanel.SetDock(bottom,Dock.Bottom);dock.Children.Add(bottom);
            var scroll=new ScrollViewer{Content=stack,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};dock.Children.Add(scroll);
            var err=Hint(bottom,"");err.Foreground=Red;
            var actionsBar=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right,Margin=new Thickness(0,11,0,0)};
            bottom.Children.Add(actionsBar);
            var cancel=Button("取消","Ghost");cancel.Width=87;cancel.IsCancel=true;
            var save=Button("添加","Primary");save.MinWidth=115;save.Margin=new Thickness(9,0,0,0);
            actionsBar.Children.Add(cancel);actionsBar.Children.Add(save);
            bool auto=original!=null && original.Auto;
            string[] types={"url","file","http","socks5","text"};
            string[] labels={"订阅链接  ·  HTTPS","本地配置文件  ·  YAML / JSON / TXT","其他客户端  ·  HTTP 或混合端口","其他客户端  ·  SOCKS5 端口","粘贴节点链接或 Clash 配置文本"};
            Caption(stack,"来源类型");
            var type=new ComboBox{ItemsSource=auto?new[]{original.KindText+" · 自动发现"}:labels,IsEnabled=original==null};
            stack.Children.Add(type);
            Caption(stack,"线路名称");
            var name=new TextBox{Name="EntryName",Tag="给线路起个好记的名字，例如「工作专用」",Text=original==null?"":original.Title,MaxLength=42};
            type.Name="EntryType";save.Name="EntrySubmit";
            stack.Children.Add(name);
            var url=new StackPanel();Caption(url,"订阅地址（粘贴后隐藏）");
            var address=SecretBox();address.Name="EntryLink";url.Children.Add(address);
            Hint(url,"仅接受 HTTPS，另支持本机 HTTP 订阅服务。点击读取时才会访问链接，更新失败不会覆盖原缓存。仅导入可信订阅。");
            Hint(url,"链接和必要的节点参数随设置用当前 Windows 账号加密保存。不会自动续订或定时测速。");
            var file=new StackPanel();Caption(file,"本机文件");
            var path=new TextBox{Tag="请选择含代理节点的订阅或配置文件"};var fileGrid=Cols(0,-1);
            var browse=Button("浏览…",null);browse.Margin=new Thickness(10,0,0,0);Put(fileGrid,path,0);Put(fileGrid,browse,1);file.Children.Add(fileGrid);
            Hint(file,"保留原文件路径。启动或重读时提取节点，不执行配置里的脚本，不继承路由与监听设置。仅有远程 providers 的配置请改用实际节点文件。");
            var local=new StackPanel();
            Caption(local,"客户端在本机监听的端口");
            var portRow=Cols(-1,0,-1);
            var prefix=Label("127.0.0.1  :",14,Muted);prefix.Margin=new Thickness(0,0,9,0);Put(portRow,prefix,0);
            var port=new TextBox{Name="EntryPort",Tag="端口号，例如 7897",MaxLength=5};Put(portRow,port,1);
            var fill=Button("读取当前系统代理",null);fill.Margin=new Thickness(10,0,0,0);
            fill.Click+=(s,e)=>{
                try {
                    var current=os.Read();
                    if((current.Flags&2)==0 || !System.Text.RegularExpressions.Regex.IsMatch(current.Server??"",@"^(127\.0\.0\.1|localhost):\d+$") ||
                        current.Server=="127.0.0.1:"+Draft.Port)throw new Exception();
                    port.Text=current.Server.Split(':')[1];err.Text="";
                } catch {err.Text="当前没有可引用的本机手动代理，请手动填写其他端口。";}
            };
            Put(portRow,fill,2);local.Children.Add(portRow);
            Caption(local,"端口认证（可选）");
            var login=Cols(0,0);var user=new TextBox{Tag="用户名",Margin=new Thickness(0,0,6,0)};
            var password=SecretBox();password.Margin=new Thickness(6,0,0,0);password.ToolTip="密码";
            var passGrid=new Grid();passGrid.Children.Add(password);
            var passHint=Label("密码",13,Brush("#778D9D"));passHint.IsHitTestVisible=false;passHint.Margin=new Thickness(16,0,0,0);
            passGrid.Children.Add(passHint);
            password.PasswordChanged+=(s,e)=>passHint.Visibility=password.Password.Length==0?Visibility.Visible:Visibility.Collapsed;
            Put(login,user,0);Put(login,passGrid,1);local.Children.Add(login);
            Hint(local,"只连接本机。请保持上游客户端运行，关闭它的系统代理守护。上游自己的分流仍可能直连，切勿让它转发回 VPN-switch。");
            var paste=new StackPanel();Caption(paste,"节点链接 / Base64 / 配置正文");
            var text=new TextBox{Height=116,AcceptsReturn=true,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,TextWrapping=TextWrapping.Wrap,
                VerticalContentAlignment=VerticalAlignment.Top,Padding=new Thickness(9,7,9,7),Tag="每行一个节点链接，或粘贴完整配置"};
            paste.Children.Add(text);Hint(paste,"支持常见 SS、VMess、VLESS、Trojan 等格式。只保存提取出的节点，更新时重新粘贴。");
            var from=new StackPanel();
            Hint(from,"这是自动发现的客户端缓存。只修改在 VPN-switch 内显示的名称，不改原订阅。");
            foreach(var p in new[]{url,file,local,paste,from})stack.Children.Add(p);
            Action refresh=()=>{
                int n=type.SelectedIndex;
                d.Height=auto?355:n==0?456:n==1?445:n==4?523:493;
                url.Visibility=!auto && n==0?Visibility.Visible:Visibility.Collapsed;
                file.Visibility=!auto && n==1?Visibility.Visible:Visibility.Collapsed;
                local.Visibility=!auto && (n==2 || n==3)?Visibility.Visible:Visibility.Collapsed;
                paste.Visibility=!auto && n==4?Visibility.Visible:Visibility.Collapsed;
                from.Visibility=auto?Visibility.Visible:Visibility.Collapsed;
                save.Content=original!=null?(n==0 && !auto && address.Password!=original.Location?"读取并替换":"确认修改"):n==0?"读取并添加":"添加线路";
                err.Text="";
            };
            type.SelectionChanged+=(s,e)=>refresh();address.PasswordChanged+=(s,e)=>refresh();
            if(original!=null){
                if(original.Kind=="url")address.Password=original.Location;
                if(original.Kind=="file")path.Text=original.Location;
                if(original.LocalPort){user.Text=original.User??"";password.Password=original.Pass??"";port.Text=original.Port.ToString();}
                if(original.Kind=="text")text.Tag="留空保留已有节点；粘贴文本可替换";
            }
            if(dropped!=null) {
                if(dropped.StartsWith("https://",StringComparison.OrdinalIgnoreCase) || dropped.StartsWith("http://",StringComparison.OrdinalIgnoreCase))address.Password=dropped;
                else text.Text=dropped;
            }
            type.SelectedIndex=auto?0:original!=null?Array.IndexOf(types,original.Kind):text.Text!=""?4:0;
            refresh();
            browse.Click+=(s,e)=>{
                var picker=FilePicker(false);
                if(picker.ShowDialog(d)==true){
                    path.Text=picker.FileName;
                    if(string.IsNullOrWhiteSpace(name.Text))name.Text=Path.GetFileNameWithoutExtension(path.Text);
                }
            };
            bool working=false;
            d.Closing+=(s,e)=>{if(working)e.Cancel=true;};
            save.Click+=async(s,e)=>{
                if(working)return;
                try {
                    var src=original==null?new Source{Kind=types[type.SelectedIndex]}:original.Clone();
                    src.Title=Source.SafeTitle(name.Text);
                    if(Draft.Sources.Any(f=>f.Id!=src.Id && src.Title.Equals(f.Title,StringComparison.OrdinalIgnoreCase)))throw new Exception("线路名称重复，请换个名字。");
                    if(src.Kind=="url")src.Location=address.Password.Trim();
                    if(src.Kind=="file")src.Location=path.Text.Trim().Trim('"');
                    if(src.LocalPort){
                        int number;int.TryParse(port.Text.Trim(),out number);src.Port=number;
                        src.User=user.Text;src.Pass=password.Password;
                    }
                    src.Check();
                    bool fetch=src.Kind=="url" && (original==null || original.Location!=src.Location);
                    string raw=src.Kind=="text"?text.Text.Trim():"";
                    working=true;dock.IsEnabled=false;err.Text="正在读取并检查节点…";
                    if(fetch || raw.Length>0)await Task.Run(()=>src.Import(fetch?Downloads.Fetch(src.Location):raw));
                    if(src.Kind=="text" && string.IsNullOrEmpty(src.Data))throw new Exception("请粘贴节点或配置正文。");
                    try{ReadPort();CommitSource(src);}catch(InvalidDataException){throw new Exception("文件格式不支持或过大，请检查文件。");}
                    catch(UnauthorizedAccessException){throw new Exception("无法访问这个文件。");}
                    catch(IOException){throw new Exception("无法读取所选文件，请检查文件是否存在。");}
                    SourceChanged((original==null?"已添加「":"已修改「")+src.Title+"」，共 "+CatalogData.List(src.Id).Length+" 个节点。");
                    working=false;d.Close();UI<ScrollViewer>("FeedScroll").ScrollToBottom();
                }catch(Exception ex){
                    err.Text=ex.Message.Contains("://")?"无法导入这条线路，请检查输入。":ex.Message;
                } finally {working=false;dock.IsEnabled=true;}
            };
            d.Loaded+=(s,e)=>name.Focus();
            d.ShowDialog();
        }
        static string SuggestPresetTitle(Config cfg,Source parent,Node node,string ignoreId) {
            string fallback=parent.Title+" 预设";
            string baseName=Source.Clean(node==null?"":node.Title,fallback);
            if(new[]{"直连","阻止","跟随主线路","未归属","全部出口"}.Contains(baseName))baseName=fallback;
            if(baseName.Length>34)baseName=baseName.Substring(0,34).Trim();
            Func<string,bool> taken=t=>cfg.Sources.Any(x=>x.Id!=ignoreId && x.Title.Equals(t,StringComparison.OrdinalIgnoreCase));
            if(!taken(baseName))return baseName;
            string pShort=parent.Title.Length>16?parent.Title.Substring(0,16).Trim():parent.Title;
            string withParent=pShort+" · "+baseName;
            if(withParent.Length>42)withParent=withParent.Substring(0,42).Trim();
            if(!taken(withParent))return withParent;
            for(int i=2;i<100;i++) {
                string suffix=" ("+i+")";
                string stem=baseName.Length+suffix.Length>42?baseName.Substring(0,42-suffix.Length).Trim():baseName;
                string candidate=stem+suffix;
                if(!taken(candidate))return candidate;
            }
            return "预设 "+Guid.NewGuid().ToString("N").Substring(0,6);
        }
        void PresetDialog(Source parent,Source editing=null,bool stayOnTab=false) {
            if(parent==null || parent.IsPreset || parent.LocalPort)throw new Exception("该来源不支持添加预设节点。");
            var allNodes=CatalogData.List(parent.Id);
            if(allNodes.Length==0)throw new Exception("请先确保该来源已读取到可用节点。");
            var d=Dialog(editing==null?"添加预设节点 · "+parent.Title:"编辑预设节点 · "+parent.Title,560,460);
            d.Name="PresetDialog";
            var dock=new DockPanel{Margin=new Thickness(24,13,24,22)};d.Content=dock;
            var stack=new StackPanel();var bottom=new StackPanel();DockPanel.SetDock(bottom,Dock.Bottom);dock.Children.Add(bottom);
            var scroll=new ScrollViewer{Content=stack,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};dock.Children.Add(scroll);
            var err=Hint(bottom,"");err.Foreground=Red;
            var actionsBar=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right,Margin=new Thickness(0,11,0,0)};
            bottom.Children.Add(actionsBar);
            var cancel=Button("取消","Ghost");cancel.Width=87;cancel.IsCancel=true;
            var save=Button(editing==null?"添加预设":"保存修改","Primary");save.Name="PresetSubmit";save.MinWidth=115;save.Margin=new Thickness(9,0,0,0);
            actionsBar.Children.Add(cancel);actionsBar.Children.Add(save);
            Caption(stack,"所属来源");
            var ownerLabel=Label(parent.Title+"  ·  "+parent.KindText+"（"+allNodes.Length+" 个节点）",13,Ink);
            ownerLabel.FontWeight=FontWeights.SemiBold;ownerLabel.ToolTip=ownerLabel.Text;stack.Children.Add(ownerLabel);
            Caption(stack,"选择节点");
            var filterBox=new TextBox{Name="PresetNodeFilter",Height=33,Margin=new Thickness(0,0,0,8),Tag="输入关键词筛选节点，例如 香港 / 日本 / 美国"};
            stack.Children.Add(filterBox);
            var nodeBox=new ComboBox{Name="PresetNode",DisplayMemberPath="Title",IsTextSearchEnabled=true};
            TextSearch.SetTextPath(nodeBox,"Title");
            stack.Children.Add(nodeBox);
            Node initialNode=editing!=null
                ?CatalogData.Current(Draft,editing.Id)??allNodes[0]
                :(Draft.RootOf(Draft.Primary)==parent
                    ?CatalogData.Current(Draft,Draft.Primary)??CatalogData.Current(Draft,parent.Id)??allNodes[0]
                    :CatalogData.Current(Draft,parent.Id)??allNodes[0]);
            Caption(stack,"预设名称");
            var nameBox=new TextBox{Name="PresetName",MaxLength=42,Tag="给预设起个名字，例如「香港日常」「日本-AI」"};
            stack.Children.Add(nameBox);
            Hint(stack,"预设节点与所属来源共享订阅数据，更新订阅或重读本机时会自动同步。可在首页和托盘一键热切换为主线路，也可在「分流规则」中单独指定给特定网站或程序。");
            bool manualName=editing!=null;
            bool settingName=false;
            bool filtering=false;
            Action<string> setAutoName=value=>{
                settingName=true;
                try {nameBox.Text=value;} finally {settingName=false;}
            };
            nameBox.TextChanged+=(s,e)=>{if(!settingName)manualName=true;};
            if(editing!=null)setAutoName(editing.Title);
            else setAutoName(SuggestPresetTitle(Draft,parent,initialNode,null));
            Action applyFilter=()=>{
                filtering=true;
                try {
                    string kw=filterBox.Text.Trim();
                    var prev=nodeBox.SelectedItem as Node??initialNode;
                    var list=kw==""?allNodes:allNodes.Where(n=>n.Title.IndexOf(kw,StringComparison.OrdinalIgnoreCase)>=0).ToArray();
                    nodeBox.ItemsSource=list;
                    var keep=prev!=null?list.FirstOrDefault(n=>n.Id==prev.Id):null;
                    nodeBox.SelectedItem=keep??list.FirstOrDefault();
                    nodeBox.IsEnabled=list.Length>0;
                    if(list.Length==0){nodeBox.Text="未找到匹配节点";nodeBox.Foreground=Muted;}
                    else nodeBox.Foreground=Ink;
                } finally {filtering=false;}
            };
            applyFilter();
            filterBox.TextChanged+=(s,e)=>{
                applyFilter();
                if(!manualName){
                    var sel=nodeBox.SelectedItem as Node;
                    if(sel!=null)setAutoName(SuggestPresetTitle(Draft,parent,sel,null));
                }
                err.Text="";
            };
            nodeBox.SelectionChanged+=(s,e)=>{
                if(filtering || manualName)return;
                var sel=nodeBox.SelectedItem as Node;
                if(sel!=null)setAutoName(SuggestPresetTitle(Draft,parent,sel,null));
            };
            save.Click+=(s,e)=>{
                try {
                    var selected=nodeBox.SelectedItem as Node;
                    if(selected==null)throw new Exception("请选择一个有效节点。");
                    string title=Source.SafeTitle(nameBox.Text);
                    string targetId=editing==null?"":editing.Id;
                    if(Draft.Sources.Any(f=>f.Id!=targetId && f.Title.Equals(title,StringComparison.OrdinalIgnoreCase)))
                        throw new Exception("线路或预设名称重复，请换个名字。");
                    var item=editing==null?new Source{Id="p"+Guid.NewGuid().ToString("N"),Kind="preset",Parent=parent.Id}:editing.Clone();
                    item.Title=title;
                    ReadPort();CommitPreset(item,selected.Id);
                    SourceChanged((editing==null?"已添加预设「":"已更新预设「")+item.Title+"」（"+selected.Title+"）。",!stayOnTab);
                    d.Close();
                } catch(Exception ex) {
                    err.Text=ex.Message.Contains("://")?"无法保存这个预设，请检查输入。":ex.Message;
                }
            };
            d.Loaded+=(s,e)=>{if(editing==null)filterBox.Focus();else nameBox.Focus();};
            d.ShowDialog();
        }
    }
}
