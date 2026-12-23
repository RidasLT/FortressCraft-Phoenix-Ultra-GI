using System;
using System.Collections.Generic;

namespace Astra.ControlCenter
{
    // 0.3.16, engine-free. Keeps the adapted exposure when HDRP loses or replaces its exposure history.
    //  - HDRP reset: camera clear mode (the game changes it at every room border), TAA upsampling or history formats.
    //    HDRP then drops the adaptation and jumps to the new target in one frame.
    //  - Lost history: seen live once (2026-12-23, frame 22494): exposure 0 EV without an HDRP reset, then 5 s of darkness.
    // Answer to both: for one frame the exposure is set to its last good value. Adaptation continues from there.
    internal sealed class EyeGuard
    {
        internal const float Fresh=.5f,Margin=.25f,Window=2;
        internal const int Budget=3;
        readonly Action<string> log;
        readonly Queue<(int frame,double clock,double now)> asked=new Queue<(int,double,double)>();
        readonly Queue<double> holds=new Queue<double>();
        double clock,goodClock,goodNow;
        float good,trend,toDark,toLight,low,high,jumped;
        bool known,jump,tired;
        int last=-1,ignore=-1,lines;
        internal EyeGuard(Action<string> log){this.log=log;}
        internal void Clear(){known=jump=false;ignore=last;}

        // Once per camera frame, before HDRP records it. Returns the EV100 to write in this frame, or null to adapt.
        internal float? Frame(int frame,double now,float dt,bool reset,float speedDark,float speedLight,float lowest,float highest)
        {
            toDark=speedDark;toLight=speedLight;low=lowest;high=highest;
            bool gap=last>=0 && frame-last>1;
            last=frame;
            // The readback asked in this frame shows the exposure after all previous frames.
            asked.Enqueue((frame,clock,now));
            while(asked.Count>32)asked.Dequeue();
            clock+=Math.Max(0,dt);
            string cause=reset?"HDRP history reset":jump?"lost exposure history":gap?"frame without automatic exposure":null;
            jump=false;
            if(cause==null)return null;
            ignore=frame;
            while(holds.Count>0 && now-holds.Peek()>Window)holds.Dequeue();
            if(!known || now-goodNow>Fresh || holds.Count>=Budget)
            {
                // Loading, a long break or a fault that repeats: leave the frame to HDRP.
                if(holds.Count>=Budget && !tired){tired=true;Write($"{cause} repeats, left to HDRP frame={frame}");}
                known=false;return null;
            }
            tired=false;holds.Enqueue(now);
            // The reading is a few frames old. Without a fault in between, carry its trend on to this frame.
            if(reset)good=(float)Math.Max(low,Math.Min(high,good+trend*(clock-goodClock)));
            trend=0;
            Write(FormattableString.Invariant($"{cause} frame={frame} held={good:0.##} EV")+
                (cause[0]=='l'?FormattableString.Invariant($" instead of {jumped:0.##} EV"):""));
            goodClock=clock;goodNow=now;
            return good;
        }
        // Result of the readback asked in the given frame. Arrives two or three frames later.
        internal void Observe(int frame,float ev)
        {
            (int frame,double clock,double now) at=default;bool found=false;
            while(asked.Count>0 && asked.Peek().frame<=frame){at=asked.Dequeue();found=at.frame==frame;}
            if(!found || frame<=ignore || jump || float.IsNaN(ev) || float.IsInfinity(ev))return;
            if(known && at.now-goodNow<=Fresh)
            {
                // Farthest values the adaptation can reach in this time. A brighter scene may also pull it to its floor.
                double t=Math.Max(0,at.clock-goodClock);
                double up=Math.Max(good+Math.Max(0,high-good)*(1-Math.Pow(2,-t*toLight)),high-EyeModel.Lag);
                double down=good-Math.Max(0,good-low)*(1-Math.Pow(2,-t*toDark));
                if(ev>up+Margin || ev<down-Margin){jump=true;jumped=ev;return;}
                trend=t>0?(float)((ev-good)/t):0;
            }
            else trend=0;
            known=true;good=ev;goodClock=at.clock;goodNow=at.now;
        }
        void Write(string s){if(lines++<40)log("eye adaptation "+s);}
    }
}
