using System;
using System.Collections.Generic;
using System.Linq;

namespace LumaPair
{
    // The controller thread owns this state. A source is elected only from
    // selected, readable screens. Hot-plug is an inventory event, not input.
    internal sealed class AdaptiveSync
    {
        sealed class Sample
        {
            internal int Level, Before;
            internal long EchoUntil;
        }

        readonly Dictionary<string,Sample> samples = new Dictionary<string,Sample>();
        long nextExternal, nextInternal;
        int cursor, previousScale = 1;
        internal bool InputChanged { get; private set; }
        internal string Leader { get; private set; }
        internal bool Started { get; private set; }

        internal void Reset(bool keepLeader)
        {
            Started = false;
            if (!keepLeader) Leader = null;
            samples.Clear();
            cursor = 0;
            nextExternal = nextInternal = 0;
        }

        // Use the confirmed hardware step, not the requested target. Some displays
        // round 37% to 40%. Delayed WMI notifications must not reverse the pair.
        internal void Accept(Panel panel, int before, long now)
        {
            if (!panel.Usable) {
                samples.Remove(panel.Id);
                return;
            }
            samples[panel.Id] = new Sample { Level=panel.Percent, Before=before, EchoUntil=now+1200 };
        }

        internal bool Observe(Config c, List<Panel> panels, HashSet<string> pending, Devices io,
            long now, bool scanned, bool changed, Func<bool> stale, int pollScale = 1)
        {
            InputChanged = false;
            if (previousScale > pollScale) {
                nextExternal = Math.Min(nextExternal,now+3000);
                nextInternal = Math.Min(nextInternal,now+16000);
            }
            previousScale = pollScale;
            var eligible = panels.Where(p=>c.IsCandidate(p) && !pending.Contains(p.Id)).ToList();
            foreach (var id in samples.Keys.Where(id=>!eligible.Any(p=>p.Id==id)).ToArray()) samples.Remove(id);
            bool healthy = true;
            if (scanned) {
                nextExternal = now + 3000 * pollScale;
                nextInternal = now + 16000 * pollScale;
            }
            if (!scanned && (changed || now >= nextInternal)) {
                nextInternal = now + 16000 * pollScale;
                foreach (var panel in eligible.Where(p=>p.BuiltIn)) {
                    if (stale()) return true;
                    healthy &= Read(panel,io,stale);
                }
            }
            if (!scanned && !stale() && now >= nextExternal) {
                // One bounded DDC read per interval. ReadExternal checks power
                // and physical identity before it accesses the brightness VCP.
                nextExternal = now+3000 * pollScale;
                var external = eligible.Where(p=>!p.BuiltIn).ToArray();
                if (external.Length != 0) {
                    cursor %= external.Length;
                    healthy &= Read(external[cursor++],io,stale);
                }
            }
            if (stale()) return true;
            Started = true;
            Panel input = null;
            foreach (var panel in eligible) {
                if (!panel.Usable) { samples.Remove(panel.Id); continue; }
                Sample old;
                if (samples.TryGetValue(panel.Id,out old) && panel.Percent != old.Level) {
                    if (now < old.EchoUntil && panel.Percent == old.Before) {
                        // A fast manual return to the old level can look like a queued
                        // notification. Verify once the short echo interval has passed.
                        if (panel.BuiltIn) nextInternal = Math.Min(nextInternal,old.EchoUntil);
                        panel.Percent = old.Level;
                        continue;
                    }
                    // If two controls changed between polls, prefer a live WMI event.
                    if (input == null || (changed && panel.BuiltIn)) input = panel;
                }
                if (old == null || panel.Percent != old.Level) samples[panel.Id] = new Sample { Level=panel.Percent };
            }
            if (input != null) { Leader = input.Id; InputChanged = true; }
            if (!eligible.Any(p=>p.Id==Leader && p.Usable)) {
                var fallback = eligible.Where(p=>p.Usable).OrderByDescending(p=>p.BuiltIn).FirstOrDefault();
                Leader = fallback == null ? null : fallback.Id;
            }
            return healthy;
        }

        static bool Read(Panel panel, Devices io, Func<bool> stale)
        {
            int n;
            try { n = panel.BuiltIn ? io.Read(panel.Id) : io.ReadExternal(panel.Id); }
            catch (OperationCanceledException) { throw; }
            catch (Exception) { n = -1; }
            if (stale()) return true;
            panel.Percent = n;
            return panel.Usable;
        }
    }
}
