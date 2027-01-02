using System;
using System.Globalization;
using System.IO;
using Microsoft.Win32;

namespace LumaPair
{
    internal enum RgbLook { Neutral, Warm, Cool, Reading }
    internal enum RgbStep { Warmer, Cooler, Green, Magenta }

    // Work in hardware units. A preset is relative to the first measured balance
    // for this monitor and color mode, never relative to a previous click.
    internal static class RgbBalance
    {
        internal static RgbLevels With(RgbLevels basis, int r, int g, int b)
        {
            return new RgbLevels(r,g,b,basis.RedMax,basis.GreenMax,basis.BlueMax,basis.Preset);
        }

        static int Scale(int value, int percent)
        {
            return value==0 ? 0 : Math.Max(1,(value*percent+50)/100);
        }

        internal static RgbLevels Preset(RgbLevels basis, RgbLook look)
        {
            switch (look) {
                case RgbLook.Warm: return With(basis,basis.Red,Scale(basis.Green,96),Scale(basis.Blue,85));
                case RgbLook.Cool: return With(basis,Scale(basis.Red,88),Scale(basis.Green,96),basis.Blue);
                case RgbLook.Reading: return With(basis,basis.Red,Scale(basis.Green,90),Scale(basis.Blue,66));
                default: return basis;
            }
        }

        // One percent of each channel's own range, or the smallest hardware step.
        // Moving a single channel is reversible even on monitors with odd maxima.
        internal static RgbLevels Step(RgbLevels basis, RgbStep step)
        {
            int g=basis.Green, b=basis.Blue;
            int dg=Math.Max(1,(basis.GreenMax+50)/100);
            int db=Math.Max(1,(basis.BlueMax+50)/100);
            switch (step) {
                case RgbStep.Warmer: b=Math.Max(0,b-db); break;
                case RgbStep.Cooler: b=Math.Min(basis.BlueMax,b+db); break;
                case RgbStep.Green: g=Math.Min(basis.GreenMax,g+dg); break;
                case RgbStep.Magenta: g=Math.Max(0,g-dg); break;
            }
            return With(basis,basis.Red,g,b);
        }

        internal static bool Visible(RgbLevels x)
        {
            return x!=null && x.Valid && !x.AllZero;
        }
    }

    // A single per-user value is replaced atomically before a preview starts.
    // Keep device-local recovery data separate from portable brightness profiles
    // and the Windows service. Neither startup nor profile import applies RGB.
    internal sealed class RgbHistory
    {
        internal readonly RgbLevels Original, Saved, Previous, Applied;

        internal RgbHistory(RgbLevels original, RgbLevels saved, RgbLevels previous,RgbLevels applied=null)
        {
            Original=original; Saved=saved; Previous=previous; Applied=applied;
        }

        internal static string Key(string id, RgbLevels x)
        {
            if (!Config.ValidId(id) || !RgbBalance.Visible(x)) throw new ArgumentException();
            return String.Format(CultureInfo.InvariantCulture,"{0}.{1}.{2}.{3}.{4}",
                id,x.Preset,x.RedMax,x.GreenMax,x.BlueMax);
        }

        internal string Encode()
        {
            // Only a verified, still temporary Windows preview uses v2.
            // Existing saved profiles and all DDC records retain their format.
            return (Applied==null ? "1|" : "2|")+Original.Encode()+"|"+(Saved==null ? "" : Saved.Encode())+"|"+
                (Previous==null ? "" : Previous.Encode())+(Applied==null ? "" : "|"+Applied.Encode());
        }

        internal static RgbHistory Decode(string value, RgbLevels current)
        {
            if (value==null) return new RgbHistory(current,null,null);
            if (value.Length>160) throw new InvalidDataException();
            string[] parts=value.Split('|');
            bool pending=parts.Length==5 && parts[0]=="2" && parts[3].Length>0 && parts[4].Length>0;
            if ((!pending && (parts.Length!=4 || parts[0]!="1")) || parts[1].Length==0)
                throw new InvalidDataException();
            var levels=new RgbLevels[4];
            for(int i=0; i<parts.Length-1; ++i) {
                if (parts[i+1].Length==0) continue;
                levels[i]=RgbLevels.Parse(parts[i+1]);
                if (!RgbBalance.Visible(levels[i]) || !current.Compatible(levels[i])) throw new InvalidDataException();
            }
            return new RgbHistory(levels[0],levels[1],levels[2],levels[3]);
        }

        const string Path=@"Software\LumaPair\RGB";
        internal static string Read(string key)
        {
            using (var k=Registry.CurrentUser.OpenSubKey(Path)) {
                object value=k==null ? null : k.GetValue(key,null,RegistryValueOptions.DoNotExpandEnvironmentNames);
                if (value!=null && !(value is string)) throw new InvalidDataException();
                return (string)value;
            }
        }

        internal static void Write(string key,string value)
        {
            using (var k=Registry.CurrentUser.CreateSubKey(Path)) {
                k.SetValue(key,value,RegistryValueKind.String);
                k.Flush();
            }
        }
    }
}
