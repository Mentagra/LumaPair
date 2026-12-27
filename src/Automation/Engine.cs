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
        internal virtual List<Panel> Scan() { return Transport.Scan(); }
        internal virtual int Read(string id) { return Transport.Read("internal",id); }
        internal virtual int ReadExternal(string id) { return Transport.Read("external",id); }
        internal virtual int CheckPower(string id) { return Transport.Read("state",id); }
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
        public bool Conflict, Dark, BlockKeys, Service, StandbyWarning;

        internal bool Same(View previous)
        {
            if (previous == null || previous.Service != Service || previous.StandbyWarning != StandbyWarning ||
                Level != previous.Level || Status != previous.Status ||
                Error != previous.Error || Pending != previous.Pending || Conflict != previous.Conflict ||
                Dark != previous.Dark || BlockKeys != previous.BlockKeys || Panels.Count != previous.Panels.Count) return false;
            for (int i=0; i<Panels.Count; ++i) {
                Panel a = Panels[i], b = previous.Panels[i];
                if (a.Id != b.Id || a.Name != b.Name || a.Connection != b.Connection ||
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
            internal bool Wake, VerifyOff, Silent;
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
        readonly Retry scan = new Retry(), holdRetry = new Retry();
        List<Panel> panels = new List<Panel>();
        long readAt, settleUntil, lastStep;
        int lastManual = -1;
        bool held, running, first = true;
        string lastSource;

        internal Controller(Devices io, HashSet<string> pending)
        {
            this.io = io;
            this.pending = pending;
            foreach (string id in pending) power[id] = new Retry { Due = 2000, VerifyOff = true };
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
                    attempt.Silent = true;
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

        bool UpdatePower(Config c, State s, long now, Func<bool> stale)
        {
            if (c.Deep || !(c.Lid || c.Idle || c.Lock)) wokeEarly.Clear();
            else if (wokeEarly.Count != 0) wokeEarly.IntersectWith(c.Blackout);
            bool hold = Rules.KeepAwake(c,s);
            if (held == hold) holdRetry.Reset(0);
            else if (now >= holdRetry.Due) {
                if (io.Hold(hold)) { held = hold; holdRetry.Reset(0); }
                else holdRetry.Fail(now, "Windows не приняла запрос на предотвращение сна");
            }

            bool blank = Rules.Sleeping(c,s);
            // Losing AC releases the sleep hold, but never wakes a screen just blanked by the lid.
            // At startup a pending restore may arrive before the first lid
            // notification. Wait briefly for it, but never strand a desktop without a lid.
            bool awaitingLid = s.Lid < 0 && now < 4000;
            bool retain = Rules.Working(c,s) && c.Lid && (s.Lid == 0 || awaitingLid) && pending.Overlaps(c.Blackout);
            bool dark = blank || retain;
            if (!s.Online || s.Conflict) return dark;
            foreach (string id in power.Keys.ToArray())
                if (!pending.Contains(id) && (!blank || !c.Blackout.Contains(id))) power.Remove(id);
            foreach (string id in pending.ToArray()) {
                if (stale()) return dark;
                if ((dark && c.Blackout.Contains(id)) || !External(id)) continue;
                if (Power(id, 1, now, stale)) settleUntil = now + 1600;
            }
            if (blank || (retain && !awaitingLid)) foreach (string id in c.Blackout) {
                if (stale()) break;
                if (External(id) && (blank || pending.Contains(id)))
                    Power(id, c.Deep ? 5 : 4, now, stale);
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
                bool missing = source != "manual" && (chosen == null || !chosen.Usable) &&
                    (source != "auto" || Config.ValidId(lastSource) || panels.Any(p => p.BuiltIn && !p.Usable));
                if (panels.Count == 0 || missing || panels.Any(p => !p.Usable && c.Linked.Contains(p.Id))) scan.Fail(now, null);
                else scan.Reset(now + 90000);
                readAt = now + (chosen != null && !chosen.BuiltIn ? 3000 : 16000);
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
            bool enabled = Rules.Working(c,s);
            bool dark = UpdatePower(c, s, now, stale);
            bool readable = s.Online && !s.Locked && s.Display != 0 && s.Display != 2 && s.Lid != 0;
            bool active = readable && enabled && !dark && now >= settleUntil;
            // A user can change a detached receiver independently. Neither the
            // previous command nor the cached level is authoritative on relink.
            bool relink = active && running && c.Linked.Any(id => !lastLinked.Contains(id));
            bool requested = first || refresh || relink;
            bool moved = active && c.Source == "manual" && lastManual != c.Manual;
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
            running = active && (running || scanned);
            string sourceId = c.Resolve(panels);
            Panel master = panels.Find(p => p.Id == sourceId);
            if (master != null && pending.Contains(master.Id)) master = null;
            if (active && !scanned && master != null && master.Usable && (sourceId != lastSource ||
                (master.BuiltIn && levelChanged) || now >= readAt) && !stale()) {
                readAt = now + (master.BuiltIn ? 16000 : 3000);
                try { master.Percent = master.BuiltIn ? io.Read(master.Id) : io.ReadExternal(master.Id); }
                catch (Exception) { master.Percent = -1; }
                if (!master.Usable) scan.Fail(now, null);
            }
            if (!stale() && (master != null || c.Source != "auto")) lastSource = sourceId;
            // A screen may return to being a target after its brightness was
            // changed while it was the source. Its previous command is stale.
            if (master != null) lastTarget.Remove(master.Id);
            int level = sourceId == "manual" ? c.Manual : master != null && master.Usable ? master.Percent : -1;
            int limit = -1;
            if (active && level >= 0) foreach (var p in panels) {
                if (stale()) break;
                if (p.Id == sourceId || !p.Usable || !c.Linked.Contains(p.Id) || pending.Contains(p.Id)) continue;
                int goal = Rules.Target(c, s, level, p.Id);
                // An offset alone is not a power, schedule, idle or timer cap.
                if (goal >= 0 && goal < Math.Min(100, level + c.Offset(p.Id))) limit = goal;
                int previous;
                if (!Rules.CanWrite(c,p,sourceId,goal) ||
                    (lastTarget.TryGetValue(p.Id,out previous) && previous == goal)) continue;
                Write(p, goal, now);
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
            return new View { Panels = panels.Select(x => x.Copy()).ToList(), Status = status, Error = issue,
                Conflict = s.Conflict, Dark = dark, BlockKeys = !active, Level = level, Pending = pending.Count,
                StandbyWarning = wokeEarly.Count > 0 && enabled && !c.Deep };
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

    internal sealed class Engine : IDisposable
    {
        readonly Sensors sensors;
        readonly Controller loop;
        readonly AutoResetEvent signal = new AutoResetEvent(false);
        readonly Thread thread;
        readonly Action<View> report;
        readonly PolicyClient service = PolicyClient.Installed ? new PolicyClient() : null;
        volatile Config config;
        volatile bool stop;
        int refresh = 1, changed, revision, topology;
        ManagementEventWatcher watcher;
        internal Engine(Config c, Action<View> report)
        {
            this.report = report;
            config = c.Copy();
            loop = new Controller(new Devices(), Prefs.Pending());
            sensors = new Sensors(Signal);
            SystemEvents.DisplaySettingsChanged += DisplayChanged;
            thread = new Thread(Run) { IsBackground = true, Name = "LumaPair" };
            thread.Start();
        }

        internal void Configure(Config c, bool scan)
        {
            config = c.Copy();
            if (scan) Interlocked.Exchange(ref refresh, 1);
            Signal();
        }
        void DisplayChanged(object sender, EventArgs args) { Interlocked.Exchange(ref topology,1); Signal(); }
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
            var clock = Stopwatch.StartNew();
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
                        bool connected = service != null && service.Apply(snapshot,state,now);
                        if (snapshot.TimerEnd > state.UtcTicks) deadline = snapshot.TimerEnd;
                        var view = loop.Step(snapshot, state, now, scan, level, () => stop || rev != Volatile.Read(ref revision));
                        view.Service = connected;
                        if (rev != Volatile.Read(ref revision)) {
                            if (scan) Interlocked.Exchange(ref refresh,1);
                            if (level) Interlocked.Exchange(ref changed,1);
                        } else if (!stop && (scan || shown != snapshot || !view.Same(previous))) {
                            report(view);
                            previous = view;
                            shown = snapshot;
                        }
                    } catch (Exception) {
                        if (!stop) report(new View { Panels = new List<Panel>(), Level = -1,
                            Error = "Ошибка доступа к экранам. Нажмите «Обновить»." });
                    }
                    Config current = config;
                    int wait = current.Enabled && !conflict ?
                        (current.Idle || current.DimIdle || Config.ValidId(current.Source) ? 1000 : 2000) : 5000;
                    // A timer can expire during device I/O. Recompute immediately
                    // in that case, or let Configure wake us sooner on cancellation.
                    if (deadline > 0) {
                        long remaining = Math.Max(0L, deadline - DateTime.UtcNow.Ticks);
                        wait = (int)Math.Min(wait, (remaining + TimeSpan.TicksPerMillisecond - 1) / TimeSpan.TicksPerMillisecond);
                    }
                    if (signal.WaitOne(wait)) for (int i=0; !stop && i<5 && signal.WaitOne(140); ++i) { }
                }
            } finally {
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
