using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using Astra.ReflectionTest;
using Astra.ControlCenter;
class AdvancedTests
{
    static void Check(bool b){if(!b)throw new Exception("advanced assertion");}
    static void Main()
    {
        var path=Path.Combine(Environment.CurrentDirectory,"tests",Guid.NewGuid().ToString());
        try
        {
            File.WriteAllText(path,"4|1|87|1|1|1|0|75|35|89");
            Preferences Load()=>new Preferences(path,Console.WriteLine);
            var prefs=Load();
            var c=new Controls{Sampled=true,SpecEffective=true};
            var s=new Reflections(c,prefs);
            var pages=s.Pages(null);
            Check(pages.Length==5 && pages[4].Parameters.All(x=>x.Diagnostic && !x.Read().Enabled));
            Check(pages.Take(4).SelectMany(x=>x.Parameters).Distinct().Count()==11);
            var soft=s.Parameters[9];var capture=s.Parameters[10];
            Check(!soft.Read().Supported && !capture.Read().Supported);
            s.Softness.Ready=true;s.PointCount=1;s.CaptureCount=4;
            Check(soft.Read().Value==0 && capture.Read().Value==100);
            foreach(var slider in s.Parameters.Where(x=>!x.IsSwitch))
                Check(slider.Native!=null && slider.ResetOne!=null);
            soft.Set(52);capture.Set(0);
            Check(soft.Native()==0 && capture.Native()==100 && s.Parameters[1].Native()==100);
            soft.ResetOne();Check(prefs.PointSoft==0 && prefs.Capture==0 && prefs.Softness==75);
            soft.Set(52);prefs.Flush();
            var saved=Load();
            Check(saved.PointSoft==52 && saved.Capture==0 && saved.Softness==75 && saved.PointPower==35 && saved.SpotPower==89 && saved.Percent==87);
            var rows=new SpotRecord[1];var bytes=MemoryMarshal.AsBytes(rows.AsSpan());
            new Random(78).NextBytes(bytes);
            ref var r=ref rows[0];
            r.radiusSquared=.025f*.025f;r.minRoughness=Softness.FloorForRadius(.025f);
            for(int type=0;type<8;type++)
            {
                r.lightType=type;r.specularDimmer=.625f;
                var original=bytes.ToArray();
                float previous=r.minRoughness;
                for(int i=0;i<=100;i++)
                {
                    Check(Reflections.PointFloor(r,i,out float value)==(type==1));
                    Check(value>=previous && value<=Softness.MaxFloor);previous=value;
                    Check(Reflections.ScaleCapture(ref r,i)==(type==1 || type==2));
                    Check(r.specularDimmer==.625f*((type==1 || type==2)?i/100f:1));
                    r.specularDimmer=.625f;
                    Check(bytes.SequenceEqual(original));
                }
            }
            r.lightType=1;r.specularDimmer=float.NaN;
            Check(!Reflections.ScaleCapture(ref r,0) && !Reflections.PointFloor(r,100,out _));
            pages[2].RestoreDefaults();Check(Load().PointSoft==0 && Load().Capture==100);
            File.WriteAllText(path,"5|1|87|1|1|1|0|75|35|89|50|101");
            var invalid=Load();Check(invalid.Failed && invalid.PointSoft==0 && invalid.PointPower==100);
            Console.WriteLine("PASS pages, 8 types x 101 levels, byte isolation, v4/v5 and reset");
        } finally {File.Delete(path);}
    }
}
