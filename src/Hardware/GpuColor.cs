using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;

namespace LumaPair
{
    internal static partial class Displays
    {
        // GDI inventory only. Reject ambiguous mappings before touching a LUT.
        internal static Panel[] GammaPeers(Panel target)
        {
            var desktop=Desktop();
            Screen selected;
            if (!desktop.TryGetValue(target.Id,out selected) ||
                !ColorSources.Matches(target,selected.Panel)) return null;
            var peers=new List<Panel>();
            foreach (var screen in desktop.Values) {
                if (screen==selected) continue;
                var p=screen.Panel;
                if (!String.IsNullOrEmpty(p.Error) || String.IsNullOrWhiteSpace(p.DeviceName) ||
                    String.Equals(p.DeviceName,target.DeviceName,StringComparison.OrdinalIgnoreCase)) return null;
                peers.Add(p);
            }
            return peers.ToArray();
        }
    }

    // The caller verifies the monitor's preset separately. These levels are
    // percentages of the video output, never the display's native DDC gains.
    internal static class GpuColor
    {
        const int Size=256;
        static readonly object gate=new object();

        static bool Supported(int preset) { return preset==5 || preset==11; }

        internal static bool Valid(RgbLevels rgb)
        {
            return rgb!=null && rgb.Valid && Supported(rgb.Preset) &&
                rgb.RedMax==100 && rgb.GreenMax==100 && rgb.BlueMax==100 &&
                rgb.Red>=65 && rgb.Green>=65 && rgb.Blue>=65;
        }

        internal static ushort[] Ramp(RgbLevels rgb)
        {
            if (!Valid(rgb)) return null;
            var levels=new[]{rgb.Red,rgb.Green,rgb.Blue};
            var values=new ushort[3*Size];
            for (int channel=0;channel<3;++channel)
                for (int i=0;i<Size;++i)
                    values[channel*Size+i]=(ushort)((i*257*levels[channel]+50)/100);
            return values;
        }

        internal static RgbLevels Decode(ushort[] values,int preset)
        {
            if (values==null || values.Length!=3*Size || !Supported(preset)) return null;
            // Endpoints give a candidate. Even a single different interior
            // sample means this may be another application's calibration.
            var levels=new int[3];
            for (int i=0;i<3;++i)
                levels[i]=(values[(i+1)*Size-1]*100+32767)/65535;
            var rgb=new RgbLevels(levels[0],levels[1],levels[2],100,100,100,preset);
            var exact=Ramp(rgb);
            return exact!=null && exact.SequenceEqual(values) ? rgb : null;
        }

        internal static RgbLevels Read(Panel panel,int preset)
        {
            if (panel==null) return null;
            panel=panel.Copy();
            if (!MonitorCommand.SupportsCustomPreset(panel) || !Supported(preset)) return null;
            lock (gate) {
                try { return Decode(Gdi.Read(panel),preset); }
                catch (SystemException) { return null; }
            }
        }

        internal static MonitorReply Execute(Panel panel,MonitorCommand command)
        {
            return Execute(panel,command,null);
        }

        internal static MonitorReply Execute(Panel panel,MonitorCommand command,Func<bool> invalid)
        {
            return Execute(panel,command,Displays.GammaPeers,Gdi.Read,Gdi.Replace,invalid);
        }

        internal delegate bool Exchange(Panel panel,ushort[] expected,ushort[] target,Func<bool> invalid,out bool attempted);

        // Keep the ownership and rollback rules testable without any GDI calls.
        internal static MonitorReply Execute(Panel panel,MonitorCommand command,
            Func<Panel,Panel[]> inventory,Func<Panel,ushort[]> read,Exchange replace,Func<bool> invalid=null)
        {
            if (panel==null) return null;
            panel=panel.Copy();
            if (!MonitorCommand.SupportsCustomPreset(panel) || command==null ||
                (command.Code!=MonitorFeatures.Red && command.Code!=MonitorFeatures.Green &&
                 command.Code!=MonitorFeatures.Blue)) return null;
            var expected=command.ExpectedRgb;
            var target=command.TargetRgb;
            var before=Ramp(expected);
            var after=Ramp(target);
            if (before==null || after==null || !expected.Compatible(target) || expected.Same(target)) return null;
            lock (gate) {
                try {
                    if (invalid!=null && invalid()) return null;
                    var peers=inventory(panel);
                    if (peers==null) return null;
                    var snapshots=peers.Select(read).ToArray();
                    if (snapshots.Any(x=>x==null || x.Length!=3*Size)) return null;
                    bool attempted=false,confirmed=false;
                    try {
                        if (!replace(panel,before,after,invalid,out attempted)) return null;
                        // Some drivers share a hardware LUT across outputs.
                        // Never open any peer for writing, including on undo.
                        var live=inventory(panel);
                        if (live==null || peers.Length!=live.Length) return null;
                        for (int i=0;i<peers.Length;++i) {
                            if (!live.Any(p=>ColorSources.Matches(peers[i],p))) return null;
                            var current=read(peers[i]);
                            if (current==null || !snapshots[i].SequenceEqual(current)) return null;
                        }
                        var actual=Decode(read(panel),target.Preset);
                        if (!target.Same(actual) || (invalid!=null && invalid())) return null;
                        confirmed=true;
                        return new MonitorReply { Confirmed=true, Rgb=actual };
                    } finally {
                        // Even an unsuccessful SET can have taken effect. A
                        // failed precondition, in contrast, grants no ownership.
                        // A failed readback during a restore must never put
                        // the temporary preview back on the desktop.
                        if (attempted && !confirmed && !command.RestoringRgb) {
                            bool ignored;
                            // Cancellation rejects the new table, never its
                            // guarded cleanup if the same table is still live.
                            replace(panel,after,before,null,out ignored);
                        }
                    }
                } catch (SystemException) { return null; }
            }
        }

        static class Gdi
        {
            [DllImport("gdi32.dll",CharSet=CharSet.Unicode)]
            static extern IntPtr CreateDC(string driver,string device,string port,IntPtr mode);
            [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);
            [DllImport("gdi32.dll")] static extern bool GetDeviceGammaRamp(IntPtr dc,[Out] ushort[] values);
            [DllImport("gdi32.dll")] static extern bool SetDeviceGammaRamp(IntPtr dc,[In] ushort[] values);

            static IntPtr Open(Panel panel)
            {
                var live=Displays.ColorScreen(panel);
                if (live==null) return IntPtr.Zero;
                return CreateDC(live.DeviceName,live.DeviceName,null,IntPtr.Zero);
            }

            static ushort[] Read(Panel panel,IntPtr dc)
            {
                var values=new ushort[3*Size];
                return Displays.ColorScreen(panel)!=null && GetDeviceGammaRamp(dc,values) &&
                    Displays.ColorScreen(panel)!=null ? values : null;
            }

            internal static ushort[] Read(Panel panel)
            {
                IntPtr dc=Open(panel);
                if (dc==IntPtr.Zero) return null;
                try { return Read(panel,dc); }
                finally { DeleteDC(dc); }
            }

            internal static bool Replace(Panel panel,ushort[] expected,ushort[] target,Func<bool> invalid,out bool attempted)
            {
                attempted=false;
                IntPtr dc=Open(panel);
                if (dc==IntPtr.Zero) return false;
                try {
                    // The generation guard can also check saved settings and
                    // the peer inventory. Compare the live LUT after that I/O.
                    if (invalid!=null && invalid()) return false;
                    var current=Read(panel,dc);
                    if (current==null || !expected.SequenceEqual(current) || Displays.ColorScreen(panel)==null)
                        return false;
                    attempted=true;
                    if (!SetDeviceGammaRamp(dc,target)) return false;
                    var actual=Read(panel,dc);
                    return actual!=null && target.SequenceEqual(actual);
                } finally { DeleteDC(dc); }
            }
        }
    }
}
