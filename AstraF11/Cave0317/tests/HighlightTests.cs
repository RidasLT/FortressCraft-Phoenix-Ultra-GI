using System;
using System.IO;
using Astra.ControlCenter;
using Astra.ReflectionTest;
using UnityEngine;
using UnityEngine.Rendering.HighDefinition;

class HighlightTests
{
    static int count;
    static void Check(bool ok, string name)
    {
        if (!ok) throw new Exception(name);
        Console.WriteLine("OK " + name); count++;
    }
    static void Main()
    {
        string path = Path.Combine(Directory.GetCurrentDirectory(), "tests", "test-" + Guid.NewGuid().ToString("N"));
        string old = path + ".old";
        File.WriteAllText(old, "1|1|78|1|1");
        Preferences Load() => new Preferences(path, Console.WriteLine, old);
        var prefs = Load();
        Check(prefs.Spot && !prefs.Filter && prefs.Percent == 78 && !File.Exists(path), "read legacy without writing");
        var c = new Controls();
        var module = new Reflections(c, prefs);
        var h = module.Highlights;
        var spot = module.Parameters[4]; var filter = module.Parameters[5];
        var cam = new HDAdditionalCameraData();
        c.Sync(cam); h.Sync(0);
        Check(!spot.Read().Supported && !filter.Read().Supported, "no unsupported rows");
        spot.Set(0); filter.Set(1); Check(!h.Active, "ignore absent targets");
        var normal = new PlanarReflectionProbe();
        var already = new PlanarReflectionProbe();
        already.settingsRaw.roughReflections = true;
        var baked = new PlanarReflectionProbe { mode = ProbeSettings.Mode.Baked };
        UnityBaseManager.instance.mRP = baked;
        UnityBaseManager.instance.IntroFloorProbe = already;
        c.Sync(cam); h.Sync(1);
        Check(!filter.Read().Supported, "hide filter if baked or already filtered");
        RoomController.mRoomControllers.Add(new RoomController(normal));
        c.Sync(cam); h.Sync(2); Check(filter.Read().Supported, "real time floor available");
        filter.Set(1);
        Check(normal.settings.roughReflections && normal.requests == 1 && !baked.settings.roughReflections && already.requests == 0, "target only eligible floor");
        Check(normal.multiplier == 2 && normal.weight == .75f && c.Percent == 100, "preserve probe intensity and weight");
        filter.Set(0);
        Check(!normal.settings.roughReflections && already.settings.roughReflections && filter.Read().Supported, "restore and retain native filters");
        filter.Set(1); normal.isActiveAndEnabled = false; c.Sync(cam); h.Sync(3);
        Check(!normal.settings.roughReflections && !filter.Read().Supported, "inactive probe restored");
        normal.isActiveAndEnabled = true; c.Sync(cam); h.Sync(4);
        Check(normal.settings.roughReflections, "reacquire active probe");
        normal.settingsRaw.roughReflections = false; h.Sync(5); h.Sync(6);
        Check(!normal.settings.roughReflections && !prefs.Filter, "honor native write");
        var beam = new Light();
        var point = new Light { type = LightType.Point };
        var directional = new Light { type = LightType.Directional };
        var off = new Light(); off.data.affectSpecular = false;
        var inactive = new Light { isActiveAndEnabled = false };
        var staticLight = new Light(); staticLight.bakingOutput.lightmapBakeType = LightmapBakeType.Baked;
        var noData = new Light { data = null };
        var dimmed = new Light(); dimmed.data.lightDimmer = 0;
        UnityEngine.Object.lights = new[] { beam, point, directional, off, inactive, staticLight, noData, dimmed };
        h.Sync(7); Check(spot.Read().Supported, "eligible spot");
        spot.Set(0); h.Begin();
        Check(!beam.data.affectSpecular && beam.intensity == 4 && beam.data.lightDimmer == 1, "suppress only spot specular");
        Check(point.data.affectSpecular && directional.data.affectSpecular && inactive.data.affectSpecular &&
            staticLight.data.affectSpecular && dimmed.data.affectSpecular && !off.data.affectSpecular, "exclude unrelated lights");
        h.Begin(); h.End(); Check(!beam.data.affectSpecular, "nested context"); h.End();
        Check(beam.data.affectSpecular && !off.data.affectSpecular, "restore original flags");
        beam.type = LightType.Point; h.Begin(); Check(beam.data.affectSpecular, "recycled as point before render"); h.End();
        beam.type = LightType.Spot; h.Begin(); h.Finish(); Check(beam.data.affectSpecular, "missed end safety");
        filter.Set(1); prefs.Flush();
        var saved = Load();
        Check(!saved.Spot && saved.Filter && saved.Percent == 78 && File.ReadAllText(old) == "1|1|78|1|1", "independent persistence and intact legacy");
        h.Begin(); module.RestoreDefaults();
        Check(beam.data.affectSpecular && !normal.settings.roughReflections && already.settings.roughReflections, "restore defaults in flight");
        saved = Load(); Check(!saved.Filter && saved.Spot && saved.Percent == 100, "persist reset");
        spot.Set(0); filter.Set(1); h.Begin(); h.Release(); h.Release(); c.Release();
        Check(beam.data.affectSpecular && !normal.settings.roughReflections && already.settings.roughReflections, "idempotent release");
        File.WriteAllText(path, "2|0|42|0|0|0|X");
        saved = Load(); Check(saved.Failed && saved.Spot && !saved.Filter && saved.Ground && saved.Percent == 100, "reject corrupt extended file atomically");
        File.Delete(old); File.Delete(path);
        Console.WriteLine("PASS assertions=" + count);
    }
}
