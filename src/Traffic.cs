using System;
using System.Collections.Generic;
using System.Linq;

namespace SwitchDesk {
    // Deserialize only the fields needed for this session. No URL path, credentials or
    // application path is kept in the display rows. No traffic history is written.
    public class NetMeta {
        public string process {get;set;}
        public string processPath {get;set;}
        public string host {get;set;}
        public string destinationIP {get;set;}
    }
    public class Wire {
        public string id {get;set;}
        public NetMeta metadata {get;set;}
        public long upload {get;set;}
        public long download {get;set;}
        public string[] chains {get;set;}
    }
    public class Frame {
        public long uploadTotal {get;set;}
        public long downloadTotal {get;set;}
        public Wire[] connections {get;set;}
    }
    public class Flow {
        public string App {get;set;}
        public string Host {get;set;}
        public string Key {get;set;}
        public string Route {get;set;}
        public int Count {get;set;}
        public long Up,Down,Delta;
        public double Seconds;
        public DateTime Last;
        public long Total {get{return Up+Down;}}
        public string Traffic {get{return Meter.Size(Total);}}
        public string Speed {get{return Delta==0?"—":Meter.Size((long)(Delta/Seconds))+"/s";}}
        public string Upload {get{return Meter.Size(Up);}}
        public string Download {get{return Meter.Size(Down);}}
        public string Active {get{return Count==0?"—":Count.ToString();}}
        public string Stamp {get{return Last.ToLocalTime().ToString("HH:mm:ss");}}
        public string Line {get{return App+"\n"+Host+"\n"+Key;}}
    }
    public class Meter {
        public const string Unknown="未识别程序";
        const int MaxRows=4000;
        Dictionary<string,Wire> previous=new Dictionary<string,Wire>();
        readonly Dictionary<string,Flow> details=new Dictionary<string,Flow>();
        public readonly Dictionary<string,long> Buckets=new Dictionary<string,long>();
        DateTime prior;
        long oldUp,oldDown;
        public long Total,RateUp,RateDown;
        public int Active;
        public long Sum(string key) {long n;return Buckets.TryGetValue(key,out n)?n:0;}
        public readonly Dictionary<string,string> Names=new Dictionary<string,string>();
        public void Bind(Config cfg) {
            foreach(var src in cfg.Sources)Names[src.Id]=src.Title;
            foreach(var r in details.Values)r.Route=Label(r.Key);
        }
        public string Label(string key){return key=="D"?"直连":key=="?"?"未识别":Names.ContainsKey(key)?Names[key]:"线路 "+key;}
        public long Proxied {get{return Buckets.Where(p=>Policy.IsLine(p.Key)).Sum(p=>p.Value);}}
        public long Other {get{return Math.Max(0,Total-Proxied-Sum("D"));}}
        public static string Size(long n) {
            string[] units={"B","KB","MB","GB","TB","PB"};
            int i=0;double x=Math.Max(0,n);
            while(x>=1024 && i<units.Length-1) {x/=1024;i++;}
            return x.ToString(i==0 || x>=100?"0":x>=10?"0.#":"0.##")+" "+units[i];
        }
        public static string Route(string[] chain) {
            foreach(var s in chain??new string[0]) {
                if(s=="DIRECT")return "D";
                if(s!=null && s.StartsWith("VS-",StringComparison.Ordinal) && Policy.IsLine(s.Substring(3)))return s.Substring(3);
            }
            return "?";
        }
        static string Sanitize(string raw) {
            if(string.IsNullOrWhiteSpace(raw))return "";
            return new string(raw.Where(x=>!char.IsControl(x) && (x<0x202a || x>0x202e)).Take(255).ToArray());
        }
        public void Stop() {
            foreach(var r in details.Values){r.Count=0;r.Delta=0;}
            RateUp=RateDown=0;Active=0;
        }
        public void ResetTotals() {
            // Retain only byte baselines and opaque IDs of open connections.
            // Otherwise the next sample would re-count everything before this reset.
            Stop();details.Clear();Buckets.Clear();Total=0;
        }
        public void Update(Frame frame,DateTime now) {
            double sec=prior==default(DateTime)?1.0:Math.Max(0.05,(now-prior).TotalSeconds);
            long incU=frame.uploadTotal-(oldUp<=frame.uploadTotal?oldUp:0);
            long incD=frame.downloadTotal-(oldDown<=frame.downloadTotal?oldDown:0);
            Total+=incU+incD;RateUp=(long)(incU/sec);RateDown=(long)(incD/sec);
            oldUp=frame.uploadTotal;oldDown=frame.downloadTotal;prior=now;
            foreach(var row in details.Values) {row.Count=0;row.Delta=0;}
            var seen=new Dictionary<string,Wire>();
            foreach(var w in frame.connections??new Wire[0]) {
                if(w==null || string.IsNullOrEmpty(w.id) || seen.ContainsKey(w.id))continue;
                Wire before; previous.TryGetValue(w.id,out before);
                long up=Math.Max(0,w.upload-(before==null?0:before.upload));
                long down=Math.Max(0,w.download-(before==null?0:before.download));
                seen.Add(w.id,new Wire{id=w.id,upload=w.upload,download=w.download});
                var meta=w.metadata??new NetMeta();
                var app=Sanitize((string.IsNullOrEmpty(meta.process)?meta.processPath:meta.process)??"");
                app=app.Substring(Math.Max(app.LastIndexOf('\\'),app.LastIndexOf('/'))+1).ToLowerInvariant();
                if(app=="")app=Unknown;
                string host=Sanitize(string.IsNullOrEmpty(meta.host)?meta.destinationIP:meta.host).ToLowerInvariant();
                if(host=="")host="—";
                string route=Route(w.chains);
                Buckets[route]=Sum(route)+up+down;
                string key=app+"\n"+host+"\n"+route;
                Flow row;
                if(!details.TryGetValue(key,out row)) {
                    if(details.Count>=MaxRows) {
                        var remove=details.Values.Where(r=>r.Count==0).OrderBy(r=>r.Last).Take(200).ToArray();
                        foreach(var r in remove)details.Remove(r.Line);
                        if(details.Count>=MaxRows)continue;
                    }
                    row=new Flow{App=app,Host=host,Key=route,Route=Label(route)};details.Add(key,row);
                }
                row.Count++; row.Seconds=sec; row.Up+=up; row.Down+=down; row.Delta+=up+down; row.Last=now;
            }
            previous=seen;Active=seen.Count;
        }
        public Flow[] Rows(bool separate,bool live,string filter,bool proxyOnly,string outlet=null) {
            IEnumerable<Flow> rows=details.Values;
            if(proxyOnly)rows=rows.Where(r=>Policy.IsLine(r.Key));
            if(!string.IsNullOrEmpty(outlet))rows=rows.Where(r=>r.Key==outlet);
            if(!string.IsNullOrWhiteSpace(filter))rows=rows.Where(r=>(r.App+" "+r.Host+" "+r.Route).IndexOf(filter.Trim(),StringComparison.OrdinalIgnoreCase)>=0);
            if(!separate) rows=rows.GroupBy(r=>r.App+"\n"+r.Key).Select(g=>new Flow{
                App=g.First().App,Key=g.First().Key,Route=g.First().Route,Host=g.Count()+" 个目标",Last=g.Max(x=>x.Last),
                Count=g.Sum(x=>x.Count),Up=g.Sum(x=>x.Up),Down=g.Sum(x=>x.Down),
                Delta=g.Sum(x=>x.Delta),Seconds=g.Max(x=>x.Seconds)
            });
            if(live)rows=rows.Where(r=>r.Count>0);
            return rows.OrderByDescending(r=>r.Total).ThenByDescending(r=>r.Last).ToArray();
        }
    }
}
