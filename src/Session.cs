using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Threading.Tasks;
using Forms=System.Windows.Forms;
using Drawing=System.Drawing;

namespace SwitchDesk {
    internal partial class Desk {
        string activeRoute;
        async Task SaveOrStart(bool start,ProxyState takeOver=null) {
            if(busy || Draft==null || closing)return;
            bool wasRunning=Running;
            bool replacing=false;
            Engine candidate=null;
            try {
                ReadPort(); Draft.Validate();
                var cfg=Draft.Copy();
                // Compare the proxy at click time with the state immediately before takeover.
                var prior=start && cfg.SystemMode?os.Read():null;
                bool mayConflict=start && cfg.SystemMode && (CatalogData.Tun || CatalogData.Guard);
                Lock(true);Note("正在检查节点和分流规则…",false);
                if(start || wasRunning) {
                    var service=engine;
                    if(!wasRunning) {candidate=new Engine(Path.Combine(store.Root,"core-v2"),cfg.CorePath);service=candidate;}
                    var body=await Task.Run(()=>service.Prepare(cfg,CatalogData));
                    if(wasRunning) {
                        replacing=true;
                        await Task.Run(()=>service.Reload(body));
                    } else {
                        await Task.Run(()=>service.Start(cfg.Port,body));
                        if(cfg.SystemMode) {
                            Action<string> guard=Lease.Watch;
                            if(test)guard=id=>{};
                            lease.Acquire(cfg.Port,guard,prior);
                        }
                        engine=candidate;candidate=null;meter=new Meter();
                    }
                    active=cfg;
                    var selected=CatalogData.Current(cfg,cfg.Primary);
                    activeRoute=cfg.OnlySelected?"直连":cfg.Name(cfg.Primary)+(selected==null?"":" · "+selected.Title);
                    meter.Bind(cfg);UpdateBoard();
                }
                store.Put("universal",cfg);dirty=false;
                if(wasRunning && cfg.SystemMode && takeOver!=null) {
                    try {
                        if(!lease.Reclaim(cfg.Port,takeOver,()=>engine.OwnsPort()))
                            throw new Exception("系统代理或入口已变化，请重新确认。");
                    } catch(Exception ex){Note("本地线路已应用，但未确认接管。"+ex.Message,true);return;}
                }
                if(wasRunning && cfg.SystemMode && lease.Waiting) {
                    Note("本地线路已应用，系统代理仍在让位。关闭其他客户端的系统代理后自动接管。",false);return;
                }
                if(mayConflict)Note("分流已启动。Clash Verge 配置启用了 TUN 或代理守护，可能重复代理或抢回设置。",true);
                else Note(start?(cfg.SystemMode?"分流已启动，Windows 系统代理已指向 "+Host(cfg)+"。":"本地分流已启动，Windows 系统代理未改动。"):
                    wasRunning?"已应用，旧连接已断开。新连接将按当前规则分流。":"设置已保存在本机，尚未接管网络。",false);
                if(start && !wasRunning && windowOptions.HideOnStart && CanHide)BackgroundWindow(true);
            } catch(Exception ex) {
                if(replacing) {
                    bool restored=Stop(false);
                    Note(restored?"切换未完成，已停止分流。"+ex.Message:"切换失败，系统代理恢复仍需处理。",true);
                } else {
                    Note((Running && !wasRunning?"分流已启动，但未能保存设置。":"")+ex.Message,true);
                    if(!W.IsVisible && tray!=null)Show();
                }
            } finally {if(candidate!=null)candidate.Dispose();Lock(false);}
        }
        bool Stop(bool exit) {
            if(!Running)return true;
            bool restored=false;
            bool system=active.SystemMode;
            try {
                if(system)restored=lease.Restore(null);
            } catch(Exception ex){
                Note(ex.Message,true);
                if(!exit || !Ask("系统代理恢复失败。建议先到 Windows 设置检查代理，并运行「恢复系统代理.cmd」。仍要退出吗？"))return false;
            }
            engine.Dispose();engine=null;active=null;
            meter.Stop();UpdateBoard();Status();
            Note(!system?"已停止本地入口，系统代理未改动。":restored?"分流已停止，已恢复启动前的 Windows 代理。":"分流已停止，未覆盖其他程序的系统代理设置。",false);
            return true;
        }
        int ticks,errors;
        async Task Tick() {
            if(busy || sampling || closing)return;
            ticks++;
            if(!Running) {if(ticks%7==0)Status();return;}
            var e=engine;
            if(!e.Alive || (ticks%6==0 && !e.OwnsPort())) {
                bool done=Stop(false);
                Note(done?"独立内核已退出或本地端口丢失，已停止分流。":"独立内核已退出，请检查 Windows 代理。",true);return;
            }
            if(ticks%2==0) {
                try {
                    if(active.SystemMode) {
                        bool wasWaiting=lease.Waiting;
                        lease.Follow(active.Port,()=>e.OwnsPort());
                        if(wasWaiting!=lease.Waiting)Note(lease.Waiting?"系统代理已让位，本地分流仍运行。释放后自动恢复。":"已自动恢复系统分流。",false);
                    }
                    Status();
                } catch {Note("无法读取系统代理状态，请检查 Windows 设置。",true);}
            }
            sampling=true;
            try {
                var frame=await Task.Run(()=>Json.Parse<Frame>(e.Request("GET","/connections",null,2000)));
                if(engine!=e || busy || closing)return;
                meter.Update(frame,DateTime.UtcNow);errors=0;
                L("Speed").Text="↓ "+Meter.Size(meter.RateDown)+"/s     ↑ "+Meter.Size(meter.RateUp)+"/s      代理 "+Meter.Size(meter.Proxied);
                if(tab==1 && W.IsVisible && W.WindowState!=WindowState.Minimized)UpdateBoard();
            } catch {if(engine==e && ++errors>=3)Note("暂未读到流量，统计可能滞后。请检查独立内核。",true);}
            finally{sampling=false;}
        }
        internal void Cleanup() {
            closing=true;timer.Stop();RemoveTray();
            if(!test)Microsoft.Win32.SystemEvents.UserPreferenceChanged-=OnUserPreferenceChanged;
            if(engine!=null){
                try{if(active!=null && active.SystemMode)lease.Restore(null);}catch {}
                engine.Dispose();
            }
        }
        void Show() {
            if(closing)return;
            W.Show();if(W.WindowState==WindowState.Minimized)W.WindowState=WindowState.Normal;W.Activate();
            if(tab==1)UpdateBoard();
        }
        void PrepareTray() {
            try {
                tray=new Forms.NotifyIcon{Text="VPN-switch"};
                using(var stream=Assembly.GetExecutingAssembly().GetManifestResourceStream("switch.ico")) {
                    tray.Icon=stream==null?Drawing.SystemIcons.Application:new Drawing.Icon(stream,32,32);
                }
                tray.DoubleClick+=(s,e)=>Show();
                var menu=new Forms.ContextMenuStrip{ShowImageMargin=true,Renderer=new AppleMenuRenderer(),
                    Font=new Drawing.Font("Microsoft YaHei UI",13f,Drawing.FontStyle.Regular,Drawing.GraphicsUnit.Pixel),
                    Padding=new Forms.Padding(2,4,2,4)};
                menu.Items.Add("打开 VPN-switch",null,(s,e)=>Show());
                menu.Items.Add("流量看板",null,(s,e)=>{Show();SelectTab(1);});
                menu.Items.Add(new Forms.ToolStripSeparator());
                var routes=new Forms.ToolStripMenuItem("切换主线路");
                menu.Items.Add(routes);
                routes.DropDownOpening+=(s,e)=>{
                    routes.DropDownItems.Clear();
                    if(Draft==null)return;
                    foreach(string k in Draft.Keys) {
                        var key=k;
                        var src=Draft.Sources.FirstOrDefault(x=>x.Id==key);
                        string caption=(src!=null && src.IsPreset?"    ↳ ":"")+Draft.Name(key).Replace("&","&&");
                        var option=new Forms.ToolStripMenuItem(caption){Checked=Draft.Primary==key};
                        option.Click+=async(a,b)=>{
                            if(busy)return;
                            if(!Running){Show();await Choose(key,true);return;}
                            await Choose(key,true);
                            if(!Running || active.Primary!=key || dirty)Show();
                        };
                        routes.DropDownItems.Add(option);
                    }
                };
                menu.Items.Add("管理线路",null,(s,e)=>{Show();SelectTab(4);});
                menu.Items.Add(new Forms.ToolStripSeparator());
                var stop=menu.Items.Add("停止分流",null,(s,e)=>{if(!busy && !picking && !Stop(false))Show();});
                menu.Opening+=(s,e)=>{e.Cancel=picking || preferencesOpen || closing;stop.Enabled=Running && !busy;routes.Enabled=Draft!=null && Draft.Sources.Count>0 && !busy;};
                menu.Items.Add("设置",null,(s,e)=>{Show();Safe(OpenPreferences);});
                menu.Items.Add("退出并恢复",null,(s,e)=>RequestExit());
                tray.ContextMenuStrip=menu;tray.Visible=true;
            }catch {RemoveTray();}
        }
    }
}
