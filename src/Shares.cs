using System;
using System.IO;
using System.Net;
using System.Text;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using Map=System.Collections.Generic.Dictionary<string,object>;

namespace SwitchDesk {
    // Supported common node share URIs. Unsupported transports are not guessed.
    static class Shares {
        internal static string Decode(string raw) {
            string s=Regex.Replace(raw,@"\s+","").Replace('-','+').Replace('_','/');
            s=s.PadRight(s.Length+(4-s.Length%4)%4,'=');
            return new UTF8Encoding(false,true).GetString(Convert.FromBase64String(s));
        }
        static string Un(string s){return Uri.UnescapeDataString(s);}
        static Map Parts(string raw) {
            var result=new Map();
            foreach(var part in raw.TrimStart('?').Split('&')) {
                var a=part.Split(new[]{'='},2);
                if(a.Length==2)result[Un(a[0])]=Un(a[1]);
            }
            return result;
        }
        static string Q(Map options,string k){return NodeReader.Field(options,k);}
        static void Set(Map dst,string key,string value){if(!string.IsNullOrEmpty(value))dst[key]=value;}
        static void Transport(Map m,string n,string host,string path,string svc) {
            if(n=="" || n=="tcp" || n=="raw")return;
            if(n=="ws"){
                var ws=new Map{{"path",path==""?"/":path}};
                if(host!="")ws["headers"]=new Map{{"Host",host}};
                m["ws-opts"]=ws;
            } else if(n=="grpc")m["grpc-opts"]=new Map{{"grpc-service-name",svc==""?path:svc}};
            else if(n=="h2")m["h2-opts"]=new Map{{"path",path},{"host",new[]{host}}};
            else throw new InvalidDataException();
            m["network"]=n;
        }
        static Map Vmess(string raw) {
            var obj=Json.Parse<Map>(Decode(raw));
            var m=new Map{{"name",Q(obj,"ps")},{"server",Q(obj,"add")},{"port",Q(obj,"port")},{"uuid",Q(obj,"id")},
                {"type","vmess"},{"cipher",Q(obj,"scy")==""?"auto":Q(obj,"scy")},{"tls",Q(obj,"tls")=="tls"}};
            Set(m,"alterId",Q(obj,"aid"));Set(m,"servername",Q(obj,"sni"));Set(m,"client-fingerprint",Q(obj,"fp"));
            Transport(m,Q(obj,"net"),Q(obj,"host"),Q(obj,"path"),Q(obj,"serviceName"));
            return m;
        }
        static Map ParseOne(string raw) {
            int mark=raw.IndexOf("://",StringComparison.Ordinal);if(mark<1)return null;
            string type=raw.Substring(0,mark).ToLowerInvariant(),body=raw.Substring(mark+3);
            if(type=="vmess")return Vmess(body.Split('#')[0]);
            if(type=="hy2")type="hysteria2";
            int hash=body.IndexOf('#');string name=hash<0?"":Un(body.Substring(hash+1));
            if(hash>=0)body=body.Substring(0,hash);
            if(type=="ss" && !body.Contains("@"))body=Decode(body);
            int at=body.LastIndexOf('@');if(at<1)return null;
            var u=new Uri("share://"+body.Substring(at+1));
            var auth=Un(body.Substring(0,at)); var opts=Parts(u.Query);
            var m=new Map{{"name",name},{"server",u.IdnHost.Trim('[',']')},{"port",u.Port},{"type",type}};
            if(type=="ss") {
                if(!auth.Contains(":"))auth=Decode(auth);
                var pair=auth.Split(new[]{':'},2);m["cipher"]=pair[0];m["password"]=pair[1];
                if(Q(opts,"plugin")!="")return null;
                return m;
            }
            if(type=="vless" || type=="trojan"){
                if(type=="vless")m["uuid"]=auth;else m["password"]=auth;
                Set(m,"flow",Q(opts,"flow"));Set(m,"encryption",Q(opts,"encryption"));
                string security=Q(opts,"security");
                if(security!="" && security!="none" && security!="tls" && security!="reality")return null;
                if(type=="vless")m["tls"]=security=="tls" || security=="reality";
                if(security=="reality")m["reality-opts"]=new Map{{"public-key",Q(opts,"pbk")},{"short-id",Q(opts,"sid")}};
                Set(m,"client-fingerprint",Q(opts,"fp"));
                Transport(m,Q(opts,"type"),Q(opts,"host"),Q(opts,"path"),Q(opts,"serviceName"));
            } else if(type=="hysteria2") {
                m["password"]=auth;Set(m,"obfs",Q(opts,"obfs"));Set(m,"obfs-password",Q(opts,"obfs-password"));
            } else if(type=="tuic"){
                var pair=auth.Split(new[]{':'},2);m["uuid"]=pair[0];m["password"]=pair[1];
                Set(m,"congestion-controller",Q(opts,"congestion_control"));
            } else return null;
            if(type=="vless")Set(m,"servername",Q(opts,"sni"));else Set(m,"sni",Q(opts,"sni"));
            if(Q(opts,"alpn")!="")m["alpn"]=Q(opts,"alpn").Split(',');
            return m;
        }
        public static IEnumerable<Map> Parse(string text) {
            foreach(string line in text.Split(new[]{'\r','\n'},StringSplitOptions.RemoveEmptyEntries)) {
                if(line.Length>49152)continue;
                Map m;
                try{m=ParseOne(line.Trim());}catch{continue;}
                if(m!=null)yield return m;
            }
        }
    }

    static class Downloads {
        public static Uri Validate(string value) {
            Uri u;
            if(string.IsNullOrWhiteSpace(value) || value.Length>12000 || value.Any(Char.IsControl) ||
                !Uri.TryCreate(value.Trim(),UriKind.Absolute,out u) || u.UserInfo!="" || u.Fragment!="" ||
                !(u.Scheme=="https" || (u.Scheme=="http" && u.IsLoopback && NodeReader.IsLoopback(u.Host))))
                throw new ArgumentException("请输入完整的 HTTPS 订阅链接。HTTP 仅允许 127.0.0.1 或 localhost，不能含账号或片段。");
            return u;
        }
        // No periodic downloads, authentication forwarding, cookie jar or link logging.
        public static string Fetch(string value,CancellationToken cancel=default(CancellationToken)) {
            var uri=Validate(value);
            using(var timeout=CancellationTokenSource.CreateLinkedTokenSource(cancel)) {
            timeout.CancelAfter(30000);
            try {
                for(int i=0;i<4;i++){
                    cancel.ThrowIfCancellationRequested();
                    var req=(HttpWebRequest)WebRequest.Create(uri);
                    req.Method="GET";req.UserAgent="clash.meta/1.19 (VPN-switch/2.2)";
                    req.AllowAutoRedirect=false;req.KeepAlive=false;req.UseDefaultCredentials=false;
                    req.Timeout=13000;req.ReadWriteTimeout=12000;
                    req.AutomaticDecompression=DecompressionMethods.GZip|DecompressionMethods.Deflate;
                    req.Proxy=NodeReader.IsLoopback(uri.Host)?null:WebRequest.GetSystemWebProxy();
                    using(timeout.Token.Register(req.Abort))
                    using(var res=(HttpWebResponse)req.GetResponse()){
                        int status=(int)res.StatusCode;
                        if(status>=300 && status<400) {
                            var next=Validate(new Uri(uri,res.Headers["Location"]).AbsoluteUri);
                            if(!next.Host.Equals(uri.Host,StringComparison.OrdinalIgnoreCase) || next.Scheme!=uri.Scheme || next.Port!=uri.Port)
                                throw new InvalidDataException();
                            uri=next;continue;
                        }
                        if(status!=200 || res.ContentLength>NodeReader.MaxBytes)throw new InvalidDataException();
                        using(var input=res.GetResponseStream())return NodeReader.Bytes(input);
                    }
                }
            } catch(WebException ex) {
                var reply=ex.Response as HttpWebResponse;
                int error=reply==null?0:(int)reply.StatusCode;
                if(reply!=null)reply.Dispose();
                cancel.ThrowIfCancellationRequested();
                throw new IOException(error!=0?"订阅请求返回 HTTP "+error+"。请确认链接仍有效。":"订阅请求失败，请检查网络、证书或链接。没有更改原缓存。");
            } catch {}
            cancel.ThrowIfCancellationRequested();
            throw new IOException("无法下载订阅。请确认大小不超过 8 MB 且未跨站重定向，或改用本地文件。");
            }
        }
    }
}
