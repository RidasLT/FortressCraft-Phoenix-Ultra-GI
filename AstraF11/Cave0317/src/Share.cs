using System;
using System.Collections.Generic;
using System.IO;

namespace Astra.ControlCenter
{
    // 0.3.17 Share Settings: export and import of settings codes through the clipboard. No network, no account.
    // The clipboard is read only when the player presses Paste, and its text is never logged.
    // Only the settings in the item list can be read or changed. Live Tuning and GI View are not in it.
    internal sealed class SettingsShare:ISection
    {
        readonly List<ShareItem> all;
        readonly bool gi;
        readonly string undoFile;
        readonly Func<string> read;
        readonly Action<string> write,log;
        readonly Func<bool> save;
        readonly Func<ShareScope,string> blocked;
        string pasted;
        ShareCode ready,undo;
        string from="none";
        bool preview;
        internal bool Warning{get;private set;}
        internal string Message{get;private set;}="Settings codes work offline. Nothing is sent anywhere.";
        public string Title=>"Share Settings";
        public string Status=>Warning?"!   "+Message:Message;
        public IReadOnlyList<Parameter> Parameters{get;}
        public void RestoreDefaults(){}

        // save: writes every settings file, false when one failed. blocked: a reason why this scope must not change now, or null.
        internal SettingsShare(List<ShareItem> items,bool gi,string folder,Func<string> read,Action<string> write,Func<bool> save,Func<ShareScope,string> blocked,Action<string> log)
        {
            all=items;this.gi=gi;this.read=read;this.write=write;this.save=save;this.blocked=blocked;this.log=log;
            undoFile=Path.Combine(folder,"share-undo.cfg");
            undo=ReadUndo();
            Parameter Button(string name,string label,Func<bool> enabled,Func<string> text,Action run)=>new Parameter(name,
                ()=>new Reading(true,enabled(),0,text()),_=>Guarded(name,run)){Button=label};
            Parameter Heading(string name)=>new Parameter(name,()=>new Reading(true,false,0,""),_=>{}){Diagnostic=true,Heading=true};
            string Count(ShareScope s)=>Items(s) is List<ShareItem> l?l.Count+" settings":"Unavailable";
            var rows=new List<Parameter>{
                Heading("Export (copies a code)"),
                Button("All graphics settings","Copy",()=>gi,()=>Count(ShareScope.All),()=>Export(ShareScope.All)),
                Button("Global Illumination only","Copy",()=>gi,()=>Count(ShareScope.Gi),()=>Export(ShareScope.Gi)),
                Button("Eye Adaptation + Vision only","Copy",()=>true,()=>Count(ShareScope.Eye),()=>Export(ShareScope.Eye)),
                Heading("Import"),
                Button("Paste settings code","Paste",()=>true,()=>pasted==null?"":pasted.Length+" characters",Paste),
                Button("Validate code","Validate",()=>pasted!=null,()=>ready!=null?"Valid: "+ShareCode.Title(ready.Scope):Warning && pasted!=null?"Not valid":"",Validate),
                new Parameter("Mod version",()=>new Reading(true,false,0,"this "+Release.Version+"   /   code "+from),_=>{}){Diagnostic=true},
                Button("Preview Changes","Preview",()=>ready!=null,()=>ready==null?"":Changes()+" changes",Preview),
                Button("Apply Settings","Apply",()=>ready!=null,()=>"",Apply),
                Button("Undo Last Import","Undo",()=>undo!=null,()=>undo==null?"Nothing to undo":ShareCode.Title(undo.Scope),Undo)
            };
            foreach(var i in all)
            {
                var item=i;
                rows.Add(new Parameter(item.Label,()=>{
                    if(!preview || ready==null)return new Reading(false,false,0,"");
                    int at=Items(ready.Scope).IndexOf(item);
                    if(at<0)return new Reading(false,false,0,"");
                    int? now=item.Get(),next=ready.Values[at];
                    return new Reading(now!=next,false,0,item.Text(now)+"   >   "+item.Text(next));
                },_=>{}){Diagnostic=true,Wide=true});
            }
            Parameters=rows;
        }
        List<ShareItem> Items(ShareScope s)=>gi || s==ShareScope.Eye?ShareCode.Select(all,s):null;
        void Say(string text,bool warning=false){Message=text;Warning=warning;log("share "+(warning?"refused: ":"")+text);}
        void Guarded(string name,Action run)
        {
            try{run();}
            catch(Exception e){ready=null;preview=false;Say(name+" failed: "+e.GetType().Name+". No setting was changed.",true);}
        }
        static List<int?> Now(List<ShareItem> items){var v=new List<int?>();foreach(var i in items)v.Add(i.Get());return v;}
        int Changes()
        {
            var items=Items(ready.Scope);int n=0;
            for(int i=0;i<items.Count;i++)if(items[i].Get()!=ready.Values[i])n++;
            return n;
        }
        internal void Export(ShareScope scope)
        {
            var items=Items(scope);
            if(items==null){Say("Global Illumination is not available in this session.",true);return;}
            var values=Now(items);
            for(int i=0;i<items.Count;i++)if(!items[i].Valid(values[i])){Say("Not exported: "+items[i].Label+" has a value outside its range.",true);return;}
            string code=ShareCode.Encode(scope,items,values);
            write(code);
            if(read()!=code)Say("The code could not be placed on the clipboard.",true);
            else Say($"Copied: {ShareCode.Title(scope)}, {items.Count} settings, {code.Length} characters.");
        }
        internal void Paste()
        {
            ready=null;preview=false;from="none";pasted=null;
            string text=read();
            if(string.IsNullOrWhiteSpace(text)){Say("The clipboard has no text.",true);return;}
            pasted=text.Length>ShareCode.MaxText?text.Substring(0,ShareCode.MaxText+1):text;
            Say("Code pasted. Press Validate.");
        }
        internal void Validate()
        {
            ready=null;preview=false;from="none";
            var code=ShareCode.Decode(pasted,Items,out string why);
            if(code==null){Say(why+" Nothing was changed.",true);return;}
            ready=code;from=code.Version;
            Say($"Valid code: {ShareCode.Title(code.Scope)}, {Changes()} settings differ."+(code.Version==Release.Version?"":$" Mod {code.Version} uses the same settings schema."));
        }
        internal void Preview()
        {
            if(ready==null)return;
            preview=true;int n=Changes();
            Say(n==0?"This code equals your current settings.":$"{n} changes are listed below. Nothing has been changed yet.");
        }
        internal void Apply()
        {
            if(ready==null)return;
            var code=ready;var items=Items(code.Scope);
            string why=Block(code.Scope);
            if(why!=null){Say(why+" Nothing was changed.",true);return;}
            var before=Now(items);
            for(int i=0;i<items.Count;i++)if(!items[i].Valid(before[i])){Say("A current setting could not be read. Nothing was changed.",true);return;}
            // The undo copy is on disk before the first change, so even a crash during the import can be undone.
            string old=File.Exists(undoFile)?File.ReadAllText(undoFile):null;
            if(!WriteUndo(ShareCode.Encode(code.Scope,items,before))){Say("The undo copy could not be saved. Nothing was changed.",true);return;}
            why=Transact(items,code.Values,before);
            if(why!=null){WriteUndo(old);Say("Import failed ("+why,true);ready=null;preview=false;return;}
            undo=new ShareCode{Version=Release.Version,Scope=code.Scope,Values=before.ToArray()};
            ready=null;preview=false;
            Say("Settings imported. Undo Last Import brings the previous ones back.");
        }
        internal void Undo()
        {
            if(undo==null)return;
            string why=Block(undo.Scope);
            if(why!=null){Say(why+" Nothing was changed.",true);return;}
            var items=Items(undo.Scope);
            why=Transact(items,undo.Values,Now(items));
            if(why!=null){Say("Undo failed ("+why,true);return;}
            undo=null;ready=null;preview=false;WriteUndo(null);
            Say("The settings from before the import are back.");
        }
        string Block(ShareScope scope)=>SaveHold.On?"Live Tuning is running.":Items(scope)==null?"Global Illumination is not available in this session.":blocked(scope);
        // All or nothing: set, read back, save. Any problem restores every value and saves again.
        string Transact(List<ShareItem> items,IReadOnlyList<int?> values,IReadOnlyList<int?> before)
        {
            string why;
            try
            {
                for(int i=0;i<items.Count;i++)if(items[i].Get()!=values[i])items[i].Set(values[i]);
                why=null;
                for(int i=0;i<items.Count && why==null;i++)if(items[i].Get()!=values[i])why=items[i].Label+" was not accepted";
                if(why==null && !save())why="a settings file could not be written";
            }
            catch(Exception e){why=e.GetType().Name;log("share "+e);}
            if(why==null)return null;
            int left=0;
            for(int i=0;i<items.Count;i++)
                try{if(items[i].Get()!=before[i])items[i].Set(before[i]);if(items[i].Get()!=before[i])left++;}
                catch(Exception e){left++;log("share restore "+items[i].Key+" "+e.Message);}
            bool stored=false;
            try{stored=save();}catch(Exception e){log("share restore save "+e.Message);}
            return why+"). "+(left>0?left+" settings could not be restored.":"All previous settings are restored."+(stored?"":" Saving them failed; check the disk."));
        }
        ShareCode ReadUndo()
        {
            try
            {
                if(!File.Exists(undoFile) || new FileInfo(undoFile).Length>ShareCode.MaxText)return null;
                var code=ShareCode.Decode(File.ReadAllText(undoFile),Items,out string why);
                if(code==null)log("share undo copy ignored: "+why);
                return code;
            }
            catch(Exception e){log("share undo copy unreadable "+e.GetType().Name);return null;}
        }
        bool WriteUndo(string text)
        {
            string tmp=undoFile+".tmp";
            try
            {
                if(text==null){File.Delete(undoFile);return true;}
                Directory.CreateDirectory(Path.GetDirectoryName(undoFile));
                File.WriteAllText(tmp,text);
                if(File.Exists(undoFile))File.Replace(tmp,undoFile,null);else File.Move(tmp,undoFile);
                return true;
            }
            catch(Exception e){log("share undo copy "+e.GetType().Name);return false;}
        }
    }
}
