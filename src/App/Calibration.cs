using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace LumaPair
{
    internal sealed partial class Config
    {
        // Curves use equally spaced source levels. Stored arrays never escape and
        // are replaced rather than mutated, so a worker snapshot can share them.
        static readonly int[] linear = { 0, 25, 50, 75, 100 };
        Dictionary<string,int[]> curves = new Dictionary<string,int[]>();

        internal int[] Calibration(string id)
        {
            int[] values;
            return (int[])(id != null && curves.TryGetValue(id,out values) ? values : linear).Clone();
        }

        internal static bool ValidCurve(int[] values)
        {
            if (values == null || values.Length != 5 || values[0] < 0 || values[4] > 100) return false;
            for (int i=1; i<5; ++i)
                if (values[i] < values[i-1]) return false;
            return true;
        }

        internal bool SetCalibration(string id, int[] values)
        {
            if (!ValidId(id) || !ValidCurve(values)) return false;
            if (values.SequenceEqual(linear)) curves.Remove(id);
            else curves[id] = (int[])values.Clone();
            Individual.Remove(id);
            return true;
        }

        internal static int Interpolate(int[] values, int level)
        {
            if (level <= 0) return values[0];
            if (level >= 100) return values[4];
            int index = level / 25, delta = level % 25;
            return (values[index] * (25-delta) + values[index+1] * delta + 12) / 25;
        }

        internal int Calibrated(string id, int level)
        {
            int[] values;
            return id != null && curves.TryGetValue(id,out values) ? Interpolate(values,level) : level;
        }

        internal void ReadCalibration(string[] records)
        {
            if (records == null) return;
            foreach (var record in records) {
                if (record == null || record.Length < 74 || record.Length > 84 || record[64] != '=') continue;
                var fields = record.Substring(65).Split(',');
                if (fields.Length != 5) continue;
                var values = new int[5];
                int i = 0;
                for (; i < 5; ++i)
                    if (fields[i].Length > 3 || !Int32.TryParse(fields[i],NumberStyles.None,
                        CultureInfo.InvariantCulture,out values[i])) break;
                if (i == 5) SetCalibration(record.Substring(0,64), values);
            }
        }

        internal string[] WriteCalibration()
        {
            return curves.Select(pair => pair.Key + "=" + String.Join(",",
                pair.Value.Select(n=>n.ToString(CultureInfo.InvariantCulture)))).ToArray();
        }
    }
}
