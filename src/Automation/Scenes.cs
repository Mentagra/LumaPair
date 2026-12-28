using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;

namespace LumaPair
{
    internal sealed partial class Config
    {
        internal int FadeMs = 0;
        internal bool FollowRules = true;
        internal long PresentationEnd; // Session only. Never persist a temporary idle exception.
        Dictionary<string,int> programs = new Dictionary<string,int>(StringComparer.OrdinalIgnoreCase);
        Dictionary<string,int[]> limits = new Dictionary<string,int[]>();

        internal void CopyAutomation()
        {
            programs = new Dictionary<string,int>(programs, StringComparer.OrdinalIgnoreCase);
            // Ranges are replaced atomically and never exposed to the editor.
            limits = new Dictionary<string,int[]>(limits);
        }

        internal bool Presenting(long ticks) { return ticks > 0 && ticks < PresentationEnd; }
        internal IEnumerable<string> Programs { get { return programs.Keys.OrderBy(x=>x,StringComparer.OrdinalIgnoreCase); } }
        internal bool WatchPrograms { get { return Enabled && FollowRules && programs.Count != 0; } }
        internal bool HasBrightnessRules { get { return programs.Count != 0 || weekly.Any(x=>x.Enabled); } }
        internal static string Executable(string name)
        {
            string value = (name ?? "").Trim();
            if (value.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                value = value.Substring(0,value.Length-4).TrimEnd();
            if (value.Length == 0 || value.Length > 100 || value.EndsWith(".", StringComparison.Ordinal) ||
                value.IndexOfAny(System.IO.Path.GetInvalidFileNameChars()) >= 0 ||
                value.Any(ch => Char.IsControl(ch) || ch=='\u2028' || ch=='\u2029' || Char.IsSurrogate(ch))) return "";
            return value.ToLowerInvariant()+".exe";
        }

        internal int ProgramLevel(string exe)
        {
            int level;
            return exe != null && programs.TryGetValue(Executable(exe), out level) ? level : -1;
        }
        internal bool SetProgram(string exe, int level)
        {
            string key = Executable(exe);
            if (key.Length == 0 || level < 0 || level > 100 ||
                (programs.Count >= 40 && !programs.ContainsKey(key))) return false;
            programs[key] = level;
            return true;
        }
        internal void RemoveProgram(string exe) { programs.Remove(Executable(exe)); }

        internal int Floor(string id) { return id != null && limits.ContainsKey(id) ? limits[id][0] : 0; }
        internal int Ceiling(string id) { return id != null && limits.ContainsKey(id) ? limits[id][1] : 100; }
        internal bool Range(string id, int min, int max)
        {
            if (!ValidId(id) || min < 0 || max > 100 || min > max) return false;
            if (min == 0 && max == 100) limits.Remove(id);
            else limits[id] = new[]{ min, max };
            return true;
        }
        internal int ClampLevel(string id, int n) { return Math.Max(Floor(id),Math.Min(Ceiling(id),n)); }

        internal string[] WritePrograms()
        {
            return Programs.Select(key=>programs[key].ToString(CultureInfo.InvariantCulture)+"="+key).ToArray();
        }
        internal string[] WriteRanges()
        {
            return limits.OrderBy(p=>p.Key,StringComparer.Ordinal).Select(p=>p.Key+"="+
                p.Value[0].ToString(CultureInfo.InvariantCulture)+":"+p.Value[1].ToString(CultureInfo.InvariantCulture)).ToArray();
        }
        static int ParsePercent(string value)
        {
            int n;
            return Int32.TryParse(value,NumberStyles.None,CultureInfo.InvariantCulture,out n) && n<=100 ? n : -1;
        }
        internal void ReadAutomation(string[] apps, string[] ranges)
        {
            programs.Clear();
            limits.Clear();
            foreach (string line in (apps ?? new string[0]).Take(40)) {
                int cut = line == null ? -1 : line.IndexOf('=');
                if (cut > 0 && cut <= 3) SetProgram(line.Substring(cut+1),ParsePercent(line.Substring(0,cut)));
            }
            foreach (string line in (ranges ?? new string[0]).Take(512)) {
                if (line == null || line.Length < 68 || line.Length > 72 || line[64] != '=') continue;
                var parts = line.Substring(65).Split(':');
                if (parts.Length == 2) Range(line.Substring(0,64),ParsePercent(parts[0]),ParsePercent(parts[1]));
            }
        }
    }

    internal static class ActiveProgram
    {
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hwnd, out int processId);

        // No window titles, keystrokes or paths. Query only when rules exist.
        internal static string Read()
        {
            try {
                IntPtr window = GetForegroundWindow();
                int id;
                if (window == IntPtr.Zero || GetWindowThreadProcessId(window,out id) == 0 || id <= 0) return null;
                using (var p = Process.GetProcessById(id))
                    return GetForegroundWindow()==window ? p.ProcessName + ".exe" : null;
            } catch (ArgumentException) { return null; }
              catch (InvalidOperationException) { return null; }
              catch (System.ComponentModel.Win32Exception) { return null; }
        }
    }

    // Store absolute deadlines rather than accumulating a delay after each
    // driver call. A slow panel may skip intermediate steps, never the endpoint.
    internal sealed class Transitions
    {
        sealed class Ramp { internal int From, To, Duration; internal long Start, Next; }
        readonly Dictionary<string,Ramp> active = new Dictionary<string,Ramp>();
        internal bool Pending { get { return active.Count!=0; } }
        internal void Reset() { active.Clear(); }
        internal void Drop(string id) { active.Remove(id); }
        internal int Next(string id, int current, int target, int duration, long now)
        {
            if (duration <= 0 || current==target || Math.Abs(current-target)<2) {
                Drop(id);
                return target;
            }
            Ramp r;
            if (!active.TryGetValue(id,out r) || r.To != target || r.Duration != duration) {
                r = new Ramp { From=current, To=target, Start=now, Next=now+140, Duration=duration };
                active[id]=r;
            }
            if (now-r.Start >= duration) { Drop(id); return target; }
            if (now < r.Next) return current;
            r.Next = now + 140;
            double t = Math.Max(0, (now-r.Start)/(double)duration);
            int value = (int)Math.Round(r.From+(target-r.From)*t);
            // Rounding by the monitor must not make us take a backwards step.
            return target>r.From ? Math.Max(current,value) : Math.Min(current,value);
        }
    }
}
