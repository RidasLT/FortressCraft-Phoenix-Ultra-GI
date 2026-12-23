using System;
using System.Collections.Generic;

namespace Astra.ControlCenter
{
    // Main thread. Providers own validation, persistence, diagnostics and resource lifetime.
    public interface ISection
    {
        string Title { get; }
        string Status { get; }
        IReadOnlyList<Parameter> Parameters { get; }
        void RestoreDefaults();
    }

    public readonly struct Reading
    {
        public readonly bool Supported, Enabled;
        public readonly int Value;
        public readonly string Applied;
        public Reading(bool supported, bool enabled, int value, string applied)
        { Supported = supported; Enabled = enabled; Value = value; Applied = applied; }
    }

    // 0.3.14: while a live tuning session runs, no settings file is written. The owner's saved values survive a crash.
    internal static class SaveHold { internal static bool On=false; }

    public sealed class Parameter
    {
        public string Name { get; }
        public int Min { get; }
        public int Max { get; }
        public string Unit { get; }
        internal Action ResetEffect {get;set;}
        internal Func<int> Native {get;set;}
        internal Func<string> NativeLabel {get;set;}
        internal Action ResetOne {get;set;}
        internal string Display(int value)=>Format!=null?Format(value):value+Unit;
        // Relative sliders express identity on the current unmodified target.
        internal void Relative(bool additive)
        {
            Native=()=>additive?0:100;
            NativeLabel=()=>additive?"0% (native roughness)":"100% of native";
            ResetOne=()=>request(Native());
        }
        internal Func<int,string> Format {get;set;}
        internal Func<int> Swatch {get;set;}
        internal bool Cycle {get;set;}
        internal bool Diagnostic {get;set;}
        // 0.3.17 row kinds. Button: a switch that always reads 0 and shows this text. The others are Diagnostic (read-only) rows.
        internal string Button {get;set;}
        internal bool Heading {get;set;}
        internal bool Wide {get;set;}
        // 0.3.10: optional short explanation shown in the row hint (status line) while the row is hovered.
        internal Func<string> Tooltip {get;set;}
        public bool IsSwitch => Unit == null;
        public Func<Reading> Read { get; }
        readonly Action<int> request;
        // Omit unit for a binary switch. For a slider use a unit or an empty string.
        public Parameter(string name, Func<Reading> read, Action<int> request, string unit = null, int min = 0, int max = 1)
        {
            if (max <= min || (unit == null && (min != 0 || max != 1))) throw new ArgumentException(nameof(max));
            Name = name; Read = read; this.request = request; Unit = unit; Min = min; Max = max;
        }
        // 0.3.14: restores a snapshot value even when the row is currently disabled or hidden.
        internal void Force(int value) => request(Math.Max(Min, Math.Min(Max, value)));
        public void Set(int value)
        {
            var state = Read();
            if (!state.Supported || !state.Enabled) return;
            value = Math.Max(Min, Math.Min(Max, value));
            if (state.Value != value) request(value);
        }
    }
}

namespace Astra.ControlCenter
{
    // 0.3.12: a provider may offer development rows for the Diagnostics category (the GI view selector).
    // The Diagnostics page lists them first; they are never part of the provider's gameplay category.
    public interface IDiagnosticRows
    {
        IReadOnlyList<Parameter> DiagnosticRows { get; }
    }

    // Optional GI backend attaches its adapter on the main thread and disposes the lease on unload.
    public static class Integration
    {
        internal static ISection Additional { get; private set; }
        public static IDisposable Attach(ISection provider)
        {
            if (provider == null) throw new ArgumentNullException(nameof(provider));
            if (Additional != null) throw new InvalidOperationException("An additional section is already registered.");
            Additional = provider;
            return new Registration();
        }
        sealed class Registration : IDisposable
        {
            bool disposed;
            public void Dispose()
            {
                if (disposed) return;
                disposed = true; Additional = null;
            }
        }
    }
}

namespace Astra.ControlCenter
{
    // Contract for a future provider. No instance or UI is created at startup.
    // The provider owns GPU resources, version checks, persistence, readback and reset.
    public enum HighlightChannel { DirectSpecular, SpotlightSpecular, FloorRoughnessFilter }
    public interface IHighlightIntensityBackend
    {
        Reading ReadPercent(HighlightChannel channel);
        void RequestPercent(HighlightChannel channel,int percent);
        void RestoreDefaults();
    }

    public static class HighlightIntegration
    {
        // Providers may include these parameters in their own ISection only after
        // verifying that their render path composes with the active softness pass.
        public static Parameter CreateParameter(IHighlightIntensityBackend backend, HighlightChannel channel)
        {
            if(backend==null)throw new ArgumentNullException(nameof(backend));
            string name=channel switch {
                HighlightChannel.DirectSpecular=>"Direct intensity",
                HighlightChannel.SpotlightSpecular=>"Spot intensity",
                HighlightChannel.FloorRoughnessFilter=>"Filter strength",
                _=>throw new ArgumentOutOfRangeException(nameof(channel))
            };
            return new Parameter(name,()=>backend.ReadPercent(channel),
                p=>backend.RequestPercent(channel,p),"%",0,100);
        }
    }
}
