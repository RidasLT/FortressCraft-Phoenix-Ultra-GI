using System;
namespace Astra.ReflectionTest
{
    // A subsequent game write wins. Never replay stale state over a newer setting.
    internal sealed class Override<T> where T : IEquatable<T>
    {
        readonly Func<T> read;
        readonly Action<T> write;
        readonly Action<string> log;
        T original, last;
        bool owned;
        public Override(Func<T> read, Action<T> write, Action<string> log)
        { this.read = read; this.write = write; this.log = log; }
        public T Baseline => owned ? original : read();
        public bool Valid => !owned || read().Equals(last);
        public void Apply(T value)
        {
            if (!Valid) throw new InvalidOperationException("External change");
            if (!owned) original = read();
            owned = true;
            last = value;
            write(value);
            var result = read();
            log($"original={original} requested={value} applied={result}");
            if (!result.Equals(value)) throw new InvalidOperationException("Readback mismatch");
        }
        public void Restore()
        {
            if (!owned) return;
            if (Valid) { write(original); log($"restore={original} applied={read()}"); }
            else log($"external change retained={read()}");
            owned = false;
        }
    }
    internal static class Scale
    {
        public static float At(float baseline, int percent) =>
            baseline * (Math.Max(0, Math.Min(100, percent)) / 100f);
    }
}
