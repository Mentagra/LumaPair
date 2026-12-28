using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace LumaPair
{
    // Times are local minutes. Day bits identify the start day, Monday first.
    internal sealed class WeeklyInterval
    {
        internal const int MaxCount = 64;
        internal readonly int Days, Start, End, From, To;
        internal readonly bool Enabled;

        internal WeeklyInterval(int days, int start, int end, int from, int to, bool enabled = true)
        {
            Days = days;
            Start = start;
            End = end;
            From = from;
            To = to;
            Enabled = enabled;
        }

        int Duration { get { return (End - Start + 1440) % 1440; } }

        internal bool Includes(int day) { return (Days & (1 << day)) != 0; }

        // Validate the entire week, including Sunday night spilling into Monday.
        // Disabled entries reserve their slots so enabling one is always safe.
        internal static bool Valid(IList<WeeklyInterval> items)
        {
            if (items == null || items.Count > MaxCount) return false;
            if (items.Count == 0) return true;
            var occupied = new bool[7 * 1440];
            foreach (var item in items) {
                if (item == null || item.Days < 1 || item.Days > 127 ||
                    item.Start < 0 || item.Start >= 1440 || item.End < 0 || item.End >= 1440 ||
                    item.Start == item.End || item.From < 0 || item.From > 100 ||
                    item.To < 0 || item.To > 100) return false;
                for (int day = 0; day < 7; day++) {
                    if (!item.Includes(day)) continue;
                    int start = day * 1440 + item.Start;
                    int end = start + item.Duration;
                    for (int m = start; m < end; m++) {
                        int minute = m % occupied.Length;
                        if (occupied[minute]) return false;
                        occupied[minute] = true;
                    }
                }
            }
            return true;
        }

        internal int Level(int day, long ticks)
        {
            if (!Enabled) return -1;
            long elapsed = ticks - Start * TimeSpan.TicksPerMinute;
            if (elapsed < 0) {
                elapsed += TimeSpan.TicksPerDay;
                day = (day + 6) % 7;
            }
            long duration = Duration * TimeSpan.TicksPerMinute;
            if (elapsed >= duration || !Includes(day)) return -1;
            // Half-open slots [start, end). Round the interpolated level, not the delta.
            return (int)((From * (duration - elapsed) + To * elapsed + duration / 2) / duration);
        }

        internal string Encode()
        {
            return String.Format(CultureInfo.InvariantCulture,"{0},{1},{2},{3},{4},{5}",
                Days,Start,End,From,To,Enabled ? 1 : 0);
        }

        internal static WeeklyInterval Parse(string record)
        {
            if (record == null || record.Length > 23) return null;
            var fields = record.Split(',');
            if (fields.Length != 6) return null;
            var n = new int[6];
            for (int i = 0; i < n.Length; i++)
                if (!Int32.TryParse(fields[i],NumberStyles.None,CultureInfo.InvariantCulture,out n[i])) return null;
            var entry = new WeeklyInterval(n[0],n[1],n[2],n[3],n[4],n[5] == 1);
            return entry.Encode() == record ? entry : null;
        }
    }

    internal sealed partial class Config
    {
        WeeklyInterval[] weekly = new WeeklyInterval[0];

        internal int WeeklyLevel(DateTime local)
        {
            int day = ((int)local.DayOfWeek + 6) % 7;
            long ticks = local.TimeOfDay.Ticks;
            foreach (var item in weekly) {
                int value = item.Level(day,ticks);
                if (value >= 0) return value;
            }
            return -1;
        }

        internal void CopyWeekly()
        {
            if (weekly.Length > 0) weekly = (WeeklyInterval[])weekly.Clone();
        }

        internal List<WeeklyInterval> WeeklyDraft() { return weekly.ToList(); }

        internal bool SetWeekly(IList<WeeklyInterval> items)
        {
            if (!WeeklyInterval.Valid(items)) return false;
            weekly = items.ToArray();
            return true;
        }

        internal string[] WriteWeekly() { return weekly.Select(item => item.Encode()).ToArray(); }

        internal void ReadWeekly(string[] values)
        {
            // One corrupt entry invalidates the schedule rather than applying a partial plan.
            if (values == null || values.Length > WeeklyInterval.MaxCount ||
                !SetWeekly(Array.ConvertAll(values,WeeklyInterval.Parse))) weekly = new WeeklyInterval[0];
        }
    }
}
