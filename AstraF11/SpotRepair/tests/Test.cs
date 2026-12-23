// Test doubles only. No Unity DLL is loaded.
using System;
using System.Collections.Generic;
using Astra.ReflectionTest;
using UnityEngine.Rendering.HighDefinition;
using F = UnityEngine.Rendering.HighDefinition.FrameSettingsField;
namespace UnityEngine
{
    public enum LightType { Spot, Point, Directional }
    public enum LightmapBakeType { Realtime, Baked }
    public enum FindObjectsSortMode { None }
    public static class Object
    {
        public static Light[] lights = Array.Empty<Light>();
        public static T[] FindObjectsByType<T>(FindObjectsSortMode mode) => (T[])(object)lights;
    }
    public partial class Light : Obj
    {
        public class Output { public LightmapBakeType lightmapBakeType = LightmapBakeType.Realtime; }
        public Output bakingOutput = new Output();
        public bool isActiveAndEnabled = true;
        public LightType type = LightType.Spot;
        public float intensity = 4;
        public HDAdditionalLightData data = new HDAdditionalLightData();
        public bool TryGetComponent(out HDAdditionalLightData item) { item = data; return item != null; }
    }
    public class Camera { public object gameObject = new object(); public int GetInstanceID() => 1; }
    public static partial class Mathf { public static int Clamp(int a, int b, int c) => Math.Clamp(a, b, c); }
    public static class Debug { public static void Log(string s) => Console.WriteLine(s); }
}
namespace UnityEngine.Rendering.HighDefinition
{
    public class Obj { public static implicit operator bool(Obj o) => o != null; }
    public class Bloom
    {
        public bool IsActive() => false;
        public Bloom intensity => this;
        public Bloom threshold => this;
        public float value = 0;
    }
    public class HDAdditionalLightData : Obj
    {
        public bool isActiveAndEnabled = true, affectSpecular = true;
        public float shapeRadius=.025f, softnessScale=1; public float lightDimmer = 1;
    }
    public struct ProbeSettings
    {
        public enum Mode { Realtime, Baked }
        public bool roughReflections;
    }
    public class PlanarReflectionProbe : Obj
    {
        public bool isActiveAndEnabled = true;
        public string name = "test";
        public int GetInstanceID() => 2;
        public float weight = .75f, multiplier = 2;
        public ProbeSettings.Mode mode = ProbeSettings.Mode.Realtime;
        public ProbeSettings settingsRaw;
        public ProbeSettings settings => settingsRaw;
        public int requests;
        public void RequestRenderNextUpdate() => requests++;
    }
    public enum FrameSettingsField { SSR, DirectSpecularLighting, Bloom, Postprocess }
    public class Settings
    {
        public bool[] mask = new bool[3];
        public bool IsEnabled(F f) => (int)f < mask.Length && mask[(int)f];
        public void SetEnabled(F f, bool v) => mask[(int)f] = v;
    }
    public class HDAdditionalCameraData : Obj
    {
        public object gameObject;
        public bool customRenderingSettings = true;
        public Settings renderingPathCustomFrameSettings = new Settings(), renderingPathCustomFrameSettingsOverrideMask = new Settings();
    }
    public class ScreenSpaceReflection { public bool active = true, value = true; public ScreenSpaceReflection enabled => this; }
    public class HDCamera
    {
        public static HDCamera current = new HDCamera();
        public static HDCamera GetOrCreate(UnityEngine.Camera c) => current;
        public UnityEngine.Camera camera=new UnityEngine.Camera();
        public HDCamera volumeStack => this;
        public Settings frameSettings = new Settings();
        public T GetComponent<T>() => Activator.CreateInstance<T>();
    }
}
public class UnityBaseManager
{
    public static UnityBaseManager instance = new UnityBaseManager();
    public PlanarReflectionProbe mRP, IntroFloorProbe;
}
public class RoomController
{
    public static List<RoomController> mRoomControllers = new List<RoomController>();
    readonly PlanarReflectionProbe mRP;
    public RoomController(PlanarReflectionProbe p) { mRP = p; }
}
class Test
{
    static int n;
    static void Check(bool ok) { if (!ok) throw new Exception("Failed " + (n + 1)); n++; }
    static void Main()
    {
        var c = new Controls();
        var cam = new UnityEngine.Camera();
        var d = new HDAdditionalCameraData { gameObject = cam.gameObject };
        var b = UnityBaseManager.instance;
        c.Sync(d); Check(c.Count == 0);
        var p = b.mRP = b.IntroFloorProbe = new PlanarReflectionProbe();
        c.Sync(d); Check(c.Count == 1);
        c.SetGround(true, 50); Check(p.multiplier == 1);
        c.SetGround(true, 25); Check(p.multiplier == .5f);
        c.SetGround(false, 25); Check(p.weight == 0 && p.multiplier == .5f);
        var room = new PlanarReflectionProbe { multiplier = 4 };
        RoomController.mRoomControllers.Add(new RoomController(room));
        c.Sync(d); Check(room.weight == 0 && room.multiplier == 1 && c.Count == 2);
        room.isActiveAndEnabled = false; c.Sync(d);
        Check(room.weight == .75f && room.multiplier == 4 && c.Count == 1);
        c.SetGround(true, -1); Check(p.weight == .75f && p.multiplier == 0);
        c.SetGround(true, 101); Check(p.multiplier == 2);
        c.SetGround(false, 50); p.multiplier = 3; c.Sync(d);
        Check(p.multiplier == 3 && p.weight == .75f && c.Percent == 100);
        var mask = d.renderingPathCustomFrameSettingsOverrideMask.mask;
        mask[2] = true; mask[1] = true;
        var bits = d.renderingPathCustomFrameSettings.mask;
        bits[1] = true;
        c.Sample(cam); c.Toggle(true); Check(!mask[0]);
        HDCamera.current.frameSettings.mask = new[] { true, true };
        c.Sample(cam); c.Toggle(true); Check(mask[0] && !bits[0] && bits[1]);
        c.Sample(cam); c.Toggle(false); Check(!bits[1] && mask[1]);
        c.Sample(cam); c.Toggle(true); Check(!mask[0] && !bits[0] && !bits[1]);
        c.SetGround(false, 0); c.Release(); c.Release();
        Check(bits[1] && mask[1] && mask[2] && p.weight == .75f && p.multiplier == 3);
        d.customRenderingSettings = false; c.Sync(d); c.Sample(cam); c.Toggle(true);
        Check(!mask[0]);
        c.SetGround(false, 10); c.Sync(new HDAdditionalCameraData());
        Check(p.multiplier == 3 && p.weight == .75f);
        Console.WriteLine("PASS assertions=" + n);
    }
}
