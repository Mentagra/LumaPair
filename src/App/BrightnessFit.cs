using System;
using System.Linq;

namespace LumaPair
{
    // A suggestion, never a measurement. Windows can use a perceptual scale on
    // built-in panels. DDC/CI exposes a control with no standardized light curve.
    internal static class BrightnessFit
    {
        static double White(int[] gains)
        {
            if (gains==null || gains.Length!=3 || gains.Any(n=>n<65 || n>100)) return 0;
            Func<int,double> linear=n=>Math.Pow((n/100.0+0.055)/1.055,2.4);
            return 0.2126*linear(gains[0])+0.7152*linear(gains[1])+0.0722*linear(gains[2]);
        }

        internal static bool Supported(BrightnessFacts data)
        {
            return data!=null && data.SourceNits>=50 && data.SourceNits<=2000 &&
                data.TargetNits>=50 && data.TargetNits<=2000 &&
                White(data.SourceRgb)>0 && White(data.TargetRgb)>0;
        }

        internal static int[] Estimate(BrightnessFacts data,bool builtInSource,bool builtInTarget)
        {
            if (!Supported(data)) return null;
            double ratio=data.SourceNits*White(data.SourceRgb)/(data.TargetNits*White(data.TargetRgb));
            // Keep an imperfect descriptor from causing a huge step. A quadratic
            // laptop response and a linear external response are initial guesses.
            ratio=Math.Max(0.4,Math.Min(2.5,ratio));
            int[] result=new int[5];
            for (int i=1;i<=4;i++) {
                double x=i/4.0, demand=(builtInSource ? x*x : x)*ratio;
                double y=builtInTarget ? Math.Sqrt(demand) : demand;
                // Preserve headroom near a weaker panel's maximum. Do not
                // flatten every high level to 100 or boost black with an offset.
                if (i<4 && y>0.8) {
                    double excess=y-0.8;
                    y=0.8+0.2*excess/(0.2+excess);
                }
                result[i]=(int)Math.Round(100*Math.Min(y,1),MidpointRounding.AwayFromZero);
            }
            return result;
        }

        // A third display can start mirroring either chart during a preview.
        // Check the entire inventory, including panels with no brightness data.
        static bool UniqueOutput(View view,Panel selected)
        {
            return selected!=null && view.Live(selected) && !String.IsNullOrWhiteSpace(selected.DeviceName) &&
                view.Panels.Count(p=>String.Equals(p.Id,selected.Id,StringComparison.OrdinalIgnoreCase) ||
                    String.Equals(p.DeviceName,selected.DeviceName,StringComparison.OrdinalIgnoreCase))==1;
        }

        internal static bool Pair(Config c,View v,string id,out Panel source,out Panel target)
        {
            source=target=null;
            if (v==null || v.Panels==null || !c.Enabled || v.Pending!=0 || v.Dark || v.BlockKeys ||
                v.Conflict || (v.Automatic && c.FollowRules) || !Config.ValidId(id) ||
                !c.Linked.Contains(id) || c.Individual.Count>0) return false;
            string master=v.ActiveSource(c);
            if (!Config.ValidId(master) || master==id) return false;
            var reference=v.Panels.Find(p=>p.Id==master);
            var receiver=v.Panels.Find(p=>p.Id==id);
            if (!UniqueOutput(v,reference) || !UniqueOutput(v,receiver)) return false;
            source=reference;
            target=receiver;
            return true;
        }
    }
}
