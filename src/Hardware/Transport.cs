using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace LumaPair
{
    // Isolate display driver timeouts from the tray and the automation engine.
    // Only our executable is started. Raw display names never enter command lines.
    internal static class Transport
    {
        internal const int InventoryTimeoutMs = 8500;
        internal const int ReadTimeoutMs = 3200;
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
                if (args.Length == 2 && args[1] == "reader") {
                    if (!Console.IsInputRedirected) return 2;
                    using (var input = new StreamReader(Console.OpenStandardInput(), Encoding.ASCII))
                    using (var output = new StreamWriter(Console.OpenStandardOutput(), Encoding.ASCII) { AutoFlush = true })
                        return Serve(input, output, DdcSession, ReadOnly);
                }
                if (args.Length == 2 && args[1] == "scan") {
                    try { payload = Encode(Scan()); }
                    finally { StopReader(); }
                }
                else if (args.Length == 3 && args[1]=="probe" && Config.ValidId(args[2]))
                    payload = Displays.Probe(args[2]).Encode();
                else if (args.Length >= 4 && args[1]=="monitor" && Config.ValidId(args[2])) {
                    MonitorCommand command = MonitorCommand.Parse(args);
                    if (command == null) return 2;
                    MonitorReply reply = Displays.Control(args[2], command);
                    if (reply == null) return 3;
                    payload = reply.Encode();
                }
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

        // The persistent child accepts only inventory and read operations.
        // Recheck the console for every command. No physical handles survive a reply.
        internal static int Serve(TextReader input, TextWriter output, Func<bool> local,
            Func<string,string,string> read)
        {
            string line;
            while ((line = input.ReadLine()) != null) {
                if (!local() || line.Length > 80) return 2;
                var parts = line.Split(' ');
                string kind = parts[0], id = null;
                if (kind == "inventory") {
                    if (parts.Length != 1) return 2;
                } else {
                    if ((kind != "inspect" && kind != "internal" && kind != "external" && kind != "state") ||
                        parts.Length != 2 || !Config.ValidId(parts[1])) return 2;
                    id = parts[1];
                }
                string payload = read(kind, id);
                if (!local()) return 2;
                output.WriteLine("LP2." + payload);
            }
            return 0; // Closing the parent's pipe also ends an idle child.
        }

        static string ReadOnly(string kind, string id)
        {
            if (kind == "inventory") return Encode(Displays.Inventory());
            if (kind == "inspect") return Encode(new List<Panel> { Displays.InspectExternal(id) });
            int n = kind == "internal" ? Displays.ReadInternal(id) :
                kind == "external" ? Displays.ReadExternal(id) : Displays.CheckPower(id);
            return n.ToString(CultureInfo.InvariantCulture);
        }

        internal static string Encode(List<Panel> panels)
        {
            using (var stream = new MemoryStream())
            using (var w = new BinaryWriter(stream, Encoding.UTF8)) {
                w.Write(panels.Count);
                foreach (Panel p in panels) {
                    w.Write(p.Id ?? ""); w.Write(p.Name ?? ""); w.Write(p.Connection ?? "");
                    w.Write(p.BuiltIn); w.Write(p.Percent); w.Write(p.Error ?? "");
                    w.Write(p.DeviceName ?? "");
                    w.Write(p.Left); w.Write(p.Top); w.Write(p.Width); w.Write(p.Height); w.Write(p.Primary);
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
                        BuiltIn = r.ReadBoolean(), Percent = r.ReadInt32(), Error = r.ReadString(), DeviceName = r.ReadString(),
                        Left = r.ReadInt32(), Top = r.ReadInt32(), Width = r.ReadInt32(), Height = r.ReadInt32(), Primary = r.ReadBoolean() });
            }
            return result;
        }

        internal static ProbeReport Probe(string id, Func<bool> stale)
        {
            if (!Config.ValidId(id) || stale()) return null;
            return ProbeReport.Decode(Run("probe " + id, 5500, false, stale));
        }

        internal static MonitorReply Control(string id, MonitorCommand command, Func<bool> stale, Panel output, Action started=null)
        {
            if (command == null || !Config.ValidId(id) || (output!=null && output.Id!=id) || stale()) return null;
            string arguments=command.Arguments(output==null ? null : output.DeviceName);
            if (arguments==null) return null;
            // Leave room for guarded rollback of a partially applied triplet.
            // The engine's original deadline and urgent cancellation still apply.
            int timeout = command.TargetRgb!=null || command.IsColorPreset ? 10500 : 8000;
            var reply = MonitorReply.Decode(Run("monitor " + id + " " + arguments, timeout, false, stale,started));
            return !stale() && command.Accepts(reply) ? reply : null;
        }

        static string Run(string arguments, int milliseconds, bool restore = false, Func<bool> stale = null, Action started=null)
        {
            if (Stopping && !restore) throw new OperationCanceledException();
            var info = new ProcessStartInfo(Assembly.GetExecutingAssembly().Location, "--io " + arguments) {
                UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true,
                StandardOutputEncoding = Encoding.ASCII
            };
            if (stale!=null && stale()) throw new OperationCanceledException();
            using (var p = Process.Start(info)) {
                if (started!=null) started();
                var read = p.StandardOutput.ReadToEndAsync();
                var timer = Stopwatch.StartNew();
                while (!p.WaitForExit(100)) {
                    if (timer.ElapsedMilliseconds < milliseconds && (!Stopping || restore) && (stale==null || !stale())) continue;
                    try { p.Kill(); p.WaitForExit(500); } catch (InvalidOperationException) { }
                    throw new TimeoutException(Timeout);
                }
                if (p.ExitCode != 0 || !read.Wait(700) || !read.Result.StartsWith("LP1.", StringComparison.Ordinal))
                    throw new IOException(Failure);
                return read.Result.Substring(4);
            }
        }

        internal interface IChannel : IDisposable
        {
            Task<string> Request(string command);
        }

        sealed class ReadProcess : IChannel
        {
            readonly Process child = Process.Start(new ProcessStartInfo(
                Assembly.GetExecutingAssembly().Location, "--io reader") {
                UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true,
                RedirectStandardOutput = true, StandardOutputEncoding = Encoding.ASCII
            });

            public Task<string> Request(string command)
            {
                child.StandardInput.WriteLine(command);
                return child.StandardOutput.ReadLineAsync();
            }

            public void Dispose()
            {
                try {
                    try { child.StandardInput.Close(); } catch (IOException) { }
                    if (!child.WaitForExit(100)) {
                        child.Kill();
                        child.WaitForExit(500);
                    }
                } catch (InvalidOperationException) { }
                  catch (System.ComponentModel.Win32Exception) { }
                finally { child.StandardOutput.Dispose(); child.Dispose(); }
            }
        }

        // Keep one read channel between polls. Never reuse it after an abandoned
        // request: a late line must not be interpreted as the next screen's reply.
        internal sealed class Reader
        {
            const int IdleLimit = 25000;
            readonly object gate = new object();
            readonly Func<IChannel> open;
            readonly Stopwatch age = new Stopwatch();
            IChannel channel;
            Timer idle;
            int generation;

            internal Reader(Func<IChannel> open) { this.open = open; }

            void Close()
            {
                if (idle != null) { idle.Dispose(); idle = null; }
                var old = channel;
                channel = null;
                if (old != null) old.Dispose();
            }

            void Expire(object state)
            {
                lock (gate) {
                    if (idle == null) return;
                    long remaining = IdleLimit - age.ElapsedMilliseconds;
                    if (remaining > 0) idle.Change(remaining, -1);
                    else Close();
                }
            }

            internal void Stop()
            {
                Interlocked.Increment(ref generation);
                lock (gate) Close();
            }

            internal string Ask(string command, int timeout, Func<bool> stale)
            {
                int ticket = Volatile.Read(ref generation);
                lock (gate) {
                    try {
                        if (Stopping || ticket != generation || (stale != null && stale()))
                            throw new OperationCanceledException();
                        var clock = Stopwatch.StartNew();
                        if (channel == null) {
                            channel = open();
                            // The lid can close while Windows starts the child.
                            if (Stopping || ticket != Volatile.Read(ref generation) || (stale != null && stale()))
                                throw new OperationCanceledException();
                        }
                        var response = channel.Request(command);
                        for (;;) {
                            if (Stopping || ticket != Volatile.Read(ref generation) || (stale != null && stale()))
                                throw new OperationCanceledException();
                            long left = timeout - clock.ElapsedMilliseconds;
                            if (left <= 0) throw new TimeoutException(Timeout);
                            if (response.IsCompleted) break;
                            response.Wait((int)Math.Min(left, 50));
                        }
                        string line = response.Result;
                        if (line == null || !line.StartsWith("LP2.", StringComparison.Ordinal))
                            throw new IOException(Failure);
                        age.Restart();
                        if (idle == null) idle = new Timer(Expire, null, -1, -1);
                        idle.Change(IdleLimit, -1);
                        return line.Substring(4);
                    } catch {
                        Close();
                        throw;
                    }
                }
            }

            internal List<Panel> Scan(Func<bool> stale)
            {
                var panels = Decode(Ask("inventory", InventoryTimeoutMs, stale));
                foreach (Panel panel in panels) {
                    if (panel.BuiltIn || !String.IsNullOrEmpty(panel.Error)) continue;
                    // Each display gets its own deadline. A hung DDC call kills
                    // only this child. Continue with a fresh one for the next ID.
                    try {
                        if (!Config.ValidId(panel.Id)) throw new InvalidDataException();
                        var reply = Decode(Ask("inspect " + panel.Id, ReadTimeoutMs, stale));
                        // A cable can move between inventory and this per-output
                        // read while the display identity stays the same.
                        if (reply.Count != 1 || reply[0].Id != panel.Id || reply[0].BuiltIn ||
                            reply[0].DeviceName != panel.DeviceName)
                            throw new InvalidDataException();
                        panel.Percent = reply[0].Percent;
                        panel.Error = reply[0].Error;
                    } catch (OperationCanceledException) { throw; }
                      catch (Exception e) {
                        panel.Percent = -1;
                        panel.Error = e is TimeoutException ? Timeout : Failure;
                    }
                }
                if (Stopping || (stale != null && stale())) throw new OperationCanceledException();
                return panels;
            }
        }

        static readonly Reader reader = new Reader(() => new ReadProcess());
        internal static void StopReader() { reader.Stop(); }
        internal static List<Panel> Scan() { return Scan(null); }
        internal static List<Panel> Scan(Func<bool> stale) { return reader.Scan(stale); }
        internal static int Read(string kind, string id) { return Read(kind, id, null); }
        internal static int Read(string kind, string id, Func<bool> stale)
        {
            if (!Config.ValidId(id) || (kind != "internal" && kind != "external" && kind != "state")) return -1;
            try { return Int32.Parse(reader.Ask(kind + " " + id, ReadTimeoutMs, stale), CultureInfo.InvariantCulture); }
            catch (OperationCanceledException) { throw; }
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
