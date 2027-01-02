using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace LumaPair
{
    // Exercise the actual queue and deadline without starting the engine,
    // reading settings, attaching sensors or launching a monitor process.
    internal sealed partial class Engine
    {
        Engine(Func<long> time,Func<MonitorCommand,Panel,MonitorReply> run)
        {
            config=new Config { Enabled=true };
            controlTime=time;
            runControl=(id,command,invalid,panel,started)=>{
                if (invalid()) return null;
                started();
                return run(command,panel);
            };
        }

        internal static void CheckQueuedRestore(Panel output,MonitorCommand undo,
            Func<MonitorCommand,Panel,MonitorReply> run,Action<bool,string> expect)
        {
            foreach (string scenario in new[]{"refresh","expired","display","remapped","pause"}) {
                long now=0;
                int launches=0, replies=0;
                var queue=new Engine(()=>now,(cmd,p)=>{ ++launches; return run(cmd,p); });
                using (queue.signal) {
                    var view=new View { Panels=new List<Panel>{output.Copy()} };
                    var state=new State { Local=true,Lid=1,Display=1 };
                    queue.Refresh();
                    queue.signal.WaitOne(0);
                    int scanRevision=queue.revision;
                    now=100;
                    MonitorReply result=null;
                    queue.Control(output.Id,undo,()=>false,r=>{ ++replies; result=r; },view);
                    expect(queue.signal.WaitOne(0),"an RGB restore wakes the worker");
                    if (scenario=="display") queue.InvalidateTopology(true);
                    if (scenario=="remapped") view.Panels[0].DeviceName=@"\\.\DISPLAY9";
                    if (scenario=="pause") queue.Configure(new Config { Enabled=false },false);
                    // A 4 s inventory and 3 s external read each fit their limit.
                    // Run repeats a requested scan if its revision has changed.
                    now=scenario=="expired" ? 12100 : scenario=="refresh" ? 7000 : 2000;
                    queue.CompleteProbe(view,state,scanRevision);
                    if (queue.revision!=scanRevision) {
                        now+=now; // A second short scan still fits for real invalidations.
                        queue.CompleteProbe(view,state,queue.revision);
                    }
                    expect(replies==1 && (scenario=="refresh" ?
                        launches==1 && undo.Accepts(result) && now==7000 :
                        launches==0 && result==null),"guarded RGB restore during inventory: "+scenario);
                }
            }
        }
    }

    internal static partial class Tests
    {
        const string RgbTestOutput=@"\\.\DISPLAY12";

        // Exercise the public worker boundary against in-memory DDC responses.
        // A read or write outside the expected set of VCP codes fails the test.
        sealed class RgbDevice
        {
            internal string Caps="(prot(monitor)vcp(14(01 05 0B) 16 18 1A D6(01 04 05)))";
            internal readonly uint[] Values=new uint[256], Maxima=new uint[256];
            internal readonly int[] Reads=new int[256];
            internal readonly List<byte> Writes=new List<byte>();
            internal bool Connected=true, Echo=true;
            bool switching;
            internal byte Reject, Unreadable;
            internal Action<byte> BeforeRead, AfterWrite;
            internal Action Wait;
            internal Action<int> Delay;

            internal RgbDevice()
            {
                Values[0x16]=50; Values[0x18]=50; Values[0x1a]=45;
                Maxima[0x16]=100; Maxima[0x18]=200; Maxima[0x1a]=255;
                Values[0x14]=5; Maxima[0x14]=12; Values[0xd6]=1;
            }

            bool Gain(byte code) { return code==0x16 || code==0x18 || code==0x1a; }

            bool Read(byte code,out uint current,out uint maximum)
            {
                if (!Connected || (!Gain(code) && code!=0x14 && code!=0xd6)) throw new Exception("Unexpected RGB read");
                ++Reads[code];
                if (BeforeRead!=null) BeforeRead(code);
                current=Values[code]; maximum=Maxima[code];
                return code!=Unreadable;
            }

            bool Write(byte code,uint value)
            {
                if (!Connected || Values[0xd6]!=1 || (switching ? code!=0x14 : !Gain(code)) || value>Maxima[code])
                    throw new Exception("Unsafe RGB write");
                Writes.Add(code);
                if (code!=Reject && Echo) Values[code]=value;
                if (AfterWrite!=null) AfterWrite(code);
                return code!=Reject;
            }

            internal MonitorReply Run(MonitorCommand command,Panel panel=null)
            {
                switching=command.IsColorPreset;
                if (panel==null && command.TargetRgb!=null) panel=new Panel { DeviceName=RgbTestOutput };
                string arguments=command.Arguments(RgbTestOutput);
                var args=("--io monitor ID "+arguments).Split(' ');
                var wire=MonitorCommand.Parse(args);
                if (wire==null || wire.Arguments(RgbTestOutput)!=arguments) throw new Exception("RGB command round trip");
                var result=wire.Execute(()=>Caps,Read,Write,()=>Connected,ms=>{
                    if (Delay!=null) Delay(ms);
                    if (Wait!=null) Wait();
                },panel);
                if (result==null) return null;
                var reply=MonitorReply.Decode(result.Encode());
                if (!command.Accepts(reply)) throw new Exception("RGB reply round trip");
                return reply;
            }
        }

        static void WorkerLayoutTests(RgbLevels basis,RgbLevels target)
        {
            var selected=new Panel { Id=new string('A',64),DeviceName=RgbTestOutput,Width=1920,Height=1080 };
            var live=selected.Copy();
            var view=new View { Panels=new List<Panel>{live} };
            live.Percent=-1;
            live.Error="brightness unavailable";
            Expect(MonitorCommand.RgbOutput(view,selected,false)==live,
                "an unsupported brightness control does not disable RGB");
            live.Left+=80;
            Expect(MonitorCommand.RgbOutput(view,selected,true)==null,"unconfirmed moved output");
            live.Error="";
            live.Percent=50;
            Expect(MonitorCommand.RgbOutput(view,selected,false)==null &&
                MonitorCommand.RgbOutput(view,selected,true)==live,"only a guarded return may follow a moved output");
            live.DeviceName=@"\\.\DISPLAY13";
            Expect(MonitorCommand.RgbOutput(view,selected,true)==null,"never follow a remapped output");
            var events=new DeviceEvents();
            var change=MonitorCommand.ChangeRgb(basis,target);
            var undo=MonitorCommand.RestoreRgb(target,basis);
            var queuedDevice=new RgbDevice();
            Expect(change.Accepts(queuedDevice.Run(change)),"apply a trial before the refresh");
            Engine.CheckQueuedRestore(selected,undo,queuedDevice.Run,Expect);
            Expect(queuedDevice.Writes.Count==6 && queuedDevice.Run(MonitorCommand.ReadRgb).Rgb.Same(basis),
                "one complete guarded return restores the original monitor values");
            var device=new RgbDevice();
            foreach (var command in new[]{change,undo}) {
                string verb=command.RestoringRgb ? "rgb-restore " : "rgb ";
                string body=verb+command.ExpectedRgb.Encode()+" "+command.TargetRgb.Encode();
                string prefix="--io monitor "+selected.Id+" "+body;
                Expect(command.Arguments(selected.DeviceName)==body+" 12" &&
                    MonitorCommand.Parse(prefix.Split(' '))==null,"RGB worker requires the selected display number");
                foreach (string bad in new[]{null,"","DISPLAY12",@"\\.\display12",@"\\.\DISPLAY1\other"})
                    Expect(command.Arguments(bad)==null,"reject non-canonical GDI output names");
                foreach (string bad in new[]{"","0","012","+12","-1","12 ","12\0","12\n","12\"","１２","4294967296","12 extra"})
                    Expect(command.Arguments(@"\\.\DISPLAY"+bad)==null &&
                        MonitorCommand.Parse((prefix+" "+bad).Split(' '))==null,"reject invalid output numbers on both sides");

                // The ID and the gains still match, but GDI changed the
                // mapping after Process.Start and before the first DDC call.
                var launching=new DeviceEvents.Request(events);
                int reads=device.Reads.Sum(),writes=device.Writes.Count;
                var rejected=launching.Execute(command,()=>false,()=>false,(invalid,started)=>{
                    started();
                    events.Interrupt(true);
                    Expect(!invalid(),"the started RGB child owns the binding check");
                    return device.Run(command,live);
                });
                Expect(rejected==null && device.Reads.Sum()==reads && device.Writes.Count==writes,
                    "reject a post-launch GDI remap before preview or rollback touches the device");

                int generation=events.Generation;
                var request=new DeviceEvents.Request(events);
                var reply=request.Execute(command,()=>false,()=>generation!=events.Generation,(invalid,started)=>{
                    Expect(!invalid(),"RGB worker launch is current");
                    started();
                    // Model the transport polling cancellation during each
                    // verification delay, including during the undo itself.
                    device.Wait=delegate {
                        events.Interrupt(true);
                        if (invalid()) throw new TimeoutException();
                    };
                    return device.Run(command);
                });
                Expect(command.Accepts(reply) && generation!=events.Generation,
                    "display notifications during DDC waits do not cut a triplet short");
            }
            Expect(device.Writes.Count==6 && device.Run(MonitorCommand.ReadRgb).Rgb.Same(basis),
                "one complete RGB preview and one complete guarded return");

            var queued=new DeviceEvents.Request(events);
            events.Interrupt(true);
            Expect(queued.Execute(change,()=>false,()=>false,(invalid,started)=>{
                throw new Exception("started a stale command");
            })==null,"a display event invalidates a queued SET");
            foreach (var command in new[]{MonitorCommand.ReadRgb,MonitorCommand.Refresh,change,undo}) {
                bool writing=command.TargetRgb!=null;
                var request=new DeviceEvents.Request(events);
                var reply=request.Execute(command,()=>false,()=>false,(invalid,started)=>{
                    started();
                    events.Interrupt(true);
                    if (writing) events.Interrupt(false);
                    Expect(invalid(),"reads stop on movement and RGB writes still stop on power events");
                    return new MonitorReply();
                });
                Expect(reply==null,"do not deliver a cancelled worker reply");
            }
            foreach (bool launch in new[]{false,true}) {
                bool blocked=false;
                var request=new DeviceEvents.Request(events);
                var reply=request.Execute(change,()=>blocked,()=>false,(invalid,started)=>{
                    if (launch) { started(); blocked=true; }
                    else events.Interrupt(true);
                    Expect(invalid(),"honor the last prelaunch check, pause, cancellation and deadline");
                    return new MonitorReply();
                });
                Expect(reply==null,"blocked worker cannot acknowledge RGB");
            }
            var unplugged=new RgbDevice();
            var lost=new DeviceEvents.Request(events);
            var result=lost.Execute(change,()=>false,()=>false,(invalid,started)=>{
                started();
                unplugged.AfterWrite=code=>{ events.Interrupt(true); unplugged.Connected=false; };
                return unplugged.Run(change);
            });
            Expect(result==null && unplugged.Writes.Count==1,
                "the worker stops at the physical identity check after a disconnect");
        }

        internal static void RgbHardwareTests()
        {
            ColorPresetTests();
            var baseline=new RgbLevels(50,50,45,100,200,255,5);
            var target=new RgbLevels(48,60,52,100,200,255,5);
            WorkerLayoutTests(baseline,target);
            InterruptedRgbRestart(baseline,target);
            var change=MonitorCommand.ChangeRgb(baseline,target);
            var query=MonitorCommand.ReadRgb;
            var device=new RgbDevice();
            var reply=device.Run(query);
            Expect(reply.Rgb.Same(baseline) && !reply.Confirmed && device.Writes.Count==0,
                "RGB read preserves individual native ranges without test writes");
            var ordinary=new RgbDevice();
            Expect(ordinary.Run(MonitorCommand.Refresh).Rgb==null &&
                ordinary.Reads[0x14]+ordinary.Reads[0x16]+ordinary.Reads[0x18]+ordinary.Reads[0x1a]==0,
                "ordinary controls never probe the gains or colour preset");
            var bare=new RgbDevice {Caps="(VCP (16 18 1a))",Unreadable=0x14};
            var unmarked=bare.Run(query).Rgb;
            Expect(unmarked.Preset==-1 && bare.Reads[0x14]==0 && !unmarked.Compatible(baseline),
                "a preset is optional only if not declared");
            Expect(bare.Run(change)==null && bare.Writes.Count==0,"changing preset support invalidates RGB request");
            var bareTarget=new RgbLevels(50,50,50,100,200,255,-1);
            Expect(bare.Run(MonitorCommand.ChangeRgb(unmarked,bareTarget)).Rgb.Same(bareTarget) &&
                bare.Writes.SequenceEqual(new byte[]{0x1a}),"only the blue gain changes without a preset");

            foreach (string caps in new[] {null,"", "(vcp(16 18))", "(vcp(14(16 18 1A)))",
                "(model(vcp(16 18 1A)))", "(vcp(16 18 1A(00 01)))","(vcp(16 16 18 1A))",
                "(vcp(16 18 1A 14(XX)))", "(vcp(14 14 16 18 1A))","(vcp(16 18 1A))junk"}) {
                var unknown=new RgbDevice {Caps=caps};
                Expect(unknown.Run(query).Rgb==null && unknown.Run(change)==null &&
                    unknown.Reads[0x16]==0 && unknown.Writes.Count==0,"require three explicit continuous gains");
            }
            foreach (byte code in new byte[]{0x14,0x16,0x18,0x1a,0xd6}) {
                var locked=new RgbDevice {Unreadable=code};
                Expect(locked.Run(query)==null && locked.Run(change)==null && locked.Writes.Count==0,
                    "unreadable advertised channel, mode or power blocks RGB");
            }
            var absent=new RgbDevice {Connected=false};
            var sleep=new RgbDevice();
            sleep.Values[0xd6]=4;
            Expect(absent.Run(change)==null && sleep.Run(change)==null &&
                absent.Reads[0xd6]==0 && sleep.Reads[0x16]==0,"no RGB access after sleep or disconnect");

            foreach (string invalid in new[]{null,"","1,2,3,4,5,6","1,2,3,4,5,6,7,8","-1,2,3,4,5,6,7",
                "1,2,3,4,0,6,7","1,2,3,4,5,65536,7","1,2,3,4,5,6,256","1,2,3,4,5,6,-2",
                "1,6,3,4,5,6,7","1,2,3,4,5,6, 7","1,2,3,4,5,6,7\0"}) {
                Expect(RgbLevels.Parse(invalid)==null,"reject invalid RGB tuple");
                bool rejected=false;
                try { MonitorReply.Decode("rgb1."+invalid); } catch (InvalidDataException) { rejected=true; }
                Expect(rejected,"discard malformed RGB payload");
            }
            var limit=new RgbLevels(65535,0,1,65535,1,1,255);
            Expect(limit.Same(RgbLevels.Parse(limit.Encode())) && !limit.Same(null),"gain and mode boundaries");
            var black=new RgbLevels(0,0,0,100,200,255,5);
            Expect(MonitorCommand.ChangeRgb(null,target)==null && MonitorCommand.ChangeRgb(target,null)==null &&
                MonitorCommand.ChangeRgb(baseline,baseline)==null && MonitorCommand.ChangeRgb(baseline,limit)==null &&
                MonitorCommand.ChangeRgb(baseline,black)==null && MonitorCommand.ChangeRgb(black,baseline)==null &&
                MonitorCommand.ChangeRgb(baseline,new RgbLevels(50,50,256,100,200,255,5))==null,
                "no stale, incompatible, redundant or out-of-range RGB commands");
            foreach (string invalid in new[] {"rgb "+target.Encode(),"rgb "+target.Encode()+" "+target.Encode(),
                "rgb "+baseline.Encode()+" "+black.Encode(),
                "rgb-restore","rgb-restore "+target.Encode(),"rgb-restore "+target.Encode()+" "+target.Encode(),
                "rgb-restore "+target.Encode()+" "+black.Encode(),"rgb-restore "+target.Encode()+" "+limit.Encode(),
                "rgb "+target.Encode()+" "+limit.Encode(),change.Arguments(RgbTestOutput)+" extra","control 22 50 100 60",
                "control 24 50 200 60","control 26 45 255 52","control 20 5 12 11"})
                Expect(MonitorCommand.Parse(("--io monitor ID "+invalid).Split(' '))==null &&
                    MonitorCommand.Parse(("--io monitor ID "+invalid+" 12").Split(' '))==null,
                    "no unguarded colour changes in the worker");
            Expect(!change.Accepts(reply) && !change.Accepts(new MonitorReply {Rgb=baseline,Confirmed=true}) &&
                !query.Accepts(new MonitorReply {Rgb=target,Confirmed=true}) && !MonitorCommand.Refresh.Accepts(reply),
                "do not accept a mismatched worker reply");

            for (int mask=1;mask<=7;++mask) {
                var monitor=new RgbDevice();
                var to=new RgbLevels((mask&1)==0?50:48,(mask&2)==0?50:60,(mask&4)==0?45:52,100,200,255,5);
                var result=monitor.Run(MonitorCommand.ChangeRgb(baseline,to));
                var expected=new byte[]{ 0x16,0x18,0x1a }.Where((code,i)=>(mask&(1<<i))!=0);
                Expect(result.Confirmed && result.Rgb.Same(to) && monitor.Writes.SequenceEqual(expected),
                    "exactly one SET per changed gain");
                foreach (int code in new[]{0x16,0x18,0x1a})
                    Expect(monitor.Reads[code]>monitor.Writes.Count,"verify even unchanged gains after each SET");
            }
            var single=new RgbDevice();
            single.Values[0x18]=single.Values[0x1a]=0;
            var swap=MonitorCommand.ChangeRgb(single.Run(query).Rgb,new RgbLevels(0,0,50,100,200,255,5));
            Expect(single.Run(swap).Confirmed && single.Writes.SequenceEqual(new byte[]{0x1a,0x16}),
                "activate blue before clearing the only illuminated channel");
            var undo=new RgbDevice { Reject=0x16 };
            undo.Values[0x18]=undo.Values[0x1a]=0;
            Expect(undo.Run(swap)==null && undo.Writes.SequenceEqual(new byte[]{0x1a,0x16,0x1a}) &&
                undo.Values[0x16]==50 && undo.Values[0x1a]==0,"undo channel swap in reverse order");
            foreach (int code in new[]{0x16,0x18,0x1a,0x14}) {
                var altered=new RgbDevice();
                ++altered.Values[code];
                Expect(altered.Run(change)==null && altered.Writes.Count==0,"physical control invalidates previous RGB");
            }
            foreach (uint maximum in new[]{0u,44u,256u,65536u,UInt32.MaxValue}) {
                var altered=new RgbDevice();
                altered.Maxima[0x1a]=maximum;
                Expect(altered.Run(change)==null && altered.Writes.Count==0,"stale or invalid blue scale");
            }
            var race=new RgbDevice();
            race.BeforeRead=code=>{ if (code==0x16 && race.Reads[code]==2) ++race.Values[code]; };
            Expect(race.Run(change)==null && race.Writes.Count==0,"revalidate gain immediately before writing");

            var delayed=new RgbDevice();
            int waits=0;
            delayed.Wait=()=>{ delayed.Unreadable=++waits==1 ? (byte)0x1a : (byte)0; };
            Expect(delayed.Run(change).Confirmed && delayed.Writes.Count==3 && waits==4,"retry a lost read, never the write");
            var ignored=new RgbDevice { Echo=false };
            Expect(ignored.Run(change)==null && ignored.Writes.Count==1,"preset blocks SET despite driver success");
            var late=new RgbDevice {Reject=0x16};
            late.Wait=()=>{
                if (late.Reject==0x16) { late.Values[0x16]=48; late.Reject=0; }
            };
            Expect(late.Run(change)==null && late.Writes.SequenceEqual(new byte[]{0x16,0x16}) &&
                late.Values[0x16]==50,"restore a delayed SET even if acknowledgement failed");
            foreach (bool external in new[]{false,true}) {
                var delayedGreen=new RgbDevice { Reject=0x18 };
                int afterLoss=0;
                delayedGreen.Wait=delegate {
                    if (delayedGreen.Writes.Contains(0x18) && ++afterLoss==2) {
                        // The first read after the lost ACK still showed 50.
                        // Either our SET arrives late or the OSD sets a third gain.
                        delayedGreen.Values[0x18]=external ? 63u : 60u;
                        delayedGreen.Reject=0;
                    }
                };
                Expect(delayedGreen.Run(change)==null && afterLoss>=2 &&
                    delayedGreen.Writes.SequenceEqual(external ? new byte[]{0x16,0x18,0x16} :
                        new byte[]{0x16,0x18,0x18,0x16}) &&
                    delayedGreen.Values[0x16]==50 && delayedGreen.Values[0x18]==(external ? 63u : 50u) &&
                    delayedGreen.Values[0x1a]==45,
                    "settle a lost second ACK before undoing the first gain, external="+external);
            }
            var partial=new RgbDevice {Reject=0x1a};
            Expect(partial.Run(change)==null && partial.Writes.SequenceEqual(new byte[]{0x16,0x18,0x1a,0x18,0x16}) &&
                partial.Run(query).Rgb.Same(baseline),"restore earlier changes in reverse after a partial write");
            SlowRgbRejection(change);
            RgbHardwareUndoTests(baseline);
            var competing=new RgbDevice {Reject=0x18};
            competing.AfterWrite=code=>{ if (code==0x18) competing.Values[0x16]=42; };
            Expect(competing.Run(change)==null && competing.Writes.Count==2 && competing.Values[0x16]==42,
                "do not restore over a different value set outside LumaPair");
            var coupled=new RgbDevice();
            coupled.AfterWrite=code=>{ if (coupled.Writes.Count==1) coupled.Values[0x1a]=60; };
            Expect(coupled.Run(change)==null && coupled.Writes.SequenceEqual(new byte[]{0x16,0x16}) &&
                coupled.Values[0x16]==50 && coupled.Values[0x1a]==60,"do not accept a coupled change to another gain");
            foreach (var interrupt in new Action<RgbDevice>[] { f=>f.Connected=false, f=>f.Values[0x14]=11,
                f=>f.Values[0xd6]=4, f=>f.Maxima[0x1a]=100 }) {
                var interrupted=new RgbDevice();
                interrupted.AfterWrite=code=>interrupt(interrupted);
                Expect(interrupted.Run(change)==null && interrupted.Writes.Count==1,
                    "no more writes after losing display, colour mode, power or scale");
            }
        }

        static void SlowRgbRejection(MonitorCommand change)
        {
            // Same deadline as Transport.Control. Count simulated DDC time as
            // well as waits: a full triplet also reads power and the preset.
            int now=0;
            var slow=new RgbDevice { Reject=0x1a };
            slow.Delay=ms=>{ now+=ms; if (now>=10500) slow.Connected=false; };
            slow.BeforeRead=code=>slow.Delay(150);
            slow.AfterWrite=code=>slow.Delay(100);
            var result=slow.Run(change);
            Expect(result==null && now<10500 && slow.Writes.SequenceEqual(new byte[]{0x16,0x18,0x1a,0x18,0x16}) &&
                slow.Values[0x16]==50 && slow.Values[0x18]==50 && slow.Values[0x1a]==45,
                "restore both earlier gains within the RGB worker budget, elapsed="+now+" ms, red="+slow.Values[0x16]);

            foreach (string scenario in new[]{"late","preset","power","range","disconnect"}) {
                var device=new RgbDevice { Reject=0x18 };
                int waited=0;
                device.Delay=ms=>{
                    if (device.Reject==0 || device.Writes.Count!=2) return;
                    waited+=ms;
                    if (waited<760) return;
                    device.Reject=0;
                    device.Values[0x18]=60;
                    if (scenario=="preset") device.Values[0x14]=11;
                    if (scenario=="power") device.Values[0xd6]=4;
                    if (scenario=="range") device.Maxima[0x1a]=100;
                    if (scenario=="disconnect") device.Connected=false;
                };
                Expect(device.Run(change)==null && waited==760 && (scenario=="late" ?
                    device.Writes.SequenceEqual(new byte[]{0x16,0x18,0x18,0x16}) &&
                    device.Values[0x16]==50 && device.Values[0x18]==50 : device.Writes.Count==2),
                    "guard a green SET arriving at the end of the settling window: "+scenario);
            }
        }

        static void InterruptedRgbRestart(RgbLevels basis,RgbLevels target)
        {
            foreach (bool external in new[]{false,true}) {
                var device=new RgbDevice { Reject=0x18 };
                string record=null;
                bool denyRead=false,denyWrite=false;
                Func<RgbTrial> open=()=>new RgbTrial(new string('A',64),()=>0,key=>{
                    if (denyRead) throw new IOException();
                    return record;
                },(key,value)=>{
                    if (denyWrite) throw new IOException();
                    record=value;
                },(cmd,cancel,done)=>{
                    var reply=device.Run(cmd);
                    if (!cancel()) done(reply);
                },delegate {});
                var trial=open();
                trial.Read();
                trial.Edit(target);
                device.AfterWrite=code=>{
                    if (code!=0x18) return;
                    device.Connected=false;
                    trial.Stop(); // No worker completion reaches the old editor.
                };
                trial.Preview();
                var pending=record;
                Expect(device.Writes.SequenceEqual(new byte[]{0x16,0x18}) &&
                    basis.Same(RgbHistory.Decode(record,basis).Previous),"interruption retains the original triplet");
                device.AfterWrite=null;
                device.Connected=true;
                device.Unreadable=0x18;
                device.Writes.Clear();
                trial=open();
                trial.Read();
                trial.Read();
                Expect(trial.State==RgbTrial.Phase.Unavailable && record==pending && device.Writes.Count==0,
                    "persistent channel read failure after restart cannot cause an undo");
                device.Unreadable=0;
                denyRead=true;
                trial.Read();
                Expect(trial.State==RgbTrial.Phase.Unavailable && record==pending && device.Writes.Count==0,
                    "an inaccessible journal cannot authorize a recovery");
                denyRead=false;
                trial.Read();
                Expect(basis.Same(trial.History.Previous) && trial.Current.Red==target.Red &&
                    trial.Current.Green==basis.Green && device.Writes.Count==0,"offer a partial triplet for review only");
                trial.Edit(trial.History.Previous);
                denyWrite=true;
                trial.Preview();
                trial.Preview();
                Expect(record==pending && device.Writes.Count==0,"a read-only journal blocks repeated recovery attempts");
                denyWrite=false;
                if (external) device.Values[0x16]=42;
                trial.Preview();
                if (external) {
                    Expect(trial.State==RgbTrial.Phase.Unavailable && device.Writes.Count==0 &&
                        device.Values[0x16]==42 && record==pending,"leave later OSD changes and recovery data intact");
                } else {
                    trial.Keep();
                    var saved=RgbHistory.Decode(record,basis);
                    Expect(saved.Previous==null && basis.Same(saved.Saved) && basis.Same(device.Run(MonitorCommand.ReadRgb).Rgb) &&
                        device.Writes.SequenceEqual(new byte[]{0x16}),"explicit recovery writes only the interrupted gain");
                }
            }
        }

        static RgbDevice PresetMonitor(int mode=5)
        {
            var monitor=new RgbDevice { Caps="(vcp(14(05 08 0B 0C) 16 18 1A D6(01 04 05)))" };
            monitor.Maxima[0x18]=monitor.Maxima[0x1a]=100;
            monitor.Values[0x14]=(uint)mode;
            return monitor;
        }

        static void ColorPresetTests()
        {
            var panel=new Panel { Id=new string('B',64), Name="MS27GQ2K-i1", Connection="HDMI" };
            var expected=new RgbLevels(50,50,45,100,100,100,5);
            var command=MonitorCommand.ChangeColorPreset(expected,12);
            Expect(MonitorCommand.SupportsCustomPreset(panel) && command.IsColorPreset &&
                command.Code==0x14 && command.Previous==5 && command.Target==12 &&
                command.ExpectedRgb.Same(expected) && command.TargetRgb==null,
                "a preset command guards the old triplet without specifying new gains");
            foreach (var change in new Action<Panel>[] { p=>p.Name="MS27GQ2K-i11", p=>p.Name+=" №2",
                p=>p.Name=null, p=>p.BuiltIn=true, p=>p.Connection="DisplayPort", p=>p.Error="ambiguous", p=>p.Id="" }) {
                var other=panel.Copy();
                change(other);
                var unknown=PresetMonitor();
                Expect(!MonitorCommand.SupportsCustomPreset(other) && unknown.Run(command,other)==null &&
                    unknown.Reads.Sum()==0 && unknown.Writes.Count==0,"preset unavailable for unrelated hardware");
            }
            Expect(!MonitorCommand.SupportsCustomPreset(null) && PresetMonitor().Run(command)==null,
                "an absent worker identity cannot switch modes");
            foreach (int from in new[]{-1,5,8,11,12,255})
            foreach (int to in new[]{-1,5,8,11,12,255}) {
                var old=new RgbLevels(50,50,45,100,100,100,from);
                var request=MonitorCommand.ChangeColorPreset(old,to);
                bool allowed=((from==5 || from==11) && to==12) || (from==12 && (to==5 || to==11));
                Expect((request!=null)==allowed,"only the four known custom preset transitions are permitted");
                if (!allowed) continue;
                var monitor=PresetMonitor(from);
                monitor.AfterWrite=code=>{monitor.Values[0x16]=49;monitor.Values[0x1a]=49;};
                var reply=monitor.Run(request,panel);
                Expect(reply!=null && reply.Confirmed && reply.Rgb.Same(new RgbLevels(49,50,49,100,100,100,to)) &&
                    monitor.Writes.SequenceEqual(new byte[]{0x14}) && monitor.Reads[0x16]>=4 &&
                    monitor.Reads[0x18]>=4 && monitor.Reads[0x1a]>=4,"switch once and report stable actual gains");
            }
            foreach (var invalid in new RgbLevels[]{null,new RgbLevels(0,0,0,100,100,100,5),
                new RgbLevels(101,50,45,100,100,100,5)})
                Expect(MonitorCommand.ChangeColorPreset(invalid,12)==null,"reject invalid or all-black preset source");
            foreach (var text in new[]{"color-preset 12",command.Arguments()+" extra",
                "color-preset "+expected.Encode()+" 11","color-preset "+expected.Encode()+" 012",
                "color-preset "+expected.Encode()+" +12","color-preset "+expected.Encode()+" 12\0",
                "color-preset 1,2,3 12","control 20 5 12 12"})
                Expect(MonitorCommand.Parse(("--io monitor ID "+text).Split(' '))==null,
                    "closed worker grammar for color presets");
            foreach (var reply in new[]{new MonitorReply { Confirmed=true },new MonitorReply { Rgb=expected,Confirmed=true },
                new MonitorReply { Rgb=new RgbLevels(1,2,3,100,100,100,12) },
                new MonitorReply { Rgb=new RgbLevels(0,0,0,100,100,100,12), Confirmed=true },
                new MonitorReply { Rgb=new RgbLevels(1,2,3,100,100,99,12), Confirmed=true }})
                Expect(!command.Accepts(reply),"worker success requires confirmed, valid gains in the requested mode");
            foreach (var caps in new[]{"14 16 18 1A D6","14(05 0C) 16 18 D6","14(05 0C) 16 18 1A",
                "14(05 0B) 16 18 1A D6","14(0B 0C) 16 18 1A D6","14(05 0C 0C) 16 18 1A D6",
                "14(05 0C) 14 16 18 1A D6","14(05 0C XX) 16 18 1A D6"}) {
                var monitor=PresetMonitor();
                monitor.Caps="(vcp("+caps+"))";
                Expect(monitor.Run(command,panel)==null && monitor.Writes.Count==0,
                    "advertise both modes, unambiguous RGB gains and power before SET");
            }
            foreach (byte code in new byte[]{0xd6,0x14,0x16,0x18,0x1a}) {
                var unreadable=PresetMonitor();
                unreadable.Unreadable=code;
                Expect(unreadable.Run(command,panel)==null && unreadable.Writes.Count==0,"require each read");
                var stale=PresetMonitor();
                stale.BeforeRead=c=>{ if (c==code && stale.Reads[c]==2) ++stale.Values[c]; };
                Expect(stale.Run(command,panel)==null && stale.Writes.Count==0,"reject a changed source before SET");
                if (code==0xd6) continue;
                var changed=PresetMonitor();
                ++changed.Maxima[code];
                Expect(changed.Run(command,panel)==null && changed.Writes.Count==0,"detect stale feature bounds");
            }
            foreach (var interrupt in new Action<RgbDevice>[] { f=>f.Connected=false, f=>f.Values[0xd6]=4,
                f=>f.Values[0x14]=8, f=>f.Maxima[0x16]=101, f=>f.Unreadable=0x1a,
                f=>f.Values[0x16]=f.Values[0x18]=f.Values[0x1a]=0 }) {
                var monitor=PresetMonitor();
                monitor.AfterWrite=code=>interrupt(monitor);
                Expect(monitor.Run(command,panel)==null && monitor.Writes.SequenceEqual(new byte[]{0x14}),
                    "no success or extra write after losing identity, mode, power, gains or scale");
            }
            var unstable=PresetMonitor();
            unstable.BeforeRead=c=>{if (c==0x16 && unstable.Reads[c]==4) ++unstable.Values[c];};
            Expect(unstable.Run(command,panel)==null && unstable.Writes.Count==1,
                "two different gain readings in the new bank cannot confirm a switch");
            foreach (bool ack in new[]{true,false}) {
                var refused=PresetMonitor();
                refused.Echo=false;
                if (!ack) refused.Reject=0x14;
                Expect(refused.Run(command,panel)==null && refused.Writes.Count==1,
                    "no replay when the monitor ignores or rejects the preset");
            }
            var delayed=PresetMonitor();
            int waits=0;
            delayed.Echo=false;
            delayed.Wait=()=>{if (++waits==2) delayed.Values[0x14]=12;};
            Expect(delayed.Run(command,panel).Confirmed && waits==3 && delayed.Writes.Count==1,
                "a delayed transition still requires two matching reads and only one SET");
        }

        static void RgbHardwareUndoTests(RgbLevels original)
        {
            var preview=new RgbLevels(50,48,38,100,200,255,5);
            var apply=MonitorCommand.ChangeRgb(original,preview);
            var restore=MonitorCommand.RestoreRgb(preview,original);
            Expect(!apply.RestoringRgb && restore.RestoringRgb &&
                restore.Arguments(RgbTestOutput).StartsWith("rgb-restore ",StringComparison.Ordinal),
                "explicit undo survives the monitor worker boundary");
            var stale=new RgbDevice();
            Expect(stale.Run(restore)==null && stale.Writes.Count==0,
                "restore still requires an exact current preview");

            foreach (bool reachedMonitor in new[]{false,true}) {
                var device=new RgbDevice();
                Expect(device.Run(apply).Confirmed,"apply a two-channel preview");
                device.Writes.Clear();
                device.Reject=0x1a;
                // A failed acknowledgement on the second channel can mean
                // either rejection or that the monitor already restored it.
                device.AfterWrite=code=>{
                    if (code==0x1a && reachedMonitor) device.Values[code]=45;
                };
                Expect(device.Run(restore)==null && device.Writes.SequenceEqual(new byte[]{0x18,0x1a}) &&
                    device.Values[0x18]==50 && device.Values[0x1a]==(reachedMonitor ? 45u : 38u),
                    "failed second undo never reapplies either unconfirmed gain");
            }
            var ignored=new RgbDevice();
            ignored.Run(apply);
            ignored.Writes.Clear();
            ignored.AfterWrite=code=>{ if (code==0x18) ignored.Echo=false; };
            Expect(ignored.Run(restore)==null && ignored.Writes.SequenceEqual(new byte[]{0x18,0x1a}) &&
                ignored.Values[0x18]==50 && ignored.Values[0x1a]==38,
                "failed readback of the second undo preserves the first restored gain");
            var confirmed=new RgbDevice();
            confirmed.Run(apply);
            var result=confirmed.Run(restore);
            Expect(result.Confirmed && result.Rgb.Same(original) && confirmed.Writes.Count==4,
                "a successful undo verifies the original triplet exactly once");
        }
    }
}
