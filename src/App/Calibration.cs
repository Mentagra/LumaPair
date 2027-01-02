using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace LumaPair
{
    internal sealed partial class Config
    {
        // Curves are replaced atomically. Their arrays never escape, so a
        // worker snapshot can share the entries with the editable profile.
        static readonly int[] linear = { 0, 25, 50, 75, 100 };
        sealed class Curve
        {
            internal readonly int[] Basis,Points,Table;
            internal readonly string Source,Record;

            internal Curve(string id,int[] basis,string source=null,int[] points=null,int[] table=null)
            {
                Basis=(int[])basis.Clone();
                if (points==null) {
                    Record=id+"="+String.Join(",",Basis.Select(n=>n.ToString(CultureInfo.InvariantCulture)));
                    return;
                }
                Source=source;
                Points=(int[])points.Clone();
                Table=table;
                Record=EncodeMeasured(id,source,Basis,Points);
            }
        }
        Dictionary<string,Curve> curves = new Dictionary<string,Curve>();

        internal int[] Calibration(string id)
        {
            Curve curve;
            if (id==null || !curves.TryGetValue(id,out curve)) return (int[])linear.Clone();
            if (curve.Table==null) return (int[])curve.Basis.Clone();
            return linear.Select(x=>curve.Table[x]).ToArray();
        }

        internal int[] Measured(string id,string sourceId)
        {
            Curve curve;
            if (id!=null && curves.TryGetValue(id,out curve) && curve.Points!=null &&
                String.Equals(curve.Source,sourceId,StringComparison.OrdinalIgnoreCase))
                return (int[])curve.Points.Clone();
            return Enumerable.Repeat(-1,101).ToArray();
        }

        internal int[] MeasurementBasis(string id)
        {
            Curve curve;
            return id!=null && curves.TryGetValue(id,out curve) && curve.Points!=null ?
                (int[])curve.Basis.Clone() : null;
        }

        internal int[] ConfirmedLevels(string id)
        {
            Curve curve;
            return id!=null && curves.TryGetValue(id,out curve) && curve.Points!=null ?
                (int[])curve.Points.Clone() : null;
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
            var candidate=Copy();
            if (!candidate.ApplyCalibration(id,values) || !candidate.CalibrationFits()) return false;
            AcceptCalibration(id,candidate);
            return true;
        }

        // Profile validation decodes a complete copy. Loading a single record
        // must not start another profile validation or check a partial frame.
        bool ApplyCalibration(string id,int[] values)
        {
            if (!ValidId(id) || !ValidCurve(values)) return false;
            if (values.SequenceEqual(linear)) curves.Remove(id);
            else curves[id] = new Curve(id,values);
            RemoveIndividual(id);
            return true;
        }

        // Publish just the saved curve and adjustment into the existing UI
        // profile. The immutable curve may be shared, its dictionary may not.
        internal void AcceptCalibration(string id,Config saved)
        {
            Curve curve;
            if (saved.curves.TryGetValue(id,out curve)) curves[id]=curve;
            else curves.Remove(id);
            SetOffset(id,saved.Offset(id));
        }

        // Keep the denominator 25 until the final rounding step.
        static int WeightedLevel(int[] values,int level)
        {
            if (level <= 0) return values[0]*25;
            if (level >= 100) return values[4]*25;
            int index = level / 25, delta = level % 25;
            return values[index]*(25-delta)+values[index+1]*delta;
        }

        internal static int Interpolate(int[] values, int level)
        {
            return (WeightedLevel(values,level)+12)/25;
        }

        internal static int[] FitMeasured(int[] basis,int[] points)
        {
            if (!ValidCurve(basis) || points==null || points.Length!=101) return null;
            int first=-1,previous=0;
            for (int i=0;i<=100;i++) {
                int y=points[i];
                if (y==-1) continue;
                if (y<previous || y>100) return null;
                if (first<0) first=i;
                previous=y;
            }
            if (first<0) return null;

            // Preserve the estimate's shape below the first observation. An
            // all-zero prefix carries no shape information, so use a line.
            var table=(int[])points.Clone();
            int height=WeightedLevel(basis,first);
            for (int x=0;x<first;x++) {
                int fraction=height==0 ? x : WeightedLevel(basis,x);
                int divisor=height==0 ? first : height;
                table[x]=Math.Min(99,(fraction*points[first]+divisor/2)/divisor);
            }
            // Only measured points determine the intermediate segments. An
            // unmeasured high end must retain headroom even for a flat basis.
            int left=first;
            for (int right=first+1;right<=100;right++) {
                if (points[right]<0 && right!=100) continue;
                int start=points[left],end=points[right]<0 ? 100 : points[right];
                int width=right-left;
                for (int x=left+1;x<right;x++) {
                    int y=start+((x-left)*(end-start)+width/2)/width;
                    table[x]=points[right]<0 && start<100 ? Math.Min(99,y) : y;
                }
                table[right]=end;
                left=right;
            }
            return table;
        }

        static Curve MeasuredCurve(string id,string sourceId,int[] basis,int[] points)
        {
            if (!ValidId(id) || !ValidId(sourceId) ||
                String.Equals(id,sourceId,StringComparison.OrdinalIgnoreCase)) return null;
            var table=FitMeasured(basis,points);
            return table==null ? null : new Curve(id,basis,sourceId,points,table);
        }

        internal bool SetMeasured(string id,string sourceId,int[] basis,int[] points)
        {
            var curve=MeasuredCurve(id,sourceId,basis,points);
            if (curve==null) return false;
            // Check both the portable profile and the smaller service frame
            // before changing the live calibration or clearing an adjustment.
            var candidate=Copy();
            candidate.curves[id]=curve;
            candidate.SetOffset(id,0);
            if (!candidate.CalibrationFits()) return false;
            AcceptCalibration(id,candidate);
            return true;
        }

        bool CalibrationFits()
        {
            // Locally pending display IDs are transmitted to the service but
            // excluded from portable files. Check the live frame separately.
            if (curves.Count>512 || LidCandidates.Count>512 || SyncCandidates.Count>512) return false;
            try {
                ProfileFile.ValidateServiceSize(this);
                ProfileFile.Encode(this);
            }
            catch (InvalidDataException) { return false; }
            return true;
        }

        internal int Calibrated(string id,int level,string sourceId=null)
        {
            Curve curve;
            if (id==null || !curves.TryGetValue(id,out curve)) return level;
            if (curve.Table==null) return Interpolate(curve.Basis,level);
            // A visual match describes a pair. The shared slider and program
            // levels have no physical reference and keep the saved mapping.
            if (ValidId(sourceId) && !String.Equals(curve.Source,sourceId,StringComparison.OrdinalIgnoreCase))
                return level;
            return curve.Table[Math.Max(0,Math.Min(100,level))];
        }

        // A single M1 record holds the source tag, five basis bytes, count,
        // then sorted (x,y) pairs or 101 bytes (0=unknown, y+1=confirmed).
        // An eight-byte digest catches accidental changes including swapped IDs.
        static string EncodeMeasured(string id,string source,int[] basis,int[] points)
        {
            int count=points.Count(y=>y>=0);
            var data=new List<byte>(107);
            foreach (int n in basis) data.Add((byte)n);
            data.Add((byte)count);
            for (int x=0;x<=100;x++) {
                if (count>50) data.Add((byte)(points[x]+1));
                else if (points[x]>=0) { data.Add((byte)x); data.Add((byte)points[x]); }
            }
            string body=id+"=M1:"+source+":"+Convert.ToBase64String(data.ToArray());
            using (var hash=SHA256.Create())
                return body+":"+Convert.ToBase64String(hash.ComputeHash(Encoding.ASCII.GetBytes(body)),0,8);
        }

        static Curve DecodeMeasured(string id,string record)
        {
            var fields=record.Substring(65).Split(':');
            if (fields.Length!=4 || fields[0]!="M1" || fields[2].Length>144 || fields[3].Length!=12) return null;
            byte[] data;
            try { data=Convert.FromBase64String(fields[2]); }
            catch (FormatException) { return null; }
            if (data.Length<8) return null;
            int count=data[5];
            if (count<1 || count>101 || data.Length!=(count<=50 ? 6+count*2 : 107)) return null;
            var points=Enumerable.Repeat(-1,101).ToArray();
            if (count<=50) {
                for (int i=6;i<data.Length;i+=2) {
                    int x=data[i];
                    if (x>100 || points[x]!=-1) return null;
                    points[x]=data[i+1];
                }
            } else for (int x=0;x<=100;x++) points[x]=data[x+6]-1;
            var curve=MeasuredCurve(id,fields[1],data.Take(5).Select(n=>(int)n).ToArray(),points);
            return curve!=null && curve.Record==record ? curve : null;
        }

        internal void ReadCalibration(string[] records)
        {
            if (records==null || records.Length>512) return;
            var byId=records.Where(r=>r!=null && r.Length>=74 && r.Length<=290 && r[64]=='=')
                .GroupBy(r=>r.Substring(0,64),StringComparer.OrdinalIgnoreCase);
            foreach (var group in byId) {
                if (group.Count()!=1 || !ValidId(group.Key)) continue;
                string record=group.First();
                if (record.Length>84) {
                    var measured=DecodeMeasured(group.Key,record);
                    if (measured!=null) curves[group.Key]=measured;
                    continue;
                }
                var fields = record.Substring(65).Split(',');
                if (fields.Length != 5) continue;
                var values = new int[5];
                int i = 0;
                for (; i < 5; ++i)
                    if (fields[i].Length > 3 || !Int32.TryParse(fields[i],NumberStyles.None,
                        CultureInfo.InvariantCulture,out values[i])) break;
                if (i == 5) ApplyCalibration(group.Key, values);
            }
        }

        internal string[] WriteCalibration()
        {
            return curves.Values.Select(curve=>curve.Record).ToArray();
        }
    }
}
