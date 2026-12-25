using System.Reflection;
using System.Runtime.Loader;
using System.IO.Compression;
using System.Text.Json;

AssemblyLoadContext.Default.Resolving += (alc,name) => {
    var path=Path.Combine(args[0],name.Name+".dll");
    return File.Exists(path)?alc.LoadFromAssemblyPath(path):null;
};
using var zip=ZipFile.OpenRead(args[1]);
if(!zip.Entries.Select(e=>e.FullName).Order().SequenceEqual(new[]{"ZanFocus.dll","ZanFocus.json"})) throw new Exception("Unexpected archive");
using var dll=zip.GetEntry("ZanFocus.dll")!.Open();
using var ms=new MemoryStream();
dll.CopyTo(ms); ms.Position=0;
var asm=AssemblyLoadContext.Default.LoadFromStream(ms);
using var json=JsonDocument.Parse(zip.GetEntry("ZanFocus.json")!.Open());
var m=json.RootElement;
if(m.GetProperty("InternalName").GetString()!=asm.GetName().Name || m.GetProperty("AssemblyVersion").GetString()!=asm.GetName().Version!.ToString() ||
    m.GetProperty("DalamudApiLevel").GetInt32()!=15) throw new Exception("Bad manifest");
var plug=asm.ExportedTypes.Single(t=>t.GetInterface("IDalamudPlugin")!=null);
Console.WriteLine("API 15 assembly load OK: "+string.Join(", ",plug.GetConstructors().Single().GetParameters().Select(p=>p.ParameterType.Name)));
var type=asm.ExportedTypes.Single(t=>t.GetInterface("IPluginConfiguration")!=null);
var cfg=Activator.CreateInstance(type)!;
var on=type.GetField("Enabled")!;
if((bool)on.GetValue(cfg)!) throw new Exception("Enabled on install");
var ser=AssemblyLoadContext.Default.LoadFromAssemblyPath(Path.Combine(args[0],"Newtonsoft.Json.dll")).GetType("Newtonsoft.Json.JsonConvert")!;
object Round(object config){
 var str=ser.GetMethod("SerializeObject",[typeof(object)])!.Invoke(null,[config]);
 return ser.GetMethod("DeserializeObject",[typeof(string),typeof(Type)])!.Invoke(null,[str,type])!;
}

var oldConfig=ser.GetMethod("DeserializeObject",[typeof(string),typeof(Type)])!.Invoke(null,[ """{"Enabled":true,"Minimum":4,"Anchors":false,"Exclude":true,"Logging":false}""",type])!;
if(!(bool)on.GetValue(oldConfig)! || (int)type.GetField("Minimum")!.GetValue(oldConfig)! !=4 ||
   (bool)type.GetField("Anchors")!.GetValue(oldConfig)! || !(bool)type.GetField("SmiteAfter")!.GetValue(oldConfig)!)
   throw new Exception("migration");
foreach(var f in type.GetFields()){
 var old=f.GetValue(cfg);
 f.SetValue(cfg,old is bool b?!b:4);
 var copy=Round(cfg);
 if(!Equals(f.GetValue(copy),f.GetValue(cfg))) throw new Exception("Roundtrip "+f.Name);
}
var check=asm.GetType("ZanFocus.Selector")!.GetMethod("OtherOff")!;
if((bool)check.Invoke(null,[File.ReadAllText(args[2])])!) throw new Exception("Expected active PvPAuto collision");
Console.WriteLine("ZIP identity, config roundtrip and conflict with current PvPAuto passed.");
