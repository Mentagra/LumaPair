using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using Microsoft.Win32;

namespace LumaPair
{
    internal sealed class Sensors : IDisposable
    {
        static readonly Guid LidSwitch = new Guid("BA3E0F4D-B817-4094-A2D1-D56379E6A0F3");
        static readonly Guid SessionDisplay = new Guid("2B84C20E-AD23-4DDF-93DB-05FFBD7EFCA5");
        static readonly Guid PowerSource = new Guid("5D3E9A59-E9D5-4B00-A6BD-FF34FF516548");

        [UnmanagedFunctionPointer(CallingConvention.Winapi)]
        delegate uint Notify(IntPtr context, uint type, IntPtr data);
        [StructLayout(LayoutKind.Sequential)]
        struct Subscription { public IntPtr Callback, Context; }
        [StructLayout(LayoutKind.Sequential)]
        struct PowerStatus { public byte Ac, Flags, Percent, Saver; public int Remaining, Full; }
        [StructLayout(LayoutKind.Sequential)]
        struct LastInput { public uint Size, Time; }

        [DllImport("powrprof.dll")]
        static extern uint PowerSettingRegisterNotification(ref Guid setting, uint flags,
            ref Subscription recipient, out IntPtr cookie);
        [DllImport("powrprof.dll")] static extern uint PowerSettingUnregisterNotification(IntPtr cookie);
        [DllImport("kernel32.dll")] static extern uint SetThreadExecutionState(uint flags);
        [DllImport("kernel32.dll")] static extern bool GetSystemPowerStatus(out PowerStatus status);
        [DllImport("kernel32.dll")] static extern uint WTSGetActiveConsoleSessionId();
        [DllImport("user32.dll")] static extern bool GetLastInputInfo(ref LastInput input);
        [DllImport("wtsapi32.dll", ExactSpelling = true)]
        static extern bool WTSQuerySessionInformationW(IntPtr server, uint id, int infoClass,
            out IntPtr data, out uint bytes);
        [DllImport("wtsapi32.dll")] static extern void WTSFreeMemory(IntPtr data);

        // A late native notification can safely reach this permanent delegate after disposal.
        static readonly Notify Callback = Receive;
        static readonly ConcurrentDictionary<IntPtr, Sensors> Active = new ConcurrentDictionary<IntPtr, Sensors>();
        static long nextId;
        readonly IntPtr id = new IntPtr(Interlocked.Increment(ref nextId));
        readonly uint session;
        readonly IntPtr displayCookie, supplyCookie;
        readonly object lidRegistration = new object();
        IntPtr lidCookie;
        readonly Action changed, resumed;
        volatile int lid = -1, display = -1;
        volatile bool locked, suspended;
        int disposed;

        internal int Lid { get { return lid; } }
        internal int Display { get { return display; } }
        internal bool Locked { get { return locked; } }
        internal bool Suspended { get { return suspended; } }
        internal bool Local { get { return session != 0 && session == WTSGetActiveConsoleSessionId(); } }
        internal int Supply
        {
            get
            {
                // Use ACLineStatus even after resume. Its AC/DC values are inverse to PoAc/PoDc.
                PowerStatus s;
                return GetSystemPowerStatus(out s) && s.Ac <= 1 ? s.Ac : -1;
            }
        }
        internal int IdleSeconds
        {
            get
            {
                var input = new LastInput { Size = (uint)Marshal.SizeOf(typeof(LastInput)) };
                if (!GetLastInputInfo(ref input)) return 0;
                uint elapsed = unchecked((uint)Environment.TickCount - input.Time);
                // Allow for tick rollover and a slightly future-dated input timestamp.
                return elapsed > uint.MaxValue - 60000 ? 0 : (int)(elapsed / 1000);
            }
        }

        internal Sensors(Action changed, bool powerOnly = false, Action resumed = null)
        {
            this.changed = changed;
            this.resumed = resumed;
            using (var current = Process.GetCurrentProcess()) session = (uint)current.SessionId;
            Active[id] = this;
            try
            {
                if (powerOnly) { RefreshLid(); return; }
                SystemEvents.SessionSwitch += SessionChanged;
                SystemEvents.PowerModeChanged += ModeChanged;
                ReadLockState();
                RefreshLid();
                displayCookie = Register(SessionDisplay);
                supplyCookie = Register(PowerSource);
                Signal();
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        IntPtr Register(Guid setting)
        {
            const uint DeviceNotifyCallback = 2;
            var sub = new Subscription { Callback = Marshal.GetFunctionPointerForDelegate(Callback), Context = id };
            IntPtr cookie;
            return PowerSettingRegisterNotification(ref setting, DeviceNotifyCallback, ref sub, out cookie) == 0
                ? cookie : IntPtr.Zero;
        }

        internal void RefreshLid()
        {
            // A transition while asleep may not have reached the previous
            // subscription. Registration requests a fresh initial OS callback.
            lock (lidRegistration) {
                if (Volatile.Read(ref disposed) != 0) return;
                IntPtr fresh = Register(LidSwitch);
                if (fresh == IntPtr.Zero) return;
                if (lidCookie != IntPtr.Zero) PowerSettingUnregisterNotification(lidCookie);
                lidCookie = fresh;
            }
        }

        static uint Receive(IntPtr context, uint type, IntPtr data)
        {
            const uint PowerSettingChange = 0x8013;
            Sensors target;
            if (type != PowerSettingChange || data == IntPtr.Zero || !Active.TryGetValue(context, out target))
                return 0;
            // POWERBROADCAST_SETTING contains a GUID, the byte count, then the value.
            if (Marshal.ReadInt32(data, 16) < 4) return 0;
            Guid setting = (Guid)Marshal.PtrToStructure(data, typeof(Guid));
            int value = Marshal.ReadInt32(data, 20);
            if (setting == LidSwitch) target.lid = value == 0 || value == 1 ? value : -1;
            else if (setting == SessionDisplay) target.display = value >= 0 && value <= 2 ? value : -1;
            // Supply is read directly when needed, including if the subscription failed.
            target.Signal();
            return 0;
        }

        void ReadLockState()
        {
            const int SessionInfoEx = 25;
            IntPtr data;
            uint bytes;
            if (!WTSQuerySessionInformationW(IntPtr.Zero, session, SessionInfoEx, out data, out bytes)) return;
            try
            {
                // WTSINFOEXW x64: level, padding, then session ID, state, and lock flags.
                if (bytes < 20 || data == IntPtr.Zero || Marshal.ReadInt32(data) != 1 ||
                    (uint)Marshal.ReadInt32(data, 8) != session) return;
                int flags = Marshal.ReadInt32(data, 16);
                if (flags == 0 || flags == 1) locked = flags == 0;
            }
            finally { WTSFreeMemory(data); }
        }

        void SessionChanged(object sender, SessionSwitchEventArgs e)
        {
            if (e.Reason == SessionSwitchReason.SessionLock) locked = true;
            else if (e.Reason == SessionSwitchReason.SessionUnlock) locked = false;
            else ReadLockState();
            Signal();
        }

        void ModeChanged(object sender, PowerModeChangedEventArgs e)
        {
            if (e.Mode == PowerModes.Suspend) suspended = true;
            else if (e.Mode == PowerModes.Resume)
            {
                RefreshLid();
                ReadLockState();
                suspended = false;
            }
            // A suspend and resume can both arrive while the worker is asleep.
            // Preserve the edge even when it never sampled suspended == true.
            Signal(e.Mode == PowerModes.Resume);
        }

        void Signal(bool resume = false)
        {
            Action notify=resume && resumed!=null ? resumed : changed;
            if (Volatile.Read(ref disposed) != 0 || notify == null) return;
            try { notify(); }
            catch (Exception) { /* Never propagate consumer errors into a Windows callback. */ }
        }

        // Both transitions belong to the same caller thread. Leave the display timer alone.
        internal static bool Hold(bool enabled)
        {
            const uint Continuous = 0x80000000, SystemRequired = 1;
            return SetThreadExecutionState(enabled ? Continuous | SystemRequired : Continuous) != 0;
        }

        public void Dispose()
        {
            if (Interlocked.Exchange(ref disposed, 1) != 0) return;
            Sensors unused;
            Active.TryRemove(id, out unused);
            if (session != 0) {
                SystemEvents.SessionSwitch -= SessionChanged;
                SystemEvents.PowerModeChanged -= ModeChanged;
            }
            if (supplyCookie != IntPtr.Zero) PowerSettingUnregisterNotification(supplyCookie);
            if (displayCookie != IntPtr.Zero) PowerSettingUnregisterNotification(displayCookie);
            lock (lidRegistration) {
                if (lidCookie != IntPtr.Zero) PowerSettingUnregisterNotification(lidCookie);
            }
        }
    }
}
