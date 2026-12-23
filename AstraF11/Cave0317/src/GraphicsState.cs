using System;
using System.Collections.Generic;
using System.IO;
using System.Globalization;

namespace Astra.ControlCenter
{
    internal sealed class GraphicsState
    {
        readonly string path;
        readonly Action<string> log;
        internal readonly List<Field> Fields=new List<Field>();
        internal bool Dirty,Failed,Unsaved; // Unsaved: the last write failed (0.3.17, so that SaveNow tries again)
        internal GraphicsState(string file,Action<string> log){path=file;this.log=log;}
        internal sealed class Field
        {
            readonly GraphicsState owner;
            internal readonly string Group,Key;
            internal readonly Parameter UI;
            internal int? Desired;
            internal int Original;
            internal float? NativeText {get;set;}
            internal bool Visible,Pending;
            internal Action<int> Changed;
            internal Func<bool> Active=null;
            internal Field(GraphicsState state,string category,string group,string name,int min,int max,string unit)
            {
                owner=state; Group=category+"/"+group;Key=category+"/"+name;
                UI=new Parameter(name,()=>new Reading(Visible,Active==null || Active(),Desired??Original,Desired.HasValue?"Override":"Game"),Set,unit,min,max);
                UI.ResetEffect=()=>state.Reset(Group);
                UI.Native=()=>Original;
                UI.NativeLabel=()=>NativeText.HasValue
                    ?NativeText.Value.ToString("G5")+" (native)":UI.Display(Original);
                UI.ResetOne=()=>Change(null);
                state.Fields.Add(this);
            }
            internal void Set(int v)
            {
                Change(v);Changed?.Invoke(v);
            }
            internal void Change(int? v)
            {
                if(Desired==v)return;
                Desired=v;Pending=true;owner.Dirty=true;
                owner.log($"{Key} originalUI={Original} requestedUI={v?.ToString()??"game"} target=player pending");
            }
            internal int Sample(int value)
            {
                Original=value;Visible=true;return Desired??value;
            }
        }
        internal void Reset(string group=null)
        {
            foreach(var f in Fields)if(group==null || f.Group==group)f.Change(null);
        }
        static readonly HashSet<string> Retired=new HashSet<string>{
            "Colors/Color filter R","Colors/Color filter G","Colors/Color filter B",
            "Colors/Shadow brightness","Colors/Shadows R","Colors/Shadows G","Colors/Shadows B",
            "Colors/Shadow zone start","Colors/Shadow zone end",
            "Shadows/Micro shadows","Shadows/Micro opacity",
            "Post Processing/Motion blur","Post Processing/Blur intensity",
            "Colors/Midtones R","Colors/Midtones G","Colors/Midtones B",
            "Colors/Highlights R","Colors/Highlights G","Colors/Highlights B",
            "Atmosphere/Mean free path","Atmosphere/Max fog distance",
            "Post Processing/Vignette","Post Processing/Vignette intensity",
            "Post Processing/Lens distortion","Post Processing/Grain type"
        };
        internal void Load(string legacy=null)
        {
            var source=File.Exists(path)?path:legacy;
            if(!File.Exists(source))return;
            try
            {
                if(new FileInfo(source).Length>16384)throw new FormatException();
                var settings=new Dictionary<Field,int>();
                foreach(string line in File.ReadAllLines(source))
                {
                    var a=line.Split('=');
                    if(a.Length==2 && Retired.Contains(a[0]))continue;
                    if(source!=path && a.Length==2 && a[0]=="Atmosphere/Fog")
                    {
                        if(a[1]=="1")continue;
                        if(a[1]!="0")throw new FormatException();
                        a[0]="Atmosphere/Fog density";
                    }
                    var f=Fields.Find(x=>x.Key==a[0]);
                    if(a.Length!=2 || f==null || !int.TryParse(a[1],NumberStyles.AllowLeadingSign,CultureInfo.InvariantCulture,out int v) ||
                       v<f.UI.Min || v>f.UI.Max)throw new FormatException();
                    settings.Add(f,v);
                }
                foreach(var item in settings){item.Key.Desired=item.Value;item.Key.Pending=true;}
                if(source!=path){Dirty=true;Save();log($"graphics migration retained={settings.Count} saved={!Failed}");}
            }
            catch(Exception e){Failed=true;log("graphics settings rejected "+e.Message);}
        }
        internal void Save()
        {
            if(!Dirty || SaveHold.On)return;
            string tmp=path+"."+Guid.NewGuid().ToString("N");
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                using(var writer=new StreamWriter(tmp))
                    foreach(var f in Fields)if(f.Desired.HasValue)writer.WriteLine(f.Key+"="+f.Desired.Value.ToString(CultureInfo.InvariantCulture));
                if(File.Exists(path))File.Replace(tmp,path,null);else File.Move(tmp,path);
                Failed=Dirty=Unsaved=false;
            }
            catch(Exception e){Failed=Unsaved=true;Dirty=false;log("graphics save failed "+e.Message);}
            finally{try{if(File.Exists(tmp))File.Delete(tmp);}catch(Exception e){log(e.Message);}}
        }
    }
    // Each binding owns one transient value. Respect a subsequent external write.
    internal sealed class FrameValue<T>
    {
        readonly Func<T> read;
        readonly Action<T> write;
        internal T Original,Applied;
        internal bool Owned;
        internal FrameValue(Func<T> read,Action<T> write){this.read=read;this.write=write;}
        internal void Apply(T value)
        {
            Original=read();Applied=value;
            if(EqualityComparer<T>.Default.Equals(value,Original))return;
            Owned=true;write(value);Applied=read();
        }
        internal bool Restore()
        {
            if(!Owned)return true;
            if(!EqualityComparer<T>.Default.Equals(read(),Applied)){Owned=false;return false;}
            write(Original);Owned=false;
            return EqualityComparer<T>.Default.Equals(read(),Original);
        }
    }
}
