using System;
using System.Collections.Generic;

namespace Astra.ControlCenter
{
    // 0.3.17: the reflection and light settings as shareable items. Same stored values as the menu rows.
    internal sealed partial class Reflections
    {
        internal IEnumerable<ShareItem> ShareItems()
        {
            ShareItem Item(string key,int max,Func<int> get,Action<int> set)=>new ShareItem{Key="Reflections/"+key,Label=key,Max=max,Scope=ShareScope.All,
                Get=()=>get(),Set=v=>{set(v.Value);prefs.Dirty=true;},Show=v=>max==1?v==1?"ON":"OFF":v+"%"};
            void Ground(bool on,int percent)
            {
                floorPending=false;prefs.Ground=on;prefs.Percent=percent;
                c.SetGround(on,percent);
            }
            yield return Item("Ground reflections",1,()=>prefs.Ground?1:0,v=>Ground(v==1,prefs.Percent));
            yield return Item("Floor intensity",100,()=>prefs.Percent,v=>Ground(prefs.Ground,v));
            // Camera settings need a sample between two changes, so ApplyPending carries them out.
            yield return Item("Direct specular",1,()=>prefs.Spec?1:0,v=>{prefs.Spec=v==1;specPending=c.Spec!=prefs.Spec;});
            yield return Item("Screen space reflections",1,()=>prefs.Ssr?1:0,v=>{prefs.Ssr=v==1;ssrPending=c.Ssr!=prefs.Ssr;});
            yield return Item("Spotlight specular",1,()=>prefs.Spot?1:0,Highlights.SetSpot);
            yield return Item("Floor roughness filter",1,()=>prefs.Filter?1:0,Highlights.SetFilter);
            yield return Item("Spot highlight softness",100,()=>prefs.Softness,v=>prefs.Softness=v);
            yield return Item("Point specular",100,()=>prefs.PointPower,v=>prefs.PointPower=v);
            yield return Item("Spot specular level",100,()=>prefs.SpotPower,v=>prefs.SpotPower=v);
            yield return Item("Point softness",100,()=>prefs.PointSoft,v=>prefs.PointSoft=v);
            yield return Item("Capture specular",100,()=>prefs.Capture,v=>prefs.Capture=v);
        }
    }
}
