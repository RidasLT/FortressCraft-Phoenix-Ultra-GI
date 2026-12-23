using System;
using System.IO;
using System.Runtime.InteropServices;
using Astra.ControlCenter;
using Astra.ReflectionTest;

// Spot Lights regression guard (SpotRepair). Pins the 0.2.2 / 0.2.4 semantics of the three
// Spot Lights controls on the 0.3.2 page layout. SoftnessPass.cs needs Unity and is not compiled
// here: Frame() mirrors its per-row decisions (SoftnessPass.Run, spot and point branches).
class SpotRegressionTests
{
    static int count;
    static void Check(bool ok, string label)
    {
        if (!ok) throw new Exception(label);
        Console.WriteLine("OK " + label); count++;
    }
    // HDRP 17.2 HDGpuLightsBuilder.Jobs.cs:296-298, evaluated in float like the native job.
    static float HdrpFloor(float r)
    {
        float m = Math.Clamp(1.1725f / (1.01f + MathF.Pow(r + 0.1f, 2f)) - 0.15f, 0f, 1f);
        return (1f - m) * (1f - m);
    }
    static SpotRecord[] Frame(Reflections s, SpotRecord[] view, out bool bound)
    {
        var copy = (SpotRecord[])view.Clone();
        s.Softness.Count = 0;
        s.Points.Begin();
        s.Spots.Begin();
        int request = s.Softness.Requested;
        bool apply = s.Softness.Ready && request > 0;
        bool changed = false;
        int sample = -1;
        for (int i = 0; i < view.Length; i++)
        {
            var row = view[i];
            if (row.lightType == 1) changed |= s.Points.Visit(row, copy, i);
            if (row.lightType == 2) changed |= s.Spots.Visit(row, copy, i);
            if (!Softness.Eligible(row)) continue;
            if (sample < 0) sample = i;
            s.Softness.Count++;
            if (apply) copy[i].minRoughness = Softness.Adjust(row, request);
        }
        bound = changed || (sample >= 0 && apply);
        return copy;
    }
    // True when every differing byte is permitted for its record index and field offset.
    static bool Isolated(SpotRecord[] before, SpotRecord[] after, Func<int, int, bool> allowed)
    {
        var a = MemoryMarshal.AsBytes(before.AsSpan());
        var b = MemoryMarshal.AsBytes(after.AsSpan());
        if (a.Length != b.Length) return false;
        for (int j = 0; j < a.Length; j++)
            if (a[j] != b[j] && !allowed(j / SpotRecord.Bytes, j % SpotRecord.Bytes)) return false;
        return true;
    }
    static bool Same(SpotRecord[] x, SpotRecord[] y) => Isolated(x, y, (i, k) => false);
    static bool Roughness(int k) => k >= 152 && k < 156;
    static bool Dimmer(int k) => k >= 200 && k < 204;
    static ISection Find(ISection[] pages, string title)
    {
        foreach (var page in pages) if (page.Title == title) return page;
        return null;
    }

    static void Main()
    {
        string path = Path.Combine(Directory.GetCurrentDirectory(), "tests", "spot-" + Guid.NewGuid().ToString("N"));
        try
        {
            // Live 0.3.0 sample values: native spot minRoughness 0.0000461662, softness ceiling 0.0865305.
            Check(Math.Abs(Softness.MaxFloor - 0.0865305f) < 1e-6f, "softness ceiling equals live 0.3.0 log");
            int accepted = 0;
            for (int i = 0; i < 500; i++)
            {
                float r = i / 1000f;
                var row = new SpotRecord { lightType = 2, specularDimmer = 1, radiusSquared = r * r, minRoughness = HdrpFloor(r) };
                if (Softness.Eligible(row)) accepted++;
            }
            Check(accepted == 500, "HDRP float minRoughness eligible for 500 radii 0-0.499");
            Check(!Softness.Eligible(new SpotRecord { lightType = 2, specularDimmer = 1, radiusSquared = .25f, minRoughness = HdrpFloor(.5f) }),
                "radius 0.5 stays native");

            var prefs = new Preferences(path, Console.WriteLine);
            Check(prefs.Spot && prefs.Spec && prefs.SpotPower == 100 && prefs.Softness == 0 && !prefs.Failed, "native defaults");
            var c = new Controls { Sampled = true, SpecEffective = true };
            var s = new Reflections(c, prefs);
            var page = Find(s.Pages(null), "Spot Lights");
            Check(page != null && page.Parameters.Count == 3, "Spot Lights page present");
            var toggle = page.Parameters[0]; var level = page.Parameters[1]; var soft = page.Parameters[2];
            Check(toggle.Name == "Spotlight specular" && level.Name == "Spot specular level" && soft.Name == "Spotlight highlight softness",
                "page order toggle, level, softness");
            Check(ReferenceEquals(toggle, s.Parameters[4]) && ReferenceEquals(level, s.Parameters[8]) && ReferenceEquals(soft, s.Parameters[6]),
                "page binds the backend parameters");
            Check(toggle.IsSwitch && !level.IsSwitch && !soft.IsSwitch && level.Min == 0 && level.Max == 100 && soft.Min == 0 && soft.Max == 100,
                "control kinds and ranges");
            Check(level.Native() == 100 && soft.Native() == 0 && level.ResetOne != null && soft.ResetOne != null, "native markers 100% and 0%");

            var beam = new UnityEngine.Light();
            UnityEngine.Object.lights = new[] { beam };
            s.Highlights.Sync(0);
            Check(toggle.Read().Supported && toggle.Read().Value == 1, "toggle visible and ON");

            var view = new SpotRecord[8];
            new Random(2026).NextBytes(MemoryMarshal.AsBytes(view.AsSpan()));
            int[] types = { 0, 1, 2, 2, 2, 2, 3, 6 };
            float[] radii = { 0, .025f, .025f, .2f, .6f, .025f, .025f, .025f };
            float[] dimmers = { .75f, .5f, .001f, .25f, .5f, 0f, .5f, .5f };
            for (int i = 0; i < view.Length; i++)
            {
                view[i].lightType = types[i];
                view[i].radiusSquared = radii[i] * radii[i];
                view[i].minRoughness = HdrpFloor(radii[i]);
                view[i].specularDimmer = dimmers[i];
            }
            var pristine = (SpotRecord[])view.Clone();

            var result = Frame(s, view, out bool bound);
            Check(!s.Softness.Ready && Same(view, result) && !bound, "unpaired pass leaves native");
            Check(!level.Read().Supported && !soft.Read().Supported, "unpaired pass hides level and softness");
            soft.Set(80); level.Set(20);
            Check(prefs.Softness == 0 && prefs.SpotPower == 100, "hidden rows ignore requests");

            s.Softness.Ready = true;
            result = Frame(s, view, out bound);
            Check(Same(view, result) && !bound, "defaults bind nothing");
            Check(s.Softness.Count == 2 && s.Spots.Count == 3, "eligible spot rows counted");
            Check(level.Read().Supported && soft.Read().Supported, "level and softness visible");

            soft.Set(100);
            result = Frame(s, view, out bound);
            Check(bound && prefs.Softness == 100, "softness binds copy");
            Check(Math.Abs(result[2].minRoughness - Softness.MaxFloor) < 1e-6f && Math.Abs(result[3].minRoughness - Softness.MaxFloor) < 1e-6f,
                "softness 100% reaches ceiling");
            Check(result[2].minRoughness > view[2].minRoughness * 1000, "live sample broadened");
            Check(Isolated(view, result, (i, k) => (i == 2 || i == 3) && Roughness(k)), "softness writes only spot minRoughness");
            var softOnly = result;

            level.Set(50);
            result = Frame(s, view, out bound);
            Check(bound && result[2].specularDimmer == .001f * .5f && result[3].specularDimmer == .25f * .5f && result[4].specularDimmer == .25f,
                "level scales spot specularDimmer");
            Check(result[5].specularDimmer == 0 && result[1].specularDimmer == .5f && result[6].specularDimmer == .5f, "level skips native OFF, point and projector");
            Check(Math.Abs(result[2].minRoughness - Softness.MaxFloor) < 1e-6f, "level composes with softness");
            Check(Isolated(view, result, (i, k) => ((i == 2 || i == 3) && Roughness(k)) || ((i >= 2 && i <= 4) && Dimmer(k))),
                "level and softness write only their fields");
            var both = result;

            level.ResetOne();
            Check(prefs.SpotPower == 100, "arrow resets level only");
            Check(Same(softOnly, Frame(s, view, out bound)) && prefs.Softness == 100, "softness kept after level reset");
            level.Set(0);
            result = Frame(s, view, out bound);
            Check(result[2].specularDimmer == 0 && result[3].specularDimmer == 0 && result[4].specularDimmer == 0, "level 0% removes spot specular");
            level.Set(50);

            toggle.Set(0);
            Check(!prefs.Spot && prefs.SpotPower == 50 && prefs.Softness == 100, "toggle OFF keeps slider preferences");
            s.Highlights.Begin();
            Check(!beam.data.affectSpecular && beam.data.lightDimmer == 1 && beam.intensity == 4, "toggle OFF suppresses only specular");
            var off = (SpotRecord[])view.Clone();
            for (int i = 2; i <= 5; i++) off[i].specularDimmer = 0;
            Check(Same(off, Frame(s, off, out bound)) && !bound, "OFF frame left native");
            Check(Same(view, Frame(s, view, out bound)) && !bound, "OFF has priority over level and softness");
            Check(s.Softness.Requested == 0 && !level.Read().Supported && !soft.Read().Supported, "OFF hides level and softness");
            s.Highlights.End();
            Check(beam.data.affectSpecular, "context end restores spot specular");

            toggle.Set(1);
            Check(prefs.Spot && Same(both, Frame(s, view, out bound)) && bound, "toggle ON reapplies level and softness");

            prefs.Spec = false;
            Check(Same(view, Frame(s, view, out bound)) && !bound, "direct specular OFF has priority");
            prefs.Spec = true; c.SpecEffective = false;
            Check(Same(view, Frame(s, view, out bound)) && !bound, "camera frame gate has priority");
            c.SpecEffective = true;

            level.Set(100); soft.Set(0);
            prefs.PointPower = 0; prefs.PointSoft = 100;
            result = Frame(s, view, out bound);
            Check(bound && Isolated(view, result, (i, k) => i == 1 && Dimmer(k)), "point controls never touch spot rows");
            Check(!Reflections.PointFloor(view[2], 100, out float unchanged) && unchanged == view[2].minRoughness, "point softness ignores spots");
            prefs.PointPower = 100; prefs.PointSoft = 0;

            level.Set(50); soft.Set(100); toggle.Set(0); prefs.Flush();
            var loaded = new Preferences(path, Console.WriteLine);
            Check(!loaded.Failed && !loaded.Spot && loaded.SpotPower == 50 && loaded.Softness == 100, "spot settings persist");

            s.RestoreDefaults();
            loaded = new Preferences(path, Console.WriteLine);
            Check(prefs.Spot && prefs.SpotPower == 100 && prefs.Softness == 0 && loaded.Spot && loaded.SpotPower == 100 && loaded.Softness == 0,
                "restore defaults returns native spot settings");
            Check(beam.data.affectSpecular && Same(view, Frame(s, view, out bound)) && !bound, "defaults leave native rows");
            Check(Same(pristine, view), "native view never mutated");
            Console.WriteLine("PASS assertions=" + count);
        }
        finally { if (File.Exists(path)) File.Delete(path); }
    }
}
