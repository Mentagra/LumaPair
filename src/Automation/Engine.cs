using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Management;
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

    internal sealed class View
    {
        public List<Panel> Panels;
        public string Status, Error;
        public int Level, Pending;
        public string SourceId;
        internal string ActiveSource(Config c)
        {
            // A displayed inventory can include a panel whose wake is not yet
            // confirmed. Its cached percentage must not become a new source.
            if (SourceId == null && Pending > 0 && Level < 0) return null;
            if (c.Source == Config.Adaptive && SourceId != null && Panels.Any(p=>p.Id==SourceId && Live(p) && c.IsCandidate(p)))
                return SourceId;
            string id = c.Resolve(Panels.Where(Live));
            return Config.ValidId(id) && Panels.Any(p=>p.Id==id && Live(p)) ? id : null;
        }
        public int Cap = 100;
        public LimitCause Limits;
        public bool Conflict, Dark, BlockKeys, Service, StandbyWarning;
        internal bool Automatic, ProgramRule, Presenting;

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
            if (previous == null || previous.Service != Service || previous.StandbyWarning != StandbyWarning ||
                Automatic != previous.Automatic || ProgramRule != previous.ProgramRule || Presenting != previous.Presenting ||
                Limits != previous.Limits || Cap != previous.Cap || Level != previous.Level ||
                SourceId != previous.SourceId || Status != previous.Status ||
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
        readonly AdaptiveSync adaptive = new AdaptiveSync();
        readonly Transitions fades = new Transitions();
        internal bool Animating { get { return fades.Pending; } }
        readonly Retry scan = new Retry(), holdRetry = new Retry();
        List<Panel> panels = new List<Panel>();
        long readAt, settleUntil, lastStep, stableSince;
        int pollScale = 1;
        int lastManual = -1;
        bool held, running, first = true;
        string lastSource;

        readonly Func<long> clock;
        long Completed(long started) { return clock==null ? started : Math.Max(started,clock()); }

        internal Controller(Devices io, HashSet<string> pending, Func<long> clock = null)
        {
            this.io = io;
            this.clock = clock;
            this.pending = pending;
            foreach (string id in pending) power[id] = new Retry { Due = 2000, VerifyOff = true, HeldByLid = true };
        }

        internal void TopologyChanged(long now)
        {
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

        void Scan(Config c, long now)
        {
            try {
                panels = io.Scan();
                foreach (Panel p in panels) if (p.BuiltIn) builtIns.Add(p.Id);
                lastTarget.Clear();
                string source = c.Resolve(panels);
                Panel chosen = panels.Find(p => p.Id == source);
                bool missing = source != "manual" && source != Config.Adaptive && (chosen == null || !chosen.Usable) &&
                    (source != "auto" || Config.ValidId(lastSource) || panels.Any(p => p.BuiltIn && !p.Usable));
                if (panels.Count == 0 || missing || panels.Any(p => !p.Usable && c.Linked.Contains(p.Id))) scan.Fail(now, null);
                else scan.Reset(now + 90000);
                readAt = now + pollScale * (chosen != null && !chosen.BuiltIn ? 3000 : 16000);
            } catch (OperationCanceledException) {
                scan.Due = now;
                throw;
            } catch (Exception ex) {
                panels.Clear();
                scan.Fail(now, ex is TimeoutException ? Transport.Timeout : Transport.Failure);
            }
        }

        void Write(Panel p, int goal, long now)
        {
            Retry attempt;
            if (!writes.TryGetValue(p.Id, out attempt)) writes[p.Id] = attempt = new Retry();
            if (now < attempt.Due) {
                scan.Due = Math.Min(scan.Due, attempt.Due);
                return;
            }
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
        }

        internal View Step(Config c, State s, long now, bool refresh, bool levelChanged, Func<bool> stale)
        {
            lastStep = now;
            if (c.Presenting(s.UtcTicks)) s.IdleSeconds = 0;
            bool enabled = Rules.Working(c,s);
            Dictionary<string,PowerEvent> reasons;
            bool dark = UpdatePower(c,s,now,stale,out reasons);
            bool readable = s.Online && !s.Locked && s.Display != 0 && s.Display != 2 && s.Lid != 0;
            bool active = readable && enabled && !dark && now >= settleUntil;
            bool follow = c.Source == Config.Adaptive;
            if (!follow || !active) adaptive.Reset(follow || (c.Source=="manual" && c.LastSource==Config.Adaptive));
            // A user can change a detached receiver independently. Neither the
            // previous command nor the cached level is authoritative on relink.
            bool relink = active && running && c.Linked.Any(id => !lastLinked.Contains(id));
            bool requested = first || refresh || relink || (active && follow && !adaptive.Started);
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
            if (scanned) Scan(c, now);
            // The UI commits any matching workspace before the first write.
            bool changeDesk=active && c.WorkspaceChanged(panels);
            if (changeDesk) active = false;
            if (!active || scanned || relink || c.FadeMs==0 || !lastLinked.SetEquals(c.Linked)) fades.Reset();
            running = (active || changeDesk) && (running || scanned);
            string sourceId;
            if (follow) {
                if (active && !stale()) {
                    if (!adaptive.Observe(c,panels,pending,io,now,scanned,levelChanged,stale,pollScale))
                        scan.Fail(now,null);
                    if (adaptive.InputChanged) stableSince = now;
                    if (adaptive.Leader != lastSource) lastTarget.Clear();
                }
                sourceId = adaptive.Leader ?? Config.Adaptive;
            } else sourceId = c.Resolve(panels);
            Panel master = panels.Find(p => p.Id == sourceId);
            if (master != null && (pending.Contains(master.Id) || (follow && !c.IsCandidate(master)))) master = null;
            if (!follow && active && !scanned && master != null && master.Usable && (sourceId != lastSource ||
                (master.BuiltIn && levelChanged) || now >= readAt) && !stale()) {
                int before = master.Percent;
                try { master.Percent = master.BuiltIn ? io.Read(master.Id) : io.ReadExternal(master.Id); }
                catch (OperationCanceledException) { readAt = now; throw; }
                catch (Exception) { master.Percent = -1; }
                if (master.Percent != before) stableSince = now;
                readAt = now + (master.BuiltIn ? 16000 : 3000) * (master.Percent == before ? pollScale : 1);
                if (!master.Usable) scan.Fail(now, null);
            }
            if (!stale() && (master != null || c.Source != "auto")) lastSource = sourceId;
            // A screen may return to being a target after its brightness was
            // changed while it was the source. Its previous command is stale.
            if (master != null) { lastTarget.Remove(master.Id); fades.Drop(master.Id); }
            int level = sourceId == "manual" ? c.Manual : master != null && master.Usable ? master.Percent : -1;
            // Temporary levels affect receivers only. Never overwrite the source
            // or a manual override, so leaving the application can restore both.
            int program = active && c.FollowRules ? c.ProgramLevel(s.Foreground) : -1;
            int schedule = active && c.FollowRules && program < 0 && s.UtcTicks>0 &&
                s.UtcTicks<=DateTime.MaxValue.Ticks ?
                c.WeeklyLevel(new DateTime(s.UtcTicks,DateTimeKind.Utc).ToLocalTime()) : -1;
            bool automatic = program>=0 || schedule>=0;
            if (automatic) level = program>=0 ? program : schedule;
            if (level<0) fades.Reset();
            int ceiling = s.Decision == null ? Rules.Cap(c,s) : s.Decision.Cap;
            int limit = -1;
            if (active && level >= 0) foreach (var p in panels) {
                if (stale()) break;
                if (p.Id == sourceId || !p.Usable || !c.Linked.Contains(p.Id) || pending.Contains(p.Id)) {
                    fades.Drop(p.Id);
                    continue;
                }
                // Use the power decision for the connected inventory. A saved
                // monitor on a different desk may still match a global rule.
                int wanted = automatic ? c.SharedTarget(p.Id,level) : c.Requested(p.Id,level);
                int goal = automatic ? Math.Min(wanted,ceiling) : Rules.Target(c, s, level, p.Id, dark);
                // An offset alone is not a power, schedule, idle or timer cap.
                if (goal >= 0 && goal < wanted) limit = goal;
                int previous;
                if (!Rules.CanWrite(c,p,sourceId,goal) ||
                    (lastTarget.TryGetValue(p.Id,out previous) && previous == goal)) {
                    fades.Drop(p.Id);
                    continue;
                }
                // A new cap or a hardware range takes effect at once, even in a fade.
                int duration = schedule>=0 || p.Percent>ceiling || c.ClampLevel(p.Id,p.Percent)!=p.Percent ? 0 : c.FadeMs;
                int step = fades.Next(p.Id,p.Percent,goal,duration,now);
                if (step==p.Percent || (lastTarget.TryGetValue(p.Id,out previous) && previous==step)) continue;
                int previousLevel = p.Percent;
                Write(p, step, now);
                if (!p.Usable) fades.Drop(p.Id);
                if (follow) adaptive.Accept(p,previousLevel,Completed(now));
            }
            if (!stale()) {
                lastManual = active && sourceId == "manual" ? c.Manual : -1;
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
            return new View { Panels = panels.Select(x => x.Copy()).ToList(), Status = status, Error = issue,
                Automatic = automatic, ProgramRule = program>=0, Presenting = c.Presenting(s.UtcTicks),
                SourceId = master != null && master.Usable ? master.Id : null,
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

    internal sealed partial class Engine : IDisposable
    {
        readonly Sensors sensors;
        readonly Stopwatch clock = Stopwatch.StartNew();
        readonly Controller loop;
        readonly AutoResetEvent signal = new AutoResetEvent(false);
        readonly Thread thread;
        readonly Action<View> report;
        readonly PolicyClient service = PolicyClient.Installed ? new PolicyClient() : null;
        volatile Config config;
        volatile bool stop;
        int refresh = 1, changed, revision, topology, urgent, readingGeneration;
        ManagementEventWatcher watcher;
        internal Engine(Config c, Action<View> report)
        {
            this.report = report;
            config = c.Copy();
            var devices = new Devices { CancelRead = () => stop || readingGeneration != Volatile.Read(ref urgent) };
            loop = new Controller(devices, Prefs.Pending(),()=>clock.ElapsedMilliseconds);
            sensors = new Sensors(InterruptReads);
            SystemEvents.DisplaySettingsChanged += DisplayChanged;
            thread = new Thread(Run) { IsBackground = true, Name = "LumaPair" };
            thread.Start();
        }

        internal void Configure(Config c, bool scan)
        {
            bool pause = config.Enabled && !c.Enabled;
            config = c.Copy();
            if (scan) Interlocked.Exchange(ref refresh, 1);
            if (pause) InterruptReads(); else Signal();
        }
        void InterruptReads() { Interlocked.Increment(ref urgent); Signal(); }
        void DisplayChanged(object sender, EventArgs args) { Interlocked.Exchange(ref topology,1); InterruptReads(); }
        internal void Refresh() { Interlocked.Exchange(ref refresh, 1); Signal(); }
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
            View previous = null;
            Config shown = null;
            bool conflict = Conflict();
            long checkAt = 0;
            try {
                while (!stop) {
                    long deadline = 0;
                    try {
                        readingGeneration = Volatile.Read(ref urgent);
                        int rev = Volatile.Read(ref revision);
                        long now = clock.ElapsedMilliseconds;
                        bool scan = Interlocked.Exchange(ref refresh,0) != 0;
                        bool hotplug = Interlocked.Exchange(ref topology,0) != 0;
                        bool level = Interlocked.Exchange(ref changed,0) != 0;
                        Config snapshot = config;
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
                        var view = loop.Step(snapshot, state, now, scan, level, () => stop || rev != Volatile.Read(ref revision));
                        if (!snapshot.Enabled || !state.Online || state.Locked || state.Lid == 0 ||
                            state.Display == 0 || state.Display == 2 || view.Dark || conflict) Transport.StopReader();
                        view.Service = connected;
                        CompleteProbe(view,state,rev);
                        if (rev != Volatile.Read(ref revision)) {
                            if (scan) Interlocked.Exchange(ref refresh,1);
                            if (level) Interlocked.Exchange(ref changed,1);
                        } else if (!stop && (scan || shown != snapshot || !view.Same(previous))) {
                            report(view);
                            previous = view;
                            shown = snapshot;
                        }
                    } catch (OperationCanceledException) {
                        // A lid or display event invalidates the current read. Preserve
                        // the previous inventory and process the pending signal now.
                        Interlocked.Exchange(ref refresh,1);
                        CompleteProbe(null,null,-1);
                        continue;
                    } catch (Exception) {
                        CompleteProbe(null,null,-1);
                        if (!stop) report(new View { Panels = new List<Panel>(), Level = -1,
                            Error = "Ошибка доступа к экранам. Нажмите «Обновить»." });
                    }
                    Config current = config;
                    int wait = current.Enabled && !conflict ?
                        (current.Idle || current.DimIdle || current.WatchPrograms || current.Source == Config.Adaptive ||
                        Config.ValidId(current.Source) ? 1000 : 2000) : 5000;
                    if (loop.Animating) wait=Math.Min(wait,140);
                    // A timer can expire during device I/O. Recompute immediately
                    // in that case, or let Configure wake us sooner on cancellation.
                    if (deadline > 0) {
                        long remaining = Math.Max(0L, deadline - DateTime.UtcNow.Ticks);
                        wait = (int)Math.Min(wait, (remaining + TimeSpan.TicksPerMillisecond - 1) / TimeSpan.TicksPerMillisecond);
                    }
                    if (signal.WaitOne(wait)) for (int i=0; !stop && i<5 &&
                        readingGeneration == Volatile.Read(ref urgent) && signal.WaitOne(140); ++i) { }
                }
            } finally {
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
