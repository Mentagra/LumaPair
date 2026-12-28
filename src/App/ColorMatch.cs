using System;

namespace LumaPair
{
    // The same camera exposure and white balance must cover both displays.
    // Compare ratios in linear light, removing common intensity. This is a
    // relative camera tint score, not a perceptual or colorimetric Delta E.
    internal sealed class ColorMatch
    {
        internal readonly double Difference;
        readonly double[] delta;
        readonly bool camera;

        ColorMatch(double[] reference,double[] target,bool camera)
        {
            this.camera=camera;
            delta=new double[3];
            double mean=0;
            for (int i=0;i<3;i++) {
                delta[i]=Math.Log(reference[i]/target[i]);
                mean+=delta[i]/3;
            }
            double sum=0;
            for (int i=0;i<3;i++) {
                delta[i]-=mean;
                sum+=delta[i]*delta[i];
            }
            Difference=100*Math.Sqrt(sum/3);
        }

        static double Linear(int value)
        {
            double x=value/255.0;
            return x<=0.04045 ? x/12.92 : Math.Pow((x+0.055)/1.055,2.4);
        }

        static double Light(int[] rgb,int offset)
        {
            return 0.2126*rgb[offset]+0.7152*rgb[offset+1]+0.0722*rgb[offset+2];
        }

        // Repeat the mobile range checks at the trust boundary. The phone can
        // suggest a draft but can never provide a monitor ID or raw gain values.
        internal static ColorMatch Photo(int[] samples)
        {
            if (samples==null || samples.Length!=6) return null;
            for (int p=0;p<=3;p+=3) {
                int low=255,high=0;
                for (int i=p;i<p+3;i++) {
                    low=Math.Min(low,samples[i]);
                    high=Math.Max(high,samples[i]);
                }
                if (low<32 || high>242 || high>1.60*low) return null;
            }
            double left=Light(samples,0), right=Light(samples,3);
            if (Math.Max(left,right)>1.35*Math.Min(left,right)) return null;
            double[] a=new double[3], b=new double[3];
            for (int i=0;i<3;i++) { a[i]=Linear(samples[i]); b[i]=Linear(samples[i+3]); }
            return new ColorMatch(a,b,true);
        }

        static bool UsableWhite(double[] white)
        {
            if (white==null || white.Length!=3) return false;
            foreach (double channel in white)
                if (!(channel>=0.25 && channel<=1.00001)) return false;
            return true;
        }

        internal static ColorMatch Profiles(double[] reference,double[] target)
        {
            return UsableWhite(reference) && UsableWhite(target) ? new ColorMatch(reference,target,false) : null;
        }

        internal bool ImprovedBy(ColorMatch next)
        {
            // Require both a relative change and an absolute noise margin.
            return camera && next!=null && next.camera && Difference-next.Difference>=Math.Max(0.75,Difference*0.1);
        }

        internal RgbLevels Suggest(RgbLevels current)
        {
            if (!RgbBalance.Visible(current) || Difference<1.5) return current;
            // Gain scales are not standardized. Damp the correction, limit it
            // to a small downward step, preserve one channel and never raise
            // overall output or change the separate brightness control.
            double top=Math.Max(delta[0],Math.Max(delta[1],delta[2]));
            int[] channels={current.Red,current.Green,current.Blue};
            for (int i=0;i<3;i++) {
                if (channels[i]==0) continue;
                double factor=Math.Max(camera ? 0.88 : 0.94,Math.Exp((delta[i]-top)*(camera ? 0.45 : 0.30)));
                channels[i]=Math.Max(1,(int)Math.Round(channels[i]*factor,MidpointRounding.AwayFromZero));
            }
            return RgbBalance.With(current,channels[0],channels[1],channels[2]);
        }
    }

    // A bound before/after pair. No external measurement can initiate a write
    // or confirm it. Discard old samples on draft, mode or reference changes.
    internal sealed class PhotoTrial
    {
        internal ColorMatch Before { get; private set; }
        internal ColorMatch After { get; private set; }
        internal RgbLevels From { get; private set; }
        internal RgbLevels Proposal { get; private set; }
        internal bool Started { get; private set; }
        internal bool Improved { get { return Before!=null && Before.ImprovedBy(After); } }

        internal bool Prepare(int[] values,RgbLevels current)
        {
            if (Before!=null || !RgbBalance.Visible(current)) return false;
            var first=ColorMatch.Photo(values);
            if (first==null) return false;
            From=current;
            Before=first;
            Proposal=first.Suggest(current);
            return true;
        }

        internal bool Start(RgbLevels current,RgbLevels draft)
        {
            if (Started || From==null || !From.Same(current) || From.Same(Proposal) || !Proposal.Same(draft)) return false;
            Started=true;
            return true;
        }

        internal bool Measure(int[] values)
        {
            if (!Started || After!=null) return false;
            After=ColorMatch.Photo(values);
            return After!=null;
        }
    }
}
