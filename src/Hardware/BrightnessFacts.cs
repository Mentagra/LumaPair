using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using Output = System.Tuple<long,uint>;

namespace LumaPair
{
    // DisplayMonitor describes a full-frame maximum. It cannot measure the
    // current panel luminance or the shape of its backlight control.
    internal sealed class BrightnessFacts
    {
        internal double SourceNits, TargetNits;
        internal int[] SourceRgb, TargetRgb;
        const int TimeoutMs=4500;
        static int reading;

        internal static BrightnessFacts Read(Panel source,Panel target)
        {
            if (source==null || target==null || Interlocked.CompareExchange(ref reading,1,0)!=0) return null;
            source=source.Copy();
            target=target.Copy();
            var clock=Stopwatch.StartNew();
            Task<BrightnessFacts> work;
            try {
                // Bound the caller's wait even for a stalled native display driver.
                // A timed-out worker cannot spawn another concurrent reader.
                work=Task.Factory.StartNew(delegate {
                    try {
                        return Collect(source,target,()=>Routes(source,target),()=>Monitors(clock),
                            p=>clock.ElapsedMilliseconds<TimeoutMs ? Ramp(p) : null);
                    } catch (Exception) { return null; }
                    finally { Interlocked.Exchange(ref reading,0); }
                },CancellationToken.None,TaskCreationOptions.None,TaskScheduler.Default);
            } catch (Exception) {
                Interlocked.Exchange(ref reading,0);
                return null;
            }
            return work.Wait(TimeoutMs) && clock.ElapsedMilliseconds<TimeoutMs ? work.Result : null;
        }

        internal static BrightnessFacts Collect(Panel source,Panel target,Func<Dictionary<string,Output>> routes,
            Func<Dictionary<Output,double>> monitors,Func<Panel,ushort[]> ramp)
        {
            if (source==null || target==null || !Config.ValidId(source.Id) || !Config.ValidId(target.Id) ||
                !String.IsNullOrEmpty(source.Error) || !String.IsNullOrEmpty(target.Error) ||
                String.Equals(source.Id,target.Id,StringComparison.OrdinalIgnoreCase) ||
                String.IsNullOrWhiteSpace(source.DeviceName) || String.IsNullOrWhiteSpace(target.DeviceName) ||
                String.Equals(source.DeviceName,target.DeviceName,StringComparison.OrdinalIgnoreCase)) return null;
            var before=routes();
            Output a,b;
            if (before==null || !before.TryGetValue(source.DeviceName,out a) ||
                !before.TryGetValue(target.DeviceName,out b) || before.Values.Distinct().Count()!=before.Count)
                return null;
            var nits=monitors();
            double x,y;
            if (nits==null || !nits.TryGetValue(a,out x) || !nits.TryGetValue(b,out y) ||
                !(x>0 && x<=10000 && y>0 && y<=10000)) return null;
            // Decode only accepts exact, linear, whole-percent channel ramps.
            // The preset is a format tag for Decode. No DDC preset is read or set.
            var left=GpuColor.Decode(ramp(source),5);
            var right=GpuColor.Decode(ramp(target),5);
            if (left==null || right==null || !left.Same(GpuColor.Decode(ramp(source),5)) ||
                !right.Same(GpuColor.Decode(ramp(target),5))) return null;
            var after=routes();
            if (after==null || after.Count!=before.Count ||
                before.Any(p=>!after.ContainsKey(p.Key) || !p.Value.Equals(after[p.Key]))) return null;
            return new BrightnessFacts { SourceNits=x,TargetNits=y,
                SourceRgb=new[]{left.Red,left.Green,left.Blue}, TargetRgb=new[]{right.Red,right.Green,right.Blue} };
        }

        // DISPLAYCONFIG_PATH_INFO, including the 20-byte source info and
        // 48-byte target info. LUID consists of an unsigned low and signed high DWORD.
        [StructLayout(LayoutKind.Explicit,Size=72)]
        struct Path
        {
            [FieldOffset(0)] internal long SourceAdapter;
            [FieldOffset(8)] internal uint Source;
            [FieldOffset(20)] internal long TargetAdapter;
            [FieldOffset(28)] internal uint Target;
            [FieldOffset(60)] internal int Available;
            [FieldOffset(68)] internal uint Flags;
        }
        [StructLayout(LayoutKind.Sequential,Pack=4)]
        struct Header { internal int Type,Size; internal long Adapter; internal uint Id; }
        [StructLayout(LayoutKind.Sequential,Pack=4,CharSet=CharSet.Unicode)]
        struct SourceName
        {
            internal Header Header;
            [MarshalAs(UnmanagedType.ByValTStr,SizeConst=32)] internal string Name;
        }
        [StructLayout(LayoutKind.Sequential,Pack=4)]
        struct ColorInfo { internal Header Header; internal uint Flags,Encoding,Bits,Mode; }
        [DllImport("user32.dll")] static extern int GetDisplayConfigBufferSizes(uint flags,out uint paths,out uint modes);
        [DllImport("user32.dll")] static extern int QueryDisplayConfig(uint flags,ref uint count,[Out] Path[] paths,
            ref uint modeCount,[Out] byte[] modes,IntPtr topology);
        [DllImport("user32.dll")] static extern int DisplayConfigGetDeviceInfo(ref SourceName info);
        [DllImport("user32.dll")] static extern int DisplayConfigGetDeviceInfo(ref ColorInfo info);

        internal static bool IsSdr(uint flags,uint mode)
        {
            // Active advanced color and forced wide gamut are unsafe. Mere
            // support for HDR does not prevent a monitor from operating in SDR.
            return mode==0 && (flags&6)==0;
        }

        static bool Sdr(Path path)
        {
            // GET_ADVANCED_COLOR_INFO_2 reports the active color mode explicitly.
            // Accept the legacy flags only if the newer query is unsupported.
            var color=new ColorInfo { Header=new Header { Type=15,Size=36,
                Adapter=path.TargetAdapter,Id=path.Target } };
            int code=DisplayConfigGetDeviceInfo(ref color);
            if (code==0) return IsSdr(color.Flags,color.Mode);
            if (code!=87 && code!=50) return false;
            color.Header.Type=9;
            color.Header.Size=32;
            return DisplayConfigGetDeviceInfo(ref color)==0 && IsSdr(color.Flags,0);
        }

        static Dictionary<string,Output> Routes(Panel source,Panel target)
        {
            const uint active=2; // QDC_ONLY_ACTIVE_PATHS
            uint count,modes;
            if (Displays.ColorScreen(source)==null || Displays.ColorScreen(target)==null ||
                GetDisplayConfigBufferSizes(active,out count,out modes)!=0 ||
                count<2 || count>256 || modes==0 || modes>1024) return null;
            var paths=new Path[count];
            if (QueryDisplayConfig(active,ref count,paths,ref modes,new byte[64*modes],IntPtr.Zero)!=0) return null;
            var result=new Dictionary<string,Output>(StringComparer.OrdinalIgnoreCase);
            for (int i=0;i<count;i++) {
                Path path=paths[i];
                var device=new SourceName { Header=new Header { Type=1,Size=84,
                    Adapter=path.SourceAdapter,Id=path.Source } };
                if ((path.Flags&1)==0 || path.Available==0 || DisplayConfigGetDeviceInfo(ref device)!=0 ||
                    String.IsNullOrWhiteSpace(device.Name) || result.ContainsKey(device.Name)) return null;
                if ((result.Comparer.Equals(device.Name,source.DeviceName) ||
                    result.Comparer.Equals(device.Name,target.DeviceName)) && !Sdr(path)) return null;
                result.Add(device.Name,Tuple.Create(path.TargetAdapter,path.Target));
            }
            return result;
        }

        // Late-bind the OS projection so the main executable keeps running on
        // systems without DisplayMonitor or the corresponding Windows metadata.
        static Type RuntimeType(string ns,string name)
        {
            return Type.GetType(ns+"."+name+", "+ns+", ContentType=WindowsRuntime",true);
        }

        static object Await(MethodInfo asTask,Type result,object operation,Stopwatch clock)
        {
            var task=(Task)asTask.MakeGenericMethod(result).Invoke(null,new[]{operation});
            long left=TimeoutMs-clock.ElapsedMilliseconds;
            return left>0 && task.Wait((int)left) ? task.GetType().GetProperty("Result").GetValue(task) : null;
        }

        static Dictionary<Output,double> Monitors(Stopwatch clock)
        {
            const string ns="Windows.Devices.Enumeration";
            Type device=RuntimeType(ns,"DeviceInformation"), collection=RuntimeType(ns,"DeviceInformationCollection");
            Type monitor=RuntimeType("Windows.Devices.Display","DisplayMonitor");
            var extensions=Type.GetType("System.WindowsRuntimeSystemExtensions, System.Runtime.WindowsRuntime, "+
                "Version=4.0.0.0, Culture=neutral, PublicKeyToken=b77a5c561934e089",true);
            var asTask=extensions.GetMethods().Single(m=>m.Name=="AsTask" && m.GetParameters().Length==1 &&
                m.GetParameters()[0].ParameterType.Name=="IAsyncOperation`1");
            var selector=monitor.GetMethod("GetDeviceSelector").Invoke(null,null);
            var query=device.GetMethod("FindAllAsync",new[]{typeof(string)}).Invoke(null,new[]{selector});
            var list=Await(asTask,collection,query,clock) as IEnumerable;
            if (list==null) return null;
            var result=new Dictionary<Output,double>();
            foreach (object info in list) {
                if (clock.ElapsedMilliseconds>=TimeoutMs) return null;
                // Pass the opaque interface ID back to WinRT. Never parse, log
                // or save a device path, or match using a model name or order.
                var op=monitor.GetMethod("FromInterfaceIdAsync").Invoke(null,new[]{device.GetProperty("Id").GetValue(info)});
                var item=Await(asTask,monitor,op,clock);
                if (item==null) return null;
                var adapter=monitor.GetProperty("DisplayAdapterId").GetValue(item);
                long high=(int)adapter.GetType().GetField("HighPart").GetValue(adapter);
                uint low=(uint)adapter.GetType().GetField("LowPart").GetValue(adapter);
                uint target=(uint)monitor.GetProperty("DisplayAdapterTargetId").GetValue(item);
                var key=Tuple.Create((high<<32)|low,target);
                if (result.ContainsKey(key)) return null;
                result.Add(key,(float)monitor.GetProperty("MaxAverageFullFrameLuminanceInNits").GetValue(item));
            }
            return result;
        }

        [DllImport("gdi32.dll",CharSet=CharSet.Unicode)]
        static extern IntPtr CreateDC(string driver,string device,string port,IntPtr mode);
        [DllImport("gdi32.dll")] static extern bool GetDeviceGammaRamp(IntPtr dc,[Out] ushort[] values);
        [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);

        static ushort[] Ramp(Panel panel)
        {
            var live=Displays.ColorScreen(panel);
            if (live==null) return null;
            IntPtr dc=CreateDC(live.DeviceName,live.DeviceName,null,IntPtr.Zero);
            if (dc==IntPtr.Zero) return null;
            try {
                var values=new ushort[768];
                return Displays.ColorScreen(panel)!=null && GetDeviceGammaRamp(dc,values) &&
                    Displays.ColorScreen(panel)!=null ? values : null;
            } finally { DeleteDC(dc); }
        }
    }
}
