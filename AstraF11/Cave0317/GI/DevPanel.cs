using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Profiling;
using C = InferSSD.PhoenixUltraGI.Shaders.PhoenixShaderContract;

namespace PhoenixUltraGI
{
    // 0.6.5 TEMPORARY development panel for GI tuning and diagnosis. It is not the final F11 menu
    // (Astra builds that later, UI Toolkit) and will be removed then.
    //
    // Keyboard only, by design. Phoenix locks the cursor in gameplay and maps the mouse to the camera and
    // to the primary/secondary tools, so a mouse-driven panel would fight the game's cursor lock, turn
    // the camera during a fixed-viewpoint comparison and fire tools. Keys (Phoenix 1.00d default
    // bindings inspected in PhoenixInput: none of these is bound; NumpadEnter is Comms and is not used):
    //   Insert          open / close the panel (Pause/Break stays the GI ON/OFF key)
    //   Numpad 8 / 2    select row          Numpad 4 / 6   decrease / increase (hold to repeat)
    //   Numpad 5        apply the row (GI ON/OFF, next view, reset)    Numpad 0   reset to defaults
    // Keys are read only while GI is armed, through PhoenixInput (respects text focus). The panel only
    // calls the settings backend (Settings.cs) and ToggleGi. It owns no rendering resources: drawing is
    // IMGUI labels plus rectangles filled with Unity's shared built-in Texture2D.whiteTexture.
    public sealed partial class NativeObserver
    {
        internal const KeyCode PanelKey = KeyCode.Insert;
        internal const KeyCode PanelUp = KeyCode.Keypad8, PanelDown = KeyCode.Keypad2, PanelLess = KeyCode.Keypad4,
            PanelMore = KeyCode.Keypad6, PanelApply = KeyCode.Keypad5, PanelReset = KeyCode.Keypad0;
        internal const int RowGi = 0, RowIntensity = 1, RowTrace = 2, RowView = 3, RowReset = 4, PanelRowCount = 5;
        internal const double RepeatDelay = 0.35, RepeatEvery = 0.06, SettingsLogDelay = 1.0;

        internal readonly struct PanelLine
        {
            internal readonly string Text;
            internal readonly Color Colour;
            internal readonly bool Selected;
            internal readonly float Bar; // < 0: no bar, else fill 0..1
            internal PanelLine(string text, Color colour, bool selected = false, float bar = -1f) { Text = text; Colour = colour; Selected = selected; Bar = bar; }
        }

        internal bool PanelOpen { get; private set; }
        internal int PanelRow { get; private set; }
        internal IReadOnlyList<PanelLine> PanelLines => panelLines;
        internal GiSettings Settings => settings;
        internal GiApplied Applied => applied;
        private readonly List<PanelLine> panelLines = new List<PanelLine>();
        private KeyCode held = KeyCode.None;
        private double repeatAt, panelNext, settingsLogAt = double.PositiveInfinity;
        private int panelLogs, settingsLogs;
        private double lastGpuFrameMs, lastCpuFrameMs;
        private GUIStyle panelStyle;

        private static readonly Color Graphite = new Color(0.105f, 0.112f, 0.122f, 0.94f);
        private static readonly Color Edge = new Color(0.30f, 0.33f, 0.36f, 1f);
        private static readonly Color RowSelected = new Color(0.20f, 0.23f, 0.27f, 1f);
        private static readonly Color BarBack = new Color(0.18f, 0.19f, 0.21f, 1f);
        private static readonly Color BarFill = new Color(0.40f, 0.66f, 0.86f, 1f);
        private static readonly Color Text = new Color(0.86f, 0.88f, 0.90f, 1f);
        private static readonly Color Dim = new Color(0.56f, 0.59f, 0.63f, 1f);
        private static readonly Color Accent = new Color(0.55f, 0.78f, 0.95f, 1f);
        private static readonly Color Warn = new Color(1f, 0.62f, 0.18f, 1f);
        private static readonly Color Good = new Color(0.42f, 0.90f, 0.48f, 1f);

        // Update only, while GI is armed.
        private void ServicePanel()
        {
            double now = Time.realtimeSinceStartupAsDouble;
            if (PhoenixInput.GetKeyDown(PanelKey))
            {
                PanelOpen = !PanelOpen;
                held = KeyCode.None;
                if (panelLogs++ < 6) Log($"panel {(PanelOpen ? "open" : "closed")} frame={Time.frameCount} {settings.Describe()}");
                panelNext = 0;
            }
            if (PanelOpen)
            {
                if (PhoenixInput.GetKeyDown(PanelUp)) PanelRow = (PanelRow + PanelRowCount - 1) % PanelRowCount;
                if (PhoenixInput.GetKeyDown(PanelDown)) PanelRow = (PanelRow + 1) % PanelRowCount;
                int step = Repeat(PanelLess, now) ? -1 : Repeat(PanelMore, now) ? 1 : 0;
                if (step != 0) Adjust(step);
                if (PhoenixInput.GetKeyDown(PanelApply)) ApplyRow();
                if (PhoenixInput.GetKeyDown(PanelReset)) ResetSettings();
            }
            if (now >= settingsLogAt)
            {
                settingsLogAt = double.PositiveInfinity;
                // Live test record: the change together with the GPU result measured after it (a change or GI ON
                // requests a measurement on the next GI frame; this line is written 1-1.5 s later).
                if (settingsLogs++ < 24) Log(SettingsRecord(now));
            }
            RefreshPanel(now);
        }

        private string SettingsRecord(double now)
        {
            string Age(double at) => double.IsInfinity(at) ? "none" : (now - at).ToString("F1", System.Globalization.CultureInfo.InvariantCulture) + "s";
            var a = applied;
            return FormattableString.Invariant($"settings {settings.Describe()} gi={(giEnabled ? "ON" : "OFF")} revision={settings.Revision} ") +
                FormattableString.Invariant($"applied={(a.Valid ? a.Revision : -1)}/pass{(a.Valid ? a.Pass : -1)} frame={Time.frameCount} gpuFrame={lastGpuFrameMs:F2}ms ") +
                $"| gpu age={Age(confirmedAt)} {StatsText(gpuStats)} | composite age={Age(cmpAt)} {(cmpConfirmations == 0 ? "none" : CompareText(cmpStats))}";
        }

        // Press: one step at once. Held: repeats after RepeatDelay every RepeatEvery.
        private bool Repeat(KeyCode key, double now)
        {
            if (PhoenixInput.GetKeyDown(key)) { held = key; repeatAt = now + RepeatDelay; return true; }
            if (held != key) return false;
            if (!PhoenixInput.GetKey(key)) { held = KeyCode.None; return false; }
            if (now < repeatAt) return false;
            repeatAt = now + RepeatEvery;
            return true;
        }

        private void Adjust(int dir)
        {
            switch (PanelRow)
            {
                case RowGi: ToggleGi(); break;
                case RowIntensity: Changed(settings.SetIntensity(settings.Intensity + dir * C.GiIntensityStep)); break;
                case RowTrace: Changed(settings.SetTraceCells(settings.TraceCells + dir * C.GiTraceCellsStep)); break;
                case RowView: Changed(settings.CycleView(dir)); break;
            }
        }

        private void ApplyRow()
        {
            switch (PanelRow)
            {
                case RowGi: ToggleGi(); break;
                case RowView: Changed(settings.CycleView(1)); break;
                case RowReset: ResetSettings(); break;
            }
        }

        private void ResetSettings()
        {
            Changed(settings.Reset());
            if (!giEnabled) ToggleGi(); // the default is GI ON
        }

        private void Changed(bool changed)
        {
            if (!changed) return;
            statsSoon = true; // measure the new setting on the next GI frame
            settingsLogAt = Time.realtimeSinceStartupAsDouble + SettingsLogDelay; // one log line per burst of changes
            panelNext = 0;
        }

        // At most 4 times a second, only while open: no per-frame string building.
        private void RefreshPanel(double now)
        {
            if (!PanelOpen || now < panelNext) return;
            panelNext = now + 0.25;
            var L = panelLines;
            L.Clear();
            string F(FormattableString f) => FormattableString.Invariant(f);
            L.Add(new PanelLine("PHOENIX ULTRA GI  ·  TEMPORARY DEV PANEL 0.6.5", Accent));
            L.Add(new PanelLine("Insert close · Num8/Num2 select · Num4/Num6 adjust · Num5 apply · Num0 reset", Dim));
            L.Add(new PanelLine(IndicatorTitle.Length == 0 ? "ULTRA GI: (hidden)" : IndicatorTitle, IndicatorColour(IndicatorStatus)));
            var s = settings;
            L.Add(new PanelLine(F($"GI                  {(giEnabled ? "ON" : "OFF")}    (Pause/Break toggles too)"), giEnabled ? Good : Warn, PanelRow == RowGi));
            L.Add(new PanelLine(F($"Intensity           {s.Intensity:F2}   {(s.Diagnostic ? "DIAGNOSTIC GAIN, not a quality setting" : s.Intensity == C.GiIntensity ? "1.00 = physically based" : "below physical")}"),
                s.Diagnostic ? Warn : Text, PanelRow == RowIntensity, s.Intensity / C.GiIntensityMax));
            L.Add(new PanelLine(F($"Trace distance      {s.TraceCells:F0} cells   (range {C.GiTraceCellsMin:F0}-{C.GiTraceCellsMax:F0}, default {C.GiMaxTraceCells:F0})"), Text, PanelRow == RowTrace,
                (s.TraceCells - C.GiTraceCellsMin) / (C.GiTraceCellsMax - C.GiTraceCellsMin)));
            L.Add(new PanelLine(F($"View                {C.GiViewNames[s.View]}"), s.View == C.GiViewNormal ? Text : Accent, PanelRow == RowView));
            L.Add(new PanelLine(F($"Reset to defaults   {(s.IsDefault && giEnabled ? "(at defaults)" : "Num5 here or Num0")}"), Text, PanelRow == RowReset));
            var a = applied;
            L.Add(new PanelLine(!a.Valid ? "Applied: no GI frame recorded yet" :
                a.Revision == s.Revision && giEnabled ? F($"Applied in the last GI frame: intensity {a.Intensity:F2}, trace {a.TraceCells:F0}, {C.GiViewNames[a.View]} (pass {a.Pass})") :
                "Applied: pending (GI off or paused, takes effect on the next GI frame)", Dim));
            if (s.View == C.GiViewContribution) L.Add(new PanelLine("Contribution view: dim red = receiver without trace, dim blue = non-receiving block", Dim));

            var g = gpuStats;
            double age = now - confirmedAt;
            L.Add(new PanelLine(F($"GPU counters  (confirmed {confirmations}, age {(double.IsInfinity(age) ? "none" : age.ToString("F1", System.Globalization.CultureInfo.InvariantCulture) + " s")})"), Accent));
            L.Add(new PanelLine(F($"injected {g[C.GiStatInjected]} / consumed {g[C.GiStatConsumed]} · observed {g[C.GiStatObserved]} · lit cells {g[C.GiStatLit]} · litMax {g[C.GiStatLitMax] / C.GiStatMaxScale:G3}"), Text));
            uint rcv = g[C.GiStatReceivers], nz = g[C.GiStatNonZero];
            L.Add(new PanelLine(F($"receivers {rcv} · nonzero {(rcv == 0 ? 0 : 100.0 * nz / rcv):F1} % · trace mean {MeanTrace(g):G3} · max {g[C.GiStatTraceMax] / C.GiStatMaxScale:G3}"), Text));

            var m = cmpStats;
            int R = C.GiCmpRoi, Fu = C.GiCmpFull;
            uint px = m[R + C.GiCmpPixels], fpx = m[Fu + C.GiCmpPixels];
            double cage = now - cmpAt;
            L.Add(new PanelLine(F($"Composite, same frame  (centre {Math.Max(1, owned?.RoiW ?? 0)}x{Math.Max(1, owned?.RoiH ?? 0)}, {cmpConfirmations} measured, age {(double.IsInfinity(cage) ? "none" : cage.ToString("F1", System.Globalization.CultureInfo.InvariantCulture) + " s")})"), Accent));
            string verdict = CompareVerdict(m);
            L.Add(new PanelLine(verdict, verdict.StartsWith("MISMATCH", StringComparison.Ordinal) ? Warn : verdict.StartsWith("composite matches prediction: GI", StringComparison.Ordinal) ? Good : Dim));
            double P(uint v, uint of) => of == 0 ? 0 : 100.0 * v / of;
            uint acc = m[R + C.GiCmpLit] + m[R + C.GiCmpZero];
            L.Add(new PanelLine(F($"accepted {P(acc, px):F1} % (lit {P(m[R + C.GiCmpLit], px):F1} %) · sky {P(m[R + C.GiCmpSky], px):F0} · no face {P(m[R + C.GiCmpNoFace], px):F0} · outside {P(m[R + C.GiCmpOutside], px):F0} · not receiver {P(m[R + C.GiCmpNotReceiver], px):F0} · no trace {P(m[R + C.GiCmpNoTrace], px):F0} %"), Text));
            double before = CmpSum(m, R, C.GiCmpBeforeLuma, C.GiCmpLumaScale), pred = CmpSum(m, R, C.GiCmpPredicted, C.GiCmpScale), meas = CmpSum(m, R, C.GiCmpMeasured, C.GiCmpScale);
            L.Add(new PanelLine(F($"luma before {(px == 0 ? 0 : before / px):G3} · predicted +{(px == 0 ? 0 : pred / px):G3} · measured +{(px == 0 ? 0 : meas / px):G3} (ratio {(pred <= 0 ? 0 : meas / pred):F3}) · change {(before <= 0 ? 0 : 100 * meas / before):F2} %"), Text));
            L.Add(new PanelLine(F($"albedo {(acc == 0 ? 0 : CmpSum(m, R, C.GiCmpAlbedo, C.GiCmpScale) / acc):G3} · irradiance {(acc == 0 ? 0 : CmpSum(m, R, C.GiCmpIrradiance, C.GiCmpScale) / acc):G3} · fade {(acc == 0 ? 0 : CmpSum(m, R, C.GiCmpFade, C.GiCmpScale) / acc):G3} · exposure {BitConverter.Int32BitsToSingle((int)m[C.GiCmpExposure]):G3} · mismatches {m[R + C.GiCmpMismatch]} · darkened {m[R + C.GiCmpDarkened]}"), Text));
            uint facc = m[Fu + C.GiCmpLit] + m[Fu + C.GiCmpZero];
            L.Add(new PanelLine(F($"whole frame (8 px grid): accepted {P(facc, fpx):F1} % · sky {P(m[Fu + C.GiCmpSky], fpx):F0} · no face {P(m[Fu + C.GiCmpNoFace], fpx):F0} · not receiver {P(m[Fu + C.GiCmpNotReceiver], fpx):F0} · no trace {P(m[Fu + C.GiCmpNoTrace], fpx):F0} %"), Text));

            L.Add(new PanelLine("Timing (FrameTimingManager)", Accent));
            L.Add(new PanelLine(F($"latest GPU frame {lastGpuFrameMs:F2} ms · CPU frame {lastCpuFrameMs:F2} ms"), Text));
            L.Add(new PanelLine(lastOnMs > 0 || lastOffMs > 0
                ? F($"10 s window: GPU ON {lastOnMs:F2} ms / OFF {lastOffMs:F2} ms · GI pass recorder {(lastGiMs > 0 ? lastGiMs.ToString("F3", System.Globalization.CultureInfo.InvariantCulture) + " ms" : "no samples")}")
                : "10 s window: not complete yet", Text));

            long ownedBytes = owned?.Bytes ?? 0, driver = 0;
            try { driver = Profiler.GetAllocatedMemoryForGraphicsDriver(); } catch (Exception) { driver = -1; }
            L.Add(new PanelLine("VRAM", Accent));
            L.Add(new PanelLine(F($"GI owned {ownedBytes / 1048576.0:F1} MiB of {C.GiMemoryBudgetBytes >> 20} MiB budget · device {SystemInfo.graphicsMemorySize} MB · driver allocated {(driver > 0 ? (driver / 1048576.0).ToString("F0", System.Globalization.CultureInfo.InvariantCulture) + " MiB" : "n/a (release player)")}"), Text));
        }

        private static void Fill(Rect r, Color c)
        {
            var old = GUI.color;
            GUI.color = c;
            GUI.DrawTexture(r, Texture2D.whiteTexture);
            GUI.color = old;
        }

        // Called from OnGUI (Repaint only) after the status label.
        private void DrawPanel(float scale)
        {
            if (!PanelOpen || panelLines.Count == 0) return;
            if (panelStyle == null) panelStyle = new GUIStyle(GUI.skin.label) { fontStyle = FontStyle.Normal, wordWrap = false, richText = false };
            panelStyle.fontSize = Mathf.RoundToInt(15 * scale);
            float w = 880 * scale, lh = 21 * scale, pad = 12 * scale;
            float h = pad * 2 + lh * panelLines.Count;
            var r = new Rect(Screen.width - w - 18 * scale, 110 * scale, w, h);
            Fill(new Rect(r.x - 2 * scale, r.y - 2 * scale, r.width + 4 * scale, r.height + 4 * scale), Edge);
            Fill(r, Graphite);
            float barW = 150 * scale;
            for (int i = 0; i < panelLines.Count; i++)
            {
                var line = panelLines[i];
                float y = r.y + pad + i * lh;
                if (line.Selected) Fill(new Rect(r.x + 4 * scale, y, r.width - 8 * scale, lh), RowSelected);
                if (line.Bar >= 0f)
                {
                    var bar = new Rect(r.x + r.width - pad - barW, y + lh * 0.3f, barW, lh * 0.4f);
                    Fill(bar, BarBack);
                    Fill(new Rect(bar.x, bar.y, bar.width * Mathf.Clamp01(line.Bar), bar.height), line.Colour.r > 0.9f ? Warn : BarFill);
                }
                panelStyle.normal.textColor = line.Colour;
                GUI.Label(new Rect(r.x + pad, y, r.width - 2 * pad, lh), line.Text, panelStyle);
            }
        }
    }
}
