using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace LumaPair
{
    internal sealed class Panel
    {
        public string Id, Name, Connection, Error, DeviceName;
        public int Left, Top, Width, Height;
        public bool Primary;
        public bool BuiltIn;
        public int Percent;
        internal bool Usable { get { return Percent >= 0 && Percent <= 100 && String.IsNullOrEmpty(Error); } }
        internal Panel Copy() { return (Panel)MemberwiseClone(); }
    }

    [Flags]
    internal enum PowerEvent { None = 0, Lid = 1, Lock = 2, Idle = 4, All = Lid | Lock | Idle }

    internal sealed partial class Config
    {
        internal bool Enabled = true;
        internal bool Hotkeys = false;
        internal ShortcutSet Shortcuts = ShortcutSet.Default;
        internal int ThemeChoice = 0; // Windows, light, dark
        internal bool Lid = true, BatteryLid = true;
        internal bool Hold, Lock, Idle, DimIdle, Battery, Night, Deep;
        internal bool ToTray = true;
        internal bool QuickTray = true, TrayWheel = true, ScreenWheel = false, ShowIndicator = true;
        internal int Minutes = 10, BatteryCap = 40, NightCap = 30, Start = 22, End = 7, Manual = 50;
        internal int[] Presets = { 10, 35, 65, 90 };
        internal int DimMinutes = 3, DimCap = 20, TimerMinutes = 15, TimerCap = 25, Step = 5;
        internal long TimerEnd, PauseEnd;
        internal string Language = "system";
        internal const string Adaptive = "adaptive";
        internal string Source = "auto";
        string lastSource = "auto";
        internal string LastSource
        {
            get { return lastSource; }
            set { lastSource = value == Adaptive || ValidId(value) ? value : "auto"; }
        }
        internal HashSet<string> Linked = new HashSet<string>();
        internal HashSet<string> Blackout = new HashSet<string>();
        internal HashSet<string> Known = new HashSet<string>();
        // Only new screens waiting for a first valid reading. Known screens
        // outside this set may have been deliberately disconnected from sync.
        internal HashSet<string> SyncCandidates = new HashSet<string>();
        // Old profiles stored no device type. Wait for discovery before selecting external panels.
        internal HashSet<string> LidCandidates = new HashSet<string>();

        struct PowerRule
        {
            internal PowerEvent Events;
            internal int Mode;
        }
        Dictionary<string,PowerRule> powerRules = new Dictionary<string,PowerRule>();
        Dictionary<string,int> offsets = new Dictionary<string,int>();
        Dictionary<string,string> aliases = new Dictionary<string,string>();
        // Temporary absolute targets, never persisted as calibration offsets.
        internal Dictionary<string,int> Individual = new Dictionary<string,int>();
        internal string BeforeIndividual;
        // The tray may hold other displays steady during an individual edit.
        // Keep those holds separate from levels explicitly chosen by the user.
        List<string> heldLevels = new List<string>();

        internal Config Copy()
        {
            Config c = (Config)MemberwiseClone();
            c.CopyAutomation();
            c.CopyWeekly();
            c.CopyWorkspaces();
            c.Linked = new HashSet<string>(Linked);
            c.Blackout = new HashSet<string>(Blackout);
            c.Known = new HashSet<string>(Known);
            c.SyncCandidates = new HashSet<string>(SyncCandidates);
            c.LidCandidates = new HashSet<string>(LidCandidates);
            c.Presets = (int[])Presets.Clone();
            c.powerRules = new Dictionary<string,PowerRule>(powerRules);
            c.offsets = new Dictionary<string,int>(offsets);
            c.aliases = new Dictionary<string,string>(aliases);
            c.curves = new Dictionary<string,Curve>(curves);
            c.Individual = new Dictionary<string,int>(Individual);
            c.heldLevels = new List<string>(heldLevels);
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

        // Blackout is the master switch. A missing entry follows all enabled
        // global events and inherits the power mode, including on legacy profiles.
        internal PowerEvent PowerEvents(string id)
        {
            PowerRule rule;
            return id != null && powerRules.TryGetValue(id,out rule) ? rule.Events : PowerEvent.All;
        }

        internal int PowerMode(string id)
        {
            PowerRule rule;
            return id != null && powerRules.TryGetValue(id,out rule) ? rule.Mode : 0;
        }

        internal int EffectiveMode(string id)
        {
            int mode = PowerMode(id);
            return mode == 0 ? (Deep ? 5 : 4) : mode;
        }

        internal void SetPower(string id, PowerEvent events, int mode)
        {
            if (!ValidId(id) || events == PowerEvent.None || (events & ~PowerEvent.All) != 0 ||
                (mode != 0 && mode != 4 && mode != 5)) return;
            if (events == PowerEvent.All && mode == 0) powerRules.Remove(id);
            else powerRules[id] = new PowerRule { Events=events, Mode=mode };
        }

        internal string[] PowerRules()
        {
            return powerRules.Select(p => p.Key + "=" + (char)('0' + (int)p.Value.Events)
                + ":" + (char)('0' + p.Value.Mode)).ToArray();
        }

        internal int Offset(string id)
        {
            int value;
            return id != null && offsets.TryGetValue(id, out value) ? value : 0;
        }

        internal void SetIndividualLevel(string id, int level, bool hold=false)
        {
            if (!hold) heldLevels.Remove(id);
            else if (!Individual.ContainsKey(id)) heldLevels.Add(id);
            Individual[id]=level;
        }

        internal bool IsImplicitHold(string id)
        {
            return Source=="manual" && heldLevels.Contains(id);
        }

        internal void ClearIndividual()
        {
            Individual.Clear();
            heldLevels.Clear();
            BeforeIndividual=null;
        }

        internal void RemoveIndividual(string id)
        {
            if (!Individual.Remove(id)) return;
            heldLevels.Remove(id);
            if (Individual.Keys.Any(key=>!heldLevels.Contains(key))) return;
            // Ending the last temporary edit resumes the original source. An
            // explicit shared slider change clears the session without resuming.
            if (Source=="manual" && BeforeIndividual!=null) Source=BeforeIndividual;
            ClearIndividual();
        }

        internal const int MaxOffset=50;
        internal void SetOffset(string id, int offset)
        {
            if (!ValidId(id)) return;
            RemoveIndividual(id);
            if (offset == 0) offsets.Remove(id);
            else offsets[id] = Math.Max(-MaxOffset, Math.Min(MaxOffset, offset));
        }

        internal IEnumerable<KeyValuePair<string,int>> Offsets { get { return offsets; } }

        internal int Requested(string id,int level,string sourceId=null)
        {
            int local;
            if (Source == "manual" && id != null && Individual.TryGetValue(id, out local))
                return ClampLevel(id,local);
            return SharedTarget(id,level,sourceId);
        }

        internal int SharedTarget(string id,int level,string sourceId=null)
        {
            return ClampLevel(id,Calibrated(id,level,sourceId)+Offset(id));
        }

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

        internal bool FollowsLaptop(IEnumerable<Panel> panels)
        {
            return ActiveWorkspace == null && (Source == "auto" ||
                (ValidId(Source) && panels.Any(p => p.BuiltIn && p.Id == Source)));
        }

        internal bool Learn(IEnumerable<Panel> panels)
        {
            bool modified = false;
            bool firstSetup = Known.Count == 0 && Source == "auto" && Enabled;
            bool follow = FollowsLaptop(panels);
            // A pinned source can be missing from an early inventory. Defer
            // enrollment until its ID is confirmed to be a built-in display.
            bool missingSource = ValidId(Source) && !panels.Any(p => p.Id == Source);
            string source = follow ? Resolve(panels) : null;
            bool ready = ValidId(source) && panels.Any(p => p.Id == source && p.BuiltIn && p.Usable);
            foreach (Panel p in panels) {
                if (!ValidId(p.Id)) continue;
                bool discovered = Known.Add(p.Id);
                bool migrate = LidCandidates.Remove(p.Id);
                if (discovered || migrate) {
                    modified = true;
                    if (Lid && !p.BuiltIn) Blackout.Add(p.Id);
                }
                if (ActiveWorkspace != null || (!discovered && !SyncCandidates.Contains(p.Id))) continue;
                // A paused inventory may preselect a new receiver only when
                // following the laptop, just like a normal hot-plug.
                if (discovered && p.Usable && (firstSetup || (!Enabled && follow && !p.BuiltIn))) Linked.Add(p.Id);
                // WMI may become available after the first inventory. Remember
                // only this initial automatic selection so manual mode and the
                // laptop keys can later control the same pair. Never infer it
                // from Known alone: an unchecked laptop is a valid preference.
                if (p.BuiltIn && Source=="auto" && !Linked.Contains(p.Id) &&
                    (firstSetup || SyncCandidates.Contains(p.Id))) {
                    if (!Enabled || !ready || source!=p.Id) {
                        modified |= SyncCandidates.Add(p.Id);
                        continue;
                    }
                    modified |= Linked.Add(p.Id);
                }
                if ((follow || missingSource) && !p.BuiltIn && !Linked.Contains(p.Id)) {
                    if (!ready || !p.Usable) {
                        modified |= SyncCandidates.Add(p.Id);
                        continue;
                    }
                    modified |= Linked.Add(p.Id);
                }
                modified |= SyncCandidates.Remove(p.Id);
            }
            return modified;
        }

        internal string Resolve(IEnumerable<Panel> panels)
        {
            if (Source == Adaptive) {
                var first = panels.Where(IsCandidate).OrderByDescending(p=>p.BuiltIn).FirstOrDefault();
                return first == null ? Adaptive : first.Id;
            }
            if (Source != "auto") return Source;
            Panel[] builtins = panels.Where(p => p.BuiltIn && p.Usable).ToArray();
            return builtins.Length == 1 ? builtins[0].Id : "auto";
        }

        internal bool IsCandidate(Panel p)
        {
            return p.Usable && Linked.Contains(p.Id) && ValidId(p.Id);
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
                case "ThemeChoice": return Number(raw, fallback, 0, 2);
                case "FadeMs": return Number(raw, fallback, 0, 10000);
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
            return value == "manual" || value == Config.Adaptive || Config.ValidId(value) ? value : "auto";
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
            c.Shortcuts = ShortcutSet.Decode(get("Shortcuts") as string[]);
            c.ReadCalibration(get("Calibration") as string[]);
            c.ReadAutomation(get("Programs") as string[],get("Ranges") as string[]);
            c.ReadWorkspaces(get("Workspaces") as string[]);
            c.ReadWeekly(get("Weekly") as string[]);
            c.Source = Source(get("Source") as string);
            c.LastSource = get("LastSource") as string;
            c.TimerEnd = Ticks(get("TimerEnd"));
            c.PauseEnd = Ticks(get("PauseEnd"));
            c.ResumeIfDue(nowUtcTicks);
            var presets = get("Presets") as string[];
            if (presets != null && presets.Length == c.Presets.Length)
                for (int i = 0; i < presets.Length; i++) c.Presets[i] = Number(presets[i], c.Presets[i], 0, 100);
            foreach (string entry in get("PowerRules") as string[] ?? new string[0]) {
                if (entry == null || entry.Length != 68 || entry[64] != '=' || entry[66] != ':') continue;
                c.SetPower(entry.Substring(0,64),(PowerEvent)(entry[65]-'0'),entry[67]-'0');
            }
            foreach (string entry in get("Offsets") as string[] ?? new string[0]) {
                if (entry == null || entry.Length < 66 || entry.Length > 68 || entry[64] != '=') continue;
                int value = Number(entry.Substring(65), 0, -Config.MaxOffset, Config.MaxOffset);
                if (value != 0) c.SetOffset(entry.Substring(0, 64), value);
            }
            foreach (string entry in get("Aliases") as string[] ?? new string[0]) {
                if (entry == null || entry.Length < 65 || entry[64] != '=') continue;
                c.SetAlias(entry.Substring(0, 64), entry.Substring(65));
            }
            return c;
        }

        static string[] WriteOffsets(Config c)
        {
            return c.Offsets.Select(pair=>pair.Key+"="+pair.Value.ToString(CultureInfo.InvariantCulture)).ToArray();
        }

        internal static void Encode(Config c, Action<string,object> put,Action<string[],string[]> prepare=null)
        {
            c = c.BaseProfile();
            var curves=c.WriteCalibration();
            var offsets=WriteOffsets(c);
            if (prepare!=null) prepare(curves,offsets);
            foreach (FieldInfo f in Fields) {
                object value = f.GetValue(c);
                if (value is bool) put(f.Name, (bool)value ? 1 : 0);
                else if (value is int) put(f.Name, Setting(f, value));
                else if (value is HashSet<string>) put(f.Name, ((HashSet<string>)value).Where(Config.ValidId).ToArray());
            }
            put("Language", L.Setting(c.Language));
            put("Shortcuts", c.Shortcuts.Encode());
            put("Calibration", curves);
            put("Programs", c.WritePrograms());
            put("Ranges", c.WriteRanges());
            put("Workspaces", c.WriteWorkspaces());
            put("Weekly", c.WriteWeekly());
            put("Source", Source(c.Individual.Count > 0 && c.BeforeIndividual != null ? c.BeforeIndividual : c.Source));
            put("LastSource", c.LastSource);
            put("TimerEnd", Ticks(c.TimerEnd));
            put("PauseEnd", c.Enabled ? 0L : Ticks(c.PauseEnd));
            var presets = c.Presets != null && c.Presets.Length == Defaults.Presets.Length ? c.Presets : Defaults.Presets;
            put("Presets", presets.Select((n,i) => Number(n, Defaults.Presets[i], 0, 100)
                .ToString(CultureInfo.InvariantCulture)).ToArray());
            put("PowerRules", c.PowerRules());
            put("Offsets", offsets);
            put("Aliases", c.Aliases.Select(pair => pair.Key + "=" + pair.Value).ToArray());
        }

        // A measured curve and its adjustment are separate REG_MULTI_SZ values.
        // Keep only their before-images and fingerprints of the intended writes.
        // These digests detect corruption, not a malicious writer to this HKCU.
        static class CalibrationJournal
        {
            internal const string Key="CalibrationPendingV1";

            static bool Fits(object value,int width)
            {
                var rows=value as string[];
                return value==null || (rows!=null && rows.Length<=512 &&
                    rows.All(x=>!String.IsNullOrEmpty(x) && x.Length<=width && x.IndexOf('\0')<0));
            }

            static string Digest(IEnumerable<string> rows)
            {
                using (var hash=SHA256.Create())
                    return Convert.ToBase64String(hash.ComputeHash(Encoding.Unicode.GetBytes(String.Join("\0",rows))));
            }

            internal static string[] Create(object oldCurves,object oldOffsets,string[] curves,string[] offsets)
            {
                // Unsupported input is still repairable by the regular profile
                // encoder. Never copy unbounded or mistyped rows into a journal.
                if (!Fits(oldCurves,290) || !Fits(oldOffsets,68)) return null;
                if (!Fits(curves,290) || !Fits(offsets,68)) throw new System.IO.InvalidDataException();
                var before=oldCurves as string[];
                var adjustments=oldOffsets as string[];
                var rows=new List<string> {
                    (before==null ? -1 : before.Length).ToString(CultureInfo.InvariantCulture),
                    (adjustments==null ? -1 : adjustments.Length).ToString(CultureInfo.InvariantCulture),
                    Digest(curves),Digest(offsets)
                };
                if (before!=null) rows.AddRange(before);
                if (adjustments!=null) rows.AddRange(adjustments);
                rows.Add(Digest(rows));
                return rows.ToArray();
            }

            internal static Change Recover(object marker,object curves,object offsets)
            {
                var rows=marker as string[];
                if (rows==null || rows.Length<5 || rows.Length>1029 ||
                    rows.Any(x=>String.IsNullOrEmpty(x) || x.Length>290 || x.IndexOf('\0')>=0) ||
                    !Fits(curves,290) || !Fits(offsets,68)) return null;
                int n=Number(rows[0],-2,-1,512),m=Number(rows[1],-2,-1,512);
                if (n< -1 || m< -1 || rows.Length!=5+Math.Max(0,n)+Math.Max(0,m) ||
                    rows.Last()!=Digest(rows.Take(rows.Length-1))) return null;
                var prior=n<0 ? null : rows.Skip(4).Take(n).ToArray();
                var adjustments=m<0 ? null : rows.Skip(4+Math.Max(0,n)).Take(m).ToArray();
                bool oldCurves=Change.Exact(curves,prior),oldOffsets=Change.Exact(offsets,adjustments);
                // Both old, both committed, or an unrelated edit: use the live pair.
                if (oldCurves==oldOffsets || !Fits(adjustments,68)) return null;
                var written=(oldCurves ? offsets : curves) as string[];
                if (written==null || Digest(written)!=rows[oldCurves ? 3 : 2]) return null;
                var original=Decode(k=>k=="Calibration" ? prior : k=="Offsets" ? adjustments : null);
                if ((prior!=null && !prior.SequenceEqual(original.WriteCalibration())) ||
                    (adjustments!=null && !adjustments.SequenceEqual(WriteOffsets(original)))) return null;
                var previous=oldCurves ? adjustments : prior;
                return new Change { Name=oldCurves ? "Offsets" : "Calibration", Written=written.Clone(),
                    Prior=previous,Kind=previous==null ? RegistryValueKind.Unknown : RegistryValueKind.MultiString };
            }
        }

        internal sealed class Session
        {
            internal bool Conflicted { get; private set; }
            bool saving;
            Dictionary<string,object> snapshot;
            readonly List<Change> pending=new List<Change>();

            static object Stamp(string name,object value,Func<string,RegistryValueKind> kind)
            {
                if (value is Array) return ((Array)value).Clone();
                if (value is string && kind!=null) {
                    var type=kind(name);
                    if (type!=RegistryValueKind.String) return Tuple.Create(type,(string)value);
                }
                return value;
            }

            internal Config Load(Func<string,object> get,Func<string,RegistryValueKind> kind=null)
            {
                // Only profile values participate. The engine can independently
                // update pending power restores in the same registry key.
                const string key=CalibrationJournal.Key;
                var seen=new Dictionary<string,object>();
                foreach (string field in new[]{key,"Calibration","Offsets"})
                    seen[field]=Stamp(field,get(field),kind);
                pending.Clear();
                var repair=CalibrationJournal.Recover(seen[key],seen["Calibration"],seen["Offsets"]);
                if (repair!=null) {
                    // Load is read-only. Reuse the normal conditional undo on
                    // the next save, after checking the whole profile again.
                    seen[repair.Name]=repair.Prior;
                    pending.Add(repair);
                }
                var result=Decode(name=>{
                    if (name=="Calibration" || name=="Offsets") return seen[name];
                    object value=get(name);
                    seen[name]=Stamp(name,value,kind);
                    return value;
                });
                snapshot=seen;
                Conflicted=false;
                return result;
            }

            internal void Save(Config c,Func<string,object> get,Action<string,object> put,
                Action<string,object,RegistryValueKind> restore=null,Action publish=null,
                Func<string,RegistryValueKind> kind=null)
            {
                if (snapshot==null) throw new WriteConflictException(null);
                // The Windows mutex is recursive. A nested dispatcher tick
                // during publication must wait for the committed snapshot.
                if (saving) throw new TimeoutException();
                saving=true;
                try {
                    // Validate all fields before any write, even before retrying
                    // an undo. Never adopt another session's changes on error.
                    foreach (var field in snapshot) {
                        object live=Stamp(field.Key,get(field.Key),kind);
                        if (!Change.Exact(live,field.Value) &&
                            !pending.Any(p=>p.Name==field.Key && Change.Exact(live,p.Written)))
                            throw new WriteConflictException(null);
                    }
                    const string key=CalibrationJournal.Key;
                    var next=new Dictionary<string,object>(snapshot);
                    Action<string[]> mark=value=>{
                        if (!Change.Exact(Stamp(key,get(key),kind),snapshot[key])) throw new WriteConflictException(null);
                        var stamp=Stamp(key,value,null);
                        try {
                            if (value==null && restore!=null) restore(key,null,RegistryValueKind.Unknown);
                            else put(key,value);
                        } catch {
                            // A failed call can already have changed the value.
                            if (Change.Exact(get(key),stamp)) snapshot[key]=stamp;
                            throw;
                        }
                        snapshot[key]=stamp;
                    };
                    SaveChanges(c,get,(name,value)=>{
                        next[name]=Stamp(name,value,null);
                        put(name,value);
                    },restore,publish,kind,pending,(curves,offsets)=>{
                        object before=snapshot["Calibration"],adjustments=snapshot["Offsets"];
                        bool curveChange=!SameValue("Calibration",before,curves);
                        bool offsetChange=!SameValue("Offsets",adjustments,offsets);
                        if (!curveChange && !offsetChange) return;
                        var journal=curveChange && offsetChange && (before!=null || curves.Length!=0) &&
                            (adjustments!=null || offsets.Length!=0) ?
                            CalibrationJournal.Create(before,adjustments,curves,offsets) : null;
                        if (journal!=null) mark(journal);
                        // Retire a stale marker before a single edit, even if
                        // deleting the value was denied at the previous commit.
                        else if (snapshot[key]!=null) mark(new string[0]);
                    });
                    // Publication has succeeded. A stale record for a complete
                    // pair is harmless and cleanup cannot undo publication.
                    if (snapshot[key]!=null) {
                        try { mark(null); }
                        catch (Exception) { }
                    }
                    next[key]=snapshot[key];
                    snapshot=next;
                } catch (WriteConflictException) {
                    Conflicted=true;
                    snapshot=null;
                    throw;
                } finally { saving=false; }
            }
        }

        static readonly Session profile=new Session();
        internal static string SaveFailure(string fallback)
        {
            return profile.Conflicted ? L.Text("The profile changed. Your edits were not saved. Quit LumaPair from the tray and reopen it.") : fallback;
        }
        static void WithProfileLock(Action operation)
        {
            UserStoreLock.Run("Profile",delegate { operation(); return true; });
        }

        internal static Config Load()
        {
            Config result=null;
            WithProfileLock(delegate {
                using (var k = Registry.CurrentUser.OpenSubKey(AppKey))
                    result=k==null ? profile.Load(name=>null) :
                        profile.Load(name=>k.GetValue(name,null,RegistryValueOptions.DoNotExpandEnvironmentNames),k.GetValueKind);
            });
            return result;
        }

        static bool SameValue(string name, object stored, object value)
        {
            var next = value as string[];
            if (next == null) return Object.Equals(stored,value);
            var prior = stored as string[];
            if (prior == null || prior.Length != next.Length) return false;
            if (next.SequenceEqual(prior)) return true;
            // Presets and shortcuts are positional. The other arrays contain
            // unique display IDs or records keyed by ID, in enumeration order.
            return next.Length > 1 && name != "Presets" && name != "Shortcuts" &&
                name != "Workspaces" && name != "Weekly" &&
                new HashSet<string>(next,StringComparer.Ordinal).SetEquals(prior);
        }

        internal sealed class WriteConflictException : InvalidOperationException
        {
            internal WriteConflictException(Exception failure)
                : base("The stored profile changed. Restart LumaPair to reload it.",failure) { }
        }

        // Keep values, never open registry handles, across a failed calibration
        // and the next explicit attempt in the same editor.
        internal sealed class Change
        {
            internal string Name;
            internal object Prior, Written;
            internal RegistryValueKind Kind;

            internal static bool Exact(object live,object expected)
            {
                if (expected is byte[]) return live is byte[] && ((byte[])expected).SequenceEqual((byte[])live);
                var entries=expected as string[];
                return entries==null ? Object.Equals(live,expected) :
                    live is string[] && entries.SequenceEqual((string[])live);
            }

            internal bool Undo(Func<string,object> get,Func<string,RegistryValueKind> kind,
                Action<string,object,RegistryValueKind> restore)
            {
                object live=get(Name);
                if (Exact(live,Prior)) return true;
                // Enumeration order and type matter here. REG_EXPAND_SZ
                // and REG_SZ both read back as strings.
                if (!Exact(live,Written) || (Written is string && kind!=null && kind(Name)!=RegistryValueKind.String))
                    return false;
                restore(Name,Prior,Kind);
                return true;
            }
        }

        static void RollBack(Exception original,IEnumerable<Change> undo,Func<string,object> get,
            Func<string,RegistryValueKind> kind,Action<string,object,RegistryValueKind> restore,List<Change> pending)
        {
            var failures=new List<Exception>();
            bool conflict=false;
            foreach (var change in undo) {
                try { if (!change.Undo(get,kind,restore)) conflict=true; }
                catch (Exception first) {
                    try { if (!change.Undo(get,kind,restore)) conflict=true; }
                    catch (Exception second) {
                        failures.Add(first); failures.Add(second);
                        if (pending!=null) pending.Add(change);
                    }
                }
            }
            if (failures.Count!=0 && original!=null) failures.Insert(0,original);
            if (conflict) throw new WriteConflictException(failures.Count!=0 ? new AggregateException(failures) : original);
            if (failures.Count!=0) throw new AggregateException(failures);
        }

        internal static void SaveChanges(Config c, Func<string,object> get, Action<string,object> put,
            Action<string,object,RegistryValueKind> restore=null,Action publish=null,
            Func<string,RegistryValueKind> kind=null,List<Change> pending=null,Action<string[],string[]> prepare=null)
        {
            if (restore==null) restore=(name,value,type)=>put(name,value);
            if (pending!=null && pending.Count!=0) {
                var retry=pending.ToArray();
                pending.Clear();
                RollBack(null,retry,get,kind,restore,pending);
            }
            // Ordinary delayed saves also span multiple values. Capture each
            // original before calling put: a failure can follow a completed write.
            var undo=new Stack<Change>();
            try {
                Encode(c, (name,value) => {
                    object prior=get(name);
                    if (SameValue(name,prior,value)) return;
                    var entries=value as string[];
                    undo.Push(new Change { Name=name, Prior=prior, Written=entries==null ? value : entries.Clone(),
                        Kind=prior==null || kind==null ? RegistryValueKind.Unknown : kind(name) });
                    put(name,value);
                },prepare);
                if (publish!=null) publish();
            } catch (Exception failure) {
                RollBack(failure,undo,get,kind,restore,pending);
                throw;
            }
        }

        internal static void Save(Config c)
        {
            SaveAndPublish(c,null);
        }

        internal static void SaveAndPublish(Config c,Action publish)
        {
            WithProfileLock(delegate {
                using (var k = Registry.CurrentUser.CreateSubKey(AppKey))
                    profile.Save(c,name=>k.GetValue(name,null,RegistryValueOptions.DoNotExpandEnvironmentNames),
                        (name,value)=>k.SetValue(name,value,
                            value is long ? RegistryValueKind.QWord : RegistryValueKind.Unknown),
                        (name,prior,type)=>{
                            if (prior==null) k.DeleteValue(name,false);
                            else k.SetValue(name,prior,type);
                        },publish,k.GetValueKind);
            });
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
        internal string Foreground;
        internal Policy Decision;
        public bool Online { get { return Local && !Suspended; } }
    }

    [Flags]
    internal enum LimitCause { None=0, Battery=1, Schedule=2, Timer=4, Idle=8 }

    internal static class Rules
    {
        internal static bool Working(Config c, State s) { return s.Online && !s.Conflict && c.Enabled; }
        internal static bool KeepAwake(Config c, State s)
        {
            if (s.Decision != null) return s.Decision.Hold;
            return Working(c, s) && c.Lid && c.Hold && s.Lid == 0 && s.Supply == 1;
        }
        internal static PowerEvent ActivePower(Config c, State s)
        {
            // The service returns the lid and power readings used for its
            // decision. Lock and idle are already part of this same sample.
            if (!Working(c,s) || (s.Decision != null && !s.Decision.Blank)) return PowerEvent.None;
            int lid = s.Decision == null ? s.Lid : s.Decision.Lid;
            int supply = s.Decision == null ? s.Supply : s.Decision.Supply;
            PowerEvent active = PowerEvent.None;
            if (c.Lid && lid == 0 && (supply == 1 || (c.BatteryLid && supply == 0))) active |= PowerEvent.Lid;
            if (c.Lock && s.Locked) active |= PowerEvent.Lock;
            if (c.Idle && s.IdleSeconds >= c.Minutes * 60) active |= PowerEvent.Idle;
            return active;
        }
        internal static bool Sleeping(Config c, State s)
        {
            PowerEvent active = ActivePower(c,s);
            if (active == PowerEvent.None) return false;
            if (c.Blackout.Count == 0) return true; // Keep the legacy "select monitors" prompt.
            foreach (string id in c.Blackout) if ((active & c.PowerEvents(id)) != 0) return true;
            return false;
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
            return Target(c,s,source,id,Sleeping(c,s));
        }
        internal static int Target(Config c, State s, int source, string id, bool dark,string sourceId=null)
        {
            if (source < 0 || source > 100 || !Working(c, s) || s.Locked || s.Lid == 0 ||
                s.Display == 0 || s.Display == 2 || dark) return -1;
            source = c.Requested(id,source,sourceId);
            return Math.Min(source, s.Decision == null ? Cap(c,s) : s.Decision.Cap);
        }
        internal static int Cap(Config c, State s)
        {
            LimitCause ignored;
            return Cap(c,s,out ignored);
        }
        static void Limit(int value, LimitCause cause, ref int cap, ref LimitCause reasons)
        {
            if (value > cap || value == 100) return;
            reasons = value == cap ? reasons | cause : cause;
            cap = value;
        }
        internal static int Cap(Config c, State s, out LimitCause reasons)
        {
            int cap = 100;
            reasons = LimitCause.None;
            if (c.Battery && s.Supply == 0) Limit(c.BatteryCap,LimitCause.Battery,ref cap,ref reasons);
            if (c.Night && InPeriod(s.Hour,c.Start,c.End)) Limit(c.NightCap,LimitCause.Schedule,ref cap,ref reasons);
            if (c.TimerEnd > s.UtcTicks) Limit(c.TimerCap,LimitCause.Timer,ref cap,ref reasons);
            if (c.DimIdle && s.IdleSeconds >= c.DimMinutes * 60) Limit(c.DimCap,LimitCause.Idle,ref cap,ref reasons);
            return cap;
        }
        internal static bool CanWrite(Config c, Panel p, string sourceId, int target)
        {
            return target >= 0 && target <= 100 && p.Usable && Config.ValidId(p.Id) && p.Id != sourceId &&
                !(c.Source == "auto" && p.BuiltIn) &&
                c.Linked.Contains(p.Id) && p.Percent != target;
        }
        internal static bool CanBlank(Config c, Panel p)
        {
            return !p.BuiltIn && Config.ValidId(p.Id) && c.Blackout.Contains(p.Id);
        }
    }
}
