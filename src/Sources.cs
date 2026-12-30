using System;
using System.IO;
using System.IO.Compression;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using System.Security.Cryptography;
using System.Web.Script.Serialization;

namespace SwitchDesk {
    internal static class Embedded {
        static readonly Lazy<Assembly> yaml=new Lazy<Assembly>(()=>{
            using(var raw=Assembly.GetExecutingAssembly().GetManifestResourceStream("YamlDotNet.dll.gz"))
            using(var gz=new GZipStream(raw,CompressionMode.Decompress))
            using(var temp=new MemoryStream()) { gz.CopyTo(temp);return Assembly.Load(temp.ToArray()); }
        });
        internal static void Init() {
            AppDomain.CurrentDomain.AssemblyResolve+=(o,e)=>new AssemblyName(e.Name).Name=="YamlDotNet"?yaml.Value:null;
        }
    }

    static class CoreFinder {
        public static string Resolve(string selected) {
            if(!string.IsNullOrEmpty(selected))return selected;
            var roots=new List<string>{Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Programs")};
            try {roots.AddRange(DriveInfo.GetDrives().Where(d=>d.DriveType==DriveType.Fixed).Select(d=>d.RootDirectory.FullName));} catch {}
            return roots.Select(d=>Path.Combine(d,"Clash Verge","verge-mihomo.exe")).FirstOrDefault(File.Exists)??"";
        }
    }

    public class Source {
        public string Id {get;set;}
        public string Title {get;set;}
        public string Kind {get;set;}
        public string Location {get;set;}
        public int Port {get;set;}
        public string User {get;set;}
        public string Pass {get;set;}
        // Remote and pasted material is normalized to an encrypted node cache at save time.
        public string Data {get;set;}
        public string Updated {get;set;}
        public string Parent {get;set;}
        public Source(){Id="s"+Guid.NewGuid().ToString("N");}
        public Source Clone(){return (Source)MemberwiseClone();}
        [ScriptIgnore]public bool LocalPort {get{return Kind=="http" || Kind=="socks5";}}
        [ScriptIgnore]public bool Auto {get{return Kind=="verge" || Kind=="aky";}}
        [ScriptIgnore]public bool IsPreset {get{return Kind=="preset";}}
        [ScriptIgnore]public string KindText {get{
            switch(Kind) {
                case "verge":return "Clash Verge";case "aky":return "艾可云";
                case "http":return "HTTP 端口";case "socks5":return "SOCKS5 端口";
                case "file":return "本地文件";case "text":return "粘贴导入";case "url":return "订阅链接";
                case "preset":return "预设节点";
                default:throw new Exception("不能识别的来源。");
            }
        }}
        public static string Hash(string value) {
            using(var h=SHA256.Create())return BitConverter.ToString(h.ComputeHash(Encoding.UTF8.GetBytes(value))).Replace("-","").ToLowerInvariant();
        }
        public static string Clean(string value,string fallback) {
            string s=Regex.Replace(value??"",@"[\x00-\x1f\x7f\u202a-\u202e\u2066-\u2069]"," ").Trim();
            if(s.Contains("://") || s.Length>200 || s.Length==0 || s.IndexOf("token=",StringComparison.OrdinalIgnoreCase)>=0)return fallback;
            return s;
        }
        public static string SafeTitle(string name) {
            name=(name??"").Trim();
            if(name.Length==0 || name.Length>42 || Clean(name,"")!=name || new[]{"直连","阻止","跟随主线路","未归属","全部出口"}.Contains(name))
                throw new Exception("请用 1–42 个字符的名称，不要填写链接或保留名称。");
            return name;
        }
        public void Check() {
            if(!Policy.IsLine(Id) || SafeTitle(Title)!=Title)throw new Exception("线路标识或名称无效。");
            if(LocalPort) {
                if(Port<1 || Port>65535)throw new Exception("客户端监听端口应为 1 至 65535。");
                if(!string.IsNullOrEmpty(Pass) && string.IsNullOrEmpty(User))throw new Exception("请填写端口认证的用户名。");
            } else if(Kind=="url") Downloads.Validate(Location);
            else if(Kind=="file" || Auto) {
                if(string.IsNullOrWhiteSpace(Location) || !Path.IsPathRooted(Location) || Location.StartsWith(@"\\") || Location.StartsWith("//"))
                    throw new Exception("请选择本机上的订阅文件。");
            } else if(Kind=="preset") {
                if(!Policy.IsLine(Parent) || Parent==Id || !string.IsNullOrEmpty(Data))
                    throw new Exception("预设节点必须关联有效的父级来源。");
            } else if(Kind!="text")throw new Exception("线路来源类型无效。");
        }
        public void Import(string raw) {
            var list=NodeReader.Read(raw);
            if(list.Length==0)throw new Exception("未找到支持的代理节点。请提供含 proxies 的 Clash 配置或常用节点链接列表。");
            var encoded=Json.Encode(list);
            if(encoded.Length>12582912)throw new Exception("订阅内容过大，未更新。");
            Data=encoded;Updated=DateTime.Now.ToString("yyyy-MM-dd HH:mm");
        }
        public Node[] Read() {
            Check();
            if(IsPreset)throw new Exception("预设节点由所属来源读取。");
            if(LocalPort) {
                var args=new Dictionary<string,object>{{"server","127.0.0.1"},{"port",Port},{"type",Kind}};
                if(!string.IsNullOrEmpty(User)){args["username"]=User;args["password"]=Pass??"";}
                return new[]{new Node{Id="local",Title=Kind.ToUpperInvariant()+"  ·  127.0.0.1:"+Port,Args=args}};
            }
            if(Kind=="file" || Auto)return NodeReader.Read(NodeReader.ReadFile(Location));
            if(string.IsNullOrEmpty(Data))throw new Exception("还没有节点缓存，请点更新。");
            return Json.Parse<Node[]>(Data);
        }
    }

    public partial class Config {
        public List<Source> Sources {get;set;}
        public List<string> Ignored {get;set;}
        public bool SyncClients {get;set;}
        public string CorePath {get;set;}
        [ScriptIgnore]public string[] Keys {get{return Sources.Select(x=>x.Id).ToArray();}}
        [ScriptIgnore]public string[] Targets {get{return new[]{"D","F"}.Concat(Keys).Concat(new[]{"X"}).ToArray();}}
        public string Name(string key) {
            var s=Sources.FirstOrDefault(x=>x.Id==key);return s==null?Policy.Builtin(key):s.Title;
        }
        public IEnumerable<Source> PresetsOf(string parentId) {
            return Sources.Where(x=>x.IsPreset && x.Parent==parentId);
        }
        public Source RootOf(string key) {
            var s=Sources.FirstOrDefault(x=>x.Id==key);
            if(s==null)return null;
            return s.IsPreset?Sources.FirstOrDefault(x=>x.Id==s.Parent):s;
        }
        public void ValidateSources() {
            if(Sources==null || Ignored==null || Sources.Any(s=>s==null) ||
                Keys.Distinct().Count()!=Sources.Count ||
                Sources.Select(s=>s.Title).Distinct(StringComparer.OrdinalIgnoreCase).Count()!=Sources.Count)
                throw new Exception("存在重复或不完整的线路。");
            if(Sources.Count==0?Primary!=null:!Keys.Contains(Primary))throw new Exception("请选择一条主线路。");
            if(Sources.Sum(x=>(long)(x.Data??"").Length)>48000000)throw new Exception("订阅缓存过大，建议改用本地文件导入。");
            foreach(var s in Sources) {
                s.Check();
                if(s.IsPreset) {
                    var p=Sources.FirstOrDefault(x=>x.Id==s.Parent);
                    if(p==null || p.IsPreset || p.LocalPort)throw new Exception("预设「"+s.Title+"」关联的来源无效。");
                }
                if(s.LocalPort && s.Port==Port)throw new Exception("「"+s.Title+"」指向本工具自己的入口，请改用其他端口，防止循环。");
            }
        }
        public void Upsert(Source s) {
            if(Sources.Any(x=>x.Id!=s.Id && x.Title.Equals(s.Title,StringComparison.OrdinalIgnoreCase)))
                throw new Exception("该线路名称已经存在，请换个名字。");
            s.Check();
            if(s.IsPreset) {
                var p=Sources.FirstOrDefault(x=>x.Id==s.Parent);
                if(p==null || p.IsPreset || p.LocalPort)throw new Exception("该来源不支持添加预设节点。");
            }
            if(s.LocalPort && s.Port==Port)throw new Exception("上游端口不能等于 VPN-switch 本地入口。");
            int index=Sources.FindIndex(x=>x.Id==s.Id);
            if(index<0) {
                if(s.IsPreset) {
                    int pos=Sources.FindLastIndex(x=>x.Id==s.Parent || x.Parent==s.Parent);
                    if(pos>=0)Sources.Insert(pos+1,s);else Sources.Add(s);
                } else Sources.Add(s);
            } else Sources[index]=s;
            if(Primary==null)Primary=s.Id;
        }
        public void DeleteSource(string id,bool blockReferences) {
            var src=Sources.Single(x=>x.Id==id);
            var victimIds=new HashSet<string>(Sources.Where(x=>x.Id==id || x.Parent==id).Select(x=>x.Id));
            var refs=Items.Where(v=>victimIds.Contains(v.To)).ToList();
            if((refs.Count>0 || victimIds.Count>1) && !blockReferences)throw new Exception("仍有规则或预设节点引用这条线路。");
            if(victimIds.Contains(Primary) && Sources.Count>victimIds.Count)throw new Exception("请先将其他线路设为主线路。");
            foreach(var v in refs)v.To="X";
            if(src.Auto && !Ignored.Contains(id))Ignored.Add(id);
            foreach(var vid in victimIds)Choices.Remove(vid);
            Sources.RemoveAll(x=>victimIds.Contains(x.Id));
            if(victimIds.Contains(Primary))Primary=null;
        }
    }

    public class Node {
        public string Id {get;set;}
        public string Title {get;set;}
        public Dictionary<string,object> Args {get;set;}
        public override string ToString(){return Title;}
    }

    internal sealed class Catalog {
        public readonly Dictionary<string,Node[]> Nodes=new Dictionary<string,Node[]>();
        public readonly Dictionary<string,string> Problems=new Dictionary<string,string>();
        public bool Tun,Guard;
        public string SyncWarning;
        public Node[] List(string key) {return key!=null && Nodes.ContainsKey(key)?Nodes[key]:new Node[0];}
        public Node Current(Config c,string k) {
            string id;return k!=null && c.Choices.TryGetValue(k,out id)?List(k).FirstOrDefault(n=>n.Id==id):null;
        }
        public void Init(Config cfg) {
            foreach(var s in cfg.Sources) {
                var ns=List(s.Id);
                if(ns.Length==0 || cfg.Choices.ContainsKey(s.Id))continue;
                var n=s.Kind=="aky"?ns.FirstOrDefault(v=>v.Title.Contains("日本")&&v.Title.Contains("x1.0")):null;
                cfg.Choices[s.Id]=(n??ns.First()).Id;
            }
        }
        public void LoadOne(Source s) {
            try {
                var ns=s.Read();
                if(ns==null || ns.Length==0)throw new InvalidDataException();
                Nodes[s.Id]=ns;Problems.Remove(s.Id);
            } catch {
                Nodes.Remove(s.Id);
                Problems[s.Id]=s.Kind=="url"?"缓存不可用，请手动更新":"文件缺失或未找到支持的节点";
            }
        }
        public void LoadPreset(Source s) {
            Node[] ns;
            if(s.Parent!=null && Nodes.TryGetValue(s.Parent,out ns) && ns.Length>0) {
                Nodes[s.Id]=ns;Problems.Remove(s.Id);
            } else {
                Nodes.Remove(s.Id);
                string problem;
                Problems[s.Id]=s.Parent!=null && Problems.TryGetValue(s.Parent,out problem)?problem:"所属来源不可用";
            }
        }
        public void RefreshPresets(Config cfg,string parentId) {
            foreach(var p in cfg.PresetsOf(parentId))LoadPreset(p);
        }
        public static Catalog Load(Config cfg) {
            var root=Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            return Load(cfg,root);
        }
        internal static Catalog Load(Config cfg,string root) {
            var data=new Catalog();
            string verge=Path.Combine(root,"io.github.clash-verge-rev.clash-verge-rev");
            try {
                var flags=NodeReader.YamlMap(NodeReader.ReadFile(Path.Combine(verge,"verge.yaml")));
                data.Tun=NodeReader.Field(flags,"enable_tun_mode").ToLowerInvariant()=="true";
                data.Guard=NodeReader.Field(flags,"enable_proxy_guard").ToLowerInvariant()=="true";
            } catch {}
            if(cfg.SyncClients)data.Discover(cfg,root,verge);
            foreach(var s in cfg.Sources.Where(x=>!x.IsPreset))data.LoadOne(s);
            foreach(var s in cfg.Sources.Where(x=>x.IsPreset))data.LoadPreset(s);
            data.Init(cfg);return data;
        }
        void Discover(Config cfg,string root,string verge) {
            var db=Path.Combine(verge,"profiles.yaml");
            string current=null;bool virgin=cfg.Sources.Count==0 && cfg.Primary==null;
            if(File.Exists(db))try {
                var doc=NodeReader.YamlMap(NodeReader.ReadFile(db));
                var items=NodeReader.ListOf(doc,"items");
                foreach(var item in items.OfType<Dictionary<string,object>>()) {
                    string kind=NodeReader.Field(item,"type");
                    if(kind!="remote" && kind!="local") continue;
                    string file=NodeReader.Field(item,"file"),uid=NodeReader.Field(item,"uid");
                    if(string.IsNullOrEmpty(file) || Path.GetFileName(file)!=file || file.IndexOfAny(Path.GetInvalidFileNameChars())>=0 ||
                        !Regex.IsMatch(file,@"\.(yaml|yml|json)$",RegexOptions.IgnoreCase))continue;
                    string id="v"+Source.Hash("verge:"+(uid.Length>0?uid:file)).Substring(0,28);
                    string name=Source.Clean(NodeReader.Field(item,"name"),"Verge 订阅");
                    name=Regex.Replace(name,@"^[^\p{L}\p{N}]+","").Trim();
                    AddAuto(cfg,id,"verge",name,Path.Combine(verge,"profiles",file));
                    if(uid!="" && uid==NodeReader.Field(doc,"current") && cfg.Keys.Contains(id))current=id;
                }
            } catch {SyncWarning="Clash Verge 的订阅索引读取失败，已保留原有线路。";}
            string aky=Path.Combine(root,"tidalab","tmp.yaml");
            if(File.Exists(aky))AddAuto(cfg,"auto_tidalab","aky","AKY-JaPAN",aky);
            if(virgin && current!=null)cfg.Primary=current;
        }
        static void AddAuto(Config c,string id,string kind,string name,string path) {
            if(c.Ignored.Contains(id))return;
            var old=c.Sources.FirstOrDefault(s=>s.Id==id);
            if(old!=null){old.Location=path;return;}
            if(name.Length==0 || new[]{"直连","阻止","跟随主线路","未归属","全部出口"}.Contains(name))name="订阅";
            if(name.Length>33)name=name.Substring(0,33);
            var title=name;int i=2;
            while(c.Sources.Any(s=>s.Title.Equals(title,StringComparison.OrdinalIgnoreCase)))title=name+" ("+(i++)+")";
            c.Upsert(new Source{Id=id,Title=title,Kind=kind,Location=path});
        }
        // Only this one-time import knows the names used by the old three-slot release.
        public void Migrate(Config c,bool hasLegacy) {
            var lines=c.Sources;
            var map=new Dictionary<string,Source>();
            map["A"]=lines.FirstOrDefault(x=>x.Kind=="verge" && x.Title.Equals("Classical",StringComparison.OrdinalIgnoreCase));
            map["B"]=lines.FirstOrDefault(x=>x.Kind=="verge" && x.Title.Equals("SakuraCat",StringComparison.OrdinalIgnoreCase));
            map["C"]=lines.FirstOrDefault(x=>x.Kind=="aky");
            bool sameMachine=map.Values.All(x=>x!=null);
            if(!hasLegacy && !sameMachine)return;
            foreach(var pair in map) {
                string key=pair.Key;var s=pair.Value;
                string old;
                if(s!=null && hasLegacy && c.Choices.TryGetValue(key,out old))c.Choices[s.Id]=old;
                else if(s!=null && sameMachine) {
                    var pick=List(s.Id).FirstOrDefault(n=>key=="A"?n.Title.StartsWith("1x | 日本S"):key=="B"?n.Title=="香港-中转 01":n.Title.Contains("①日本")&&n.Title.Contains("x1.0"));
                    if(pick!=null)c.Choices[s.Id]=pick.Id;
                }
                c.Choices.Remove(key);
                foreach(var r in c.Items.Where(r=>r.To==key))r.To=s==null?"X":s.Id;
            }
            if(hasLegacy && c.Primary!=null && map.ContainsKey(c.Primary)){
                var match=map[c.Primary];
                c.Primary=match!=null?match.Id:c.Keys.FirstOrDefault();
                if(match==null)SyncWarning="旧版主线路已缺失，请确认主线路。缺失线路的指定规则已改为阻止。";
            } else if(sameMachine)c.Primary=map["B"].Id;
        }
        public object[] ReadSelected(Config cfg,IEnumerable<string> keys) {
            var nodes=new List<object>();
            foreach(var k in keys) {
                var n=Current(cfg,k);
                if(n==null || n.Args==null)throw new Exception("「"+cfg.Name(k)+"」所选节点不可用。请到线路管理重新选择，不会自动绕过规则。");
                var proxy=new Dictionary<string,object>(n.Args);
                string host=NodeReader.Field(proxy,"server");
                int port;
                if(int.TryParse(NodeReader.Field(proxy,"port"),out port) && port==cfg.Port && NodeReader.IsLoopback(host))
                    throw new Exception("线路「"+cfg.Name(k)+"」会循环回本机入口，请更换端口。");
                proxy["name"]=Policy.Out(k);nodes.Add(proxy);
            }
            return nodes.ToArray();
        }
    }
}
