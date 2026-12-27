using System;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows.Interop;

namespace LumaPair
{
    // Owned by the UI thread. A paused or disabled controller reserves no keys.
    internal sealed class Hotkeys : IDisposable
    {
        const int HotkeyMessage = 0x0312, AlreadyRegistered = 1409;
        const uint ControlAlt = 0x0002 | 0x0001, NoRepeat = 0x4000;
        static readonly uint[] Keys = { 0x21, 0x22, 0x31, 0x32, 0x33, 0x34 };
        static readonly string[] Names = { "PageUp", "PageDown", "1", "2", "3", "4" };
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

        internal bool Enabled { get { return !disposed && registered == Keys.Length; } }

        internal string Configure(bool enable)
        {
            if (disposed) return enable ? L.Text("Keyboard shortcut handling has stopped.") : "";
            if (!enable) return Release();
            if (Enabled) return "";

            // Rotate the registration IDs so late messages from a prior activation
            // cannot match even if Windows reuses the same HWND.
            int next = 1 + (Guid.NewGuid().GetHashCode() & 0x7fff);
            firstId = next == firstId ? next + 1 : next;
            try {
                window = create(hook);
                if (window == null || window.Handle == IntPtr.Zero)
                    return L.Text("Could not create a window for global shortcuts.");
                for (; registered < Keys.Length; ++registered) {
                    int error = window.Register(firstId + registered, ControlAlt | NoRepeat, Keys[registered]);
                    if (error == 0) continue;
                    string name = "Ctrl+Alt+" + Names[registered];
                    return error == AlreadyRegistered
                        ? L.Text("Shortcut") + " " + name + " " + L.Text("is in use. LumaPair global shortcuts are off.")
                        : L.Text("Windows could not register") + " " + name + " " + L.Text("(code") + " " + error + ").";
                }
                return "";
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
            if (lParam.ToInt64() != ((Keys[index] << 16) | ControlAlt)) return IntPtr.Zero;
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
