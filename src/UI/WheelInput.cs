using System;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Threading;
using Forms = System.Windows.Forms;

namespace LumaPair
{
    // The shell does not forward WM_MOUSEWHEEL to NotifyIcon. Only arm the tray
    // gesture while our own icon is hovered. Alt+wheel is a separate opt-in.
    internal sealed class WheelInput : IDisposable
    {
        const int Wheel = 0x020A, MouseLL = 14;
        readonly Forms.NotifyIcon icon;
        readonly Dispatcher ui = Dispatcher.CurrentDispatcher;
        readonly Action<int> common;
        readonly Action<string,int> perDisplay;
        readonly Func<IListener> create;
        readonly DispatcherTimer hover = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(170) };
        bool tray, disposed;
        int? failedAt;
        internal Action<bool> AvailabilityChanged;
        volatile string[] devices = new string[0];
        volatile HitBox hit;
        volatile IListener listener;

        [StructLayout(LayoutKind.Sequential)]
        struct Point { internal int X, Y; }
        [StructLayout(LayoutKind.Sequential)]
        internal struct Rect
        {
            internal int Left, Top, Right, Bottom;
            internal bool Contains(int x, int y)
            {
                return x >= Left && x < Right && y >= Top && y < Bottom;
            }
        }
        [StructLayout(LayoutKind.Sequential)]
        struct IconId
        {
            internal int Size;
            internal IntPtr Window;
            internal int Id;
            internal Guid Guid;
        }
        [StructLayout(LayoutKind.Sequential, CharSet=CharSet.Unicode)]
        struct MonitorInfo
        {
            internal int Size;
            internal Rect Monitor, Work;
            internal int Flags;
            [MarshalAs(UnmanagedType.ByValTStr,SizeConst=32)] internal string Device;
        }

        delegate IntPtr Hook(int code, IntPtr message, IntPtr data);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)]
        static extern IntPtr SetWindowsHookEx(int type, Hook callback, IntPtr module, uint thread);
        [DllImport("user32.dll")] static extern bool UnhookWindowsHookEx(IntPtr hook);
        [DllImport("user32.dll")] static extern IntPtr CallNextHookEx(IntPtr hook, int code, IntPtr message, IntPtr data);
        [DllImport("kernel32.dll",CharSet=CharSet.Unicode)] static extern IntPtr GetModuleHandle(string name);
        [DllImport("user32.dll")] static extern short GetAsyncKeyState(int key);
        [DllImport("user32.dll")] static extern bool GetPhysicalCursorPos(out Point point);
        [DllImport("user32.dll")] static extern IntPtr WindowFromPhysicalPoint(Point point);
        [DllImport("user32.dll")] static extern IntPtr MonitorFromPoint(Point point, uint flags);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)]
        static extern bool GetMonitorInfo(IntPtr handle, ref MonitorInfo info);
        [DllImport("user32.dll")] static extern IntPtr SetThreadDpiAwarenessContext(IntPtr context);
        [DllImport("shell32.dll")] static extern int Shell_NotifyIconGetRect(ref IconId id, out Rect rect);

        // NotifyIcon on .NET Framework 4.8 does not publicly expose its shell ID.
        // If the implementation changes, never guess the slot or use a nearby icon.
        const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        static readonly FieldInfo WindowField = typeof(Forms.NotifyIcon).GetField("window", Private);
        static readonly FieldInfo IdField = typeof(Forms.NotifyIcon).GetField("id", Private);

        internal sealed class HitBox
        {
            internal readonly Rect Rect;
            internal readonly IntPtr Window;
            readonly int tick;
            internal HitBox(Rect rect, IntPtr window, int tick)
            {
                Rect = rect; Window = window; this.tick = tick;
            }
            internal bool Matches(int x, int y, int now)
            {
                return unchecked((uint)(now - tick)) < 500 && Rect.Contains(x, y);
            }
        }

        internal WheelInput(Forms.NotifyIcon icon, Action<int> common, Action<string,int> perDisplay)
            : this(icon,common,perDisplay,null) { }

        internal WheelInput(Forms.NotifyIcon icon, Action<int> common, Action<string,int> perDisplay,
            Func<IListener> create)
        {
            if (icon == null || common == null || perDisplay == null) throw new ArgumentNullException();
            this.icon = icon;
            this.common = common;
            this.perDisplay = perDisplay;
            this.create = create ?? (() => new Listener(this));
            icon.MouseMove += OnHover;
            hover.Tick += delegate { RefreshHover(); };
        }

        internal bool Configure(bool trayEnabled, string[] altDevices)
        {
            if (disposed) return false;
            bool supported = WindowField != null && IdField != null && IdField.FieldType == typeof(int) &&
                typeof(Forms.NativeWindow).IsAssignableFrom(WindowField.FieldType);
            tray = trayEnabled && supported;
            if (!tray) { hover.Stop(); hit = null; }
            string[] next = altDevices ?? new string[0];
            if (!devices.SequenceEqual(next))
                devices = next.Where(s => !String.IsNullOrEmpty(s)).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
            return UpdateListener() && tray == trayEnabled;
        }

        void OnHover(object sender, Forms.MouseEventArgs e)
        {
            if (tray && !hover.IsEnabled) RefreshHover();
        }

        // Query Explorer on the UI timer, never inside the hook. Reacquire both
        // the native window and the bounds after Explorer/overflow flyout changes.
        HitBox FindIcon()
        {
            if (!tray || !icon.Visible || (icon.ContextMenuStrip != null && icon.ContextMenuStrip.Visible))
                return null;
            var window = WindowField.GetValue(icon) as Forms.NativeWindow;
            if (window == null || window.Handle == IntPtr.Zero) return null;
            IconId id = new IconId {
                Size = Marshal.SizeOf(typeof(IconId)), Window = window.Handle, Id = (int)IdField.GetValue(icon)
            };
            Rect bounds;
            Point point;
            IntPtr prior = EnterPhysicalCoordinates();
            try {
                if (Shell_NotifyIconGetRect(ref id, out bounds) != 0 || !GetPhysicalCursorPos(out point) ||
                    !bounds.Contains(point.X,point.Y)) return null;
                IntPtr target = WindowFromPhysicalPoint(point);
                if (target == IntPtr.Zero || (hit != null && target != hit.Window)) return null;
                return new HitBox(bounds, target, Environment.TickCount);
            } finally {
                if (prior != IntPtr.Zero) SetThreadDpiAwarenessContext(prior);
            }
        }

        static IntPtr EnterPhysicalCoordinates()
        {
            try { return SetThreadDpiAwarenessContext(new IntPtr(-3)); } // DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE
            catch (EntryPointNotFoundException) { return IntPtr.Zero; } // Windows 10 before 1607
        }

        void RefreshHover()
        {
            try { hit = FindIcon(); }
            catch (MemberAccessException) { hit = null; }
            catch (System.Security.SecurityException) { hit = null; }
            hover.IsEnabled = hit != null;
            if (!UpdateListener() && AvailabilityChanged != null) AvailabilityChanged(false);
        }

        bool UpdateListener()
        {
            if (hit == null && devices.Length == 0) {
                failedAt = null;
                var old = listener;
                listener = null;
                if (old != null) old.Stop();
                return true;
            }
            if (listener != null) return true;
            if (failedAt.HasValue && unchecked((uint)(Environment.TickCount-failedAt.Value)) < 5000) return false;
            var fresh = create();
            if (!fresh.Start()) { failedAt = Environment.TickCount; return false; }
            listener = fresh;
            if (failedAt.HasValue && AvailabilityChanged != null) AvailabilityChanged(true);
            failedAt = null;
            return true;
        }

        // One notch may be split into several deltas by a high-resolution wheel.
        // Never transfer a partial notch to another monitor or another gesture.
        internal sealed class Gesture
        {
            string previous;
            int remainder, last;
            internal int Add(string target, int delta, int now)
            {
                if (previous != target || unchecked((uint)(now - last)) >= 600) remainder = 0;
                previous = target;
                last = now;
                remainder += delta;
                int steps = remainder / 120;
                remainder %= 120;
                return steps;
            }
        }

        internal static int Delta(int code, IntPtr message, int data, int flags)
        {
            // Exclude injected events (both LLMHF_* bits), horizontal scroll and all other input.
            return code == 0 && message == new IntPtr(Wheel) && (flags & 3) == 0 ? data >> 16 : 0;
        }

        internal static string Target(bool alt, bool otherModifiers, bool overIcon, string device, string[] allowed)
        {
            if (otherModifiers) return null;
            if (!alt) return overIcon ? "" : null;
            if (!String.IsNullOrEmpty(device))
                foreach (string item in allowed)
                    if (String.Equals(item,device,StringComparison.OrdinalIgnoreCase)) return item;
            return null;
        }

        internal interface IListener
        {
            bool Start();
            void Stop();
        }

        // Windows dispatches low-level callbacks on the registering thread.
        // This private message pump is independent of WPF layout and DDC work.
        sealed class Listener : IListener
        {
            readonly WheelInput owner;
            readonly Gesture gesture = new Gesture();
            readonly Hook callback;
            readonly object starting = new object();
            bool abandoned;
            Dispatcher pump;
            internal Listener(WheelInput owner) { this.owner = owner; callback = Receive; }

            public bool Start()
            {
                lock (starting) {
                    new Thread(Run) { IsBackground = true, Name = "LumaPair.Wheel" }.Start();
                    // Explorer and the UI must not wait on a stalled listener.
                    Monitor.Wait(starting,250);
                    abandoned = pump == null;
                    return pump != null;
                }
            }

            void Run()
            {
                IntPtr handle = IntPtr.Zero;
                Dispatcher dispatcher = null;
                try {
                    try {
                        EnterPhysicalCoordinates();
                        dispatcher = Dispatcher.CurrentDispatcher;
                        handle = SetWindowsHookEx(MouseLL, callback, GetModuleHandle(null), 0);
                    } catch (System.ComponentModel.Win32Exception) { return; }
                      catch (System.Security.SecurityException) { return; }
                    finally {
                        lock (starting) {
                            if (!abandoned && handle != IntPtr.Zero) pump = dispatcher;
                            Monitor.Pulse(starting);
                        }
                    }
                    if (pump != null) Dispatcher.Run();
                } finally {
                    if (handle != IntPtr.Zero) UnhookWindowsHookEx(handle);
                    GC.KeepAlive(callback);
                }
            }

            public void Stop() { pump.BeginInvokeShutdown(DispatcherPriority.Send); }

            IntPtr Receive(int code, IntPtr message, IntPtr data)
            {
                if (code == 0 && message == new IntPtr(Wheel) && owner.listener == this && data != IntPtr.Zero) {
                    // Read only the point, signed delta and injection flags of MSLLHOOKSTRUCT.
                    int delta = Delta(code, message, Marshal.ReadInt32(data,8), Marshal.ReadInt32(data,12));
                    if (delta != 0 && Handle(delta, new Point { X=Marshal.ReadInt32(data), Y=Marshal.ReadInt32(data,4) }))
                        return new IntPtr(1);
                }
                return CallNextHookEx(IntPtr.Zero,code,message,data);
            }

            bool Handle(int delta, Point point)
            {
                int now = Environment.TickCount;
                HitBox box = owner.hit;
                string[] current = owner.devices;
                bool over = box != null && box.Matches(point.X,point.Y,now);
                if (!over && current.Length == 0) return false;
                bool alt = GetAsyncKeyState(0x12) < 0;
                if ((alt && current.Length == 0) || (!alt && !over)) return false;
                bool other = GetAsyncKeyState(0x10) < 0 || GetAsyncKeyState(0x11) < 0 ||
                    GetAsyncKeyState(0x5B) < 0 || GetAsyncKeyState(0x5C) < 0;
                string device = null;
                if (alt && !other) {
                    var monitor = MonitorFromPoint(point,0);
                    var info = new MonitorInfo { Size=Marshal.SizeOf(typeof(MonitorInfo)) };
                    if (monitor != IntPtr.Zero && GetMonitorInfo(monitor,ref info)) device = info.Device;
                }
                string target = Target(alt,other,over,device,current);
                if (target == null || owner.ui.HasShutdownStarted || owner.listener != this) return false;
                int steps = gesture.Add(target,delta,now);
                return steps == 0 || Queue(target,steps,current);
            }

            bool Queue(string target, int steps, string[] current)
            {
                try {
                    return owner.ui.BeginInvoke(DispatcherPriority.Input,new Action(delegate {
                        if (owner.listener != this || owner.disposed) return;
                        if (target == "") {
                            if (owner.tray) owner.common(steps);
                        } else if (current == owner.devices) owner.perDisplay(target,steps);
                    })).Status != DispatcherOperationStatus.Aborted;
                } catch (InvalidOperationException) { return false; }
            }
        }

        public void Dispose()
        {
            if (disposed) return;
            icon.MouseMove -= OnHover;
            Configure(false,null);
            disposed = true;
        }
    }
}
