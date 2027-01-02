using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Management;
using System.Security.AccessControl;
using System.Security.Principal;
using System.ServiceProcess;
using TimeoutException = System.TimeoutException;
using System.Threading;
using Microsoft.Win32;

namespace LumaPair
{
    internal class Devices
    {
        internal Func<bool> CancelRead;
        internal virtual List<Panel> Scan() { return Transport.Scan(CancelRead); }
        internal virtual int Read(string id) { return Transport.Read("internal",id,CancelRead); }
        internal virtual int ReadExternal(string id) { return Transport.Read("external",id,CancelRead); }
        internal virtual int CheckPower(string id) { return Transport.Read("state",id,CancelRead); }
        internal virtual Panel Set(string id, int n) { return Transport.Set(id, n); }
        internal virtual string Power(string id, int mode) { return Transport.Power(id, mode); }
        internal virtual void Save(HashSet<string> pending) { Prefs.Pending(pending); }
        internal virtual bool Hold(bool value) { return Sensors.Hold(value); }
    }

    internal static class UserStoreLock
    {
        // Sessions of the same Windows account share HKCU. Hold this mutex
        // only for storage operations, never while waiting for a monitor.
        internal static Mutex Open(string scope)
        {
            using (var identity=WindowsIdentity.GetCurrent()) {
                var user=identity.User;
                var acl=new MutexSecurity();
                acl.SetOwner(user);
                acl.AddAccessRule(new MutexAccessRule(user,MutexRights.FullControl,AccessControlType.Allow));
                bool created;
                var mutex=new Mutex(false,@"Global\LumaPair."+scope+"."+user.Value,out created,acl);
                try {
                    if (!created && !user.Equals(mutex.GetAccessControl().GetOwner(typeof(SecurityIdentifier))))
                        throw new UnauthorizedAccessException();
                    return mutex;
                } catch { mutex.Dispose(); throw; }
            }
        }

        internal static T Run<T>(string scope,Func<T> operation)
        {
            using (var mutex=Open(scope)) {
                try {
                    if (!mutex.WaitOne(250)) throw new TimeoutException();
                } catch (AbandonedMutexException) {
                    // WaitOne transferred ownership. Fail this operation and
                    // let the next pass reload and validate the entire record.
                    mutex.ReleaseMutex();
                    throw;
                }
                try { return operation(); }
                finally { mutex.ReleaseMutex(); }
            }
        }
    }

    // A recovery marker is only a set of output IDs. It cannot supply a
    // brightness value, identify a new source or authorize a hardware write.
    // Keep it separate from Config, profile export and the service protocol.
    internal sealed class BrightnessJournal
    {
        const string Path=@"Software\LumaPair\Recovery", Name="BrightnessV1";
        readonly Func<object> read;
        readonly Action<string[]> store;
        readonly string scope;

        internal BrightnessJournal(Func<object> read,Action<string[]> store,string scope=null)
        {
            this.read=read;
            this.store=store;
            // In-memory fixtures never contend with a signed-in user's journal.
            this.scope=scope ?? Guid.NewGuid().ToString("N");
        }

        internal static BrightnessJournal Local()
        {
            return new BrightnessJournal(delegate {
                using (var key=Registry.CurrentUser.OpenSubKey(Path)) {
                    if (key==null || !key.GetValueNames().Contains(Name,StringComparer.OrdinalIgnoreCase)) return null;
                    if (key.GetValueKind(Name)!=RegistryValueKind.MultiString) throw new InvalidDataException();
                    var record=key.GetValue(Name,null,RegistryValueOptions.DoNotExpandEnvironmentNames) as string[];
                    if (record==null) throw new InvalidDataException();
                    return record;
                }
            },ids=>{
                using (var key=Registry.CurrentUser.CreateSubKey(Path)) {
                    if (ids.Length==0) key.DeleteValue(Name,false);
                    else key.SetValue(Name,ids,RegistryValueKind.MultiString);
                    key.Flush();
                }
            },Name);
        }

        internal Mutex OpenMutex() { return UserStoreLock.Open(scope); }

        // A checksum also catches a truncated list or a damaged but still
        // syntactically valid ID. Treat an unreadable record as unresolved.
        static string Check(string[] ids)
        {
            using (var hash=System.Security.Cryptography.SHA256.Create())
                return Convert.ToBase64String(hash.ComputeHash(System.Text.Encoding.ASCII.GetBytes(String.Join("|",ids))));
        }

        internal sealed class Snapshot
        {
            internal readonly string[] Ids;
            internal readonly string Header;
            internal Snapshot(string header,string[] ids) { Header=header; Ids=ids; }
            internal bool Same(Snapshot other)
            {
                return other!=null && Header==other.Header && Ids.SequenceEqual(other.Ids);
            }
        }

        // Keep the same registry value. RC5 understands its original checksum
        // and will reject a pending versioned record rather than overlook it.
        static string Stamp(string generation,string[] ids)
        {
            return "2|"+generation+"|"+Check(new[]{generation}.Concat(ids).ToArray());
        }

        Snapshot Read()
        {
            object value=read();
            if (value==null) return new Snapshot(null,new string[0]);
            var record=value as string[];
            if (record==null || record.Length<2 || record.Length>129) throw new InvalidDataException();
            var ids=record.Skip(1).ToArray();
            if (!ids.All(Config.ValidId) || ids.Distinct(StringComparer.OrdinalIgnoreCase).Count()!=ids.Length ||
                String.IsNullOrEmpty(record[0])) throw new InvalidDataException();
            string header=record[0];
            if (header.StartsWith("2|",StringComparison.Ordinal)) {
                Guid generation;
                if (header.Length!=79 || !Guid.TryParseExact(header.Substring(2,32),"N",out generation) ||
                    header!=Stamp(generation.ToString("N"),ids)) throw new InvalidDataException();
            } else if (header!=Check(ids)) throw new InvalidDataException();
            return new Snapshot(header,ids);
        }

        internal Snapshot Load() { return UserStoreLock.Run<Snapshot>(scope,Read); }

        internal Snapshot Update(Snapshot expected,string id,bool add,bool checkOnly)
        {
            return UserStoreLock.Run<Snapshot>(scope,delegate {
                var current=Read();
                if (!current.Same(expected)) return null;
                if (checkOnly) return current.Ids.Contains(id) ? current : null;
                var next=current.Ids.Where(value=>value!=id).ToList();
                if (add) next.Add(id);
                if (!Config.ValidId(id) || next.Count>128) throw new InvalidDataException();
                var ids=next.ToArray();
                var header=ids.Length==0 ? null : Stamp(Guid.NewGuid().ToString("N"),ids);
                var updated=new Snapshot(header,ids);
                store(header==null ? ids : new[]{header}.Concat(ids).ToArray());
                if (!updated.Same(Read())) throw new IOException();
                return updated;
            });
        }
    }

    // A one-shot request owned by the editor. It never enters Config, the
    // settings store or the service policy. Every slider change has a new identity.
    internal sealed class BrightnessPreview
    {
        internal string SourceId, TargetId;
        internal int SourceLevel, TargetLevel, Cap;
        internal long Until;
        internal bool Live { get { return Stopwatch.GetTimestamp()<Until; } }
        internal BrightnessPreview VerifyOf { get; private set; }
        internal BrightnessPreview Verification()
        {
            var check=(BrightnessPreview)MemberwiseClone();
            check.VerifyOf=this;
            return check;
        }
    }

    internal sealed class View
    {
        internal bool JournalUnavailable;
        internal BrightnessPreview RefusedPreview;
        // Import and workspace changes can reuse this inventory with a new
        // source. SourceHeld describes only the worker's original selection.
        internal string[] TrialReceivers=Array.Empty<string>();
        internal int DeviceGeneration;
        internal BrightnessPreview AppliedPreview;
        internal object BrightnessReturn;

        internal void ConfirmReturn(Config c,string id,object ticket)
        {
            if (ticket==null || AppliedPreview!=null || BlockKeys || Dark || Conflict || Pending!=0 ||
                Automatic || !String.IsNullOrEmpty(Error) || !c.Enabled || !Config.ValidId(SourceId) ||
                !Config.ValidId(id) || SourceId==id || Level<0 || !c.Linked.Contains(id) ||
                c.Individual.Count!=0 || Panels==null || Panels.Count(p=>p.Id==id)!=1) return;
            var target=Panels.Find(p=>p.Id==id);
            if (Live(target) && target.Percent==Math.Min(Cap,c.SharedTarget(id,Level,SourceId))) BrightnessReturn=ticket;
        }
        internal bool StartDesktop(Config c,bool waiting)
        {
            if (SourceHeld || c.Source!="auto" || Panels.Any(p=>p.BuiltIn)) return false;
            var first=Panels.FirstOrDefault(p=>p.Usable);
            if (first==null || TrialReceivers.Contains(first.Id)) return false;
            c.Source="manual";
            c.Manual=first.Percent;
            // The only DDC monitor may itself have been unreadable on
            // the first pass. Adopt its real level once it becomes ready.
            if (waiting) foreach (var p in Panels)
                if (p.Usable && c.SyncCandidates.Remove(p.Id)) c.Linked.Add(p.Id);
            return true;
        }

        public List<Panel> Panels;
        public string Status, Error;
        public int Level, Pending;
        public string SourceId;
        // Set only by a confirmed input from the laptop during a slider override.
        // The dispatcher must still own this exact worker configuration.
        internal Config LaptopInput;
        internal bool ResumeLaptop(Config current, Config editable)
        {
            if (LaptopInput==null || LaptopInput!=current || !editable.Enabled ||
                editable.Source!="manual" || editable.Manual!=current.Manual ||
                editable.LastSource!=current.LastSource || editable.Individual.Count!=0 ||
                editable.ActiveWorkspace!=null || !editable.Linked.Contains(SourceId) ||
                !editable.Linked.SetEquals(current.Linked)) return false;
            editable.Source=editable.LastSource;
            return true;
        }
        internal string ActiveSource(Config c)
        {
            // A listed panel can still be awaiting wake or trial restoration.
            // Never infer an adaptive leader the worker excluded.
            if (SourceHeld || (SourceId == null && Level < 0 && (Pending > 0 || c.Source==Config.Adaptive))) return null;
            string id = c.Source == Config.Adaptive && SourceId != null &&
                Panels.Any(p=>p.Id==SourceId && Live(p) && c.IsCandidate(p)) ? SourceId : c.Resolve(Panels.Where(Live));
            return Config.ValidId(id) && !TrialReceivers.Contains(id) && Panels.Any(p=>p.Id==id && Live(p)) ? id : null;
        }
        public int Cap = 100;
        public LimitCause Limits;
        public bool Conflict, Dark, BlockKeys, Service, StandbyWarning;
        internal bool Automatic, ProgramRule, Presenting, SourceHeld;

        internal string StandbyDisplay;
        // A zero mask is a restore still awaiting confirmation, not a blackout.
        internal Dictionary<string,PowerEvent> PowerStates;
        internal PowerEvent PowerReason(string id)
        {
            PowerEvent reasons;
            return id != null && PowerStates != null && PowerStates.TryGetValue(id,out reasons)
                ? reasons : PowerEvent.None;
        }
        internal bool AwaitingWake(string id)
        {
            return id != null && PowerStates != null && PowerStates.ContainsKey(id) && PowerReason(id)==PowerEvent.None;
        }
        internal bool RestoringAttached
        {
            get { return Pending>0 && (PowerStates==null || Panels.Any(p=>AwaitingWake(p.Id))); }
        }

        internal bool Live(Panel p)
        {
            return p.Usable && (PowerStates == null || p.Id == null || !PowerStates.ContainsKey(p.Id));
        }

        internal bool Same(View previous)
        {
            if (previous == null || previous.DeviceGeneration!=DeviceGeneration ||
                previous.JournalUnavailable!=JournalUnavailable || previous.RefusedPreview!=RefusedPreview ||
                !TrialReceivers.SequenceEqual(previous.TrialReceivers) ||
                !Object.ReferenceEquals(AppliedPreview,previous.AppliedPreview) ||
                !Object.ReferenceEquals(BrightnessReturn,previous.BrightnessReturn) ||
                previous.Service != Service || previous.StandbyWarning != StandbyWarning ||
                Automatic != previous.Automatic || ProgramRule != previous.ProgramRule || Presenting != previous.Presenting ||
                Limits != previous.Limits || Cap != previous.Cap || Level != previous.Level ||
                SourceHeld != previous.SourceHeld || SourceId != previous.SourceId || Status != previous.Status ||
                Error != previous.Error || Pending != previous.Pending || Conflict != previous.Conflict ||
                Dark != previous.Dark || BlockKeys != previous.BlockKeys || Panels.Count != previous.Panels.Count) return false;
            if (StandbyDisplay != previous.StandbyDisplay ||
                (PowerStates == null) != (previous.PowerStates == null)) return false;
            if (PowerStates != null) {
                if (PowerStates.Count != previous.PowerStates.Count) return false;
                foreach (var entry in PowerStates) {
                    PowerEvent reason;
                    if (!previous.PowerStates.TryGetValue(entry.Key,out reason) || reason != entry.Value) return false;
                }
            }
            for (int i=0; i<Panels.Count; ++i) {
                Panel a = Panels[i], b = previous.Panels[i];
                if (a.Left!=b.Left || a.Top!=b.Top || a.Width!=b.Width || a.Height!=b.Height || a.Primary!=b.Primary ||
                    a.Id != b.Id || a.DeviceName != b.DeviceName || a.Name != b.Name || a.Connection != b.Connection ||
                    a.BuiltIn != b.BuiltIn || a.Percent != b.Percent || a.Error != b.Error) return false;
            }
            return true;
        }
    }

    // The event rules share a single queue. No overlapping DDC writes or toggling
    // on unlock while another rule (for example lid closed) is still active.
    internal sealed class Controller
    {
        sealed class Retry
        {
            internal long Due;
            internal bool Wake, VerifyOff, Silent, HeldByLid, PoweredOff;
            internal int StandbyWrites;
            internal string Error;
            int failures;

            internal void Fail(long now, string error, bool verify = false)
            {
                int delay = failures == 0 ? 4000 : failures == 1 ? 15000 : 60000;
                if (failures < 2) ++failures;
                Due = now + (verify ? Math.Max(delay, 15000) : delay);
                Error = error;
            }

            internal void Reset(long due)
            {
                failures = 0;
                Due = due;
                Error = null;
            }
        }

        readonly Devices io;
        readonly HashSet<string> pending;
        readonly HashSet<string> builtIns = new HashSet<string>();
        readonly HashSet<string> wokeEarly = new HashSet<string>();
        readonly HashSet<string> lastLinked = new HashSet<string>();
        readonly Dictionary<string,Retry> power = new Dictionary<string,Retry>();
        readonly Dictionary<string,Retry> writes = new Dictionary<string,Retry>();
        readonly Dictionary<string,int> lastTarget = new Dictionary<string,int>();
        // Keep the last physical reference until its receiver has actually
        // returned to a normal level. A failed SET may still have taken effect.
        sealed class TrialReading
        {
            internal BrightnessPreview Request;
            internal int Actual;
            internal bool AttemptedWrite, Reconciled, Recheck, Owned;

            internal void Reacquire(int level)
            {
                if (!Recheck) return;
                // The same ID can now carry another session's trial. Only the
                // original reading justifies restoring from an absent reference.
                if (Request!=null && level!=Actual && level!=Request.TargetLevel) Request=null;
                Actual=level;
                Recheck=false;
            }
        }
        readonly Dictionary<string,TrialReading> previewed = new Dictionary<string,TrialReading>();
        readonly BrightnessJournal journal;
        BrightnessJournal.Snapshot journalSnapshot;
        bool journalError, reloadJournal;
        BrightnessPreview refused;
        BrightnessPreview confirmed;
        readonly AdaptiveSync adaptive = new AdaptiveSync();
        readonly LaptopKeys laptopKeys = new LaptopKeys();
        readonly Transitions fades = new Transitions();
        internal bool Animating { get { return fades.Pending; } }
        readonly Retry scan = new Retry(), holdRetry = new Retry();
        List<Panel> panels = new List<Panel>();
        long readAt, settleUntil, lastStep, stableSince;
        long laptopReadAt;
        internal int NextWait(long now,int ordinary)
        {
            return laptopReadAt==0 ? ordinary : (int)Math.Min(ordinary,Math.Max(100L,laptopReadAt-now));
        }
        long verifyTopologyAt;
        bool topologyPending,checkedDesktop;
        int pollScale = 1;
        int lastManual = -1;
        bool held, running, first = true;
        string lastSource;

        readonly Func<long> clock;
        long Completed(long started) { return clock==null ? started : Math.Max(started,clock()); }

        internal Controller(Devices io, HashSet<string> pending, Func<long> clock = null,BrightnessJournal journal=null)
        {
            this.journal=journal;
            this.io = io;
            this.clock = clock;
            this.pending = pending;
            foreach (string id in pending) power[id] = new Retry { Due = 2000, VerifyOff = true, HeldByLid = true };
        }

        bool LoadTrials(bool local)
        {
            if (journal==null) return true;
            // HKCU is shared by sessions of the same user. A detached
            // controller must reacquire the record before electing a source.
            if (!local) { reloadJournal=true; return true; }
            if (journalSnapshot!=null && !reloadJournal) return true;
            try {
                var snapshot=journal.Load();
                bool same=snapshot.Same(journalSnapshot);
                foreach (var id in previewed.Keys.Except(snapshot.Ids).ToArray()) previewed.Remove(id);
                foreach (string id in snapshot.Ids) {
                    TrialReading previous;
                    if (same && previewed.TryGetValue(id,out previous) && previous.AttemptedWrite)
                        previous.Recheck=true;
                    else previewed[id]=new TrialReading { Actual=-1,AttemptedWrite=true };
                }
                if (!same) journalSnapshot=snapshot;
                reloadJournal=false;
                return true;
            } catch (Exception) { return false; }
        }

        bool MarkTrial(string id,bool add,bool checkOnly=false)
        {
            if (journal==null || journalSnapshot==null || reloadJournal) return false;
            try {
                var next=journal.Update(journalSnapshot,id,add,checkOnly);
                if (next!=null) { journalSnapshot=next; return true; }
            } catch (Exception) { }
            reloadJournal=journalError=true;
            return false;
        }

        bool ForgetTrial(string id)
        {
            TrialReading reading;
            if (!previewed.TryGetValue(id,out reading)) return true;
            if (reading.AttemptedWrite && !MarkTrial(id,false)) {
                // Retry only the journal cleanup. Repeating a successful SET
                // is especially wrong on hardware that rounded the requested step.
                reading.Reconciled=true;
                return false;
            }
            previewed.Remove(id);
            return true;
        }

        // Called only by the worker after the dispatcher has committed the
        // verified point. A late acknowledgement cannot clear a newer trial.
        internal void Saved(BrightnessPreview check)
        {
            TrialReading reading;
            if (check!=null && confirmed==check && check.VerifyOf!=null && previewed.TryGetValue(check.TargetId,out reading) &&
                reading.Request==check.VerifyOf) ForgetTrial(check.TargetId);
        }

        internal void TopologyChanged(long now)
        {
            laptopKeys.Reset();
            // A receiver may reset its brightness while reconnecting, even
            // if Windows never reported an inventory without that same ID.
            adaptive.Reset(true);
            // Windows can report a new topology while locked or asleep.
            // Start the settling period only once an inventory can actually run.
            topologyPending = true;
            // Closing a lid can rearrange the desktop and wake HDMI again.
            // Give the link a moment to settle, without postponing an earlier check.
            foreach (Retry attempt in power.Values) {
                attempt.Due = Math.Min(attempt.Due, now + 1000);
                attempt.VerifyOff = !attempt.Wake;
            }
        }

        bool External(string id)
        {
            // The DDC backend independently validates the physical device before each operation.
            return Config.ValidId(id) && !builtIns.Contains(id);
        }

        bool ClearPending(string id, Retry attempt, long now, bool wake)
        {
            pending.Remove(id);
            try { io.Save(pending); return true; }
            catch (Exception) {
                pending.Add(id);
                attempt.Fail(now, "Не удалось обновить список для пробуждения", !wake);
                return false;
            }
        }

        bool Power(string id, int mode, long now, Func<bool> stale)
        {
            bool wake = mode == 1;
            Retry attempt;
            if (!power.TryGetValue(id, out attempt) || attempt.Wake != wake)
                power[id] = attempt = new Retry { Wake = wake };
            // Upgrading a repeatedly self-waking display from standby to full
            // off may recheck it once. Never probe an acknowledged D6=5 write.
            if (attempt.Silent && mode == 5 && !attempt.PoweredOff) attempt.Silent = false;
            if (attempt.Silent || now < attempt.Due) return false;

            bool recorded = pending.Contains(id);
            if (!wake && recorded) {
                // Silence in D6 standby is normal. Only a positive "on" reply permits another OFF.
                int state;
                try { state = io.CheckPower(id); }
                catch (Exception) { state = -1; }
                // A topology change during the read invalidates its result. Let
                // the next event retry instead of deferring an awake screen for a minute.
                if (stale()) return false;
                if (state != 1) {
                    bool asleep = state >= 2 && state <= 5;
                    attempt.Due = now + (!asleep && attempt.VerifyOff ? 8000 : 60000);
                    attempt.VerifyOff = false;
                    if (asleep) attempt.Reset(attempt.Due);
                    return false;
                }
                // A few HDMI panels turn themselves back on every few seconds
                // while a video signal is present. Permit one retry per screen
                // and blackout, even through repeated desktop rearrangements.
                if (mode == 4 && attempt.StandbyWrites > 0) {
                    wokeEarly.Add(id);
                    if (attempt.StandbyWrites >= 2) {
                        attempt.Silent = true;
                        return false;
                    }
                }
            }
            if (!wake && !recorded) {
                pending.Add(id);
                try { io.Save(pending); }
                catch (Exception) {
                    pending.Remove(id);
                    attempt.Fail(now, "Не удалось сохранить список для пробуждения");
                    return false;
                }
                // A pause or unlock during the registry write cancels this OFF.
                if (stale()) {
                    ClearPending(id, attempt, now, false);
                    return false;
                }
            }
            string error;
            try { error = io.Power(id, mode); }
            catch (TimeoutException) { error = Transport.Timeout; }
            catch (Exception) { error = Transport.Failure; }
            now=Completed(now);
            bool success = String.IsNullOrEmpty(error);
            // Preserve earlier restore records even if a repeat OFF is refused.
            bool uncertain = error == Transport.Timeout || error == Transport.Failure || error == Transport.UnconfirmedOff;
            if (mode == 4 && (success || uncertain)) ++attempt.StandbyWrites;
            if (wake ? success : !recorded && !success && !uncertain) {
                if (!ClearPending(id, attempt, now, wake)) return false;
            }
            if (!success) {
                attempt.VerifyOff = !wake && !recorded && uncertain;
                attempt.Fail(now, error, !wake && recorded);
                return false;
            }
            if (!wake) {
                // Leave a powered-off D6=5 monitor alone until its wake command.
                // Polling an unresponsive HDMI link can itself retrigger detection.
                if (mode == 5) {
                    attempt.Reset(0);
                    attempt.PoweredOff = attempt.Silent = true;
                    return false;
                }
                // An accepted write alone does not prove the monitor stayed
                // asleep. Verify early once, then limit retries for stubborn panels.
                attempt.VerifyOff = !recorded;
                attempt.Reset(now + (recorded ? 15000 : 2000));
                return false;
            }
            power.Remove(id);
            return true;
        }

        bool UpdatePower(Config c, State s, long now, Func<bool> stale, out Dictionary<string,PowerEvent> reasons)
        {
            if (wokeEarly.Count != 0) {
                PowerEvent enabled = (c.Lid ? PowerEvent.Lid : 0) | (c.Lock ? PowerEvent.Lock : 0) |
                    (c.Idle ? PowerEvent.Idle : 0);
                wokeEarly.RemoveWhere(id => !c.Blackout.Contains(id) || c.EffectiveMode(id) != 4 ||
                    (c.PowerEvents(id) & enabled) == 0);
            }
            bool hold = Rules.KeepAwake(c,s);
            if (held == hold) holdRetry.Reset(0);
            else if (now >= holdRetry.Due) {
                if (io.Hold(hold)) { held = hold; holdRetry.Reset(0); }
                else holdRetry.Fail(now, "Windows не приняла запрос на предотвращение сна");
            }

            // Resolve the entire frame before sending I/O. Ending one reason
            // can wake screen A while lock or idle still holds screen B.
            PowerEvent active = Rules.ActivePower(c,s);
            int lid = s.Decision == null ? s.Lid : s.Decision.Lid;
            bool awaitingLid = lid < 0 && now < 4000;
            bool retain = Rules.Working(c,s) && c.Lid && (lid == 0 || awaitingLid);
            reasons = null;
            if (active != PowerEvent.None || (retain && pending.Count != 0)) foreach (string id in c.Blackout) {
                if (!External(id)) continue;
                PowerEvent mask = c.PowerEvents(id);
                PowerEvent reason = active & mask;
                // An unplugged monitor at another desk must not block idle dimming.
                // Keep in-flight restores and lid/lock transitions independent of
                // the last inventory, which Windows can change during sleep.
                if (reason==PowerEvent.Idle && lid==1 && !s.Locked && !pending.Contains(id) &&
                    panels.Count>0 && !panels.Any(p=>p.Id==id)) continue;
                Retry attempt;
                // Losing AC should retain only a panel previously put to sleep
                // by the lid, never one blanked only by lock or idle.
                if (retain && (mask & PowerEvent.Lid) != 0 && pending.Contains(id) &&
                    power.TryGetValue(id,out attempt) && attempt.HeldByLid) reason |= PowerEvent.Lid;
                if (reason == PowerEvent.None) continue;
                if (reasons == null) reasons = new Dictionary<string,PowerEvent>();
                reasons.Add(id,reason);
            }
            bool dark = reasons != null || (active != PowerEvent.None && c.Blackout.Count == 0);
            if (s.Online && !s.Conflict) {
                foreach (string id in power.Keys.ToArray())
                    if (!pending.Contains(id) && (reasons == null || !reasons.ContainsKey(id))) power.Remove(id);
                foreach (string id in pending.ToArray()) {
                    if (stale()) break;
                    if ((reasons != null && reasons.ContainsKey(id)) || !External(id)) continue;
                    if (Power(id,1,now,stale)) settleUntil = Completed(now) + 1600;
                }
                if (reasons != null) foreach (var item in reasons) {
                    if (stale()) break;
                    if (awaitingLid && item.Value == PowerEvent.Lid) continue;
                    Power(item.Key,c.EffectiveMode(item.Key),now,stale);
                    Retry attempt;
                    if (power.TryGetValue(item.Key,out attempt))
                        attempt.HeldByLid = (item.Value & PowerEvent.Lid) != 0;
                }
            }
            foreach (string id in pending) {
                if (reasons == null) reasons = new Dictionary<string,PowerEvent>();
                if (!reasons.ContainsKey(id)) reasons.Add(id,PowerEvent.None);
            }
            return dark;
        }

        void Scan(Config c, long now, bool active)
        {
            try {
                panels = io.Scan();
                // The first inventory can precede the laptop panel itself.
                // Share the hot-plug follow-up, including on an all-DDC desk
                // whose first brightness read has not completed yet.
                bool firstDesk=active && !checkedDesktop && c.Source=="auto" && c.Known.Count==0 &&
                    panels.Any(p=>Config.ValidId(p.Id)) && !panels.Any(p=>p.BuiltIn);
                if (active && (topologyPending || firstDesk)) {
                    if (firstDesk) checkedDesktop=true;
                    topologyPending=false;
                    verifyTopologyAt=now+4000;
                }
                foreach (Panel p in panels) if (p.BuiltIn) builtIns.Add(p.Id);
                lastTarget.Clear();
                string source = c.Resolve(panels);
                Panel chosen = panels.Find(p => p.Id == source);
                bool missing = source != "manual" && source != Config.Adaptive && (chosen == null || !chosen.Usable) &&
                    (source != "auto" || Config.ValidId(lastSource) || panels.Any(p => p.BuiltIn && !p.Usable));
                // This scan precedes UI discovery. Retry a new, still starting
                // receiver on the same bounded schedule as a linked receiver.
                bool waiting = chosen != null && chosen.BuiltIn && c.FollowsLaptop(panels) &&
                    panels.Any(p => !p.BuiltIn && !p.Usable && Config.ValidId(p.Id) &&
                        (!c.Known.Contains(p.Id) || c.SyncCandidates.Contains(p.Id)));
                if (panels.Count == 0 || missing || waiting || panels.Any(p => !p.Usable && c.Linked.Contains(p.Id))) scan.Fail(now, null);
                else scan.Reset(now + 90000);
                // A previously linked receiver can arrive late in any mode.
                // Keep discovery and the decision to link a new display separate.
                if (verifyTopologyAt > now)
                    scan.Due = Math.Min(scan.Due, verifyTopologyAt);
                else verifyTopologyAt = 0;
                readAt = now + pollScale * ReadInterval(c,chosen);
            } catch (OperationCanceledException) {
                scan.Due = now;
                throw;
            } catch (Exception ex) {
                panels.Clear();
                scan.Fail(now, ex is TimeoutException ? Transport.Timeout : Transport.Failure);
            }
        }

        // The event is the fast path. A missing or silent WMI provider should
        // cost a short, targeted read, never another full DDC inventory.
        int ReadInterval(Config c, Panel source)
        {
            if (source!=null && !source.BuiltIn) return 3000;
            return panels.Any(p=>!p.BuiltIn && c.IsCandidate(p)) ? 2000 : 16000;
        }

        // Manual levels from the app are applied to both displays. Remember the
        // actual laptop step (some panels round) so our own WMI notification
        // cannot be mistaken for the user pressing a brightness key.
        sealed class LaptopKeys
        {
            string id;
            int level, previous;
            long next, echoUntil;
            internal long ReadAt { get { return id==null ? 0 : next; } }
            internal void Reset() { id=null; }
            internal void Written(Panel p,int before,long now)
            {
                if (id!=p.Id) return;
                if (!p.Usable) { Reset(); return; }
                previous=before;
                level=p.Percent;
                echoUntil=now+1200;
            }

            internal Panel Observe(Panel p,Devices io,bool fresh,bool scanned,bool changed,
                long now,int scale,Func<bool> stale)
            {
                if (p==null) { Reset(); return null; }
                if (fresh || p.Id!=id) {
                    id=p.Id;
                    level=p.Percent;
                    echoUntil=0;
                    next=now+(changed ? 240 : 2000*scale);
                    return null;
                }
                if (stale() || (!scanned && !changed && now<next)) return null;
                int value;
                try { value=scanned ? p.Percent : io.Read(p.Id); }
                catch (OperationCanceledException) { throw; }
                catch (Exception) { value=-1; }
                if (stale()) return null;
                next=now+2000*scale;
                if (value<0 || value>100) return null;
                if (value==level) {
                    if (changed) next=now+240;
                    return null;
                }
                if (value==previous && now<echoUntil) {
                    p.Percent=level;
                    next=echoUntil;
                    return null;
                }
                // Keep the last confirmed app level until the UI accepts the
                // handoff. A stale dispatcher callback cannot lose a real key.
                p.Percent=value;
                next=now;
                return p;
            }
        }

        bool Write(Panel p, int goal, long now, BrightnessPreview trial,Func<bool> stale)
        {
            Retry attempt;
            if (!writes.TryGetValue(p.Id, out attempt)) writes[p.Id] = attempt = new Retry();
            if (now < attempt.Due) {
                scan.Due = Math.Min(scan.Due, attempt.Due);
                return false;
            }
            // A timeout after issuing SET is ambiguous. Backoff before SET
            // and a read-only confirmation cannot change the monitor.
            if (trial!=null) {
                TrialReading old;
                bool firstWrite=!previewed.TryGetValue(p.Id,out old) || !old.AttemptedWrite || old.Reconciled;
                // Recheck ownership on each actual slider SET. A new owner
                // must renew the marker, even when the ID set is unchanged.
                if (!MarkTrial(p.Id,true,!firstWrite && old.Owned)) { refused=trial; return false; }
                // Flushing the marker can outlast the trial or a desktop change.
                if (stale() || !trial.Live) {
                    if (firstWrite) MarkTrial(p.Id,false);
                    return false;
                }
                previewed[p.Id]=new TrialReading { Request=trial,Actual=-1,AttemptedWrite=true,Owned=true };
            } else if (stale()) return false; // Journal cleanup can also outlive the current inventory.
            try {
                Panel reply = io.Set(p.Id, goal);
                p.Percent = reply.Percent;
                p.Error = reply.Error;
            } catch (Exception ex) {
                p.Percent = -1;
                p.Error = ex is TimeoutException ? Transport.Timeout : Transport.Failure;
            }
            if (p.Usable) {
                lastTarget[p.Id] = goal;
                writes.Remove(p.Id);
            } else {
                attempt.Fail(now, p.Error);
                scan.Due = Math.Min(scan.Due, attempt.Due);
            }
            return p.Usable;
        }

        internal View Step(Config c, State s, long now, bool refresh, bool levelChanged, Func<bool> stale,
            BrightnessPreview trial=null,bool explicitLevel=false)
        {
            if (trial!=null && !trial.Live) trial=null;
            if (trial!=null && refused!=trial) refused=null;
            journalError=false;
            var beforeLoad=journalSnapshot;
            bool trusted=LoadTrials(s.Local);
            bool reload=journalSnapshot!=beforeLoad;
            // A malformed or inaccessible marker may refer to any output.
            // Only a new, explicit shared level can change brightness here.
            bool manualOnly=!trusted && explicitLevel && c.Source=="manual" && c.Individual.Count==0;
            if (!trusted) trial=null;
            bool newTrial=trial!=null && !Object.ReferenceEquals(trial,confirmed);
            confirmed=null;
            laptopReadAt=0;
            lastStep = now;
            if (c.Presenting(s.UtcTicks)) s.IdleSeconds = 0;
            bool enabled = Rules.Working(c,s);
            Dictionary<string,PowerEvent> reasons;
            bool dark = UpdatePower(c,s,now,stale,out reasons);
            bool readable = s.Online && !s.Locked && s.Display != 0 && s.Display != 2 && s.Lid != 0;
            bool active = readable && enabled && !dark && now >= settleUntil;
            bool follow = trusted && c.Source == Config.Adaptive;
            if (!follow || !active) adaptive.Reset(follow || (c.Source=="manual" && c.LastSource==Config.Adaptive));
            // A user can change a detached receiver independently. Neither the
            // previous command nor the cached level is authoritative on relink.
            bool relink = active && running && c.Linked.Any(id => !lastLinked.Contains(id));
            bool requested = first || refresh || relink || (active && trusted && reload) || (active && follow && (!adaptive.Started ||
                (newTrial && panels.Any(p=>p.Id==adaptive.Leader && !p.BuiltIn))));
            bool moved = active && c.Source == "manual" && lastManual != c.Manual;
            // Stretch fallback reads only after a stable period on battery.
            if (!active || !running || s.Supply != 0 || levelChanged || moved || refresh || relink)
                stableSince = now;
            int scale = s.Supply == 0 && now - stableSince >= 30000 ? 2 : 1;
            if (pollScale > scale) readAt = Math.Min(readAt, now + 3000);
            pollScale = scale;
            if (active && (moved || refresh || relink)) {
                // Explicit input may retry a failed display immediately. Background
                // retries still observe their per-display backoff.
                writes.Clear();
                if (moved && panels.Any(p => c.Linked.Contains(p.Id) && !p.Usable)) requested = true;
            }
            first = false;
            // An inactive controller permits a single inventory, never a deferred or timed read.
            bool inspect = requested && !enabled && readable && now >= settleUntil &&
                (!s.Conflict || (s.Lid == 1 && s.Display == 1));
            bool scanned = (inspect || (active && (requested || !running || now >= scan.Due))) && !stale();
            if (scanned) Scan(c,now,active);
            // The UI commits any matching workspace before the first write.
            bool changeDesk=active && c.WorkspaceChanged(panels);
            if (changeDesk) active = false;
            if (!active || scanned || relink || c.FadeMs==0 || !lastLinked.SetEquals(c.Linked)) fades.Reset();
            running = (active || changeDesk) && (running || scanned);
            string sourceId;
            if (follow) {
                if (active && !stale()) {
                    if (!adaptive.Observe(c,panels,pending,io,now,scanned,levelChanged || newTrial,stale,pollScale,
                        previewed.Keys))
                        scan.Fail(now,null);
                    if (adaptive.InputChanged) stableSince = now;
                    if (adaptive.Leader != lastSource) lastTarget.Clear();
                }
                sourceId = adaptive.Leader ?? Config.Adaptive;
            } else sourceId = trusted ? c.Resolve(panels) : manualOnly ? "manual" : "auto";
            Panel master = panels.Find(p => p.Id == sourceId);
            if (master != null && (pending.Contains(master.Id) || (follow && !c.IsCandidate(master)))) master = null;
            if (!follow && active && scanned && levelChanged && master != null && master.BuiltIn)
                readAt=now+240;
            if (!follow && active && !scanned && master != null && master.Usable && (newTrial || sourceId != lastSource ||
                (master.BuiltIn && levelChanged) || now >= readAt) && !stale()) {
                int before = master.Percent;
                try { master.Percent = master.BuiltIn ? io.Read(master.Id) : io.ReadExternal(master.Id); }
                catch (OperationCanceledException) { readAt = now; throw; }
                catch (Exception) { master.Percent = -1; }
                if (master.Percent != before) stableSince = now;
                readAt = now + ReadInterval(c,master) * (master.Percent == before ? pollScale : 1);
                if (master.BuiltIn && levelChanged && master.Percent==before) readAt=now+240;
                if (!master.Usable) scan.Fail(now, null);
            }
            // A workspace can promote the trial receiver to a pinned source.
            // Never write back into a source or distribute its draft. Wait for
            // a different physical reading or a return to receiver mode.
            bool heldSource=!trusted;
            TrialReading promoted;
            if (!follow && master!=null && master.Usable && previewed.TryGetValue(master.Id,out promoted)) {
                if (active && !stale()) {
                    promoted.Reacquire(master.Percent);
                    if (promoted.Actual<0) promoted.Actual=master.Percent;
                }
                if ((promoted.AttemptedWrite && !promoted.Reconciled && (!active || stale() || master.Percent==promoted.Actual ||
                    (promoted.Request!=null && master.Percent==promoted.Request.TargetLevel))) || !ForgetTrial(master.Id)) {
                    heldSource=true;
                    master=null;
                }
            }
            if (!stale() && (master != null || c.Source != "auto")) lastSource = sourceId;
            // A screen may return to being a target after its brightness was
            // changed while it was the source. Its previous command is stale.
            if (master != null) { lastTarget.Remove(master.Id); fades.Drop(master.Id); }
            int level = sourceId == "manual" ? c.Manual : master != null && master.Usable ? master.Percent : -1;
            // Temporary levels affect receivers only. Never overwrite the source
            // or a manual override, so leaving the application can restore both.
            int program = trusted && active && c.FollowRules ? c.ProgramLevel(s.Foreground) : -1;
            int schedule = trusted && active && c.FollowRules && program < 0 && s.UtcTicks>0 &&
                s.UtcTicks<=DateTime.MaxValue.Ticks ?
                c.WeeklyLevel(new DateTime(s.UtcTicks,DateTimeKind.Utc).ToLocalTime()) : -1;
            bool automatic = program>=0 || schedule>=0;
            Panel keyboard=null;
            if (trusted && active && !automatic && sourceId=="manual" && c.Individual.Count==0 &&
                c.ActiveWorkspace==null && panels.Count(p=>p.BuiltIn)==1 &&
                panels.Any(p=>!p.BuiltIn && c.IsCandidate(p) && !pending.Contains(p.Id))) {
                keyboard=panels.Find(p=>p.BuiltIn && c.IsCandidate(p) && !pending.Contains(p.Id) &&
                    (c.LastSource=="auto" || c.LastSource==p.Id));
            }
            var input=laptopKeys.Observe(keyboard,io,moved || relink,scanned,levelChanged,now,pollScale,stale);
            if (input!=null) {
                master=input;
                sourceId=input.Id;
                level=input.Percent;
                lastTarget.Remove(sourceId);
                fades.Drop(sourceId);
                stableSince=now;
            }
            if (automatic) level = program>=0 ? program : schedule;
            if (level<0) fades.Reset();
            int ceiling = s.Decision == null ? Rules.Cap(c,s) : s.Decision.Cap;
            int limit = -1;
            if (trial!=null && (!active || automatic || c.Source=="manual" || c.Individual.Count!=0 ||
                master==null || !master.Usable || pending.Count!=0 || trial.Cap!=ceiling ||
                trial.SourceId!=sourceId || trial.SourceLevel!=level || !Config.ValidId(sourceId) ||
                !Config.ValidId(trial.TargetId) || trial.TargetId==sourceId ||
                trial.TargetLevel<0 || trial.TargetLevel>100 ||
                panels.Count(p=>p.Id==sourceId)!=1 || panels.Count(p=>p.Id==trial.TargetId)!=1)) trial=null;
            if (active && (level >= 0 || (trusted && previewed.Count!=0))) foreach (var p in panels) {
                if (stale()) break;
                if (p.Id == sourceId || !p.Usable || !c.Linked.Contains(p.Id) || pending.Contains(p.Id)) {
                    fades.Drop(p.Id);
                    continue;
                }
                // Use the power decision for the connected inventory. A saved
                // monitor on a different desk may still match a global rule.
                bool testing=trial!=null && trial.TargetId==p.Id && trial.Live;
                TrialReading reading;
                bool restoring=previewed.TryGetValue(p.Id,out reading) && !testing;
                if (reading!=null) reading.Reacquire(p.Percent);
                // Moving another slider may freeze this panel at the draft.
                // Apply normal limits but keep its marker until a real target
                // replaces the hold or this panel is explicitly adjusted.
                if (restoring && c.IsImplicitHold(p.Id)) restoring=false;
                if (restoring && reading.Reconciled) {
                    ForgetTrial(p.Id);
                    restoring=false;
                }
                var prior=reading==null ? null : reading.Request;
                // On reference loss only the trial receiver can be restored.
                // Do not propagate its draft or an old reference to any peer.
                // After a restart the marker conveys no previous source
                // level. Wait for a real source or an explicit manual level.
                if (level<0 && (!restoring || prior==null)) continue;
                int baseline=level<0 ? prior.SourceLevel : level;
                string reference=level<0 ? prior.SourceId : sourceId;
                int wanted = automatic ? c.SharedTarget(p.Id,level) : c.Requested(p.Id,baseline,reference);
                int goal = automatic ? Math.Min(wanted,ceiling) : Rules.Target(c,s,baseline,p.Id,dark,reference);
                if (testing) {
                    wanted=c.ClampLevel(p.Id,trial.TargetLevel);
                    goal=Math.Min(wanted,ceiling);
                    bool verify=trial.VerifyOf!=null;
                    if (verify && (prior!=trial.VerifyOf || goal!=trial.TargetLevel)) continue;
                    // A matching cached percentage can predate this request.
                    // A SET already verifies its own result. For a no-op, read
                    // the actual receiver once before enabling Keep. Save is
                    // always a fresh check, even if the cached value changed.
                    if (newTrial && !scanned && (verify || p.Percent==goal)) {
                        int actual;
                        try { actual=p.BuiltIn ? io.Read(p.Id) : io.ReadExternal(p.Id); }
                        catch (OperationCanceledException) { throw; }
                        catch (Exception) { actual=-1; }
                        if (stale()) break;
                        p.Percent=actual;
                        if (!p.Usable) { scan.Fail(now,null); continue; }
                        if (!trial.Live) break;
                    }
                    // Never turn a failed check into a SET of the draft. In
                    // particular, do not erase an OSD adjustment to pass Save.
                    if (verify) {
                        if (p.Percent==goal) confirmed=trial;
                        fades.Drop(p.Id);
                        continue;
                    }
                    if (p.Percent==goal) {
                        confirmed=trial;
                        // Keep the latest verification ticket without forgetting
                        // a SET made by a preceding slider position.
                        if (reading==null) previewed[p.Id]=reading=new TrialReading();
                        reading.Request=trial;
                        reading.Actual=goal;
                        reading.Reconciled=false;
                    }
                }
                // An offset alone is not a power, schedule, idle or timer cap.
                if (goal >= 0 && goal < wanted) limit = goal;
                if (restoring && p.Percent==goal) {
                    if (ForgetTrial(p.Id) && follow && level<0) scan.Due=now;
                }
                int previous;
                if (!Rules.CanWrite(c,p,sourceId,goal) ||
                    (!testing && !restoring && lastTarget.TryGetValue(p.Id,out previous) && previous == goal)) {
                    fades.Drop(p.Id);
                    continue;
                }
                // A new cap or a hardware range takes effect at once, even in a fade.
                int duration = testing || restoring || manualOnly || schedule>=0 || p.Percent>ceiling ||
                    c.ClampLevel(p.Id,p.Percent)!=p.Percent ? 0 : c.FadeMs;
                int step = fades.Next(p.Id,p.Percent,goal,duration,now);
                if (step==p.Percent || (!testing && !restoring && lastTarget.TryGetValue(p.Id,out previous) && previous==step)) continue;
                int previousLevel = p.Percent;
                if (testing && (!trial.Live || stale())) break;
                bool written=Write(p, step, now, testing ? trial : null,stale);
                if (testing && written) previewed[p.Id].Actual=p.Percent;
                if (restoring && written && ForgetTrial(p.Id)) {
                    // Recheck the reference before electing a just-restored
                    // receiver from an inventory with a transient read error.
                    if (follow && level<0) scan.Due=now;
                }
                if (testing && p.Usable && p.Percent==goal) confirmed=trial;
                if (p==keyboard) laptopKeys.Written(p,previousLevel,Completed(now));
                if (!p.Usable) fades.Drop(p.Id);
                if (follow) adaptive.Accept(p,previousLevel,Completed(now));
            }
            if (!stale()) {
                if (active && follow) laptopReadAt=adaptive.ReadAt;
                else if (active && input==null)
                    laptopReadAt=master!=null && master.BuiltIn && master.Usable ? readAt : laptopKeys.ReadAt;
                lastManual = active && c.Source == "manual" ? c.Manual : -1;
                if (!lastLinked.SetEquals(c.Linked)) {
                    lastLinked.Clear();
                    lastLinked.UnionWith(c.Linked);
                }
            }
            string issue = holdRetry.Error ?? power.Values.Select(x => x.Error).FirstOrDefault(x => x != null) ??
                scan.Error ?? "";
            if (active && issue.Length == 0) {
                var failed = panels.Find(p => c.Linked.Contains(p.Id) && !p.Usable && !String.IsNullOrEmpty(p.Error));
                if (failed != null) issue = failed.Name + " — " + failed.Error;
            }
            string status = !s.Online ? "Ожидание локального сеанса" :
                s.Conflict ? "Яркостью уже управляет MonitorOff. LumaPair не отправляет команды." :
                !c.Enabled ? "Синхронизация и правила приостановлены." :
                dark ? (c.Blackout.Count == 0 ? "Выберите мониторы в столбце «Гасить»." : "Действует правило гашения") :
                !readable ? "Ожидание включения экрана" :
                level < 0 ? "Источник недоступен. Выберите другой экран или ручной режим." :
                limit >= 0 ? "Действует ограничение яркости до " + limit + " %" :
                !panels.Any(p => p.Usable && p.Id != sourceId && c.Linked.Contains(p.Id)) ?
                "Отметьте экраны для синхронизации или настройте гашение." : "Синхронизация включена";
            LimitCause limits;
            int cap = Rules.Cap(c,s,out limits);
            if (s.Decision != null && s.Decision.Cap != cap) { cap = s.Decision.Cap; limits = LimitCause.None; }
            if (confirmed!=null && (!confirmed.Live || stale())) confirmed=null;
            return new View { Panels = panels.Select(x => x.Copy()).ToList(), Status = status, Error = issue,
                TrialReceivers=previewed.Where(x=>x.Value.AttemptedWrite && !x.Value.Reconciled).Select(x=>x.Key).ToArray(),
                AppliedPreview=confirmed, RefusedPreview=refused, JournalUnavailable=!trusted || journalError,
                LaptopInput=input!=null ? c : null,
                Automatic = automatic, ProgramRule = program>=0, Presenting = c.Presenting(s.UtcTicks),
                SourceId = master != null && master.Usable ? master.Id : null,
                SourceHeld=heldSource || (level<0 && previewed.Count!=0),
                Conflict = s.Conflict, Dark = dark, BlockKeys = !active, Level = level, Pending = pending.Count,
                Cap = cap, Limits = limits,
                PowerStates = reasons, StandbyDisplay = wokeEarly.FirstOrDefault(),
                StandbyWarning = wokeEarly.Count > 0 && enabled };
        }

        internal void Stop(bool canRestore)
        {
            if (held) io.Hold(false);
            if (!canRestore) return;
            foreach (string id in pending.ToArray()) {
                if (!External(id)) continue;
                power.Remove(id); // No next tick after exit. Try once despite backoff.
                Power(id, 1, lastStep, () => false);
            }
        }
    }

    // Observe good inventories, not UI events. A refresh or a new primary
    // display must never bring back a correction the user has just removed.
    internal sealed class ColorReconnect
    {
        readonly HashSet<string> attached = new HashSet<string>();
        readonly Dictionary<string,long> waiting = new Dictionary<string,long>();
        int editorEpoch;

        internal void Observe(Config c, View v, State s, long now, int epoch, bool busy,
            Action<Panel,Panel> restore)
        {
            if (editorEpoch!=epoch) { waiting.Clear(); editorEpoch=epoch; }
            if (v==null || v.Panels==null || v.Panels.Count==0 || !String.IsNullOrEmpty(v.Error) ||
                v.Conflict || v.Dark || v.Pending!=0 || !s.Online || s.Locked || s.Display!=1 || s.Lid==0 ||
                !v.Panels.Any(p=>p.BuiltIn && v.Live(p))) return;
            var ids = new HashSet<string>(v.Panels.Select(p=>p.Id));
            if (ids.Count!=v.Panels.Count || ids.Any(id=>!Config.ValidId(id))) return;
            attached.IntersectWith(ids);
            foreach (string id in waiting.Keys.Where(id=>!ids.Contains(id)).ToArray()) waiting.Remove(id);
            var laptop=v.Panels.Find(p=>p.BuiltIn && v.Live(p) && p.Id==v.SourceId);
            bool allowed=c.Enabled && (epoch&1)==0 && c.FollowsLaptop(v.Panels) &&
                v.Panels.Count(p=>p.BuiltIn)==1;
            foreach (Panel p in v.Panels) {
                if (p.BuiltIn) continue;
                if (!allowed || (!c.Linked.Contains(p.Id) && c.Known.Contains(p.Id) &&
                    !c.SyncCandidates.Contains(p.Id))) {
                    attached.Add(p.Id);
                    waiting.Remove(p.Id);
                    continue;
                }
                // The first inventory can arrive before WMI or DDC is ready.
                if (laptop==null || !v.Live(p) || !MonitorCommand.Enabled(v,p.Id) ||
                    !ProbeReport.Allowed(v,s,p.Id)) {
                    if (waiting.ContainsKey(p.Id)) waiting[p.Id]=now+2000;
                    continue;
                }
                if (attached.Add(p.Id)) waiting[p.Id]=now+2000;
                long due;
                if (!waiting.TryGetValue(p.Id,out due) || now<due || busy || !c.Linked.Contains(p.Id)) continue;
                waiting.Remove(p.Id);
                restore(laptop,p);
            }
        }
    }

    // Only coalesce consecutive successful reports from the same snapshot.
    internal sealed class ViewPublisher
    {
        readonly Action<View> report;
        View previous;
        Config shown;

        internal ViewPublisher(Action<View> report) { this.report=report; }
        internal void Update(Config snapshot, View view, bool scan)
        {
            if (!scan && view.LaptopInput==null && shown==snapshot && view.Same(previous)) return;
            report(view);
            previous=view;
            shown=snapshot;
        }

        internal void Failure()
        {
            previous=null;
            shown=null;
            report(new View { Panels=new List<Panel>(), Level=-1, BlockKeys=true,
                Error="Ошибка доступа к экранам. Нажмите «Обновить»." });
        }
    }

    internal sealed partial class Engine : IDisposable
    {
        readonly Sensors sensors;
        readonly Stopwatch clock = Stopwatch.StartNew();
        readonly Controller loop;
        readonly AutoResetEvent signal = new AutoResetEvent(false);
        readonly Thread thread;
        readonly Action<View> report;
        readonly PolicyClient service;
        volatile Config config;
        // Keep cancellation in the same atomic slot as a slider request. An old
        // worker pass can never acknowledge a cancellation it did not observe.
        sealed class PreviewReturn { internal string TargetId; }
        object preview;
        BrightnessPreview savedPoint;
        Config manualRequest;
        internal void PointSaved(BrightnessPreview check) { Interlocked.Exchange(ref savedPoint,check); }
        internal void ManualRequested() { Interlocked.Exchange(ref manualRequest,config); Signal(); }
        string previewTarget;
        volatile bool stop;
        int refresh = 1, changed, revision, topology, readingGeneration;
        readonly DeviceEvents deviceEvents=new DeviceEvents();
        internal bool CurrentLayout(View view)
        {
            return !stop && view!=null && view.DeviceGeneration==deviceEvents.Generation;
        }
        readonly ColorReconnect reconnect = new ColorReconnect();
        int rgbEpoch;
        internal void MarkRgbEditor() { Interlocked.Increment(ref rgbEpoch); Signal(); }

        void RestoreColor(Config snapshot, View view, State state, int rev, bool busy)
        {
            int epoch=Volatile.Read(ref rgbEpoch);
            if (stop || rev!=Volatile.Read(ref revision)) return;
            try {
                reconnect.Observe(snapshot,view,state,clock.ElapsedMilliseconds,epoch,busy,(laptop,target)=>{
                    long deadline=clock.ElapsedMilliseconds+6500;
                    Func<bool> invalid=()=>stop || !config.Enabled || rev!=Volatile.Read(ref revision) ||
                        readingGeneration!=deviceEvents.Generation || epoch!=Volatile.Read(ref rgbEpoch) ||
                        Volatile.Read(ref probe)!=null || clock.ElapsedMilliseconds>=deadline;
                    if (!invalid()) WindowsBalance.RestoreLinked(laptop,target,invalid,
                        command=>Transport.Control(target.Id,command,invalid,target));
                });
            } catch (Exception) {
                // A profile or colour read failure must not discard the brightness inventory.
            }
        }
        ManagementEventWatcher watcher;
        internal Engine(Config c, Action<View> report)
        {
            service = PolicyClient.Installed ? new PolicyClient() : null;
            controlTime = () => clock.ElapsedMilliseconds;
            this.report = report;
            config = c.Copy();
            var devices = new Devices { CancelRead = () => stop || readingGeneration != deviceEvents.Generation };
            loop = new Controller(devices, Prefs.Pending(),()=>clock.ElapsedMilliseconds,BrightnessJournal.Local());
            sensors = new Sensors(InterruptReads,resumed:InvalidateTopology);
            SystemEvents.DisplaySettingsChanged += DisplayChanged;
            thread = new Thread(Run) { IsBackground = true, Name = "LumaPair" };
            thread.Start();
        }

        internal void Configure(Config c, bool scan)
        {
            bool pause = config.Enabled && !c.Enabled;
            Interlocked.Exchange(ref preview,null);
            config = c.Copy();
            if (scan) Interlocked.Exchange(ref refresh, 1);
            if (pause) InterruptReads(); else Signal();
        }
        internal object Preview(BrightnessPreview trial)
        {
            if (trial!=null) previewTarget=trial.TargetId;
            object request=(object)trial ?? new PreviewReturn { TargetId=previewTarget };
            Interlocked.Exchange(ref preview,request);
            Signal();
            return request;
        }
        void InterruptReads() { deviceEvents.Interrupt(false); Signal(); }
        void InvalidateTopology() { InvalidateTopology(false); }
        void InvalidateTopology(bool displayOnly)
        {
            Interlocked.Exchange(ref preview,null);
            Interlocked.Exchange(ref topology,1);
            deviceEvents.Interrupt(displayOnly);
            Signal();
        }
        void DisplayChanged(object sender, EventArgs args) { InvalidateTopology(true); }
        internal void Refresh() { Interlocked.Exchange(ref refresh, 1); Signal(); }
        internal bool ResumeLaptop(View view,Config editable)
        {
            return !stop && view.ResumeLaptop(config,editable);
        }
        void Signal() { Interlocked.Increment(ref revision); signal.Set(); }
        static bool Conflict()
        {
            try {
                using (var service = new ServiceController("MonitorLidControl"))
                    return service.Status != ServiceControllerStatus.Stopped;
            } catch (InvalidOperationException) { return false; }
              catch (System.ComponentModel.Win32Exception) { return false; }
        }

        ManagementEventWatcher Watch()
        {
            ManagementEventWatcher w = null;
            try {
                w = new ManagementEventWatcher(@"root\wmi","SELECT * FROM WmiMonitorBrightnessEvent");
                w.EventArrived += delegate { Interlocked.Exchange(ref changed,1); signal.Set(); };
                w.Start();
                return w;
            } catch (Exception) { if (w != null) w.Dispose(); return null; }
        }
        void Run()
        {
            ThreadPool.QueueUserWorkItem(delegate {
                var subscription = Watch();
                Interlocked.Exchange(ref watcher, subscription);
                if (stop) Unwatch();
            });
            var publisher=new ViewPublisher(report);
            bool conflict = Conflict();
            long checkAt = 0;
            try {
                while (!stop) {
                    long deadline = 0;
                    bool resumeNormal=false;
                    BrightnessPreview trial=null;
                    try {
                        readingGeneration = deviceEvents.Generation;
                        int rev = Volatile.Read(ref revision);
                        long now = clock.ElapsedMilliseconds;
                        bool scan = Interlocked.Exchange(ref refresh,0) != 0;
                        bool hotplug = Interlocked.Exchange(ref topology,0) != 0;
                        bool level = Interlocked.Exchange(ref changed,0) != 0;
                        Config snapshot = config;
                        object request=Volatile.Read(ref preview);
                        trial=request as BrightnessPreview;
                        if (scan || hotplug || now >= checkAt || (snapshot.Enabled && level)) {
                            bool busy = Conflict();
                            if (!busy && busy != conflict) scan = true;
                            conflict = busy;
                            checkAt = now + 5000;
                        }
                        if (hotplug && !conflict && snapshot.Enabled) scan = true;
                        if (hotplug) loop.TopologyChanged(now);
                        var state = new State { Local=sensors.Local, Locked=sensors.Locked, Display=sensors.Display,
                            Suspended=sensors.Suspended, Supply=sensors.Supply, Hour=DateTime.Now.Hour, UtcTicks=DateTime.UtcNow.Ticks,
                            IdleSeconds=sensors.IdleSeconds, Lid=sensors.Lid, Conflict=conflict };
                        if (snapshot.WatchPrograms && state.Online && !state.Locked && state.Display==1 && state.Lid!=0)
                            state.Foreground = ActiveProgram.Read();
                        if (snapshot.Presenting(state.UtcTicks)) {
                            state.IdleSeconds=0;
                            deadline=snapshot.PresentationEnd;
                        }
                        bool connected = service != null && service.Apply(snapshot,state,now);
                        if (snapshot.TimerEnd > state.UtcTicks && (deadline==0 || snapshot.TimerEnd<deadline)) deadline = snapshot.TimerEnd;
                        var saved=Interlocked.Exchange(ref savedPoint,null);
                        if (state.Local) loop.Saved(saved);
                        bool manual=Volatile.Read(ref manualRequest)==snapshot;
                        var view = loop.Step(snapshot, state, now, scan, level,
                            () => stop || rev != Volatile.Read(ref revision),trial,manual);
                        if (manual && rev==Volatile.Read(ref revision))
                            Interlocked.CompareExchange(ref manualRequest,null,snapshot);
                        view.DeviceGeneration=readingGeneration;
                        // Never reactivate an invalidated request when the same
                        // program, brightness or display happens to return.
                        if (trial!=null && view.AppliedPreview==null && rev==Volatile.Read(ref revision))
                            resumeNormal=Object.ReferenceEquals(Interlocked.CompareExchange(ref preview,null,trial),trial);
                        var returning=request as PreviewReturn;
                        if (returning!=null) view.ConfirmReturn(snapshot,returning.TargetId,returning);
                        if (!snapshot.Enabled || !state.Online || state.Locked || state.Lid == 0 ||
                            state.Display == 0 || state.Display == 2 || view.Dark || conflict) Transport.StopReader();
                        view.Service = connected;
                        bool hardwareBusy=Volatile.Read(ref probe)!=null || loop.Animating || trial!=null;
                        CompleteProbe(view,state,rev);
                        RestoreColor(snapshot,view,state,rev,hardwareBusy);
                        if (rev != Volatile.Read(ref revision)) {
                            if (scan) Interlocked.Exchange(ref refresh,1);
                            if (level) Interlocked.Exchange(ref changed,1);
                        } else if (!stop) publisher.Update(snapshot,view,scan);
                    } catch (OperationCanceledException) {
                        // A lid or display event invalidates the current read. Preserve
                        // the previous inventory and process the pending signal now.
                        Interlocked.Exchange(ref refresh,1);
                        CompleteProbe(null,null,-1);
                        continue;
                    } catch (Exception) {
                        resumeNormal=trial!=null &&
                            Object.ReferenceEquals(Interlocked.CompareExchange(ref preview,null,trial),trial);
                        CompleteProbe(null,null,-1);
                        if (!stop) publisher.Failure();
                    }
                    Config current = config;
                    int wait = current.Enabled && !conflict ?
                        (current.Idle || current.DimIdle || current.WatchPrograms || current.Source == Config.Adaptive ||
                        Config.ValidId(current.Source) ? 1000 : 2000) : 5000;
                    if (loop.Animating) wait=Math.Min(wait,140);
                    wait=loop.NextWait(clock.ElapsedMilliseconds,wait);
                    var runningTrial=Volatile.Read(ref preview) as BrightnessPreview;
                    if (resumeNormal) wait=0;
                    else if (runningTrial!=null) {
                        long ticks=runningTrial.Until-Stopwatch.GetTimestamp();
                        wait=(int)Math.Min(wait,Math.Max(0,Math.Ceiling(ticks*1000.0/Stopwatch.Frequency)));
                    }
                    // A timer can expire during device I/O. Recompute immediately
                    // in that case, or let Configure wake us sooner on cancellation.
                    if (deadline > 0) {
                        long remaining = Math.Max(0L, deadline - DateTime.UtcNow.Ticks);
                        wait = (int)Math.Min(wait, (remaining + TimeSpan.TicksPerMillisecond - 1) / TimeSpan.TicksPerMillisecond);
                    }
                    if (signal.WaitOne(wait)) for (int i=0; !stop && i<5 && Volatile.Read(ref changed)==0 &&
                        readingGeneration == deviceEvents.Generation && signal.WaitOne(140); ++i) { }
                }
            } finally {
                if (sensors.Local) loop.Saved(Interlocked.Exchange(ref savedPoint,null));
                Transport.StopReader();
                if (service != null) service.Dispose();
                try { loop.Stop(sensors.Local && !sensors.Suspended && !Conflict()); } catch { }
                Unwatch();
            }
        }
        void Unwatch()
        {
            var w = Interlocked.Exchange(ref watcher,null);
            if (w != null) try { w.Dispose(); } catch { }
        }
        public void Dispose()
        {
            stop = true;
            Transport.Stopping = true;
            signal.Set();
            SystemEvents.DisplaySettingsChanged -= DisplayChanged;
            thread.Join(12000);
            sensors.Dispose();
        }
    }
}
