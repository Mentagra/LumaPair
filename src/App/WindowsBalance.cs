using System;
using System.Threading;
using System.Threading.Tasks;

namespace LumaPair
{
    // Some presets report writable gains but ignore SET. Never switch the
    // monitor to another white point to work around this. Use a separate
    // user-session adjustment, pinned to the same device and hardware state.
    internal sealed class WindowsBalance
    {
        readonly Panel panel;
        readonly Func<Panel,int,RgbLevels> read;
        readonly Func<Panel,MonitorCommand,MonitorReply> write;
        readonly Action<Func<MonitorReply>,Action<MonitorReply>> schedule;
        RgbLevels hardware;
        MonitorCommand applied;
        internal bool Active { get { return hardware!=null; } }
        internal static RgbLevels Limit(RgbLevels v)
        {
            return RgbBalance.With(v,Math.Max(65,v.Red),Math.Max(65,v.Green),Math.Max(65,v.Blue));
        }

        internal static bool Recognized(RgbLevels current,RgbHistory history)
        {
            // A pre-write journal alone cannot identify an interrupted LUT.
            return GpuColor.Valid(current) && GpuColor.Valid(history.Original) &&
                (history.Saved==null || GpuColor.Valid(history.Saved)) &&
                (history.Previous==null || GpuColor.Valid(history.Previous)) &&
                (history.Applied==null || GpuColor.Valid(history.Applied)) &&
                ((current.Red==100 && current.Green==100 && current.Blue==100) ||
                 current.Same(history.Saved) || current.Same(history.Applied));
        }
        internal const string Error="Windows color correction is unavailable. Check HDR or other color settings and click Refresh.";

        // The engine chooses the linked pair and owns the connection/editor
        // generation. Only the selected output's local, committed profile can
        // replace an exact Windows reset. Never change the hardware preset.
        internal static bool RestoreLinked(Panel laptop,Panel target,Func<bool> invalid,
            Func<MonitorCommand,MonitorReply> control)
        {
            return RestoreLinked(laptop,target,invalid,control,RgbHistory.Read,Displays.GammaPeers,
                GpuColor.Read,GpuColor.Execute);
        }

        internal static bool RestoreLinked(Panel laptop,Panel target,Func<bool> invalid,
            Func<MonitorCommand,MonitorReply> control,Func<string,string> load,Func<Panel,Panel[]> peers,
            Func<Panel,int,RgbLevels> read,Func<Panel,MonitorCommand,Func<bool>,MonitorReply> execute)
        {
            if (laptop==null || target==null || invalid==null || control==null) return false;
            laptop=laptop.Copy();
            target=target.Copy();
            if (!laptop.BuiltIn || !laptop.Usable || !target.Usable ||
                !MonitorCommand.SupportsCustomPreset(target) || !RgbCharts.CanCompare(laptop,target)) return false;
            try {
                if (invalid()) return false;
                var normal=new RgbLevels(100,100,100,100,100,100,5);
                var alternate=new RgbLevels(100,100,100,100,100,100,11);
                string key5="GPU."+RgbHistory.Key(target.Id,normal);
                string key11="GPU."+RgbHistory.Key(target.Id,alternate);
                string value5=load(key5),value11=load(key11);
                var profile5=RgbHistory.Decode(value5,normal);
                var profile11=RgbHistory.Decode(value11,alternate);
                // Both hardware banks share this GPU output. Leave recovery
                // records in either bank for explicit review in the editor.
                if (profile5.Previous!=null || profile11.Previous!=null ||
                    (profile5.Saved==null && profile11.Saved==null)) return false;
                Func<bool> stale=delegate {
                    if (invalid()) return true;
                    var others=peers(target);
                    return others==null || others.Length!=1 || !ColorSources.Matches(laptop,others[0]) ||
                        load(key5)!=value5 || load(key11)!=value11 || invalid();
                };
                if (stale()) return false;
                var reply=control(MonitorCommand.ReadRgb);
                if (!MonitorCommand.ReadRgb.Accepts(reply) || !RgbBalance.Visible(reply.Rgb) || stale()) return false;
                int preset=reply.Rgb.Preset;
                if (preset!=5 && preset!=11) return false;
                var identity=preset==5 ? normal : alternate;
                var history=preset==5 ? profile5 : profile11;
                if (!identity.Same(history.Original) || !GpuColor.Valid(history.Saved)) return false;
                var current=read(target,preset);
                if (stale()) return false;
                if (history.Saved.Same(current)) return true;
                if (!identity.Same(current)) return false;
                var command=MonitorCommand.ChangeRgb(identity,history.Saved);
                return command!=null && command.Accepts(execute(target,command,stale));
            } catch (SystemException) { return false; }
        }

        internal WindowsBalance(Panel panel) : this(panel,GpuColor.Read,GpuColor.Execute,Background) { }

        internal WindowsBalance(Panel panel,Func<Panel,int,RgbLevels> read,
            Func<Panel,MonitorCommand,MonitorReply> write,Action<Func<MonitorReply>,Action<MonitorReply>> schedule)
        {
            if (!MonitorCommand.SupportsCustomPreset(panel)) throw new ArgumentException();
            this.panel=panel.Copy();
            this.read=read;
            this.write=write;
            this.schedule=schedule;
        }

        static async void Background(Func<MonitorReply> operation,Action<MonitorReply> done)
        {
            MonitorReply result=null;
            try { result=await Task.Run(operation); }
            catch (SystemException) { }
            done(result);
        }

        // A successful write, not a later observation of matching RGB, is the
        // authority to undo. Publish it before returning to the dispatcher so
        // shutdown between the SET and its callback cannot strand the preview.
        internal bool Owns(RgbLevels original,RgbLevels preview)
        {
            var cmd=Volatile.Read(ref applied);
            return cmd!=null && cmd.ExpectedRgb.Same(original) && cmd.TargetRgb.Same(preview);
        }

        internal void Release() { Interlocked.Exchange(ref applied,null); }

        MonitorReply Undo(MonitorCommand owner)
        {
            if (owner==null || Interlocked.CompareExchange(ref applied,null,owner)!=owner) return null;
            var undo=MonitorCommand.RestoreRgb(owner.TargetRgb,owner.ExpectedRgb);
            // A topology notification can make one read fail transiently.
            // Never retry a write without a new exact match on this device.
            for (int attempt=0;attempt<2;++attempt) {
                var actual=read(panel,owner.TargetRgb.Preset);
                if (actual==null) continue;
                if (owner.ExpectedRgb.Same(actual)) return new MonitorReply { Confirmed=true,Rgb=actual };
                if (!owner.TargetRgb.Same(actual)) return null;
                var reply=write(panel,undo);
                if (undo.Accepts(reply)) return reply;
            }
            return null;
        }

        internal void Abort()
        {
            var owner=Volatile.Read(ref applied);
            if (owner!=null) schedule(()=>Undo(owner),ignored=>{});
        }

        static Action<MonitorReply> Once(Action<MonitorReply> done)
        {
            int delivered=0;
            return result=>{ if (Interlocked.Exchange(ref delivered,1)==0) done(result); };
        }

        internal void Send(RgbTrial.Phase phase,MonitorCommand cmd,Func<bool> cancelled,Action<MonitorReply> done,
            Action<MonitorCommand,Func<bool>,Action<MonitorReply>> monitor)
        {
            if (cmd.IsColorPreset) { done(null); return; }
            if (phase==RgbTrial.Phase.Reading) {
                monitor(MonitorCommand.ReadRgb,cancelled,Once(result=>{
                    if (cancelled()) return;
                    hardware=null;
                    if (result==null || result.Confirmed || !RgbBalance.Visible(result.Rgb)) { done(null); return; }
                    if (result.Rgb.Preset==12) { done(result); return; }
                    hardware=result.Rgb;
                    if (hardware.Preset!=5 && hardware.Preset!=11) { done(null); return; }
                    Run(cmd,cancelled,done);
                }));
                return;
            }
            if (!Active) { monitor(cmd,cancelled,done); return; }
            if (phase==RgbTrial.Phase.Applying || phase==RgbTrial.Phase.Confirming) {
                // Do not apply a suggestion measured in a different hardware
                // mode. A revert is guarded by the exact GPU table instead.
                monitor(MonitorCommand.ReadRgb,cancelled,Once(result=>{
                    if (cancelled()) return;
                    if (result==null || result.Confirmed || !hardware.Same(result.Rgb)) { done(null); return; }
                    Run(cmd,cancelled,done);
                }));
            } else Run(cmd,cancelled,done);
        }

        void Run(MonitorCommand cmd,Func<bool> cancelled,Action<MonitorReply> done)
        {
            int preset=hardware.Preset;
            schedule(()=>{
                if (cancelled()) return null;
                if (cmd==MonitorCommand.ReadRgb) {
                    var levels=read(panel,preset);
                    return !GpuColor.Valid(levels) || levels.Preset!=preset ? null : new MonitorReply { Rgb=levels };
                }
                if (!GpuColor.Valid(cmd.ExpectedRgb) || !GpuColor.Valid(cmd.TargetRgb) ||
                    !cmd.ExpectedRgb.Compatible(cmd.TargetRgb) || cmd.ExpectedRgb.Preset!=preset) return null;
                if (cmd.RestoringRgb) {
                    var owner=Volatile.Read(ref applied);
                    if (owner==null || !owner.TargetRgb.Same(cmd.ExpectedRgb) ||
                        !owner.ExpectedRgb.Same(cmd.TargetRgb)) return null;
                    return Undo(owner);
                }
                if (Volatile.Read(ref applied)!=null || !cmd.ExpectedRgb.Same(read(panel,preset)) ||
                    cancelled()) return null;
                var result=write(panel,cmd);
                if (!cmd.Accepts(result)) return null;
                Interlocked.Exchange(ref applied,cmd);
                if (cancelled()) { Undo(cmd); return null; }
                return result;
            },Once(result=>{ if (!cancelled()) done(result); }));
        }
    }
}
