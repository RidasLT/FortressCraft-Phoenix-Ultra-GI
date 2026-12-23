using System;
using System.IO;
using System.Globalization;

namespace Astra.ControlCenter
{
    // Only user intent crosses sessions. Runtime values and camera masks never enter this file.
    internal sealed class Preferences
    {
        internal bool Ground = true, Spec = true, Ssr = true;
        internal int Percent = 100, PointPower=100, SpotPower=100, PointSoft, Capture=100, Softness;
        internal bool Dirty, Failed;
        internal bool Spot = true, Filter;
        readonly string file;
        readonly Action<string> log;
        internal Preferences(string file, Action<string> log, string legacy = null)
        {
            this.file = file; this.log = log;
            try
            {
                if (!File.Exists(file)) file = legacy;
                if (!File.Exists(file)) return;
                if (new FileInfo(file).Length > 128) throw new FormatException();
                var fields = File.ReadAllText(file).Trim().Split('|');
                bool v5=fields.Length==12 && fields[0]=="5";
                bool v4=v5 || fields.Length==10 && fields[0]=="4";
                bool v3=v4 || fields.Length==8 && fields[0]=="3";
                bool extended = v3 || (fields.Length == 7 && fields[0] == "2");
                if ((!extended && (fields.Length != 5 || fields[0] != "1")) ||
                   !int.TryParse(fields[2], NumberStyles.None, CultureInfo.InvariantCulture, out int percent) || percent > 100)
                    throw new FormatException();
                bool ground = Bit(fields[1]), spec = Bit(fields[3]), ssr = Bit(fields[4]);
                bool spot = !extended || Bit(fields[5]), filter = extended && Bit(fields[6]);
                int softness=0;
                if(v3 && (!int.TryParse(fields[7],NumberStyles.None,CultureInfo.InvariantCulture,out softness)||softness>100))
                    throw new FormatException();
                if(v4)
                {
                    if(!int.TryParse(fields[8],NumberStyles.None,CultureInfo.InvariantCulture,out int point)||point>100 ||
                       !int.TryParse(fields[9],NumberStyles.None,CultureInfo.InvariantCulture,out int spotPower)||spotPower>100)
                        throw new FormatException();
                    if(v5)
                    {
                        if(!int.TryParse(fields[10],NumberStyles.None,CultureInfo.InvariantCulture,out int soft)||soft>100 ||
                           !int.TryParse(fields[11],NumberStyles.None,CultureInfo.InvariantCulture,out int capture)||capture>100)
                            throw new FormatException();
                        PointSoft=soft; Capture=capture;
                    }
                    PointPower=point; SpotPower=spotPower;
                }
                Softness=softness;
                Spot = spot; Filter = filter;
                Ground = ground; Percent = percent; Spec = spec; Ssr = ssr;
                log("loaded " + Encode());
            }
            catch (Exception e) { log("ignored invalid settings: " + e.GetType().Name); Failed = true; }
        }
        static bool Bit(string s) => s == "1" ? true : s == "0" ? false : throw new FormatException();
        string Encode()
        {
            var core = FormattableString.Invariant($"{(Ground ? 1 : 0)}|{Percent}|{(Spec ? 1 : 0)}|{(Ssr ? 1 : 0)}");
            if(PointSoft!=0 || Capture!=100)
                return FormattableString.Invariant($"5|{core}|{(Spot?1:0)}|{(Filter?1:0)}|{Softness}|{PointPower}|{SpotPower}|{PointSoft}|{Capture}");
            if(PointPower!=100 || SpotPower!=100)
                return FormattableString.Invariant($"4|{core}|{(Spot?1:0)}|{(Filter?1:0)}|{Softness}|{PointPower}|{SpotPower}");
            if(Softness!=0)return FormattableString.Invariant($"3|{core}|{(Spot?1:0)}|{(Filter?1:0)}|{Softness}");
            return Spot && !Filter ? "1|" + core : $"2|{core}|{(Spot ? 1 : 0)}|{(Filter ? 1 : 0)}";
        }
        internal void Defaults() { PointSoft=0; Capture=100; PointPower=SpotPower=100; Softness=0; Spot = true; Filter = false; Ground = Spec = Ssr = true; Percent = 100; Dirty = true; Flush(); }
        internal void Flush()
        {
            if (!Dirty) return;
            string temp = file + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(file));
                File.WriteAllText(temp, Encode());
                if (File.Exists(file)) File.Replace(temp, file, null); else File.Move(temp, file);
                Dirty = Failed = false; log("saved " + Encode());
            }
            catch (Exception e) { Failed = true; log("settings write failed: " + e.GetType().Name); }
            finally { try { if (File.Exists(temp)) File.Delete(temp); } catch (IOException) { } catch (UnauthorizedAccessException) { } }
        }
    }
}

