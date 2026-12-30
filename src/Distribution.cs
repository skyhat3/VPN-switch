using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace SwitchDesk {
    internal partial class Desk {
        void Distribution() {
            var d=Dialog("线路用量 · VPN-switch",685,536);
            d.Name="UsageDialog";
            var host=new DockPanel{Margin=new Thickness(21,14,21,18)};
            d.Content=host;
            var summary=Label("本次会话   ·   "+Meter.Size(meter.Total)+"   /   其中代理 "+Meter.Size(meter.Proxied),16,Ink);
            summary.FontWeight=FontWeights.SemiBold;summary.Margin=new Thickness(0,3,0,13);
            DockPanel.SetDock(summary,Dock.Top);host.Children.Add(summary);
            var foot=Label("打开时的快照。点击线路查看明细；没有采样到的流量不强行分配给任何线路。",12,Muted);
            foot.Margin=new Thickness(0,11,0,0);DockPanel.SetDock(foot,Dock.Bottom);host.Children.Add(foot);
            var rows=new StackPanel();host.Children.Add(new ScrollViewer{Content=rows,VerticalScrollBarVisibility=ScrollBarVisibility.Auto});
            var keys=Draft.Keys.Concat(meter.Names.Keys).Distinct().Concat(new[]{"D","?"}).OrderByDescending(k=>k=="?"?meter.Other:meter.Sum(k));
            double total=Math.Max(1,meter.Total);
            foreach(var id in keys) {
                string k=id;
                long used=k=="?"?meter.Other:meter.Sum(k);
                string title=k=="D"?"直连":k=="?"?"未归属":meter.Names.ContainsKey(k)?meter.Names[k]:Draft.Name(k);
                var line=Cols(195,0,97,65);
                var btn=Button(title,"Ghost");btn.Foreground=k=="?" || k=="D"?(k=="D"?Green:Muted):Teal;btn.ToolTip=title;
                btn.Content=Label(title,12.5,btn.Foreground);btn.HorizontalContentAlignment=HorizontalAlignment.Left;btn.Padding=new Thickness(6,0,6,0);
                btn.IsEnabled=k!="?";
                btn.Click+=(s,e)=>{filterKey=k;T("Search").Clear();K("Live").IsChecked=false;K("Proxied").IsChecked=false;UpdateBoard();d.Close();};
                Put(line,btn,0);
                var bars=new Grid();
                bars.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(Math.Min(used,total),GridUnitType.Star)});
                bars.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(Math.Max(0,total-used),GridUnitType.Star)});
                Put(bars,new Border{Background=k=="D"?Res("SuccessDot"):k=="?"?Muted:Res("Accent"),CornerRadius=new CornerRadius(4)},0);
                Put(line,new Border{Height=8,Child=bars,Margin=new Thickness(6,0,2,0),CornerRadius=new CornerRadius(4),Background=Res("TrackBg")},1);
                var amount=Label(Meter.Size(used),12.5,Ink);amount.HorizontalAlignment=HorizontalAlignment.Right;Put(line,amount,2);
                var pct=Label((used*100/total).ToString("0.#")+"%",12.5,Muted);pct.HorizontalAlignment=HorizontalAlignment.Right;Put(line,pct,3);
                rows.Children.Add(new Border{Height=44,Background=Res("SurfaceCard"),BorderBrush=Line,BorderThickness=new Thickness(0,0,0,1),Padding=new Thickness(6,0,12,0),Child=line});
            }
            d.ShowDialog();
        }
    }
}
