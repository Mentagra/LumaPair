using System;

namespace LumaPair
{
    // Sequential photos can have different exposure. White balance must stay stable.
    // Compare ratios in linear light, removing common intensity. This is a
    // relative camera tint score, not a perceptual or colorimetric Delta E.
    internal sealed class ColorMatch
    {
        internal readonly double Difference;
        readonly double[] delta, referenceLight;
        readonly double logRatio, noise;
        bool Camera { get { return referenceLight!=null; } }

        ColorMatch(double[] reference,double[] target,int darkest=0)
        {
            if (darkest>0) {
                referenceLight=reference;
                // RMS effect of a one-code change in one channel after centering.
                // At low exposure it can exceed the usual 0.75-point margin.
                noise=100*Math.Sqrt(2)/3*Math.Log(Linear(darkest)/Linear(darkest-1));
            }
            delta=new double[3];
            double mean=0;
            for (int i=0;i<3;i++) {
                delta[i]=Math.Log(reference[i]/target[i]);
                mean+=delta[i]/3;
            }
            logRatio=mean;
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
            int darkest=255;
            for (int p=0;p<=3;p+=3) {
                int low=255,high=0;
                for (int i=p;i<p+3;i++) {
                    low=Math.Min(low,samples[i]);
                    high=Math.Max(high,samples[i]);
                }
                if (low<32 || high>242 || high>1.60*low) return null;
                darkest=Math.Min(darkest,low);
            }
            double left=Light(samples,0), right=Light(samples,3);
            if (Math.Max(left,right)>1.35*Math.Min(left,right)) return null;
            double[] a=new double[3], b=new double[3];
            for (int i=0;i<3;i++) { a[i]=Linear(samples[i]); b[i]=Linear(samples[i+3]); }
            return new ColorMatch(a,b,darkest);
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
            return UsableWhite(reference) && UsableWhite(target) ? new ColorMatch(reference,target) : null;
        }

        internal enum Comparison { Reference, Target, Unchanged, Improved }

        // Without the actual pair of gains, keep the conservative exposure
        // checks. A scalar improvement alone cannot establish a camera reset.
        internal bool Comparable(ColorMatch next)
        {
            var result=Evaluate(next,null,null);
            return result==Comparison.Unchanged || result==Comparison.Improved;
        }

        internal bool ImprovedBy(ColorMatch next)
        {
            return Evaluate(next,null,null)==Comparison.Improved;
        }

        internal Comparison Compare(ColorMatch next,RgbLevels from,RgbLevels proposal)
        {
            if (!RgbBalance.Visible(from) || !RgbBalance.Visible(proposal) ||
                !from.Compatible(proposal) || from.Same(proposal)) return Comparison.Target;
            return Evaluate(next,from,proposal);
        }

        Comparison Evaluate(ColorMatch next,RgbLevels from,RgbLevels proposal)
        {
            if (!Camera || next==null || !next.Camera) return Comparison.Target;
            double low=Double.MaxValue, high=0, movement=0, drift=0;
            double anchor=Math.Max(delta[0],Math.Max(delta[1],delta[2]));
            double level=next.logRatio-logRatio;
            bool outside=level>Math.Log(1.40);
            var relative=new double[3];
            var target=new double[3];
            for (int i=0;i<3;i++) {
                double ratio=next.referenceLight[i]/referenceLight[i];
                low=Math.Min(low,ratio);
                high=Math.Max(high,ratio);
                double shift=next.delta[i]-delta[i];
                movement+=shift*shift;
                double reference=Math.Log(ratio);
                drift+=reference*shift;
                // Undo centering to track each target channel relative to the
                // reference. Suggestions never boost a gain and always leave
                // the highest-ratio channel alone. Allow some panel crosstalk.
                relative[i]=level+shift;
                target[i]=relative[i]-reference;
                if (relative[i] < -Math.Log(1.15) || (delta[i]==anchor && relative[i]>Math.Log(1.25)))
                    outside=true;
            }
            bool improved=BetterTint(next);
            // A reference change alone can imitate improvement, even for a
            // small correction. A uniform exposure shift cancels in this dot product.
            if (low<1/1.5 || high>1.5 || high>low*1.20 ||
                ((improved || movement>3*0.015*0.015) && drift>=0.80*movement))
                return Comparison.Reference;
            if (!outside) return improved ? Comparison.Improved : Comparison.Unchanged;
            if (from==null || !improved) return Comparison.Target;

            // Only relax the exposure check for a stable reference and a
            // change consistent with the actual (rounded or limited) gains.
            if (high>low*1.06 || drift>=0.35*movement) return Comparison.Reference;
            int[] old={from.Red,from.Green,from.Blue};
            int[] applied={proposal.Red,proposal.Green,proposal.Blue};
            var expected=new double[3];
            for (int i=0;i<3;i++) {
                if (applied[i]<=0 || applied[i]>old[i]) return Comparison.Target;
                expected[i]=Math.Log((double)old[i]/applied[i]);
            }
            double tolerance=Math.Min(0.06,Math.Max(0.03,4*Math.Max(noise,next.noise)/100));
            // Both the relative color and the target on its own must support
            // the correction. A moving reference cannot supply the evidence.
            return FitsAdjustment(relative,expected,tolerance,1.35) &&
                FitsAdjustment(target,expected,tolerance,1.50) ? Comparison.Improved : Comparison.Target;
        }

        // In log light, re-metering adds one constant to every channel.
        // Estimate it solely from channels whose gain was not changed. Fit
        // one positive response to the remaining attenuation, allowing for
        // panel gamma and quantization without fitting each channel freely.
        static bool FitsAdjustment(double[] observed,double[] expected,double tolerance,double exposure)
        {
            double common=0;
            int anchors=0;
            for (int i=0;i<3;i++) if (expected[i]==0) { common+=observed[i]; ++anchors; }
            if (anchors==0 || anchors==3) return false;
            common/=anchors;
            if (Math.Abs(common)>Math.Log(exposure)) return false;
            double dot=0, power=0, actual=0;
            for (int i=0;i<3;i++) {
                double change=observed[i]-common;
                dot+=change*expected[i];
                power+=expected[i]*expected[i];
                actual+=change*change;
            }
            double response=dot/power;
            if (response<0.50 || response>3.25 || dot*dot<0.95*0.95*power*actual) return false;
            for (int i=0;i<3;i++)
                if (Math.Abs(observed[i]-common-response*expected[i])>tolerance) return false;
            return true;
        }

        bool BetterTint(ColorMatch next)
        {
            double floor=Math.Max(0.75,Math.Max(noise,next.noise));
            if (Difference-next.Difference<Math.Max(floor,Difference*0.1)) return false;
            // Hue is unstable near neutral. Otherwise a lower score with a
            // substantial opposite or unrelated tint is not confirmation.
            if (next.Difference<=Math.Max(1.5,floor)) return true;
            double dot=0;
            for (int i=0;i<3;i++) dot+=delta[i]*next.delta[i];
            double cosine=dot*10000/(3*Difference*next.Difference);
            return cosine>=0.20;
        }

        // Rounding a hardware step or clipping a Windows channel can leave
        // the proposal unchanged even when the camera sees a strong cast.
        internal bool IsClose { get { return Difference<Math.Max(1.5,noise); } }

        internal RgbLevels Suggest(RgbLevels current)
        {
            if (!RgbBalance.Visible(current) || IsClose) return current;
            // Gain scales are not standardized. Damp the correction, limit it
            // to a small downward step, preserve one channel and never raise
            // overall output or change the separate brightness control.
            double top=Math.Max(delta[0],Math.Max(delta[1],delta[2]));
            int[] channels={current.Red,current.Green,current.Blue};
            for (int i=0;i<3;i++) {
                if (channels[i]==0) continue;
                double factor=Math.Max(Camera ? 0.88 : 0.94,Math.Exp((delta[i]-top)*(Camera ? 0.45 : 0.30)));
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
        internal bool Improved { get; private set; }
        ColorMatch.Comparison result;
        int retries;
        internal bool Inconsistent { get { return After!=null &&
            (result==ColorMatch.Comparison.Reference || result==ColorMatch.Comparison.Target); } }
        internal string RetryStage { get { return retries==0 || After!=null ? null :
            result==ColorMatch.Comparison.Reference ? "retryref" : "retrytarget"; } }

        internal bool Prepare(int[] values,RgbLevels current,bool software=false)
        {
            if (Before!=null || !RgbBalance.Visible(current)) return false;
            var first=ColorMatch.Photo(values);
            if (first==null) return false;
            From=current;
            Before=first;
            Proposal=first.Suggest(current);
            if (software) Proposal=WindowsBalance.Limit(Proposal);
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
            if (After==null) return false;
            result=Before.Compare(After,From,Proposal);
            Improved=result==ColorMatch.Comparison.Improved;
            return true;
        }

        // Only discard the inconclusive verification. Never recalculate a
        // proposal or replace the baseline with a reading from the preview.
        internal bool RetryMeasurement()
        {
            if (!Inconsistent || retries>=2) return false;
            ++retries;
            After=null;
            return true;
        }
    }
}
