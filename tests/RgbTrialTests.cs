using System;
using System.IO;
using System.Linq;
using Phase = LumaPair.RgbTrial.Phase;

namespace LumaPair
{
    internal static partial class Tests
    {
        // Manual completions let a timer, dialog close or a second callback
        // land between any two steps. No registry, hardware or real clock.
        sealed class TrialDesk
        {
            internal static readonly RgbLevels Start=new RgbLevels(50,50,45,100,100,100,5);
            internal static readonly RgbLevels Warm=new RgbLevels(50,48,38,100,100,100,5);
            internal static readonly RgbLevels Cool=new RgbLevels(44,48,45,100,100,100,5);
            internal static readonly string Id=new string('A',64);
            internal readonly RgbTrial Trial;
            internal MonitorCommand Last;
            internal Action<MonitorReply> Complete;
            internal Func<bool> Cancelled;
            internal int Requests, Writes, Stores, Notifications;
            internal long Now;
            internal string Record;
            internal bool FailRead, FailSave;
            internal Action AfterStore;

            internal TrialDesk(string record=null,Func<bool> currentLayout=null)
            {
                Record=record;
                Trial=new RgbTrial(Id,()=>Now,key=>{
                    if (FailRead) throw new IOException();
                    Expect(key==RgbHistory.Key(Id,Start),"read RGB history of the selected monitor");
                    return Record;
                },(key,value)=>{
                    if (FailSave) throw new IOException();
                    Expect(key==RgbHistory.Key(Id,Start),"store RGB history of the selected monitor");
                    ++Stores;
                    Record=value;
                    if (AfterStore!=null) AfterStore();
                },(command,cancel,done)=>{
                    Expect(command!=null && Complete==null && !cancel(),"at most one active RGB operation");
                    if (command!=MonitorCommand.ReadRgb) {
                        Expect(command.TargetRgb!=null && Stored.Previous!=null,"persist a recovery point before any SET");
                        ++Writes;
                    }
                    Last=command; Complete=done; Cancelled=cancel;
                    ++Requests;
                },()=>++Notifications,currentLayout:currentLayout);
            }

            internal RgbHistory Stored { get { return RgbHistory.Decode(Record,Start); } }

            internal void Finish(MonitorReply reply)
            {
                var callback=Complete;
                Complete=null;
                callback(reply);
            }

            internal void Ack(RgbLevels actual)
            {
                Finish(new MonitorReply { Rgb=actual, Confirmed=Last!=MonitorCommand.ReadRgb });
            }

            internal void Open(RgbLevels actual=null)
            {
                Trial.Read();
                Expect(Last==MonitorCommand.ReadRgb && Trial.State==Phase.Reading,"open requests a read only");
                Ack(actual ?? Start);
            }

            internal void Begin()
            {
                Open();
                Trial.Edit(Warm);
                Trial.Preview();
                Expect(Trial.State==Phase.Applying && !Last.RestoringRgb && Last.ExpectedRgb.Same(Start) &&
                    Last.TargetRgb.Same(Warm) && Stored.Previous.Same(Start),"guarded preview starts with a journal");
            }

            internal void Preview()
            {
                Begin();
                Ack(Warm);
                Expect(Trial.State==Phase.Preview && Trial.Remaining==RgbTrial.Seconds,"preview starts at write confirmation");
            }

            internal void CheckUndo()
            {
                Expect(Trial.State==Phase.Reverting && Last.RestoringRgb &&
                    Last.ExpectedRgb.Same(Warm) && Last.TargetRgb.Same(Start) &&
                    Writes==2,"undo guards on the exact preview triplet");
                Ack(Start);
                Expect(Trial.State==Phase.Ready && Trial.Current.Same(Start) &&
                    Stored.Previous==null && Stored.Saved==null && Stored.Original.Same(Start),"undo clears recovery marker");
            }
        }

        static void CustomModeTrialTests()
        {
            var standard=TrialDesk.Start;
            var custom=new RgbLevels(49,50,49,100,100,100,12);
            var current=standard;
            int writes=0,reads=0;
            bool blocked=true,dropped=false;
            string historyKey=null;
            var trial=new RgbTrial(TrialDesk.Id,()=>0,key=>{ historyKey=key;return null; },
                (key,value)=>{throw new Exception("changing modes must not overwrite either RGB history");},
                (command,cancel,done)=>{
                    if (command==MonitorCommand.ReadRgb) {
                        reads++;
                        done(new MonitorReply { Rgb=current });
                    } else {
                        Expect(command.IsColorPreset && current.Same(command.ExpectedRgb),"preset uses current baseline");
                        ++writes;
                        if (!blocked) current=command.Target==12 ? custom : standard;
                        done(dropped || blocked ? null : new MonitorReply { Confirmed=true,Rgb=current });
                    }
                },()=>{},1,true);
            trial.Read();
            Expect(trial.PhoneStage()=="unlock 1 0" && !trial.ReceiveRound(RedCast,1) && writes==0,
                "locked monitor blocks calibration before any pictures or writes");
            trial.ChangePreset(8);
            Expect(writes==0 && reads==1,"no arbitrary preset allowed");
            trial.ChangePreset(12);
            Expect(trial.PhoneStage()=="locked 2 0" && writes==1 && reads==2 &&
                !trial.ReceiveRound(RedCast,2),"one failed SET, then read-only check");
            blocked=false; dropped=true;
            trial.ChangePreset(12);
            Expect(trial.PhoneStage()=="base 3 0" && writes==2 && reads==3 && trial.Current.Same(custom) &&
                trial.History.Original.Same(custom) && historyKey==RgbHistory.Key(TrialDesk.Id,custom),
                "lost acknowledgement reconciled with actual preset and separate history");
            Expect(!trial.ReceiveRound(RedCast,1) && trial.ReceiveRound(RedCast,3) &&
                trial.Camera.From.Same(custom) && trial.Draft.Preset==12,"only new photos can produce a custom proposal");
            dropped=false;
            trial.ChangePreset(5);
            Expect(trial.PhoneStage()=="unlock 4 0" && trial.Current.Same(standard) && trial.Camera==null &&
                writes==3 && reads==4 && historyKey==RgbHistory.Key(TrialDesk.Id,standard),
                "return to original preset clears all photos and reloads original history");
            current=custom;
            trial.Read();
            Expect(trial.PhoneStage()=="base 4 0" && writes==3,"manual selection needs only a read");
            blocked=true;
            trial.ChangePreset(5);
            Expect(trial.ModeRestoreFailed && trial.CameraStage=="check" && !trial.ReceivePhoto(RedCast),
                "do not claim a failed restoration");
            var other=new TrialDesk();
            other.Open();
            other.Trial.ChangePreset(12);
            Expect(other.Trial.CameraStage=="base" && other.Writes==0,"other monitors keep existing photo path");
        }

        static void CameraPreparationTests()
        {
            var custom=new RgbLevels(50,50,45,100,100,100,12);
            var other=new RgbLevels(50,50,45,100,100,100,8);
            foreach (var initial in new[]{TrialDesk.Start,custom})
            foreach (var actual in new[]{custom,TrialDesk.Start,other,null}) {
                int starts=0;
                Action<MonitorReply> reply=null;
                var trial=new RgbTrial(TrialDesk.Id,()=>0,k=>null,(k,v)=>{throw new Exception("unexpected write");},
                    (command,cancel,done)=>{
                        Expect(command==MonitorCommand.ReadRgb,"camera never changes the monitor mode");
                        reply=done;
                    },()=>{},1,true);
                trial.Read();
                reply(new MonitorReply { Rgb=initial });
                trial.PrepareCamera(()=>starts++);
                var first=reply;
                trial.PrepareCamera(()=>starts++);
                Expect(starts==0 && trial.State==Phase.Reading,"wait for a fresh read before opening QR");
                reply(actual==null ? null : new MonitorReply { Rgb=actual });
                first(new MonitorReply { Rgb=custom });
                Expect(starts==(actual==custom?1:0),"no listener on missing or unhandled device");
                if (starts==1) Expect(trial.CameraStage=="base" && trial.Current.Same(custom),"QR starts at first photo");
            }
            foreach (var closing in new[]{true,false}) {
                int starts=0;
                Action<MonitorReply> reply=null;
                var trial=new RgbTrial(TrialDesk.Id,()=>0,k=>null,(k,v)=>{},(command,cancel,done)=>{
                    Expect(command==MonitorCommand.ReadRgb,"check mode never writes");
                    reply=done;
                },()=>{},1,true);
                trial.Read();
                reply(new MonitorReply { Rgb=TrialDesk.Start });
                trial.PrepareCamera(()=>starts++);
                if (closing) trial.RequestClose(); else trial.Interrupt();
                reply(new MonitorReply { Rgb=custom });
                Expect(starts==0,"cancellation invalidates delayed pairing callback");
            }
            WindowsBalanceTests();
        }

        static void WindowsBalanceTests()
        {
            WindowsRecoveryTests();
            GammaTransactionTests();
            RestoreLinkedTests();
            var target=new Panel {Id=TrialDesk.Id,Name="MS27GQ2K-i1",Connection="HDMI",DeviceName="external"};
            foreach (int preset in new[]{5,11}) {
                var identity=new RgbLevels(100,100,100,100,100,100,preset);
                var monitor=new RgbLevels(50,50,45,100,100,100,preset);
                for (int p=65;p<=100;p++) {
                    var levels=RgbBalance.With(identity,p,165-p,100);
                    var ramp=GpuColor.Ramp(levels);
                    Expect(levels.Same(GpuColor.Decode(ramp,preset)),"exact LUT round trip");
                    ramp[240]++;
                    Expect(GpuColor.Decode(ramp,preset)==null,"reject other output profiles");
                }
                Expect(GpuColor.Ramp(RgbBalance.With(identity,64,100,100))==null &&
                    GpuColor.Decode(GpuColor.Ramp(identity),12)==null,"never cross between DDC and GPU units");
                int starts=0,writes=0;
                long now=0;
                string record=null;
                RgbLevels curve=identity;
                var windows=new WindowsBalance(target,(panel,mode)=>curve,(screen,cmd)=>{
                    Expect(screen.Id==TrialDesk.Id && cmd.ExpectedRgb.Same(curve) && !cmd.IsColorPreset,
                        "checked display and previous LUT");
                    writes++;
                    curve=cmd.TargetRgb;
                    return new MonitorReply { Rgb=curve, Confirmed=true };
                },(op,reply)=>reply(op()));
                var t=new RgbTrial(target.Id,()=>now,key=>record,(key,value)=>{
                    Expect(key=="GPU."+RgbHistory.Key(target.Id,identity),"separate software history");
                    record=value;
                },(cmd,cancel,done)=>{
                    Expect(cmd==MonitorCommand.ReadRgb,"no DDC writes for blocked presets");
                    done(new MonitorReply { Rgb=monitor });
                },()=>{},1,true,windows);
                t.Read();
                t.PrepareCamera(()=>starts++);
                Expect(t.Software && starts==1 && t.CameraStage=="base" && t.Current.Same(identity) &&
                    writes==0 && record==null,"QR straight to photo one in original mode");
                t.ChangePreset(12);
                Expect(t.ReceivePhoto(RedCast) && writes==0 && t.CameraStage=="review","proposal with no writes");
                t.Preview();
                Expect(t.CameraStage=="preview" && writes==1 && curve.Same(t.Draft),"software preview");
                now=90000;
                t.Tick();
                Expect(t.CameraStage=="timeout" && writes==2 && curve.Same(identity),"exact timeout restore");
                t.CancelPhoto();
                Expect(t.ReceivePhoto(RedCast),"fresh photo after timeout");
                t.Preview();
                Expect(t.ReceivePhoto(new[]{150,150,150,151,150,150}) && t.CanKeep,"freshly measured improvement");
                t.Keep();
                Expect(t.CameraStage=="saved" && curve.Same(t.History.Saved) && !curve.Same(identity),"software keep");
                t.Read();
                Expect(t.Current.Same(curve) && t.CameraStage=="base","saved software result recognized");
                curve=RgbBalance.With(identity,80,83,90);
                t.Read();
                Expect(t.State==Phase.Unavailable && writes==3,"reject unrelated linear ramp");
                curve=identity;
                t.Read();
                t.Edit(t.History.Saved);
                monitor=new RgbLevels(50,50,45,100,100,100,12);
                t.Preview();
                Expect(curve.Same(identity) && writes==3,"mode change prevents stale adjustment");
            }
        }

        // A saved correction is not the identity table. Every exit must
        // preserve that distinction. Delay the worker or its delivery separately.
        sealed class WindowsDesk
        {
            internal static readonly RgbLevels Identity=new RgbLevels(100,100,100,100,100,100,5);
            internal static readonly RgbLevels Saved=RgbBalance.With(Identity,98,95,100);
            internal static readonly RgbLevels Draft=RgbBalance.With(Identity,94,91,100);
            internal static readonly RgbLevels Other=RgbBalance.With(Identity,88,87,98);
            internal static readonly Panel Target=new Panel {
                Id=TrialDesk.Id,Name="MS27GQ2K-i1",Connection="HDMI",DeviceName="external"
            };
            internal readonly RgbTrial Trial;
            internal RgbLevels Live=Saved;
            internal string Record=new RgbHistory(Identity,Saved,null).Encode();
            internal int Writes,Stores,FailStore;
            internal long Now;
            internal bool Defer,DelayDelivery,DelayMonitor,DropUndo,MissRead;
            internal Action Work,Delivery,Monitor,AfterWrite,AfterStore;
            internal RgbHistory Stored { get { return RgbHistory.Decode(Record,Saved); } }

            internal WindowsDesk()
            {
                var windows=new WindowsBalance(Target,(panel,preset)=>{
                    if (MissRead) { MissRead=false; return null; }
                    return Live;
                },(panel,command)=>{
                    Expect(panel.Id==Target.Id && command.ExpectedRgb.Same(Live),"GPU CAS never targets a foreign LUT");
                    ++Writes;
                    Live=command.TargetRgb;
                    if (AfterWrite!=null) { var next=AfterWrite; AfterWrite=null; next(); }
                    return command.RestoringRgb && DropUndo ? null : new MonitorReply { Confirmed=true,Rgb=Live };
                },(operation,done)=>{
                    Action work=delegate {
                        var result=operation();
                        Action deliver=()=>done(result);
                        if (DelayDelivery) { DelayDelivery=false; Delivery=deliver; }
                        else deliver();
                    };
                    if (Defer) { Defer=false; Work=work; }
                    else work();
                });
                Trial=new RgbTrial(Target.Id,()=>Now,key=>Record,(key,value)=>{
                    if (++Stores==FailStore) throw new IOException();
                    Record=value;
                    if (AfterStore!=null) { var next=AfterStore; AfterStore=null; next(); }
                },(command,cancel,done)=>{
                    Expect(command==MonitorCommand.ReadRgb,"Windows balance never writes to the monitor");
                    Action ack=()=>done(new MonitorReply { Rgb=TrialDesk.Start });
                    if (DelayMonitor) { DelayMonitor=false; Monitor=ack; }
                    else ack();
                },()=>{},1,true,windows);
            }

            internal void Open()
            {
                Trial.Read();
                Expect(Trial.State==Phase.Ready && Trial.Software && Trial.Current.Same(Saved),
                    "recognize saved 98/95/100 without applying it");
                Trial.Edit(Draft);
            }

            internal void Preview()
            {
                Open();
                Trial.Preview();
                Expect(Trial.State==Phase.Preview && Live.Same(Draft) && Stored.Previous.Same(Saved) &&
                    Stored.Applied.Same(Draft),"record exactly the confirmed temporary ramp");
            }
        }

        static void WindowsRecoveryTests()
        {
            var saved=WindowsDesk.Saved;
            var draft=WindowsDesk.Draft;
            foreach (bool late in new[]{false,true}) {
                var failed=new WindowsDesk();
                failed.Preview();
                failed.AfterStore=delegate {
                    // SetValue has already replaced the journal. An external
                    // change now prevents the guarded GPU undo.
                    failed.Live=WindowsDesk.Other;
                    if (!late) throw new IOException();
                    failed.Now=RgbTrial.Seconds*1000L;
                    failed.FailStore=failed.Stores+1;
                };
                failed.Trial.Keep();
                Expect(failed.Trial.State==Phase.Unavailable && failed.Writes==1 &&
                    failed.Live.Same(WindowsDesk.Other) && saved.Same(failed.Stored.Saved) &&
                    saved.Same(failed.Stored.Previous) && draft.Same(failed.Stored.Applied),
                    "failed Windows commit cannot expose a cancelled draft as saved after a blocked undo");
            }
            var lateSave=new WindowsDesk();
            lateSave.Preview();
            lateSave.AfterStore=()=>lateSave.Now=RgbTrial.Seconds*1000L;
            bool journal=false;
            lateSave.AfterWrite=()=>journal=lateSave.Stored.Saved.Same(saved) &&
                lateSave.Stored.Previous.Same(saved) && lateSave.Stored.Applied.Same(draft);
            lateSave.Trial.Keep();
            Expect(journal && lateSave.Live.Same(saved) && lateSave.Stored.Saved.Same(saved) &&
                lateSave.Stored.Previous==null,"retain verified Windows preview recovery across a late save");
            foreach (bool confirmed in new[]{false,true}) {
                var foreign=new WindowsDesk { Live=WindowsDesk.Other,
                    Record=new RgbHistory(WindowsDesk.Identity,saved,saved,confirmed ? draft : null).Encode() };
                foreign.Trial.Read();
                foreign.Trial.Edit(saved); foreign.Trial.Preview();
                Expect(foreign.Trial.State==Phase.Unavailable && foreign.Writes==0 && foreign.Stores==0,
                    "a pending recovery marker is not permission to change a third-party linear curve");
            }
            var recovered=new WindowsDesk { Live=draft,
                Record=new RgbHistory(WindowsDesk.Identity,saved,saved,draft).Encode() };
            recovered.Trial.Read();
            Expect(recovered.Writes==0 && recovered.Trial.History.Previous.Same(saved) &&
                recovered.Trial.CameraStage=="check","recognize only the verified interrupted preview on reconnect");
            recovered.Trial.Edit(saved); recovered.Trial.Preview(); recovered.Trial.Keep();
            Expect(recovered.Live.Same(saved) && recovered.Stored.Applied==null &&
                recovered.Stored.Previous==null,"explicitly restore the interrupted preview");

            foreach (bool confirming in new[]{false,true}) {
                foreach (string exit in new[]{"interrupt","stop","close","timeout"}) {
                    var d=new WindowsDesk();
                    d.Preview();
                    if (confirming) {
                        d.DelayMonitor=true;
                        d.Trial.Keep();
                        Expect(d.Trial.State==Phase.Confirming,"confirmation may wait for hardware");
                    }
                    if (exit=="interrupt") d.Trial.Interrupt();
                    if (exit=="stop") d.Trial.Stop();
                    if (exit=="close") d.Trial.RequestClose();
                    if (exit=="timeout") { d.Now=20000; d.Trial.Tick(); }
                    if (confirming) d.Monitor();
                    d.Trial.Stop();
                    Expect(d.Live.Same(saved) && d.Writes==2 && d.Stored.Saved.Same(saved),
                        "restore the exact saved correction once on "+exit+" confirming="+confirming);
                    if (exit=="interrupt") Expect(d.Trial.State==Phase.Unavailable,
                        "an interrupted editor cannot resume on stale hardware");
                }
            }
            var stopped=new WindowsDesk();
            stopped.Open();
            stopped.AfterWrite=stopped.Trial.Stop;
            stopped.Trial.Preview();
            Expect(stopped.Live.Same(saved) && stopped.Writes==2,"worker undoes a SET cancelled before publication");
            var delayed=new WindowsDesk();
            delayed.Open();
            delayed.DelayDelivery=true;
            delayed.Trial.Preview();
            Expect(delayed.Live.Same(draft) && delayed.Trial.State==Phase.Applying,"write before UI delivery");
            delayed.Trial.Stop();
            Expect(delayed.Live.Same(saved) && delayed.Writes==2,"dispose does not need the UI callback to restore");
            delayed.Delivery();
            Expect(delayed.Writes==2,"a late reply cannot undo twice");
            var reverting=new WindowsDesk();
            reverting.Preview();
            reverting.Defer=true;
            reverting.Trial.Revert();
            reverting.Trial.Interrupt(); reverting.Trial.Interrupt();
            reverting.Work();
            Expect(reverting.Live.Same(saved) && reverting.Writes==2 && reverting.Trial.State==Phase.Unavailable,
                "repeated inventory invalidations do not cancel an in-flight undo");

            var before=new WindowsDesk();
            before.Open();
            before.Live=draft;
            before.Trial.Preview();
            before.Trial.Stop();
            Expect(before.Live.Same(draft) && before.Writes==0 && before.Stored.Applied==null,
                "a rejected SET cannot claim a foreign LUT even when it matches the proposed values");
            foreach (bool keep in new[]{false,true}) {
                var replaced=new WindowsDesk();
                replaced.Preview();
                replaced.Live=WindowsDesk.Other;
                if (keep) replaced.Trial.Keep(); else replaced.Trial.Revert();
                replaced.Trial.Stop();
                Expect(replaced.Writes==1 && replaced.Live.Same(WindowsDesk.Other) &&
                    replaced.Trial.State==Phase.Unavailable,"leave later external edits untouched");
            }
            var lost=new WindowsDesk { DropUndo=true };
            lost.Preview(); lost.Trial.Revert();
            Expect(lost.Live.Same(saved) && lost.Writes==2 && lost.Stored.Previous==null,
                "fresh read reconciles a lost undo reply");
            var transient=new WindowsDesk();
            transient.Preview(); transient.MissRead=true; transient.Trial.Interrupt();
            Expect(transient.Live.Same(saved) && transient.Writes==2,
                "recover after a transient LUT read failure while changing displays");
            foreach (int fail in new[]{1,2,3}) {
                var disk=new WindowsDesk { FailStore=fail };
                disk.Open(); disk.Trial.Preview(); disk.Trial.Keep(); disk.Trial.Stop();
                Expect(disk.Live.Same(saved) && disk.Stored.Saved.Same(saved) && disk.Writes==(fail==1 ? 0 : 2),
                    "fail closed on journal or commit error "+fail);
            }
            var kept=new WindowsDesk();
            kept.Open(); kept.DelayDelivery=true;
            kept.Trial.Preview();
            kept.Delivery(); kept.Trial.Keep(); kept.Delivery(); kept.Trial.Stop();
            Expect(kept.Live.Same(draft) && kept.Writes==1 && kept.Stored.Saved.Same(draft) &&
                kept.Stored.Applied==null,"duplicate SET delivery and disposal cannot roll back a committed match");
        }

        static void RestoreLinkedTests()
        {
            foreach (int mode in new[]{5,11})
            foreach (string test in new[]{"restore","active","absent","wrong-id","wrong-bank","pending","verified",
                "damaged","bad-original","unsupported","wrong-port","clone","missing-peer","extra-peer","moved",
                "offline","read-failure","other-mode","bad-reply","foreign","nonlinear","cancel","editor",
                "profile-change","stale-set","cas","reject","unconfirmed"}) {
                var laptop=new Panel { Id=new string('B',64),DeviceName="laptop",BuiltIn=true,Width=1600,Height=900 };
                var target=WindowsDesk.Target.Copy();
                target.Left=1600; target.Width=1920; target.Height=1080;
                if (test=="unsupported") target.Name="Other";
                if (test=="wrong-port") target.Connection="DisplayPort";
                if (test=="clone") target.Left=0;
                if (test=="offline") laptop.Percent=-1;
                var identity=new RgbLevels(100,100,100,100,100,100,mode);
                var saved=mode==5 ? WindowsDesk.Saved : RgbBalance.With(identity,93,100,88);
                var other=RgbBalance.With(identity,89,89,99);
                string key="GPU."+RgbHistory.Key(target.Id,identity);
                var history=new RgbHistory(test=="bad-original" ? other : identity,saved,
                    test=="pending" || test=="verified" ? identity : null,test=="verified" ? saved : null);
                string record=test=="absent" ? null : test=="damaged" ? "broken" : history.Encode();
                if (test=="wrong-id") key="GPU."+RgbHistory.Key(laptop.Id,identity);
                var live=test=="active" ? saved : test=="foreign" ? other : test=="nonlinear" ? null : identity;
                bool cancelled=test=="cancel";
                int ddc=0,writes=0;
                bool result=WindowsBalance.RestoreLinked(laptop,target,()=>cancelled,command=>{
                    Expect(command==MonitorCommand.ReadRgb,"reconnect never writes DDC or switches mode");
                    ++ddc;
                    if (test=="read-failure") throw new IOException();
                    if (test=="editor") cancelled=true;
                    if (test=="moved") laptop.DeviceName="replacement";
                    int preset=test=="other-mode" ? 12 : test=="wrong-bank" ? (mode==5 ? 11 : 5) : mode;
                    return new MonitorReply { Confirmed=test=="bad-reply",Rgb=new RgbLevels(50,50,45,100,100,100,preset) };
                },name=>name==key ? record : null,p=>{
                    if (test=="missing-peer") return new Panel[0];
                    if (test=="extra-peer") return new[]{laptop,laptop};
                    return new[]{laptop};
                },(p,preset)=>{
                    Expect(p.Id==target.Id && preset==mode,"read only the selected output in the current bank");
                    if (test=="profile-change") record=null;
                    return live;
                },(p,cmd,invalid)=>{
                    Expect(p.Id==target.Id && !cmd.RestoringRgb && identity.Same(cmd.ExpectedRgb) &&
                        saved.Same(cmd.TargetRgb),"restore the saved table from that exact bank only");
                    if (test=="stale-set") cancelled=true;
                    if (test=="cas") live=other;
                    if (invalid() || !cmd.ExpectedRgb.Same(live)) return null;
                    ++writes;
                    if (test=="reject") return null;
                    live=cmd.TargetRgb;
                    return new MonitorReply { Rgb=live,Confirmed=test!="unconfirmed" };
                });
                bool success=test=="restore" || test=="active";
                bool attempted=test=="restore" || test=="reject" || test=="unconfirmed";
                Expect(result==success && writes==(attempted ? 1 : 0) && ddc<=1 && (!success || saved.Same(live)),
                    "linked GPU profile "+mode+" "+test);
                if (test=="absent" || test=="wrong-id" || test=="pending" || test=="verified" || test=="damaged")
                    Expect(ddc==0,"no hardware access for missing, interrupted or corrupt profiles");
            }
        }

        static void GammaTransactionTests()
        {
            var selected=WindowsDesk.Target;
            var peer=new Panel { Id=new string('B',64),DeviceName="reference",BuiltIn=true };
            var before=GpuColor.Ramp(WindowsDesk.Saved);
            var after=GpuColor.Ramp(WindowsDesk.Draft);
            var apply=MonitorCommand.ChangeRgb(WindowsDesk.Saved,WindowsDesk.Draft);
            var undo=MonitorCommand.RestoreRgb(WindowsDesk.Draft,WindowsDesk.Saved);
            foreach (string fault in new[]{"none","shared","foreign","changed","refused","restore","cas",
                "before","during","after"}) {
                int writes=0;
                bool cancelled=fault=="before";
                var current=fault=="restore" || fault=="cas" ? after : before;
                var other=before;
                Func<Panel,Panel[]> inventory=p=>fault=="changed" && writes>0 ? new Panel[0] : new[]{peer};
                Func<Panel,ushort[]> read=p=>p.Id==selected.Id ? current : other;
                GpuColor.Exchange replace=delegate(Panel panel,ushort[] expected,ushort[] target,Func<bool> invalid,out bool attempted) {
                    Expect(panel.Id==selected.Id,"never write to a reference display");
                    attempted=false;
                    if (fault=="during") cancelled=true;
                    if (invalid!=null && invalid()) return false;
                    if (!current.SequenceEqual(expected)) return false;
                    attempted=true;
                    ++writes;
                    current=target;
                    if (fault=="after") cancelled=true;
                    if (fault=="shared") other=target;
                    if (fault=="foreign") current=GpuColor.Ramp(WindowsDesk.Other);
                    return fault!="refused" && fault!="restore";
                };
                var result=GpuColor.Execute(selected,fault=="restore" ? undo : apply,inventory,read,replace,()=>cancelled);
                if (fault=="none") Expect(apply.Accepts(result) && writes==1,"exact independent LUT readback");
                else if (fault=="cas") Expect(result==null && writes==0 && current.SequenceEqual(after),
                    "no compensating SET on a failed comparison");
                else if (fault=="before" || fault=="during") Expect(result==null && writes==0 && current.SequenceEqual(before),
                    "generation guard rejects stale work "+fault+" SET");
                else if (fault=="foreign") Expect(result==null && writes==1 &&
                    current.SequenceEqual(GpuColor.Ramp(WindowsDesk.Other)),"failed confirmation never overwrites a new LUT");
                else Expect(result==null && current.SequenceEqual(before) && other.SequenceEqual(before) &&
                    writes==(fault=="restore" ? 1 : 2),"conditional GPU undo on "+fault);
            }
        }

        static void PhotoRetryTests()
        {
            int[] refShift={158,150,150,200,150,150};
            int[] targetShift={150,150,150,152,128,150};
            var desk=BeginPhoto();
            var t=desk.Trial;
            var original=t.Camera.Before;
            desk.Now+=21000;
            Expect(t.ReceiveRound(refShift,2),"reference drift is a consumed attempt");
            ExpectCameraStage(t,"retryref",3,69);
            t.Keep();
            Expect(!t.CanKeep && t.Camera.After==null && original==t.Camera.Before &&
                t.Current.Same(TrialDesk.Start) && t.Draft.Same(RedTrim) &&
                desk.Writes==1 && desk.Stores==1 && !t.ReceiveRound(CloseMatch,2),
                "retry neither saves nor reapplies and rejects late submissions");
            desk.Now+=7000;
            Expect(!t.ReceiveRound(new[]{150,150,150},3) && t.Round==3 &&
                t.ReceiveRound(targetShift,3),"malformed verification does not consume an attempt");
            ExpectCameraStage(t,"retrytarget",4,62);
            desk.Now+=17500;
            Expect(!t.ReceiveRound(CloseMatch,3) && t.ReceiveRound(CloseMatch,4) && t.CanKeep &&
                t.Camera.Before==original && t.Camera.Improved && !t.ReceiveRound(CloseMatch,4),
                "only the new verification confirms the original proposal");
            ExpectCameraStage(t,"confirm",4,45);
            t.Keep(); desk.Ack(RedTrim);
            ExpectCameraStage(t,"saved",4);
            Expect(desk.Stored.Saved.Same(RedTrim) && desk.Writes==1,"retry confirmed after one preview write");
            t.CancelPhoto();
            ExpectCameraStage(t,"base",5);
            Expect(!t.ReceiveRound(CloseMatch,4),"discard retry when a new comparison begins");

            desk=BeginPhoto();
            t=desk.Trial;
            Expect(t.ReceiveRound(targetShift,2) && t.ReceiveRound(targetShift,3) && t.ReceiveRound(targetShift,4),
                "bound repeated inconsistent measurements");
            FinishPhotoUndo(desk);
            ExpectCameraStage(t,"retake",4);
            desk=BeginPhoto();
            desk.Now+=76000;
            Expect(desk.Trial.ReceiveRound(refShift,2),"insufficient time to retake");
            FinishPhotoUndo(desk);
            ExpectCameraStage(desk.Trial,"retake",2);
            desk=BeginPhoto();
            desk.Now+=75000;
            Expect(desk.Trial.ReceiveRound(refShift,2),"last 15 seconds can still retry");
            ExpectCameraStage(desk.Trial,"retryref",3,15);
            desk.Now+=15000;
            Expect(!desk.Trial.ReceiveRound(CloseMatch,3),"retry cannot extend preview deadline");
            desk.Trial.Tick();
            FinishPhotoUndo(desk);
            ExpectCameraStage(desk.Trial,"timeout",3);
            desk=BeginPhoto();
            Expect(desk.Trial.ReceiveRound(targetShift,2),"can cancel during a partial retake");
            desk.Trial.CancelPhoto();
            FinishPhotoUndo(desk);
            Expect(!desk.Trial.ReceiveRound(CloseMatch,3) && desk.Writes==2,"no late keep after disconnect");
            ExpectCameraStage(desk.Trial,"base",4);
        }

        static void PhotoDisconnectTests()
        {
            foreach (string step in new[] { "applying","refused","recovering","reverting","verifying" }) {
                var desk=BeginPhoto(false);
                var t=desk.Trial;
                int launches=0;
                Action launch=()=>++launches;
                if (step=="reverting" || step=="verifying") {
                    desk.Ack(RedTrim);
                    t.Revert();
                    if (step=="verifying") desk.Finish(null);
                }
                if (step=="recovering") desk.Finish(null);
                t.CancelPhoto();
                t.PrepareCamera(launch);
                Expect(launches==0 && t.Camera!=null && !t.CanKeep,
                    "do not reconnect before verifying a cancelled write during "+step);
                if (step=="applying") desk.Ack(RedTrim);
                if (step=="refused") desk.Finish(null);
                if (step=="recovering") desk.Ack(RedTrim);
                int old=t.Round;
                if (t.State==Phase.Reverting) FinishPhotoUndo(desk);
                else desk.Ack(TrialDesk.Start);
                int writes=desk.Writes;
                ExpectCameraStage(t,"base",old+1);
                Expect(t.Camera==null && !t.CanPreview && t.Draft.Same(TrialDesk.Start) &&
                    !t.ReceiveRound(CloseMatch,old) && desk.Stored.Previous==null && desk.Stored.Saved==null &&
                    writes==(step=="refused" ? 1 : 2),"clear stale samples and the cancelled proposal during "+step);
                t.PrepareCamera(launch);
                Expect(launches==1 && t.ReceiveRound(RedCast,old+1) && t.CanPreview && desk.Writes==writes,
                    "an explicit new camera session can start after "+step);
            }
        }

        static void PhotoLimitTests()
        {
            var cast=new[]{100,100,130,130,130,100};
            var gpu=new WindowsDesk();
            gpu.Live=RgbBalance.With(WindowsDesk.Identity,65,65,100);
            gpu.Record=new RgbHistory(WindowsDesk.Identity,gpu.Live,null).Encode();
            gpu.Trial.Read();
            var monitor=new TrialDesk();
            monitor.Open(RgbBalance.With(TrialDesk.Start,1,1,1));
            foreach (var trial in new[]{gpu.Trial,monitor.Trial}) {
                Expect(trial.ReceiveRound(cast,1) && trial.Camera.Before.Difference>50 &&
                    trial.Current.Same(trial.Draft),"clamped or rounded channels cannot reduce a large cast");
                ExpectCameraStage(trial,"limited",1);
                Expect(!trial.CanPreview && !trial.CanKeep && !trial.ReceiveRound(GrayPair,1),
                    "a limited result cannot start a trial or take another measurement");
                trial.Preview();
                trial.Keep();
                trial.CancelPhoto();
                ExpectCameraStage(trial,"base",2);
                Expect(!trial.ReceiveRound(cast,1) && trial.ReceiveRound(GrayPair,2),
                    "only a new comparison can replace the limited result");
                ExpectCameraStage(trial,"matched",2);
            }
            Expect(gpu.Writes==0 && gpu.Stores==0 && monitor.Writes==0 && monitor.Stores==0,
                "no writes for limited or matching colors");
        }

        static void LayoutRecoveryTests()
        {
            bool current=true;
            var pending=new TrialDesk(currentLayout:()=>current);
            pending.Preview();
            pending.Trial.Keep();
            current=false; // Display event after the read, before the dispatcher completion.
            pending.Ack(TrialDesk.Warm);
            pending.CheckUndo();
            Expect(pending.Stored.Saved==null,"a late Keep reply cannot save colors for a stale chart");
            pending.Trial.Preview();
            Expect(pending.Writes==2,"do not launch a new trial before the next inventory");
            foreach (bool expired in new[]{false,true}) {
                current=true;
                var late=new TrialDesk(currentLayout:()=>current);
                late.Preview();
                late.Trial.Keep();
                late.AfterStore=delegate {
                    late.AfterStore=null;
                    if (expired) late.Now=RgbTrial.Seconds*1000L;
                    else current=false;
                };
                late.Ack(TrialDesk.Warm);
                Expect(late.Stored.Saved==null && late.Stored.Previous.Same(TrialDesk.Start),
                    "timing out or losing the layout during storage must reinstate recovery before undo");
                late.CheckUndo();
            }
            foreach (string when in new[]{"applying","lost reply","confirming","reverting","recovering"}) {
                var d=new TrialDesk();
                d.Begin();
                if (when=="recovering") d.Finish(null);
                if (when=="confirming" || when=="reverting") {
                    d.Ack(TrialDesk.Warm);
                    if (when=="confirming") d.Trial.Keep();
                    else d.Trial.Revert();
                }
                d.Trial.Interrupt(true);
                Expect(!d.Cancelled() && d.Stored.Saved==null && d.Stored.Previous.Same(TrialDesk.Start),
                    "keep the original recovery point during a layout change while "+when);
                if (when=="lost reply") {
                    d.Finish(null);
                    Expect(d.Last==MonitorCommand.ReadRgb,"read back a lost SET before restoring");
                }
                if (when!="reverting") d.Ack(TrialDesk.Warm);
                d.Trial.Interrupt(true);
                Expect(!d.Cancelled() && d.Trial.State==Phase.Reverting && d.Last.RestoringRgb && d.Writes==2 &&
                    d.Last.ExpectedRgb.Same(TrialDesk.Warm) && d.Last.TargetRgb.Same(TrialDesk.Start),
                    "a repeated layout change waits for exactly one guarded restore while "+when);
                d.Ack(TrialDesk.Start);
                Expect(d.Trial.State==Phase.Unavailable && d.Stored.Previous==null && d.Stored.Saved==null,
                    "invalidate the old chart and clear only confirmed recovery while "+when);
            }
            var lost=new TrialDesk();
            lost.Begin();
            lost.Trial.Interrupt(true);
            lost.Trial.Interrupt();
            Expect(lost.Cancelled(),"losing the device during a layout change cancels in-flight work");
            lost.Ack(TrialDesk.Warm);
            Expect(lost.Trial.State==Phase.Unavailable && lost.Writes==1 && lost.Stored.Previous.Same(TrialDesk.Start),
                "do not send a late undo after disconnect");
            var changed=new TrialDesk();
            changed.Preview();
            changed.Trial.Keep();
            changed.Trial.Interrupt(true);
            changed.Ack(TrialDesk.Cool);
            Expect(changed.Writes==1 && changed.Stored.Saved==null && changed.Stored.Previous.Same(TrialDesk.Start),
                "an external gain change during confirmation prevents both commit and blind undo");
        }

        internal static void RgbTrialTests()
        {
            LayoutRecoveryTests();
            PhotoLimitTests();
            PhotoRetryTests();
            PhotoDisconnectTests();
            CustomModeTrialTests();
            CameraPreparationTests();
            var start=TrialDesk.Start;
            var warm=TrialDesk.Warm;
            var cool=TrialDesk.Cool;
            var black=RgbBalance.With(start,0,0,0);
            var mode=new RgbLevels(50,50,45,100,100,100,11);
            var range=new RgbLevels(50,50,45,100,255,100,5);
            Expect(RgbBalance.Preset(start,RgbLook.Neutral).Same(start) &&
                RgbBalance.Preset(start,RgbLook.Warm).Same(warm) && RgbBalance.Preset(start,RgbLook.Cool).Same(cool) &&
                RgbBalance.Preset(start,RgbLook.Reading).Same(RgbBalance.With(start,50,45,30)),
                "relative RGB presets preserve the native scales and preset");
            var small=new RgbLevels(1,0,1,1,1,1,-1);
            Expect(RgbBalance.Preset(small,RgbLook.Reading).Same(small),"retain nonzero gains on tiny scales");
            var odd=new RgbLevels(2,8,12,3,180,250,-1);
            var warmer=RgbBalance.Step(odd,RgbStep.Warmer);
            var green=RgbBalance.Step(odd,RgbStep.Green);
            Expect(warmer.Blue==9 && RgbBalance.Step(warmer,RgbStep.Cooler).Same(odd) &&
                green.Green==10 && RgbBalance.Step(green,RgbStep.Magenta).Same(odd),"RGB steps use each native maximum");
            Expect(RgbBalance.Step(small,RgbStep.Cooler).Same(small) && RgbBalance.Step(small,RgbStep.Magenta).Same(small)
                && !RgbBalance.Visible(black) && !RgbBalance.Visible(null),"clamp RGB steps and reject black drafts");

            var key=RgbHistory.Key(TrialDesk.Id,start);
            Expect(key==RgbHistory.Key(TrialDesk.Id,warm) && key!=RgbHistory.Key(new string('B',64),start) &&
                key!=RgbHistory.Key(TrialDesk.Id,mode) && key!=RgbHistory.Key(TrialDesk.Id,range),
                "separate RGB history by display, mode and scale");
            var encoded=new RgbHistory(start,warm,cool).Encode();
            var history=RgbHistory.Decode(encoded,start);
            Expect(history.Original.Same(start) && history.Saved.Same(warm) && history.Previous.Same(cool),
                "independent original, saved and interrupted RGB values survive a round trip");
            foreach (string invalid in new[] {"","1|||","2|"+start.Encode()+"||","1|"+start.Encode()+"||extra|",
                new string('x',161),new RgbHistory(black,null,null).Encode(),new RgbHistory(start,mode,null).Encode(),
                new RgbHistory(start,null,range).Encode(),"1|"+start.Encode()+"|bad|"}) {
                bool rejected=false;
                try { RgbHistory.Decode(invalid,start); } catch (InvalidDataException) { rejected=true; }
                Expect(rejected,"reject corrupt or incompatible RGB history");
                var blocked=new TrialDesk(invalid);
                blocked.Open();
                blocked.Trial.Edit(warm);
                blocked.Trial.Preview();
                Expect(blocked.Trial.State==Phase.Unavailable && blocked.Writes==0 && blocked.Record==invalid,
                    "do not replace an unreadable journal or change the display");
            }
            var unreadable=new TrialDesk {FailRead=true};
            unreadable.Open();
            Expect(unreadable.Trial.State==Phase.Unavailable && unreadable.Stores==0,"fail closed on settings read error");
            foreach (var bad in new MonitorReply[] { null, new MonitorReply(), new MonitorReply {Rgb=black},
                new MonitorReply {Rgb=start,Confirmed=true} }) {
                var broken=new TrialDesk();
                broken.Trial.Read();
                broken.Trial.Read();
                broken.Finish(bad);
                Expect(broken.Trial.State==Phase.Unavailable && broken.Requests==1 &&
                    broken.Stores==0 && !broken.Trial.CanPreview,"invalid or duplicate RGB reads cannot enable preview");
            }

            var keep=new TrialDesk();
            var trial=keep.Trial;
            keep.Open();
            foreach (var invalid in new[] {null,range,mode,RgbBalance.With(start,-1,0,0)}) trial.Edit(invalid);
            Expect(!trial.CanPreview && trial.Draft.Same(start),"ignore invalid or incompatible drafts");
            trial.Edit(black);
            trial.Preview();
            trial.Edit(warm);
            Expect(trial.CanPreview && keep.Requests==1 && keep.Stores==0,"editing is local and all-black is disabled");
            trial.Preview();
            var first=keep.Complete;
            trial.Read(); trial.Edit(cool); trial.Preview(); trial.Keep(); trial.Revert();
            Expect(trial.State==Phase.Applying && keep.Writes==1 && keep.Requests==2 &&
                trial.Draft.Same(warm) && keep.Stored.Previous.Same(start),"block edits and duplicate actions in flight");
            keep.Now=5500;
            keep.Ack(warm);
            first(null);
            Expect(keep.Cancelled() && trial.State==Phase.Preview && trial.Remaining==RgbTrial.Seconds,
                "late duplicate completion cannot restart preview or shorten the timer");
            trial.Keep(); trial.Keep(); trial.Revert();
            Expect(trial.State==Phase.Confirming && keep.Requests==3 && keep.Last==MonitorCommand.ReadRgb &&
                keep.Stored.Saved==null,"keep waits for a fresh sample, never competes with another operation");
            keep.Ack(warm);
            trial.Keep(); trial.Tick(); trial.Preview();
            Expect(trial.Current.Same(warm) && trial.State==Phase.Ready && !trial.CanPreview &&
                keep.Stored.Saved.Same(warm) && keep.Stored.Original.Same(start) && keep.Stored.Previous==null &&
                keep.Requests==3 && keep.Writes==1 && keep.Notifications>0,"save confirmed preview once");
            var reopened=new TrialDesk(keep.Record);
            reopened.Open(cool);
            Expect(reopened.Trial.Current.Same(cool) && reopened.Trial.History.Original.Same(start) &&
                reopened.Trial.History.Saved.Same(warm) && reopened.Writes==0 && reopened.Stores==0,
                "reopening preserves manual changes and never applies a saved match automatically");

            var clock=new TrialDesk();
            clock.Preview();
            clock.Now=RgbTrial.Seconds*1000-1;
            clock.Trial.Tick();
            Expect(clock.Trial.Remaining==1 && clock.Writes==1,"one millisecond left still shows one second");
            ++clock.Now;
            clock.Trial.Tick(); clock.Trial.Tick(); clock.Trial.Keep(); clock.Trial.Revert();
            clock.CheckUndo();
            var late=new TrialDesk();
            late.Preview(); late.Trial.Keep();
            late.Now=RgbTrial.Seconds*1000;
            late.Ack(warm);
            late.CheckUndo();
            var cancel=new TrialDesk();
            cancel.Preview(); cancel.Trial.Revert();
            cancel.CheckUndo();

            var reading=new TrialDesk();
            reading.Trial.Read();
            Expect(reading.Trial.RequestClose() && reading.Cancelled(),"close cancels a pending read");
            reading.Ack(start);
            Expect(reading.Trial.State==Phase.Unavailable && reading.Stores==0,"ignore the late read after close");
            foreach (Phase phase in new[]{Phase.Applying,Phase.Preview,Phase.Confirming}) {
                var close=new TrialDesk();
                close.Begin();
                if (phase!=Phase.Applying) close.Ack(warm);
                if (phase==Phase.Confirming) close.Trial.Keep();
                Expect(!close.Trial.RequestClose() && close.Trial.Closing,"wait for an in-flight RGB operation on close");
                if (phase!=Phase.Preview) close.Ack(warm);
                Expect(!close.Trial.RequestClose(),"repeated close does not issue a second undo");
                close.CheckUndo();
                Expect(close.Trial.RequestClose() && !close.Trial.CanPreview,"finish closing after verified restoration");
            }
            var stopped=new TrialDesk();
            stopped.Preview(); stopped.Trial.Stop();
            stopped.Now=RgbTrial.Seconds*1000;
            stopped.Trial.Tick(); stopped.Trial.Revert(); stopped.Trial.RequestClose(); stopped.Trial.Read();
            Expect(stopped.Requests==2 && !stopped.Trial.CanPreview && stopped.Stored.Previous.Same(start),
                "no new hardware commands from stale timer or close callbacks after disposal");
            var draft=new TrialDesk();
            draft.Open(); draft.Trial.Edit(warm);
            Expect(draft.Trial.CanPreview,"a compatible edit enables preview while open");
            draft.Trial.Stop(); draft.Trial.Preview();
            Expect(!draft.Trial.CanPreview && draft.Trial.RequestClose() && draft.Requests==1 && draft.Stores==0,
                "disposing an edited dialog disables preview without touching the journal");
            RgbRecoveryTests();
        }

        static void RgbRecoveryTests()
        {
            var start=TrialDesk.Start;
            var warm=TrialDesk.Warm;
            var cool=TrialDesk.Cool;
            var blocked=new TrialDesk {FailSave=true};
            blocked.Open(); blocked.Trial.Edit(warm); blocked.Trial.Preview();
            Expect(blocked.Trial.State==Phase.Ready && blocked.Requests==1 && blocked.Record==null,
                "failure to journal blocks the first write");
            var unsaved=new TrialDesk();
            unsaved.Preview(); unsaved.Trial.Keep();
            unsaved.FailSave=true;
            unsaved.Ack(warm);
            unsaved.FailSave=false;
            unsaved.CheckUndo();
            var flush=new TrialDesk();
            flush.Preview(); flush.Trial.Keep();
            flush.AfterStore=delegate { flush.AfterStore=null; throw new IOException(); };
            flush.Ack(warm);
            Expect(flush.Trial.State==Phase.Reverting && flush.Stored.Saved==null &&
                start.Same(flush.Stored.Previous),"reinstate DDC recovery after a failed flush before undo");
            flush.Finish(null); flush.Finish(null);
            Expect(flush.Trial.State==Phase.Unavailable && flush.Writes==2 && flush.Stored.Saved==null &&
                start.Same(flush.Stored.Previous),"retain the original triplet after losing the undo reply and read");
            var cleanup=new TrialDesk();
            cleanup.Preview(); cleanup.Trial.Revert();
            cleanup.FailSave=true;
            cleanup.Ack(start);
            Expect(cleanup.Trial.State==Phase.Ready && cleanup.Stored.Previous.Same(start) &&
                cleanup.Writes==2,"failed journal cleanup never repeats a hardware undo");
            cleanup.FailSave=false; cleanup.Open();
            Expect(cleanup.Stored.Previous==null && cleanup.Writes==2,"clear stale marker on a later matching read");
            var refused=new TrialDesk();
            refused.Begin(); refused.Finish(null);
            Expect(refused.Trial.State==Phase.Recovering && refused.Last==MonitorCommand.ReadRgb,
                "lost application response first requests a read");
            refused.Ack(start);
            Expect(refused.Writes==1 && refused.Trial.State==Phase.Ready && refused.Stored.Previous==null,
                "if the device is unchanged no additional SET is needed");
            var uncertain=new TrialDesk();
            uncertain.Begin(); uncertain.Finish(null); uncertain.Ack(warm);
            Expect(uncertain.Trial.State==Phase.Reverting && uncertain.Last.RestoringRgb &&
                uncertain.Last.ExpectedRgb.Same(warm),
                "undo only after recovering the expected preview");
            uncertain.Finish(null);
            Expect(uncertain.Trial.State==Phase.Recovering && uncertain.Last==MonitorCommand.ReadRgb,
                "a lost undo response is checked without another SET");
            uncertain.Ack(start);
            Expect(uncertain.Writes==2 && uncertain.Stored.Previous==null && uncertain.Trial.State==Phase.Ready,
                "a fresh read confirms restoration");
            foreach (bool keeping in new[]{false,true}) {
                var external=new TrialDesk();
                external.Begin();
                if (keeping) { external.Ack(warm); external.Trial.Keep(); }
                else external.Finish(null);
                external.Ack(cool);
                Expect(external.Trial.State==Phase.Unavailable && external.Writes==1 &&
                    external.Stored.Previous.Same(start) && external.Stored.Saved==null,
                    "external edits cannot be committed or overwritten during recovery or confirmation");
            }
            var lost=new TrialDesk();
            lost.Begin(); lost.Trial.Interrupt();
            Expect(lost.Cancelled() && lost.Trial.State==Phase.Unavailable,"disconnect invalidates in-flight work");
            lost.Ack(warm);
            Expect(lost.Stored.Previous.Same(start) && lost.Requests==2,"retain recovery data after interruption");
            var matching=new TrialDesk(lost.Record);
            matching.Open();
            Expect(matching.Writes==0 && matching.Stored.Previous==null && matching.Stores==1,
                "clear an interrupted preview only if the original values are already present");
            var reconnect=new TrialDesk(lost.Record);
            reconnect.Open(warm);
            Expect(reconnect.Trial.History.Previous.Same(start) && reconnect.Writes==0 && reconnect.Stores==0,
                "reconnection offers recovery without automatic writes");
            reconnect.Trial.Edit(reconnect.Trial.History.Previous);
            reconnect.Trial.Preview();
            Expect(reconnect.Last.ExpectedRgb.Same(warm) && reconnect.Last.TargetRgb.Same(start),
                "explicit recovery is guarded by current values");
            reconnect.Ack(start); reconnect.Trial.Keep(); reconnect.Ack(start);
            Expect(reconnect.Stored.Previous==null && reconnect.Stored.Saved.Same(start) && reconnect.Writes==1,
                "confirmed manual recovery clears the journal");
        }
    }
}
