using System;

namespace LumaPair
{
    // No hardware access from the dispatcher. The host routes these commands
    // through the same cancellable worker as the screen map. Clock is monotonic.
    internal sealed class RgbTrial
    {
        internal enum Phase { Unavailable, Reading, Ready, Applying, Preview, Confirming, Reverting, Recovering, ChangingMode }
        internal const int Seconds=20;
        internal const int PhotoSeconds=90;
        readonly string id;
        readonly Func<long> clock;
        readonly Func<string,string> load;
        readonly Action<string,string> store;
        readonly Action<MonitorCommand,Func<bool>,Action<MonitorReply>> send;
        readonly Action changed;
        readonly bool customSupported;
        readonly WindowsBalance windows;
        readonly Func<bool> currentLayout;
        internal bool Software { get { return windows!=null && windows.Active; } }
        bool modeBlocked;
        internal bool ModeRestoreFailed { get; private set; }
        internal bool NeedsCustomPreset { get { return customSupported && !Software && Current!=null &&
            (Current.Preset==5 || Current.Preset==11); } }
        internal Phase State { get; private set; }
        internal RgbLevels Current { get; private set; }
        internal RgbLevels Draft { get; private set; }
        internal RgbHistory History { get; private set; }
        internal PhotoTrial Camera { get; private set; }
        bool photoCancelled;
        string cameraOutcome;
        int round;
        internal int Round { get { return round; } }
        internal string Message { get; private set; }
        internal bool Closing { get; private set; }
        internal bool Busy { get { return State!=Phase.Ready && State!=Phase.Unavailable && State!=Phase.Preview; } }
        internal bool CanPreview { get { return !disposed && !Closing && State==Phase.Ready &&
            (Camera==null || !Camera.Started) && RgbBalance.Visible(Draft) && !Current.Same(Draft); } }
        internal bool CanKeep { get { return !disposed && !Closing && State==Phase.Preview && Remaining>0 &&
            (Camera==null || (!photoCancelled && Camera.Improved)); } }
        internal int Remaining { get { return (int)Math.Max(0,(deadline-clock()+999)/1000); } }
        volatile int sequence;
        long deadline;
        string key;
        bool disposed,interrupted;

        internal RgbTrial(string id, Func<long> clock, Func<string,string> load, Action<string,string> store,
            Action<MonitorCommand,Func<bool>,Action<MonitorReply>> send, Action changed,int firstRound=1,
            bool customSupported=false,WindowsBalance windows=null,Func<bool> currentLayout=null)
        {
            round=firstRound;
            this.customSupported=customSupported;
            this.windows=windows;
            this.currentLayout=currentLayout;
            this.id=id; this.clock=clock; this.load=load; this.store=store;
            this.send=send; this.changed=changed;
            Message="";
        }

        void Set(Phase phase, string message)
        {
            State=phase;
            if (phase==Phase.Ready && Camera!=null && Camera.Started) Draft=Current;
            Message=message;
            changed();
        }

        void Issue(Phase phase, MonitorCommand command, Action<MonitorReply> receive)
        {
            if (disposed) return;
            if (command==null) { Failed(); return; }
            int ticket=++sequence;
            Set(phase,phase==Phase.Reverting ? L.Text("Reverting…") :
                phase==Phase.ChangingMode ? L.Text("Switching color mode…") : L.Text("Checking…"));
            if (ticket!=sequence) return;
            Action<MonitorReply> done=reply=>{
                if (ticket!=sequence) return;
                ++sequence; // discard stale or duplicate completions
                receive(reply);
            };
            if (windows==null) send(command,()=>ticket!=sequence,done);
            else windows.Send(phase,command,()=>ticket!=sequence,done,send);
        }

        internal void Read(Action ready=null)
        {
            if (disposed || Closing || Busy || State==Phase.Preview) return;
            interrupted=false;
            ForgetPhoto();
            ReadCurrent(ready);
        }

        // Changing the monitor's preset is a distinct, explicit local action.
        // Its own gains become the baseline. Never reuse a proposal or the
        // recovery record from the other preset, even after a lost reply.
        internal void ChangePreset(int preset,Action ready=null)
        {
            if (windows!=null || !customSupported || disposed || Closing || State!=Phase.Ready ||
                History==null || History.Previous!=null) return;
            var command=MonitorCommand.ChangeColorPreset(Current,preset);
            if (command==null) return;
            if (Camera==null) ++round;
            ForgetPhoto();
            modeBlocked=false;
            ModeRestoreFailed=false;
            Issue(Phase.ChangingMode,command,reply=>{
                // Read through the normal monitor path even on an error.
                // Never repeat the SET if its acknowledgement was lost.
                ReadCurrent(ready,preset);
            });
        }

        // Invoked from the local camera action only. Never start a session
        // from a state change, an incoming photo or a late worker response.
        internal void PrepareCamera(Action ready)
        {
            if (disposed || Closing || State!=Phase.Ready || Camera!=null ||
                History==null || History.Previous!=null || ready==null) return;
            if (!customSupported) { ready(); return; }
            Read(delegate {
                if (CameraStage=="base" && (Software || Current.Preset==12)) ready();
            });
        }

        void ReadCurrent(Action ready,int requested=-1)
        {
            Issue(Phase.Reading,MonitorCommand.ReadRgb,reply=>{
                if (reply==null || reply.Confirmed) {
                    Set(Phase.Unavailable,Software ? L.Text(WindowsBalance.Error) :
                        L.Text("Could not access screens. Click Refresh."));
                    return;
                }
                if (!RgbBalance.Visible(reply.Rgb)) {
                    Set(Phase.Unavailable,L.Text("No RGB controls available. Check DDC/CI and the monitor’s custom color mode."));
                    return;
                }
                var previous=Current;
                Current=Draft=reply.Rgb;
                if (requested>=0) {
                    modeBlocked=requested==12 && Current.Preset!=12;
                    ModeRestoreFailed=requested!=12 && Current.Preset!=requested;
                } else {
                    if (!NeedsCustomPreset || previous==null || previous.Preset!=Current.Preset) modeBlocked=false;
                    ModeRestoreFailed=false;
                }
                History=null;
                try {
                    key=(Software ? "GPU." : "")+RgbHistory.Key(id,Current);
                    History=RgbHistory.Decode(load(key),Current);
                    if (!Software && History.Applied!=null) throw new System.IO.InvalidDataException();
                    if (Software && !WindowsBalance.Recognized(Current,History)) {
                        History=null;
                        Set(Phase.Unavailable,L.Text(WindowsBalance.Error));
                        return;
                    }
                    if (History.Previous!=null && (Current.Same(History.Previous) ||
                        (Software && (!Current.Same(History.Applied) || Current.Same(History.Saved))))) {
                        var cleared=new RgbHistory(History.Original,History.Saved,null);
                        store(key,cleared.Encode());
                        History=cleared;
                    }
                } catch (Exception) {
                    Set(Phase.Unavailable,L.Text("Could not save settings to your Windows profile."));
                    return;
                }
                Set(Phase.Ready,History.Previous!=null ?
                    L.Text("A previous preview was interrupted. Check the values or restore the previous RGB settings.") :
                    L.Text("Choose a preset or adjust the channels. Preview changes before saving."));
                if (ready!=null && !disposed && !Closing && History.Previous==null) ready();
            });
        }

        internal void Edit(RgbLevels next)
        {
            if (disposed || Closing || State!=Phase.Ready || next==null || !next.Valid || !Current.Compatible(next)) return;
            ForgetPhoto();
            Draft=Software ? WindowsBalance.Limit(next) : next;
            Message=History.Previous!=null ?
                L.Text("A previous preview was interrupted. Check the values or restore the previous RGB settings.") :
                L.Text("Choose a preset or adjust the channels. Preview changes before saving.");
            changed();
        }

        void ForgetPhoto()
        {
            if (Camera!=null) ++round;
            Camera=null;
            cameraOutcome=null;
            photoCancelled=false;
        }

        // The editor and the phone share the same outcome. A saved match
        // requires both a fresh read and a successful profile write. Report
        // a rollback reason only after the original gains are confirmed.
        internal string CameraStage
        {
            get {
                if (Closing || disposed) return null;
                if (State==Phase.Reading) return "wait";
                if (State==Phase.Unavailable || History==null || History.Previous!=null) return "check";
                if (State==Phase.Ready) {
                    if (ModeRestoreFailed) return "check";
                    if (NeedsCustomPreset) return modeBlocked ? "locked" : "unlock";
                    if (modeBlocked) return "check";
                    if (Camera==null) return "base";
                    if (!Camera.Started) return Camera.Before.IsClose ? "matched" : CanPreview ? "review" : "limited";
                    return cameraOutcome ?? "check";
                }
                if (State==Phase.Preview && Camera!=null && !photoCancelled && Remaining>0)
                    return Camera.Improved ? "confirm" : (Camera.RetryStage ?? "preview");
                return "wait";
            }
        }

        // Only the dispatcher reads or advances the round. A late measurement
        // must not cross a hardware change or a local restart. No monitor
        // identifiers, gains, samples or network details go in this response.
        internal string PhoneStage()
        {
            string stage=CameraStage;
            if (stage==null) return null;
            int seconds=0;
            if (stage=="preview" || stage=="confirm" || stage=="retryref" || stage=="retrytarget") {
                seconds=Remaining;
                if (seconds==0) stage="wait";
            }
            return String.Format(System.Globalization.CultureInfo.InvariantCulture,
                "{0} {1} {2}",stage,round,seconds);
        }

        internal bool ReceiveRound(int[] samples,int expectedRound)
        {
            return round==expectedRound && ReceivePhoto(samples);
        }

        // A phone supplies two samples only. Starting a preview and keeping a
        // result are separate local actions in the Windows editor.
        internal bool ReceivePhoto(int[] samples)
        {
            if (disposed || Closing || History==null || History.Previous!=null ||
                NeedsCustomPreset || modeBlocked || ModeRestoreFailed) return false;
            if (State==Phase.Ready && Camera==null) {
                var pair=new PhotoTrial();
                if (!pair.Prepare(samples,Current,Software)) {
                    Set(Phase.Ready,L.Text("Check the lighting and retake the photos."));
                    return false;
                }
                photoCancelled=false;
                Camera=pair;
                Draft=pair.Proposal;
                Set(Phase.Ready,pair.Before.IsClose ? L.Text("No adjustment needed at this precision.") :
                    CanPreview ? L.Text("Review the RGB suggestion on this PC before previewing.") :
                    L.Text("The colors differ, but this screen cannot apply the suggested RGB adjustment."));
                return true;
            }
            if (State!=Phase.Preview || Camera==null || photoCancelled || Remaining==0 ||
                !Camera.Measure(samples)) return false;
            if (Camera.Improved) changed();
            else if (Remaining>=15 && round<Int32.MaxValue && Camera.RetryMeasurement()) {
                // Reopen the measurement, never the hardware preview. A late
                // POST from the previous attempt cannot confirm these colors.
                ++round;
                changed();
            }
            else RollBack(Camera.Inconsistent ? "retake" : "unchanged");
            return true;
        }

        internal void CancelPhoto()
        {
            if (disposed || Camera==null) return;
            photoCancelled=true;
            if (State==Phase.Preview || (Software && State==Phase.Confirming)) RollBack();
            else if (State==Phase.Ready || State==Phase.Unavailable) {
                ForgetPhoto();
                if (State==Phase.Ready) Edit(Current);
            }
        }

        bool Persist(RgbHistory value)
        {
            try { store(key,value.Encode()); return true; }
            catch (Exception) { return false; }
        }

        internal void Preview()
        {
            if (disposed || !CanPreview || (currentLayout!=null && !currentLayout())) return;
            if (Camera!=null && !Camera.Start(Current,Draft)) return;
            // Crash/interruption recovery only. Never write anything on reconnect.
            if (!Persist(new RgbHistory(History.Original,History.Saved,History.Previous ?? Current,History.Applied))) {
                if (Camera!=null) cameraOutcome="savefailed";
                Set(Phase.Ready,L.Text("Could not save settings to your Windows profile."));
                return;
            }
            Issue(Phase.Applying,MonitorCommand.ChangeRgb(Current,Draft),reply=>{
                if (reply==null || !reply.Confirmed || !Draft.Same(reply.Rgb) ||
                    (Software && !windows.Owns(Current,Draft))) { Recover(); return; }
                deadline=clock()+(Camera==null ? Seconds : PhotoSeconds)*1000;
                if (Software && !Persist(new RgbHistory(History.Original,History.Saved,
                    History.Previous ?? Current,Draft))) { RollBack("savefailed"); return; }
                if (Camera!=null) ++round;
                if (Closing || interrupted || (Camera!=null && photoCancelled)) RollBack();
                else if (Remaining==0) Expire();
                else Set(Phase.Preview,"");
            });
        }

        // Save only a fresh read of the exact three-channel preview. A change via
        // the OSD, a late confirmation or closing the dialog cannot commit it.
        internal void Keep()
        {
            if (State!=Phase.Preview || Closing || disposed) return;
            if (Remaining==0) { Expire(); return; }
            if (!CanKeep || (currentLayout!=null && !currentLayout())) return;
            Issue(Phase.Confirming,MonitorCommand.ReadRgb,reply=>{
                if (reply==null || reply.Confirmed || !Draft.Same(reply.Rgb)) {
                    if (reply!=null && !reply.Confirmed && Current.Same(reply.Rgb)) Restored("verifyfailed");
                    else if (reply==null) RollBack("verifyfailed");
                    else {
                        if (Software) windows.Release();
                        Set(Phase.Unavailable,L.Text("The monitor settings changed. Refresh before trying again."));
                    }
                    return;
                }
                // The display event can reach the worker after the read and
                // before this callback, while the new inventory is still pending.
                if (Closing || interrupted || (currentLayout!=null && !currentLayout()) ||
                    (Camera!=null && photoCancelled)) { RollBack(); return; }
                if (Remaining==0) { Expire(); return; }
                if (Software && !windows.Owns(Current,Draft)) { Failed(); return; }
                var saved=new RgbHistory(History.Original,Draft,null);
                bool committed=Persist(saved);
                // The registry write can outlast the trial or overlap a
                // display notification. Reinstate recovery before undoing
                // the preview. A disconnect can also interrupt the undo.
                if (!committed || Remaining==0 || (currentLayout!=null && !currentLayout())) {
                    var pending=new RgbHistory(History.Original,History.Saved,History.Previous ?? Current,
                        Software ? Draft : null);
                    if (!committed || !Persist(pending)) {
                        // SetValue can succeed before Flush fails. Repair only
                        // our exact cancelled commit, once, before guarded undo.
                        try { if (load(key)==saved.Encode()) Persist(pending); }
                        catch (Exception) { } // A read failure must not prevent undo.
                        RollBack("savefailed");
                    }
                    else if (Remaining==0) Expire();
                    else RollBack("verifyfailed");
                    return;
                }
                if (Software) windows.Release();
                Current=Draft;
                History=saved;
                if (Camera!=null) cameraOutcome="saved";
                Set(Phase.Ready,L.Text("RGB balance saved for this monitor."));
            });
        }

        internal void Tick()
        {
            if (!disposed && (State==Phase.Preview || (Software && State==Phase.Confirming)) &&
                Remaining==0) Expire();
        }

        void Expire()
        {
            RollBack(Camera!=null && Camera.Improved ? "missed" : "timeout");
        }

        internal void Revert()
        {
            if (!disposed && State==Phase.Preview) RollBack();
        }

        void RollBack(string reason="reverted")
        {
            Issue(Phase.Reverting,MonitorCommand.RestoreRgb(Draft,Current),reply=>{
                if (reply!=null && reply.Confirmed && Current.Same(reply.Rgb)) Restored(reason);
                else Issue(Phase.Recovering,MonitorCommand.ReadRgb,r=>{
                    if (r!=null && !r.Confirmed && Current.Same(r.Rgb)) Restored(reason);
                    else Failed();
                });
            });
        }

        // If a driver times out after a write, first find out what the device
        // actually kept. Never issue a blind restore over unknown external edits.
        void Recover()
        {
            Issue(Phase.Recovering,MonitorCommand.ReadRgb,reply=>{
                if (reply==null || reply.Confirmed) { Failed(); return; }
                if (Current.Same(reply.Rgb)) Restored("notapplied");
                else if (Draft.Same(reply.Rgb) && (!Software || windows.Owns(Current,Draft))) RollBack("notapplied");
                else Failed();
            });
        }

        void Restored(string reason)
        {
            if (Software) windows.Release();
            if (!Persist(History)) reason="savefailed";
            if (interrupted) {
                Set(Phase.Unavailable,L.Text("Preview unavailable. Enable LumaPair and wake both screens."));
                return;
            }
            // Losing the QR session during a write can finish here long after
            // CancelPhoto returned. Discard that session only after verifying
            // the original values, or it would block the next PrepareCamera.
            if (Camera!=null && photoCancelled) {
                Draft=Current;
                ForgetPhoto();
            } else if (Camera!=null) cameraOutcome=reason;
            Set(Phase.Ready,reason=="savefailed" ? L.Text("Could not save settings to your Windows profile.") :
                reason=="notapplied" && Software ? L.Text(WindowsBalance.Error) :
                reason=="notapplied" ? L.Text("Preview not applied. Select a custom RGB mode in the monitor menu and click Refresh.") :
                L.Text("Preview ended. Previous values restored."));
        }

        void Failed()
        {
            Set(Phase.Unavailable,L.Text("Check the monitor. Could not confirm the previous RGB values."));
        }

        internal void Interrupt(bool layoutOnly=false)
        {
            if (disposed || State==Phase.Unavailable) return;
            if (Software) {
                interrupted=true;
                // A topology update can invalidate the editor while the
                // original output still exists. Let its guarded undo finish.
                if (State==Phase.Reverting) return;
                if (windows.Owns(Current,Draft)) { RollBack(); return; }
            } else if (layoutOnly) {
                // The chart moved but the same DDC output is still available.
                // Finish any in-flight SET or read before the guarded restore.
                // A later disconnect still cancels the outstanding operation.
                interrupted=true;
                if (State==Phase.Preview) { RollBack(); return; }
                if (State==Phase.Applying || State==Phase.Confirming ||
                    State==Phase.Reverting || State==Phase.Recovering) return;
            }
            ++sequence;
            if (Software) windows.Abort();
            if (State==Phase.Ready || State==Phase.Reading)
                Set(Phase.Unavailable,L.Text("Preview unavailable. Enable LumaPair and wake both screens."));
            else Failed();
        }

        // Let an in-flight write finish before asking the worker to undo it.
        // An OS shutdown or physical disconnect leaves the journal intact.
        internal bool RequestClose()
        {
            if (disposed) return true;
            Closing=true;
            if (State==Phase.Reading) Interrupt();
            if (State==Phase.Preview || (Software && State==Phase.Confirming)) RollBack();
            return !Busy;
        }

        internal void Stop()
        {
            if (disposed) return;
            disposed=true;
            ++sequence;
            if (windows!=null) windows.Abort();
        }
    }
}
