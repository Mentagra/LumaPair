using System;
using System.IO;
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

            internal TrialDesk(string record=null)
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
                },(command,cancel,done)=>{
                    Expect(command!=null && Complete==null && !cancel(),"at most one active RGB operation");
                    if (command!=MonitorCommand.ReadRgb) {
                        Expect(command.TargetRgb!=null && Stored.Previous!=null,"persist a recovery point before any SET");
                        ++Writes;
                    }
                    Last=command; Complete=done; Cancelled=cancel;
                    ++Requests;
                },()=>++Notifications);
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

        internal static void RgbTrialTests()
        {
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
