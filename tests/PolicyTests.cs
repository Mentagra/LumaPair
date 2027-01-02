using System;
using System.IO;
using System.Linq;
using System.IO.Pipes;
using System.Security.AccessControl;
using System.Security.Principal;

namespace LumaPair
{
    internal static class PolicyTests
    {
        // Hosted Windows jobs can run under a network logon. Production
        // explicitly denies that SID. Use an isolated test-only endpoint with
        // access granted to this one identity for the transport round trip.
        static NamedPipeServerStream TestEndpoint(string name)
        {
            if (Environment.UserInteractive) return PolicyPipe.Listen(name);
            var acl = new PipeSecurity();
            using (var identity = WindowsIdentity.GetCurrent())
                acl.AddAccessRule(new PipeAccessRule(identity.User, PipeAccessRights.FullControl, AccessControlType.Allow));
            return new NamedPipeServerStream(name,PipeDirection.InOut,1,PipeTransmissionMode.Byte,
                PipeOptions.Asynchronous,4096,4096,acl);
        }

        // The 1.6 agent used the same packet layout without SyncCandidates.
        // Remove exactly one empty list, keeping every other wire field intact.
        static byte[] WithoutEmptyList(byte[] packet, string key)
        {
            using (var buffer = new MemoryStream())
            using (var writer = new BinaryWriter(buffer)) {
                writer.Write(key);
                writer.Write((byte)4);
                writer.Write(0);
                var field = buffer.ToArray();
                int offset = Enumerable.Range(0,packet.Length-field.Length+1).Single(i =>
                    packet[i]==field[0] && packet.Skip(i).Take(field.Length).SequenceEqual(field));
                return packet.Take(offset).Concat(packet.Skip(offset+field.Length)).ToArray();
            }
        }

        internal static void Run(Action<bool,string> expect)
        {
            string id = new string('A',64);
            var c = new Config { Lid=true, BatteryLid=false, Hold=true, Battery=true, BatteryCap=21,
                Night=true, Start=21, End=6, NightCap=11, Step=8, Source="manual", Manual=62,
                DimIdle=true, DimMinutes=5, DimCap=6, Language="uk" };
            c.Blackout.Add(id);
            c.Linked.Add(id);
            c.SetOffset(id,4);
            c.SetAlias(id,"Экран");
            var s = new State { Local=true, Lid=1, Supply=1, Display=1, Hour=12, UtcTicks=DateTime.UtcNow.Ticks };
            var session = new PolicySession();
            byte[] full = PolicySession.Request(c,s);
            var p = session.Decide(full,1,1);
            var copy = session.Profile;
            expect(copy.Blackout.SetEquals(c.Blackout) && copy.Linked.SetEquals(c.Linked) &&
                copy.Alias(id) == "Экран" && copy.Offset(id)==4 && copy.Manual==62 &&
                copy.Source=="manual" && copy.Step==8 && copy.Language=="uk", "service profile snapshot");
            expect(!p.Blank && !p.Hold && p.Cap == 100, "open on AC");
            byte[] legacy = WithoutEmptyList(full,"SyncCandidates");
            var compatible = new PolicySession();
            var old = compatible.Decide(legacy,1,0);
            expect(old.Cap==21 && compatible.Profile.SyncCandidates.Count==0 &&
                compatible.Profile.Linked.Contains(id) && compatible.Profile.Offset(id)==4 &&
                compatible.Decide(PolicySession.Request(null,s),1,1).Cap==100,
                "1.6 agent sends a full policy and subsequent samples without pending displays");
            var current = new Config();
            current.SyncCandidates.Add(id);
            compatible.Decide(PolicySession.Request(current,s),1,1);
            expect(compatible.Profile.SyncCandidates.SetEquals(new[]{id}),
                "current agents retain their pending displays");
            bool missing = false;
            try { new PolicySession().Decide(WithoutEmptyList(legacy,"Known"),1,1); }
            catch (System.Collections.Generic.KeyNotFoundException) { missing=true; }
            expect(missing,"legacy packets must still contain the known displays list");
            s.Lid=-1;
            p = session.Decide(PolicySession.Request(null,s),0,1);
            expect(p.Blank && p.Hold && p.Lid==0, "system lid event before desktop event");
            s.Lid=0;
            p = session.Decide(PolicySession.Request(null,s),0,0);
            expect(!p.Blank && !p.Hold && p.Cap==21, "live battery state");
            c.BatteryLid=true;
            p = session.Decide(PolicySession.Request(c,s),0,0);
            expect(p.Blank && !p.Hold && session.Profile.BatteryLid, "updated rules on existing pipe");
            c.Enabled=false;
            p = session.Decide(PolicySession.Request(c,s),0,1);
            expect(!p.Blank && !p.Hold, "pause cancels service actions");
            c.Enabled=true;
            c.Lock=true;
            c.Idle=true;
            c.Minutes=15;
            c.TimerEnd=s.UtcTicks+TimeSpan.TicksPerMinute;
            c.TimerCap=16;
            var random = new Random(72);
            for (int i=0; i<256; ++i) {
                s.Lid=random.Next(2); s.Supply=random.Next(2); s.Hour=random.Next(24);
                s.IdleSeconds=random.Next(1200); s.Locked=random.Next(5)==0; s.Conflict=random.Next(6)==0;
                s.UtcTicks+=TimeSpan.TicksPerSecond;
                bool blank=Rules.Sleeping(c,s), hold=Rules.KeepAwake(c,s);
                int level=Rules.Target(c,s,63,id);
                p=Policy.Unpack(session.Decide(PolicySession.Request(i==0?c:null,s),s.Lid,s.Supply).Pack());
                s.Decision=p;
                expect(blank==Rules.Sleeping(c,s) && hold==Rules.KeepAwake(c,s) &&
                    level==Rules.Target(c,s,63,id), "same power and brightness decisions");
                s.Decision=null;
            }
            bool refused=false;
            try { new PolicySession().Decide(PolicySession.Request(null,s),0,1); }
            catch (InvalidDataException) { refused=true; }
            expect(refused,"no stale profile after reconnect");
            refused=false;
            try { session.Decide(full.Take(15).ToArray(),1,1); }
            catch (EndOfStreamException) { refused=true; }
            expect(refused,"truncated message rejected");
            // Local IPC only. No service installation, registry access or monitor calls.
            string name = "LumaPair.Test." + Guid.NewGuid().ToString("N");
            using (var server = TestEndpoint(name))
            using (var client = PolicyPipe.Open(name)) {
                var connect = server.BeginWaitForConnection(null,null);
                client.Connect(3000);
                server.EndWaitForConnection(connect);
                expect(!PolicyPipe.TrustedServer(client),"ordinary process cannot impersonate SCM service");
                for (int i=0; i<3; ++i) {
                    var packet = PolicySession.Request(i==0?c:null,s);
                    PolicyPipe.Send(client,packet);
                    var reply = session.Decide(PolicyPipe.Read(server,2000),s.Lid,s.Supply);
                    PolicyPipe.Send(server,reply.Pack());
                    expect(Policy.Unpack(PolicyPipe.Read(client,2000)).Cap==Rules.Cap(c,s), "local pipe round trip");
                }
                refused=false;
                try { PolicyPipe.Send(client,new byte[65537]); } catch (InvalidDataException) { refused=true; }
                expect(refused,"oversized profile refused");
            }
        }
    }
}
