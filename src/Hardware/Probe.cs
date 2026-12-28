using System;
using System.IO;
using System.Linq;
using System.Threading;

namespace LumaPair
{
    // -1 means "no usable read response". A reply to GetVCP never proves a write is supported.
    internal sealed class ProbeReport
    {
        internal int Brightness = -1, Contrast = -1, Volume = -1, Input = -1, Power = -1;

        internal string Encode()
        {
            using (var stream = new MemoryStream())
            using (var writer = new BinaryWriter(stream)) {
                foreach (int value in new[] { Brightness, Contrast, Volume, Input, Power }) writer.Write(value);
                return Convert.ToBase64String(stream.ToArray());
            }
        }

        internal static ProbeReport Decode(string value)
        {
            byte[] bytes = Convert.FromBase64String(value);
            if (bytes.Length != 20) throw new InvalidDataException();
            using (var r = new BinaryReader(new MemoryStream(bytes))) {
                var result = new ProbeReport { Brightness=r.ReadInt32(), Contrast=r.ReadInt32(),
                    Volume=r.ReadInt32(), Input=r.ReadInt32(), Power=r.ReadInt32() };
                if (new[]{result.Brightness,result.Contrast,result.Volume}.Any(n=>n < -1 || n > 100) ||
                    result.Input < -1 || result.Input > 65535 || result.Power < -1 || result.Power > 5)
                    throw new InvalidDataException();
                return result;
            }
        }

        internal delegate bool Reader(byte feature, out uint current, out uint maximum);

        internal static ProbeReport External(Reader read, Func<bool> present)
        {
            var report = new ProbeReport();
            uint value, maximum;
            if (read(0xd6,out value,out maximum) && value >= 1 && value <= 5) report.Power = (int)value;
            if (report.Power > 1) return report;
            Func<byte,int> percent = code => {
                if (!present()) throw new IOException();
                uint current, limit;
                return read(code,out current,out limit) ? Displays.Percent(current,limit) : -1;
            };
            report.Brightness = percent(0x10);
            report.Contrast = percent(0x12);
            report.Volume = percent(0x62);
            if (!present()) throw new IOException();
            if (read(0x60,out value,out maximum) && value > 0 && value <= 65535) report.Input = (int)value;
            return report;
        }

        internal static bool Allowed(View view, State state, string id)
        {
            return view != null && state != null && !view.Conflict && !view.Dark && view.Pending==0 &&
                state.Online && !state.Locked && state.Display==1 && state.Lid!=0 && !state.Conflict &&
                Config.ValidId(id) && view.Panels.Count(p=>p.Id==id)==1;
        }
    }

    internal static partial class Displays
    {
        internal static ProbeReport Probe(string id)
        {
            Screen screen;
            if (!Config.ValidId(id) || !Screens().TryGetValue(id,out screen)) throw new IOException();
            if (screen.Panel.BuiltIn)
                return new ProbeReport { Brightness=screen.Panel.Usable && StillCurrent(screen) ? screen.Panel.Percent : -1 };
            if (!String.IsNullOrEmpty(screen.Panel.Error)) throw new IOException();
            ProbeReport result = null;
            string error = PhysicalMonitor(screen,handle => {
                result = ProbeReport.External(delegate(byte code,out uint current,out uint max) {
                    return GetVCPFeatureAndVCPFeatureReply(handle,code,IntPtr.Zero,out current,out max);
                }, () => StillCurrent(screen));
                return "";
            });
            if (error.Length != 0 || !StillCurrent(screen)) throw new IOException();
            return result;
        }
    }

    internal sealed partial class Engine
    {
        // The diagnostic and monitor editor share one slot on the hardware thread.
        // The child is cancelled if, for example, the lid closes during DDC reads.
        sealed class ProbeJob
        {
            internal string Id;
            internal Action<ProbeReport> Done;
            internal MonitorCommand Command;
            internal Action<MonitorReply> ControlDone;
            internal int Generation;
            internal long Deadline;
            internal Func<bool> Cancelled;
        }
        ProbeJob probe;

        internal void Diagnose(string id, Func<bool> cancelled, Action<ProbeReport> done)
        {
            var next = new ProbeJob {Id=id, Done=done, Cancelled=cancelled};
            if (stop || !Config.ValidId(id) || Interlocked.CompareExchange(ref probe,next,null) != null) {
                done(null);
                return;
            }
            Signal();
        }

        internal void Control(string id, MonitorCommand command, Func<bool> cancelled, Action<MonitorReply> done)
        {
            var next = new ProbeJob { Id=id, Command=command, ControlDone=done, Cancelled=cancelled,
                Generation=Volatile.Read(ref urgent), Deadline=clock.ElapsedMilliseconds+12000 };
            if (stop || command==null || !Config.ValidId(id) || cancelled() ||
                Interlocked.CompareExchange(ref probe,next,null) != null) {
                done(null);
                return;
            }
            Signal();
        }

        void CompleteProbe(View view, State state, int rev)
        {
            if (rev >= 0 && rev!=Volatile.Read(ref revision)) return;
            var job = Interlocked.Exchange(ref probe,null);
            if (job==null) return;
            Func<bool> stale = () => stop || rev!=Volatile.Read(ref revision) || job.Cancelled();
            if (job.Command!=null) {
                // A routine save or refresh must not kill a multi-channel
                // transaction between SETs. Still reject stale work before
                // launch, and always honor pause, topology and power events.
                bool writingRgb=false;
                Func<bool> invalid = () => stop || job.Cancelled() || !config.Enabled ||
                    (!writingRgb && rev!=Volatile.Read(ref revision)) ||
                    job.Generation!=Volatile.Read(ref urgent) || clock.ElapsedMilliseconds>=job.Deadline;
                MonitorReply reply=null;
                try {
                    if (ProbeReport.Allowed(view,state,job.Id) && MonitorCommand.Enabled(view,job.Id) && !invalid()) {
                        writingRgb=job.Command.TargetRgb!=null;
                        reply=Transport.Control(job.Id,job.Command,invalid);
                    }
                } catch (Exception) { reply=null; }
                if (!stop && !job.Cancelled()) job.ControlDone(invalid() ? null : reply);
                return;
            }
            ProbeReport result = null;
            try {
                if (ProbeReport.Allowed(view,state,job.Id) && !stale())
                    result=Transport.Probe(job.Id,stale);
            } catch (Exception) { result=null; }
            if (!stop && !job.Cancelled()) job.Done(stale() ? null : result);
        }
    }
}
