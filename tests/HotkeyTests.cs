using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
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
            internal readonly List<uint> Modifiers = new List<uint>();
            internal int FailAt = -1, Error = 1409, Disposals, FailedRelease = -1;
            internal HwndSourceHook Hook;
            internal bool Lost;
            public IntPtr Handle { get { return Lost ? IntPtr.Zero : new IntPtr(81); } }
            public bool Posted { get; set; }

            internal Hotkeys.IWindow Open(HwndSourceHook hook)
            {
                Hook = hook;
                Posted = true;
                return this;
            }

            public int Register(int id, uint modifiers, uint key)
            {
                if ((modifiers & 0x4000) == 0 || id <= 0 || id > 0xbfff || Ids.Contains(id))
                    throw new Exception("Invalid hotkey registration");
                if (Ids.Count == FailAt) return Error;
                Ids.Add(id);
                Keys.Add(key);
                Modifiers.Add(modifiers & ~0x4000u);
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
                return Send(Handle, 0x0312, Ids[index], (Keys[index] << 16) | Modifiers[index]);
            }
        }

        internal static void WindowRecovery(List<Panel> displays,Action<bool,string> expect)
        {
            foreach (bool busy in new[]{false,true}) {
                var first=new FakeWindow();
                var replacement=new FakeWindow { FailAt=busy ? 2 : -1 };
                var c=new Config { Hotkeys=true };
                int requests=0;
                using (var group=new Hotkeys(n=>{},n=>{},hook=>
                    (first.Disposals==0 ? first : replacement).Open(hook))) {
                    var ui=new Interface(c,true,b=>{},b=>true,delegate{},enable=>{
                        ++requests;
                        return group.Configure(enable,c.Shortcuts);
                    });
                    ui.KeysRegistered=()=>group.Enabled;
                    try {
                        var view=new View { Level=64,Status="",Panels=displays.Select(p=>p.Copy()).ToList() };
                        ui.Render(view);
                        ui.Render(view);
                        expect(requests==1 && group.Enabled,"healthy shortcut registrations survive refresh");
                        first.Lost=true;
                        ui.Render(view);
                        ui.Render(view);
                        expect(requests==2 && first.Disposals==1 && (busy ?
                            !c.Hotkeys && !group.Enabled && replacement.Released.Count==2 :
                            c.Hotkeys && group.Enabled && replacement.Press(0)),
                            busy ? "lost shortcut window conflict disables keys without retries" :
                            "refresh replaces a lost shortcut window without toggling the setting");
                    } finally { ui.Window.Close(); }
                }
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
            expect(w.Modifiers.All(m=>m==3), "system modifier defaults");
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

            var lost=new FakeWindow();
            var replacement=new FakeWindow();
            int count=0;
            using (var group=new Hotkeys(step=>count+=step,n=>{},hook=>
                (lost.Disposals==0 ? lost : replacement).Open(hook))) {
                expect(group.Configure(true)=="" && lost.Press(0),"initial simulated hotkey window");
                IntPtr former=lost.Handle;
                lost.Lost=true;
                expect(!group.Enabled && !lost.Send(former,0x312,lost.Ids[0],ShortcutSet.Default[0]),
                    "a destroyed HWND cannot keep global shortcuts active");
                expect(group.Configure(true)=="" && group.Enabled && lost.Disposals==1 &&
                    replacement.Ids.Count==6 && !lost.Ids.Intersect(replacement.Ids).Any(),
                    "rebuild all six registrations after a lost HWND");
                expect(!replacement.Send(former,0x312,lost.Ids[0],ShortcutSet.Default[0]) &&
                    replacement.Press(1) && count==0,"a reused HWND only accepts its new registrations");
            }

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
            AlternateBindings(expect);
        }

        static void AlternateBindings(Action<bool,string> expect)
        {
            var draft = ShortcutSet.Default.Draft();
            draft[0] = 0x410006;
            draft[3] = 0x720005;
            var custom = ShortcutSet.Create(draft);
            draft[0] = draft[1];
            expect(ShortcutSet.Create(draft) == null && custom[0]==0x410006 && ShortcutSet.Default[0]==0x210003,
                "duplicate ignored, isolated draft and defaults");
            expect(!ShortcutSet.Valid(0x7b0003) && !ShortcutSet.Valid(0x410008) && !ShortcutSet.Valid(0x410001) &&
                !ShortcutSet.Valid(0x410000) && !ShortcutSet.Valid(0x41000300) && !ShortcutSet.Valid(0x090003),
                "reserved F12, Windows key, single modifier, malformed virtual key and Tab rejected");
            expect(ShortcutSet.Valid(0xbb0006) && ShortcutSet.Valid(0x260003) && ShortcutSet.Valid(0x6d0005),
                "plus, arrow and keypad minus accepted");
            var c = new Config { Hotkeys=true, Shortcuts=custom };
            var stored = new Dictionary<string,object>();
            Prefs.Encode(c,(k,v)=>stored[k]=v);
            Func<Config> load = () => Prefs.Decode(k=>stored.ContainsKey(k) ? stored[k] : null);
            var restored = load();
            expect(restored.Hotkeys && restored.Shortcuts.Draft().SequenceEqual(custom.Draft()) &&
                c.Copy().Shortcuts==custom, "custom bindings survive profile and immutable worker copy");
            string[] raw = (string[])stored["Shortcuts"];
            foreach (string bad in new[]{null,"0100","0GGGGGGG","00410008","007B0003",raw[2]}) {
                raw[0] = bad;
                expect(load().Shortcuts==ShortcutSet.Default, "ignore invalid or duplicate profile chord "+bad);
            }
            stored["Shortcuts"] = new string[5];
            expect(load().Shortcuts==ShortcutSet.Default && ShortcutSet.Decode(null)==ShortcutSet.Default,
                "partial or pre-1.3 profile uses original shortcuts");
            int brightness = 0, mode = -1;
            var customWindow = new FakeWindow();
            using (var group = new Hotkeys(n=>brightness+=n, i=>mode=i, customWindow.Open)) {
                expect(group.Configure(true,custom)=="" && group.Configure(true,custom)=="" &&
                    customWindow.Modifiers.SequenceEqual(new uint[] {6,3,3,5,3,3}) && customWindow.Keys[0]==0x41,
                    "configured chord modifiers passed to Windows once");
                expect(!customWindow.Send(customWindow.Handle,0x312,customWindow.Ids[0],0x410003) &&
                    !customWindow.Send(customWindow.Handle,0x312,customWindow.Ids[0],0x210003) && brightness==0,
                    "wrong modifiers and stale defaults ignored");
                expect(customWindow.Press(0) && brightness==1 && customWindow.Press(3) && mode==1,
                    "custom brightness and preset bindings invoke original actions");
            }
            var busy = new FakeWindow { FailAt=3 };
            using (var group = new Hotkeys(n=>{}, n=>{}, busy.Open))
                expect(group.Configure(true,custom).Contains("Alt+Shift+F3") && !group.Enabled && busy.Released.Count==3,
                    "custom conflict includes actual shortcut and rolls back");
            var original = new FakeWindow();
            var swapped = new FakeWindow();
            var order = ShortcutSet.Default.Draft();
            order[0] = ShortcutSet.Default[1];
            order[1] = ShortcutSet.Default[0];
            using (var group = new Hotkeys(n=>brightness+=n, n=>{}, hook=>
                (original.Disposals==0 ? original : swapped).Open(hook))) {
                expect(group.Configure(true)=="" && group.Configure(true,ShortcutSet.Create(order))=="" &&
                    original.Released.Count==6 && !original.Ids.Intersect(swapped.Ids).Any() &&
                    !original.Press(0) && swapped.Press(1) && brightness==0,
                    "swapped bindings never reuse a stale registration ID");
            }
        }
    }

    internal static partial class Tests
    {
        static void ShortcutChanges(List<Panel> displays)
        {
            HotkeyTests.WindowRecovery(displays,Expect);
            var c = new Config { Hotkeys=true };
            var active = new List<bool>();
            int saved = 0;
            bool closed = false;
            var ui = new Interface(c,true,b=>++saved,b=>true,delegate{},enable => {
                active.Add(enable);
                return enable && c.Shortcuts[0]==0x410006 ? "Ctrl+Shift+A busy" : "";
            });
            var view = new View { Level=64, Status="Синхронизация включена",
                Panels=displays.Select(p=>p.Copy()).ToList() };
            ui.Render(view);
            ui.BeginKeyEdit();
            view.BlockKeys = true;
            ui.Render(view);
            view.BlockKeys = false;
            ui.Render(view);
            Expect(active.SequenceEqual(new[]{true,false}), "editor releases keys even across refreshes");
            int before = saved;
            var form = ui.ShortcutEditor(delegate { closed = true; });
            var save = Controls<Button>(form).Single(b=>b.IsDefault);
            var reset = Controls<Button>(form).Single(b=>(string)b.Content==L.Text("Reset to defaults"));
            var fields = Controls<Interface.ShortcutInput>(form).ToArray();
            var shift = ModifierKeys.Control | ModifierKeys.Shift;
            Expect(!fields[0].Capture(Key.Tab,ModifierKeys.None) && !fields[0].Capture(Key.Escape,ModifierKeys.None) &&
                fields[0].Capture(Key.LeftCtrl,ModifierKeys.Control) && fields[0].Text=="Ctrl+Alt+PageUp",
                "editor preserves keyboard navigation, cancel and modifier-only events");
            fields[0].Capture(Key.X,ModifierKeys.None);
            Expect(!save.IsEnabled && fields[0].Text=="—", "plain typing cannot bind global keys");
            fields[0].Capture(Key.PageDown,ModifierKeys.Control | ModifierKeys.Alt);
            Expect(!save.IsEnabled && Controls<TextBlock>(form).Any(t=>t.Text==L.Text("Use a different shortcut for each action.")),
                "editor flags duplicate entries");
            fields[1].Capture(Key.PageUp,ModifierKeys.Control | ModifierKeys.Alt);
            Expect(save.IsEnabled, "swap possible without intermediate registration");
            reset.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Expect(save.IsEnabled && fields[1].Text=="Ctrl+Alt+PageDown" && saved==before,
                "reset only affects draft");
            fields[0].Capture(Key.A,shift);
            save.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Expect(!closed && saved==before && c.Shortcuts==ShortcutSet.Default && c.Hotkeys &&
                Controls<TextBlock>(form).Any(t=>t.Text=="Ctrl+Shift+A busy"), "OS conflict keeps dialog and old settings");
            ui.EndKeyEdit();
            Expect(active.Last() && saved==before && c.Shortcuts==ShortcutSet.Default && c.Hotkeys,
                "cancel after conflict restores original registrations");
            ui.BeginKeyEdit();
            fields[0].Capture(Key.B,shift);
            fields[4].Capture(Key.F7,shift);
            save.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            int attempts = active.Count;
            ui.EndKeyEdit();
            Expect(closed && active.Last() && attempts==active.Count && saved==before+1 && c.Hotkeys &&
                c.Shortcuts[0]==0x420006 && Controls<TextBlock>(ui.HelpContent()).Any(t=>t.Text.Contains("Ctrl+Shift+B")),
                "accepted custom bindings saved once and displayed in help");
            var preset = Controls<Button>(ui.Get<Grid>("QuickPresets")).Single(b=>
                AutomationProperties.GetAcceleratorKey(b)=="Alt+3");
            Expect(((string)ui.Get<Button>("Increase").ToolTip).Contains("Ctrl+Shift+B") &&
                ((string)preset.ToolTip).Contains("Ctrl+Shift+F7") && ((string)preset.ToolTip).Contains("Alt+3"),
                "active custom and local shortcuts displayed together");
            ui.PauseFor(5);
            Expect(!((string)preset.ToolTip).Contains("Ctrl+Shift+F7"), "released global shortcut removed from tooltip");
            attempts = active.Count;
            ui.BeginKeyEdit();
            reset.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            save.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            ui.EndKeyEdit();
            Expect(!active.Last() && active.Count==attempts && c.Shortcuts==ShortcutSet.Default,
                "no key reservations while paused, even when saving");
            ui.Window.Close();
        }

        static void LocalizedShortcutEditor(Interface ui, string folder, string tag)
        {
            var form = ui.ShortcutEditor(delegate{});
            form.Language = ui.Window.Language;
            form.FlowDirection = ui.Window.FlowDirection;
            System.Windows.Documents.TextElement.SetFontFamily(form,ui.Window.FontFamily);
            form.Measure(new Size(510,600));
            int h = (int)Math.Ceiling(form.DesiredSize.Height);
            form.Arrange(new Rect(0,0,510,h));
            form.UpdateLayout();
            var fields = Controls<Interface.ShortcutInput>(form).ToArray();
            Expect(fields.Length==6 && fields.All(f=>f.IsReadOnly && f.ActualWidth>=180 &&
                f.FlowDirection==FlowDirection.LeftToRight && !String.IsNullOrEmpty(AutomationProperties.GetName(f))),
                tag+" shortcut names and display order");
            if (tag=="en" || tag=="ru" || tag=="ar") Image(form,folder,tag+"-shortcuts",510,h);
            form.Measure(new Size(420,330));
            form.Arrange(new Rect(0,0,420,330));
            form.UpdateLayout();
            var save = Controls<Button>(form).Single(b=>b.IsDefault);
            var scroll = Controls<ScrollViewer>(form).Single();
            Expect(save.ActualWidth>0 && save.TranslatePoint(new Point(),form).Y+save.ActualHeight<=331 &&
                scroll.ScrollableHeight>0 && scroll.ActualHeight>0,tag+" shortcut form actions reachable in a short window");
        }
    }
}
