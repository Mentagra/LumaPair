using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace LumaPair
{
    internal static partial class Tests
    {
        // Exercise the public worker boundary against in-memory DDC responses.
        // A read or write outside the expected set of VCP codes fails the test.
        sealed class RgbDevice
        {
            internal string Caps="(prot(monitor)vcp(14(01 05 0B) 16 18 1A D6(01 04 05)))";
            internal readonly uint[] Values=new uint[256], Maxima=new uint[256];
            internal readonly int[] Reads=new int[256];
            internal readonly List<byte> Writes=new List<byte>();
            internal bool Connected=true, Echo=true;
            internal byte Reject, Unreadable;
            internal Action<byte> BeforeRead, AfterWrite;
            internal Action Wait;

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
                if (!Connected || Values[0xd6]!=1 || !Gain(code) || value>Maxima[code])
                    throw new Exception("Unsafe RGB write");
                Writes.Add(code);
                if (code!=Reject && Echo) Values[code]=value;
                if (AfterWrite!=null) AfterWrite(code);
                return code!=Reject;
            }

            internal MonitorReply Run(MonitorCommand command)
            {
                var args=("--io monitor ID "+command.Arguments()).Split(' ');
                var wire=MonitorCommand.Parse(args);
                if (wire==null || wire.Arguments()!=command.Arguments()) throw new Exception("RGB command round trip");
                var result=wire.Execute(()=>Caps,Read,Write,()=>Connected,ms=>{if (Wait!=null) Wait();});
                if (result==null) return null;
                var reply=MonitorReply.Decode(result.Encode());
                if (!command.Accepts(reply)) throw new Exception("RGB reply round trip");
                return reply;
            }
        }

        internal static void RgbHardwareTests()
        {
            var baseline=new RgbLevels(50,50,45,100,200,255,5);
            var target=new RgbLevels(48,60,52,100,200,255,5);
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
                "rgb "+target.Encode()+" "+limit.Encode(),change.Arguments()+" extra","control 22 50 100 60",
                "control 24 50 200 60","control 26 45 255 52","control 20 5 12 11"})
                Expect(MonitorCommand.Parse(("--io monitor ID "+invalid).Split(' '))==null,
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
            var partial=new RgbDevice {Reject=0x1a};
            Expect(partial.Run(change)==null && partial.Writes.SequenceEqual(new byte[]{0x16,0x18,0x1a,0x18,0x16}) &&
                partial.Run(query).Rgb.Same(baseline),"restore earlier changes in reverse after a partial write");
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

        static void RgbHardwareUndoTests(RgbLevels original)
        {
            var preview=new RgbLevels(50,48,38,100,200,255,5);
            var apply=MonitorCommand.ChangeRgb(original,preview);
            var restore=MonitorCommand.RestoreRgb(preview,original);
            Expect(!apply.RestoringRgb && restore.RestoringRgb &&
                restore.Arguments().StartsWith("rgb-restore ",StringComparison.Ordinal),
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
