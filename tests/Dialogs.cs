using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using System.Windows.Media;

namespace SwitchDesk {
    internal partial class Desk {
        public void TestSourceDialog(Source original){SourceDialog(original);}
        public void TestPresetDialog(Source parent,Source editing=null,bool stayOnTab=false){PresetDialog(parent,editing,stayOnTab);}
        public void TestDistribution(){Distribution();}
        public void TestImport(string[] files){BatchImport(files);}
    }

    internal static partial class Tests {
        static IEnumerable<FrameworkElement> Tree(DependencyObject obj) {
            for(int i=0;i<VisualTreeHelper.GetChildrenCount(obj);i++){
                var child=VisualTreeHelper.GetChild(obj,i);
                var elt=child as FrameworkElement;if(elt!=null)yield return elt;
                foreach(var c in Tree(child))yield return c;
            }
        }
        static T Find<T>(Window w,string name) where T:FrameworkElement {
            return Tree(w).OfType<T>().First(x=>x.Name==name);
        }
        static void WithModal(Action open,string name,Action<Window> act) {
            Exception failure=null;
            Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle,new Action(()=>{
                var dlg=Application.Current.Windows.OfType<Window>().FirstOrDefault(w=>w.Name==name);
                try{if(dlg==null)throw new Exception("dialog not shown");act(dlg);}catch(Exception e){failure=e;}
                finally{if(dlg!=null && dlg.IsVisible)dlg.Close();}
            }));
            open();if(failure!=null)throw failure;
        }
        static void Dialogs(Config cfg) {
            var original=SynchronizationContext.Current;
            SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(Dispatcher.CurrentDispatcher));
            var testStore=new LocalStore(Path.Combine(root,"ui-fixtures"));
            var desk=new Desk(testStore,new MemoryProxy(),true);
            try {
                var cat=Catalog.Load(cfg);
                desk.Populate(cfg,cat);desk.SelectTab(4);
                int count=cfg.Sources.Count;
                WithModal(()=>desk.TestSourceDialog(null),"FeedDialog",d=>{
                    DrawWindow(d,"add-url",584,417);
                    Find<ComboBox>(d,"EntryType").SelectedIndex=2;
                    Find<TextBox>(d,"EntryName").Text="本地客户端 · 示例";
                    Find<TextBox>(d,"EntryPort").Text="15558";
                    DrawWindow(d,"add-local",584,454);Click(Find<Button>(d,"EntrySubmit"));
                });
                Ok(desk.Draft.Sources.Count==count+1 && desk.Draft.Sources.Last().Port==15558,"real modal add HTTP port becomes fourth line");
                var last=desk.Draft.Sources.Last();
                WithModal(()=>desk.TestSourceDialog(last),"FeedDialog",d=>{
                    Find<TextBox>(d,"EntryName").Text="客户端 HTTP · 示例";
                    Click(Find<Button>(d,"EntrySubmit"));
                });
                Ok(desk.Draft.Sources.Last().Id==last.Id && desk.Draft.Sources.Last().Title.StartsWith("客户端"),"modal rename keeps original identity");
                var yml=Path.Combine(root,"office.yaml");var txt=Path.Combine(root,"third-party.txt");
                File.WriteAllText(yml,fileYaml);
                File.WriteAllText(txt,B64("trojan://sample@demo.invalid:443#Mobile"));
                desk.TestImport(new[]{yml,txt});
                Ok(desk.Draft.Sources.Count==count+3 && desk.UI<ComboBox>("PrimaryLine").Items.Count==count+3,"batch YAML and TXT import - six line UI");
                desk.UI<TextBlock>("Message").Text="示例 · 原有线路加上本地端口和两份模拟配置，非真实新增订阅。";
                Draw(desk,"six",1076,890);
                desk.UI<TextBox>("FindSource").Text="office";
                Ok(desk.UI<StackPanel>("FeedRows").Children.Count==1,"source list search narrows to one");
                desk.UI<TextBox>("FindSource").Clear();
                desk.UI<ComboBox>("PrimaryLine").SelectedIndex=count+2;
                string key=desk.Draft.Sources.Last().Id;
                Ok(desk.Draft.Primary==key,"main route drop-down selects sixth source");
                desk.SelectTab(0);
                desk.UI<ComboBox>("Action").SelectedIndex=count+4;
                desk.UI<TextBox>("Input").Text="example.invalid";Click(desk.B("Add"));
                Ok(desk.Draft.Items.First().To==key,"rule selector assigns sixth source");
                Click(desk.B("Save"));WaitFor(()=>desk.UI<Grid>("Shell").IsEnabled,"settings save");
                var stored=testStore.Get<Config>("universal");stored.Validate();
                Ok(stored.Sources.Count==count+3 && stored.Primary==key && stored.Items[0].To==key,"persist multi-source config and rules together");
                var reload=Catalog.Load(stored);stored.Validate();
                Ok(reload.Current(stored,key).Title=="Mobile","saved text-file source selection reloads");
                desk.meter.Bind(stored);
                desk.meter.Update(new Frame{uploadTotal=0,downloadTotal=10500000,connections=stored.Keys.Select((k,i)=>new Wire {
                    id="id"+i,metadata=new NetMeta{process="example.exe",host="test"+i+".invalid"},chains=new[]{Policy.Out(k)},download=(6-i)*361255}).ToArray()},DateTime.UtcNow);
                desk.SelectTab(1);desk.UpdateBoard();
                desk.UI<ComboBox>("Outlet").SelectedIndex=count+4;
                Ok(desk.UI<DataGrid>("Traffic").Items.Count==1,"sixth route can be isolated on traffic board");
                WithModal(()=>desk.TestDistribution(),"UsageDialog",d=>DrawWindow(d,"usage",669,498));
                Ok(true,"per-route usage dialog renders");
                var office=desk.Draft.Sources.First(s=>s.Title=="office");
                string officeId=office.Id;
                desk.SelectTab(4);
                desk.UI<ComboBox>("PrimaryLine").SelectedIndex=desk.Draft.Sources.IndexOf(office);
                int beforePreset=desk.Draft.Sources.Count;
                WithModal(()=>desk.TestPresetDialog(office,null,true),"PresetDialog",d=>{
                    Find<TextBox>(d,"PresetNodeFilter").Text="TLS";
                    Ok(Find<ComboBox>(d,"PresetNode").Items.Count==1,"preset dialog filter narrows nodes");
                    Find<TextBox>(d,"PresetName").Text="办公 · TLS";
                    DrawWindow(d,"add-preset",544,423);
                    Click(Find<Button>(d,"PresetSubmit"));
                });
                Ok(desk.Draft.Sources.Count==beforePreset+1,"preset dialog adds preset");
                int officeIdx=desk.Draft.Sources.FindIndex(s=>s.Id==officeId);
                var preset=desk.Draft.Sources[officeIdx+1];
                Ok(preset.IsPreset && preset.Parent==officeId && desk.CatalogData.Current(desk.Draft,preset.Id).Title=="TLS","preset grouped after parent with TLS selected");
                var chips=desk.UI<WrapPanel>("PresetChips").Children.OfType<Button>().ToArray();
                var presetChip=chips.FirstOrDefault(b=>b.Content is TextBlock && ((TextBlock)b.Content).Text=="办公 · TLS");
                Ok(presetChip!=null && desk.UI<Border>("PresetBar").Visibility==Visibility.Visible,"homepage preset bar displays new preset chip");
                Click(presetChip);
                Ok(desk.Draft.Primary==preset.Id,"clicking preset chip switches primary line");
                Draw(desk,"presets-home",1076,920);
                WithModal(()=>desk.TestPresetDialog(desk.Draft.Sources[officeIdx],preset,true),"PresetDialog",d=>{
                    Find<TextBox>(d,"PresetName").Text="办公 · 主备";
                    Click(Find<Button>(d,"PresetSubmit"));
                });
                Ok(desk.Draft.Sources.Single(x=>x.Id==preset.Id).Title=="办公 · 主备","editing preset renames while preserving identity");
                Click(desk.B("Save"));WaitFor(()=>desk.UI<Grid>("Shell").IsEnabled,"save with preset");
                var withPreset=testStore.Get<Config>("universal");withPreset.Validate();
                Ok(withPreset.PresetsOf(officeId).Single().Id==preset.Id && withPreset.Primary==preset.Id,"preset persists across save and reload");
                var tabHost=(StackPanel)desk.UI<RadioButton>("Tab1").Parent;
                Ok(tabHost.Children.IndexOf(desk.UI<RadioButton>("Tab1"))<tabHost.Children.IndexOf(desk.UI<RadioButton>("Tab0")),"traffic board tab placed before routing rules tab");
                desk.SelectTab(1);
                desk.UI<ComboBox>("Outlet").SelectedIndex=0;
                desk.UpdateBoard();
                var boardGrid=desk.UI<DataGrid>("Traffic");
                boardGrid.SelectedIndex=0;
                int presetTargetIdx=Array.IndexOf(desk.Draft.Targets,preset.Id);
                desk.UI<ComboBox>("BoardTarget").SelectedIndex=presetTargetIdx;
                Click(desk.B("DirectWeb"));
                Click(desk.B("DirectApp"));
                var pickedFlow=boardGrid.SelectedItem as Flow;
                Ok(desk.UI<RadioButton>("Tab1").IsChecked==true,"traffic board rule edit stays on traffic board tab");
                Ok(desk.Draft.Items.Any(x=>x.Kind=="web" && x.Value==pickedFlow.Host && x.To==preset.Id) &&
                   desk.Draft.Items.Any(x=>x.Kind=="app" && x.Value==pickedFlow.App && x.To==preset.Id),"traffic board assigns preset outlet to website and app");
            }finally{
                desk.W.Close();desk.Cleanup();
                testStore.Remove("universal");
                SynchronizationContext.SetSynchronizationContext(original);
            }
        }
    }
}
