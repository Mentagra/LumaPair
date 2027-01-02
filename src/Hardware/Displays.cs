using System;
using System.Collections.Generic;
using System.Management;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading;

namespace LumaPair
{
    // Called only in an isolated process on the local console. A stale
    // HMONITOR or display index is never used to identify a saved selection.
    internal static partial class Displays
    {
        const byte Brightness = 0x10, PowerMode = 0xD6;
        const string Missing = "Экран отключён или изменилось подключение";
        const string Ambiguous = "Неоднозначное подключение. Включите расширение экранов";
        const string NoBrightness = "Яркость недоступна. Проверьте DDC/CI в меню монитора";
        const string Unverified = "Экран не подтвердил новую яркость";
        const string Asleep = "Монитор выключен или в режиме ожидания";

        [StructLayout(LayoutKind.Sequential, CharSet=CharSet.Unicode)]
        struct Physical {
            internal IntPtr Handle;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst=128)] internal string Description;
        }
        [StructLayout(LayoutKind.Sequential, CharSet=CharSet.Unicode)]
        struct Info {
            internal int Size, X, Y, Right, Bottom, WorkX, WorkY, WorkRight, WorkBottom, Flags;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst=32)] internal string Name;
        }
        [StructLayout(LayoutKind.Sequential, CharSet=CharSet.Unicode)]
        struct Device {
            internal int Size;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst=32)] internal string Name;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst=128)] internal string Description;
            internal int Flags;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst=128)] internal string Id;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst=128)] internal string Key;
        }
        delegate bool Callback(IntPtr monitor, IntPtr dc, IntPtr rect, IntPtr data);
        [DllImport("user32.dll")] static extern bool EnumDisplayMonitors(IntPtr dc, IntPtr rect, Callback callback, IntPtr data);
        [DllImport("user32.dll", CharSet=CharSet.Unicode)] static extern bool GetMonitorInfo(IntPtr monitor, ref Info info);
        [DllImport("user32.dll", CharSet=CharSet.Unicode)] static extern bool EnumDisplayDevices(string name, uint index, ref Device device, uint flags);
        [DllImport("kernel32.dll")] static extern uint WTSGetActiveConsoleSessionId();
        [DllImport("dxva2.dll")] static extern bool GetNumberOfPhysicalMonitorsFromHMONITOR(IntPtr monitor, out uint count);
        [DllImport("dxva2.dll")] static extern bool GetPhysicalMonitorsFromHMONITOR(IntPtr monitor, uint count, [Out] Physical[] items);
        [DllImport("dxva2.dll")] static extern bool DestroyPhysicalMonitors(uint count, Physical[] items);
        [DllImport("dxva2.dll")] static extern bool GetVCPFeatureAndVCPFeatureReply(IntPtr handle, byte code, IntPtr type, out uint current, out uint maximum);
        [DllImport("dxva2.dll")] static extern bool SetVCPFeature(IntPtr handle, byte code, uint value);

        static readonly int Session = System.Diagnostics.Process.GetCurrentProcess().SessionId;
        static bool Local { get { return Session > 0 && WTSGetActiveConsoleSessionId() == Session; } }

        sealed class Screen
        {
            internal IntPtr Monitor;
            internal string Number, Label;
            internal uint Connector = uint.MaxValue;
            internal int WmiCount;
            internal byte[] Levels;
            internal readonly Panel Panel = new Panel { Percent = -1, Error = "" };
        }

        // GDI uses a device interface path and WMI uses an instance name
        // followed by "_0". Keep the whole instance, including the port.
        internal static string Identity(string path)
        {
            if (string.IsNullOrEmpty(path)) return "";
            string key = path.ToUpperInvariant();
            if (key.StartsWith(@"\\?\", StringComparison.Ordinal)) {
                int end = key.IndexOf("#{", StringComparison.Ordinal);
                if (end < 5) return "";
                key = key.Substring(4, end - 4).Replace('#', '\\');
            } else {
                int suffix = key.LastIndexOf('_');
                uint ordinal;
                if (suffix > key.LastIndexOf('\\') && uint.TryParse(key.Substring(suffix + 1), out ordinal))
                    key = key.Substring(0, suffix);
            }
            string[] parts = key.Split('\\');
            if (parts.Length != 3 || parts[0] != "DISPLAY" || parts[1].Length == 0 || parts[2].Length == 0)
                return "";
            using (var sha = SHA256.Create())
                return BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(key))).Replace("-", "");
        }

        static Dictionary<string, Screen> Desktop()
        {
            var screens = new Dictionary<string, Screen>(StringComparer.OrdinalIgnoreCase);
            if (!Local) return screens;
            bool ok = EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, delegate(IntPtr h, IntPtr dc, IntPtr r, IntPtr data) {
                Info info = new Info();
                info.Size = Marshal.SizeOf(info);
                if (!GetMonitorInfo(h, ref info)) return false;
                var group = new List<Screen>();
                int active = 0;
                for (uint i = 0; ; ++i) {
                    Device d = new Device();
                    d.Size = Marshal.SizeOf(d);
                    if (!EnumDisplayDevices(info.Name, i, ref d, 1)) break;
                    if ((d.Flags & 1) == 0) continue;
                    ++active;
                    string id = Identity(d.Id);
                    if (id.Length == 0) continue;
                    Screen screen;
                    if (screens.TryGetValue(id, out screen)) {
                        screen.Panel.Error = Ambiguous;
                        continue;
                    }
                    screen = new Screen { Monitor = h, Number = info.Name.Replace(@"\\.\DISPLAY", "") };
                    screen.Panel.Id = id;
                    screen.Panel.DeviceName = info.Name;
                    screen.Panel.Left = info.X;
                    screen.Panel.Top = info.Y;
                    screen.Panel.Width = info.Right - info.X;
                    screen.Panel.Height = info.Bottom - info.Y;
                    screen.Panel.Primary = (info.Flags & 1) != 0;
                    screen.Panel.Name = string.IsNullOrWhiteSpace(d.Description) ? "Монитор" : d.Description;
                    screens.Add(id, screen);
                    group.Add(screen);
                }
                if (active != 1) foreach (Screen s in group) s.Panel.Error = Ambiguous;
                return true;
            }, IntPtr.Zero);
            if (!ok) screens.Clear();
            return screens;
        }

        static bool StillCurrent(Screen screen)
        {
            Screen fresh;
            return Desktop().TryGetValue(screen.Panel.Id, out fresh) && fresh.Monitor == screen.Monitor &&
                   fresh.Panel.DeviceName == screen.Panel.DeviceName && fresh.Panel.Error.Length == 0;
        }

        // Each WMI provider is optional. A desktop may have no WMI brightness
        // class at all while every external screen is controllable over DDC.
        static bool Query(string name, Action<string, ManagementObject> visit)
        {
            try {
                using (var query = new ManagementObjectSearcher(@"root\wmi", "SELECT * FROM " + name))
                using (var rows = query.Get()) {
                    foreach (ManagementObject row in rows) using (row) {
                        if (!true.Equals(row["Active"])) continue;
                        string id = Identity(row["InstanceName"] as string);
                        if (id.Length != 0) visit(id, row);
                    }
                }
                return true;
            } catch (ManagementException) { }
              catch (COMException) { }
              catch (UnauthorizedAccessException) { }
              catch (InvalidOperationException) { }
            return false;
        }

        static int Level(ManagementObject row)
        {
            object value = row["CurrentBrightness"];
            return value is byte && (byte)value <= 100 ? (int)(byte)value : -1;
        }

        internal static int ReadInternal(string id)
        {
            if (!Local || string.IsNullOrEmpty(id)) return -1;
            int count = 0, result = -1;
            bool complete = Query("WmiMonitorBrightness", (key, row) => {
                if (!string.Equals(key, id, StringComparison.OrdinalIgnoreCase)) return;
                ++count;
                result = Level(row);
            });
            Screen current;
            return complete && count == 1 && result >= 0 && Desktop().TryGetValue(id, out current) &&
                current.Panel.Error.Length == 0 ? result : -1;
        }

        static string Connection(uint kind)
        {
            switch (kind) {
                case 0: return "VGA";
                case 1: return "S-Video";
                case 2: return "Композитный";
                case 3: return "Компонентный";
                case 4: return "DVI";
                case 5: return "HDMI";
                case 6: return "LVDS";
                case 9: return "SDI";
                case 10: return "DisplayPort";
                case 11: return "eDP";
                case 12: case 13: return "UDI";
                case 15: return "Miracast";
                case 16: return "USB";
                case 17: return "Виртуальный";
                case 18: return "DisplayPort USB";
                case 0x80000000: return "Встроенный";
                default: return "Не определено";
            }
        }

        static Dictionary<string, Screen> Screens()
        {
            var screens = Desktop();
            if (screens.Count == 0) return screens;
            Query("WmiMonitorID", (id, row) => {
                Screen s;
                if (!screens.TryGetValue(id, out s)) return;
                var name = new StringBuilder();
                var chars = row["UserFriendlyName"] as ushort[];
                if (chars != null) foreach (ushort c in chars) {
                    if (c == 0) break;
                    if (!char.IsControl((char)c)) name.Append((char)c);
                }
                s.Label = name.ToString().Trim();
            });
            Query("WmiMonitorConnectionParams", (id, row) => {
                Screen s;
                if (screens.TryGetValue(id, out s) && row["VideoOutputTechnology"] is uint)
                    s.Connector = (uint)row["VideoOutputTechnology"];
            });
            bool complete = Query("WmiMonitorBrightness", (id, row) => {
                Screen s;
                if (!screens.TryGetValue(id, out s)) return;
                ++s.WmiCount;
                s.Panel.Percent = Level(row);
                s.Levels = row["Level"] as byte[];
            });
            var names = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            foreach (Screen s in screens.Values) {
                Panel p = s.Panel;
                uint kind = s.Connector;
                p.BuiltIn = kind == 0x80000000 || kind == 6 || kind == 11 || kind == 13 ||
                            (kind == uint.MaxValue && s.WmiCount > 0);
                p.Connection = Connection(kind);
                if (!string.IsNullOrWhiteSpace(s.Label)) p.Name = s.Label;
                else if (p.BuiltIn) p.Name = "Встроенный экран";
                if (s.WmiCount > 1) p.Error = Ambiguous;
                if (p.BuiltIn && p.Error.Length == 0 && (!complete || p.Percent < 0))
                    p.Error = "Windows не сообщает яркость экрана";
                if (p.Error.Length != 0 || !p.BuiltIn) p.Percent = -1;
                int count;
                names.TryGetValue(p.Name, out count);
                names[p.Name] = count + 1;
            }
            foreach (Screen s in screens.Values)
                if (names[s.Panel.Name] > 1) s.Panel.Name += " №" + s.Number;
            return screens;
        }

        static Panel Fail(Panel panel, string error)
        {
            panel.Error = error;
            panel.Percent = -1;
            return panel;
        }

        // Enumerate without opening physical handles. A failing DDC driver
        // must not hold the inventory or the other displays' results hostage.
        internal static List<Panel> Inventory()
        {
            var list = new List<Panel>();
            foreach (Screen s in Screens().Values) list.Add(s.Panel);
            return list;
        }

        internal static Panel Set(string id, int value)
        {
            var absent = new Panel { Id = id ?? "", Name = "Экран", Connection = "" };
            if (value < 0 || value > 100) return Fail(absent, "Яркость должна быть от 0 до 100 %");
            Screen s;
            if (string.IsNullOrEmpty(id) || !Screens().TryGetValue(id, out s)) return Fail(absent, Missing);
            Panel panel = s.Panel;
            if (panel.Error.Length != 0) return panel;
            string error = panel.BuiltIn ? Internal(s, value) :
                PhysicalMonitor(s, handle => External(s, handle, value));
            return error.Length == 0 ? panel : Fail(panel, error);
        }

        internal static int Nearest(int desired, byte[] levels)
        {
            int best = desired, distance = int.MaxValue;
            if (levels != null) foreach (byte level in levels) {
                int delta = Math.Abs(level - desired);
                if (level <= 100 && delta < distance) { best = level; distance = delta; }
            }
            return best;
        }

        static string Internal(Screen s, int value)
        {
            Panel panel = s.Panel;
            int desired = Nearest(value, s.Levels);
            if (panel.Percent == desired || panel.Percent == value) return "";
            const string unavailable = "Драйвер не предоставляет управление яркостью через WMI";
            string path = null;
            int matches = 0;
            bool complete = Query("WmiMonitorBrightnessMethods", (id, row) => {
                if (id == panel.Id) { ++matches; path = row.Path.Path; }
            });
            if (!complete || matches != 1 || string.IsNullOrEmpty(path)) return unavailable;
            try {
                using (var target = new ManagementObject(path))
                using (var input = target.GetMethodParameters("WmiSetBrightness")) {
                    input["Timeout"] = 0u;
                    input["Brightness"] = (byte)desired;
                    return ApplyInternal(panel, desired,
                        () => target.InvokeMethod("WmiSetBrightness", input, null),
                        () => ReadInternal(panel.Id), () => StillCurrent(s), Thread.Sleep);
                }
            } catch (UnauthorizedAccessException) { return "Нет прав на изменение яркости встроенного экрана"; }
              catch (ManagementException e) { return "Ошибка WMI при изменении яркости (" + e.ErrorCode + ")"; }
              catch (COMException e) { return "Ошибка связи с драйвером (0x" + e.ErrorCode.ToString("X8") + ")"; }
        }

        // Some WMI providers have no output parameters. InvokeMethod returns null
        // for a successful write on these systems. Only the new reading confirms it.
        internal static string ApplyInternal(Panel panel, int desired, Func<IDisposable> invoke,
            Func<int> read, Func<bool> present, Action<int> pause)
        {
            if (!present()) return Missing;
            using (invoke()) { }
            foreach (int delay in new int[] { 60, 160, 360, 550 }) {
                pause(delay);
                if (!present()) return Missing;
                panel.Percent = read();
                if (panel.Percent == desired) return present() ? "" : Missing;
            }
            return panel.Percent < 0 ? "Не удалось прочитать яркость после изменения" : Unverified;
        }

        static string PhysicalMonitor(Screen s, Func<IntPtr, string> action)
        {
            uint count;
            if (!GetNumberOfPhysicalMonitorsFromHMONITOR(s.Monitor, out count) || count == 0)
                return "Нет доступа к монитору";
            if (count != 1) return Ambiguous;
            var physical = new Physical[1];
            if (!GetPhysicalMonitorsFromHMONITOR(s.Monitor, count, physical)) return Missing;
            try {
                return StillCurrent(s) ? action(physical[0].Handle) : Missing;
            } finally {
                DestroyPhysicalMonitors(count, physical);
            }
        }

        static int PowerState(IntPtr handle)
        {
            uint value, max;
            return GetVCPFeatureAndVCPFeatureReply(handle, PowerMode, IntPtr.Zero, out value, out max)
                ? (int)value : -1;
        }

        // Poll only a previously identified external display. Resolve the
        // current GDI mapping, but don't run WMI queries or probe other panels.
        internal static int CheckPower(string id)
        {
            // A dark display can stop replying. Never wake it to verify D6.
            Screen s;
            if (!Config.ValidId(id) || !Desktop().TryGetValue(id, out s) ||
                s.Panel.Error.Length != 0) return -1;
            int result = -1;
            string error = PhysicalMonitor(s, handle => {
                result = PowerState(handle);
                return "";
            });
            return error.Length == 0 && result >= 0 && StillCurrent(s) ? result : -1;
        }

        internal static Panel InspectExternal(string id)
        {
            Screen s;
            if (!Config.ValidId(id) || !Desktop().TryGetValue(id, out s))
                return Fail(new Panel { Id = id }, Missing);
            if (s.Panel.Error.Length != 0) return s.Panel;
            string error = PhysicalMonitor(s, handle => External(s, handle, null));
            if (error.Length != 0) return Fail(s.Panel, error);
            return StillCurrent(s) ? s.Panel : Fail(s.Panel, Missing);
        }

        internal static int ReadExternal(string id)
        {
            return InspectExternal(id).Percent;
        }

        internal static int Percent(uint raw, uint max)
        {
            if (max == 0 || max > ushort.MaxValue || raw > max) return -1;
            return (int)((raw * 100 + max / 2) / max);
        }

        internal static uint Raw(int percent, uint max)
        {
            return ((uint)percent * max + 50) / 100;
        }

        static string External(Screen s, IntPtr handle, int? value)
        {
            return ApplyExternal(s.Panel, value, PowerState(handle),
                delegate(out uint level, out uint limit) {
                    return GetVCPFeatureAndVCPFeatureReply(handle, Brightness, IntPtr.Zero, out level, out limit);
                },
                desired => SetVCPFeature(handle, Brightness, desired),
                () => StillCurrent(s), Thread.Sleep);
        }

        internal delegate bool ReadLevel(out uint level, out uint limit);

        internal static string ApplyExternal(Panel p, int? value, int power, ReadLevel read,
            Func<uint, bool> write, Func<bool> present, Action<int> pause)
        {
            // Some screens implement brightness but have no D6 power control.
            if (power > 1) return Asleep;
            uint current, max;
            if (!read(out current, out max)) return NoBrightness;
            // DDC can finish after the topology changed, even on a read-only scan.
            if (!present()) return Missing;
            p.Percent = Percent(current, max);
            if (p.Percent < 0) return NoBrightness;
            if (!value.HasValue || p.Percent == value.Value) return "";
            uint desired = Raw(value.Value, max);
            if (current == desired) return "";
            if (!write(desired)) return "Монитор отклонил изменение яркости";
            foreach (int delay in new int[] { 90, 180, 350 }) {
                pause(delay);
                if (!present()) return Missing;
                uint limit;
                if (!read(out current, out limit)) continue;
                if (limit != max) return Unverified;
                p.Percent = Percent(current, limit);
                if (current == desired || p.Percent == value.Value) return present() ? "" : Missing;
            }
            return Unverified;
        }

        internal static string Power(string id, int mode)
        {
            if (mode != 1 && mode != 4 && mode != 5) return "Неизвестный режим питания";
            Screen s;
            if (string.IsNullOrEmpty(id) || !Screens().TryGetValue(id, out s)) return Missing;
            if (s.Panel.BuiltIn) return "Питание доступно только для внешнего монитора";
            if (s.Panel.Error.Length != 0) return s.Panel.Error;
            return PhysicalMonitor(s, handle => RequestPower(mode, () => PowerState(handle), () => StillCurrent(s),
                desired => SetVCPFeature(handle, PowerMode, desired), Thread.Sleep));
        }

        internal static string RequestPower(int mode, Func<int> read, Func<bool> present,
            Func<uint, bool> write, Action<int> pause)
        {
            int state = read();
            // HDMI may briefly lose a D6 reply when Windows removes the laptop
            // panel. Retry reads only, and only while this is still the same screen.
            if ((mode == 4 || mode == 5) && state == -1) {
                foreach (int delay in new[] { 120, 240 }) {
                    pause(delay);
                    if (!present()) return Missing;
                    state = read();
                    if (state != -1) break;
                }
            }
            return ApplyPower(mode, state, present, write);
        }

        internal static string ApplyPower(int mode, int state, Func<bool> present, Func<uint, bool> write)
        {
            if (mode != 1 && mode != 4 && mode != 5) return "Неизвестный режим питания";
            if (mode == 1 && state == 1) return "";
            if (mode != 1 && state != 1)
                return state > 1 ? Asleep : "Монитор не подтвердил поддержку управления питанием";
            // A monitor switched off via D6 may ignore reads until woken.
            if (!present()) return Missing;
            // A monitor may stop responding while handling OFF. Once a write
            // was attempted, a missing acknowledgement cannot rule out standby.
            if (write((uint)mode)) return "";
            return mode == 1 ? "Монитор не принял команду питания" : Transport.UnconfirmedOff;
        }
    }
}
