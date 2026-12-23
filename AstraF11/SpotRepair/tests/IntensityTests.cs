using System;
using System.IO;
using System.Runtime.InteropServices;
using Astra.ControlCenter;
using Astra.ReflectionTest;
class IntensityTests
{
    static void Assert(bool ok){if(!ok)throw new Exception("Intensity assertion");}
    static void Main()
    {
        var path=Path.Combine(Environment.CurrentDirectory,"tests",Guid.NewGuid().ToString());
        File.WriteAllText(path,"3|1|74|1|1|1|0|96");
        try {
            Preferences Load()=>new Preferences(path,Console.WriteLine);
            var p=Load();
            var c=new Controls{Sampled=true,SpecEffective=true};
            var s=new Reflections(c,p);
            var point=s.Parameters[7];var spot=s.Parameters[8];
            Assert(!point.Read().Supported && !spot.Read().Supported && p.PointPower==100 && p.SpotPower==100);
            s.Softness.Ready=true;
            var raw=new SpotRecord[8];
            var bytes=MemoryMarshal.AsBytes(raw.AsSpan());
            new Random(77).NextBytes(bytes);
            for(int i=0;i<8;i++){raw[i].lightType=i;raw[i].specularDimmer=.75f;}
            raw[2].radiusSquared=.025f*.025f;
            raw[2].minRoughness=Softness.FloorForRadius(.025f);
            void Frame(int a,int b)
            {
                var copy=(SpotRecord[])raw.Clone();
                Assert(s.Points.Begin()==(a<100));
                Assert(s.Spots.Begin()==(b<100));
                for(int i=0;i<8;i++){
                    Assert(s.Points.Visit(raw[i],copy,i)==(i==1 && a<100));
                    Assert(s.Spots.Visit(raw[i],copy,i)==(i==2 && b<100));
                    Assert(copy[i].specularDimmer==.75f*((i==1?a:i==2?b:100)/100f));
                    copy[i].specularDimmer=.75f;
                }
                Assert(MemoryMarshal.AsBytes(raw.AsSpan()).SequenceEqual(MemoryMarshal.AsBytes(copy.AsSpan())));
                Assert(s.Softness.Requested==(p.Spot && p.Spec?96:0));
            }
            Frame(100,100);
            for(int i=0;i<=100;i++){point.Set(i);spot.Set(100-i);Frame(i,100-i);}
            point.Set(0);spot.Set(50);p.Flush();
            var loaded=Load();
            Assert(loaded.PointPower==0 && loaded.SpotPower==50 && loaded.Percent==74 && loaded.Softness==96);
            p.Spot=false;Frame(0,100);Assert(!spot.Read().Supported && point.Read().Supported);
            p.Spec=false;Frame(100,100);Assert(!point.Read().Supported);
            p.Spec=p.Spot=true;
            s.Points.Begin();
            foreach(float v in new[]{0,-1,float.NaN,float.PositiveInfinity}){
                var r=raw[1];r.specularDimmer=v;Assert(!s.Points.Visit(r,null,0));
            }
            Assert(!point.Read().Supported);
            s.RestoreDefaults();Assert(Load().PointPower==100 && Load().SpotPower==100);
            File.WriteAllText(path,"4|0|1|1|1|1|1|90|0|101");
            var bad=Load();Assert(bad.Failed && bad.PointPower==100 && bad.Softness==0);
            Console.WriteLine("PASS 101 levels, all 8 types, byte isolation, gating, v3/v4 and defaults");
        } finally {File.Delete(path);}
    }
}
