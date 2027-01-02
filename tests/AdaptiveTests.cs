using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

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
            internal Controller Controller;
            internal object Record;
            internal bool ReadDenied, WriteDenied;
            internal Action AfterStore;
            internal int Loads, Stores;
            internal Rig(bool pending = false, Func<long> clock=null)
            {
                Panels = new List<Panel>{ Desk, Laptop, Right };
                C.Linked.UnionWith(new[]{Laptop.Id,Desk.Id});
                Restart(pending,clock);
            }
            internal void Restart(bool pending=false,Func<long> clock=null)
            {
                var journal=new BrightnessJournal(delegate {
                    ++Loads;
                    if (ReadDenied) throw new UnauthorizedAccessException();
                    return Record;
                },ids=>{
                    if (WriteDenied) throw new UnauthorizedAccessException();
                    ++Stores;
                    Record=ids.Length==0 ? null : (object)ids.Clone();
                    if (AfterStore!=null) AfterStore();
                });
                Controller = new Controller(this,pending ? new HashSet<string>{Desk.Id} : new HashSet<string>(),clock,journal);
            }
            internal View Tick(long time, bool changed=false, bool scan=false, BrightnessPreview trial=null)
            {
                return Controller.Step(C,S,time,scan,changed,()=>Stale,trial);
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

        static Rig SliderPair()
        {
            var rig=new Rig();
            rig.C.Source="manual";
            rig.C.Manual=57;
            rig.C.SetCalibration(rig.Desk.Id,new[]{0,15,33,62,100});
            rig.C.SetOffset(rig.Desk.Id,7);
            return rig;
        }

        static void LaptopKeyTests(Action<bool,string> expect)
        {
            foreach (bool pinned in new[]{false,true}) {
                var rig=SliderPair();
                var c=rig.C;
                string a=rig.Laptop.Id,b=rig.Desk.Id;
                if (pinned) c.LastSource=a;
                rig.Tick(0);
                expect(rig.Laptop.Percent==57 && rig.Desk.Percent==48,"slider uses calibration and offset");
                rig.Writes.Clear();
                expect(rig.Tick(50,true).LaptopInput==null && rig.Writes.Count==0,
                    "the app's own WMI event isn't keyboard input");
                rig.Laptop.Percent=61;
                var change=rig.Tick(160,true);
                expect(change.LaptopInput==c && change.SourceId==a && change.Level==61 &&
                    rig.Writes.SequenceEqual(new[]{b}) && rig.Desk.Percent==53 &&
                    rig.Scans==1 && rig.ReadLog.All(id=>id==a),"keys recalculate HDMI without a laptop SET");
                var edit=c.Copy();
                expect(!change.ResumeLaptop(c.Copy(),edit) && edit.Source=="manual",
                    "a new worker configuration supersedes a queued handoff");
                edit.Manual++;
                expect(!change.ResumeLaptop(c,edit),"slider changes win over a stale report");
                expect(change.ResumeLaptop(c,c) && c.Source==(pinned?a:"auto"),"restore the same source in the UI");
                rig.Tick(170);
                rig.Laptop.Percent=57;
                expect(rig.Tick(200,true).Level==57 && rig.Desk.Percent==48 && rig.Writes.Count==2,
                    "further keys keep syncing with the same correction");
                c.LastSource=c.Source; c.Source="manual"; c.Manual=55;
                rig.Tick(300,true);
                expect(rig.Laptop.Percent==55 && rig.Desk.Percent==46,"slider still works after keys");
                rig.Laptop.Percent=66;
                expect(rig.Tick(2400).LaptopInput==c && rig.Desk.Percent==59 && rig.Scans==1,
                    "missing WMI event falls back to a targeted laptop read");
            }
            var r=SliderPair();
            r.Quantize=true;
            r.Tick(0);
            expect(r.Laptop.Percent==60 && r.Tick(100,true).LaptopInput==null,"rounded WMI echo is ignored");
            r.Laptop.Percent=50;
            expect(r.Tick(300,true).LaptopInput==null && r.Controller.NextWait(300,2000)==900,
                "wait out a possible old echo");
            expect(r.Tick(1201).LaptopInput!=null && r.Laptop.Percent==50,"verify a quick return to the previous step");
            r=SliderPair();
            r.Tick(0);
            r.Tick(500,true);
            expect(r.Controller.NextWait(500,2000)==240,"verify early WMI events before the normal poll");
            r.Laptop.Percent=63;
            expect(r.Tick(740).Level==63 && r.Desk.Percent==55,"delayed hardware readback after a key");
            r=SliderPair();
            r.Tick(0);
            r.Laptop.Percent=73;
            expect(r.Tick(2300,false,true).Level==73 && r.Laptop.Percent==73,
                "refresh does not write the old manual level over physical input");
            r=SliderPair();
            r.Tick(0);
            r.C.Manual=80;
            r.Laptop.Percent=44;
            expect(r.Tick(3500,true).LaptopInput==null && r.Laptop.Percent==80,
                "an explicit slider command wins a concurrent notification");
            foreach (string reason in new[]{"pause","conflict","lock","unlink","individual","external","ambiguous","stale"}) {
                r=SliderPair(); r.Tick(0); r.ReadLog.Clear();
                switch(reason) {
                    case "pause": r.C.Enabled=false; break;
                    case "conflict": r.S.Conflict=true; break;
                    case "lock": r.S.Locked=true; break;
                    case "unlink": r.C.Linked.Remove(r.Laptop.Id); break;
                    case "individual": r.C.SetIndividualLevel(r.Desk.Id,38); break;
                    case "external": r.C.LastSource=r.Desk.Id; break;
                    case "ambiguous": r.Right.BuiltIn=true; break;
                    case "stale": r.Stale=true; break;
                }
                r.Laptop.Percent=39;
                expect(r.Tick(2100,true,reason=="ambiguous").LaptopInput==null && r.ReadLog.Count==0,
                    "no keyboard takeover during "+reason);
            }
        }

        static void PreviewRecovery(Action<bool,string> expect)
        {
            var r=new Rig();
            string a=r.Laptop.Id, b=r.Desk.Id;
            var trial=new BrightnessPreview { SourceId=a, TargetId=b, SourceLevel=50,
                TargetLevel=88, Cap=100, Until=Int64.MaxValue };
            r.C.SetOffset(b,5);
            r.Tick(0);
            expect(r.Tick(100,trial:trial).AppliedPreview==trial && r.Desk.Percent==88,
                "start an adaptive preview on the calibrated receiver");
            r.Tick(340,trial:trial);
            expect(r.Controller.NextWait(340,20000)==2000,
                "a preview on the only HDMI receiver keeps the two-second WMI fallback");
            r.Delayed=-1;
            var lost=r.Tick(2500,trial:trial);
            expect(lost.SourceId==null && lost.ActiveSource(r.C)==null && lost.AppliedPreview==null &&
                r.Desk.Percent==55 && r.Laptop.Percent==50,
                "WMI failure restores only the test receiver using the previous reference");
            r.Delayed=null;
            expect(r.Tick(2510).SourceId==a && r.Laptop.Percent==50 && r.Desk.Percent==55,
                "the restored receiver does not replace a temporarily unavailable laptop");
            r.Desk.Percent=65;
            expect(r.Tick(5600).SourceId==b && r.Laptop.Percent==65,
                "a genuine later OSD change can elect the restored receiver");

            r=new Rig();
            r.C.Linked.Add(r.Right.Id);
            r.Tick(0);
            r.Tick(100,trial:trial);
            r.Controller.TopologyChanged(110);
            r.Laptop.Error="temporarily unavailable";
            r.Writes.Clear();
            var cancelled=r.Tick(120,scan:true);
            expect(cancelled.SourceId==r.Right.Id && r.Right.Percent==50 && r.Desk.Percent==50 &&
                r.Writes.SequenceEqual(new[]{b}),"a cancelled trial cannot spread to the third screen on hotplug");
            r.Laptop.Error=null;
            r.Tick(5200,scan:true);
            expect(r.Laptop.Percent==50 && r.Right.Percent==50 && r.Desk.Percent==50,
                "no preview level survives reconnect");

            r=new Rig();
            r.Tick(0);
            r.Tick(100,trial:trial);
            r.S.Suspended=true;
            r.Writes.Clear();
            r.Tick(200);
            expect(r.Writes.Count==0,"cancel during suspend defers hardware access");
            r.S.Suspended=false;
            r.Laptop.Error="unavailable";
            r.Desk.Error="unavailable";
            r.Tick(300,scan:true);
            r.Desk.Error=null;
            r.DelayedWrite=true;
            var failed=r.Tick(400,scan:true);
            expect(failed.SourceId==null && !failed.Panels.Single(p=>p.Id==b).Usable &&
                r.Writes.SequenceEqual(new[]{b}),"partial reconnect tries only rollback, without electing the trial");
            r.Desk.Percent=88; // Neither the SET nor its readback reached the screen.
            r.DelayedWrite=false;
            expect(r.Tick(4500).SourceId==null && r.Desk.Percent==50 && r.Writes.Count==2,
                "a failed rollback remains excluded until a successful retry");
        }

        static void ReadOnlyPreviewSource(Action<bool,string> expect)
        {
            foreach (string scenario in new[]{"read","write","timeout","backoff"}) {
                var r=new Rig();
                string a=r.Laptop.Id,b=r.Desk.Id,c=r.Right.Id;
                r.C.Linked.Add(c);
                r.C.StoreWorkspace(null,Workspace.Create("External",b,50,true,new[]{b,c},new[]{c}));
                r.Right.Percent=50;
                r.DelayedWrite=scenario=="backoff";
                r.Tick(0);
                if (scenario=="backoff") {
                    // Resume discovery while the initial sync SET is on backoff.
                    r.S.Suspended=true;
                    r.Tick(20);
                    r.S.Suspended=r.DelayedWrite=false;
                    r.Tick(40);
                }
                r.Writes.Clear();
                bool wrote=scenario=="write" || scenario=="timeout";
                if (scenario!="read") {
                    r.DelayedWrite=scenario=="timeout";
                    r.Tick(50,trial:new BrightnessPreview { SourceId=a,TargetId=b,SourceLevel=50,
                        TargetLevel=88,Cap=100,Until=Int64.MaxValue });
                    r.DelayedWrite=false;
                    expect(wrote ? r.Desk.Percent==88 && r.Writes.SequenceEqual(new[]{b}) :
                        r.Desk.Percent==50 && r.Writes.Count==0,"first trial SET: "+scenario);
                    r.Writes.Clear();
                }
                // A fresh request at the existing level needs a read and can
                // still be verified for Save, without another hardware SET.
                var read=new BrightnessPreview { SourceId=a,TargetId=b,SourceLevel=50,
                    TargetLevel=r.Desk.Percent,Cap=100,Until=Int64.MaxValue };
                var verify=read.Verification();
                expect(r.Tick(100,trial:read,scan:scenario=="timeout").AppliedPreview==read &&
                    r.Tick(150,trial:verify).AppliedPreview==verify &&
                    r.ReadLog.Count(id=>id==b)==(scenario=="timeout" ? 1 : 2) &&
                    r.Writes.Count==0,"read and verify the current level: "+scenario);
                r.Panels.Remove(r.Laptop);
                r.Right.Percent=25;
                expect(r.C.SwitchWorkspace(r.Tick(200,scan:true).Panels) && r.C.Source==b,
                    "promote the receiver on workspace change");
                var next=r.Tick(300,scan:true);
                if (wrote)
                    expect(next.SourceHeld && next.ActiveSource(r.C)==null && r.Right.Percent==25 &&
                        r.Writes.Count==0,"a later read cannot release a real preview write");
                else
                    expect(!next.SourceHeld && next.ActiveSource(r.C)==b && next.Level==50 &&
                        r.Right.Percent==50 && r.Writes.SequenceEqual(new[]{c}),
                        "a read-only preview must not block the new workspace source");
            }
        }

        static void PreviewSourceChange(Action<bool,string> expect)
        {
            foreach (bool rounded in new[]{false,true}) {
                var r=new Rig { Quantize=rounded };
                var a=r.Laptop.Id;
                var b=r.Desk.Id;
                var c=r.Right.Id;
                r.C.Linked.Add(c);
                r.C.StoreWorkspace(null,Workspace.Create("External",b,50,true,new[]{b,c},new[]{c}));
                r.Tick(0);
                var trial=new BrightnessPreview { SourceId=a, TargetId=b, SourceLevel=50,
                    TargetLevel=88, Cap=100, Until=Int64.MaxValue };
                r.Tick(100,trial:trial);
                expect(r.Desk.Percent==(rounded ? 90 : 88),"trial reached the external receiver");
                r.Panels.Remove(r.Laptop);
                var external=r.Tick(200,scan:true);
                expect(r.C.SwitchWorkspace(external.Panels) && r.C.Source==b,
                    "disconnect the laptop and select the new physical source");
                r.Writes.Clear();
                var waiting=r.Tick(300,scan:true);
                expect(waiting.Level<0 && waiting.ActiveSource(r.C)==null && r.Right.Percent==50 &&
                    r.Writes.Count==0,"never copy a trial to a new desk or overwrite its source");
                r.Desk.Percent=60;
                var changed=r.Tick(4500,scan:true);
                expect(changed.SourceId==b && changed.Level==60 && r.Right.Percent==60 &&
                    r.Writes.SequenceEqual(new[]{c}),"resume after a real source change on the new desk");
            }

            var pair=new Rig();
            pair.C.Source=pair.Desk.Id;
            pair.Desk.Percent=50;
            pair.Tick(0);
            pair.Tick(10,trial:new BrightnessPreview { SourceId=pair.Desk.Id, TargetId=pair.Laptop.Id,
                SourceLevel=50,TargetLevel=81,Cap=100,Until=Int64.MaxValue });
            expect(pair.Laptop.Percent==81,"trial applied to internal receiver");
            pair.C.Source="auto";
            var held=pair.Tick(100,scan:true);
            expect(held.Level<0 && held.ActiveSource(pair.C)==null && pair.Desk.Percent==50 &&
                pair.Laptop.Percent==81,"automatic mode cannot promote the laptop trial");
            pair.Laptop.Percent=74;
            expect(pair.Tick(300,changed:true).SourceId==pair.Laptop.Id && pair.Desk.Percent==74,
                "a new laptop key reading releases the automatic source");
        }

        static void ImportDuringRecovery(Action<bool,string> expect)
        {
            var r=new Rig();
            r.Tick(0);
            r.Tick(10,trial:TestPoint(r,88));
            r.Panels.Remove(r.Laptop);
            r.C.Source=r.Right.Id;
            r.C.Linked.Clear();
            r.Right.Percent=45;
            r.Restart();
            r.Writes.Clear();
            var last=r.Tick(20);
            expect(r.Record!=null && !last.SourceHeld && last.Level==45 && last.Panels[0].Percent==88,
                "a valid source and an unlinked interrupted receiver can share one view");

            // Rebuild renders the old inventory before committing the imported
            // profile. Let the real first-desktop path learn both external panels.
            var next=ProfileFile.Decode(ProfileFile.Encode(new Config()),r.C);
            expect(next.Known.Count==0 && next.Learn(last.Panels) && next.Linked.Count==2,
                "imported default profile discovers both displays");
            last.StartDesktop(next,true);
            Config stored=null;
            ProfileFile.Commit(null,next,(c,publish)=>{ stored=c.Copy(); publish(); },delegate {});
            var fresh=r.Controller.Step(stored,r.S,30,true,false,()=>false);
            expect(stored.Source=="auto" && stored.Manual!=88 && r.Writes.Count==0 &&
                r.Right.Percent==45 && r.Record!=null,
                "import cannot persist or broadcast an unlinked receiver's interrupted trial");
            expect(!fresh.StartDesktop(stored,true) && stored.Source=="auto",
                "delayed desktop discovery also waits for a trustworthy source");
            var pinned=new Config { Source=r.Desk.Id };
            expect(last.ActiveSource(pinned)==null && last.ActiveSource(r.C)==r.Right.Id,
                "the old inventory cannot promote the draft when the imported source changes");

            r.Panels.Reverse();
            var cleanFirst=r.Tick(40,scan:true);
            var desk=new Config();
            expect(desk.Learn(cleanFirst.Panels) && cleanFirst.StartDesktop(desk,true) && desk.Manual==45,
                "an interrupted second panel does not block the first clean desktop level");
            r.C.Linked.Add(r.Desk.Id);
            var restored=r.Tick(50,scan:true);
            expect(r.Record==null && restored.ActiveSource(pinned)==r.Desk.Id && last.ActiveSource(pinned)==null,
                "only a new inventory may adopt the reconciled receiver");
            var delayed=new Config();
            delayed.SyncCandidates.Add(r.Desk.Id);
            expect(restored.StartDesktop(delayed,true) && delayed.Source=="manual" && delayed.Manual==45 &&
                delayed.Linked.Contains(r.Desk.Id) && delayed.SyncCandidates.Count==0,
                "normal desktop discovery still links a late DDC receiver");
        }

        static void InterruptedIndividual(Action<bool,string> expect)
        {
            foreach (bool explicitTarget in new[]{false,true}) {
                var r=new Rig();
                string b=r.Desk.Id,c=r.Right.Id;
                r.C.Linked.Add(c);
                r.Tick(0);
                r.Tick(50,trial:TestPoint(r,88));
                r.C.Source=b;
                r.Panels.Remove(r.Laptop);
                r.Restart();
                var view=r.Tick(0);
                expect(view.SourceHeld && view.Level<0 && r.Record!=null,"pinned source is still a draft");
                // TrayPanel freezes all live receivers when no source is available.
                r.C.BeforeIndividual=b;
                r.C.Source="manual";
                foreach(var p in view.Panels) r.C.SetIndividualLevel(p.Id,p.Percent,hold:true);
                r.C.SetIndividualLevel(c,39);
                if (explicitTarget) r.C.SetIndividualLevel(b,88);
                r.Tick(100,changed:true);
                expect((r.Record==null)==explicitTarget && r.Right.Percent==39,
                    "only the explicitly adjusted display may release its interrupted trial");
                r.C.ClearIndividual();
                r.C.Source=b;
                r.Restart();
                expect(r.Tick(0).SourceHeld!=explicitTarget && r.Right.Percent==(explicitTarget ? 88 : 39),
                    "a restart after moving another slider cannot promote an implicit hold");
            }
        }

        static void RetryAfterTopologyChange(Action<bool,string> expect)
        {
            var r=new Rig();
            r.Tick(0);
            r.Tick(50,trial:TestPoint(r,88));
            r.WriteDenied=true;
            r.Tick(100);
            expect(r.Desk.Percent==50 && r.Record!=null,"restore succeeds before cleanup fails");
            r.Writes.Clear();
            r.WriteDenied=false;
            r.AfterStore=delegate { r.Stale=true; };
            r.C.Source="manual";
            r.C.Manual=35;
            r.C.FadeMs=0;
            r.Tick(150,changed:true);
            expect(r.Stale && r.Record==null && r.Writes.Count==0,
                "a topology change during marker cleanup cancels the next normal SET");
            r.Stale=false;
            r.Tick(200,scan:true);
            expect(r.Desk.Percent==35,"resume the new manual target on a fresh inventory");
        }

        static void RestartDuringPreview(Action<bool,string> expect)
        {
            var r=new Rig();
            string a=r.Laptop.Id,b=r.Desk.Id,c=r.Right.Id;
            r.C.Linked.Add(c);
            r.C.StoreWorkspace(null,Workspace.Create("External",b,50,true,new[]{b,c},new[]{c}));
            r.Tick(0);
            r.Tick(100,trial:new BrightnessPreview { SourceId=a,TargetId=b,SourceLevel=50,
                TargetLevel=88,Cap=100,Until=Int64.MaxValue });
            r.Panels.Remove(r.Laptop);
            expect(r.C.SwitchWorkspace(r.Tick(200,scan:true).Panels) && r.Tick(300).SourceHeld,
                "the trial receiver becomes the pinned source");
            r.Writes.Clear();
            r.Restart();
            var first=r.Tick(0);
            expect(first.SourceHeld && first.Level<0 && first.ActiveSource(r.C)==null &&
                r.Desk.Percent==88 && r.Right.Percent==50 && r.Writes.Count==0,
                "restarting must not broadcast a trial left on the new source");
            r.Controller.Stop(true);
            r.Restart();
            expect(r.Tick(0).SourceHeld && r.Record!=null && r.Writes.Count==0,
                "quitting cannot discard an unresolved source marker");
            r.Desk.Percent=68;
            expect(r.Tick(4000).SourceId==b && r.Right.Percent==68 && r.Record==null,
                "an observed physical source change clears the restart guard");
            r.Restart();
            expect(!r.Tick(0).SourceHeld,"normal source use survives another restart");
        }

        static BrightnessPreview TestPoint(Rig r,int level)
        {
            return new BrightnessPreview { SourceId=r.Laptop.Id,TargetId=r.Desk.Id,SourceLevel=50,
                TargetLevel=level,Cap=100,Until=Int64.MaxValue };
        }

        static void JournalFailures(Action<bool,string> expect)
        {
            foreach (string failure in new[]{"denied","dropped","expired","stale"}) {
                var r=new Rig();
                r.Tick(0);
                r.Writes.Clear();
                var trial=TestPoint(r,88);
                r.WriteDenied=failure=="denied";
                r.AfterStore=delegate {
                    if (failure=="expired") trial.Until=0;
                    if (failure=="stale") r.Stale=true;
                    if (failure=="dropped") r.Record=null;
                };
                var view=r.Tick(50,trial:trial);
                expect(view.AppliedPreview==null && r.Desk.Percent==50 && r.Writes.Count==0 && r.Record==null,
                    "a trial cannot cross an unsuccessful or outdated journal write: "+failure);
                if (failure=="denied" || failure=="dropped")
                    expect(view.RefusedPreview==trial && view.JournalUnavailable,"tell the editor why the preview was refused");
            }
            foreach (bool denied in new[]{false,true}) {
                var r=new Rig();
                r.Tick(0);
                r.Tick(50,trial:TestPoint(r,88));
                var good=(string[])r.Record;
                var bad=(string[])good.Clone();
                bad[1]=r.Right.Id; // Still a syntactically valid ID.
                r.Record=denied ? good : bad;
                r.ReadDenied=denied;
                r.Restart();
                r.Writes.Clear();
                r.C.Source=r.Desk.Id;
                var view=r.Tick(0);
                expect(view.JournalUnavailable && view.SourceHeld && view.Level<0 &&
                    r.Writes.Count==0,"untrusted markers cannot seed brightness sync");
                r.C.Source="manual";
                r.C.Manual=35;
                r.Tick(250);
                expect(r.Writes.Count==0,"an existing manual mode is not a fresh user decision");
                r.Controller.Step(r.C,r.S,300,false,false,()=>false,null,true);
                expect(r.Desk.Percent==35 && r.Laptop.Percent==35 && r.Stores==1,
                    "a deliberate shared level is usable without erasing the failed journal");
                r.ReadDenied=false;
                r.Record=good;
                expect(!r.Tick(500,scan:true).JournalUnavailable && r.Record==null,
                    "retry journal access and clear only the reconciled receiver");
            }
        }

        static void JournalSessionChange(Action<bool,string> expect)
        {
            // Restart creates a separate controller over the same fake displays
            // and journal, as in two sessions sharing the user's Windows profile.
            foreach (bool startedLocal in new[]{true,false}) {
                var r=new Rig();
                if (startedLocal) r.Tick(0);
                r.S.Local=false;
                r.Tick(10);
                var waiting=r.Controller;
                r.Restart();
                r.S.Local=true;
                r.Tick(20);
                r.Tick(30,trial:TestPoint(r,88));
                r.Writes.Clear();
                r.Controller=waiting;
                r.C.Source=r.Desk.Id;
                var returned=r.Tick(40);
                expect(returned.SourceHeld && returned.Level<0 && r.Writes.Count==0 && r.Record!=null,
                    "a returning session must not distribute a preview left by another session");
                r.C.Source=r.Laptop.Id;
                r.C.Linked.Remove(r.Desk.Id);
                r.C.Linked.Add(r.Right.Id);
                var next=TestPoint(r,78);
                next.TargetId=r.Right.Id;
                expect(r.Tick(50,trial:next).AppliedPreview==next && ((string[])r.Record).Skip(1)
                    .OrderBy(id=>id).SequenceEqual(new[]{r.Desk.Id,r.Right.Id}),
                    "a new preview preserves the other session's disconnected receiver");
            }

            foreach (bool local in new[]{true,false}) {
                var r=new Rig();
                r.Tick(0);
                r.Tick(10,trial:TestPoint(r,88));
                r.S.Suspended=true;
                r.S.Local=local;
                r.Tick(20);
                r.Panels.Remove(r.Laptop);
                r.Writes.Clear();
                r.S.Suspended=false;
                r.S.Local=true;
                r.ReadDenied=!local;
                if (!local) expect(r.Tick(30).JournalUnavailable && r.Writes.Count==0 && r.Record!=null,
                    "a failed session reload cannot use the previous source for a blind restore");
                r.ReadDenied=false;
                r.Tick(40);
                expect(r.Desk.Percent==50 && r.Writes.SequenceEqual(new[]{r.Desk.Id}) && r.Record==null,
                    "resume keeps the local reference for the same interrupted trial");
            }

            var shared=new Rig();
            shared.Tick(0);
            var trial=TestPoint(shared,88);
            shared.Tick(10,trial:trial);
            var check=trial.Verification();
            expect(shared.Tick(20,trial:check).AppliedPreview==check,"verify before losing the console");
            var previous=shared.Controller;
            shared.Restart();
            shared.Tick(30);
            shared.C.Linked.Add(shared.Right.Id);
            var fresh=TestPoint(shared,78);
            fresh.TargetId=shared.Right.Id;
            expect(shared.Tick(40,trial:fresh).AppliedPreview==fresh,"a new session owns another preview");
            var record=shared.Record;
            previous.Saved(check);
            expect(shared.Record==record && ((string[])record).Skip(1).SequenceEqual(new[]{shared.Right.Id}),
                "a queued save acknowledgement cannot overwrite a newer session's journal");

            var same=new Rig();
            same.Tick(0);
            var original=TestPoint(same,88);
            same.Tick(10,trial:original);
            var late=original.Verification();
            expect(same.Tick(20,trial:late).AppliedPreview==late,"verify a receiver before switching sessions");
            var detached=same.Controller;
            same.S.Local=false;
            same.Tick(30);
            same.Restart();
            same.S.Local=true;
            same.Tick(40);
            same.Tick(50,trial:TestPoint(same,72));
            same.Panels.Remove(same.Laptop);
            same.Controller=detached;
            same.Writes.Clear();
            same.Controller.Saved(late);
            expect(same.Tick(60).SourceHeld && same.Desk.Percent==72 && same.Writes.Count==0 && same.Record!=null,
                "a changed trial on the same receiver cannot use the previous session's reference");
            same.C.Source=same.Desk.Id;
            expect(same.Tick(70).SourceHeld,"a session change is not physical input from a pinned source");
            same.S.Local=false;
            same.Tick(80);
            same.Record=null;
            same.S.Local=true;
            expect(!same.Tick(90).SourceHeld && same.Record==null,"do not revive a marker cleared while detached");
        }

        static void ConcurrentJournals(Action<bool,string> expect)
        {
            // Both controllers cached an empty record. Pause B after its check
            // but before storage while the other session tries to record C.
            var first=new Rig();
            var second=new Rig();
            second.C.Linked.Remove(second.Desk.Id);
            second.C.Linked.Add(second.Right.Id);
            object record=null;
            string scope=Guid.NewGuid().ToString("N");
            using (var storing=new ManualResetEventSlim())
            using (var resume=new ManualResetEventSlim()) {
                Func<object> read=()=>Volatile.Read(ref record);
                Action<string[]> save=ids=>Volatile.Write(ref record,ids.Length==0 ? null : ids.Clone());
                first.Controller=new Controller(first,new HashSet<string>(),journal:new BrightnessJournal(read,ids=>{
                    storing.Set();
                    if (!resume.Wait(5000)) throw new TimeoutException();
                    save(ids);
                },scope));
                second.Controller=new Controller(second,new HashSet<string>(),journal:new BrightnessJournal(read,save,scope));
                first.Tick(0);
                second.Tick(0);
                first.Writes.Clear();
                second.Writes.Clear();
                var b=TestPoint(first,88);
                var c=TestPoint(second,72);
                c.TargetId=second.Right.Id;
                var writer=Task.Run(()=>first.Tick(10,trial:b));
                View other;
                try {
                    if (!storing.Wait(5000)) throw new TimeoutException();
                    other=second.Tick(10,trial:c);
                } finally { resume.Set(); }
                expect(writer.Wait(5000) && writer.Result.AppliedPreview==b && first.Desk.Percent==88,
                    "the original writer completes after the competing request");
                expect(other.AppliedPreview==null && other.JournalUnavailable && other.RefusedPreview==c &&
                    second.Writes.Count==0 && ((string[])record).Skip(1).SequenceEqual(new[]{first.Desk.Id}),
                    "a racing preview must not leave a changed receiver without a marker");
                expect(second.Tick(20,trial:c).AppliedPreview==c &&
                    ((string[])record).Skip(1).SequenceEqual(new[]{first.Desk.Id,second.Right.Id}),
                    "the next request reloads and preserves both receivers");
                second.Tick(30);
                expect(second.Right.Percent==50 && ((string[])record).Skip(1).SequenceEqual(new[]{first.Desk.Id}),
                    "restoring C leaves the other session's B unresolved");
            }
        }

        static string LegacyChecksum(params string[] ids)
        {
            using (var hash=System.Security.Cryptography.SHA256.Create())
                return Convert.ToBase64String(hash.ComputeHash(System.Text.Encoding.ASCII.GetBytes(String.Join("|",ids))));
        }

        static void JournalCompatibility(Action<bool,string> expect)
        {
            var r=new Rig();
            string b=r.Desk.Id,c=r.Right.Id;
            r.Record=new[]{LegacyChecksum(b),b};
            r.Desk.Percent=88;
            r.C.Source=b;
            expect(r.Tick(0).SourceHeld && r.Writes.Count==0,"honour RC5 markers before electing a source");
            r.C.Source=r.Laptop.Id;
            r.C.Linked.Remove(b);
            r.C.Linked.Add(c);
            var trial=TestPoint(r,72);
            trial.TargetId=c;
            r.Tick(10,trial:trial);
            var record=(string[])r.Record;
            expect(record.Skip(1).SequenceEqual(new[]{b,c}) && record[0].StartsWith("2|",StringComparison.Ordinal)
                && record[0]!=LegacyChecksum(b,c),"RC5 cannot mistake a new pending record for a legacy checksum");
            var bad=(string[])record.Clone();
            bad[0]="2|"+Guid.NewGuid().ToString("N")+bad[0].Substring(34);
            var corrupt=new Rig { Record=bad };
            expect(corrupt.Tick(0).JournalUnavailable && corrupt.Writes.Count==0,
                "changing only the journal generation invalidates the record");
            int reads=r.Loads;
            for (int i=1;i<=12;i++) r.Tick(10+100*i,trial:trial);
            expect(r.Loads==reads && r.Stores==1,"ordinary preview polling does not access the recovery store");
            r.C.Linked.Add(b);
            r.Restart();
            r.Tick(0);
            expect(r.Record==null && r.Desk.Percent==50 && r.Right.Percent==50,
                "the original reference can reconcile both generations after a restart");
            reads=r.Loads;
            for (int i=1;i<=12;i++) r.Tick(1000*i);
            expect(r.Loads==reads,"normal polling leaves an empty journal alone");
        }

        static void AbandonedJournal(Action<bool,string> expect)
        {
            int reads=0;
            var journal=new BrightnessJournal(()=>{reads++;return null;},ids=>{throw new InvalidOperationException();});
            using (var mutex=journal.OpenMutex()) {
                bool owned=false;
                var thread=new Thread(()=>{owned=mutex.WaitOne(1000);}) { IsBackground=true };
                thread.Start();
                expect(thread.Join(5000) && owned,"simulate the loss of a journal writer");
                var r=new Rig();
                r.Controller=new Controller(r,new HashSet<string>(),journal:journal);
                expect(r.Tick(0).JournalUnavailable && reads==0 && r.Writes.Count==0,
                    "do not trust storage during an abandoned acquisition");
                expect(!r.Tick(10).JournalUnavailable && reads==1 && r.Desk.Percent==50,
                    "release the abandoned mutex and retry from a verified journal");
            }
        }

        static void ReplacedJournal(Action<bool,string> expect)
        {
            var moved=new Rig();
            moved.Tick(0);
            moved.Tick(10,trial:TestPoint(moved,88));
            var editor=moved.Controller;
            moved.Restart();
            moved.Tick(20);
            moved.Writes.Clear();
            moved.Controller=editor;
            var update=TestPoint(moved,72);
            var refused=moved.Tick(30,trial:update);
            expect(refused.RefusedPreview==update && refused.JournalUnavailable && moved.Writes.Count==0 &&
                moved.Desk.Percent==50 && moved.Record==null,
                "a later slider SET cannot reuse a marker already cleared by another controller");

            var r=new Rig();
            r.Tick(0);
            var b=TestPoint(r,88);
            r.Tick(10,trial:b);
            var check=b.Verification();
            expect(r.Tick(20,trial:check).AppliedPreview==check,"a delayed acknowledgement has a verified point");
            var previous=r.Controller;
            r.Restart();
            r.Tick(30);
            expect(r.Record==null && r.Desk.Percent==50,"the next session reconciles B");
            r.Tick(40,trial:TestPoint(r,72));
            var replacement=r.Record;
            previous.Saved(check);
            expect(replacement!=null && r.Record==replacement && r.Desk.Percent==72,
                "a late save cannot clear a new journal containing the same receiver ID");
        }

        static void JournalCompletion(Action<bool,string> expect)
        {
            var rounded=new Rig { Quantize=true };
            rounded.C.SetOffset(rounded.Desk.Id,3);
            rounded.Tick(0);
            rounded.Tick(50,trial:TestPoint(rounded,88));
            rounded.WriteDenied=true;
            rounded.Writes.Clear();
            expect(rounded.Tick(100).JournalUnavailable && rounded.Desk.Percent==50 && rounded.Record!=null,
                "keep the marker when cleanup failed after a rounded restore");
            rounded.Tick(200);
            rounded.WriteDenied=false;
            expect(!rounded.Tick(300).JournalUnavailable && rounded.Record==null && rounded.Writes.Count==1,
                "failed marker cleanup retries storage without another rounded SET");

            var missing=new Rig();
            missing.Tick(0);
            missing.Tick(20,trial:TestPoint(missing,88));
            missing.Panels.Remove(missing.Laptop);
            missing.Restart();
            missing.Writes.Clear();
            var unavailable=missing.Tick(0);
            expect(unavailable.SourceHeld && unavailable.Level<0 && missing.Writes.Count==0 && missing.Record!=null,
                "a lone interrupted adaptive display is neither a source nor a blind restore target");
            missing.Panels.Add(missing.Laptop);
            expect(missing.Tick(4000,scan:true).SourceId==missing.Laptop.Id &&
                missing.Desk.Percent==50 && missing.Record==null,"reconcile only after a valid source returns");

            foreach (string end in new[]{"save","revert","timeout","expired","no-op","move"}) {
                var r=new Rig();
                r.Tick(0);
                r.Writes.Clear();
                var trial=TestPoint(r,end=="no-op" ? 50 : 88);
                r.DelayedWrite=end=="timeout";
                r.Tick(50,trial:trial);
                r.DelayedWrite=false;
                if (end=="no-op") {
                    expect(r.Record==null && r.Stores==0 && r.Writes.Count==0,"read-only trials need no marker");
                    continue;
                }
                var record=(string[])r.Record;
                expect(record.Length==2 && record[1]==r.Desk.Id && r.Desk.Percent==88,
                    "record only the receiver ID before SET, including a lost reply");
                if (end=="save") {
                    var check=trial.Verification();
                    expect(r.Tick(60,trial:check).AppliedPreview==check,"read back before accepting a point");
                    var points=Enumerable.Repeat(-1,101).ToArray();
                    points[50]=88;
                    expect(r.C.SetMeasured(r.Desk.Id,r.Laptop.Id,new[]{0,25,50,75,100},points),"save the verified point");
                    r.Controller.Saved(check);
                    expect(r.Record==null,"save immediately followed by quit expires the marker");
                } else if (end=="timeout") {
                    r.Restart();
                    r.Tick(0);
                } else if (end=="expired") {
                    trial.Until=0;
                    r.Tick(70,trial:trial);
                } else {
                    if (end=="move") {
                        r.Tick(60,trial:TestPoint(r,84));
                        r.Controller.Saved(trial.Verification());
                        expect(r.Stores==1 && r.Record!=null,"an old save cannot dismiss a newer slider position");
                    }
                    r.Tick(100);
                }
                r.Restart();
                var normal=r.Tick(0);
                expect(r.Record==null && !normal.SourceHeld && normal.SourceId==r.Laptop.Id &&
                    r.Desk.Percent==(end=="save" ? 88 : 50),"completed trial does not block a restart: "+end);
            }
        }

        internal static void Run(Action<bool,string> expect)
        {
            RestartDuringPreview(expect);
            ImportDuringRecovery(expect);
            InterruptedIndividual(expect);
            RetryAfterTopologyChange(expect);
            JournalFailures(expect);
            JournalSessionChange(expect);
            ReplacedJournal(expect);
            ConcurrentJournals(expect);
            JournalCompatibility(expect);
            AbandonedJournal(expect);
            JournalCompletion(expect);
            ReadOnlyPreviewSource(expect);
            PreviewSourceChange(expect);
            PreviewRecovery(expect);
            LaptopKeyTests(expect);
            var rig = new Rig { Quantize=true };
            string a=rig.Laptop.Id, b=rig.Desk.Id, d=rig.Right.Id;
            rig.C.SetCalibration(b,new[]{0,15,40,65,95});
            rig.C.SetOffset(b,3);
            var initial = rig.Tick(0);
            expect(initial.SourceId==a && initial.Level==50 && rig.Desk.Percent==40 &&
                rig.Writes.SequenceEqual(new[]{b}) && rig.ReadLog.Count==0,"adaptive starts with built-in and maps output");
            rig.Tick(2999);
            expect(rig.ReadLog.SequenceEqual(new[]{a}),"only the laptop fallback before the external interval");
            expect(rig.Tick(3000).SourceId==a && rig.ReadLog.SequenceEqual(new[]{a,b}) && rig.Writes.Count==1,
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
            rig.Controller.TopologyChanged(100);
            rig.Desk.Percent=100;
            expect(rig.Tick(100,scan:true).SourceId==a && rig.Laptop.Percent==50 && rig.Desk.Percent==50 &&
                rig.Writes.SequenceEqual(new[]{b,b}),"an HDMI reset on reconnect is not a physical adjustment");
            rig.Desk.Percent=60;
            expect(rig.Tick(300,scan:true).SourceId==b && rig.Laptop.Percent==60,
                "a normal refresh still recognizes a subsequent physical adjustment");

            foreach (bool scanned in new[]{false,true}) {
                rig=new Rig();
                rig.Tick(0);
                rig.Desk.Percent=74;
                rig.Tick(3000);
                rig.ReadLog.Clear();
                expect(rig.Tick(4300,true,scanned).SourceId==b && rig.Controller.NextWait(4300,1000)==240,
                    "an early WMI event schedules a short recheck even during inventory");
                rig.Laptop.Percent=62;
                expect(rig.Tick(4539).SourceId==b && rig.Tick(4540).SourceId==a && rig.Desk.Percent==62 &&
                    rig.ReadLog.Count==(scanned?1:2) && rig.ReadLog.All(id=>id==a),
                    "adaptive source follows a delayed key without another external read");
            }
            rig=new Rig();
            rig.Tick(0);
            rig.Laptop.Percent=67;
            expect(rig.Tick(1999).Level==50 && rig.ReadLog.Count==0 &&
                rig.Tick(2000).Level==67 && rig.Desk.Percent==67 && rig.ReadLog.SequenceEqual(new[]{a}),
                "adaptive laptop keys still work promptly without a WMI event");
            rig.S.Supply=0;
            rig.Tick(33000);
            expect(rig.Controller.NextWait(33000,5000)==4000,"stable adaptive battery fallback backs off");
            rig.S.Supply=1;
            rig.Tick(33100);
            expect(rig.Controller.NextWait(33100,5000)==2000,"adaptive keys recover mains cadence");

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
            expect(rig.ReadLog.SequenceEqual(new[]{a,b,a,d}) && right.SourceId==d && rig.Laptop.Percent==65 &&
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
