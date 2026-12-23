using System;
using System.IO;
using Astra.ControlCenter;
using Astra.ReflectionTest;
using UnityEngine;
class SpotPageMatrix {
    static void Require(bool ok,string label){if(!ok)throw new Exception(label);}
    static void Main(){
        string file=Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString());
        try {
            var p=new Preferences(file,Console.WriteLine){PointPower=47,PointSoft=28,Capture=73};
            var c=new Controls{Sampled=true,SpecEffective=true};
            var s=new Reflections(c,p);
            var beam=new Light();
            UnityEngine.Object.lights=new[]{beam};
            s.Highlights.Sync(1);
            var page=s.Pages(null)[1];
            var a=page.Parameters;
            Require(page.Title=="Spot Lights" && a.Count==3 && a[0]==s.Parameters[4] && a[1]==s.Parameters[8] && a[2]==s.Parameters[6],"mapping");
            s.Softness.Ready=true;s.Softness.Count=1;
            var r=new SpotRecord{lightType=2,specularDimmer=.001f,radiusSquared=.025f*.025f,minRoughness=Softness.FloorForRadius(.025f)};
            s.Spots.Begin();s.Spots.Visit(r,new[]{r},0);
            foreach(int power in new[]{100,50,0,59})
            foreach(int soft in new[]{0,50,100}){
                a[1].Set(power); a[2].Set(soft);
                var copy=new[]{r};s.Spots.Begin();s.Spots.Visit(r,copy,0);
                Require(Math.Abs(copy[0].specularDimmer-.001f*power/100)<1e-9 && s.Softness.Requested==soft,"independent sliders");
                a[0].Set(0);s.Highlights.Begin();
                Require(!beam.data.affectSpecular && s.Softness.Requested==0,"off");
                s.Highlights.End();a[0].Set(1);
                Require(beam.data.affectSpecular && p.SpotPower==power && p.Softness==soft,"on");
            }
            p.Flush();var saved=new Preferences(file,Console.WriteLine);
            Require(saved.Spot && saved.SpotPower==59 && saved.Softness==100,"persistent");
            a[1].ResetOne();Require(p.SpotPower==100 && p.Softness==100,"power reset");
            a[1].Set(38);a[2].ResetOne();
            Require(p.Softness==0 && p.SpotPower==38 && p.PointPower==47 && p.PointSoft==28 && p.Capture==73,"soft reset and isolation");
            Console.WriteLine("PASS 12 Spot Lights page combinations, toggle round trips, persistence and independent resets");
        }finally{File.Delete(file);}
    }
}
