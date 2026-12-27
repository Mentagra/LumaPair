using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace LumaPair
{
    internal sealed class Panel
    {
        public string Id, Name, Connection, Error;
        public bool BuiltIn;
        public int Percent;
        internal bool Usable { get { return Percent >= 0 && Percent <= 100 && String.IsNullOrEmpty(Error); } }
        internal Panel Copy() { return (Panel)MemberwiseClone(); }
    }

    internal sealed class Config
    {
        internal bool Enabled = true;
        internal bool Hotkeys = false;
        internal bool Lid = true, BatteryLid = true;
        internal bool Hold, Lock, Idle, DimIdle, Battery, Night, Deep;
        internal bool ToTray = true;
        internal int Minutes = 10, BatteryCap = 40, NightCap = 30, Start = 22, End = 7, Manual = 50;
        internal int[] Presets = { 10, 35, 65, 90 };
        internal int DimMinutes = 3, DimCap = 20, TimerMinutes = 15, TimerCap = 25, Step = 5;
        internal long TimerEnd, PauseEnd;
        internal string Language = "system";
        internal string Source = "auto";
        string lastSource = "auto";
        internal string LastSource
        {
            get { return lastSource; }
            set { lastSource = ValidId(value) ? value : "auto"; }
        }
        internal HashSet<string> Linked = new HashSet<string>();
        internal HashSet<string> Blackout = new HashSet<string>();
        internal HashSet<string> Known = new HashSet<string>();
        // Old profiles stored no device type. Wait for discovery before selecting external panels.
        internal HashSet<string> LidCandidates = new HashSet<string>();

        Dictionary<string,int> offsets = new Dictionary<string,int>();
        Dictionary<string,string> aliases = new Dictionary<string,string>();

        internal Config Copy()
        {
            Config c = (Config)MemberwiseClone();
            c.Linked = new HashSet<string>(Linked);
            c.Blackout = new HashSet<string>(Blackout);
            c.Known = new HashSet<string>(Known);
            c.LidCandidates = new HashSet<string>(LidCandidates);
            c.Presets = (int[])Presets.Clone();
            c.offsets = new Dictionary<string,int>(offsets);
            c.aliases = new Dictionary<string,string>(aliases);
            return c;
        }

        internal void PauseFor(int minutes, long nowUtcTicks)
        {
            Enabled = false;
            long now = Math.Max(0, Math.Min(DateTime.MaxValue.Ticks, nowUtcTicks));
            PauseEnd = minutes <= 0 ? 0 : Math.Min(DateTime.MaxValue.Ticks, now + minutes * TimeSpan.TicksPerMinute);
        }

        internal bool ResumeIfDue(long nowUtcTicks)
        {
            if (Enabled) PauseEnd = 0;
            if (PauseEnd <= 0 || nowUtcTicks < PauseEnd) return false;
            Enabled = true;
            PauseEnd = 0;
            return true;
        }

        internal static bool ValidId(string s)
        {
            return s != null && s.Length == 64 && Regex.IsMatch(s, @"\A[A-Fa-f0-9]{64}\z");
        }

        internal int Offset(string id)
        {
            int value;
            return id != null && offsets.TryGetValue(id, out value) ? value : 0;
        }

        internal void SetOffset(string id, int offset)
        {
            if (!ValidId(id)) return;
            if (offset == 0) offsets.Remove(id);
            else offsets[id] = Math.Max(-50, Math.Min(50, offset));
        }

        internal IEnumerable<KeyValuePair<string,int>> Offsets { get { return offsets; } }

        internal string Alias(string id)
        {
            string name;
            return id != null && aliases.TryGetValue(id, out name) ? name : "";
        }

        internal void SetAlias(string id, string name)
        {
            if (!ValidId(id)) return;
            const int limit = 32;
            var text = new StringBuilder(limit);
            for (int i = 0; name != null && i < name.Length && text.Length < limit; ++i) {
                char ch = name[i];
                if (Char.IsControl(ch) || ch == '\u2028' || ch == '\u2029') continue;
                if (text.Length == 0 && Char.IsWhiteSpace(ch)) continue;
                if (Char.IsSurrogate(ch)) {
                    if (!Char.IsSurrogatePair(name, i)) continue;
                    if (text.Length + 2 > limit) break;
                    text.Append(ch).Append(name[++i]);
                } else text.Append(ch);
            }
            string label = text.ToString().TrimEnd();
            if (label.Length == 0) aliases.Remove(id);
            else aliases[id] = label;
        }

        internal IEnumerable<KeyValuePair<string,string>> Aliases { get { return aliases; } }

        internal bool Learn(IEnumerable<Panel> panels)
        {
            bool modified = false;
            bool firstSetup = Known.Count == 0 && Source == "auto" && Enabled;
            foreach (Panel p in panels) {
                if (!ValidId(p.Id)) continue;
                bool discovered = Known.Add(p.Id);
                bool migrate = LidCandidates.Remove(p.Id);
                if (!discovered && !migrate) continue;
                modified = true;
                if (Lid && !p.BuiltIn) Blackout.Add(p.Id);
                if (!discovered) continue;
                // A fresh profile includes the initial set of screens. The source
                // itself is always excluded from writes until the user moves the slider.
                if (p.Usable && (firstSetup || (!Enabled && !p.BuiltIn))) Linked.Add(p.Id);
            }
            return modified;
        }

        internal string Resolve(IEnumerable<Panel> panels)
        {
            if (Source != "auto") return Source;
            Panel[] builtins = panels.Where(p => p.BuiltIn && p.Usable).ToArray();
            return builtins.Length == 1 ? builtins[0].Id : "auto";
        }
    }

    internal static class Prefs
    {
        const string AppKey = @"Software\LumaPair";
        const string Startup = @"Software\Microsoft\Windows\CurrentVersion\Run";
        static readonly FieldInfo[] Fields = typeof(Config).GetFields(BindingFlags.Instance | BindingFlags.NonPublic);
        static readonly Config Defaults = new Config();

        static int Number(object raw, int fallback, int min, int max)
        {
            int x;
            return Int32.TryParse(Convert.ToString(raw, CultureInfo.InvariantCulture), NumberStyles.AllowLeadingSign,
                CultureInfo.InvariantCulture, out x) && x >= min && x <= max ? x : fallback;
        }

        static int Setting(FieldInfo field, object raw)
        {
            int fallback = (int)field.GetValue(Defaults);
            switch (field.Name) {
                case "Manual": return Number(raw, fallback, 0, 100);
                case "Start": case "End": return Number(raw, fallback, 0, 23);
                case "Minutes": case "DimMinutes": return Number(raw, fallback, 1, 240);
                case "TimerMinutes": return Number(raw, fallback, 1, 1440);
                case "Step": case "BatteryCap": case "NightCap": case "DimCap": case "TimerCap":
                    return Number(raw, fallback, 1, 100);
                default: throw new InvalidOperationException(field.Name);
            }
        }

        static long Ticks(object raw)
        {
            long ticks;
            return Int64.TryParse(Convert.ToString(raw, CultureInfo.InvariantCulture), NumberStyles.None,
                CultureInfo.InvariantCulture, out ticks) && ticks >= 0 && ticks <= DateTime.MaxValue.Ticks ? ticks : 0;
        }

        static HashSet<string> Ids(object raw)
        {
            return new HashSet<string>((raw as string[] ?? new string[0]).Where(Config.ValidId));
        }

        static string Source(string value)
        {
            return value == "manual" || Config.ValidId(value) ? value : "auto";
        }

        // Keep the registry adapter separate so a complete profile can be tested in memory.
        internal static Config Decode(Func<string,object> get)
        {
            return Decode(get, DateTime.UtcNow.Ticks);
        }

        internal static Config Decode(Func<string,object> get, long nowUtcTicks)
        {
            var c = new Config();
            foreach (FieldInfo f in Fields) {
                if (f.FieldType == typeof(bool))
                    f.SetValue(c, Number(get(f.Name), (bool)f.GetValue(c) ? 1 : 0, 0, 1) == 1);
                else if (f.FieldType == typeof(int)) f.SetValue(c, Setting(f, get(f.Name)));
                else if (f.FieldType == typeof(HashSet<string>)) f.SetValue(c, Ids(get(f.Name)));
            }
            // Migrate the old all-off defaults once. Existing custom power rules and display
            // selections always win, including opt-outs saved after this migration.
            if (get("LidCandidates") == null && !c.Lid && !c.BatteryLid && !c.Lock && !c.Idle &&
                !c.Hold && !c.Deep && c.Blackout.Count == 0) {
                c.Lid = c.BatteryLid = true;
                c.LidCandidates.UnionWith(c.Known);
            }
            c.Language = L.Setting(get("Language") as string);
            c.Source = Source(get("Source") as string);
            c.LastSource = get("LastSource") as string;
            c.TimerEnd = Ticks(get("TimerEnd"));
            c.PauseEnd = Ticks(get("PauseEnd"));
            c.ResumeIfDue(nowUtcTicks);
            var presets = get("Presets") as string[];
            if (presets != null && presets.Length == c.Presets.Length)
                for (int i = 0; i < presets.Length; i++) c.Presets[i] = Number(presets[i], c.Presets[i], 0, 100);
            foreach (string entry in get("Offsets") as string[] ?? new string[0]) {
                if (entry == null || entry.Length < 66 || entry.Length > 68 || entry[64] != '=') continue;
                int value = Number(entry.Substring(65), 0, -50, 50);
                if (value != 0) c.SetOffset(entry.Substring(0, 64), value);
            }
            foreach (string entry in get("Aliases") as string[] ?? new string[0]) {
                if (entry == null || entry.Length < 65 || entry[64] != '=') continue;
                c.SetAlias(entry.Substring(0, 64), entry.Substring(65));
            }
            return c;
        }

        internal static void Encode(Config c, Action<string,object> put)
        {
            foreach (FieldInfo f in Fields) {
                object value = f.GetValue(c);
                if (value is bool) put(f.Name, (bool)value ? 1 : 0);
                else if (value is int) put(f.Name, Setting(f, value));
                else if (value is HashSet<string>) put(f.Name, ((HashSet<string>)value).Where(Config.ValidId).ToArray());
            }
            put("Language", L.Setting(c.Language));
            put("Source", Source(c.Source));
            put("LastSource", c.LastSource);
            put("TimerEnd", Ticks(c.TimerEnd));
            put("PauseEnd", c.Enabled ? 0L : Ticks(c.PauseEnd));
            var presets = c.Presets != null && c.Presets.Length == Defaults.Presets.Length ? c.Presets : Defaults.Presets;
            put("Presets", presets.Select((n,i) => Number(n, Defaults.Presets[i], 0, 100)
                .ToString(CultureInfo.InvariantCulture)).ToArray());
            put("Offsets", c.Offsets.Select(pair => pair.Key + "=" + pair.Value.ToString(CultureInfo.InvariantCulture)).ToArray());
            put("Aliases", c.Aliases.Select(pair => pair.Key + "=" + pair.Value).ToArray());
        }

        internal static Config Load()
        {
            using (var k = Registry.CurrentUser.OpenSubKey(AppKey))
                return k == null ? new Config() : Decode(k.GetValue);
        }

        internal static void Save(Config c)
        {
            using (var k = Registry.CurrentUser.CreateSubKey(AppKey))
                Encode(c, (name, value) => k.SetValue(name, value,
                    value is long ? RegistryValueKind.QWord : RegistryValueKind.Unknown));
        }

        internal static HashSet<string> Pending()
        {
            using (var k = Registry.CurrentUser.OpenSubKey(AppKey))
                return k == null ? new HashSet<string>() : Ids(k.GetValue("Restore"));
        }
        internal static void Pending(HashSet<string> ids)
        {
            using (var k = Registry.CurrentUser.CreateSubKey(AppKey)) k.SetValue("Restore", ids.ToArray());
        }

        internal static bool AutoStart {
            get { using (var k = Registry.CurrentUser.OpenSubKey(Startup)) return k != null && k.GetValue("LumaPair") != null; }
            set {
                using (var k = Registry.CurrentUser.CreateSubKey(Startup)) {
                    if (value) k.SetValue("LumaPair", "\"" + Assembly.GetExecutingAssembly().Location + "\" --tray");
                    else k.DeleteValue("LumaPair", false);
                }
            }
        }
    }

    internal sealed class State
    {
        public bool Local, Locked, Suspended, Conflict;
        public int Lid, Supply, Display, IdleSeconds, Hour;
        public long UtcTicks;
        internal Policy Decision;
        public bool Online { get { return Local && !Suspended; } }
    }

    internal static class Rules
    {
        internal static bool Working(Config c, State s) { return s.Online && !s.Conflict && c.Enabled; }
        internal static bool KeepAwake(Config c, State s)
        {
            if (s.Decision != null) return s.Decision.Hold;
            return Working(c, s) && c.Lid && c.Hold && s.Lid == 0 && s.Supply == 1;
        }
        internal static bool Sleeping(Config c, State s)
        {
            if (s.Decision != null) return s.Decision.Blank;
            return Working(c, s) && ((c.Lid && s.Lid == 0 && (s.Supply == 1 || (c.BatteryLid && s.Supply == 0))) ||
                (c.Lock && s.Locked) || (c.Idle && s.IdleSeconds >= c.Minutes * 60));
        }
        internal static bool InPeriod(int hour, int start, int end)
        {
            if (start == end) return false;
            return start < end ? hour >= start && hour < end : hour >= start || hour < end;
        }
        internal static int Target(Config c, State s, int source)
        {
            return Target(c, s, source, null);
        }
        internal static int Target(Config c, State s, int source, string id)
        {
            if (source < 0 || source > 100 || !Working(c, s) || s.Locked || s.Lid == 0 ||
                s.Display == 0 || s.Display == 2 || Sleeping(c,s)) return -1;
            source = Math.Max(0, Math.Min(100, source + c.Offset(id)));
            return Math.Min(source, s.Decision == null ? Cap(c,s) : s.Decision.Cap);
        }
        internal static int Cap(Config c, State s)
        {
            int source = 100;
            if (c.Battery && s.Supply == 0) source = Math.Min(source, c.BatteryCap);
            if (c.Night && c.Start != c.End && InPeriod(s.Hour,c.Start,c.End)) source = Math.Min(source, c.NightCap);
            if (c.TimerEnd > s.UtcTicks) source = Math.Min(source, c.TimerCap);
            if (c.DimIdle && s.IdleSeconds >= c.DimMinutes * 60) source = Math.Min(source, c.DimCap);
            return source;
        }
        internal static bool CanWrite(Config c, Panel p, string sourceId, int target)
        {
            return target >= 0 && target <= 100 && p.Usable && Config.ValidId(p.Id) && p.Id != sourceId &&
                c.Linked.Contains(p.Id) && p.Percent != target;
        }
        internal static bool CanBlank(Config c, Panel p)
        {
            return !p.BuiltIn && Config.ValidId(p.Id) && c.Blackout.Contains(p.Id);
        }
    }
}
