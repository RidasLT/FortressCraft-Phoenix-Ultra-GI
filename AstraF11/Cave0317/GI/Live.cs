using UnityEngine;

namespace PhoenixUltraGI
{
    // 0.3.14: read-only view of the existing GI counters for Live Tuning.
    public sealed partial class NativeObserver
    {
        internal static bool LocalWorld => Allowed(WorldScript.instance);
        internal string LiveReading()
        {
            statsSoon = true; // measure the next GI frame, so that a picture has fresh numbers
            return SettingsRecord(Time.realtimeSinceStartupAsDouble);
        }
    }
}
