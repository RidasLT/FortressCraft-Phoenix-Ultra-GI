using System;
using System.IO;
using System.Runtime.InteropServices;
using Astra.ControlCenter;
using Astra.ReflectionTest;

class SoftnessTests
{
    sealed class Future:IHighlightIntensityBackend
    {
        public bool supported;
        public int value=100;
        public Reading ReadPercent(HighlightChannel channel)=>new Reading(supported,supported,value,value+"%");
        public void RequestPercent(HighlightChannel channel,int p)=>value=p;
        public void RestoreDefaults()=>value=100;
    }
    static int count;
    static void Check(bool ok,string label)
    {
        if(!ok)throw new Exception(label);
        Console.WriteLine("OK "+label); count++;
    }
    static SpotRecord Spot(float r)=>new SpotRecord{lightType=2,minRoughness=Softness.FloorForRadius(r),
        radiusSquared=r*r,specularDimmer=1};
    static void Main()
    {
        Check(Marshal.SizeOf<SpotRecord>()==224,"stride");
        Check(Marshal.OffsetOf<SpotRecord>("minRoughness").ToInt32()==152,"roughness offset");
        var bytes=new byte[224];new Random(42).NextBytes(bytes);
        ref var light=ref MemoryMarshal.AsRef<SpotRecord>(bytes.AsSpan());
        light.lightType=2;light.specularDimmer=1;light.radiusSquared=.025f*.025f;
        light.minRoughness=Softness.FloorForRadius(.025f);
        var original=(byte[])bytes.Clone();
        Check(Softness.Adjust(light,0)==light.minRoughness,"zero uses original");
        Check(Softness.Adjust(light,-30)==light.minRoughness,"negative clamped");
        Check(Softness.Adjust(light,500)==Softness.MaxFloor,"cap");
        light.minRoughness=Softness.Adjust(light,60);
        Check(light.minRoughness>Softness.FloorForRadius(.025f),"highlight broadened in model");
        for(int i=0;i<224;i++)
            if((i<152 || i>155) && original[i]!=bytes[i])throw new Exception("unrelated byte "+i);
        Check(true,"220 unrelated bytes preserved including radius and diffuse");
        foreach(float r in new[]{0,.025f,.1f,.25f,.499f})
        {
            var row=Spot(r);float last=row.minRoughness;
            for(int i=0;i<=100;i++)
            {
                float v=Softness.Adjust(row,i);
                if(!float.IsFinite(v)||v<last||v>Softness.MaxFloor)throw new Exception("monotonic");
                last=v;
            }
            Check(true,"101 steps radius="+r);
        }
        var skip=Spot(.025f);
        foreach(int type in new[]{0,1,3,4,5,6,7}){skip.lightType=type;if(Softness.Eligible(skip))throw new Exception("type");}
        Check(true,"no unrelated types");
        skip=Spot(.025f);skip.specularDimmer=0;Check(!Softness.Eligible(skip),"native OFF");
        skip=Spot(.025f);skip.minRoughness=.06f;Check(!Softness.Eligible(skip),"unexpected native data");
        skip=Spot(.025f);skip.radiusSquared=float.NaN;Check(!Softness.Eligible(skip),"nonfinite");
        Check(!Softness.Eligible(Spot(.5f))&&!Softness.Eligible(Spot(1)),"never sharpen large source");
        var path=Path.Combine(Directory.GetCurrentDirectory(),"tests","soft-"+Guid.NewGuid().ToString("N"));
        var legacy=path+".old";
        File.WriteAllText(legacy,"2|1|84|1|1|1|1");
        Preferences Load()=>new Preferences(path,Console.WriteLine,legacy);
        var prefs=Load();
        Check(prefs.Percent==84 && prefs.Softness==0 && prefs.Filter,"v2 migration");
        var c=new Controls{Sampled=true,SpecEffective=true};
        var section=new Reflections(c,prefs);var state=section.Softness;
        var p=section.Parameters[6];p.Set(90);
        Check(!p.Read().Supported && prefs.Softness==0,"unverified path hidden");
        state.Ready=true;Check(!p.Read().Supported,"no visible eligible light");
        state.Count=1;p.Set(63);prefs.Flush();
        Check(state.Requested==63 && Load().Softness==63 && Load().Percent==84,"v3 round trip");
        Check(File.ReadAllText(legacy)=="2|1|84|1|1|1|1","legacy file intact");
        prefs.Spot=false;Check(!p.Read().Supported && state.Requested==0,"spot OFF priority");
        prefs.Spot=true;prefs.Spec=false;Check(state.Requested==0,"direct OFF priority");
        prefs.Spec=true;c.SpecEffective=false;Check(state.Requested==0,"effective frame gate");
        c.SpecEffective=true;Check(state.Requested==63,"restore slider preference");
        state.Clear();Check(!p.Read().Supported,"release hides capability");
        section.RestoreDefaults();Check(Load().Softness==0 && Load().Percent==100,"restore defaults");
        File.WriteAllText(path,"3|0|21|0|0|0|1|101");
        var bad=Load();Check(bad.Failed && bad.Softness==0 && bad.Percent==100,"invalid file rejected atomically");
        File.Delete(path);File.Delete(legacy);
        var future=new Future();var slider=HighlightIntegration.CreateParameter(future,HighlightChannel.SpotlightSpecular);
        slider.Set(15);Check(!slider.Read().Supported && future.value==100,"future backend unsupported");
        future.supported=true;slider.Set(-5);Check(future.value==0,"future provider bounded request");
        Check(section.Parameters.Count==11 && Integration.Additional==null,"no placeholder UI");
        Console.WriteLine("PASS assertions="+count);
    }
}
