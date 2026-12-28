using System;
using System.Collections.Generic;
using System.Linq;

namespace LumaPair
{
    internal static class AdaptiveTests
    {
        // Explicitly reject any unexpected I/O. Read-back can differ from the
        // requested percentage on stepped laptop panels and inexpensive monitors.
        sealed class Rig : Devices
        {
            internal readonly Panel Laptop = new Panel { Id=new string('1',64), Percent=50, BuiltIn=true };
            internal readonly Panel Desk = new Panel { Id=new string('2',64), Percent=15 };
            internal readonly Panel Right = new Panel { Id=new string('3',64), Percent=25 };
            internal readonly List<Panel> Panels;
            internal readonly List<string> ReadLog = new List<string>(), Writes = new List<string>();
            internal readonly Config C = new Config { Source=Config.Adaptive };
            internal readonly State S = new State { Local=true, Supply=1, Display=1, Lid=1, Hour=12 };
            internal bool Stale, Interrupt, Timeout, Quantize, DelayedWrite;
            internal int Scans;
            internal int? Delayed;
            internal readonly Controller Controller;
            internal Rig(bool pending = false, Func<long> clock=null)
            {
                Panels = new List<Panel>{ Desk, Laptop, Right };
                C.Linked.UnionWith(new[]{Laptop.Id,Desk.Id});
                Controller = new Controller(this,pending ? new HashSet<string>{Desk.Id} : new HashSet<string>(),clock);
            }
            internal View Tick(long time, bool changed=false, bool scan=false)
            {
                return Controller.Step(C,S,time,scan,changed,()=>Stale);
            }
            internal override List<Panel> Scan()
            {
                Scans++;
                return Panels.Select(p=>p.Copy()).ToList();
            }
            internal override int Read(string id)
            {
                ReadLog.Add(id);
                return Delayed ?? Laptop.Percent;
            }
            internal override int ReadExternal(string id)
            {
                ReadLog.Add(id);
                if (Interrupt) Stale=true;
                if (Timeout) throw new TimeoutException();
                return Panels.Single(p=>p.Id==id).Percent;
            }
            internal override Panel Set(string id, int level)
            {
                Writes.Add(id);
                Panel panel = Panels.Single(p=>p.Id==id);
                panel.Percent = Quantize ? (level+5)/10*10 : level;
                if (DelayedWrite) throw new TimeoutException();
                return panel.Copy();
            }
            internal override int CheckPower(string id) { throw new Exception("Monitor state not expected"); }
            internal override string Power(string id, int mode)
            {
                if (mode==1 && id==Desk.Id) return Transport.Timeout;
                throw new Exception("Power command not expected");
            }
            internal override void Save(HashSet<string> pending) { throw new Exception("No profile access"); }
            internal override bool Hold(bool enabled) { throw new Exception("No power changes"); }
        }

        internal static void Run(Action<bool,string> expect)
        {
            var rig = new Rig { Quantize=true };
            string a=rig.Laptop.Id, b=rig.Desk.Id, d=rig.Right.Id;
            rig.C.SetCalibration(b,new[]{0,15,40,65,95});
            rig.C.SetOffset(b,3);
            var initial = rig.Tick(0);
            expect(initial.SourceId==a && initial.Level==50 && rig.Desk.Percent==40 &&
                rig.Writes.SequenceEqual(new[]{b}) && rig.ReadLog.Count==0,"adaptive starts with built-in and maps output");
            rig.Tick(2999);
            expect(rig.ReadLog.Count==0,"wait for external interval");
            expect(rig.Tick(3000).SourceId==a && rig.ReadLog.SequenceEqual(new[]{b}) && rig.Writes.Count==1,
                "acknowledged rounded value is not user input");
            rig.Quantize=false;
            rig.Desk.Percent=72;
            rig.C.SetOffset(a,-4);
            var moved = rig.Tick(6000);
            expect(moved.SourceId==b && moved.Level==72 && rig.Laptop.Percent==68 &&
                rig.Writes.SequenceEqual(new[]{b,a}),"physical monitor adjustment drives laptop with its own correction");
            rig.Delayed=50;
            expect(rig.Tick(6100,true).SourceId==b && rig.Writes.Count==2,"ignore delayed WMI sample");
            rig.Delayed=null;
            expect(rig.Tick(6300,true).SourceId==b && rig.Writes.Count==2,"ignore WMI echo");
            rig.Laptop.Percent=61;
            expect(rig.Tick(6700,true).SourceId==a && rig.Desk.Percent==54 && rig.Writes.Last()==b,
                "real laptop input switches back immediately");
            rig.C.TimerCap=20;
            rig.C.TimerEnd=500;
            var cap = rig.Tick(7000);
            expect(cap.Level==61 && cap.Cap==20 && rig.Desk.Percent==20,"cap follows calibration and offset");
            expect(rig.Tick(9000).SourceId==a && rig.Laptop.Percent==61,"cap change never elects receiver");
            rig.S.UtcTicks=501;
            expect(rig.Tick(10000).SourceId==a && rig.Desk.Percent==54,"restore uncapped level");
            rig.Desk.Percent=28;
            expect(rig.Tick(10100,scan:true).SourceId==b && rig.Laptop.Percent==24,"full scan honors changed receiver");
            rig.Panels.Remove(rig.Desk);
            expect(rig.Tick(11000,scan:true).SourceId==a,"lost source falls back to available linked screen");
            rig.Panels.Add(rig.Desk);
            rig.Desk.Percent=88;
            expect(rig.Tick(11100,scan:true).SourceId==a && rig.Desk.Percent==17,"hot-plug does not masquerade as user input");
            expect(!rig.ReadLog.Contains(d) && !rig.Writes.Contains(d),"unlinked screens are excluded from polling and writes");

            rig=new Rig();
            rig.Tick(0);
            rig.Desk.Percent=85;
            rig.Tick(3000);
            rig.Laptop.Percent=50;
            expect(rig.Tick(3100,true).SourceId==b && rig.Tick(4300).SourceId==a && rig.Desk.Percent==50,
                "verify fast manual return after the WMI echo interval");
            long completed=0;
            var slow=new Rig(clock:()=>completed);
            slow.Tick(0);
            slow.Desk.Percent=85;
            completed=5600;
            slow.Tick(3000);
            slow.Delayed=50;
            expect(slow.Tick(5700,true).SourceId==b && slow.Writes.Count==2,
                "a delayed WMI event after a slow write does not steal the source");
            rig.Desk.Percent=74;
            expect(rig.Tick(6000).SourceId==b,"select physical source before manual levels");
            rig.C.LastSource=Config.Adaptive;
            rig.C.Source="manual";
            rig.C.Manual=25;
            expect(rig.Tick(6400).SourceId==null && rig.Laptop.Percent==25,"manual has no device leader");
            rig.C.Source=Config.Adaptive;
            expect(rig.Tick(6500).SourceId==b,"restore previous leader after manual adjustment");

            rig=new Rig(true);
            rig.Tick(0);
            rig.Tick(3000);
            expect(!rig.ReadLog.Contains(b) && !rig.Writes.Contains(b),"do not probe a monitor awaiting wake confirmation");
            rig.C.Linked.Remove(a);
            var waking = rig.Tick(3500);
            expect(waking.Level==-1 && waking.SourceId==null && waking.ActiveSource(rig.C)==null,
                "a pending wake is not an available source in the UI");
            rig=new Rig { DelayedWrite=true };
            rig.C.SetOffset(b,-20);
            rig.Tick(0);
            rig.DelayedWrite=false;
            expect(rig.Tick(4000).SourceId==a && rig.Writes.SequenceEqual(new[]{b}) && rig.Desk.Percent==30,
                "late success after timeout is a fresh baseline, not an external change");

            rig=new Rig();
            rig.C.Linked.Add(d);
            rig.Tick(0);
            rig.Tick(3000);
            rig.Right.Percent=65;
            var right = rig.Tick(6000);
            expect(rig.ReadLog.SequenceEqual(new[]{b,d}) && right.SourceId==d && rig.Laptop.Percent==65 &&
                rig.Desk.Percent==65,"one external read per interval in round-robin order");
            rig.C.Linked.Remove(d);
            expect(rig.Tick(7000).SourceId==a,"unlink current source");
            rig.C.Linked.Clear();
            var empty = rig.Tick(8000);
            expect(empty.Level==-1 && empty.SourceId==null && empty.ActiveSource(rig.C)==null,"no eligible adaptive source");
            rig.C.Linked.Add(b);
            expect(rig.Tick(8500).SourceId==b,"external-only layout");
            rig.C.Source="manual";
            rig.C.Manual=33;
            rig.Tick(9000);
            int reads = rig.ReadLog.Count;
            expect(rig.Tick(16000,true).Level==33 && rig.Desk.Percent==33 && rig.ReadLog.Count==reads,
                "manual mode stops adaptive polling");

            rig=new Rig();
            rig.Tick(0);
            rig.Interrupt=true;
            rig.Desk.Percent=67;
            rig.Tick(3000);
            expect(rig.Stale && rig.Writes.Count==1 && rig.Laptop.Percent==50,"cancelled external read cannot propagate");
            rig.Stale=rig.Interrupt=false;
            expect(rig.Tick(6000).SourceId==b && rig.Laptop.Percent==67,"recover after stale read");
            rig.Timeout=true;
            var unavailable = rig.Tick(9000);
            expect(unavailable.SourceId==a && !unavailable.Panels.Single(p=>p.Id==b).Usable,
                "external timeout removes unavailable source");
            rig.Timeout=false;
            expect(rig.Tick(13000).Panels.Single(p=>p.Id==b).Usable && rig.Scans==2,"bounded recovery after failed read");

            foreach (var reason in new[]{"lid","suspend","conflict","lock","display","dimmed","pause","remote"}) {
                rig=new Rig();
                rig.Tick(0);
                switch(reason) {
                    case "lid": rig.S.Lid=0; break;
                    case "suspend": rig.S.Suspended=true; break;
                    case "conflict": rig.S.Conflict=true; break;
                    case "lock": rig.S.Locked=true; break;
                    case "display": rig.S.Display=0; break;
                    case "dimmed": rig.S.Display=2; break;
                    case "pause": rig.C.Enabled=false; break;
                    case "remote": rig.S.Local=false; break;
                }
                rig.Tick(4000,true);
                rig.Tick(100000,true);
                expect(rig.Scans==1 && rig.ReadLog.Count==0 && rig.Writes.Count==1,
                    "no polling, inventory or adaptive writes while "+reason);
            }
            rig = new Rig();
            rig.Desk.Error="Монитор выключен или в режиме ожидания";
            rig.Tick(0);
            rig.Tick(3000);
            expect(rig.ReadLog.Count==0 && rig.Writes.Count==0,"sleeping display is never an adaptive target");
            var v = new View { Panels=rig.Panels, Level=50, SourceId=a };
            expect(!v.Same(new View { Panels=rig.Panels, Level=50, SourceId=b }),
                "source changes surface even when levels match");
        }
    }
}
