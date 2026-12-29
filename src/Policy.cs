using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace SwitchDesk {
    public class Item {
        public string Kind {get;set;}
        public string Value {get;set;}
        public string To {get;set;}
        public bool On {get;set;}
        public Item() { On=true; }
        public Item(string kind,string value,string to) : this() {Kind=kind;Value=value;To=to;}
        public string Key {get {return Kind+":"+Value;}}
        public string Label {get {return Kind=="set"?Presets.By(Value).Name:Value;}}
    }

    public class Preset {
        public string Id,Name;
        public string[] Apps,Domains;
        public bool Default;
        public Preset(string id,string label,string apps,string domains,bool use) {
            Id=id;Name=label;Default=use;
            Apps=apps.Split(new[]{';'},StringSplitOptions.RemoveEmptyEntries);
            Domains=domains.Split(new[]{' '},StringSplitOptions.RemoveEmptyEntries);
        }
        public string Description {get {return string.Join("、",Apps.Concat(Domains));}}
        public string Summary {get {return string.Format("{0} 个程序  ·  {1} 个域名",Apps.Length,Domains.Length);}}
    }
    public static class Presets {
        public static readonly Preset[] All={
            new Preset("bili","哔哩哔哩","bilibili.exe;哔哩哔哩.exe",
                "bilibili.com bilivideo.com bilivideo.cn bilivideo.net bilibili.tv bilibili.cn bilibili.net hdslb.com hdslb.net biliapi.net biliapi.com biligame.com biligame.net b23.tv bilicdn1.com bilicdn2.com bilicdn3.com bilicdn4.com bilicdn5.com acgvideo.com acg.tv bili22.cn bili2233.cn bili23.cn bili33.cn bilicomic.com bilicomics.com biligo.com biliimg.com im9.com",true),
            new Preset("short","抖音、快手与小红书","douyin.exe;抖音.exe;kwai.exe;xiaohongshu.exe",
                "douyin.com douyinvod.com douyinpic.com douyincdn.com iesdouyin.com byteimg.com kuaishou.com gifshow.com kwaicdn.com xiaohongshu.com xhscdn.com xhslink.com",true),
            new Preset("tv","腾讯视频、爱奇艺与优酷","qqlive.exe;qyclient.exe;youku.exe;mgtv.exe",
                "v.qq.com video.qq.com gtimg.com tc.qq.com iqiyi.com qiyi.com iqiyipic.com qy.net youku.com ykimg.com mgtv.com hunantv.com",true),
            new Preset("music","网易云音乐、QQ 音乐与酷狗","cloudmusic.exe;qqmusic.exe;kugou.exe;kuwo.exe",
                "music.163.com music.126.net y.qq.com music.qq.com qqmusic.qq.com qqmusic.tc.qq.com kugou.com kuwo.cn",true),
            new Preset("im","微信、QQ 与钉钉","wechat.exe;weixin.exe;wechatapp.exe;qq.exe;tim.exe;dingtalk.exe",
                "weixin.qq.com wx.qq.com wechat.com qpic.cn qlogo.cn qqmail.com mail.qq.com dingtalk.com",true),
            new Preset("disk","百度网盘、夸克与阿里云盘","baidunetdisk.exe;baidunetdiskhost.exe;quarkclouddrive.exe;aliyundrive.exe;alipan.exe",
                "pan.baidu.com yun.baidu.com baidupcs.com pan.quark.cn aliyundrive.com alipan.com aliyundrive.net",true),
            new Preset("shop","淘宝、京东与拼多多","aliworkbench.exe;qianniu.exe",
                "taobao.com tmall.com tbcdn.cn alicdn.com jd.com 360buyimg.com jd.hk pinduoduo.com yangkeduo.com pddpic.com",true),
            new Preset("live","斗鱼、虎牙与直播伴侣","douyu.exe;huya.exe;直播伴侣.exe",
                "douyu.com douyucdn.cn douyucdn2.cn douyuscdn.com huya.com msstatic.com huyaimg.com",true),
            new Preset("search","百度、知乎与微博","baidu.exe;weibo.exe",
                "baidu.com bdstatic.com zhihu.com zhimg.com weibo.com weibo.cn sinaimg.cn",false),
            new Preset("game","Steam 下载与游戏更新","steamservice.exe",
                "steamcontent.com steamserver.net steampipe.steamcontent.com download.epicgames.com epicgames-download1.akamaized.net",false),
            new Preset("os","Windows 与 Office 更新","officeclicktorun.exe",
                "windowsupdate.com update.microsoft.com download.microsoft.com delivery.mp.microsoft.com officecdn.microsoft.com",false),
            new Preset("browser","常用浏览器","chrome.exe;msedge.exe;firefox.exe;brave.exe;vivaldi.exe;opera.exe","",false),
            new Preset("download","迅雷与下载工具","thunder.exe;thunderplatform.exe;idman.exe;aria2c.exe;qbittorrent.exe;motrix.exe",
                "xunlei.com thunderurl.com",false),
            new Preset("ai","常用 AI 服务","chatgpt.exe;claude.exe;codex.exe",
                "chatgpt.com openai.com oaistatic.com oaiusercontent.com claude.ai anthropic.com claude.com gemini.google.com",false)
        };
        public static Preset By(string id) { return All.First(p=>p.Id==id); }
    }

    public partial class Config {
        public string Primary {get;set;}
        public bool OnlySelected {get;set;}
        public bool SystemMode {get;set;}
        public int Port {get;set;}
        public Dictionary<string,string> Choices {get;set;}
        public List<Item> Items {get;set;}
        public Config() {
            Port=17890; SystemMode=true;
            Sources=new List<Source>();Ignored=new List<string>();SyncClients=true;
            Choices=new Dictionary<string,string>();
            Items=new List<Item>();
        }
        public static Config Defaults() {
            var c=new Config();
            foreach(var p in Presets.All.Where(p=>p.Default)) c.Items.Add(new Item("set",p.Id,"D"));
            return c;
        }
        public Config Copy() {
            var c=(Config)MemberwiseClone();
            c.Choices=new Dictionary<string,string>(Choices);
            c.Items=Items.Select(x=>new Item(x.Kind,x.Value,x.To){On=x.On}).ToList();
            c.Sources=Sources.Select(s=>s.Clone()).ToList();
            c.Ignored=new List<string>(Ignored);
            return c;
        }
        public void Validate() {
            if (Port<1024 || Port>65535) throw new Exception("端口请填写 1024 到 65535 之间的数字。");
            ValidateSources();
            if (Choices==null || Items==null || Items.Count>2000)
                throw new Exception("设置无效或规则超过 2000 条。");
            var keys=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var valid=new HashSet<string>(Targets);
            foreach(var v in Items) {
                if (v==null || !valid.Contains(v.To) || !keys.Add(v.Key))
                    throw new Exception("存在重复规则或无效的出口。");
                if(v.Kind=="set") {Presets.By(v.Value);continue;}
                if(v.Kind!="app" && v.Kind!="web") throw new Exception("规则类型错误。");
                var cleaned=v.Kind=="app"?Inputs.App(v.Value):Inputs.Domain(v.Value);
                if (v.Value!=cleaned) throw new Exception("规则格式需要修正。");
            }
        }
    }
    public static class Json {
        static JavaScriptSerializer Serializer() {return new JavaScriptSerializer{MaxJsonLength=100000000,RecursionLimit=28};}
        public static string Encode(object v) {return Serializer().Serialize(v);}
        public static T Parse<T>(string text) {return Serializer().Deserialize<T>(text);}
    }

    public static class Inputs {
        public static string App(string raw) {
            string s=(raw??"").Trim().Trim('"').Replace('/','\\');
            s=s.Substring(s.LastIndexOf('\\')+1).Trim().ToLowerInvariant();
            if (!s.EndsWith(".exe",StringComparison.OrdinalIgnoreCase)) s+=".exe";
            if (s.Length<5 || s.Length>200 || s.StartsWith(".") || s.IndexOfAny(Path.GetInvalidFileNameChars())>=0 ||
                s.Contains(",") || s.Contains(";") || s.Contains("，") || s.Contains("；") || s.Any(Char.IsControl) ||
                s.Substring(0,s.Length-4).EndsWith(" ") || s.Contains("://"))
                throw new Exception("请输入有效的程序名，例如 chrome.exe。");
            return s;
        }
        public static string Domain(string raw) {
            string s=(raw??"").Trim();
            if(s.StartsWith("*.")) s=s.Substring(2);
            if (s.Length==0 || s.Length>8192 || s.Any(Char.IsControl) || s.Contains("\\"))
                throw new Exception("请输入有效域名或 HTTP(S) 网址。");
            Uri uri;
            if (s.StartsWith("//")) s="https:"+s;
            if (!s.Contains("://")) s="https://"+s;
            if (!Uri.TryCreate(s,UriKind.Absolute,out uri) || (uri.Scheme!="http" && uri.Scheme!="https") ||
                uri.UserInfo.Length!=0 || uri.HostNameType!=UriHostNameType.Dns)
                throw new Exception("仅支持域名或网页链接，不接受账号、IP 或其他协议。");
            string host=new IdnMapping{UseStd3AsciiRules=true}.GetAscii(uri.Host.TrimEnd('.')).ToLowerInvariant();
            IPAddress ip;
            if (host.Length>253 || !host.Contains(".") || IPAddress.TryParse(host,out ip) ||
                !host.Split('.').All(part=>Regex.IsMatch(part,@"^[a-z0-9](?:[a-z0-9-]{0,61}[a-z0-9])?$")))
                throw new Exception("域名格式不对，例如 bilibili.com。");
            return host;
        }
        public static Item Parse(string raw,string to) {
            var s=raw.Trim().Trim('"');
            if(s.Length==0) throw new Exception("请先输入程序名或网址。");
            bool web=s.Contains("://") || s.StartsWith("//") || s.StartsWith("*.");
            bool app=!web && (s.EndsWith(".exe",StringComparison.OrdinalIgnoreCase) || (!s.Contains(".") && !s.Contains("/") && !s.Contains("\\")));
            if(app && !s.Contains("\\") && !s.Contains("/") && s.IndexOfAny(new[]{' ',',',';'})>=0 && !s.EndsWith(".exe",StringComparison.OrdinalIgnoreCase))
                throw new Exception("有空格的程序名请加 .exe 后缀。");
            return app?new Item("app",App(s),to):new Item("web",Domain(s),to);
        }
        public static List<Item> Batch(string raw,string to) {
            var list=new List<Item>();
            foreach (string line in raw.Split(new[]{'\n','\r'},StringSplitOptions.RemoveEmptyEntries)) {
                var s=line.Trim();
                if(s=="")continue;
                if (s.Contains("://") || s.Contains("/")) {list.Add(Parse(s,to));continue;}
                foreach(var entry in s.Split(new[]{',',';','，','；','、'},StringSplitOptions.RemoveEmptyEntries)) list.Add(Parse(entry,to));
            }
            if(list.Count==0)throw new Exception("请粘贴网址、输入程序名，或拖入文件。");
            return list;
        }
    }
    public class MatchRow {
        public Item Source;
        public string Kind,Value,To;
        public string Render {get{return (Kind=="web"?"DOMAIN-SUFFIX":"PROCESS-NAME")+","+Value+","+Policy.Out(To);}}
    }
    public static class Policy {
        public static bool IsLine(string key) {
            return key!=null && key.Length>0 && key!="F" && key!="D" && key!="X" && Regex.IsMatch(key,@"\A[a-zA-Z0-9_-]{1,70}\z");
        }
        public static string Builtin(string key) {
            switch(key) {
                case "D":return "直连";case "X":return "阻止";case "F":return "跟随主线路";
                default:return "未指定线路";
            }
        }
        public static string Out(string to) {
            if(to=="D")return "DIRECT";if(to=="X")return "REJECT";
            if(!IsLine(to))throw new Exception("请先添加并选择一条主线路。");
            return "VS-"+to;
        }
        public static string Fallback(Config c) {return c.OnlySelected?"D":c.Primary;}
        public static List<MatchRow> Compile(Config c) {
            c.Validate();
            var all=new List<MatchRow>();
            foreach(var v in c.Items.Where(x=>x.On)) {
                var to=v.To=="F"?c.Primary:v.To;
                if(v.Kind!="set") all.Add(new MatchRow {Kind=v.Kind,Value=v.Value,Source=v,To=to});
                else {
                    var p=Presets.By(v.Value);
                    foreach(var web in p.Domains) all.Add(new MatchRow {Kind="web",Value=Inputs.Domain(web),Source=v,To=to});
                    foreach(var app in p.Apps) all.Add(new MatchRow {Kind="app",Value=Inputs.App(app),Source=v,To=to});
                }
            }
            // Blocking wins. For other actions match domains first, then apps;
            // specific personal entries take precedence over presets of the same type.
            return all.OrderBy(x=>x.To=="X"?0:1).ThenBy(x=>x.Kind=="web"?0:1)
                .ThenBy(x=>x.Source.Kind=="set"?1:0).ThenByDescending(x=>x.Value.Length).ToList();
        }
        public static MatchRow Preview(Config c,string process,string address) {
            string a=string.IsNullOrWhiteSpace(process)?"":Inputs.App(process);
            string h=string.IsNullOrWhiteSpace(address)?"":Inputs.Domain(address);
            if(a=="" && h=="")throw new Exception("至少填写一个程序或网站。");
            var match=Compile(c).FirstOrDefault(r=>r.Kind=="app"?a==r.Value:h==r.Value || h.EndsWith("."+r.Value,StringComparison.Ordinal));
            if((match==null || match.To!="X") && (h.EndsWith(".lan",StringComparison.Ordinal) || h.EndsWith(".local",StringComparison.Ordinal)))
                return new MatchRow{To="D",Kind="web",Value=h,Source=new Item("web","本地域名","D")};
            return match;
        }
        public static string[] Required(Config c) {
            var need=Compile(c).Select(x=>x.To).Concat(new[]{Fallback(c)}).Distinct().ToArray();
            if(need.Contains(null))throw new Exception("先添加一条主线路，或改为默认直连。");
            return need.Where(IsLine).ToArray();
        }
        public static List<string> Rules(Config c) {
            var rows=Compile(c);
            var rules=rows.Where(r=>r.To=="X").Select(r=>r.Render).ToList();
            rules.AddRange(new[]{"DOMAIN,localhost,DIRECT","DOMAIN-SUFFIX,local,DIRECT","DOMAIN-SUFFIX,lan,DIRECT",
                "IP-CIDR,127.0.0.0/8,DIRECT,no-resolve","IP-CIDR,10.0.0.0/8,DIRECT,no-resolve",
                "IP-CIDR,172.16.0.0/12,DIRECT,no-resolve","IP-CIDR,192.168.0.0/16,DIRECT,no-resolve",
                "IP-CIDR,169.254.0.0/16,DIRECT,no-resolve","IP-CIDR6,::1/128,DIRECT,no-resolve",
                "IP-CIDR6,fc00::/7,DIRECT,no-resolve","IP-CIDR6,fe80::/10,DIRECT,no-resolve"});
            rules.AddRange(rows.Where(r=>r.To!="X").Select(r=>r.Render));
            rules.Add("MATCH,"+Out(Fallback(c)));
            return rules;
        }
    }
}
