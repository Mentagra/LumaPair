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

    // DisplaySettingsChanged covers both layout edits and disconnects. Once
    // the RGB worker has started, it checks the physical output before each
    // operation. Killing it between channels would bypass its guarded undo.
    internal sealed class DeviceEvents
    {
        int generation, stopWrites;
        internal int Generation { get { return Volatile.Read(ref generation); } }
        internal void Interrupt(bool displayOnly)
        {
            if (!displayOnly) Interlocked.Increment(ref stopWrites);
            Interlocked.Increment(ref generation);
        }

        internal sealed class Request
        {
            readonly DeviceEvents events;
            readonly int generation, stopWrites;
            internal Request(DeviceEvents events)
            {
                this.events=events;
                stopWrites=Volatile.Read(ref events.stopWrites);
                generation=events.Generation;
            }

            internal MonitorReply Execute(MonitorCommand command,Func<bool> blocked,Func<bool> stale,
                Func<Func<bool>,Action,MonitorReply> run)
            {
                bool started=false;
                bool gains=command.TargetRgb!=null;
                Func<bool> invalid=()=>blocked() || stopWrites!=Volatile.Read(ref events.stopWrites) ||
                    ((!started || !gains) && generation!=events.Generation) ||
                    ((!started || (!gains && !command.IsColorPreset)) && stale());
                if (invalid()) return null;
                var reply=run(invalid,()=>started=true);
                return invalid() ? null : reply;
            }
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
            internal DeviceEvents.Request Request;
            internal Panel Output;
            internal long Deadline;
            internal Func<bool> Cancelled;
        }
        ProbeJob probe;
        readonly Func<long> controlTime;
        readonly Func<string,MonitorCommand,Func<bool>,Panel,Action,MonitorReply> runControl=Transport.Control;

        internal void Diagnose(string id, Func<bool> cancelled, Action<ProbeReport> done)
        {
            var next = new ProbeJob {Id=id, Done=done, Cancelled=cancelled};
            if (stop || !Config.ValidId(id) || Interlocked.CompareExchange(ref probe,next,null) != null) {
                done(null);
                return;
            }
            Signal();
        }

        internal void Control(string id, MonitorCommand command, Func<bool> cancelled, Action<MonitorReply> done, View selected)
        {
            var next = new ProbeJob { Id=id, Command=command, ControlDone=done, Cancelled=cancelled,
                Request=new DeviceEvents.Request(deviceEvents), Deadline=controlTime()+12000 };
            if (command!=null && command.TargetRgb!=null) {
                if (!MonitorCommand.Enabled(selected,id) || (!command.RestoringRgb && !CurrentLayout(selected))) {
                    done(null);
                    return;
                }
                next.Output=selected.Panels.Find(p=>p.Id==id).Copy();
            }
            if (stop || command==null || !Config.ValidId(id) || cancelled() ||
                Interlocked.CompareExchange(ref probe,next,null) != null) {
                done(null);
                return;
            }
            // A guarded undo does not change the desktop or configuration.
            // Wake the worker without invalidating a scan already in progress:
            // repeating that scan can consume the entire restore deadline.
            if (command.RestoringRgb) signal.Set();
            else Signal();
        }

        void CompleteProbe(View view, State state, int rev)
        {
            if (rev >= 0 && rev!=Volatile.Read(ref revision)) return;
            var job = Interlocked.Exchange(ref probe,null);
            if (job==null) return;
            Func<bool> stale = () => stop || rev!=Volatile.Read(ref revision) || job.Cancelled();
            if (job.Command!=null) {
                MonitorReply reply=null;
                try {
                    if (ProbeReport.Allowed(view,state,job.Id) && MonitorCommand.Enabled(view,job.Id) &&
                        (job.Output==null || MonitorCommand.RgbOutput(view,job.Output,job.Command.RestoringRgb)!=null)) {
                        reply=job.Request.Execute(job.Command,
                            ()=>stop || job.Cancelled() || !config.Enabled || controlTime()>=job.Deadline,
                            ()=>rev!=Volatile.Read(ref revision),
                            (invalid,started)=>runControl(job.Id,job.Command,invalid,job.Output,started));
                    }
                } catch (Exception) { reply=null; }
                if (!stop && !job.Cancelled()) job.ControlDone(reply);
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
