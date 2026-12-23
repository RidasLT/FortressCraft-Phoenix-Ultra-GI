using System;
using System.IO;
using System.Runtime.InteropServices;
using Astra.ReflectionTest;
using Astra.ControlCenter;
class SpotIntegrationTests
{
    static void Main()
    {
        var path=Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString());
        var p=new Preferences(path,Console.WriteLine);
        var c=new Controls{Sampled=true,SpecEffective=true};
        var s=new Reflections(c,p);
        var state=s.Softness;
        int cases=0;
        foreach(bool ready in new[]{false,true})
        foreach(bool on in new[]{false,true})
        foreach(bool camera in new[]{false,true})
        foreach(int power in new[]{0,50,100})
        foreach(int soft in new[]{0,37,100})
        foreach(float d in new[]{0f,.001f,1f})
        foreach(int type in new[]{1,2,3})
        {
            p.Spot=on;p.SpotPower=power;p.Softness=soft;c.SpecEffective=camera;
            state.Ready=ready;state.Count=0;
            int sample=-1;
            var view=new SpotRecord[1];
            new Random(35).NextBytes(MemoryMarshal.AsBytes(view.AsSpan()));
            ref var row=ref view[0];
            row.lightType=type;row.specularDimmer=d;row.radiusSquared=.025f*.025f;
            row.minRoughness=Softness.FloorForRadius(.025f);
            var expected=(SpotRecord[])view.Clone();
            bool active=ready && camera && type==2 && d>0;
            if(active){
                expected[0].specularDimmer=on?d*(power/100f):0;
                if(on)expected[0].minRoughness=Softness.Adjust(row,soft);
            }
            bool scale=s.Spots.Begin(), suppress=SpotIntegration.Suppress(s);
            int request=state.Requested;
            bool apply=ready && request>0;
            var copy=(scale || suppress || apply)?(SpotRecord[])view.Clone():null;
            bool changed=SpotIntegration.Visit(row,copy,0,state,s.Spots,suppress,apply,request,ref sample);
            bool upload=changed || (sample>=0 && apply);
            if(upload!=(active && (!on || power<100 || soft>0)) ||
                !MemoryMarshal.AsBytes((upload?copy:view).AsSpan()).SequenceEqual(MemoryMarshal.AsBytes(expected.AsSpan())))
                throw new Exception($"row mismatch {ready} {on} {camera} {power} {soft} {d} {type}");
            cases++;
        }
        Console.WriteLine($"PASS {cases} production SpotIntegration cases including residual OFF and byte isolation");
    }
}
