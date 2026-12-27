using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Windows.Interop;

namespace LumaPair
{
    // The default suite uses a fake HWND, deliberately reused on every activation.
    internal static class HotkeyTests
    {
        sealed class FakeWindow : Hotkeys.IWindow
        {
            internal readonly List<int> Ids = new List<int>(), Released = new List<int>();
            internal readonly List<uint> Keys = new List<uint>();
            internal int FailAt = -1, Error = 1409, Disposals, FailedRelease = -1;
            internal HwndSourceHook Hook;
            public IntPtr Handle { get { return new IntPtr(81); } }
            public bool Posted { get; set; }

            internal Hotkeys.IWindow Open(HwndSourceHook hook)
            {
                Hook = hook;
                Posted = true;
                return this;
            }

            public int Register(int id, uint modifiers, uint key)
            {
                if (modifiers != 0x4003 || id <= 0 || id > 0xbfff || Ids.Contains(id))
                    throw new Exception("Invalid hotkey registration");
                if (Ids.Count == FailAt) return Error;
                Ids.Add(id);
                Keys.Add(key);
                if (Press(0)) throw new Exception("Partially registered hotkeys must be inactive");
                return 0;
            }
            public bool Unregister(int id)
            {
                if (!Ids.Contains(id) || Released.Contains(id)) throw new Exception("Unexpected release");
                Released.Add(id);
                return id != FailedRelease;
            }
            public void Dispose() { ++Disposals; }
            internal bool Send(IntPtr hwnd, int message, long id, long data)
            {
                bool handled = false;
                Hook(hwnd, message, new IntPtr(id), new IntPtr(data), ref handled);
                return handled;
            }
            internal bool Press(int index)
            {
                return Send(Handle, 0x0312, Ids[index], (Keys[index] << 16) | 3u);
            }
        }

        // Explicit opt-in from an interactive Windows desktop. No simulated keypresses,
        // reads or writes to a user's profile, or communication with monitors.
        internal static void Native(Action<bool,string> expect)
        {
            for (int i=0; i<2; ++i) {
                using (var keys = new Hotkeys(n=>{}, n=>{})) {
                    string error = keys.Configure(true);
                    expect(error=="" && keys.Enabled, "native RegisterHotKey cycle " + i + " " + error);
                    if (i==1)
                        expect(keys.Configure(false)=="" && !keys.Enabled, "native UnregisterHotKey");
                }
            }
        }

        internal static void Run(Action<bool,string> expect)
        {
            var changes = new List<int>();
            var modes = new List<int>();
            var windows = new List<FakeWindow>();
            var keys = new Hotkeys(changes.Add, modes.Add, hook => {
                var fresh = new FakeWindow();
                windows.Add(fresh);
                return fresh.Open(hook);
            });
            expect(!keys.Enabled && keys.Configure(false)=="" && windows.Count==0, "hotkeys opt in");
            expect(keys.Configure(true)=="" && keys.Enabled, "register whole hotkey group");
            var w = windows.Single();
            expect(keys.Configure(true)=="" && windows.Count==1, "repeat enable is idempotent");
            expect(w.Keys.SequenceEqual(new uint[] { 0x21, 0x22, 0x31, 0x32, 0x33, 0x34 }), "system key layout");
            for (int i=0; i<6; ++i) expect(w.Press(i), "registered hotkey " + i);
            expect(changes.SequenceEqual(new[] { 1,-1 }) && modes.SequenceEqual(new[] { 0,1,2,3 }),
                "brightness direction and zero-based mode indices");

            long id = w.Ids[0], chord = 0x210003;
            expect(!w.Send(new IntPtr(82),0x312,id,chord), "wrong hotkey window");
            expect(!w.Send(w.Handle,0x100,id,chord), "non-hotkey message");
            expect(!w.Send(w.Handle,0x312,id-1,chord), "unknown registration");
            expect(!w.Send(w.Handle,0x312,id,chord+4), "unexpected modifier");
            expect(!w.Send(w.Handle,0x312,id,0x220003), "wrong virtual key");
            if (IntPtr.Size == 8) {
                expect(!w.Send(w.Handle,0x312,id+(1L<<32),chord), "oversized registration");
                expect(!w.Send(w.Handle,0x312,id,chord+(1L<<32)), "oversized key fields");
            }
            w.Posted = false;
            expect(!w.Press(0), "foreign synchronous message");
            w.Posted = true;
            expect(keys.Configure(false)=="" && !keys.Enabled && !w.Press(0), "pause ignores queued keys");
            expect(w.Released.SequenceEqual(w.Ids.AsEnumerable().Reverse()) && w.Disposals==1, "release on pause");
            expect(keys.Configure(false)=="" && w.Disposals==1, "repeat pause is idempotent");
            expect(keys.Configure(true)=="" && windows.Count==2 && !w.Press(0), "ignore old registration after resume");
            var resumed = windows.Last();
            expect(resumed.Press(1) && changes.SequenceEqual(new[] { 1,-1,-1 }) && modes.Count==4,
                "resume accepts only current messages");
            keys.Dispose();
            keys.Dispose();
            expect(!keys.Enabled && !resumed.Press(2) && resumed.Released.Count==6 && resumed.Disposals==1,
                "dispose releases all once");
            expect(keys.Configure(true)!="" && windows.Count==2, "disposed instance cannot reactivate");

            string[] labels = { "PageUp", "PageDown", "1", "2", "3", "4" };
            for (int i=0; i<labels.Length; ++i) {
                var busy = new FakeWindow { FailAt=i };
                var retry = new FakeWindow();
                using (var group = new Hotkeys(changes.Add, modes.Add,
                    hook => (busy.Disposals==0 ? busy : retry).Open(hook))) {
                    string error = group.Configure(true);
                    expect(!group.Enabled && error.Contains("Ctrl+Alt+"+labels[i]) && error.Contains("занято"),
                        "identify conflicting hotkey " + i);
                    expect(busy.Disposals==1 && busy.Released.Count==i &&
                        busy.Released.SequenceEqual(busy.Ids.AsEnumerable().Reverse()), "atomic rollback " + i);
                    expect(group.Configure(true)=="" && group.Enabled, "retry after conflict " + i);
                }
                expect(retry.Released.Count==6 && retry.Disposals==1, "release retry group " + i);
            }

            var service = new FakeWindow { FailAt=0, Error=1459 };
            using (var group = new Hotkeys(changes.Add, modes.Add, service.Open)) {
                string error = group.Configure(true);
                expect(!group.Enabled && service.Disposals==1 && service.Released.Count==0 &&
                    error.Contains("1459") && error.Contains("Ctrl+Alt+PageUp"), "noninteractive window station");
            }

            var denied = new FakeWindow { FailAt=2, Error=5 };
            using (var group = new Hotkeys(changes.Add, modes.Add, denied.Open)) {
                string error = group.Configure(true);
                expect(error.Contains("Ctrl+Alt+1") && !error.Contains("занято") && denied.Released.Count==2,
                    "distinguish registration error from collision");
            }
            var failed = new FakeWindow();
            using (var group = new Hotkeys(changes.Add, modes.Add, failed.Open)) {
                group.Configure(true);
                failed.FailedRelease = failed.Ids[3];
                expect(group.Configure(false)!="" && failed.Released.Count==6 && failed.Disposals==1 &&
                    !group.Enabled, "one failed release does not strand other keys");
            }
            using (var group = new Hotkeys(changes.Add, modes.Add, hook => { throw new Win32Exception(5); }))
                expect(group.Configure(true)!="" && !group.Enabled, "window failure leaves hotkeys off");
        }
    }
}
