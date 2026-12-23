using System.Collections.Generic;
using Astra.ReflectionTest;

namespace Astra.ControlCenter
{
    internal sealed partial class Reflections : ISection
    {
        readonly Controls c;
        internal readonly Highlights Highlights;
        internal readonly Softness Softness;
        internal readonly Intensity Points, Spots;
        readonly Preferences prefs;
        bool floorPending, specPending, ssrPending;
        static readonly string[] Labels = BuildLabels();
        static string[] BuildLabels()
        {
            var labels = new string[101];
            for (int i = 0; i < labels.Length; i++) labels[i] = "Original × " + i + "%";
            return labels;
        }
        public string Title => "Reflections";
        public string Status => c.Status + (prefs.Failed ? "   /   Settings file error" : prefs.Dirty ? "   /   Unsaved" : "");
        public IReadOnlyList<Parameter> Parameters { get; }
        internal Reflections(Controls controls, Preferences settings)
        {
            c = controls; prefs = settings;
            Highlights = new Highlights(c, prefs);
            Softness=new Softness(prefs,c);
            Points=new Intensity(1,prefs,c,Softness);
            Spots=new Intensity(2,prefs,c,Softness);
            Parameters = new[]{
                new Parameter("Ground reflections",()=>new Reading(c.Count>0 || !c.Ground,true,c.Ground?1:0,"Floor probes"),v=>Floor(v==1,c.Percent)),
                new Parameter("Floor intensity",()=>new Reading(c.Count>0,c.Ground,c.Percent,c.Ground?Labels[c.Percent]:"Ground off"),v=>Floor(true,v),"%",0,100),
                new Parameter("Direct specular",()=>Gate(false),v=>Change(false,v==1)),
                new Parameter("Screen space reflections",()=>Gate(true),v=>Change(true,v==1)),
                new Parameter("Spotlight specular",Highlights.SpotReading,Highlights.SetSpot),
                new Parameter("Floor roughness filter",Highlights.FilterReading,Highlights.SetFilter),
                new Parameter("Spotlight highlight softness",Softness.Read,Softness.Set,"%",0,100),
                Points.Slider("Point specular"),
                Spots.Slider("Spot specular level"),
                new Parameter("Point softness",()=>new Reading(Softness.Ready && PointCount>0 && c.Sampled && c.SpecEffective && prefs.Spec,true,prefs.PointSoft,""),
                    v=>{prefs.PointSoft=v;prefs.Dirty=true;Controls.Log($"Point softness requested={v}%");},"%",0,100),
                new Parameter("Capture specular",()=>new Reading(CaptureCount>0,c.Ground && c.Percent>0,prefs.Capture,""),
                    v=>{prefs.Capture=v;prefs.Dirty=true;Controls.Log($"Floor capture specular requested={v}%");},"%",0,100)
            };
            foreach(int index in new[]{1,7,8,10})Parameters[index].Relative(false);
            foreach(int index in new[]{6,9})Parameters[index].Relative(true);
            Parameters[1].ResetOne=()=>Floor(c.Ground,Parameters[1].Native());
        }
        Reading Gate(bool reflection)
        {
            bool allow = reflection ? c.Ssr : c.Spec, effective = reflection ? c.SsrEffective : c.SpecEffective;
            return new Reading(c.Custom && (!allow || (c.Sampled && effective)), c.Sampled, allow ? 1 : 0,
                !c.Sampled ? "Reading…" : effective ? "Camera on" : "Camera off");
        }
        void Floor(bool on, int value)
        {
            floorPending = false;
            c.SetGround(on, value);
            prefs.Ground = c.Ground; prefs.Percent = c.Percent; prefs.Dirty = true;
        }
        void Change(bool reflection, bool desired)
        {
            if ((reflection ? c.Ssr : c.Spec) == desired) return;
            c.Toggle(reflection);
            if ((reflection ? c.Ssr : c.Spec) != desired) return;
            if (reflection) { ssrPending = false; prefs.Ssr = desired; }
            else { specPending = false; prefs.Spec = desired; }
            prefs.Dirty = true;
        }
        internal bool HasSsrRow => Gate(true).Supported;
        internal bool Pending => floorPending || specPending || ssrPending;
        internal void Begin()
        {
            floorPending = !prefs.Ground || prefs.Percent != 100;
            specPending = !prefs.Spec; ssrPending = !prefs.Ssr;
        }
        // A toggle invalidates the current camera sample. Wait for another before applying the next.
        internal void ApplyPending()
        {
            if (floorPending && c.Count > 0) { floorPending = false; c.SetGround(prefs.Ground, prefs.Percent); }
            if (!c.Custom || !c.Sampled) return;
            // 0.3.17: an import can also ask for ON again while the camera setting is off.
            if (specPending && (c.SpecEffective || !c.Spec)) { specPending = false; if (c.Spec != prefs.Spec) c.Toggle(false); return; }
            if (ssrPending && (c.SsrEffective || !c.Ssr)) { ssrPending = false; if (c.Ssr != prefs.Ssr) c.Toggle(true); }
        }
        public void RestoreDefaults()
        {
            Controls.Log("Restore button / Reflections");
            floorPending = specPending = ssrPending = false;
            c.Reset(); prefs.Defaults(); Highlights.Reset();
        }
    }
}

