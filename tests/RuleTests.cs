using System;
using System.Collections.Generic;
using System.Linq;

namespace LumaPair
{
    internal static class RuleTests
    {
        internal static void Run(Action<bool, string> expect)
        {
            LidDefaults(expect);
            LaptopDiscovery(expect);
            var c = new Config { Enabled = false, Lid = true, BatteryLid = false, Hold = true, Lock = true, Idle = true, Minutes = 2 };
            var s = new State { Local = true, Lid = 0, Supply = 1, Display = 1, Hour = 14 };
            ExpectInactive(c, s, expect, "disabled");
            c.Enabled = true;
            s.Local = false;
            ExpectInactive(c, s, expect, "remote session");
            s.Local = true;
            s.Suspended = true;
            ExpectInactive(c, s, expect, "suspended");
            s.Suspended = false;
            s.Conflict = true;
            ExpectInactive(c, s, expect, "controller conflict");
            s.Conflict = false;
            expect(Rules.Working(c, s) && Rules.Sleeping(c, s) && Rules.KeepAwake(c, s),
                "closed lid on AC after conflict clears");
            c.Hold = false;
            expect(Rules.Sleeping(c, s) && !Rules.KeepAwake(c, s), "hold is optional");
            c.Hold = true;
            c.Lid = false;
            expect(!Rules.Sleeping(c, s) && !Rules.KeepAwake(c, s), "lid rule disabled");
            c.Lid = true;
            s.Supply = 0;
            expect(!Rules.Sleeping(c, s) && !Rules.KeepAwake(c, s) && Rules.Target(c, s, 65) == -1,
                "battery lid action can be disabled, brightness paused");
            c.BatteryLid = true;
            expect(Rules.Sleeping(c, s) && !Rules.KeepAwake(c, s), "battery lid never holds system awake");
            s.Supply = -1;
            expect(!Rules.Sleeping(c, s) && !Rules.KeepAwake(c, s), "unknown power source");
            s.Supply = 1;
            s.Lid = -1;
            expect(!Rules.Sleeping(c, s) && !Rules.KeepAwake(c, s), "unknown lid");

            s.Lid = 0;
            s.Locked = true;
            s.IdleSeconds = 120;
            expect(Rules.Sleeping(c, s), "closed, locked and idle");
            s.Lid = 1;
            expect(Rules.Sleeping(c, s) && !Rules.KeepAwake(c, s), "open lid releases only hold");
            s.Locked = false;
            expect(Rules.Sleeping(c, s) && Rules.Target(c, s, 65) == -1, "idle at exact threshold after unlock");
            s.IdleSeconds = 119;
            expect(!Rules.Sleeping(c, s) && Rules.Target(c, s, 65) == 65, "last trigger cleared");
            s.Locked = true;
            expect(Rules.Sleeping(c, s), "lock alone");
            c.Lock = false;
            expect(!Rules.Sleeping(c, s) && Rules.Target(c, s, 65) == -1, "locked without blackout");
            s.Locked = false;
            s.Display = 0;
            expect(Rules.Target(c, s, 65) == -1, "display off");
            s.Display = 2;
            expect(Rules.Target(c, s, 65) == -1, "display dimmed");
            s.Display = 1;
            expect(Rules.Target(c, s, -1) == -1 && Rules.Target(c, s, 101) == -1, "invalid brightness");
            expect(Rules.Target(c, s, 0) == 0 && Rules.Target(c, s, 100) == 100, "brightness endpoints");

            for (int hour = 0; hour < 24; ++hour)
            {
                expect(Rules.InPeriod(hour, 22, 7) == (hour <= 6 || hour >= 22), "overnight hour " + hour);
                expect(Rules.InPeriod(hour, 8, 15) == (hour >= 8 && hour <= 14), "daytime hour " + hour);
                expect(!Rules.InPeriod(hour, 8, 8), "empty period hour " + hour);
            }
            c.Night = c.Battery = true;
            c.Start = 22;
            c.End = 7;
            c.NightCap = 35;
            c.BatteryCap = 45;
            s.Supply = 0;
            s.Hour = 22;
            expect(Rules.Target(c, s, 65) == 35 && Rules.Target(c, s, 20) == 20, "night cap never raises brightness");
            c.BatteryCap = 25;
            expect(Rules.Target(c, s, 65) == 25, "stricter battery cap wins");
            s.Supply = 1;
            expect(Rules.Target(c, s, 65) == 35, "AC restores night cap");
            s.Hour = 7;
            expect(Rules.Target(c, s, 65) == 65, "leave night period");
            c.Start = c.End;
            expect(Rules.Target(c, s, 65) == 65, "equal hours disable night cap");

            SourcesAndPermissions(expect);
            OffsetsAndCaps(expect);
            Profile(expect);
            NamesAndShortcuts(expect);
            Pauses(expect);
        }

        static void LidDefaults(Action<bool,string> expect)
        {
            var laptop = new Panel { BuiltIn=true, Id=new string('a',64), Percent=60 };
            var desk = new Panel { Id=new string('b',64), Percent=35 };
            var later = new Panel { Id=new string('c',64), Percent=50 };
            var old = new Dictionary<string,object> {
                { "Enabled",0 }, { "Lid",0 }, { "BatteryLid",0 },
                { "Known",new[] { laptop.Id,desk.Id,later.Id } }, { "Blackout",new string[0] }
            };
            Func<Config> load = () => Prefs.Decode(k=>old.ContainsKey(k)?old[k]:null);
            var c = load();
            expect(!c.Enabled && c.Lid && c.BatteryLid && !c.Deep && !c.Hold && c.Blackout.Count==0,
                "old defaults migrate without resuming or guessing device types");
            var snapshot = c.Copy();
            expect(c.Learn(new[]{laptop,desk}) && c.Blackout.SetEquals(new[]{desk.Id}) &&
                c.Linked.Count==0 && snapshot.LidCandidates.Count==3, "only confirmed external devices migrate");
            c.Blackout.Remove(desk.Id);
            Prefs.Encode(c,(k,v)=>old[k]=v);
            c = load();
            expect(c.Learn(new[]{desk,later}) && c.Blackout.SetEquals(new[]{later.Id}),
                "migration survives restart and remembers a per-display opt-out");
            c.Blackout.Clear();
            c.Lid = c.BatteryLid = false;
            Prefs.Encode(c,(k,v)=>old[k]=v);
            c = load();
            expect(!c.Lid && !c.BatteryLid && !c.Learn(new[]{desk,later}) && c.Blackout.Count==0,
                "a new all-off profile does not migrate again");
            old.Remove("LidCandidates");
            old["Lock"]=1;
            expect(!load().Lid && !load().BatteryLid && load().Lock,"custom lock rule survives upgrade");
            old["Lock"]=0;
            old["Blackout"]=new[]{desk.Id};
            expect(!load().Lid && load().Blackout.SetEquals(new[]{desk.Id}),"preserve previous power selections");
            c = new Config();
            c.Learn(new[]{laptop,desk});
            c.Blackout.Remove(desk.Id);
            expect(c.Learn(new[]{later}) && c.Blackout.SetEquals(new[]{later.Id}) &&
                !c.Linked.Contains(later.Id),"hotplug enrolls only in lid control");
            c.Lid = false;
            expect(c.Learn(new[]{new Panel { Id=new string('d',64) }}) && c.Blackout.Count==1,
                "disabled lid does not enroll new monitors");
        }

        static void NamesAndShortcuts(Action<bool, string> expect)
        {
            string a = new string('a', 64), b = new string('b', 64);
            var data = new Dictionary<string,object> {
                { "Source", "manual" }, { "Linked", new[] { a } }, { "Offsets", new[] { a + "=15" } }
            };
            Func<string,object> get = key => data.ContainsKey(key) ? data[key] : null;
            Action<string,object> put = (key, value) => data[key] = value;
            Config c = Prefs.Decode(get);
            expect(!c.Hotkeys && c.LastSource == "auto" && c.Source == "manual" && c.PauseEnd == 0 &&
                c.Enabled && c.Alias(a) == "" && c.Offset(a) == 15, "1.0.2 manual profile has safe defaults");
            c.SetAlias(null, "bad");
            c.SetAlias("not an ID", "bad");
            expect(c.Alias(null) == "" && !c.Aliases.Any(), "invalid aliases have no effect");
            c.SetAlias(a, "  Ле\r\nвый\u2028\u2029 = \0HDMI\t  ");
            c.SetAlias(b, "Экран \U0001F4BB");
            expect(c.Alias(a) == "Левый = HDMI" && c.Alias(b) == "Экран \U0001F4BB" &&
                c.Linked.SetEquals(new[] { a }) && c.Blackout.Count == 0 && c.Known.Count == 0 &&
                c.Offset(a) == 15, "single-line names never change identity, offsets or permissions");
            c.Hotkeys = true;
            c.LastSource = b;
            Config copy = c.Copy();
            copy.SetAlias(a, "Changed");
            copy.SetAlias(b, null);
            expect(c.Alias(a) == "Левый = HDMI" && c.Alias(b).Length > 0 && copy.Alias(b) == "",
                "aliases copied independently");
            Prefs.Encode(c, put);
            Config restored = Prefs.Decode(get);
            expect(restored.Hotkeys && restored.Source == "manual" && restored.LastSource == b &&
                restored.Alias(a) == c.Alias(a) && restored.Alias(b) == c.Alias(b),
                "profile retains hotkeys, source, equals signs and supplementary characters");
            string prefix = new string('x', 30);
            restored.SetAlias(a, prefix + "\U0001F4BB!");
            expect(restored.Alias(a) == prefix + "\U0001F4BB", "complete UTF-16 pair at length limit");
            restored.SetAlias(a, prefix + "x\U0001F4BB!");
            expect(restored.Alias(a) == prefix + "x", "never split a surrogate pair at length limit");
            restored.SetAlias(a, "\uDC00x\uD800y\uD800");
            expect(restored.Alias(a) == "xy", "discard unpaired surrogates");
            restored.SetAlias(a, "  \t\n ");
            restored.SetAlias(b, "");
            restored.LastSource = "manual";
            restored.Hotkeys = false;
            Prefs.Encode(restored, put);
            expect(restored.LastSource == "auto" && ((string[])data["Aliases"]).Length == 0 && (string)data["LastSource"] == "auto" &&
                !Prefs.Decode(get).Hotkeys, "clear aliases and never save manual as a return source");
            data["LastSource"] = "manual";
            data["Aliases"] = new[] { null, "bad", a + "-bad", b + "=Test\n" + new string('x', 50) };
            data["Hotkeys"] = 2;
            restored = Prefs.Decode(get);
            expect(!restored.Hotkeys && restored.LastSource == "auto" && restored.Alias(a) == "" &&
                restored.Alias(b) == "Test" + new string('x', 28), "validate imported names and shortcut settings");
        }

        static void Pauses(Action<bool, string> expect)
        {
            long now = new DateTime(2030, 1, 1, 23, 58, 0, DateTimeKind.Utc).Ticks + 1;
            long due = now + 5 * TimeSpan.TicksPerMinute;
            var data = new Dictionary<string,object>();
            Func<string,object> get = key => data.ContainsKey(key) ? data[key] : null;
            Action<string,object> put = (key, value) => data[key] = value;
            var c = new Config { TimerEnd = due + 1, TimerCap = 25 };
            var s = new State { Local = true, Lid = 1, Display = 1, UtcTicks = now };
            c.PauseFor(5, now);
            expect(!c.Enabled && c.PauseEnd == due && !c.ResumeIfDue(due - 1) && Rules.Target(c, s, 75) == -1,
                "timed pause disables synchronization until its UTC deadline");
            Prefs.Encode(c, put);
            Config restored = Prefs.Decode(get, due - 1);
            expect(data["PauseEnd"] is long && !restored.Enabled && restored.PauseEnd == due,
                "restart before expiry preserves exact deadline across midnight");
            s.UtcTicks = due;
            expect(restored.ResumeIfDue(due) && restored.Enabled && restored.PauseEnd == 0 &&
                !restored.ResumeIfDue(due) && Rules.Target(restored, s, 75) == 25,
                "resume once at deadline without cancelling the independent brightness timer");
            restored = Prefs.Decode(get, due + 1);
            expect(restored.Enabled && restored.PauseEnd == 0 && !restored.ResumeIfDue(due + 1),
                "restart after expiry restores running state");
            Prefs.Encode(restored, put);
            expect((long)data["PauseEnd"] == 0 && (int)data["Enabled"] == 1, "save cleared pause after expiry");
            c.PauseFor(0, now);
            Prefs.Encode(c, put);
            restored = Prefs.Decode(get, due + 1);
            expect(!restored.Enabled && restored.PauseEnd == 0 && !restored.ResumeIfDue(DateTime.MaxValue.Ticks),
                "indefinite manual pause replaces timed pause");
            data.Remove("PauseEnd");
            expect(!Prefs.Decode(get, now).Enabled, "legacy disabled profile stays paused");
            data["PauseEnd"] = Int64.MaxValue;
            restored = Prefs.Decode(get, now);
            expect(!restored.Enabled && restored.PauseEnd == 0, "invalid deadline cannot activate automation");
            c.PauseFor(5, now);
            c.Enabled = true;
            Prefs.Encode(c, put);
            expect((long)data["PauseEnd"] == 0 && !c.ResumeIfDue(now) && c.PauseEnd == 0,
                "manual resume neutralizes obsolete deadline");
            c.PauseFor(Int32.MaxValue, DateTime.MaxValue.Ticks - 1);
            expect(c.PauseEnd == DateTime.MaxValue.Ticks, "pause deadline cannot overflow valid UTC ticks");
        }

        static void OffsetsAndCaps(Action<bool, string> expect)
        {
            string a = new string('a', 64), b = new string('b', 64);
            var c = new Config();
            var s = new State { Local = true, Display = 1, Lid = 1, Supply = 1, Hour = 13, UtcTicks = 100 };
            c.SetOffset(a, 15);
            c.SetOffset(b, -10);
            c.SetOffset("bad", 20);
            expect(c.Offset(null) == 0 && c.Offset("bad") == 0 && c.Linked.Count == 0 && c.Blackout.Count == 0,
                "offsets do not grant permissions or accept invalid IDs");
            expect(Rules.Target(c, s, 50) == 50 && Rules.Target(c, s, 50, a) == 65 &&
                Rules.Target(c, s, 50, b) == 40, "each destination gets its own offset");
            expect(Rules.Target(c, s, 95, a) == 100 && Rules.Target(c, s, 5, b) == 0,
                "offsets saturate at physical endpoints");
            expect(Rules.Target(c, s, -1, a) == -1 && Rules.Target(c, s, 101, b) == -1,
                "offset cannot make an invalid source usable");
            c.TimerEnd = 101;
            expect(Rules.Target(c, s, 20, a) == 25 && Rules.Target(c, s, 30, b) == 20 &&
                Rules.Target(c, s, 18) == 18, "active timer caps adjusted levels without raising them");
            s.UtcTicks = 101;
            expect(Rules.Target(c, s, 20, a) == 35, "timer expires exactly at the UTC deadline");
            s.IdleSeconds = 180;
            expect(Rules.Target(c, s, 65) == 65, "idle dimming is opt-in");
            c.DimIdle = true;
            s.IdleSeconds = 179;
            expect(Rules.Target(c, s, 65) == 65, "no premature dimming");
            s.IdleSeconds = 180;
            expect(!Rules.Sleeping(c, s) && Rules.Target(c, s, 65) == 20 && Rules.Target(c, s, 12, a) == 20 &&
                Rules.Target(c, s, 25, b) == 15, "dim at threshold using adjusted brightness");
            c.TimerEnd = 200;
            c.TimerCap = 18;
            c.Night = c.Battery = true;
            c.NightCap = 17;
            c.BatteryCap = 16;
            s.Hour = 23;
            s.Supply = 0;
            expect(Rules.Target(c, s, 27, a) == 16, "battery cap combines with dim, timer and night caps");
            s.Supply = 1;
            expect(Rules.Target(c, s, 27, a) == 17, "night cap after reconnecting power");
            s.Hour = 8;
            expect(Rules.Target(c, s, 27, a) == 18, "timer still active after night period");
            s.UtcTicks = 210;
            expect(Rules.Target(c, s, 27, a) == 20, "idle dimming survives timer expiry");
            c.Idle = true;
            s.IdleSeconds = c.Minutes * 60;
            expect(Rules.Sleeping(c, s) && Rules.Target(c, s, 27, a) == -1, "idle blackout takes precedence");
            s.IdleSeconds = 0;
            expect(Rules.Target(c, s, 27, a) == 42, "user activity restores corrected brightness");
            c.Enabled = false;
            c.TimerEnd = 300;
            expect(Rules.Target(c, s, 27, a) == -1, "pause wins over timer and offset");
            c.SetOffset(a, Int32.MaxValue);
            c.SetOffset(b, Int32.MinValue);
            expect(c.Offset(a) == 50 && c.Offset(b) == -50, "offset limits");
            c.SetOffset(a, 0);
            expect(c.Offset(a) == 0 && c.Offset(b) == -50, "reset just one offset");
        }

        static void Profile(Action<bool, string> expect)
        {
            string a = new string('a', 64), b = new string('b', 64);
            int[] defaults = { 10, 35, 65, 90 };
            var data = new Dictionary<string,object> {
                { "Enabled", 0 }, { "Source", "manual" }, { "Manual", 40 }, { "Linked", new[] { a } },
                { "Blackout", new[] { b } }, { "Known", new[] { a, b } }, { "Restore", new[] { b } }
            };
            Func<string,object> get = key => data.ContainsKey(key) ? data[key] : null;
            Action<string,object> put = (key, value) => data[key] = value;
            Config c = Prefs.Decode(get);
            expect(!c.Enabled && c.Source == "manual" && c.Manual == 40 && c.Linked.SetEquals(new[] { a }) &&
                c.Blackout.SetEquals(new[] { b }) && c.Known.Count == 2, "1.0.1 profile preserves pause and choices");
            expect(c.Presets.SequenceEqual(defaults) && c.Step == 5 && !c.DimIdle && c.DimMinutes == 3 &&
                c.DimCap == 20 && c.TimerMinutes == 15 && c.TimerCap == 25 && c.TimerEnd == 0 && c.Offset(a) == 0,
                "missing new settings use defaults with no active timer");
            c.Presets = new[] { 0, 23, 71, 100 };
            c.Step = 7;
            c.DimIdle = true;
            c.DimMinutes = 1;
            c.DimCap = 100;
            c.TimerMinutes = 45;
            c.TimerCap = 1;
            c.TimerEnd = new DateTime(2030, 4, 5, 21, 45, 0, DateTimeKind.Utc).Ticks + 1;
            c.SetOffset(a, -50);
            c.SetOffset(b, 50);
            Config copy = c.Copy();
            copy.Presets[0] = 99;
            copy.SetOffset(a, 0);
            expect(c.Presets[0] == 0 && c.Offset(a) == -50, "presets and offsets are deep copied");
            Prefs.Encode(c, put);
            expect(data["TimerEnd"] is long && ((string[])data["Restore"]).Single() == b,
                "64-bit deadline and independent restore record");
            Config saved = Prefs.Decode(get);
            expect(saved.Presets.SequenceEqual(c.Presets) && saved.Step == 7 && saved.DimIdle && saved.DimMinutes == 1 &&
                saved.DimCap == 100 && saved.TimerMinutes == 45 && saved.TimerCap == 1 && saved.TimerEnd == c.TimerEnd &&
                saved.Offset(a) == -50 && saved.Offset(b) == 50 && !saved.Enabled, "new settings round trip in memory");
            c.SetOffset(a, 0);
            c.SetOffset(b, 0);
            c.TimerEnd = 0;
            Prefs.Encode(c, put);
            saved = Prefs.Decode(get);
            expect(saved.Offset(a) == 0 && saved.Offset(b) == 0 && saved.TimerEnd == 0, "cleared offsets and cancelled timer persist");
            data["Presets"] = new[] { "-1", "42", "bad", "101" };
            data["Offsets"] = new[] { "bad", null, a + "=51", b + "=-51", new string('z', 64) + "=20" };
            data["TimerEnd"] = Int64.MaxValue;
            data["TimerMinutes"] = Int32.MaxValue;
            data["TimerCap"] = 101;
            data["DimIdle"] = 2;
            data["DimMinutes"] = 0;
            data["DimCap"] = -1;
            data["Step"] = 0;
            saved = Prefs.Decode(get);
            expect(saved.Presets.SequenceEqual(new[] { 10, 42, 65, 90 }) && !saved.Offsets.Any(),
                "reject corrupt offset entries and invalid individual presets");
            expect(saved.TimerEnd == 0 && saved.TimerMinutes == 15 && saved.TimerCap == 25 && !saved.DimIdle &&
                saved.DimMinutes == 3 && saved.DimCap == 20 && saved.Step == 5, "invalid values never activate new rules");
            data["Presets"] = new[] { "5", "10" };
            data["TimerEnd"] = -1L;
            saved = Prefs.Decode(get);
            expect(saved.Presets.SequenceEqual(defaults) && saved.TimerEnd == 0, "invalid preset count or negative timestamp");
        }

        static void ExpectInactive(Config c, State s, Action<bool, string> expect, string reason)
        {
            expect(!Rules.Working(c, s) && !Rules.Sleeping(c, s) && !Rules.KeepAwake(c, s), reason);
            var awake = new State { Local = s.Local, Suspended = s.Suspended, Conflict = s.Conflict,
                Lid = 1, Supply = 1, Display = 1 };
            expect(Rules.Target(c, awake, 65) == -1, reason + " blocks brightness");
        }

        static void LaptopDiscovery(Action<bool, string> expect)
        {
            var laptop = new Panel { Id = new string('a',64), BuiltIn = true, Percent = 65 };
            var desk = new Panel { Id = new string('b',64), Percent = 12 };
            var other = new Panel { Id = new string('c',64), Percent = 90 };
            var pair = new[] { laptop,desk };
            foreach (var source in new[] { "auto", laptop.Id }) {
                var c = new Config { Source = source, Lid = false };
                c.Learn(new[] { laptop });
                expect(c.Learn(pair) && c.Linked.Contains(desk.Id) && c.Blackout.Count == 0 &&
                    !c.Learn(pair) && c.Source == source, "a new receiver follows the laptop exactly once");
                c.Linked.Remove(desk.Id);
                c.Learn(new[] { laptop });
                expect(c.Learn(new[] { laptop,desk,other }) && !c.Linked.Contains(desk.Id) &&
                    c.Linked.Contains(other.Id), "adding another receiver preserves a deliberate opt-out");
            }
            foreach (var source in new[] { "manual", Config.Adaptive, other.Id }) {
                var c = new Config { Source = source };
                c.Learn(new[] { laptop,other });
                c.Learn(new[] { laptop,desk,other });
                expect(c.Linked.Count == 0 && c.SyncCandidates.Count == 0 && c.Source == source,
                    "do not change receiver selection in another mode " + source);
            }
            var workspace = new Config();
            var layout = Workspace.Create("Work","auto",60,true,new[] { laptop.Id,desk.Id },new[] { laptop.Id });
            expect(workspace.StoreWorkspace(null,layout) && workspace.SwitchWorkspace(pair) &&
                workspace.Learn(pair) && workspace.Linked.SetEquals(new[] { laptop.Id }) &&
                workspace.SyncCandidates.Count == 0, "saved workspace controls its own receivers");

            var pending = new Config();
            pending.Learn(new[] { laptop });
            desk.Error = "DDC not ready";
            expect(pending.Learn(pair) && !pending.Learn(pair) && !pending.Linked.Contains(desk.Id) &&
                pending.SyncCandidates.SetEquals(new[] { desk.Id }), "unreadable receiver waits without joining");
            var data = new Dictionary<string,object>();
            Prefs.Encode(pending,(key,value) => data[key]=value);
            var restored = Prefs.Decode(key => data.ContainsKey(key) ? data[key] : null);
            var copy = restored.Copy();
            desk.Error = null;
            expect(restored.Learn(pair) && restored.Linked.Contains(desk.Id) && restored.SyncCandidates.Count == 0 &&
                copy.SyncCandidates.Contains(desk.Id) && !copy.Linked.Contains(desk.Id),
                "pending discovery survives restart and is isolated between revisions");
            restored.Linked.Remove(desk.Id);
            expect(!restored.Learn(pair) && !restored.Linked.Contains(desk.Id),
                "recovered receiver cannot undo a later explicit opt-out");
            copy.Source = "manual";
            copy.Learn(pair);
            copy.Source = "auto";
            expect(!copy.Learn(pair) && !copy.Linked.Contains(desk.Id),
                "manual receiver selection supersedes pending discovery");

            // Windows can enumerate the built-in panel before its WMI
            // brightness provider is ready on the very first run.
            var delayed=new Config();
            laptop.Percent=-1;
            expect(delayed.Learn(pair) && !delayed.Learn(pair) && delayed.Linked.SetEquals(new[]{desk.Id}) &&
                delayed.SyncCandidates.SetEquals(new[]{laptop.Id}),"first WMI reading is still pending");
            data.Clear();
            Prefs.Encode(delayed,(key,value)=>data[key]=value);
            var resumed=Prefs.Decode(key=>data.ContainsKey(key) ? data[key] : null);
            var imported=ProfileFile.Decode(ProfileFile.Encode(delayed),new Config());
            laptop.Percent=65;
            expect(resumed.Learn(pair) && !resumed.Learn(pair) && resumed.SyncCandidates.Count==0 &&
                resumed.Linked.SetEquals(new[]{laptop.Id,desk.Id}) && resumed.Resolve(pair)==laptop.Id,
                "late first WMI reading joins the original pair once, including after restart");
            resumed.Source="manual";
            expect(Rules.CanWrite(resumed,laptop,"manual",44) && Rules.CanWrite(resumed,desk,"manual",44) &&
                resumed.IsCandidate(laptop),"manual slider and key handoff include the recovered laptop");
            resumed.Linked.Remove(laptop.Id);
            resumed.Source="auto";
            data.Clear();
            Prefs.Encode(resumed,(key,value)=>data[key]=value);
            resumed=Prefs.Decode(key=>data.ContainsKey(key) ? data[key] : null);
            expect(!resumed.Learn(pair) && !resumed.Linked.Contains(laptop.Id) &&
                !imported.Learn(pair) && !imported.Linked.Contains(laptop.Id),
                "a saved opt-out and a portable profile never revive local WMI discovery");
            var manual=delayed.Copy();
            manual.Source="manual";
            expect(manual.Learn(pair) && !manual.Linked.Contains(laptop.Id) && manual.SyncCandidates.Count==0,
                "manual source cancels pending laptop discovery");
            manual.Source="auto";
            expect(!manual.Learn(pair) && !manual.Linked.Contains(laptop.Id),
                "switching back to automatic does not undo manual selection");
            delayed.Enabled=false;
            expect(!delayed.Learn(pair) && !delayed.Linked.Contains(laptop.Id) &&
                delayed.SyncCandidates.Contains(laptop.Id),"pause defers the first laptop selection");
            delayed.Enabled=true;
            expect(delayed.Learn(pair) && delayed.Linked.Contains(laptop.Id),"resume completes the initial selection");

            foreach (var source in new[] { "auto", laptop.Id, "manual", Config.Adaptive, other.Id }) {
                var paused = new Config { Source=source,Enabled=false };
                paused.Learn(new[] { laptop,other });
                paused.Learn(new[] { laptop,other,desk });
                bool expected = source=="auto" || source==laptop.Id;
                expect(!paused.Enabled && paused.Source==source && paused.Linked.Contains(desk.Id)==expected &&
                    !paused.SyncCandidates.Any(),"paused discovery respects the selected source "+source);
                paused.Linked.Remove(desk.Id);
                paused.Learn(new[] { laptop,other });
                paused.Enabled=true;
                paused.Learn(new[] { laptop,other,desk });
                expect(!paused.Linked.Contains(desk.Id),"resume respects an opt-out made while paused");
            }
            foreach (bool enabled in new[] { true,false })
            foreach (var pinned in new[] { laptop,other }) {
                var late = new Config { Source=pinned.Id,Enabled=enabled };
                late.Learn(new[] { pinned });
                expect(late.Learn(new[] { desk }) && !late.Learn(new[] { desk }) &&
                    late.SyncCandidates.SetEquals(new[] { desk.Id }) && !late.Linked.Any(),
                    "wait until a missing pinned source can be identified");
                var both = new[] { desk,pinned };
                expect(late.Learn(both) && late.Source==pinned.Id && !late.SyncCandidates.Any() &&
                    late.Linked.Contains(desk.Id)==pinned.BuiltIn,
                    "enroll a waiting receiver only for a pinned built-in source");
                late.Linked.Remove(desk.Id);
                late.Learn(new[] { desk });
                late.Learn(both);
                expect(!late.Linked.Any() && !late.SyncCandidates.Any(),
                    "a disappearing pinned source cannot undo a receiver opt-out");
            }

            var ambiguous = new Config();
            ambiguous.Learn(new[] { laptop });
            other.BuiltIn = true;
            ambiguous.Linked.Add(other.Id);
            string unresolved = ambiguous.Resolve(new[] { laptop,other });
            expect(!Rules.CanWrite(ambiguous,laptop,unresolved,35) && !Rules.CanWrite(ambiguous,other,unresolved,35),
                "automatic rule levels cannot write either ambiguous built-in display");
            laptop.Percent = -1;
            expect(ambiguous.Learn(pair) && !ambiguous.Linked.Contains(desk.Id),
                "late WMI defers new receivers");
            laptop.Percent = 47;
            expect(ambiguous.Learn(pair) && ambiguous.Linked.Contains(desk.Id),
                "the first valid laptop reading enables a waiting receiver");
        }

        static void SourcesAndPermissions(Action<bool, string> expect)
        {
            var laptop = new Panel { Id = new string('a', 64), BuiltIn = true, Percent = 75 };
            var desk = new Panel { Id = new string('b', 64), Percent = 20 };
            var extra = new Panel { Id = new string('c', 64), Percent = 30 };
            var other = new Panel { Id = new string('d', 64), BuiltIn = true, Percent = 55 };
            var failed = new Panel { Id = new string('e', 64), Percent = 20, Error = "unavailable" };
            var invalid = new Panel { Id = "invalid", Percent = 25 };
            var initial = new[] { laptop, desk, failed, invalid };
            var fresh = new Config();
            expect(fresh.Enabled && fresh.Source == "auto" && fresh.Learn(initial) &&
                fresh.Linked.SetEquals(new[] {laptop.Id,desk.Id}), "new profile starts enabled with initial usable screens");
            expect(!Rules.CanWrite(fresh,laptop,fresh.Resolve(initial),42) &&
                Rules.CanWrite(fresh,desk,fresh.Resolve(initial),42),"auto source is read-only");
            fresh.Source = "manual";
            expect(Rules.CanWrite(fresh,laptop,"manual",42) && Rules.CanWrite(fresh,desk,"manual",42),
                "manual mode on a fresh profile reaches both screens");
            var c = new Config { Enabled = false, Lid = false };
            expect(c.Resolve(initial) == laptop.Id, "automatic built-in source");
            expect(c.Resolve(new[] { desk }) == "auto", "no built-in source");
            expect(c.Resolve(new[] { laptop, other }) == "auto", "ambiguous built-in source");
            other.Percent = -1;
            expect(c.Resolve(new[] { laptop, other }) == laptop.Id, "ignore unreadable source");
            expect(c.Learn(initial) && !c.Learn(initial), "learning is idempotent");
            expect(c.Linked.SetEquals(new[] { desk.Id }) && !c.Known.Contains(invalid.Id),
                "only usable external displays preselected while disabled");
            expect(!Rules.CanBlank(c, desk), "linking does not grant blackout");

            c.Enabled = true;
            c.Source = "manual";
            c.Manual = 60;
            string source = c.Resolve(initial);
            expect(source == "manual" && Rules.CanWrite(c, desk, source, c.Manual), "manual source");
            expect(!Rules.CanWrite(c, desk, source, desk.Percent), "skip unchanged brightness");
            expect(!Rules.CanWrite(c, desk, source, -1) && !Rules.CanWrite(c, desk, source, 101),
                "reject invalid target");
            c.Source = desk.Id;
            expect(c.Resolve(initial) == desk.Id && !Rules.CanWrite(c, desk, c.Resolve(initial), 60),
                "explicit source cannot write to itself");
            c.Source = "manual";
            c.Linked.Add(failed.Id);
            expect(!Rules.CanWrite(c, failed, source, 60), "failed display cannot receive brightness");

            expect(c.Learn(new[] { extra }) && c.Known.Contains(extra.Id) && !c.Linked.Contains(extra.Id) &&
                !Rules.CanWrite(c, extra, source, 60) && !Rules.CanBlank(c, extra), "hotplug grants no permissions");
            c.Enabled = false;
            c.Linked.Remove(desk.Id);
            expect(!c.Learn(new[] { desk, extra }) && !c.Linked.Contains(desk.Id) && !c.Linked.Contains(extra.Id),
                "reconnection preserves opt-outs");
            c.Enabled = true;
            c.Blackout.UnionWith(new[] { laptop.Id, extra.Id, invalid.Id });
            expect(!Rules.CanBlank(c, laptop) && !Rules.CanBlank(c, invalid), "blackout excludes internal and invalid IDs");
            expect(Rules.CanBlank(c, extra) && !Rules.CanWrite(c, extra, source, 60), "blackout is independent");
            Config copy = c.Copy();
            copy.Linked.Add(extra.Id);
            copy.Blackout.Clear();
            copy.Known.Clear();
            expect(!c.Linked.Contains(extra.Id) && c.Blackout.Contains(extra.Id) && c.Known.Contains(extra.Id),
                "permission changes in a copy stay isolated");
        }
    }
}
