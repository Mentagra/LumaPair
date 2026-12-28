using System;
using System.Globalization;
using System.Linq;

namespace LumaPair
{
    // Native monitor units. A gain of 50 on one display need not produce the
    // same white as a gain of 50 on another, even with identical scales.
    internal sealed class RgbLevels
    {
        internal int Red { get; private set; }
        internal int Green { get; private set; }
        internal int Blue { get; private set; }
        internal int RedMax { get; private set; }
        internal int GreenMax { get; private set; }
        internal int BlueMax { get; private set; }
        internal int Preset { get; private set; }

        internal RgbLevels(int red,int green,int blue,int redMax,int greenMax,int blueMax,int preset)
        {
            Red=red; Green=green; Blue=blue;
            RedMax=redMax; GreenMax=greenMax; BlueMax=blueMax;
            Preset=preset;
        }

        static bool InRange(int level,int limit)
        {
            return limit>0 && limit<=65535 && level>=0 && level<=limit;
        }

        internal bool Valid
        {
            get {
                return InRange(Red,RedMax) && InRange(Green,GreenMax) && InRange(Blue,BlueMax) &&
                    Preset>=-1 && Preset<=255;
            }
        }

        internal bool Compatible(RgbLevels other)
        {
            return other!=null && Valid && other.Valid && Preset==other.Preset &&
                RedMax==other.RedMax && GreenMax==other.GreenMax && BlueMax==other.BlueMax;
        }

        internal bool AllZero { get { return Red==0 && Green==0 && Blue==0; } }

        internal bool Same(RgbLevels other)
        {
            return Compatible(other) && Red==other.Red && Green==other.Green && Blue==other.Blue;
        }

        internal string Encode()
        {
            return String.Join(",",new[]{ Red, Green, Blue, RedMax, GreenMax, BlueMax, Preset }
                .Select(n=>n.ToString(CultureInfo.InvariantCulture)));
        }

        internal static RgbLevels Parse(string value)
        {
            if (value==null || value.Length<13 || value.Length>39 || value.IndexOf('\0')>=0) return null;
            var fields=value.Split(',');
            if (fields.Length!=7) return null;
            var n=new int[7];
            for (int i=0;i<n.Length;++i) {
                if (i==6 && fields[i]=="-1") n[i]=-1;
                else if (fields[i].Length>5 || !Int32.TryParse(fields[i],NumberStyles.None,
                    CultureInfo.InvariantCulture,out n[i])) return null;
            }
            var rgb=new RgbLevels(n[0],n[1],n[2],n[3],n[4],n[5],n[6]);
            return rgb.Valid ? rgb : null;
        }
    }

    internal sealed partial class MonitorCommand
    {
        internal static readonly MonitorCommand ReadRgb=new MonitorCommand(null,null,false);
        internal readonly RgbLevels ExpectedRgb, TargetRgb;
        internal readonly bool RestoringRgb;

        MonitorCommand(RgbLevels expected,RgbLevels target,bool restoring)
        {
            ExpectedRgb=expected;
            TargetRgb=target;
            RestoringRgb=restoring;
            // Code zero denotes a read in the existing monitor protocol.
            if (target!=null) Code=target.Red!=expected.Red ? MonitorFeatures.Red :
                target.Green!=expected.Green ? MonitorFeatures.Green : MonitorFeatures.Blue;
        }

        internal static MonitorCommand ChangeRgb(RgbLevels expected,RgbLevels target)
        {
            return WriteRgb(expected,target,false);
        }

        internal static MonitorCommand RestoreRgb(RgbLevels preview,RgbLevels original)
        {
            return WriteRgb(preview,original,true);
        }

        static MonitorCommand WriteRgb(RgbLevels expected,RgbLevels target,bool restoring)
        {
            if (expected==null || !expected.Compatible(target) || expected.Same(target) ||
                expected.AllZero || target.AllZero) return null;
            return new MonitorCommand(expected,target,restoring);
        }

        internal bool Accepts(MonitorReply reply)
        {
            if (reply==null || reply.Confirmed!=(Code!=0)) return false;
            if (TargetRgb!=null) return TargetRgb.Same(reply.Rgb);
            if (this==ReadRgb) return reply.Contrast<0 && reply.Volume<0 && reply.Input<0 &&
                (reply.Rgb==null || reply.Rgb.Valid);
            return reply.Rgb==null;
        }
    }

    // Runs in the existing short-lived monitor worker. DDC/CI offers no
    // atomic RGB operation. Verify the full triplet after each individual
    // change so a coupled channel or preset change stops the transaction.
    internal sealed class RgbTransaction
    {
        static readonly byte[] channels={ MonitorFeatures.Red, MonitorFeatures.Green, MonitorFeatures.Blue };
        readonly MonitorFeatures features;
        readonly ProbeReport.Reader read;
        readonly Func<byte,uint,bool> write;
        readonly Func<bool> present;
        readonly Action<int> pause;
        bool stopped;

        internal RgbTransaction(MonitorFeatures features,ProbeReport.Reader read,Func<byte,uint,bool> write,
            Func<bool> present,Action<int> pause)
        {
            this.features=features; this.read=read; this.write=write;
            this.present=present; this.pause=pause;
        }

        bool Available()
        {
            if (!stopped && !present()) stopped=true;
            return !stopped;
        }

        bool Awake()
        {
            if (!Available()) return false;
            uint power,ignored;
            if (read(0xd6,out power,out ignored) ? power!=1 : features.HasPower) stopped=true;
            return Available();
        }

        bool Preset(out int value)
        {
            value=-1;
            if (!features.HasPreset) return true;
            uint raw,ignored;
            if (!Available() || !read(MonitorFeatures.Preset,out raw,out ignored) || raw>255) return false;
            value=(int)raw;
            return true;
        }

        RgbLevels Sample()
        {
            uint r,g,b,rm,gm,bm;
            int mode;
            if (!Awake() || !read(MonitorFeatures.Red,out r,out rm) ||
                !Available() || !read(MonitorFeatures.Green,out g,out gm) ||
                !Available() || !read(MonitorFeatures.Blue,out b,out bm) ||
                !Preset(out mode) || !Available()) return null;
            var levels=new RgbLevels((int)r,(int)g,(int)b,(int)rm,(int)gm,(int)bm,mode);
            return levels.Valid ? levels : null;
        }

        static int Gain(RgbLevels levels,int i)
        {
            return i==0 ? levels.Red : i==1 ? levels.Green : levels.Blue;
        }

        static RgbLevels Replace(RgbLevels levels,int i,int gain)
        {
            return new RgbLevels(i==0 ? gain : levels.Red,i==1 ? gain : levels.Green,
                i==2 ? gain : levels.Blue,levels.RedMax,levels.GreenMax,levels.BlueMax,levels.Preset);
        }

        // Check the specific gain again just before SET. DDC reads can be
        // slow enough for a user to change the display between samples.
        bool CanWrite(int i,RgbLevels expected)
        {
            int mode;
            uint raw,limit;
            int maximum=i==0 ? expected.RedMax : i==1 ? expected.GreenMax : expected.BlueMax;
            if (!Awake() || !read(channels[i],out raw,out limit) || !Preset(out mode)) return false;
            if (limit!=maximum || mode!=expected.Preset) stopped=true;
            return Available() && raw==Gain(expected,i);
        }

        bool Verified(RgbLevels expected)
        {
            foreach (int ms in new[]{120,240,400}) {
                if (!Available()) break;
                pause(ms);
                var actual=Sample();
                if (expected.Same(actual)) return true;
                if (actual!=null && !expected.Compatible(actual)) { stopped=true; break; }
            }
            return false;
        }

        void Restore(RgbLevels original,RgbLevels target,int[] order,int attempted)
        {
            // Even a failed SET can reach a monitor. Never overwrite a
            // third value chosen on the device, or retry an unverified SET.
            while (attempted>0 && Available()) {
                int i=order[--attempted];
                var actual=Sample();
                if (!original.Compatible(actual)) return;
                if (Gain(actual,i)!=Gain(target,i) || !CanWrite(i,actual)) continue;
                int value=Gain(original,i);
                var restored=Replace(actual,i,value);
                if (restored.AllZero) continue;
                write(channels[i],(uint)value);
                Verified(restored);
            }
        }

        internal MonitorReply Run(RgbLevels original,RgbLevels target,bool restoring)
        {
            if (!features.HasRgb) return target==null ? new MonitorReply() : null;
            var current=Sample();
            if (current==null) return null;
            if (target==null) return new MonitorReply { Rgb=current };
            if (!current.Same(original) || !current.Compatible(target) || current.AllZero || target.AllZero) return null;
            // If just one gain is lit, enable its replacement before zeroing
            // the current one. Reverse this exact order during recovery.
            var order=Enumerable.Range(0,channels.Length).Where(i=>Gain(target,i)!=Gain(original,i))
                .OrderBy(i=>Gain(target,i)==0).ToArray();
            int attempted=0;
            bool committed=false;
            try {
                foreach (int i in order) {
                    int value=Gain(target,i);
                    if (!CanWrite(i,current)) return null;
                    ++attempted;
                    if (!write(channels[i],(uint)value)) {
                        // A failed bus acknowledgement can still precede a
                        // delayed change. Let it settle before recovery reads.
                        if (Available()) pause(120);
                        return null;
                    }
                    current=Replace(current,i,value);
                    if (!Verified(current)) return null;
                }
                if (!Available() || attempted==0) return null;
                committed=true;
                return new MonitorReply { Rgb=current, Confirmed=true };
            } finally {
                // A failed preview can be unwound. During undo, keep every
                // restored gain and let the editor verify what actually stuck.
                // Reversing an undo would reapply an unconfirmed preview.
                if (!restoring && !committed && attempted!=0 && Available()) Restore(original,target,order,attempted);
            }
        }
    }
}
