using Astra.ReflectionTest;

namespace Astra.ControlCenter
{
    // One channel per punctual light type. Always measure the unmodified camera list.
    internal sealed class Intensity
    {
        readonly int type;
        readonly Preferences prefs;
        readonly Controls controls;
        readonly Softness pass;
        int count, last=-1, percent;
        float original, applied;
        bool active;
        internal Intensity(int type, Preferences prefs, Controls controls, Softness pass)
        {
            this.type=type; this.prefs=prefs; this.controls=controls; this.pass=pass;
        }
        string Name=>type==1?"Point":"Spot";
        int Value=>type==1?prefs.PointPower:prefs.SpotPower;
        bool Allowed=>pass.Ready && controls.Sampled && controls.SpecEffective && prefs.Spec && (type==1 || prefs.Spot);
        internal int Count=>count;
        internal Parameter Slider(string title)=>new Parameter(title,
            ()=>new Reading(Allowed && count>0,true,Value,""),v=>{
                if(type==1)prefs.PointPower=v;else prefs.SpotPower=v;
                prefs.Dirty=true;
                Controls.Log($"{Name} specular requested={v}%");
            },"%",0,100);

        internal bool Begin()
        {
            count=0;
            active=Allowed;
            percent=active?Value:100;
            return percent<100;
        }
        internal bool Visit(in SpotRecord row, SpotRecord[] copy,int index)
        {
            float d=row.specularDimmer;
            if(row.lightType!=type || !(d>0 && d<=float.MaxValue))return false;
            float result=percent==100?d:d*(percent/100f);
            if(count++==0){original=d; applied=result;}
            if(percent==100)return false;
            copy[index].specularDimmer=result;
            return true;
        }
        internal void Report()
        {
            if(!active || count==0){last=-1;return;}
            if(last==percent)return;
            last=percent;
            Controls.Log($"{Name} specular requested={percent}% eligible={count} specularDimmer original={original:G6} appliedCPU={applied:G6} queued={percent<100} camera=player");
        }
    }
}
