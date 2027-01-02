using System;
using Comparison = LumaPair.ColorMatch.Comparison;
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
            PhotoRoundTests();
            PhotoSimulationTests();
            PhotoConsistencyTests();
            SequentialExposureTests();
            SequentialSimulationTests();
            PhotoConfirmationTests();
            PhotoRecoveryTests();
            PhotoOutcomeTests();
        }

        // Independent synthetic camera model. Simulate every one- and two-channel
        // cast, small common exposure changes, and three monitor response curves.
        // Only the two six-number readings enter the production comparison.
        static void PhotoSimulationTests()
        {
            var start=TrialDesk.Start;
            int[] original={start.Red,start.Green,start.Blue};
            foreach (int gray in new[]{48,80,120,160,185})
            for (int cast=1;cast<7;cast++)
            foreach (double exposure in new[]{0.95,1.0,1.05})
            foreach (double response in new[]{0.5,0.75,1.0}) {
                int[] before={gray,gray,gray,gray,gray,gray};
                for (int i=0;i<3;i++)
                    if ((cast & (1<<i))!=0) before[i+3]=(int)Math.Round(1.16*gray);
                var pair=new PhotoTrial();
                Expect(pair.Prepare(before,start) && pair.Start(start,pair.Proposal),
                    "a measurable simulated cast yields a preview");
                var draft=pair.Proposal;
                int[] gains={draft.Red,draft.Green,draft.Blue};
                int[] after=new int[6];
                for (int i=0;i<3;i++) {
                    double factor=Math.Pow((double)gains[i]/original[i],response);
                    after[i]=(int)Math.Round(gray*exposure,MidpointRounding.AwayFromZero);
                    after[i+3]=(int)Math.Round(before[i+3]*exposure*factor,MidpointRounding.AwayFromZero);
                }
                Expect(pair.Measure(after) && pair.Improved && !pair.Inconsistent,
                    "simulated correction at gray "+gray+", cast "+cast+", exposure "+exposure+", response "+response);
            }
        }

        static void PhotoConsistencyTests()
        {
            var first=ColorMatch.Photo(RedCast);
            Expect(first.ImprovedBy(ColorMatch.Photo(new[]{149,151,147,181,150,146})) &&
                first.ImprovedBy(ColorMatch.Photo(new[]{150,150,150,149,150,150})),
                "small reference noise and a near-neutral crossing remain acceptable");
            var dark=ColorMatch.Photo(new[]{40,40,40,43,40,40});
            Expect(!dark.ImprovedBy(ColorMatch.Photo(new[]{40,40,40,42,40,40})) &&
                dark.ImprovedBy(ColorMatch.Photo(new[]{40,40,40,40,40,40})) &&
                ColorMatch.Photo(new[]{40,40,40,41,40,40}).Suggest(TrialDesk.Start).Same(TrialDesk.Start),
                "one digital count in low light cannot drive or confirm a correction");

            RejectedPhoto(new[]{189,189,189,190,189,189},Comparison.Reference,"exposure rise");
            RejectedPhoto(new[]{120,120,120,122,120,120},Comparison.Reference,"exposure drop");
            RejectedPhoto(new[]{165,150,140,168,150,140},Comparison.Reference,"white balance shift");
            RejectedPhoto(new[]{158,150,150,200,150,150},Comparison.Reference,"only the reference changed");
            RejectedPhoto(new[]{150,150,150,166,166,166},Comparison.Target,"untouched channels became much brighter");
            RejectedPhoto(new[]{150,150,150,152,128,150},Comparison.Target,"untouched green channel darkened");
            RejectedPhoto(new[]{150,150,150,139,150,150},Comparison.Unchanged,"opposite cast");
            RejectedPhoto(new[]{150,150,150,150,159,141},Comparison.Unchanged,"unrelated new cast");
        }

        static void RejectedPhoto(int[] after,Comparison expected,string reason)
        {
            var desk=BeginPhoto();
            var trial=desk.Trial;
            var next=ColorMatch.Photo(after);
            bool inconsistent=expected!=Comparison.Unchanged;
            Expect(!trial.Camera.Before.ImprovedBy(next) && trial.Camera.Before.Comparable(next)!=inconsistent &&
                trial.Camera.Before.Compare(next,trial.Camera.From,trial.Camera.Proposal)==expected,
                "identify the failing frame without relaxing the original negative case: "+reason);
            // Exercise the final rollback with too little time to offer another
            // photo. Earlier failed checks can now retry inside the same preview.
            if (inconsistent) desk.Now+=81000;
            Expect(trial.ReceivePhoto(after) && trial.Camera.After.Difference<trial.Camera.Before.Difference &&
                trial.Camera.Inconsistent==inconsistent && !trial.Camera.Improved && !trial.CanKeep,
                "a better scalar score alone cannot enable Keep after "+reason);
            trial.Keep();
            FinishPhotoUndo(desk);
            ExpectCameraStage(trial,inconsistent ? "retake" : "unchanged",2);
        }

        static void SequentialExposureTests()
        {
            var first=ColorMatch.Photo(RedCast);
            var start=TrialDesk.Start;
            Func<int,int,int,ColorMatch> after=(r,g,b)=>ColorMatch.Photo(new[]{150,150,150,r,g,b});
            // The same physical correction with a brighter or darker second
            // capture. Green and blue are independent witnesses of re-metering.
            foreach (var next in new[]{after(191,164,164),after(202,171,171),after(155,131,131)}) {
                Expect(!first.Comparable(next) && !first.ImprovedBy(next) &&
                    first.Compare(next,start,RedTrim)==Comparison.Improved,
                    "bounded re-metering requires known gains and a consistent color response");
                Expect(first.Compare(next,start,TrialDesk.Warm)==Comparison.Target &&
                    first.Compare(next,start,start)==Comparison.Target &&
                    first.Compare(next,start,RgbBalance.With(start,44,48,40))==Comparison.Target,
                    "wrong gain direction, no change and absence of a fixed channel cannot explain exposure");
            }
            // One code beyond either end of the relative exposure range.
            RejectedPhoto(new[]{150,150,150,203,172,172},Comparison.Target,"too bright despite a plausible hue change");
            RejectedPhoto(new[]{150,150,150,154,130,130},Comparison.Target,"too dark despite a plausible hue change");
            RejectedPhoto(new[]{150,150,150,192,161,168},Comparison.Target,"inconsistent untouched channels");
            RejectedPhoto(new[]{150,150,150,181,164,164},Comparison.Target,"implausibly large monitor response");
            RejectedPhoto(new[]{153,150,150,211,164,164},Comparison.Reference,"reference accounts for too much improvement");
            var subtle=ColorMatch.Photo(new[]{150,150,150,162,150,150});
            var refOnly=ColorMatch.Photo(new[]{152,150,150,162,150,150});
            Expect(subtle.Compare(refOnly,start,subtle.Suggest(start))==Comparison.Reference,
                "a small reference-only drift cannot verify a small correction");

            // Two unequal software reductions and a single untouched anchor.
            // These are synthetic samples, not a device-specific calibration.
            var baseline=new[]{175,165,177,150,162,149};
            var software=new RgbLevels(98,95,100,100,100,100,5);
            foreach (int[] samples in new[]{new[]{175,165,177,165,169,166},new[]{175,165,177,131,134,132}}) {
                var pair=new PhotoTrial();
                Expect(pair.Prepare(baseline,software,true) &&
                    pair.Proposal.Same(RgbBalance.With(software,96,84,100)) &&
                    pair.Start(software,pair.Proposal) && pair.Measure(samples) &&
                    pair.Improved && !pair.Inconsistent && !pair.Before.ImprovedBy(pair.After),
                    "software gain verification tolerates a common exposure shift using the unchanged blue channel");
            }
            var initial=ColorMatch.Photo(baseline);
            var proposal=initial.Suggest(software);
            foreach (var wrong in new[]{new[]{175,165,177,158,169,166},new[]{175,165,177,173,173,166}}) {
                var next=ColorMatch.Photo(wrong);
                Expect(next.Difference<initial.Difference &&
                    initial.Compare(next,software,proposal)==Comparison.Target,
                    "a better score with the wrong balance of red and green attenuation is inconclusive");
            }
        }

        static void SequentialSimulationTests()
        {
            // Change only the metering of the target shot. Exercise all six
            // combinations of one or two attenuated channels, then run the
            // identical exposures with no correction and with the wrong one.
            var start=TrialDesk.Start;
            int[] original={start.Red,start.Green,start.Blue};
            foreach (int gray in new[]{80,120,160})
            for (int cast=1;cast<7;cast++)
            foreach (double exposure in new[]{0.80,1.24})
            foreach (double response in new[]{0.50,1.0}) {
                int[] before={gray,gray,gray,gray,gray,gray};
                for (int i=0;i<3;++i)
                    if ((cast & (1<<i))!=0) before[i+3]=(int)Math.Round(gray*1.16);
                var first=ColorMatch.Photo(before);
                var proposal=first.Suggest(start);
                int[] applied={proposal.Red,proposal.Green,proposal.Blue};
                foreach (string scenario in new[]{"correct","unchanged","opposite"}) {
                    var after=(int[])before.Clone();
                    for (int i=0;i<3;++i) {
                        double factor=1;
                        if (scenario=="correct") factor=Math.Pow((double)applied[i]/original[i],response);
                        if (scenario=="opposite" && applied[i]==original[i]) factor=0.90;
                        // A common multiplier in linear light, then sRGB encoding.
                        double code=(before[i+3]*factor+0.055*255)*Math.Pow(exposure,1/2.4)-0.055*255;
                        after[i+3]=(int)Math.Round(code,MidpointRounding.AwayFromZero);
                    }
                    var next=ColorMatch.Photo(after);
                    Expect(next!=null && (first.Compare(next,start,proposal)==Comparison.Improved)==(scenario=="correct"),
                        "sequential "+scenario+" gray "+gray+" cast "+cast+" exposure "+exposure+" response "+response);
                }
            }
        }

        static void ExpectCameraStage(RgbTrial trial,string stage,int round,int seconds=0)
        {
            string wire=String.Format(System.Globalization.CultureInfo.InvariantCulture,
                "{0} {1} {2}",stage,round,seconds);
            Expect(trial.CameraStage==stage && trial.PhoneStage()==wire,"editor and phone agree on "+wire);
        }

        static void PhotoRoundTests()
        {
            var desk=new TrialDesk();
            var t=desk.Trial;
            desk.Open();
            Expect(t.PhoneStage()=="base 1 0" && !t.ReceiveRound(RedCast,0) &&
                t.ReceiveRound(RedCast,1) && t.PhoneStage()=="review 1 0" &&
                !t.ReceiveRound(CloseMatch,1) && desk.Writes==0,"first receipt cannot change a display");
            t.Preview();
            Expect(t.PhoneStage()=="wait 1 0" && !t.ReceiveRound(CloseMatch,1),"wait until hardware acknowledges");
            desk.Ack(RedTrim);
            Expect(t.CameraStage=="preview" && t.PhoneStage()=="preview 2 90" && !t.ReceiveRound(CloseMatch,1) &&
                !t.CanKeep,"a stale first photo cannot confirm a preview");
            desk.Now+=5000;
            Expect(t.ReceiveRound(CloseMatch,2) && t.CameraStage=="confirm" && t.PhoneStage()=="confirm 2 85" &&
                !t.ReceiveRound(CloseMatch,2) && desk.Stores==1,"only the PC can save a second measurement");
            t.Keep();
            ExpectCameraStage(t,"wait",2);
            desk.Ack(RedTrim);
            ExpectCameraStage(t,"saved",2);
            t.CancelPhoto();
            Expect(t.PhoneStage()=="base 3 0" && !t.ReceiveRound(RedCast,2) &&
                t.ReceiveRound(GrayPair,3) && t.PhoneStage()=="matched 3 0","starting again invalidates older photos");
            t.CancelPhoto();
            Expect(t.PhoneStage()=="base 4 0" && !t.ReceiveRound(RedCast,3),"unused suggestions expire too");
            t.Stop();
            Expect(t.CameraStage==null && t.PhoneStage()==null,"closed sessions do not report sample status");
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
                Expect(trial.State==Phase.Preview && trial.Remaining==90 && !trial.CanKeep,
                    "the 90 seconds begin at write confirmation");
            }
            return desk;
        }

        static void FinishPhotoUndo(TrialDesk desk)
        {
            var trial=desk.Trial;
            Expect(trial.State==Phase.Reverting && desk.Writes==2 && desk.Last.ExpectedRgb.Same(RedTrim) &&
                desk.Last.TargetRgb.Same(TrialDesk.Start) && !trial.ReceivePhoto(CloseMatch) && !trial.CanKeep,
                "guarded undo cannot be reversed by a late sample");
            ExpectCameraStage(trial,"wait",trial.Round);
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
                !trial.ReceivePhoto(GrayPair) && trial.Remaining==72 && desk.Requests==2 && desk.Stored.Saved==null,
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
            ExpectCameraStage(noChange.Trial,"unchanged",2);
            var expired=BeginPhoto();
            expired.Now+=89999;
            expired.Trial.Tick();
            Expect(expired.Trial.Remaining==1 && expired.Writes==1,"one millisecond before photo timeout");
            ExpectCameraStage(expired.Trial,"preview",2,1);
            ++expired.Now;
            Expect(!expired.Trial.ReceivePhoto(GrayPair) && !expired.Trial.CanKeep,
                "expired evidence cannot be accepted even before the timer ticks");
            ExpectCameraStage(expired.Trial,"wait",2);
            expired.Trial.Tick(); expired.Trial.Tick();
            FinishPhotoUndo(expired);
            ExpectCameraStage(expired.Trial,"timeout",2);
            var late=BeginPhoto();
            late.Now+=89999;
            late.Trial.ReceivePhoto(GrayPair); late.Trial.Keep();
            ++late.Now;
            late.Ack(RedTrim);
            FinishPhotoUndo(late);
            ExpectCameraStage(late.Trial,"missed",2);
        }

        static void PhotoOutcomeTests()
        {
            var blocked=new TrialDesk();
            blocked.Open();
            ExpectCameraStage(blocked.Trial,"base",1);
            blocked.Trial.ReceivePhoto(RedCast);
            ExpectCameraStage(blocked.Trial,"review",1);
            blocked.FailSave=true;
            blocked.Trial.Preview();
            ExpectCameraStage(blocked.Trial,"savefailed",1);
            Expect(blocked.Writes==0 && blocked.Record==null && !blocked.Trial.CanPreview,
                "failed recovery journal prevents the preview write");
            blocked.Trial.CancelPhoto();
            ExpectCameraStage(blocked.Trial,"base",2);
            blocked.Trial.ReceiveRound(GrayPair,2);
            ExpectCameraStage(blocked.Trial,"matched",2);

            var rejected=BeginPhoto(false);
            rejected.Finish(null);
            ExpectCameraStage(rejected.Trial,"wait",1);
            rejected.Ack(TrialDesk.Start);
            ExpectCameraStage(rejected.Trial,"notapplied",1);
            Expect(rejected.Writes==1 && rejected.Stored.Previous==null,"no blind restore after a failed SET");

            var lostAck=BeginPhoto(false);
            lostAck.Finish(null);
            lostAck.Ack(RedTrim);
            FinishPhotoUndo(lostAck);
            ExpectCameraStage(lostAck.Trial,"notapplied",1);

            var discarded=BeginPhoto();
            discarded.Trial.ReceivePhoto(CloseMatch);
            discarded.Trial.Revert();
            FinishPhotoUndo(discarded);
            ExpectCameraStage(discarded.Trial,"reverted",2);
            discarded.Trial.CancelPhoto();
            ExpectCameraStage(discarded.Trial,"base",3);
            discarded.Trial.ReceiveRound(RedCast,3);
            ExpectCameraStage(discarded.Trial,"review",3);

            foreach (bool keep in new[]{true,false}) {
                var missed=BeginPhoto();
                missed.Trial.ReceivePhoto(GrayPair);
                missed.Now+=90000;
                if (keep) missed.Trial.Keep();
                else missed.Trial.Tick();
                FinishPhotoUndo(missed);
                ExpectCameraStage(missed.Trial,"missed",2);
            }

            var unsaved=BeginPhoto();
            unsaved.Trial.ReceivePhoto(CloseMatch);
            unsaved.Trial.Keep();
            unsaved.FailSave=true;
            unsaved.Ack(RedTrim);
            unsaved.FailSave=false;
            FinishPhotoUndo(unsaved);
            ExpectCameraStage(unsaved.Trial,"savefailed",2);

            var cleanup=BeginPhoto();
            cleanup.Trial.Revert();
            cleanup.FailSave=true;
            cleanup.Ack(TrialDesk.Start);
            ExpectCameraStage(cleanup.Trial,"savefailed",2);
            Expect(cleanup.Stored.Previous.Same(TrialDesk.Start),"failed cleanup retains the recovery journal");
            cleanup.FailSave=false;
            cleanup.Open();
            ExpectCameraStage(cleanup.Trial,"base",3);

            var reset=BeginPhoto();
            reset.Trial.ReceivePhoto(CloseMatch);
            reset.Trial.Keep();
            reset.Ack(TrialDesk.Start);
            ExpectCameraStage(reset.Trial,"verifyfailed",2);
            Expect(reset.Writes==1 && reset.Stored.Saved==null && reset.Stored.Previous==null,
                "monitor already reverted before Keep, no extra write");

            var readFailed=BeginPhoto();
            readFailed.Trial.ReceivePhoto(CloseMatch);
            readFailed.Trial.Keep();
            readFailed.Finish(null);
            ExpectCameraStage(readFailed.Trial,"wait",2);
            readFailed.Finish(null);
            ExpectCameraStage(readFailed.Trial,"wait",2);
            readFailed.Ack(TrialDesk.Start);
            ExpectCameraStage(readFailed.Trial,"verifyfailed",2);
            Expect(readFailed.Writes==2 && readFailed.Stored.Saved==null,
                "failed Keep read and lost restore acknowledgement require a verified recovery");

            var interrupted=BeginPhoto();
            interrupted.Trial.ReceivePhoto(CloseMatch);
            interrupted.Trial.Keep();
            interrupted.Trial.Interrupt();
            interrupted.Ack(RedTrim);
            ExpectCameraStage(interrupted.Trial,"check",2);
            Expect(interrupted.Stored.Saved==null && interrupted.Stored.Previous.Same(TrialDesk.Start),
                "interrupted confirmation cannot be saved by a late callback");

            var unknown=BeginPhoto();
            unknown.Trial.ReceivePhoto(CloseMatch);
            unknown.Trial.Keep();
            unknown.Finish(new MonitorReply { Rgb=TrialDesk.Start, Confirmed=true });
            ExpectCameraStage(unknown.Trial,"check",2);
            Expect(unknown.Stored.Previous.Same(TrialDesk.Start) && unknown.Stored.Saved==null,
                "a write acknowledgement cannot substitute for a read of the previous gains");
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
                ExpectCameraStage(cancel.Trial,"base",3);
                Expect(cancel.Trial.Camera==null && !cancel.Trial.ReceiveRound(GrayPair,2),
                    "ended session cannot receive late samples from "+phase);
            }
            var lost=BeginPhoto(false);
            lost.Trial.Interrupt();
            lost.Ack(RedTrim);
            ExpectCameraStage(lost.Trial,"check",1);
            Expect(lost.Trial.State==Phase.Unavailable && !lost.Trial.ReceivePhoto(GrayPair) &&
                lost.Stored.Previous.Same(TrialDesk.Start) && lost.Writes==1,
                "disconnect invalidates an in-flight preview and preserves the journal");
            var restored=new TrialDesk(lost.Record);
            restored.Open(RedTrim);
            ExpectCameraStage(restored.Trial,"check",1);
            Expect(!restored.Trial.ReceivePhoto(RedCast) && restored.Writes==0,
                "resolve an interrupted preview before starting another camera session");
            var failed=BeginPhoto();
            failed.Trial.ReceivePhoto(RedCast);
            failed.Finish(null);
            Expect(failed.Trial.State==Phase.Recovering && failed.Last==MonitorCommand.ReadRgb,
                "read back after a failed undo without repeating the write");
            failed.Ack(RedTrim);
            ExpectCameraStage(failed.Trial,"check",2);
            Expect(failed.Trial.State==Phase.Unavailable && failed.Writes==2 &&
                failed.Stored.Previous.Same(TrialDesk.Start) && failed.Stored.Saved==null,
                "unconfirmed restoration retains a manual recovery point");
            var external=BeginPhoto();
            external.Trial.ReceivePhoto(GrayPair); external.Trial.Keep();
            external.Ack(TrialDesk.Cool);
            ExpectCameraStage(external.Trial,"check",2);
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
