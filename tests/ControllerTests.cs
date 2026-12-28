using System;
using System.Collections.Generic;
using System.Linq;

namespace LumaPair
{
    internal static partial class ControllerTests
    {
        // All I/O methods are overridden. Scans, controller state and the
        // simulated persistent restore list must never share mutable objects.
        sealed class Fake : Devices
        {
            internal readonly Panel Laptop = new Panel { Id = new string('a', 64), BuiltIn = true, Percent = 70 };
            internal readonly Panel Desk = new Panel { Id = new string('b', 64), Percent = 25 };
            internal readonly Panel Spare = new Panel { Id = new string('c', 64), Percent = 10 };
            internal readonly List<int> Levels = new List<int>(), Modes = new List<int>();
            internal readonly List<string> PowerTargets = new List<string>();
            internal readonly List<bool> Holds = new List<bool>();
            internal readonly Config C;
            internal readonly State S = new State { Local = true, Supply = 1, Lid = 1, Display = 1, Hour = 12 };
            internal HashSet<string> Saved = new HashSet<string>();
            internal Controller Loop;
            internal int Scans, Reads, ExternalReads, Checks, Saves, PowerState = 4;
            internal bool CancelScan, CancelExternal;
            internal bool ScanTimeout, WriteTimeout, PowerTimeout, SaveFailure, Unsafe, MissingDesk, EmptyScan, HoldFailure;
            internal string Refusal = "";

            internal Fake(Config config)
            {
                C = config;
                Restart();
            }

            internal Fake() : this(new Config { Enabled = true, Lid = true, BatteryLid = false, Hold = true,
                Lock = true, Idle = true, Minutes = 1, Start = 22, End = 7, NightCap = 30, BatteryCap = 40 })
            {
                C.Linked.Add(Desk.Id);
                C.Blackout.Add(Desk.Id);
            }

            internal void Restart() { Loop = new Controller(this, new HashSet<string>(Saved)); }
            internal View At(long ms, bool scan = false, bool changed = false, bool stale = false)
            {
                return Loop.Step(C, S, ms, scan, changed, () => stale);
            }

            internal override List<Panel> Scan()
            {
                ++Scans;
                if (CancelScan) throw new OperationCanceledException();
                if (ScanTimeout) throw new TimeoutException();
                if (EmptyScan) return new List<Panel>();
                var result = new List<Panel> { Laptop.Copy() };
                if (!MissingDesk) result.Add(Desk.Copy());
                result.Add(Spare.Copy());
                return result;
            }

            internal override int Read(string id)
            {
                ++Reads;
                Unsafe |= id != Laptop.Id;
                return Laptop.Percent;
            }

            internal override int ReadExternal(string id)
            {
                ++ExternalReads;
                if (CancelExternal) throw new OperationCanceledException();
                Unsafe |= id != Spare.Id;
                return Spare.Percent;
            }

            bool SelectedExternal(string id)
            {
                return (id == Desk.Id || id == Spare.Id) && C.Blackout.Contains(id);
            }

            internal override int CheckPower(string id)
            {
                ++Checks;
                Unsafe |= !SelectedExternal(id) || !Saved.Contains(id);
                return PowerState;
            }

            internal override Panel Set(string id, int level)
            {
                Panel target = id == Desk.Id ? Desk : id == Spare.Id ? Spare : id == Laptop.Id ? Laptop : null;
                Unsafe |= target == null || !C.Linked.Contains(id) || Saved.Contains(id) ||
                    id == C.Source || (C.Source == "auto" && id == Laptop.Id);
                Levels.Add(level);
                if (WriteTimeout) throw new TimeoutException();
                if (target == null) throw new InvalidOperationException();
                target.Percent = level;
                return target.Copy();
            }

            internal override string Power(string id, int mode)
            {
                Unsafe |= id == Laptop.Id || !Saved.Contains(id) || (mode != 1 && !SelectedExternal(id));
                PowerTargets.Add(id);
                Modes.Add(mode);
                if (PowerTimeout) throw new TimeoutException();
                return Refusal;
            }

            internal override void Save(HashSet<string> pending)
            {
                if (SaveFailure) throw new InvalidOperationException();
                ++Saves;
                Saved = new HashSet<string>(pending);
            }

            internal override bool Hold(bool value) { Holds.Add(value); return !HoldFailure; }
        }

        internal static void Run(Action<bool, string> expect)
        {
            Brightness(expect);
            Offsets(expect);
            IndividualLevels(expect);
            TimedLimits(expect);
            Reconnect(expect);
            InterruptedPower(expect);
            DefaultLid(expect);
            LidOptOut(expect);
            LidTransitions(expect);
            WakeLoop(expect);
            LidStartup(expect);
            Blackout(expect);
            DisplayPower(expect);
            Restore(expect);
            Failures(expect);
            Cadence(expect);
            InterruptReadsAndSaveBattery(expect);
            Recheck(expect);
        }

        static void Reconnect(Action<bool, string> expect)
        {
            var f = new Fake();
            f.At(0);
            f.C.Source = f.Spare.Id;
            f.Spare.Percent = 82;
            f.At(100, stale:true);
            f.At(200);
            expect(f.ExternalReads == 1 && f.Levels.SequenceEqual(new[] { 70, 82 }),
                "cancelled source switch cannot reuse a cached receiver reading");

            f.C.Linked.Remove(f.Desk.Id);
            f.At(300);
            f.Desk.Percent = 17; // adjusted with the monitor's own controls
            f.C.Linked.Add(f.Desk.Id);
            f.At(400);
            expect(f.Desk.Percent == 82 && !f.Unsafe, "relink checks the actual level despite a cached command");

            f = new Fake { EmptyScan = true };
            expect(f.At(0).Level < 0 && f.Levels.Count == 0, "empty inventory cannot supply brightness");
            f.EmptyScan = false;
            f.At(3999);
            expect(f.Scans == 1, "empty inventory retry is bounded");
            f.At(4000);
            expect(f.Scans == 2 && f.Desk.Percent == 70, "recover transient empty desktop without waiting 90 seconds");

            f = new Fake();
            f.Laptop.Percent = -1;
            f.At(0);
            f.Laptop.Percent = 64;
            f.At(4000);
            expect(f.Desk.Percent == 64 && f.Scans == 2, "retry initial WMI failure on an unlinked source");
            f.C.Enabled = false;
            f.C.Linked.Clear();
            f.At(4100);
            f.C.Linked.Add(f.Desk.Id);
            f.Laptop.Percent = 33;
            f.At(100000, changed:true);
            expect(f.Scans == 2 && f.Desk.Percent == 64, "no background I/O when relinking during a pause");
            f.C.Enabled = true;
            f.At(100100);
            expect(f.Scans == 3 && f.Desk.Percent == 33 && !f.Unsafe, "resume synchronizes the latest source");
        }

        static void InterruptedPower(Action<bool, string> expect)
        {
            var f = new Fake();
            f.S.Locked = true;
            f.Loop.Step(f.C, f.S, 0, false, false, () => f.Saves > 0);
            expect(f.Saves == 2 && f.Saved.Count == 0 && f.Modes.Count == 0,
                "cancellation during marker save must neither blank nor leave a wake request");
            f.S.Locked = false;
            f.At(100);
            expect(f.Modes.Count == 0, "no spurious wake after cancelling blackout");

            f = new Fake();
            f.S.Locked = true;
            f.At(0);
            f.S.Locked = false;
            f.PowerTimeout = true;
            f.At(100);
            f.PowerTimeout = false;
            f.At(200);
            expect(f.Modes.SequenceEqual(new[] { 4, 1 }) && f.Saved.Count == 1, "wake retry waits during normal operation");
            f.Loop.Stop(true);
            expect(f.Modes.SequenceEqual(new[] { 4, 1, 1 }) && f.Saved.Count == 0 && !f.Unsafe,
                "local exit retries a failed wake even during backoff");

            f = new Fake { Refusal = Transport.UnconfirmedOff };
            f.S.Locked = true;
            expect(f.At(0).Pending == 1 && f.Saved.Contains(f.Desk.Id),
                "preserve recovery if the panel stopped responding during OFF");
            f.Restart();
            f.S.Locked = false;
            f.Refusal = "";
            expect(f.At(0).Pending == 0 && f.Modes.SequenceEqual(new[] { 4, 1 }) && !f.Unsafe,
                "recover a possibly powered-off monitor after restart");
        }

        static void Brightness(Action<bool, string> expect)
        {
            var recovery = new Fake { WriteTimeout = true };
            recovery.C.Source = "manual";
            recovery.C.Manual = 11;
            expect(!String.IsNullOrEmpty(recovery.At(0).Error), "display error is visible in the status bar");
            recovery.C.Manual = 40;
            recovery.WriteTimeout = false;
            expect(recovery.At(300).Panels[1].Percent == 40 && recovery.Desk.Percent == 40,
                "fresh manual input retries immediately after device error");
            recovery.C.Enabled = false;
            recovery.C.Manual = 50;
            recovery.At(600);
            expect(recovery.Desk.Percent == 40, "explicit pause still blocks manual writes");

            var f = new Fake();
            View first = f.At(0);
            expect(f.Scans == 1 && first.Level == 70 && first.Panels.Count == 3 &&
                f.Levels.SequenceEqual(new[] { 70 }), "initial scan and synchronization");
            f.At(200);
            expect(f.Scans == 1 && f.Levels.Count == 1, "no repeated write for unchanged source");
            f.Laptop.Percent = 52;
            f.At(400, changed: true);
            expect(f.Reads == 1 && f.Desk.Percent == 52 && first.Panels[1].Percent == 70,
                "brightness event and independent view snapshot");
            f.Laptop.Percent = -1;
            expect(f.At(600, changed: true).Level == -1 && f.Levels.Count == 2, "lost source pauses writes");
            f.Laptop.Percent = 88;
            f.At(4000, scan: true);
            expect(f.Desk.Percent == 88, "source returns after rescan");
            f.C.Battery = f.C.Night = true;
            f.S.Supply = 0;
            f.At(4200);
            f.S.Hour = 23;
            f.At(4400);
            f.S.Hour = 7;
            f.At(4600);
            f.S.Supply = 1;
            f.At(4800);
            expect(f.Levels.SequenceEqual(new[] { 70, 52, 88, 40, 30, 40, 88 }), "caps and restoration");
            f.C.Source = "manual";
            f.C.Manual = 43;
            f.S.Conflict = true;
            expect(f.At(5000, scan: true).Conflict && f.Levels.Count == 7, "conflict suppresses synchronization");
            f.S.Conflict = false;
            f.C.Enabled = false;
            f.At(5200);
            f.C.Enabled = true;
            f.At(5400, stale: true);
            expect(f.Levels.Count == 7, "paused and stale steps do not write");
            f.At(5600);
            expect(f.Desk.Percent == 43 && f.Levels.Count == 8 && !f.Unsafe, "manual sync only to linked target");
        }

        static void IndividualLevels(Action<bool, string> expect)
        {
            var f = new Fake();
            var c = f.C;
            c.Source = "manual";
            c.Manual = 70;
            c.Linked.Add(f.Laptop.Id);
            c.SetOffset(f.Desk.Id, 7);
            f.At(0, true);
            f.Levels.Clear();
            c.Individual[f.Desk.Id] = 23;
            c.Individual[f.Spare.Id] = 61;
            f.At(400);
            expect(f.Levels.SequenceEqual(new[]{23}) && f.Desk.Percent == 23 && f.Laptop.Percent == 70 &&
                f.Spare.Percent == 10 && !f.Unsafe, "one independent target, skip unlinked screen");
            var copy = c.Copy();
            c.Individual[f.Desk.Id] = 90;
            expect(copy.Individual[f.Desk.Id] == 23, "independent levels isolated between engine revisions");
            c.TimerEnd = DateTime.MaxValue.Ticks;
            c.TimerCap = 35;
            expect(f.At(800).Cap == 35 && f.Desk.Percent == 35, "timer still limits an individual level");
            c.TimerEnd = 0;
            c.Individual.Clear();
            expect(f.At(1200).Cap == 100 && f.Desk.Percent == 77, "shared level restores original offset");
            f.Desk.DeviceName = "DISPLAY2";
            var decoded = Transport.Decode(Transport.Encode(new List<Panel>{ f.Desk }));
            expect(decoded.Single().DeviceName == f.Desk.DeviceName, "current desktop name available for pointer targeting");
        }

        static void Offsets(Action<bool, string> expect)
        {
            var f = new Fake();
            f.C.Linked.Add(f.Laptop.Id);
            f.C.Linked.Add(f.Spare.Id);
            f.C.SetOffset(f.Laptop.Id, -30);
            f.C.SetOffset(f.Desk.Id, 20);
            f.C.SetOffset(f.Spare.Id, -20);
            var initial = f.At(0);
            expect(initial.Level == 70 && f.Laptop.Percent == 70 && f.Desk.Percent == 90 &&
                f.Spare.Percent == 50 && !f.Unsafe, "linked auto source stays unchanged, distinct offsets per display");
            expect(!initial.Status.Contains("ограничение"), "negative offset is not a cap");
            f.C.SetOffset(f.Desk.Id, 45);
            f.At(100);
            expect(f.Desk.Percent == 100 && f.Spare.Percent == 50 && f.Levels.Count == 3,
                "offset edit updates only affected display and clips at 100");
            f.Laptop.Percent = 10;
            f.At(200, changed: true);
            expect(f.Desk.Percent == 55 && f.Spare.Percent == 0, "event recomputes offsets and clips at zero");
            f.C.Source = f.Spare.Id;
            f.Spare.Percent = 75;
            var external = f.At(300);
            expect(external.Level == 75 && f.Spare.Percent == 75 && f.Laptop.Percent == 45 &&
                f.Desk.Percent == 100 && !f.Unsafe, "linked external source is read only despite its offset");
            f.C.Source = "manual";
            f.C.Manual = 10;
            f.At(400);
            expect(f.Laptop.Percent == 0 && f.Desk.Percent == 55 && f.Spare.Percent == 0 && !f.Unsafe,
                "former source can resume a previous target after manual switch");
        }

        static void TimedLimits(Action<bool, string> expect)
        {
            var f = new Fake();
            f.S.UtcTicks = new DateTime(2026, 1, 1, 12, 0, 0, DateTimeKind.Utc).Ticks;
            f.C.Linked.Add(f.Spare.Id);
            f.C.SetOffset(f.Desk.Id, 20);
            f.C.SetOffset(f.Spare.Id, -35);
            f.C.Battery = f.C.Night = f.C.DimIdle = true;
            f.C.BatteryCap = 80;
            f.S.Supply = 0;
            var limited = f.At(0);
            expect(f.Desk.Percent == 80 && f.Spare.Percent == 35 && limited.Status.Contains("80 %"),
                "battery cap clips positive offset even above the source level");
            f.C.TimerCap = 45;
            f.C.TimerEnd = f.S.UtcTicks + TimeSpan.TicksPerMinute;
            f.At(100);
            expect(f.Desk.Percent == 45 && f.Spare.Percent == 35, "timer caps only brighter targets");
            f.S.Hour = 23;
            f.At(200);
            expect(f.Desk.Percent == 30 && f.Spare.Percent == 30, "schedule can be lower than timer");
            f.C.Idle = false;
            f.S.IdleSeconds = f.C.DimMinutes * 60;
            f.At(300);
            expect(f.Desk.Percent == 20 && f.Spare.Percent == 20 && f.Modes.Count == 0,
                "idle dimming can limit without powering off");
            f.C.TimerEnd = 0;
            int count = f.Levels.Count;
            f.At(400);
            expect(f.Levels.Count == count, "cancelling timer preserves tighter idle cap");
            f.S.IdleSeconds = 0;
            f.S.Hour = 12;
            f.At(500);
            expect(f.Desk.Percent == 80 && f.Spare.Percent == 35, "activity restores remaining caps and offsets");
            f.C.TimerCap = 15;
            f.C.TimerEnd = f.S.UtcTicks + TimeSpan.TicksPerMinute;
            f.At(600);
            f.Laptop.Percent = 55;
            f.At(700, changed: true);
            expect(f.Desk.Percent == 15 && f.Spare.Percent == 15, "source changes during timer retain limit");
            f.C.TimerEnd = 0;
            f.At(800);
            expect(f.Desk.Percent == 75 && f.Spare.Percent == 20, "cancel restores latest source, not pre-timer values");
            f.C.TimerEnd = f.S.UtcTicks + TimeSpan.TicksPerMinute;
            f.S.UtcTicks = f.C.TimerEnd - 1;
            f.At(900);
            expect(f.Desk.Percent == 15 && f.Spare.Percent == 15, "timer remains active until UTC deadline");
            f.S.UtcTicks++;
            f.At(1000);
            expect(f.Desk.Percent == 75 && f.Spare.Percent == 20 && f.Laptop.Percent == 55 &&
                f.Scans == 1 && !f.Unsafe, "deadline lifts cap without a scan or source write");

            f.C.TimerEnd = f.S.UtcTicks + TimeSpan.TicksPerMinute;
            f.At(1100);
            f.S.Display = 0;
            f.S.UtcTicks = f.C.TimerEnd;
            count = f.Levels.Count;
            f.At(1200);
            expect(f.Levels.Count == count && f.Modes.Count == 0, "timer expiry never wakes a dark display");
            f.S.Display = 1;
            f.At(1300);
            expect(f.Desk.Percent == 75 && f.Spare.Percent == 20 && !f.Unsafe,
                "resume after deadline uses uncapped targets");
        }

        static void DefaultLid(Action<bool, string> expect)
        {
            foreach (int supply in new[] { 1, 0 }) {
                string source = supply == 1 ? "AC" : "battery";
                var f = new Fake(new Config());
                f.S.Supply = supply;
                var external = new[] { f.Desk.Id, f.Spare.Id };
                expect(f.C.Enabled && f.C.Lid && f.C.BatteryLid && !f.C.Deep && !f.C.Hold && !f.C.Idle && !f.C.Lock,
                    "fresh profile enables only the lid blackout rule on " + source);
                f.C.Learn(f.At(0).Panels);
                expect(f.C.Blackout.SetEquals(external), "first scan selects only external screens on " + source);
                f.At(100);
                f.S.Lid = 0;
                View dark = f.At(200);
                f.At(300);
                expect(dark.Dark && dark.Pending == 2 && f.Saved.SetEquals(external) &&
                    f.Modes.SequenceEqual(new[] { 4, 4 }) && f.Saved.SetEquals(f.PowerTargets),
                    "lid sends standby once to each external screen on " + source);
                f.S.Lid = 1;
                View awake = f.At(400);
                f.At(2100);
                expect(!awake.Dark && awake.Pending == 0 && f.Saved.Count == 0 &&
                    f.Modes.SequenceEqual(new[] { 4, 4, 1, 1 }) &&
                    new HashSet<string>(f.PowerTargets.Skip(2)).SetEquals(external) &&
                    f.Holds.Count == 0 && !f.Unsafe,
                    "opening wakes both external screens without a hold or built-in writes on " + source);
            }
        }

        static void LidOptOut(Action<bool, string> expect)
        {
            foreach (bool pause in new[] { true, false }) {
                var f = new Fake(new Config());
                f.C.Learn(f.At(0).Panels);
                if (pause) f.C.Enabled = false;
                else f.C.Lid = false;
                f.S.Lid = 0;
                View ac = f.At(100);
                f.S.Supply = 0;
                View battery = f.At(200);
                f.S.Lid = 1;
                f.At(300);
                expect(!ac.Dark && !battery.Dark && f.Modes.Count == 0 && f.Saves == 0 &&
                    f.Holds.Count == 0 && !f.Unsafe,
                    pause ? "pause suppresses lid blackout" : "disabled lid rule suppresses blackout even on battery");
            }

            var selected = new Fake(new Config());
            selected.C.Learn(selected.At(0).Panels);
            selected.C.Blackout.Remove(selected.Spare.Id);
            selected.C.Learn(selected.At(100, scan: true).Panels);
            selected.S.Lid = 0;
            selected.At(200);
            selected.S.Lid = 1;
            selected.At(300);
            expect(selected.C.Blackout.SetEquals(new[] { selected.Desk.Id }) &&
                selected.PowerTargets.SequenceEqual(new[] { selected.Desk.Id, selected.Desk.Id }) &&
                selected.Modes.SequenceEqual(new[] { 4, 1 }) && selected.Saved.Count == 0 && !selected.Unsafe,
                "rescan respects a cleared blackout checkbox for both standby and wake");
        }

        static void Blackout(Action<bool, string> expect)
        {
            var f = new Fake();
            f.At(0);
            f.S.Lid = 0;
            f.S.Locked = true;
            View dark = f.At(200);
            expect(dark.Dark && dark.Pending == 1 && f.Saved.SetEquals(new[] { f.Desk.Id }) &&
                f.Holds.SequenceEqual(new[] { true }) && f.Modes.SequenceEqual(new[] { 4 }),
                "lid and lock share one standby request");
            f.S.Lid = 1;
            expect(f.At(400).Dark && f.Holds.SequenceEqual(new[] { true, false }), "open lid releases only hold");
            f.S.IdleSeconds = 60;
            f.S.Locked = false;
            expect(f.At(600).Dark && f.Modes.Count == 1, "idle keeps screen asleep after unlock");
            f.S.IdleSeconds = 0;
            View awake = f.At(800);
            expect(!awake.Dark && awake.Pending == 0 && f.Saved.Count == 0 &&
                f.Modes.SequenceEqual(new[] { 4, 1 }) && f.Levels.Count == 1, "restore after final event");
            f.At(3000);
            f.C.Deep = true;
            f.S.IdleSeconds = 61;
            f.At(3200);
            f.C.Enabled = false;
            f.At(3400);
            expect(f.Modes.SequenceEqual(new[] { 4, 1, 5, 1 }) && !f.Unsafe && f.Saved.Count == 0,
                "pause restores deep blackout and leaves unrelated displays alone");
        }

        static void WakeLoop(Action<bool, string> expect)
        {
            foreach (bool deep in new[] { false,true }) {
                var f = new Fake { PowerState = 1 };
                f.C.Deep = deep;
                f.S.Lid = 0;
                f.At(0);
                for (int i=1; i<=12; ++i) {
                    f.Loop.TopologyChanged(i*7000);
                    f.At(i*7000 + 1100);
                }
                var closed = f.At(99000);
                expect(closed.Dark && closed.Pending == 1 && closed.StandbyWarning == !deep &&
                    f.Checks == (deep ? 0 : 2) && f.Modes.SequenceEqual(deep ? new[]{5} : new[]{4,4}),
                    "bound repeated HDMI wakes, silent after full power-off");
                f.S.Lid = 1;
                var open = f.At(100000);
                expect(open.Pending == 0 && f.Modes.Last() == 1 && open.StandbyWarning == !deep &&
                    !f.Unsafe, "always wake and keep actionable guidance for the open laptop");
                f.C.Deep = true;
                expect(!f.At(101000).StandbyWarning,"changing power mode clears advice");
                f.S.Lid = 0;
                f.At(102000);
                expect(f.Modes.Last() == 5 && f.Saved.Count == 1,"new closure can send another OFF");
                f.C.Enabled = false;
                expect(f.At(103000).Pending == 0 && f.Modes.Last() == 1,"pause restores a silent monitor");
            }
            var mixed = new Fake { PowerState = 1 };
            mixed.S.Lid = 0;
            mixed.At(0);
            mixed.At(2200);
            mixed.At(20000);
            mixed.C.Blackout.Add(mixed.Spare.Id);
            mixed.At(21000);
            expect(mixed.Modes.Count == 3 && mixed.PowerTargets.Last() == mixed.Spare.Id,
                "a self-waking screen cannot inhibit another monitor");
            mixed.C.Blackout.Remove(mixed.Desk.Id);
            expect(!mixed.At(22000).StandbyWarning && mixed.Saved.SetEquals(new[]{mixed.Spare.Id}),
                "deselecting the affected display clears its warning and wakes it");
        }

        static void LidTransitions(Action<bool, string> expect)
        {
            var f = new Fake { PowerState = -1 };
            f.S.Lid = 0;
            f.At(0);
            f.At(1999);
            expect(f.Checks == 0 && f.Modes.SequenceEqual(new[] { 4 }), "first standby has time to settle");
            f.At(2000);
            f.At(9999);
            expect(f.Checks == 1 && f.Modes.Count == 1, "silent standby does not trigger another OFF");
            f.PowerState = 1;
            f.At(10000);
            f.At(24000);
            expect(f.Checks == 2 && f.Modes.SequenceEqual(new[] { 4, 4 }) && f.Saves == 1,
                "catch a transiently silent but awake panel and throttle repeat OFF");
            f.PowerState = 4;
            f.At(25000);
            f.Loop.TopologyChanged(27000);
            f.Loop.TopologyChanged(27900);
            f.PowerState = 1;
            f.At(27999);
            expect(f.Checks == 3 && f.Modes.Count == 2, "wait for HDMI after topology changes");
            f.Loop.Step(f.C, f.S, 28000, false, false, () => f.Checks > 3);
            expect(f.Checks == 4 && f.Modes.Count == 2, "stale recheck cannot send OFF");
            View repeated = f.At(28100);
            expect(f.Checks == 5 && f.Modes.SequenceEqual(new[] { 4, 4 }) && f.Saves == 1 && repeated.StandbyWarning,
                "a resumed recheck reports an early wake without flashing the panel again");
            f.S.Lid = 1;
            f.Refusal = "disconnected";
            f.At(29000);
            f.Refusal = "";
            f.Loop.TopologyChanged(30000);
            f.At(30999);
            expect(f.Saved.Count == 1 && f.Modes.Count == 3, "wake also waits for HDMI to settle");
            expect(f.At(31000).Pending == 0 && f.Modes.Count == 4 && f.Modes.Last() == 1 && !f.Unsafe,
                "reconnect shortens the retry after a failed wake");

            f = new Fake { Refusal = Transport.UnconfirmedOff, PowerState = 1 };
            f.S.Lid = 0;
            f.At(0);
            f.Refusal = "";
            f.At(3999);
            expect(f.Checks == 0 && f.Saved.Count == 1, "uncertain OFF keeps recovery and waits");
            f.At(4000);
            expect(f.Checks == 1 && f.Modes.SequenceEqual(new[] { 4, 4 }) && f.Saved.Count == 1,
                "verify uncertain OFF before retrying an awake panel");

            foreach (bool pause in new[] { true, false }) {
                f = new Fake { PowerState = 1 };
                f.S.Lid = 0;
                f.At(0);
                f.Loop.Step(f.C, f.S, 2000, false, false, () => {
                    if (f.Checks == 0) return false;
                    if (pause) f.C.Enabled = false;
                    else f.S.Lid = 1;
                    return true;
                });
                f.At(2100);
                f.At(62000);
                expect(f.Modes.SequenceEqual(new[] { 4, 1 }) && f.Saved.Count == 0 && !f.Unsafe,
                    (pause ? "pause" : "opening the lid") + " cancels a recheck and restores exactly once");
            }
        }

        static void LidStartup(Action<bool, string> expect)
        {
            var f = new Fake();
            f.Saved.Add(f.Desk.Id);
            f.Restart();
            f.S.Lid = -1;
            f.At(0);
            f.At(2200);
            expect(f.Modes.Count == 0 && f.Checks == 0 && f.Scans == 0 && f.Saved.Count == 1,
                "wait for initial lid state before restoring a saved display");
            f.S.Lid = 0;
            f.At(2400);
            expect(f.Modes.Count == 0 && f.Checks == 1, "late closed-lid event avoids a false wake");
            f.S.Lid = 1;
            expect(f.At(2500).Pending == 0 && f.Modes.SequenceEqual(new[] { 1 }) && !f.Unsafe,
                "late open-lid event restores immediately");

            f = new Fake();
            f.Saved.Add(f.Desk.Id);
            f.Restart();
            f.S.Lid = -1;
            f.At(3999);
            expect(f.Modes.Count == 0 && f.At(4000).Pending == 0 && f.Modes.SequenceEqual(new[] { 1 }),
                "a missing lid sensor cannot block recovery indefinitely");
        }

        static void Restore(Action<bool, string> expect)
        {
            var f = new Fake();
            f.At(0);
            f.S.Lid = 0;
            f.At(200);
            f.Loop.Stop(false);
            expect(f.Saved.Contains(f.Desk.Id) && f.Modes.Count == 1 && f.Holds.SequenceEqual(new[] { true, false }),
                "non-local stop releases hold and preserves restore record");
            f.Restart();
            f.S.Lid = 1;
            f.S.Conflict = true;
            expect(f.At(0).Pending == 1 && f.Modes.Count == 1, "restart defers pending during conflict");
            f.S.Conflict = false;
            f.S.Local = false;
            f.At(200);
            expect(f.Modes.Count == 1, "no wake on remote session");
            f.S.Local = true;
            f.C.Enabled = false;
            f.C.Blackout.Clear();
            expect(f.At(400).Pending == 0 && f.Modes.SequenceEqual(new[] { 4, 1 }) && f.Saved.Count == 0,
                "local restart restores recorded display even if rule was removed");
            f.Restart();
            f.At(0);
            expect(f.Modes.Count == 2 && !f.Unsafe, "successful restoration is not replayed");

            f = new Fake();
            f.S.Lid = 0;
            f.Saved.Add(f.Desk.Id);
            f.Restart();
            expect(f.At(0).Pending == 1 && f.Modes.Count == 0, "still closed on restart avoids wake and reblank");
            f.Loop.Stop(true);
            expect(f.Modes.SequenceEqual(new[] { 1 }) && f.Saved.Count == 0 && !f.Unsafe &&
                f.Holds.SequenceEqual(new[] { true, false }), "local exit releases hold and restores monitor");
        }

        static void Failures(Action<bool, string> expect)
        {
            var f = new Fake { ScanTimeout = true };
            expect(!String.IsNullOrEmpty(f.At(0).Error) && f.Levels.Count == 0, "scan timeout blocks writes");
            f.ScanTimeout = false;
            f.WriteTimeout = true;
            View failed = f.At(7000);
            expect(!failed.Panels[1].Usable && f.Desk.Percent == 25, "write timeout leaves target unconfirmed");
            f.WriteTimeout = false;
            f.At(14000);
            expect(f.Desk.Percent == 70 && f.Levels.Count == 2, "fresh scan after failed write");

            f.S.Locked = true;
            f.SaveFailure = true;
            expect(!String.IsNullOrEmpty(f.At(15000).Error) && f.Saved.Count == 0 && f.Modes.Count == 0,
                "no off before restore record is saved");
            f.SaveFailure = false;
            f.Refusal = "unsupported";
            f.At(16000, scan: true);
            expect(f.Modes.Count == 0, "refresh respects pending save backoff");
            expect(f.At(19000).Pending == 0 && f.Saved.Count == 0 && f.Modes.Count == 1,
                "definite off rejection needs no wake");
            f.At(19500);
            expect(f.Modes.Count == 1, "standby failure backoff");
            f.Refusal = "";
            f.PowerTimeout = true;
            expect(f.At(50000).Pending == 1 && f.Saved.Contains(f.Desk.Id), "uncertain off keeps restore record");
            f.S.Locked = false;
            expect(f.At(51000).Pending == 1 && f.Modes.Count == 3, "wake timeout retains pending");
            f.At(51500);
            expect(f.Modes.Count == 3, "wake failure backoff");
            f.PowerTimeout = false;
            expect(f.At(57000).Pending == 0 && f.Modes.SequenceEqual(new[] { 4, 4, 1, 1 }) &&
                f.Saved.Count == 0 && !f.Unsafe, "retry restores only recorded target");

            f = new Fake { Refusal = "disconnected" };
            f.Saved.Add(new string('d', 64));
            f.Restart();
            f.At(0);
            View other = f.At(1000);
            expect(other.Pending == 1 && f.Desk.Percent == 70 && f.Levels.Count == 1 && !f.Unsafe,
                "missing pending monitor must not block other displays");
            f.At(3999, scan: true);
            expect(f.Modes.Count == 1, "refresh cannot bypass wake delay");
            f.At(4000);
            f.At(18999);
            expect(f.Modes.Count == 2, "second wake attempt waits 4 seconds, third waits 15");
            f.At(19000);
            f.At(78999);
            expect(f.Modes.Count == 3, "later wake attempts wait 60 seconds");
            f.Refusal = "";
            expect(f.At(79000).Pending == 0 && f.Modes.Count == 4, "late reconnection completes wake");
        }

        static void InterruptReadsAndSaveBattery(Action<bool,string> expect)
        {
            var f = new Fake();
            f.S.Supply = 0;
            f.C.Source = f.Spare.Id;
            f.At(0);
            f.At(30000);
            f.At(33000);
            expect(f.ExternalReads == 1, "stable battery source halves polling frequency");
            f.Spare.Percent = 63;
            f.At(36000);
            expect(f.ExternalReads == 2 && f.Desk.Percent == 63, "battery fallback observes hardware buttons");
            f.At(39000);
            expect(f.ExternalReads == 3, "return to normal cadence after input");
            f.At(70000);
            f.S.Supply = 1;
            f.At(71000);
            f.At(74000);
            expect(f.ExternalReads == 5, "AC resumes regular polling");
            f.CancelExternal = true;
            bool interrupted = false;
            try { f.At(77000); } catch (OperationCanceledException) { interrupted = true; }
            f.S.Lid = 0;
            var off = f.At(77001);
            expect(interrupted && off.Panels.Count == 3 && off.Dark && f.Modes.SequenceEqual(new[]{4}),
                "cancel a stale read before lid-off without losing displays");
            f.S.Lid = 1;
            f.At(77100);
            expect(f.Modes.SequenceEqual(new[]{4,1}), "fast lid reopening wakes once");
            f = new Fake();
            f.At(0);
            f.CancelScan = true;
            interrupted = false;
            try { f.At(10,true); } catch (OperationCanceledException) { interrupted = true; }
            f.S.Lid = 0;
            expect(interrupted && f.At(11).Panels.Count == 3 && f.Modes.Count == 1, "interrupted discovery retains inventory");
            f = new Fake();
            f.S.Supply = 0;
            f.At(0);
            f.At(32000);
            f.Laptop.Percent = 19;
            f.At(32100,false,true);
            expect(f.Reads == 2 && f.Desk.Percent == 19, "WMI input beats battery fallback");
        }

        static void Cadence(Action<bool, string> expect)
        {
            var f = new Fake();
            f.At(0);
            f.Laptop.Percent = 82;
            f.At(15999);
            expect(f.Reads == 0 && f.Scans == 1, "no frequent WMI polling");
            f.At(16000);
            expect(f.Reads == 1 && f.Scans == 1 && f.Desk.Percent == 82, "WMI fallback without full scan");
            f.At(89999);
            expect(f.Scans == 1, "no early inventory");
            f.At(90000);
            expect(f.Scans == 2, "periodic 90-second inventory");
            f = new Fake();
            f.C.Source = f.Spare.Id;
            f.At(0);
            f.Spare.Percent = 74;
            f.At(2999, changed: true);
            expect(f.ExternalReads == 0 && f.Desk.Percent == 10, "ignore WMI for external source");
            f.At(3000);
            expect(f.ExternalReads == 1 && f.Scans == 1 && f.Desk.Percent == 74 && !f.Unsafe,
                "three-second targeted external read");
            f.Spare.Percent = -1;
            expect(f.At(6000).Level == -1 && f.Levels.Count == 2, "external read failure suspends writes");
            f.At(9000);
            expect(f.ExternalReads == 2 && f.Scans == 1, "failed read cannot postpone the retry by polling again");
            f.Spare.Percent = 36;
            f.At(10000);
            expect(f.Desk.Percent == 36 && f.Scans == 2, "external source recovers");

            f = new Fake();
            f.C.Enabled = false;
            f.At(0);
            f.At(120000, changed: true);
            expect(f.Scans == 1 && f.Reads == 0 && f.Levels.Count == 0, "pause permits startup inventory only");
            f.At(125000, scan: true);
            expect(f.Scans == 2, "manual inventory while paused");
            f = new Fake();
            f.S.Conflict = true;
            f.At(0);
            f.At(120000, changed: true);
            expect(f.Scans == 1 && f.Reads == 0 && f.Levels.Count == 0, "conflict has no automatic reads");
            f.S.Lid = 0;
            f.At(121000, scan: true);
            f.S.Lid = 1;
            f.S.Display = 0;
            f.At(122000, scan: true);
            f.S.Display = 1;
            f.At(123000);
            expect(f.Scans == 1 && f.Modes.Count == 0, "no delayed inventory after unsafe manual request");
            f.At(124000, scan: true);
            expect(f.Scans == 2 && f.Levels.Count == 0, "conflict permits explicit awake inventory");
        }

        static void Recheck(Action<bool, string> expect)
        {
            var f = new Fake { MissingDesk = true };
            f.C.Blackout.Add(f.Laptop.Id);
            f.C.Blackout.Add("invalid");
            f.At(0);
            f.S.Lid = 0;
            f.At(1000);
            expect(f.Modes.SequenceEqual(new[] { 4 }) && !f.Unsafe && f.Scans == 1,
                "blank authorized ID absent from last scan, never built-in or malformed");
            f.S.Supply = 0;
            expect(f.At(2000).Dark && f.Holds.SequenceEqual(new[] { true, false }) && f.Modes.Count == 1,
                "losing AC keeps lid blackout without system hold");
            f.At(2999, scan: true);
            expect(f.Checks == 0 && f.Scans == 1, "no early power recheck");
            f.At(16000);
            expect(f.Checks == 1 && f.Modes.Count == 1, "confirmed standby skips repeated OFF");
            f.PowerState = -1;
            f.At(76000);
            expect(f.Checks == 2 && f.Modes.Count == 1, "no OFF on missing D6 reply");
            f.PowerState = 1;
            f.Refusal = "busy";
            expect(f.At(136000).Pending == 1 && f.Checks == 3 && f.Modes.Count == 2 && f.Saves == 1,
                "rejected repeat OFF keeps earlier restore record");
            f.Refusal = "";
            f.At(151000);
            expect(f.Checks == 4 && f.Modes.SequenceEqual(new[] { 4, 4, 4 }) && f.Saves == 1,
                "reapply standby only when monitor reports ON");
            f.S.Lid = 1;
            expect(f.At(152000).Pending == 0 && f.Modes.Last() == 1 && f.Saves == 2 && !f.Unsafe,
                "open lid restores after unplugging AC");

            f = new Fake { HoldFailure = true };
            f.S.Lid = 0;
            f.C.Blackout.Clear();
            f.At(0);
            f.C.Blackout.Add(f.Desk.Id);
            View v = f.At(1000);
            expect(v.Dark && v.Pending == 1 && f.Scans == 0 && f.Modes.Count == 1 &&
                !String.IsNullOrEmpty(v.Error), "new selection while closed and visible hold failure");
            f.HoldFailure = false;
            expect(String.IsNullOrEmpty(f.At(4000).Error) && f.Holds.Count == 2, "retry hold independently");
        }
    }
}
