using System;

namespace LumaPair
{
    // No hardware access from the dispatcher. The host routes these commands
    // through the same cancellable worker as the screen map. Clock is monotonic.
    internal sealed class RgbTrial
    {
        internal enum Phase { Unavailable, Reading, Ready, Applying, Preview, Confirming, Reverting, Recovering }
        internal const int Seconds=20;
        internal const int PhotoSeconds=45;
        readonly string id;
        readonly Func<long> clock;
        readonly Func<string,string> load;
        readonly Action<string,string> store;
        readonly Action<MonitorCommand,Func<bool>,Action<MonitorReply>> send;
        readonly Action changed;
        internal Phase State { get; private set; }
        internal RgbLevels Current { get; private set; }
        internal RgbLevels Draft { get; private set; }
        internal RgbHistory History { get; private set; }
        internal PhotoTrial Camera { get; private set; }
        bool photoCancelled;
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
        bool disposed;

        internal RgbTrial(string id, Func<long> clock, Func<string,string> load, Action<string,string> store,
            Action<MonitorCommand,Func<bool>,Action<MonitorReply>> send, Action changed)
        {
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
            Set(phase,phase==Phase.Reverting ? L.Text("Reverting…") : L.Text("Checking…"));
            if (ticket!=sequence) return;
            send(command,()=>ticket!=sequence,reply=>{
                if (ticket!=sequence) return;
                ++sequence; // discard stale or duplicate completions
                receive(reply);
            });
        }

        internal void Read()
        {
            if (disposed || Closing || Busy || State==Phase.Preview) return;
            Camera=null;
            Issue(Phase.Reading,MonitorCommand.ReadRgb,reply=>{
                if (reply==null || reply.Confirmed) {
                    Set(Phase.Unavailable,L.Text("Could not access screens. Click Refresh."));
                    return;
                }
                if (!RgbBalance.Visible(reply.Rgb)) {
                    Set(Phase.Unavailable,L.Text("No RGB controls available. Check DDC/CI and the monitor’s custom color mode."));
                    return;
                }
                Current=Draft=reply.Rgb;
                try {
                    key=RgbHistory.Key(id,Current);
                    History=RgbHistory.Decode(load(key),Current);
                    if (History.Previous!=null && Current.Same(History.Previous)) {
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
            });
        }

        internal void Edit(RgbLevels next)
        {
            if (disposed || Closing || State!=Phase.Ready || next==null || !next.Valid || !Current.Compatible(next)) return;
            Camera=null;
            Draft=next;
            Message=History.Previous!=null ?
                L.Text("A previous preview was interrupted. Check the values or restore the previous RGB settings.") :
                L.Text("Choose a preset or adjust the channels. Preview changes before saving.");
            changed();
        }

        // A phone supplies two samples only. Starting a preview and keeping a
        // result are separate local actions in the Windows editor.
        internal bool ReceivePhoto(int[] samples)
        {
            if (disposed || Closing || History==null || History.Previous!=null) return false;
            if (State==Phase.Ready && Camera==null) {
                var pair=new PhotoTrial();
                if (!pair.Prepare(samples,Current)) {
                    Set(Phase.Ready,L.Text("Retake the photo. Check the lighting and include both frames."));
                    return false;
                }
                photoCancelled=false;
                Camera=pair;
                Draft=pair.Proposal;
                Set(Phase.Ready,CanPreview ? L.Text("Review the RGB suggestion on this PC before previewing.") :
                    L.Text("No adjustment needed at this precision."));
                return true;
            }
            if (State!=Phase.Preview || Camera==null || photoCancelled || Remaining==0 ||
                !Camera.Measure(samples)) return false;
            if (Camera.Improved) changed();
            else RollBack();
            return true;
        }

        internal void CancelPhoto()
        {
            if (disposed || Camera==null) return;
            photoCancelled=true;
            if (State==Phase.Preview) RollBack();
            else if (State==Phase.Ready || State==Phase.Unavailable) {
                Camera=null;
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
            if (disposed || !CanPreview) return;
            if (Camera!=null && !Camera.Start(Current,Draft)) return;
            // Crash/interruption recovery only. Never write anything on reconnect.
            if (!Persist(new RgbHistory(History.Original,History.Saved,History.Previous ?? Current))) {
                Set(Phase.Ready,L.Text("Could not save settings to your Windows profile."));
                return;
            }
            Issue(Phase.Applying,MonitorCommand.ChangeRgb(Current,Draft),reply=>{
                if (reply==null || !reply.Confirmed || !Draft.Same(reply.Rgb)) { Recover(); return; }
                deadline=clock()+(Camera==null ? Seconds : PhotoSeconds)*1000;
                if (Closing || (Camera!=null && photoCancelled)) RollBack();
                else Set(Phase.Preview,"");
            });
        }

        // Save only a fresh read of the exact three-channel preview. A change via
        // the OSD, a late confirmation or closing the dialog cannot commit it.
        internal void Keep()
        {
            if (State!=Phase.Preview || Closing || disposed) return;
            if (Remaining==0) { RollBack(); return; }
            if (!CanKeep) return;
            Issue(Phase.Confirming,MonitorCommand.ReadRgb,reply=>{
                if (reply==null || reply.Confirmed || !Draft.Same(reply.Rgb)) {
                    if (reply!=null && Current.Same(reply.Rgb)) Restored(false);
                    else if (reply==null) RollBack();
                    else Set(Phase.Unavailable,L.Text("The monitor settings changed. Refresh before trying again."));
                    return;
                }
                if (Closing || Remaining==0 || (Camera!=null && photoCancelled)) { RollBack(); return; }
                var saved=new RgbHistory(History.Original,Draft,null);
                if (!Persist(saved)) { RollBack(true); return; }
                Current=Draft;
                History=saved;
                Set(Phase.Ready,L.Text("RGB balance saved for this monitor."));
            });
        }

        internal void Tick()
        {
            if (!disposed && State==Phase.Preview && Remaining==0) RollBack();
        }

        internal void Revert()
        {
            if (!disposed && State==Phase.Preview) RollBack();
        }

        void RollBack(bool saveFailed=false)
        {
            Issue(Phase.Reverting,MonitorCommand.RestoreRgb(Draft,Current),reply=>{
                if (reply!=null && reply.Confirmed && Current.Same(reply.Rgb)) Restored(saveFailed);
                else Issue(Phase.Recovering,MonitorCommand.ReadRgb,r=>{
                    if (r!=null && !r.Confirmed && Current.Same(r.Rgb)) Restored(saveFailed);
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
                if (Current.Same(reply.Rgb)) {
                    Set(Phase.Ready,Persist(History) ? L.Text("Preview not applied. Select a custom RGB mode in the monitor menu and click Refresh.") :
                        L.Text("Could not save settings to your Windows profile."));
                } else if (Draft.Same(reply.Rgb)) RollBack();
                else Failed();
            });
        }

        void Restored(bool saveFailed)
        {
            bool recorded=Persist(History);
            Set(Phase.Ready,saveFailed || !recorded ? L.Text("Could not save settings to your Windows profile.") :
                L.Text("Preview ended. Previous values restored."));
        }

        void Failed()
        {
            Set(Phase.Unavailable,L.Text("Check the monitor. Could not confirm the previous RGB values."));
        }

        internal void Interrupt()
        {
            if (disposed || State==Phase.Unavailable) return;
            ++sequence;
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
            if (State==Phase.Preview) RollBack();
            return !Busy;
        }

        internal void Stop()
        {
            disposed=true;
            ++sequence;
        }
    }
}
