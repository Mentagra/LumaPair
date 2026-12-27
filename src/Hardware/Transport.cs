using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using System.Threading;

namespace LumaPair
{
    // Isolate display driver timeouts from the tray and the automation engine.
    // Only our executable is started. Raw display names never enter command lines.
    internal static class Transport
    {
        internal const string Timeout = "Монитор не ответил вовремя";
        internal const string Failure = "Не удалось связаться с монитором";
        internal const string UnconfirmedOff = "Монитор не подтвердил команду выключения";
        internal static volatile bool Stopping;

        static string PowerCommand(string id, int mode)
        {
            string result = Displays.Power(id,mode);
            if (mode != 1 || !String.IsNullOrEmpty(result)) return result;
            return ConfirmWake(() => Displays.CheckPower(id),Thread.Sleep) ? "" :
                "Ожидается подтверждение включения монитора";
        }

        // During HDMI link training an awake display can briefly stop answering D6.
        // Require a recent positive sample and another in the same three-sample window.
        // An explicit standby reply invalidates all earlier confirmations.
        internal static bool ConfirmWake(Func<int> read, Action<int> pause)
        {
            int lastOn = 0, samples = 0;
            foreach (int delay in new[] { 250, 450, 750, 700, 850, 800 }) {
                pause(delay);
                int state = read();
                ++samples;
                if (state == 1) {
                    if (samples >= 3 && lastOn > 0 && samples - lastOn <= 2) return true;
                    lastOn = samples;
                } else if (state != -1) lastOn = 0;
            }
            return false;
        }

        internal static int Child(string[] args)
        {
            try {
                if (!Console.IsOutputRedirected || !DdcSession()) return 2;
                string payload;
                int n;
                if (args.Length == 2 && args[1] == "scan") payload = Encode(Displays.Scan());
                else if (args.Length == 3 && Config.ValidId(args[2])) {
                    if (args[1] == "internal") n = Displays.ReadInternal(args[2]);
                    else if (args[1] == "external") n = Displays.ReadExternal(args[2]);
                    else if (args[1] == "state") n = Displays.CheckPower(args[2]);
                    else return 2;
                    payload = n.ToString(CultureInfo.InvariantCulture);
                }
                else if (args.Length == 4 && Config.ValidId(args[2]) &&
                    Int32.TryParse(args[3], NumberStyles.None, CultureInfo.InvariantCulture, out n)) {
                    if (args[1] == "set" && n >= 0 && n <= 100)
                        payload = Encode(new List<Panel> { Displays.Set(args[2], n) });
                    else if (args[1] == "power" && (n == 1 || n == 4 || n == 5))
                        payload = Convert.ToBase64String(Encoding.UTF8.GetBytes(PowerCommand(args[2], n) ?? ""));
                    else return 2;
                } else return 2;
                byte[] bytes = Encoding.ASCII.GetBytes("LP1." + payload);
                using (Stream stream = Console.OpenStandardOutput()) stream.Write(bytes, 0, bytes.Length);
                return 0;
            } catch { return 3; }
        }

        [System.Runtime.InteropServices.DllImport("kernel32.dll")]
        static extern uint WTSGetActiveConsoleSessionId();
        static bool DdcSession()
        {
            using (var p = Process.GetCurrentProcess()) return p.SessionId != 0 && p.SessionId == WTSGetActiveConsoleSessionId();
        }

        internal static string Encode(List<Panel> panels)
        {
            using (var stream = new MemoryStream())
            using (var w = new BinaryWriter(stream, Encoding.UTF8)) {
                w.Write(panels.Count);
                foreach (Panel p in panels) {
                    w.Write(p.Id ?? ""); w.Write(p.Name ?? ""); w.Write(p.Connection ?? "");
                    w.Write(p.BuiltIn); w.Write(p.Percent); w.Write(p.Error ?? "");
                }
                w.Flush();
                return Convert.ToBase64String(stream.ToArray());
            }
        }
        internal static List<Panel> Decode(string response)
        {
            var result = new List<Panel>();
            using (var r = new BinaryReader(new MemoryStream(Convert.FromBase64String(response)), Encoding.UTF8)) {
                int count = r.ReadInt32();
                if (count < 0 || count > 128) throw new InvalidDataException();
                while (count-- > 0)
                    result.Add(new Panel { Id = r.ReadString(), Name = r.ReadString(), Connection = r.ReadString(),
                        BuiltIn = r.ReadBoolean(), Percent = r.ReadInt32(), Error = r.ReadString() });
            }
            return result;
        }

        static string Run(string arguments, int milliseconds, bool restore = false)
        {
            if (Stopping && !restore) throw new OperationCanceledException();
            var info = new ProcessStartInfo(Assembly.GetExecutingAssembly().Location, "--io " + arguments) {
                UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true,
                StandardOutputEncoding = Encoding.ASCII
            };
            using (var p = Process.Start(info)) {
                var read = p.StandardOutput.ReadToEndAsync();
                var timer = Stopwatch.StartNew();
                while (!p.WaitForExit(100)) {
                    if (timer.ElapsedMilliseconds < milliseconds && (!Stopping || restore)) continue;
                    try { p.Kill(); p.WaitForExit(500); } catch (InvalidOperationException) { }
                    throw new TimeoutException(Timeout);
                }
                if (p.ExitCode != 0 || !read.Wait(700) || !read.Result.StartsWith("LP1.", StringComparison.Ordinal))
                    throw new IOException(Failure);
                return read.Result.Substring(4);
            }
        }

        internal static List<Panel> Scan() { return Decode(Run("scan", 8500)); }
        internal static int Read(string kind, string id)
        {
            if (!Config.ValidId(id)) return -1;
            try { return Int32.Parse(Run(kind + " " + id, 3200), CultureInfo.InvariantCulture); }
            catch (Exception) { return -1; }
        }

        internal static Panel Set(string id, int level)
        {
            if (!Config.ValidId(id) || level < 0 || level > 100) throw new ArgumentException();
            var result = Decode(Run("set " + id + " " + level.ToString(CultureInfo.InvariantCulture), 4500));
            if (result.Count != 1 || result[0].Id != id) throw new IOException(Failure);
            return result[0];
        }

        internal static string Power(string id, int mode)
        {
            if (!Config.ValidId(id) || (mode != 1 && mode != 4 && mode != 5)) throw new ArgumentException();
            string reply = Run("power " + id + " " + mode, mode == 1 ? 8000 : 3500, mode == 1);
            return Encoding.UTF8.GetString(Convert.FromBase64String(reply));
        }
    }
}
