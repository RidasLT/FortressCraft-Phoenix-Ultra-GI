using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace Astra.ControlCenter
{
    // 0.3.14 Live Tuning, engine-free part. OFF by default, never stored, switched on by the owner in Diagnostics.
    // Local files only, in one fixed folder. A command may set allowlisted menu parameters, request a picture of the
    // game's own frame, wait, restore or stop. No network, no code loading, no input, no desktop access.
    // Every stop (menu key, STOP file, stop command, idle, world exit, unload) restores the starting values.
    internal sealed class LiveSession
    {
        internal const int MaxBytes=2048, MaxSteps=24, MaxShots=200;
        internal const double IdleSeconds=600, PollSeconds=.2, StateSeconds=.5, TraceSeconds=.1, ShotSettle=.4;
        readonly string root;
        readonly Func<IReadOnlyDictionary<string,Parameter>> resolve;
        readonly Action<string> shoot, log;
        readonly Func<string> readings, trace;
        readonly string traceHeader;
        struct Saved { internal int Value; internal bool Game; }
        readonly Dictionary<string,Saved> saved=new Dictionary<string,Saved>();
        IReadOnlyDictionary<string,Parameter> targets;
        readonly Queue<string[]> steps=new Queue<string[]>();
        readonly StringBuilder rows=new StringBuilder();
        string folder, id="0", result="";
        double poll, state, sample, wait, lastCommand, clock;
        bool Busy=>steps.Count>0 || clock<wait;
        int shots, faults;
        internal bool Armed {get;private set;}
        internal bool Active {get;private set;}
        internal string Folder=>folder;
        internal LiveSession(string root,Func<IReadOnlyDictionary<string,Parameter>> resolve,Action<string> shoot,
            Func<string> readings,string traceHeader,Func<string> trace,Action<string> log)
        {
            this.root=root;this.resolve=resolve;this.shoot=shoot;this.readings=readings;
            this.traceHeader=traceHeader;this.trace=trace;this.log=log;
        }
        string In=>Path.Combine(root,"command.txt");
        string StopFile=>Path.Combine(root,"STOP");
        internal bool Ended {get;private set;} // a session was stopped by opening the menu that is now on screen
        internal void Arm(bool on){Armed=on;Ended=false;if(!on)Stop("switched off");}
        // The menu closed. The owner's own close and a switch to another window both start a session that the owner has
        // switched ON; every other reason cancels the switch. Nothing starts without that switch.
        internal void MenuClosed(string reason,double now,string stamp)
        {
            Ended=false;
            if(Armed && (reason=="user" || reason=="focus"))Begin(now,stamp);else Arm(false);
        }
        // A window change is only recorded. It never stops a session.
        internal void Focus(bool focused){if(Active)Note(focused?"window back":"window left");}

        // Starts when the menu closes, after the menu has saved its own changes.
        internal void Begin(double now,string stamp)
        {
            if(!Armed || Active)return;
            Armed=false;
            try{Open(now,stamp);}
            catch(Exception e){SaveHold.On=Active=false;log("live tuning could not start "+e.Message);}
        }
        void Remove(string file){try{File.Delete(file);}catch(Exception e){log("live file "+e.Message);}}
        void Open(double now,string stamp)
        {
            folder=Path.Combine(root,"session-"+stamp);
            Directory.CreateDirectory(folder);
            File.Delete(In);File.Delete(StopFile);
            targets=resolve();
            saved.Clear();steps.Clear();rows.Clear();
            foreach(var t in targets)
            {
                var r=t.Value.Read();
                saved[t.Key]=new Saved{Value=r.Value,Game=r.Applied=="Game"};
            }
            shots=faults=0;id="0";result="started";
            poll=state=sample=wait=clock=0;lastCommand=now;
            File.WriteAllText(Path.Combine(folder,"trace.csv"),traceHeader+"\n");
            File.WriteAllText(Path.Combine(folder,"start.txt"),Values()+readings());
            SaveHold.On=true;Active=true;
            Note("started");
        }
        internal void Tick(double now)
        {
            if(!Active)return;
            clock=now;
            try
            {
                if(now>=poll)
                {
                    poll=now+PollSeconds;
                    if(File.Exists(StopFile)){Stop("STOP file");Remove(StopFile);return;}
                    if(File.Exists(In))
                    {
                        string text=null;
                        if(new FileInfo(In).Length<=MaxBytes)text=File.ReadAllText(In);
                        File.Delete(In);
                        lastCommand=now;
                        Accept(text);
                        if(!Active)return;
                        state=0;
                    }
                    if(now-lastCommand>IdleSeconds){Stop("idle");return;}
                }
                while(steps.Count>0 && now>=wait && Active)Run(steps.Dequeue(),now);
                if(!Active)return;
                if(now>=sample){sample=now+TraceSeconds;rows.Append(trace()).Append('\n');}
                if(now>=state){state=now+StateSeconds;WriteState();}
                faults=0;
            }
            catch(Exception e)
            {
                // A reader may hold a file for a moment. Persistent trouble ends the session.
                if(++faults<20 && e is IOException)return;
                log("live tuning fault "+e);Stop("fault");
            }
        }
        void Accept(string text)
        {
            var parsed=new List<string[]>();
            string next="?",error=null;
            if(text==null)error="command too large";
            else foreach(string raw in text.Split('\n'))
            {
                string line=raw.Trim();
                if(line.Length==0)continue;
                if(line.StartsWith("id=",StringComparison.Ordinal)){next=Name(line.Substring(3))?line.Substring(3):"?";continue;}
                var a=line.Split(new[]{' '},2);
                string arg=a.Length>1?a[1].Trim():"";
                error=Check(a[0],arg);
                if(error!=null)break;
                parsed.Add(new[]{a[0],arg});
                if(parsed.Count>MaxSteps){error="too many steps";break;}
            }
            id=next;
            if(error==null && parsed.Count==1 && parsed[0][0]=="stop"){Stop("stop command");return;}
            if(error==null && Busy)error="busy";
            if(error==null && parsed.Count==0)error="empty";
            if(error!=null){result="rejected: "+error;Note("command "+id+" "+result);return;}
            result="running";
            foreach(var p in parsed)steps.Enqueue(p);
        }
        // The whole command is checked before any step runs.
        string Check(string verb,string arg)
        {
            switch(verb)
            {
                case "set":
                    var a=arg.Split('=');
                    if(a.Length!=2 || !targets.TryGetValue(a[0],out var p))return "unknown parameter "+arg;
                    if(!int.TryParse(a[1],NumberStyles.AllowLeadingSign,CultureInfo.InvariantCulture,out int v) || v<p.Min || v>p.Max)
                        return $"{a[0]} needs {p.Min}..{p.Max}";
                    return null;
                case "wait":
                    return Seconds(arg)>0?null:"wait needs 0..30 seconds";
                case "shot": return !Name(arg)?"bad picture name":null;
                case "mark": return Name(arg)?null:"bad mark";
                case "restore": case "ping": case "stop": return arg.Length==0?null:verb+" takes no argument";
                default: return "unknown command "+verb;
            }
        }
        static double Seconds(string s)=>double.TryParse(s,NumberStyles.AllowDecimalPoint,CultureInfo.InvariantCulture,out double v) && v>0 && v<=30?v:0;
        static bool Name(string s)
        {
            if(s.Length==0 || s.Length>40)return false;
            foreach(char c in s)if(!(c>='a' && c<='z' || c>='A' && c<='Z' || c>='0' && c<='9' || c=='-' || c=='_'))return false;
            return true;
        }
        void Run(string[] step,double now)
        {
            string verb=step[0],arg=step[1];
            if(verb=="set")
            {
                var a=arg.Split('=');int v=int.Parse(a[1],CultureInfo.InvariantCulture);
                var p=targets[a[0]];
                p.Set(v);
                if(p.Read().Value!=v){steps.Clear();result="refused: "+arg+" (row disabled or unavailable)";Note(result);return;}
            }
            else if(verb=="wait")wait=now+Seconds(arg);
            else if(verb=="shot")
            {
                if(shots>=MaxShots){steps.Clear();result="refused: picture limit";return;}
                string name=Path.Combine(folder,(++shots).ToString("000",CultureInfo.InvariantCulture)+"-"+arg);
                File.WriteAllText(name+".txt",Values()+readings());
                shoot(name+".png");
                wait=now+ShotSettle; // the picture is taken at the end of this frame; later steps must not change it
            }
            else if(verb=="restore")Restore();
            else if(verb=="stop"){Stop("stop command");return;}
            Note(verb+(arg.Length>0?" "+arg:""));
            if(steps.Count==0)result="done";
        }
        void Restore()
        {
            foreach(var s in saved)
                try
                {
                    var p=targets[s.Key];var r=p.Read();
                    if(s.Value.Game){if(r.Applied!="Game")p.ResetOne();}
                    else if(r.Value!=s.Value.Value || r.Applied=="Game")p.Force(s.Value.Value);
                }
                catch(Exception e){log("live restore "+s.Key+" "+e.Message);}
        }
        internal void Stop(string reason)
        {
            Armed=false;
            if(!Active)return;
            Active=false;Ended=true;
            steps.Clear();
            Restore();
            SaveHold.On=false;
            result="stopped: "+reason;
            try{Note(result);WriteState();}catch(Exception e){log("live stop "+e.Message);}
            log("live tuning stopped reason="+reason+" values restored");
        }
        string Values()
        {
            var b=new StringBuilder();
            foreach(var t in targets)
            {
                var r=t.Value.Read();
                b.Append(t.Key).Append('=').Append(r.Value.ToString(CultureInfo.InvariantCulture)).Append(" | ").Append(t.Value.Display(r.Value))
                    .Append(r.Supported?r.Enabled?"":" | disabled":" | unavailable").Append(saved.TryGetValue(t.Key,out var s) && s.Value!=r.Value?" | was "+s.Value:"").Append('\n');
            }
            return b.ToString();
        }
        void Note(string text)
        {
            rows.Append("# ").Append(text).Append('\n');
            log("live "+text);
        }
        void WriteState()
        {
            File.AppendAllText(Path.Combine(folder,"trace.csv"),rows.ToString());
            rows.Clear();
            string file=Path.Combine(root,"state.txt");
            File.WriteAllText(file+".tmp",$"active={(Active?1:0)}\nid={id}\nresult={(Active && Busy?"running":result)}\nsession={Path.GetFileName(folder)}\nshots={shots}\n"+Values()+(Active?readings():"")+"end=1\n");
            if(File.Exists(file))File.Replace(file+".tmp",file,null);else File.Move(file+".tmp",file);
        }
    }
}
