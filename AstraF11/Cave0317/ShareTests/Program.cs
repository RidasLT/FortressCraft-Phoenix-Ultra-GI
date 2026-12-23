using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using Astra.ControlCenter;

namespace Astra.ControlCenter
{
    internal sealed class ExposureHistory{internal ExposureHistory(Action<int,float> s){} internal bool Reset(UnityEngine.Rendering.HighDefinition.HDCamera c)=>false; internal void Request(UnityEngine.Rendering.HighDefinition.HDCamera c,int f){}}
    internal sealed class SceneMeter{internal bool Broken=>false; internal SceneMeter(Action<float> s){} internal void Request(){}}
}
static class ShareTests
{
    static int pass,fail;
    static void Check(bool ok,string name,string detail=""){if(ok)pass++;else fail++;System.Console.WriteLine((ok?"PASS ":"FAIL ")+name+(detail==""?"":"  "+detail));}
    static int Main(string[] args)
    {
        string managed=typeof(ShareTests).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>().First(a=>a.Key=="Managed").Value;
        AssemblyLoadContext.Default.Resolving+=(c,n)=>{string f=Path.Combine(managed,n.Name+".dll");return File.Exists(f)?c.LoadFromAssemblyPath(f):null;};
        string dir=Directory.CreateTempSubdirectory("share").FullName;
        try{Run(dir);if(args.Length>0)Texts(dir,args[0]);}finally{Directory.Delete(dir,true);}
        System.Console.WriteLine($"TOTAL pass={pass} fail={fail}");return fail==0?0:1;
    }
    sealed class Sink:UnityEngine.ILogHandler
    {
        internal static readonly List<string> Lines=new();
        public void LogFormat(UnityEngine.LogType t,UnityEngine.Object o,string f,params object[] a)=>Lines.Add(string.Format(f,a));
        public void LogException(Exception e,UnityEngine.Object o)=>Lines.Add(e.ToString());
    }
    // The real reflection, light and graphics backends; GI needs the running engine to change, so its rows are held here
    // and their definitions are compared with the real ones.
    sealed class World
    {
        internal readonly List<ShareItem> Items=new();internal readonly Preferences Prefs;internal readonly GraphicsPanel Graphics;internal readonly int[] Gi={0,10,16,0,0,50,50};
        internal string Clipboard;internal bool GiFails,Local=true;internal readonly SettingsShare Share;internal readonly string Dir;internal int GiSaves;
        internal World(string dir,bool gi=true)
        {
            Dir=dir;Directory.CreateDirectory(dir);
            Prefs=new Preferences(Path.Combine(dir,"reflections-v5.cfg"),_=>{});Graphics=new GraphicsPanel(dir);
            var names=new[]{"GI Enabled","GI Intensity","Trace Distance","GI Quality","GI Resolution","GI Softness","GI Stability"};int[] lo={0,0,2,0,0,0,0},hi={1,80,16,5,2,100,100};
            if(gi)for(int i=0;i<7;i++){int n=i;Items.Add(new ShareItem{Key="GI/"+names[n],Label=names[n],Min=lo[n],Max=hi[n],Scope=ShareScope.Gi,Get=()=>Gi[n],Set=v=>Gi[n]=v.Value,Show=v=>v.ToString()});}
            Items.AddRange(new Reflections(new Astra.ReflectionTest.Controls(),Prefs).ShareItems());Items.AddRange(Graphics.ShareItems());
            Share=new SettingsShare(Items,gi,dir,()=>Clipboard,t=>Clipboard=t,()=>{GiSaves++;Prefs.Flush();return Graphics.SaveNow() & !Prefs.Dirty & !GiFails;},s=>Local || s==ShareScope.Eye?null:"Global Illumination can only change in local single-player.",Sink.Lines.Add);
        }
        internal int?[] All()=>Items.Select(i=>i.Get()).ToArray();
        internal void Load(int?[] v){for(int i=0;i<v.Length;i++)if(Items[i].Get()!=v[i])Items[i].Set(v[i]);}
        internal Parameter Row(string n)=>Share.Parameters.First(p=>p.Name==n);
        internal string Press(string n){Row(n).Set(1);return Share.Message;}
        internal string Import(string code){Clipboard=code;Press("Paste settings code");return Press("Validate code");}
        internal Dictionary<string,string> Files()=>Directory.GetFiles(Dir,"*.cfg").Where(f=>!f.EndsWith("share-undo.cfg")).ToDictionary(Path.GetFileName,File.ReadAllText);
    }
    static int?[] Random(World w,int seed){var r=new System.Random(seed);return w.Items.Select(i=>i.Optional && r.Next(3)==0?(int?)null:r.Next(i.Min,i.Max+1)).ToArray();}
    static bool Same(IEnumerable<int?> a,IEnumerable<int?> b)=>a.SequenceEqual(b);
    static List<byte> Bytes(string code)
    {
        const string L="ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";var d=new List<byte>();int bits=0,n=0;
        foreach(char c in code.Substring(code.LastIndexOf('-')+1)){bits=bits<<5|L.IndexOf(c);n+=5;if(n>=8){n-=8;d.Add((byte)(bits>>n));bits&=(1<<n)-1;}}
        d.RemoveRange(d.Count-ShareCode.Sum,ShareCode.Sum);return d;
    }
    // A code whose checksum is right although its content was altered: a hostile or foreign code, not a damaged one.
    static string Forge(string code,Action<List<byte>> change,ShareScope scope=ShareScope.All,int schema=1){var d=Bytes(code);change(d);return ShareCode.Write(schema,scope,d);}

    // Every text of the new page and the vision rows with the space it gets in Surface.cs: width|size|bold|lines|text (measured by Layout.ps1).
    [MethodImpl(MethodImplOptions.NoInlining)]
    static void Texts(string dir,string file)
    {
        var w=new World(Path.Combine(dir,"t"));var o=new List<string>();void Add(int width,int size,bool bold,int lines,string t){string l=$"{width}|{size}|{(bold?1:0)}|{lines}|{t}";if(t!="" && !o.Contains(l))o.Add(l);}
        void Page(){foreach(var p in w.Share.Parameters){var r=p.Read();if(!r.Supported)continue;Add(p.Heading?600:p.Button!=null?340:p.Wide?290:220,p.Button!=null || !p.Heading && !p.Wide?22:20,!p.Heading && !p.Wide,1,p.Name);Add(p.Wide?360:p.Diagnostic?320:180,18,false,1,r.Applied);if(p.Button!=null)Add(118,20,true,1,p.Button);}}
        Page();
        foreach(bool top in new[]{false,true}){var v=w.Items.Select(i=>(int?)(top?i.Max:i.Min)).ToArray();w.Load(w.Items.Select(i=>(int?)(top?i.Min:i.Max)).ToArray());w.Import(ShareCode.Encode(ShareScope.All,ShareCode.Select(w.Items,ShareScope.All),v,"100.100.100"));w.Press("Preview Changes");Page();w.Press("Apply Settings");Page();}
        w.Load(w.Items.Select(i=>i.Optional?null:(int?)i.Min).ToArray());w.Import(ShareCode.Encode(ShareScope.All,ShareCode.Select(w.Items,ShareScope.All),w.Items.Select(i=>(int?)i.Min).ToArray()));w.Press("Preview Changes");Page();
        foreach(string l in Sink.Lines.Where(l=>l.StartsWith("share ") && !l.StartsWith("share restore") && !l.StartsWith("share undo") && !l.Contains("Exception")))Add(700,18,false,2,l.StartsWith("share refused: ")?"!   "+l.Substring(15):l.Substring(6));
        foreach(var t in new[]{"Graphics  >","<  Lighting & probes","<  Back"})Add(186,20,true,1,t);Add(160,20,true,1,"Share Settings");Add(230,20,true,1,"Restore Game Defaults");
        foreach(var p in w.Graphics.Pages(Array.Empty<ISection>()).First(p=>p.Title=="Eye Adaptation").Parameters)Add(p.Heading?600:p.IsSwitch?346:220,p.Heading?20:22,!p.Heading,1,p.Name);
        File.WriteAllLines(file,o);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    static void Run(string dir)
    {
        UnityEngine.Debug.unityLogger.logHandler=new Sink();
        System.Console.WriteLine("--- 1. the shared list");
        var w=new World(Path.Combine(dir,"a"));
        var real=(PhoenixUltraGI.NativeObserver)RuntimeHelpers.GetUninitializedObject(typeof(PhoenixUltraGI.NativeObserver));
        typeof(PhoenixUltraGI.NativeObserver).GetField("settings",BindingFlags.Instance|BindingFlags.NonPublic).SetValue(real,new PhoenixUltraGI.GiSettings());
        real.Connect(Path.Combine(dir,"gi"));
        string Def(ShareItem i)=>$"{i.Key}|{i.Min}|{i.Max}|{i.Optional}|{i.Scope}";
        var gi=real.ShareItems().ToList();
        Check(gi.Select(Def).SequenceEqual(w.Items.Take(7).Select(Def)),"GI: the seven settings of the real module",string.Join(", ",gi.Select(i=>i.Label)));
        foreach(var i in w.Items)System.Console.WriteLine("     "+Def(i));
        Check(w.Items.Select(i=>i.Key).Distinct().Count()==w.Items.Count && w.Items.Count<=255 && w.Items.All(i=>i.Min>short.MinValue && i.Max<=short.MaxValue && i.Min<i.Max),"unique keys, values fit the code",w.Items.Count+" settings");
        Check(!w.Items.Any(i=>Regex.IsMatch(i.Key,"live|view|diagnos|debug|path|folder|name|user",RegexOptions.IgnoreCase)),"Live Tuning, GI View, diagnostics, paths and names are not in the list");
        var pages=w.Graphics.Pages(Array.Empty<ISection>()).SelectMany(t=>t.Parameters).Where(p=>!p.Diagnostic).Select(p=>p.Name).OrderBy(x=>x).ToArray();
        Check(pages.SequenceEqual(w.Graphics.ShareItems().Select(i=>i.Label).OrderBy(x=>x)),"every graphics slider and switch is in it",pages.Length+" rows");
        uint F(ShareScope s)=>ShareCode.Fingerprint(ShareCode.Select(w.Items,s));
        string prints=$"{F(ShareScope.All):X8} {F(ShareScope.Gi):X8} {F(ShareScope.Eye):X8}";
        Check(prints==File.ReadAllText(Path.Combine(AppContext.BaseDirectory,"../../../schema-1.txt")).Trim(),"the list is the one recorded for schema 1 (a changed list needs a new schema number)",prints);

        System.Console.WriteLine("--- 2. round trip");
        bool ok=true;int longest=0;
        for(int n=0;n<200;n++)
        {
            var want=Random(w,n);w.Load(want);w.Press("All graphics settings");string code=w.Clipboard;longest=Math.Max(longest,code.Length);
            w.Load(Random(w,n+1000));w.Import(code);var got=w.Press("Apply Settings");if(!Same(want,w.All()) || w.Share.Warning){ok=false;System.Console.WriteLine(got);break;}
        }
        Check(ok,"200 random configurations: export, import, equal in every setting",longest+" characters at most");
        w.Load(Random(w,1));var before=w.All();
        foreach(var (row,scope) in new[]{("Global Illumination only",ShareScope.Gi),("Eye Adaptation + Vision only",ShareScope.Eye)})
        {
            w.Load(Random(w,2));w.Press(row);string code=w.Clipboard;var src=w.All();w.Load(before);w.Import(code);w.Press("Apply Settings");var now=w.All();
            bool part=true;for(int i=0;i<now.Length;i++)if(now[i]!=(w.Items[i].Scope==scope?src[i]:before[i]))part=false;
            Check(part && !w.Share.Warning,row+": changes exactly its own settings",$"{ShareCode.Select(w.Items,scope).Count} settings, {code.Length} characters: {code}");w.Load(before);
        }
        {var again=new World(Path.Combine(dir,"a"));w.Load(before);w.Prefs.Flush();w.Graphics.Save();again=new World(Path.Combine(dir,"a"));Check(Same(again.All().Skip(7),before.Skip(7)),"imported values are the saved ones after a restart");}
        w.Press("All graphics settings");string good=w.Clipboard;
        Check(Regex.IsMatch(good,"^PUG1-ALL-[A-Z2-7]+$"),"only letters, digits and two dashes",good);
        w.Load(Random(w,3));w.Import("  `"+string.Join("\r\n",Enumerable.Range(0,good.Length/40+1).Select(i=>good.Substring(i*40,Math.Min(40,good.Length-i*40))))+"` \n");Check(!w.Share.Warning,"line breaks, spaces and code marks from a chat are accepted");
        w.Import(good.ToLowerInvariant());Check(!w.Share.Warning,"lower case is accepted");

        System.Console.WriteLine("--- 3. versions");
        var items=ShareCode.Select(w.Items,ShareScope.All);var target=Random(w,5);
        foreach(string v in new[]{"0.3.18","0.4.0","1.12.255"}){string m=w.Import(ShareCode.Encode(ShareScope.All,items,target,v));Check(!w.Share.Warning && m.Contains(v) && w.Row("Mod version").Read().Applied.Contains("this "+Release.Version) && w.Row("Mod version").Read().Applied.Contains("code "+v),"other mod version, same verified schema: accepted and shown "+v,m);}
        void Refused(string what,string code,string expect)
        {
            var was=w.All();var files=w.Files();string m=w.Import(code);bool apply=w.Row("Apply Settings").Read().Enabled,preview=w.Row("Preview Changes").Read().Enabled;w.Press("Apply Settings");
            Check(w.Share.Warning && !apply && !preview && m.Contains(expect) && Same(was,w.All()) && files.SequenceEqual(w.Files()),"refused: "+what,m);
        }
        w.Prefs.Flush();w.Graphics.Save();
        Refused("newer schema",Forge(good,d=>d[0]=2,ShareScope.All,2),"schema 2");
        Refused("same schema number but another list",Forge(good,d=>d[7]^=1),"different list");
        Refused("schema 0",Forge(good,d=>d[0]=0,ShareScope.All,0),"schema 0");

        System.Console.WriteLine("--- 4. damaged, malformed and out of range");
        foreach(var (n,c,e) in new[]{("empty",""," no text"),("blank"," \r\n\t","no text"),("ordinary text","hello world","not a Phoenix"),("only the prefix","PUG1-ALL-","incomplete"),("cut in the middle",good.Substring(0,good.Length/2),"damaged"),("one character missing",good.Remove(60,1),"damaged"),("one character too many",good+"A","damaged"),("one character changed",good.Substring(0,60)+(good[60]=='A'?'B':'A')+good.Substring(61),"damaged"),("a character that cannot occur",good.Substring(0,60)+"!"+good.Substring(61),"character"),("very long text",new string('A',100000),"Too long"),("a GI code named ALL","PUG1-ALL-"+Gi(),"type"),("another product","ABC1-ALL-"+good.Substring(9),"not a Phoenix"),("two codes",good+good,"damaged")})Refused(n,c,e);
        string Gi(){w.Press("Global Illumination only");return w.Clipboard.Substring(8);}
        int caught=0,all=0;var chars=good.ToCharArray();
        for(int i=9;i<good.Length;i++)foreach(char x in "A7"){if(good[i]==x)continue;chars[i]=x;all++;if(ShareCode.Decode(new string(chars),s=>ShareCode.Select(w.Items,s),out _)==null)caught++;chars[i]=good[i];}
        Check(caught==all,"every single wrong character is found",$"{caught} of {all}");
        var rnd=new System.Random(9);bool thrown=false;for(int i=0;i<20000;i++){string x=(i%2==0?"PUG1-ALL-":"")+new string(Enumerable.Range(0,rnd.Next(0,400)).Select(_=>i%3==0?(char)rnd.Next(1,65535):"ABCDEFGHIJKLMNOPQRSTUVWXYZ234567-"[rnd.Next(33)]).ToArray());try{if(ShareCode.Decode(x,s=>ShareCode.Select(w.Items,s),out string why)!=null || why==null)thrown=true;}catch{thrown=true;}}
        Check(!thrown,"20000 random texts: always a reason, never an exception");
        int bad=0,tried=0;
        for(int i=0;i<items.Count;i++)foreach(int v in new[]{items[i].Min-1,items[i].Max+1,short.MaxValue,short.MinValue+1,int.MinValue})
        {
            if(v==int.MinValue && items[i].Optional)continue;int at=ShareCode.Header+2*i;short s=v==int.MinValue?short.MinValue:(short)v;tried++;
            string c=Forge(good,d=>{d[at]=(byte)(s>>8);d[at+1]=(byte)s;});if(ShareCode.Decode(c,q=>ShareCode.Select(w.Items,q),out string why)==null && why.Contains(items[i].Label))bad++;
        }
        Check(bad==tried,"every setting refuses values outside its range, or a missing value where none is allowed",$"{bad} of {tried}");
        Refused("a value out of range",Forge(good,d=>{d[ShareCode.Header+2]=0;d[ShareCode.Header+3]=81;}),"GI Intensity = 81");
        Refused("a wrong number of settings",Forge(good,d=>d[9]--),"wrong length");Refused("an extra setting",Forge(good,d=>{d.Add(0);d.Add(1);}),"wrong length");

        System.Console.WriteLine("--- 5. preview, atomic import, undo");
        w.Load(Random(w,20));w.Prefs.Flush();w.Graphics.Save();var start=w.All();var disk=w.Files();target=Random(w,21);string next=ShareCode.Encode(ShareScope.All,items,target);int differ=start.Zip(target).Count(p=>p.First!=p.Second);
        Check(!new World(Path.Combine(dir,"b")).Row("Undo Last Import").Read().Enabled,"nothing to undo at first");
        w.Import(next);string msg=w.Press("Preview Changes");var shown=w.Share.Parameters.Where(p=>p.Wide && p.Read().Supported).ToList();
        Check(shown.Count==differ && msg.StartsWith(differ+" changes") && Same(start,w.All()) && disk.SequenceEqual(w.Files()),"preview lists every difference and changes nothing",$"{differ} changes, for example {shown[0].Name}: {shown[0].Read().Applied}");
        w.Press("Apply Settings");Check(Same(target,w.All()) && !w.Row("Apply Settings").Read().Enabled && w.Row("Undo Last Import").Read().Enabled,"applied; Apply needs a new validation",w.Share.Message);
        w.Load(Random(w,22));w.Press("Undo Last Import");Check(Same(start,w.All()) && !w.Row("Undo Last Import").Read().Enabled && !File.Exists(Path.Combine(w.Dir,"share-undo.cfg")),"Undo Last Import restores the complete previous configuration",w.Share.Message);
        w.Import(next);w.Press("Apply Settings");w=new World(w.Dir){};Check(w.Row("Undo Last Import").Read().Enabled,"undo is still there after a restart");
        for(int i=0;i<7;i++)w.Gi[i]=target[i].Value;w.Press("Undo Last Import");Check(Same(start,w.All()),"and works");
        // Failures in the middle.
        items=ShareCode.Select(w.Items,ShareScope.All);w.Load(start);w.Prefs.Flush();w.Graphics.Save();disk=w.Files();int broken=0,cases=0;
        for(int k=0;k<items.Count;k++)
        {
            if(start[k]==target[k])continue;
            foreach(bool throws in new[]{true,false})
            {
                var item=items[k];var set=item.Set;int calls=0;cases++;
                item.Set=v=>{if(++calls==1 && throws)throw new InvalidOperationException("x");if(calls>1)set(v);};
                w.Import(next);w.Press("Apply Settings");item.Set=set;
                if(!Same(start,w.All()) || !w.Share.Warning || !w.Share.Message.Contains("All previous settings are restored") || w.Row("Undo Last Import").Read().Enabled || File.Exists(Path.Combine(w.Dir,"share-undo.cfg")))broken++;
            }
        }
        Check(broken==0 && disk.SequenceEqual(w.Files()),"a setting that throws or ignores its value: complete rollback, in memory and on disk",$"{cases} failure points");
        w.GiFails=true;w.Import(next);msg=w.Press("Apply Settings");Check(Same(start,w.All()) && w.Share.Warning && msg.Contains("could not be written") && disk.SequenceEqual(w.Files()),"a settings file that cannot be written: complete rollback",msg);w.GiFails=false;
        foreach(string file in new[]{"graphics-v3.cfg","eye-v1.cfg","vision-v1.cfg","reflections-v5.cfg"})
        {
            string f=Path.Combine(w.Dir,file);using(var hold=new FileStream(f,FileMode.Open,FileAccess.Read,FileShare.Read)){w.Import(next);msg=w.Press("Apply Settings");}
            bool mem=Same(start,w.All()) && w.Share.Warning;w.Prefs.Dirty=true;w.Prefs.Flush();w.Graphics.Save();Check(mem && disk.SequenceEqual(w.Files()),"locked file "+file+": previous settings stay",msg);
        }
        {
            var f=w.Graphics.ShareItems().First(i=>i.Key=="Lighting/AO intensity");f.Set(123);bool first,second;string path=Path.Combine(w.Dir,"graphics-v3.cfg");
            using(var hold=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read)){first=w.Graphics.SaveNow();second=w.Graphics.SaveNow();}
            Check(!first && !second && w.Graphics.SaveNow() && File.ReadAllText(path).Contains("Lighting/AO intensity=123"),"a failed write is tried again, never reported as saved");w.Load(start);w.Prefs.Flush();w.Graphics.Save();
        }
        Directory.CreateDirectory(Path.Combine(w.Dir,"share-undo.cfg.tmp"));w.Import(next);msg=w.Press("Apply Settings");Check(Same(start,w.All()) && w.Share.Warning,"no undo copy, no import",msg);Directory.Delete(Path.Combine(w.Dir,"share-undo.cfg.tmp"));
        w.Local=false;w.Import(next);msg=w.Press("Apply Settings");Check(Same(start,w.All()) && w.Share.Warning,"GI codes are refused outside local single-player",msg);
        var eye=ShareCode.Select(w.Items,ShareScope.Eye);w.Import(ShareCode.Encode(ShareScope.Eye,eye,eye.Select(i=>(int?)i.Max).ToList()));w.Press("Apply Settings");Check(eye.All(i=>i.Get()==i.Max) && !w.Share.Warning,"Eye + Vision codes are allowed there");w.Press("Undo Last Import");w.Local=true;
        SaveHold.On=true;w.Import(next);msg=w.Press("Apply Settings");Check(Same(start,w.All()) && w.Share.Warning,"no import while Live Tuning runs",msg);SaveHold.On=false;
        w.Import(ShareCode.Encode(ShareScope.All,items,start));Check(w.Press("Preview Changes").Contains("equals"),"a code with the current settings",w.Share.Message);
        var none=new World(Path.Combine(dir,"c"),false);Check(!none.Row("All graphics settings").Read().Enabled && none.Import(next).Contains("not available") && none.Row("Eye Adaptation + Vision only").Read().Enabled,"without the GI module only Eye + Vision can be shared",none.Share.Message);
        File.WriteAllText(Path.Combine(dir,"c","share-undo.cfg"),"garbage");none=new World(Path.Combine(dir,"c"));Check(!none.Row("Undo Last Import").Read().Enabled,"a damaged undo copy is ignored");
        w.Clipboard=null;w.Press("Paste settings code");Check(w.Share.Warning && !w.Row("Validate code").Read().Enabled,"an empty clipboard",w.Share.Message);

        System.Console.WriteLine("--- 6. privacy and safety");
        int mark=Sink.Lines.Count;w.Import("my secret text 12345");w.Import(good);w.Press("Apply Settings");w.Press("Undo Last Import");
        Check(!Sink.Lines.Skip(mark).Any(l=>l.Contains("secret") || l.Contains(good.Substring(20,20))),"clipboard text never reaches the log",Sink.Lines.Count-mark+" log lines");
        var raw=System.Text.Encoding.ASCII.GetString(Bytes(good).ToArray());Check(!raw.Contains(Environment.UserName,StringComparison.OrdinalIgnoreCase) && Bytes(good).Count==ShareCode.Header+2*items.Count,"a code holds the header and one number per setting, nothing else",Bytes(good).Count+" bytes");
        string src2=string.Concat(new[]{"Share.cs","ShareCode.cs","ShareItems.cs"}.Select(f=>File.ReadAllText(Path.Combine(AppContext.BaseDirectory,"../../../../src",f))));
        Check(!Regex.IsMatch(src2,@"System\.Net|WebRequest|HttpClient|Socket|Process\.Start|Arm\("),"no network, no process, no way to arm Live Tuning");
        Check(w.Share.Parameters.Where(p=>p.Button!=null).All(p=>p.IsSwitch && p.Read().Value==0) && string.Join("|",w.Share.Parameters.Take(11).Select(p=>p.Name))=="Export (copies a code)|All graphics settings|Global Illumination only|Eye Adaptation + Vision only|Import|Paste settings code|Validate code|Mod version|Preview Changes|Apply Settings|Undo Last Import","menu order");
    }
}
