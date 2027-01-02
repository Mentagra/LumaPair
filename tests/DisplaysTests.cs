using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace LumaPair
{
    // All replies and writes are simulated, including monitor power changes.
    internal static class DisplaysTests
    {
        sealed class Device
        {
            readonly int[] replies;
            readonly uint max;
            int index;
            internal readonly Panel Panel = new Panel { Percent = -1 };
            internal bool Present = true, Accept = true;
            internal int DisconnectOnRead;
            internal int Written = -1, Pauses;

            internal Device(uint limit, params int[] levels) { max = limit; replies = levels; }

            bool Read(out uint raw, out uint limit)
            {
                int reply = replies[index++];
                if (DisconnectOnRead == index) Present = false;
                raw = (uint)Math.Max(0, reply);
                limit = max;
                return reply >= 0;
            }

            internal bool Apply(int? level, int power)
            {
                return Displays.ApplyExternal(Panel, level, power, Read, raw => {
                    if (Written != -1 || index != 1) throw new Exception("Unexpected DDC write");
                    Written = (int)raw;
                    return Accept;
                }, () => Present, delay => { ++Pauses; }) == "";
            }
        }

        static bool Wake(params int[] states)
        {
            int i = 0;
            return Transport.ConfirmWake(() => states[i++], delay => {});
        }

        sealed class Pipe : Transport.IChannel
        {
            internal Func<string, Task<string>> Reply;
            internal Action Closed;
            public Task<string> Request(string command) { return Reply(command); }
            public void Dispose() { Closed(); }
        }

        static void ReaderTests(Action<bool,string> expect)
        {
            string a = new string('1', 64), bad = new string('2', 64), b = new string('3', 64);
            var inventory = new List<Panel> {
                new Panel { Id = a, Percent = -1, Name = "Left", Left = -1920 },
                new Panel { Id = bad, Percent = -1, DeviceName=@"\\.\DISPLAY2" },
                new Panel { Id = b, Percent = -1, Primary = true },
                new Panel { Id = new string('4',64), BuiltIn = true, Percent = 52 },
                new Panel { Id = new string('5',64), Error = "Ambiguous", Percent = -1 }
            };
            int opened = 0, closed = 0, reads = 0;
            bool hang = true, wrong = false, cancel = false, stale = false, remapped=false;
            var blocked = new TaskCompletionSource<string>();
            Func<string, Task<string>> reply = command => {
                ++reads;
                if (command == "inventory") return Task.FromResult("LP2." + Transport.Encode(inventory));
                if (command == "external " + a) return blocked.Task;
                string id = command.Substring("inspect ".Length);
                if (id == bad && hang) throw new TimeoutException();
                if (id == bad && cancel) { stale = true; return blocked.Task; }
                var result = new Panel { Id = id == bad && wrong ? a : id, Percent = id == a ? 42 : 65 };
                if (id==bad) result.DeviceName=remapped ? @"\\.\DISPLAY7" : @"\\.\DISPLAY2";
                return Task.FromResult("LP2." + Transport.Encode(new List<Panel> { result }));
            };
            var reader = new Transport.Reader(() => {
                ++opened;
                return new Pipe { Reply = reply, Closed = () => ++closed };
            });
            try {
                var panels = reader.Scan(() => false);
                expect(panels.Count == 5 && panels[0].Percent == 42 && panels[0].Name == "Left" &&
                    panels[0].Left == -1920 && panels[2].Primary && panels[2].Percent == 65 &&
                    !panels[1].Usable && panels[1].Error == Transport.Timeout,
                    "a stalled DDC panel does not lose either neighbour or the desktop map");
                expect(opened == 2 && closed == 1 && reads == 4 && panels[3].Percent == 52 &&
                    panels[4].Error == "Ambiguous", "only external unambiguous panels are read separately");
                hang = false;
                panels = reader.Scan(null);
                expect(opened == 2 && reads == 8 && panels[1].Usable,
                    "the next inventory reuses the replacement and recovers the failed display");
                remapped=true;
                panels=reader.Scan(null);
                expect(!panels[1].Usable && panels[1].Percent<0 && panels[1].Error==Transport.Failure &&
                    panels[0].Usable && panels[2].Usable,
                    "a reconnected HDMI output cannot fill the previous desktop map with a new reading");
                inventory[1].DeviceName=@"\\.\DISPLAY7";
                expect(reader.Scan(null)[1].Usable,"next inventory accepts the new output after hotplug");
                wrong = true;
                panels = reader.Scan(null);
                expect(!panels[1].Usable && panels[1].Error == Transport.Failure && panels[2].Usable,
                    "a reply for a different monitor cannot populate this panel");
                bool timedOut = false;
                try { reader.Ask("external " + a, 5, null); }
                catch (TimeoutException) { timedOut = true; }
                expect(timedOut && opened == closed, "drop a blocked channel at its deadline");
                cancel = true;
                int before = reads;
                bool cancelled = false;
                try { reader.Scan(() => stale); }
                catch (OperationCanceledException) { cancelled = true; }
                expect(cancelled && opened == closed && reads == before + 3,
                    "a lid event aborts the whole scan and skips all subsequent reads");
                blocked.SetResult("LP2.99");
                wrong = cancel = stale = false;
                panels = reader.Scan(() => stale);
                expect(panels[0].Percent == 42 && panels[1].Usable && opened == closed + 1,
                    "discard a late reply instead of applying it to the next request");
                reader.Stop();
                reader.Stop();
                expect(opened == closed, "pause releases the reusable reader exactly once");
                int previous = opened;
                cancelled = false;
                try { reader.Scan(() => true); }
                catch (OperationCanceledException) { cancelled = true; }
                expect(cancelled && opened == previous, "no process for an already superseded scan");
                before = reads;
                cancelled = false;
                try { reader.Scan(() => opened != previous); }
                catch (OperationCanceledException) { cancelled = true; }
                expect(cancelled && reads == before && opened == closed,
                    "lid closing during process startup prevents the first request");
            } finally { reader.Stop(); }

            // Stop, worker death and timeouts must invalidate the same
            // channel on WMI reads as on DDC, even across a fresh resume.
            int starts=0, ends=0;
            var hung=new TaskCompletionSource<string>();
            var wmi=new Transport.Reader(()=> {
                int n=++starts;
                return new Pipe {
                    Reply=_=>n==1 ? hung.Task : Task.FromResult(n==2 ? null : "LP2.53"),
                    Closed=()=>++ends
                };
            });
            string query="internal "+inventory[3].Id;
            try {
                bool timeout=false, lost=false;
                try { wmi.Ask(query,10,null); } catch (TimeoutException) { timeout=true; }
                expect(timeout && ends==1,"a stalled WMI request releases the reader");
                try { wmi.Ask(query,1000,null); } catch (System.IO.IOException) { lost=true; }
                expect(lost && ends==2,"EOF during a WMI read invalidates the worker");
                hung.SetResult("LP2.10");
                expect(wmi.Ask(query,1000,null)=="53" && starts==3,"ignore pre-sleep WMI completion");
                wmi.Stop();
                expect(wmi.Ask(query,1000,null)=="53" && starts==4,"fresh worker on resume");
            } finally { wmi.Stop(); }
            expect(starts==ends,"no abandoned WMI readers");
        }

        internal static void Run(Action<bool, string> expect)
        {
            ReaderTests(expect);
            expect(Wake(1,1,1), "stable monitor power after wake");
            expect(Wake(1,-1,1), "one transient DDC gap does not lose the first confirmation");
            expect(Wake(-1,-1,1,-1,1), "delayed HDMI power response");
            expect(!Wake(1,1,-1,-1,-1,-1), "two early replies followed by loss keep the restore marker");
            expect(!Wake(1,4,1,-1,-1,1), "standby resets confirmations and stale replies expire");
            expect(!Wake(-1,-1,-1,-1,-1,-1), "no reply cannot confirm recovery");
            string first = Displays.Identity(@"\\?\display#ABC1000#5&1&0&UID1#{interface}");
            expect(first.Length == 64 && first == Displays.Identity(@"DISPLAY\abc1000\5&1&0&UID1_0"),
                "join WMI and monitor interface");
            expect(first != Displays.Identity(@"DISPLAY\ABC1000\5&1&0&UID2_0"), "same model, different port");
            expect(Displays.Identity(null) == "" && Displays.Identity(@"\\.\DISPLAY1") == "",
                "ignore missing or unstable device instance");
            expect(Displays.CheckPower(null) == -1 && Displays.ReadExternal("bad") == -1,
                "invalid polling IDs never reach GDI");
            expect(Displays.Nearest(82, new byte[] { 0, 20, 80, 100 }) == 80, "discrete WMI levels");
            expect(Displays.Nearest(33, null) == 33, "WMI without level list");
            var builtin = new Panel { BuiltIn = true, Percent = 10 };
            int sends = 0, checks = 0;
            Func<IDisposable> noOutput = () => { ++sends; return null; };
            expect(Displays.ApplyInternal(builtin,11,noOutput,() => ++checks == 1 ? 10 : 11,
                () => true, delay => {}) == "" && builtin.Percent == 11 && sends == 1 && checks == 2,
                "void WMI success confirmed by subsequent read, not by an output object");
            expect(Displays.ApplyInternal(builtin,40,noOutput,() => 11,() => true,delay => {}) != "" &&
                sends == 2, "no WMI output and unchanged brightness must not report success");
            expect(Displays.ApplyInternal(builtin,40,noOutput,() => -1,() => true,delay => {}) != "" &&
                sends == 3, "unconfirmed WMI level");
            expect(Displays.ApplyInternal(builtin,40,noOutput,() => 40,() => false,delay => {}) != "" &&
                sends == 3, "no WMI call after screen removal");
            bool attached = true;
            expect(Displays.ApplyInternal(builtin,40,noOutput,() => { attached = false; return 40; },
                () => attached,delay => {}) != "", "late WMI reply from detached panel cannot confirm a write");
            foreach (int value in new[] {0,1,40,100}) {
                expect(Displays.ApplyInternal(builtin,value,noOutput,() => value,() => true,delay => {}) == "" &&
                    builtin.Percent == value,"built-in reads after write at " + value);
            }
            expect(Displays.Percent(0, 0) < 0 && Displays.Percent(101, 100) < 0 &&
                Displays.Percent(100, 65536) < 0, "reject invalid ranges");
            foreach (uint max in new uint[] { 100, 255, 65535 }) {
                bool valid = true;
                for (int n = 0; n <= 100; ++n)
                    valid &= Displays.Percent(Displays.Raw(n, max), max) == n;
                expect(valid, "raw DDC round trip " + max);
            }

            var scan = new Device(255, 102);
            expect(scan.Apply(null, 1) && scan.Written == -1 && scan.Panel.Percent == 40, "read only");
            var unsupported = new Device(80, 24);
            expect(unsupported.Apply(null, -1) && unsupported.Panel.Percent == 30 && unsupported.Written == -1,
                "read external level without D6");
            var sleeping = new Device(100);
            expect(!sleeping.Apply(null, 5) && sleeping.Written == -1, "poll never wakes a sleeping monitor");
            var disconnected = new Device(100, -1);
            expect(!disconnected.Apply(null, 1) && disconnected.Written == -1, "no brightness response to poll");
            var stale = new Device(100, 30) { DisconnectOnRead = 1 };
            expect(!stale.Apply(null, 1) && stale.Written == -1, "ignore an old source detached during the DDC read");
            var late = new Device(100, 30, 60) { DisconnectOnRead = 2 };
            expect(!late.Apply(60, 1) && late.Written == 60, "detached panel cannot confirm a DDC write");
            var same = new Device(255, 101);
            expect(same.Apply(40, 1) && same.Written == -1, "skip same reported percentage");
            var coarse = new Device(10, 3);
            expect(coarse.Apply(31, 1) && coarse.Written == -1, "skip same physical setting");
            var slow = new Device(255, 200, -1, 200, 102);
            expect(slow.Apply(40, -1) && slow.Written == 102 && slow.Pauses == 3 &&
                slow.Panel.Percent == 40, "no D6, slow confirmation");
            var asleep = new Device(100);
            expect(!asleep.Apply(50, 4) && asleep.Written == -1, "no brightness during standby");
            var lost = new Device(100, 30) { Present = false };
            expect(!lost.Apply(50, 1) && lost.Written == -1, "unplug before brightness write");
            expect(!new Device(100, 50, 50, 50, 50).Apply(60, 1), "panel ignored brightness");
            expect(!new Device(100, 50) { Accept = false }.Apply(60, 1), "panel rejected brightness");
            expect(!new Device(100, -1).Apply(60, 1), "DDC unavailable");

            Func<uint, bool> forbidden = value => { throw new Exception("Unexpected power write"); };
            int attempts = 0, elapsed = 0;
            expect(Displays.RequestPower(1, () => -1, () => true, value => value == 1, ms => elapsed += ms) == "" &&
                elapsed == 0, "a sleeping monitor does not have to answer before wake");
            expect(Displays.ApplyPower(1, 1, () => true, forbidden) == "", "already awake");
            expect(Displays.ApplyPower(1, -1, () => true, v => v == 1) == "", "wake without reply");
            expect(Displays.ApplyPower(3, 1, () => true, forbidden) != "", "invalid power mode");
            expect(Displays.ApplyPower(1, 5, () => true, v => false) != "", "failed wake");
            foreach (int mode in new int[] { 4, 5 }) {
                attempts = elapsed = 0;
                int writes = 0;
                expect(Displays.RequestPower(mode, () => ++attempts < 3 ? -1 : 1, () => true,
                    value => ++writes == 1 && value == mode, ms => elapsed += ms) == "" &&
                    attempts == 3 && writes == 1 && elapsed == 360, "short D6 gap delays but does not lose standby");
                attempts = 0;
                expect(Displays.RequestPower(mode, () => ++attempts == 1 ? -1 : 4, () => true,
                    forbidden, ms => {}) != "" && attempts == 2, "stop at the first standby reply");
                attempts = 0;
                expect(Displays.RequestPower(mode, () => { ++attempts; return -1; }, () => true,
                    forbidden, ms => {}) != "" && attempts == 3, "bounded retries never send a blind OFF");
                attempts = 0;
                expect(Displays.RequestPower(mode, () => ++attempts == 1 ? -1 : 1, () => false,
                    forbidden, ms => {}) != "" && attempts == 1, "unplug cancels reads before retry");
                expect(Displays.ApplyPower(mode, 1, () => true, v => v == mode) == "", "explicit off mode");
                expect(Displays.ApplyPower(mode, 1, () => true, v => false) == Transport.UnconfirmedOff,
                    "failed OFF transaction is distinct from a refusal before sending");
                expect(Displays.ApplyPower(mode, 1, () => false, forbidden) != "", "unplug before power write");
                foreach (int state in new int[] { -1, 0, 2, 3, 4, 5 })
                    expect(Displays.ApplyPower(mode, state, () => true, forbidden) != "", "require active D6");
            }
        }
    }
}
