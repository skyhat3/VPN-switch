using System;
using System.IO;
using System.Text;
using System.Linq;
using System.Net;
using System.Globalization;
using System.Text.RegularExpressions;
using System.Collections.Generic;
using YamlDotNet.Core;
using YamlDotNet.Core.Events;
using Map=System.Collections.Generic.Dictionary<string,object>;

namespace SwitchDesk {
    // Consume parser events, not CLR type tags or constructors supplied by a document.
    sealed class YamlData {
        readonly IParser parser;
        readonly Dictionary<string,object> anchors=new Dictionary<string,object>();
        int remaining=375000,aliases=4096;
        public YamlData(string text){parser=new Parser(new StringReader(text));}
        public object Parse() {
            if(!parser.MoveNext() || !(parser.Current is StreamStart) || !parser.MoveNext() ||
               !(parser.Current is DocumentStart) || !parser.MoveNext())throw new InvalidDataException();
            var root=Element(0);
            if(!(parser.Current is DocumentEnd))throw new InvalidDataException();
            return root;
        }
        object Element(int depth) {
            if(depth>32 || --remaining<0)throw new InvalidDataException();
            var evt=parser.Current;
            var node=evt as NodeEvent;
            var alias=evt as AnchorAlias;
            object result;
            if(alias!=null) {
                if(--aliases<0 || !anchors.TryGetValue(alias.Value.Value,out result))throw new InvalidDataException();
                parser.MoveNext();return result;
            }
            var scalar=evt as Scalar;
            if(scalar!=null){result=scalar.Value;parser.MoveNext();}
            else if(evt is SequenceStart) {
                var list=new List<object>();parser.MoveNext();
                while(!(parser.Current is SequenceEnd))list.Add(Element(depth+1));
                parser.MoveNext();result=list;
            } else if(evt is MappingStart) {
                var map=new Map(StringComparer.Ordinal);parser.MoveNext();
                while(!(parser.Current is MappingEnd)) {
                    var key=Element(depth+1) as string;
                    if(key==null || key.Length>1024)throw new InvalidDataException();
                    object obj=Element(depth+1);
                    if(key=="<<" && obj is Map) {
                        foreach(var kv in (Map)obj)if(!map.ContainsKey(kv.Key))map[kv.Key]=kv.Value;
                    } else map[key]=obj;
                }
                parser.MoveNext();result=map;
            } else throw new InvalidDataException();
            if(node!=null && !node.Anchor.IsEmpty)anchors[node.Anchor.Value]=result;
            return result;
        }
    }

    internal static class NodeReader {
        public const int MaxBytes=8*1024*1024;
        static readonly HashSet<string> Types=new HashSet<string>(("ss ssr trojan vmess vless mieru snell hysteria hysteria2 tuic anytls http socks5").Split(' '));
        static readonly HashSet<string> Fields=new HashSet<string>(("type server port username password cipher uuid alterId network tls sni servername flow encryption udp transport "+
            "client-fingerprint skip-cert-verify ws-path ws-headers ws-opts reality-opts grpc-opts h2-opts http-opts packet-encoding alpn "+
            "obfs obfs-password obfs-param protocol protocol-param version auth-str auth up down ports hop-interval recv-window-conn recv-window "+
            "disable-mtu-discovery fast-open congestion-controller udp-relay-mode reduce-rtt request-timeout max-udp-relay-packet-size "+
            "token plugin plugin-opts headers fingerprint ip-version tfo idle-session-check-interval idle-session-timeout min-idle-session").Split(' '));
        static readonly HashSet<string> Booleans=new HashSet<string>(("udp tls skip-cert-verify tfo disable-mtu-discovery fast-open reduce-rtt "+
            "v2ray-http-upgrade v2ray-http-upgrade-fast-open mux").Split(' '));
        static readonly HashSet<string> Denied=new HashSet<string>(("path-to-key private-key certificate ca ca-str client-key client-cert dialer-proxy "+
            "interface-name routing-mark external-controller script").Split(' '),StringComparer.OrdinalIgnoreCase);
        public static string ReadFile(string file) {
            using(var f=new FileStream(file,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete)) {
                if(f.Length>MaxBytes)throw new InvalidDataException();
                return Bytes(f);
            }
        }
        internal static string Bytes(Stream input) {
            using(var b=new MemoryStream()){
                byte[] part=new byte[32768];int count;
                while((count=input.Read(part,0,part.Length))>0) {
                    if(b.Length+count>MaxBytes)throw new InvalidDataException("订阅超过 8 MB。");
                    b.Write(part,0,count);
                }
                b.Position=0;
                using(var reader=new StreamReader(b,new UTF8Encoding(false,true),true))return reader.ReadToEnd().TrimStart('\ufeff');
            }
        }
        public static Map YamlMap(string text){return (Map)new YamlData(text).Parse();}
        public static string Field(Map m,string key) {
            object v;
            return m!=null && m.TryGetValue(key,out v) && v!=null && !(v is System.Collections.IEnumerable && !(v is string))?Convert.ToString(v,CultureInfo.InvariantCulture):"";
        }
        public static List<object> ListOf(Map map,string key){
            object v;return map.TryGetValue(key,out v) && v is List<object>?(List<object>)v:new List<object>();
        }
        public static bool IsLoopback(string host) {
            IPAddress ip;
            return host.TrimEnd('.').Equals("localhost",StringComparison.OrdinalIgnoreCase) ||
                (IPAddress.TryParse(host.Trim('[',']'),out ip) && (IPAddress.IsLoopback(ip)||ip.Equals(IPAddress.Any)||ip.Equals(IPAddress.IPv6Any)||
                (ip.IsIPv4MappedToIPv6 && IPAddress.IsLoopback(ip.MapToIPv4()))));
        }
        static object Sub(object obj,string key,int depth,ref int budget) {
            if(depth>6 || --budget<0)throw new InvalidDataException();
            var m=obj as Map;
            if(m!=null){
                var d=new Map();
                foreach(var kv in m) {
                    if(kv.Key.Length>128 || Denied.Contains(kv.Key) || kv.Key.Any(char.IsControl))continue;
                    d[kv.Key]=Sub(kv.Value,kv.Key,depth+1,ref budget);
                }
                return d;
            }
            var list=obj as System.Collections.IList;
            if(list!=null) {
                var result=new List<object>();
                foreach(var x in list)result.Add(Sub(x,key,depth+1,ref budget));
                return result;
            }
            var raw=Convert.ToString(obj,CultureInfo.InvariantCulture);
            if(raw.Length>16384 || (budget-=raw.Length/16)<0)throw new InvalidDataException();
            if(Booleans.Contains(key))return raw=="1" || raw.Equals("true",StringComparison.OrdinalIgnoreCase);
            if(key=="port" || key=="alterId" || key=="version" || key=="max-early-data") {
                int number;if(int.TryParse(raw,out number))return number;
            }
            return raw;
        }
        static Node ConvertNode(Map proxy,int index) {
            string type=Field(proxy,"type").ToLowerInvariant();
            string host=Field(proxy,"server");
            int port;
            if(!Types.Contains(type) || !int.TryParse(Field(proxy,"port"),out port) || port<1 || port>65535 ||
                string.IsNullOrWhiteSpace(host) || host.Length>253 || host.Contains("/") || host.Contains("\\") || host.Any(char.IsControl))return null;
            if(IsLoopback(host))return null; // a separate explicit source type is used for local client ports
            if((type=="vmess" || type=="vless") && string.IsNullOrWhiteSpace(Field(proxy,"uuid")))return null;
            if((type=="trojan" || type=="ss" || type=="ssr" || type=="anytls" || type=="mieru" || type=="hysteria2") &&
               string.IsNullOrEmpty(Field(proxy,"password")))return null;
            string raw=Field(proxy,"name").Trim();
            if(Regex.IsMatch(raw,@"剩余流量|套餐到期|订阅更新|建议每日|流量重置|重置时间|到期时间|流量剩余|过期时间"))return null;
            string alt=type.ToUpperInvariant()+" #"+index;
            string display=Source.Clean(raw,alt);
            display=Regex.Replace(display,@"\ud83c[\udde6-\uddff]\ud83c[\udde6-\uddff]","").Trim(' ','|');
            display=Regex.Replace(display,@"\s+"," ");
            if(display.Length==0)display=alt;
            string identity=raw.Length==0?type+"|"+host+"|"+port:raw;
            var safe=new Map(); int budget=4096;
            foreach(var kv in proxy)if(Fields.Contains(kv.Key))safe[kv.Key]=Sub(kv.Value,kv.Key,0,ref budget);
            safe["type"]=type;safe["port"]=port;
            if(type=="vmess"){
                if(!safe.ContainsKey("alterId"))safe["alterId"]=0;
                if(!safe.ContainsKey("cipher"))safe["cipher"]="auto";
            }
            return new Node{Id=Source.Hash(identity),Title=display,Args=safe};
        }
        static IEnumerable<Map> Maps(string text) {
            if(Regex.IsMatch(text,@"(?im)^\s*(?:ss|vmess|vless|trojan|hy2|hysteria2|tuic)://"))return Shares.Parse(text);
            if(Regex.IsMatch(text,@"\A[A-Za-z0-9_+/=\s-]+\z")) {
                string decoded=Shares.Decode(text).Trim();
                if(decoded.Contains("://"))return Shares.Parse(decoded);
                text=decoded;
            }
            var root=new YamlData(text).Parse();
            if(root is List<object>)return ((List<object>)root).OfType<Map>();
            var m=root as Map;
            if(m==null)throw new InvalidDataException();
            var items=ListOf(m,"proxies").OfType<Map>().ToList();
            if(m.ContainsKey("type") && m.ContainsKey("server"))items.Add(m);
            object providers;
            if(m.TryGetValue("proxy-providers",out providers) && providers is Map)
                foreach(var p in ((Map)providers).Values.OfType<Map>())items.AddRange(ListOf(p,"payload").OfType<Map>());
            return items;
        }
        public static Node[] Read(string input) {
            try {
                if(string.IsNullOrWhiteSpace(input) || Encoding.UTF8.GetByteCount(input)>MaxBytes)throw new InvalidDataException();
                var nodes=new List<Node>();var seen=new HashSet<string>();
                var tags=new Dictionary<string,int>();int index=0;
                long aggregate=0;
                foreach(var entry in Maps(input.Trim().TrimStart('\ufeff'))) {
                    if(++index>15000)throw new InvalidDataException();
                    Node n;
                    try{n=ConvertNode(entry,index);}catch{continue;}
                    if(n==null)continue;
                    if(!seen.Add(n.Id)) {
                        string specific=Source.Hash(n.Id+"|"+Field(entry,"type")+"|"+Field(entry,"server")+"|"+Field(entry,"port"));
                        if(!seen.Add(specific))continue;
                        n.Id=specific;
                    }
                    int val;tags.TryGetValue(n.Title,out val);tags[n.Title]=val+1;
                    if(val>0)n.Title+=" ("+(val+1)+")";
                    aggregate+=Json.Encode(n).Length;
                    if(aggregate>12582912)throw new InvalidDataException();
                    nodes.Add(n);
                }
                return nodes.ToArray();
            } catch {throw new InvalidDataException("无法解析订阅。请使用不超过 8 MB 的 Clash YAML、JSON、节点链接或其 Base64 文本。");}
        }
    }
}
