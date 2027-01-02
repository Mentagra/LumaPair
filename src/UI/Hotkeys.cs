using System;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Input;
using System.Windows.Interop;

namespace LumaPair
{
    // Immutable so that worker snapshots never share a mutable editor buffer.
    // Each value uses the same virtual key and modifier layout as WM_HOTKEY.
    internal sealed class ShortcutSet
    {
        internal const int Count = 6;
        internal static readonly ShortcutSet Default = new ShortcutSet(new uint[] {
            0x210003, 0x220003, 0x310003, 0x320003, 0x330003, 0x340003
        });
        readonly uint[] values;

        ShortcutSet(uint[] keys) { values = (uint[])keys.Clone(); }
        internal uint this[int index] { get { return values[index]; } }
        internal uint[] Draft() { return (uint[])values.Clone(); }
        internal string[] Encode()
        {
            return values.Select(v => v.ToString("X8",CultureInfo.InvariantCulture)).ToArray();
        }

        internal static ShortcutSet Decode(string[] stored)
        {
            if (stored == null || stored.Length != Count) return Default;
            uint[] keys = new uint[Count];
            for (int i=0; i<Count; i++)
                if (stored[i] == null || stored[i].Length != 8 ||
                    !UInt32.TryParse(stored[i],NumberStyles.AllowHexSpecifier,CultureInfo.InvariantCulture,out keys[i]))
                    return Default;
            return Create(keys) ?? Default;
        }

        internal static ShortcutSet Create(uint[] keys)
        {
            if (keys == null || keys.Length != Count || !keys.All(Valid) || keys.Distinct().Count() != Count)
                return null;
            return keys.SequenceEqual(Default.values) ? Default : new ShortcutSet(keys);
        }

        internal static bool Valid(uint chord)
        {
            uint mods = chord & 0xffff, key = chord >> 16;
            // Two modifiers avoid taking over text input, Windows shortcuts and our own
            // local Alt+1–4 / Ctrl+1–4. F12 is reserved for debuggers.
            if (mods != 3 && mods != 5 && mods != 6) return false;
            return (key >= 0x21 && key <= 0x28) || (key >= 0x30 && key <= 0x39) ||
                (key >= 0x41 && key <= 0x5a) || (key >= 0x60 && key <= 0x69) ||
                (key >= 0x70 && key <= 0x7a) ||
                key == 0x6b || key == 0x6d || key == 0xbb || key == 0xbd;
        }

        internal static string Name(uint chord)
        {
            int key = (int)(chord >> 16);
            string prefix = (chord & 0xffff) == 3 ? "Ctrl+Alt+" : (chord & 0xffff) == 5 ? "Alt+Shift+" : "Ctrl+Shift+";
            string name;
            switch (key) {
                case 0x21: name = "PageUp"; break;
                case 0x22: name = "PageDown"; break;
                case 0x6b: name = "Num+"; break;
                case 0x6d: name = "Num−"; break;
                case 0xbb: name = "+"; break;
                case 0xbd: name = "−"; break;
                default: name = key >= 0x30 && key <= 0x39 ? ((char)key).ToString() :
                    KeyInterop.KeyFromVirtualKey(key).ToString(); break;
            }
            return prefix + name;
        }
    }

    // Owned by the UI thread. A paused or disabled controller reserves no keys.
    internal sealed class Hotkeys : IDisposable
    {
        const int HotkeyMessage = 0x0312, AlreadyRegistered = 1409;
        const uint NoRepeat = 0x4000;
        ShortcutSet active;
        readonly Action<int> adjust, preset;
        readonly Func<HwndSourceHook, IWindow> create;
        readonly HwndSourceHook hook;
        IWindow window;
        int firstId, registered;
        bool disposed;

        internal interface IWindow : IDisposable
        {
            IntPtr Handle { get; }
            bool Posted { get; }
            int Register(int id, uint modifiers, uint key);
            bool Unregister(int id);
        }

        sealed class MessageWindow : IWindow
        {
            [DllImport("user32.dll", SetLastError=true)]
            static extern bool RegisterHotKey(IntPtr hwnd, int id, uint modifiers, uint key);
            [DllImport("user32.dll", SetLastError=true)]
            static extern bool UnregisterHotKey(IntPtr hwnd, int id);
            [DllImport("user32.dll")]
            static extern uint InSendMessageEx(IntPtr reserved);

            readonly HwndSource source;
            internal MessageWindow(HwndSourceHook handler)
            {
                source = new HwndSource(new HwndSourceParameters("LumaPair.Shortcuts") {
                    ParentWindow = new IntPtr(-3), // HWND_MESSAGE
                    WindowStyle = 0, Width = 1, Height = 1, HwndSourceHook = handler
                });
            }
            public IntPtr Handle { get { return source.IsDisposed ? IntPtr.Zero : source.Handle; } }
            public bool Posted { get { return InSendMessageEx(IntPtr.Zero) == 0; } }
            public int Register(int id, uint modifiers, uint key)
            {
                IntPtr hwnd = Handle;
                if (hwnd == IntPtr.Zero) return 1400; // Never register a thread-wide hotkey.
                if (RegisterHotKey(hwnd, id, modifiers, key)) return 0;
                int error = Marshal.GetLastWin32Error();
                return error == 0 ? -1 : error;
            }
            public bool Unregister(int id)
            {
                IntPtr hwnd = Handle;
                return hwnd == IntPtr.Zero || UnregisterHotKey(hwnd, id);
            }
            public void Dispose() { if (!source.IsDisposed) source.Dispose(); }
        }

        internal Hotkeys(Action<int> adjust, Action<int> preset)
            : this(adjust, preset, handler => new MessageWindow(handler)) { }

        internal Hotkeys(Action<int> adjust, Action<int> preset, Func<HwndSourceHook,IWindow> create)
        {
            if (adjust == null || preset == null || create == null) throw new ArgumentNullException();
            this.adjust = adjust;
            this.preset = preset;
            this.create = create;
            hook = Receive;
        }

        internal bool Enabled {
            get { return !disposed && registered == ShortcutSet.Count && window != null && window.Handle != IntPtr.Zero; }
        }

        internal string Configure(bool enable)
        {
            return Configure(enable, ShortcutSet.Default);
        }

        internal string Configure(bool enable, ShortcutSet shortcuts)
        {
            if (disposed) return enable ? L.Text("Keyboard shortcut handling has stopped.") : "";
            if (!enable) return Release();
            if (Enabled && active == shortcuts) return "";
            // The native window can be destroyed independently of this
            // object. Clear its stale registration count before opening another.
            if (window != null) {
                string error = Release();
                if (error.Length != 0) return error;
            }
            active = shortcuts;

            // Rotate the registration IDs so late messages from a prior activation
            // cannot match even if Windows reuses the same HWND.
            int next = 1 + (Guid.NewGuid().GetHashCode() & 0x7fff);
            // A chord may move to a different action in the next group. Keep the
            // entire ID range disjoint even when two actions swap their bindings.
            firstId = Math.Abs(next-firstId) < ShortcutSet.Count ? next+ShortcutSet.Count*2 : next;
            try {
                window = create(hook);
                if (window == null || window.Handle == IntPtr.Zero)
                    return L.Text("Could not create a window for global shortcuts.");
                for (; registered < ShortcutSet.Count; ++registered) {
                    uint chord = active[registered];
                    int error = window.Register(firstId + registered, (chord & 0xffff) | NoRepeat, chord >> 16);
                    if (error == 0) continue;
                    string name = ShortcutSet.Name(chord);
                    return error == AlreadyRegistered
                        ? L.Text("Shortcut") + " " + name + " " + L.Text("is in use. LumaPair global shortcuts are off.")
                        : L.Text("Windows could not register") + " " + name + " " + L.Text("(code") + " " + error + ").";
                }
                return Enabled ? "" : L.Text("Could not create a window for global shortcuts.");
            } catch (Win32Exception e) {
                return L.Text("Could not enable global shortcuts (code") + " " + e.NativeErrorCode + ").";
            } catch (InvalidOperationException) {
                return L.Text("Global shortcuts are currently unavailable.");
            } finally {
                if (!Enabled) Release();
            }
        }

        IntPtr Receive(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (handled || message != HotkeyMessage || !Enabled || hwnd == IntPtr.Zero ||
                hwnd != window.Handle || !window.Posted) return IntPtr.Zero;
            long id = wParam.ToInt64();
            if (id < firstId || id >= firstId + registered) return IntPtr.Zero;
            int index = (int)(id - firstId);
            // WM_HOTKEY packs the virtual key above the actual modifier bits.
            // MOD_NOREPEAT is a registration option, not a pressed key.
            if (lParam.ToInt64() != active[index]) return IntPtr.Zero;
            handled = true;
            if (index < 2) adjust(index == 0 ? 1 : -1);
            else preset(index - 2);
            return IntPtr.Zero;
        }

        string Release()
        {
            IWindow previous = window;
            int count = registered;
            registered = 0;
            window = null;
            if (previous == null) return "";
            bool ok = true;
            try {
                for (int i = count - 1; i >= 0; --i)
                    if (!previous.Unregister(firstId + i)) ok = false;
            } finally {
                previous.Dispose();
            }
            return ok ? "" : L.Text("Windows did not confirm that all shortcuts were released.");
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            Release();
        }
    }
}
