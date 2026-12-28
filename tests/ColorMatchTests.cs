using System;
using Phase = LumaPair.RgbTrial.Phase;

namespace LumaPair
{
    internal static partial class Tests
    {
        // Reuse the manual clock, fake journal and pending callbacks from
        // RgbTrialTests. These samples never leave memory.
        static readonly int[] RedCast={150,150,150,200,150,150};
        static readonly int[] CloseMatch={150,150,150,153,150,150};
        static readonly int[] GrayPair={150,150,150,150,150,150};
        static readonly RgbLevels RedTrim=new RgbLevels(44,50,45,100,100,100,5);

        static void ColorMatchTests()
        {
            var start=TrialDesk.Start;
            foreach (int[] bad in new int[][] {
                null,new int[0],new int[5],new int[7],new[]{-1,40,40,40,40,40},
                new[]{31,40,40,40,40,40},new[]{220,220,220,220,220,243},
                new[]{161,100,100,100,100,100},new[]{100,100,100,100,100,161},
                new[]{136,136,136,100,100,100},new[]{100,100,100,136,136,136}
            }) Expect(ColorMatch.Photo(bad)==null,"reject malformed, clipped, tinted or unevenly lit samples");
            foreach (int v in new[]{32,242})
                Expect(ColorMatch.Photo(new[]{v,v,v,v,v,v}).Difference==0,"inclusive exposure limits");
            var lighter=ColorMatch.Photo(new[]{100,100,100,130,130,130});
            Expect(lighter.Difference<.000001 && lighter.Suggest(start).Same(start),
                "brightness alone is removed from the tint score");
            var first=ColorMatch.Photo(RedCast);
            var close=ColorMatch.Photo(CloseMatch);
            Expect(first.Difference>28 && first.Difference<32 && first.Suggest(start).Same(RedTrim),
                "linear-light comparison attenuates the excess channel by at most twelve percent");
            var reverse=ColorMatch.Photo(new[]{200,150,150,150,150,150}).Suggest(start);
            Expect(reverse.Same(RgbBalance.With(start,50,44,40)),
                "swapping reference and target attenuates the other channels without boosting red");
            var tiny=new RgbLevels(1,0,1,255,90,40,-1);
            Expect(first.Suggest(tiny).Same(tiny) && first.Suggest(null)==null,
                "camera suggestions retain zero and minimum gains at native precision");
            Expect(first.ImprovedBy(close) && !close.ImprovedBy(first) && !first.ImprovedBy(first) &&
                !first.ImprovedBy(null) && !first.ImprovedBy(ColorMatch.Photo(new[]{150,150,150,196,150,150})) &&
                !ColorMatch.Photo(new[]{150,150,150,154,150,150}).ImprovedBy(close),
                "improvement must exceed relative and absolute noise thresholds");

            var pair=new PhotoTrial();
            Expect(!pair.Start(start,RedTrim) && !pair.Measure(GrayPair) && !pair.Prepare(null,start) &&
                !pair.Prepare(RedCast,null) && pair.Prepare(RedCast,start) && !pair.Prepare(GrayPair,start),
                "bind a single valid first sample to a readable target");
            Expect(!pair.Start(TrialDesk.Warm,RedTrim) && !pair.Start(start,TrialDesk.Cool) &&
                pair.Start(start,RedTrim) && !pair.Start(start,RedTrim) && !pair.Measure(null) &&
                pair.Measure(CloseMatch) && !pair.Measure(GrayPair) && pair.Improved,
                "only the original RGB pair and its exact proposal accept one follow-up sample");
            var neutral=new PhotoTrial();
            Expect(neutral.Prepare(GrayPair,start) && !neutral.Start(start,start),
                "a neutral pair never starts a no-op write");

            ProfileSuggestionTests();
            PhotoConfirmationTests();
            PhotoRecoveryTests();
        }

        static void ProfileSuggestionTests()
        {
            double[] neutral={1,1,1};
            foreach (double[] bad in new double[][] { null,new double[2],new double[4],
                new[]{1,.249,1},new[]{1,1.1,1},new[]{1,1,double.NaN},new[]{double.PositiveInfinity,1,1} })
                Expect(ColorMatch.Profiles(neutral,bad)==null && ColorMatch.Profiles(bad,neutral)==null,
                    "unusable white on either display leaves manual adjustment available");
            var profile=ColorMatch.Profiles(neutral,new[]{1,.5,.5});
            var same=ColorMatch.Profiles(neutral,neutral);
            var start=TrialDesk.Start;
            var suggestion=profile.Suggest(start);
            Expect(suggestion.Same(RgbBalance.With(start,47,50,45)) && same.Suggest(start).Same(start),
                "ICC corrections have a smaller six percent limit and skip identical whites");
            Expect(!ColorMatch.Photo(RedCast).ImprovedBy(same) && !profile.ImprovedBy(ColorMatch.Photo(GrayPair)),
                "profile estimates never substitute for photographic evidence");
            var desk=new TrialDesk();
            desk.Open();
            desk.Trial.Edit(suggestion);
            Expect(desk.Trial.Camera==null && desk.Writes==0 && desk.Stores==0,"ICC suggestions are local edits");
            desk.Trial.Preview(); desk.Ack(suggestion);
            Expect(desk.Trial.Remaining==RgbTrial.Seconds && desk.Trial.CanKeep &&
                !desk.Trial.ReceivePhoto(GrayPair),"ordinary preview and confirmation apply to the ICC fallback");
            desk.Trial.Revert(); desk.Ack(start);
        }

        static TrialDesk BeginPhoto(bool acknowledge=true)
        {
            var desk=new TrialDesk();
            var trial=desk.Trial;
            desk.Open();
            Expect(!trial.CanKeep && trial.ReceivePhoto(RedCast) && trial.Draft.Same(RedTrim) &&
                trial.CanPreview && desk.Requests==1 && desk.Stores==0 && !trial.ReceivePhoto(GrayPair),
                "a phone sample drafts a suggestion without starting a write or replacing the baseline");
            trial.Preview();
            Expect(trial.State==Phase.Applying && desk.Last.ExpectedRgb.Same(TrialDesk.Start) &&
                desk.Last.TargetRgb.Same(RedTrim) && desk.Stored.Previous.Same(TrialDesk.Start) &&
                !trial.ReceivePhoto(GrayPair) && !trial.CanKeep,"journal and verify before measuring again");
            desk.Now=2500;
            if (acknowledge) {
                desk.Ack(RedTrim);
                Expect(trial.State==Phase.Preview && trial.Remaining==45 && !trial.CanKeep,
                    "the 45 seconds begin at write confirmation");
            }
            return desk;
        }

        static void FinishPhotoUndo(TrialDesk desk)
        {
            var trial=desk.Trial;
            Expect(trial.State==Phase.Reverting && desk.Writes==2 && desk.Last.ExpectedRgb.Same(RedTrim) &&
                desk.Last.TargetRgb.Same(TrialDesk.Start) && !trial.ReceivePhoto(CloseMatch) && !trial.CanKeep,
                "guarded undo cannot be reversed by a late sample");
            desk.Ack(TrialDesk.Start);
            Expect(trial.State==Phase.Ready && trial.Draft.Same(trial.Current) && !trial.CanPreview &&
                desk.Stored.Previous==null && desk.Stored.Saved==null && desk.Writes==2,
                "verified undo clears the journal and discards the used suggestion");
        }

        static void PhotoConfirmationTests()
        {
            var desk=BeginPhoto();
            var trial=desk.Trial;
            trial.Keep();
            Expect(desk.Requests==2 && !trial.ReceivePhoto(new int[6]) && !trial.CanKeep &&
                trial.Camera.After==null,"a missing or invalid second measurement cannot unlock Keep");
            desk.Now+=18000;
            Expect(trial.ReceivePhoto(CloseMatch) && trial.Camera.Improved && trial.CanKeep &&
                !trial.ReceivePhoto(GrayPair) && trial.Remaining==27 && desk.Requests==2 && desk.Stored.Saved==null,
                "improvement enables local confirmation without extending the deadline or persisting a match");
            trial.Keep(); trial.Keep();
            var duplicate=desk.Complete;
            Expect(trial.State==Phase.Confirming && !trial.CanKeep && desk.Last==MonitorCommand.ReadRgb &&
                desk.Stored.Saved==null,"Keep requires a fresh read of all gains");
            desk.Ack(RedTrim); duplicate(null);
            trial.Preview(); trial.Keep();
            Expect(trial.State==Phase.Ready && trial.Current.Same(RedTrim) && !trial.CanPreview &&
                desk.Stored.Saved.Same(RedTrim) && desk.Stored.Original.Same(TrialDesk.Start) &&
                desk.Stored.Previous==null && desk.Requests==3 && desk.Writes==1,
                "a verified photo result is committed once with the original preserved");
            var reopened=new TrialDesk(desk.Record);
            reopened.Open(RedTrim);
            Expect(reopened.Trial.Camera==null && reopened.Trial.History.Saved.Same(RedTrim) && reopened.Writes==0,
                "photo evidence is session-only and reopening never reapplies gains");

            var noChange=BeginPhoto();
            Expect(noChange.Trial.ReceivePhoto(RedCast) && !noChange.Trial.Camera.Improved,
                "an unchanged second sample triggers undo");
            FinishPhotoUndo(noChange);
            var expired=BeginPhoto();
            expired.Now+=44999;
            expired.Trial.Tick();
            Expect(expired.Trial.Remaining==1 && expired.Writes==1,"one millisecond before photo timeout");
            ++expired.Now;
            Expect(!expired.Trial.ReceivePhoto(GrayPair) && !expired.Trial.CanKeep,
                "expired evidence cannot be accepted even before the timer ticks");
            expired.Trial.Tick(); expired.Trial.Tick();
            FinishPhotoUndo(expired);
            var late=BeginPhoto();
            late.Now+=44999;
            late.Trial.ReceivePhoto(GrayPair); late.Trial.Keep();
            ++late.Now;
            late.Ack(RedTrim);
            FinishPhotoUndo(late);
        }

        static void PhotoRecoveryTests()
        {
            var draft=new TrialDesk();
            Expect(!draft.Trial.ReceivePhoto(RedCast),"no photo before the device read");
            draft.Open();
            draft.Trial.ReceivePhoto(RedCast); draft.Trial.CancelPhoto(); draft.Trial.CancelPhoto();
            Expect(draft.Trial.Camera==null && !draft.Trial.CanPreview && draft.Writes==0,
                "cancel an unused draft without touching the display");
            draft.Trial.ReceivePhoto(RedCast); draft.Trial.Edit(TrialDesk.Warm);
            Expect(draft.Trial.Camera==null && draft.Trial.Draft.Same(TrialDesk.Warm),
                "manual editing invalidates the photo pair");
            foreach (var phase in new[]{Phase.Applying,Phase.Preview,Phase.Confirming}) {
                var cancel=BeginPhoto(phase!=Phase.Applying);
                if (phase==Phase.Confirming) {
                    cancel.Trial.ReceivePhoto(GrayPair);
                    cancel.Trial.Keep();
                }
                cancel.Trial.CancelPhoto(); cancel.Trial.CancelPhoto();
                if (phase!=Phase.Preview) cancel.Ack(RedTrim);
                FinishPhotoUndo(cancel);
            }
            var lost=BeginPhoto(false);
            lost.Trial.Interrupt();
            lost.Ack(RedTrim);
            Expect(lost.Trial.State==Phase.Unavailable && !lost.Trial.ReceivePhoto(GrayPair) &&
                lost.Stored.Previous.Same(TrialDesk.Start) && lost.Writes==1,
                "disconnect invalidates an in-flight preview and preserves the journal");
            var restored=new TrialDesk(lost.Record);
            restored.Open(RedTrim);
            Expect(!restored.Trial.ReceivePhoto(RedCast) && restored.Writes==0,
                "resolve an interrupted preview before starting another camera session");
            var failed=BeginPhoto();
            failed.Trial.ReceivePhoto(RedCast);
            failed.Finish(null);
            Expect(failed.Trial.State==Phase.Recovering && failed.Last==MonitorCommand.ReadRgb,
                "read back after a failed undo without repeating the write");
            failed.Ack(RedTrim);
            Expect(failed.Trial.State==Phase.Unavailable && failed.Writes==2 &&
                failed.Stored.Previous.Same(TrialDesk.Start) && failed.Stored.Saved==null,
                "unconfirmed restoration retains a manual recovery point");
            var external=BeginPhoto();
            external.Trial.ReceivePhoto(GrayPair); external.Trial.Keep();
            external.Ack(TrialDesk.Cool);
            Expect(external.Trial.State==Phase.Unavailable && external.Stored.Saved==null && external.Writes==1,
                "a changed monitor cannot be saved or overwritten despite a better photo");
            var stopped=BeginPhoto();
            stopped.Trial.ReceivePhoto(CloseMatch); stopped.Trial.Stop();
            stopped.Trial.Keep(); stopped.Trial.CancelPhoto(); stopped.Trial.Tick();
            Expect(!stopped.Trial.CanKeep && !stopped.Trial.ReceivePhoto(GrayPair) && stopped.Writes==1 &&
                stopped.Stored.Previous.Same(TrialDesk.Start),"no callbacks can write after disposal");
        }
    }
}
