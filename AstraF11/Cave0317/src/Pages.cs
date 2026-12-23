using System;
using System.Collections.Generic;

namespace Astra.ControlCenter
{
    internal sealed partial class Reflections
    {
        internal int PointCount, CaptureCount;
        internal string CaptureStatus="No paired pass";
        internal Parameter Development=null; // 0.3.14: Live Tuning switch, set by the host
        internal Preferences Settings=>prefs;
        internal Astra.ReflectionTest.Controls Targets=>c;
        internal static bool PointFloor(in SpotRecord row,int value,out float result)
        {
            result=row.minRoughness;
            if(row.lightType!=1)return false;
            // Reuse the native punctual light radius check on a local value only.
            var equivalent=row;
            equivalent.lightType=2;
            if(!Softness.Eligible(equivalent))return false;
            result=Softness.Adjust(equivalent,value);
            return true;
        }
        internal static bool ScaleCapture(ref SpotRecord row,int percent)
        {
            if((row.lightType!=1 && row.lightType!=2) || !(row.specularDimmer>0 && row.specularDimmer<=float.MaxValue))return false;
            row.specularDimmer*=Math.Max(0,Math.Min(100,percent))/100f;
            return true;
        }
        internal sealed class Page:ISection
        {
            internal readonly Reflections Owner;
            public string Title{get;}
            public string Status=>Owner.Status;
            public IReadOnlyList<Parameter> Parameters{get;}
            internal Page(Reflections owner,string title,params Parameter[] parameters)
            {Owner=owner;Title=title;Parameters=parameters;}
            public void RestoreDefaults()=>Owner.RestoreDefaults();
        }
        static Parameter Info(string name,Func<string> read)=>new Parameter(name,
            ()=>new Reading(true,false,0,read()),_=>{}){Diagnostic=true};
        internal ISection[] Pages(ISection extra)
        {
            var p=Parameters;
            var pages=new List<ISection>{
                new Page(this,"Reflections",p[0],p[1],p[3],p[5],p[10]),
                new Page(this,"Spot Lights",p[4],p[8],p[6]),
                new Page(this,"Point Lights",p[7],p[9]),
                new Page(this,"Surface Lighting",p[2])
            };
            if(extra!=null)pages.Add(extra);
            // 0.3.12: the GI view selector (development only) heads the Diagnostics category.
            var diagnostics=new List<Parameter>();
            if(Development!=null)diagnostics.Add(Development);
            if(extra is IDiagnosticRows rows && rows.DiagnosticRows!=null)diagnostics.AddRange(rows.DiagnosticRows);
            diagnostics.AddRange(new[]{
                Info("Player light pass",()=>Softness.Ready?"Paired":"Inactive"),
                Info("Point / spot specular",()=>Softness.Ready?$"{Points.Count} / {Spots.Count}":"Unavailable"),
                Info("Point / spot softness",()=>Softness.Ready?$"{PointCount} / {Softness.Count}":"Unavailable"),
                Info("Floor probes",()=>c.Count.ToString()),
                Info("Floor capture",()=>CaptureStatus),
                Info("SSR",()=>!c.Sampled?"Waiting":c.SsrEffective?"Active":"Inactive")});
            pages.Add(new Page(this,"Diagnostics",diagnostics.ToArray()));
            return pages.ToArray();
        }
    }
}
