using System;
using System.IO;
using System.Linq;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Security.Cryptography;

namespace SwitchDesk {
    internal static partial class Tests {
        // Optional read-only comparison to the original build on the development machine.
        // Do not load a binary from elsewhere and never print the maps or node credentials.
        static bool EqualData(object a,object b) {
            if(a is IDictionary && b is IDictionary) {
                var x=(IDictionary)a;var y=(IDictionary)b;
                if(x.Count!=y.Count)return false;
                foreach(var k in x.Keys)if(!y.Contains(k) || !EqualData(x[k],y[k]))return false;
                return true;
            }
            if(a is IList && b is IList) {
                var x=(IList)a;var y=(IList)b;
                if(x.Count!=y.Count)return false;
                for(int i=0;i<x.Count;i++)if(!EqualData(x[i],y[i]))return false;
                return true;
            }
            return object.Equals(a,b);
        }
        static void LegacyCheck(Config cfg,Catalog cat) {
            string file=Path.GetFullPath(Path.Combine(root,@"..\..\..\VPN-switch\VPN-switch.exe"));
            if(!File.Exists(file))throw new Exception("v1 unavailable");
            var bytes=File.ReadAllBytes(file);
            using(var sha=SHA256.Create())if(BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-","")!="2FB992D4FCD97850CF09B86BA2EDF9B2F9B8A9E7CDBBA912398FCCE8F4B8C475")throw new Exception("unexpected legacy version");
            var old=Assembly.Load(bytes);var type=old.GetType("SwitchDesk.Catalog");
            var first=old.GetType("SwitchDesk.Config").GetMethod("Defaults").Invoke(null,null);
            var a=type.GetMethod("Load").Invoke(null,new object[]{null});
            type.GetMethod("Init").Invoke(a,new object[]{first});
            var aliases=new[]{"Classical","SakuraCat","AKY-JaPAN"};int index=0;
            foreach(string id in new[]{"A","B","C"}) {
                var name=aliases[index++];
                var current=cfg.Sources.Single(x=>x.Title==name);
                var prev=(object[])type.GetMethod("ReadSelected").Invoke(null,new object[]{first,new[]{id}});
                var before=(IDictionary)prev[0];
                var after=(IDictionary)cat.ReadSelected(cfg,new[]{current.Id})[0];
                before.Remove("name");after.Remove("name");
                Ok(EqualData(before,after),name+" selected: v1 and v2 same "+before.Count+" node fields (routing identifiers excluded)");
            }
        }
    }
}
