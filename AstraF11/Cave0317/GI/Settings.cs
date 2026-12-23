using System;
using C = InferSSD.PhoenixUltraGI.Shaders.PhoenixShaderContract;

namespace PhoenixUltraGI
{
    // 0.6.5 GI settings backend, independent of any UI. The temporary development panel (DevPanel.cs)
    // and the Pause/Break key only request values here; every request is validated (finite, clamped to
    // the contract range, snapped to its step). The renderer reads the validated values once per GI
    // frame in DrawGi and records what it applied, so requested and effective values can be compared.
    // Nothing here is persisted: every process starts from the defaults.
    internal sealed class GiSettings
    {
        internal float Intensity { get; private set; } = C.GiIntensity;
        internal float TraceCells { get; private set; } = C.GiMaxTraceCells;
        internal int View { get; private set; } = C.GiViewNormal;
        internal int Revision { get; private set; }

        // Intensity above the physically based 1.0 is a diagnostic gain, not a quality setting.
        internal bool Diagnostic => Intensity > C.GiIntensity + 1e-4f;
        internal bool IsDefault => Intensity == C.GiIntensity && TraceCells == C.GiMaxTraceCells && View == C.GiViewNormal;

        internal static float Validate(float v, float min, float max, float step, float fallback)
        {
            if (float.IsNaN(v) || float.IsInfinity(v)) return fallback;
            v = Math.Min(max, Math.Max(min, v));
            float snapped = min + (float)Math.Round((v - min) / step) * step;
            return (float)Math.Round(Math.Min(max, Math.Max(min, snapped)), 4);
        }

        internal bool SetIntensity(float v) => Set(Validate(v, C.GiIntensityMin, C.GiIntensityMax, C.GiIntensityStep, C.GiIntensity), TraceCells, View);
        internal bool SetTraceCells(float v) => Set(Intensity, Validate(v, C.GiTraceCellsMin, C.GiTraceCellsMax, C.GiTraceCellsStep, C.GiMaxTraceCells), View);
        internal bool SetView(int v) => Set(Intensity, TraceCells, v < C.GiViewNormal || v > C.GiViewLast ? C.GiViewNormal : v);
        internal bool CycleView(int delta) => SetView(((View + delta) % C.GiViewNames.Length + C.GiViewNames.Length) % C.GiViewNames.Length);
        internal bool Reset() => Set(C.GiIntensity, C.GiMaxTraceCells, C.GiViewNormal);

        private bool Set(float intensity, float trace, int view)
        {
            if (intensity == Intensity && trace == TraceCells && view == View) return false;
            Intensity = intensity; TraceCells = trace; View = view;
            Revision++;
            return true;
        }

        internal string Describe() => FormattableString.Invariant(
            $"intensity={Intensity:F2}{(Diagnostic ? " (DIAGNOSTIC gain)" : "")} trace={TraceCells:F0}cells view={C.GiViewNames[View]}");
    }

    // What one recorded GI frame actually used (the panel shows it next to the request).
    internal readonly struct GiApplied
    {
        internal readonly bool Valid;
        internal readonly float Intensity, TraceCells;
        internal readonly int View, Pass, Revision;
        internal GiApplied(GiSettings s, int pass)
        {
            Valid = true; Intensity = s.Intensity; TraceCells = s.TraceCells; View = s.View; Pass = pass; Revision = s.Revision;
        }
    }
}
