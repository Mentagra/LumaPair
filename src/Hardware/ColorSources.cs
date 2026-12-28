using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace LumaPair
{
    // The live desktop mapping uses GDI only. No WMI scan, DDC handles or
    // fallback to the primary monitor when a device has moved or disappeared.
    internal static partial class Displays
    {
        internal static Panel ColorScreen(Panel selected)
        {
            Screen live;
            if (selected==null || !Config.ValidId(selected.Id) ||
                !Desktop().TryGetValue(selected.Id,out live)) return null;
            return ColorSources.Matches(selected,live.Panel) ? live.Panel : null;
        }
    }

    internal sealed class ColorProfile
    {
        internal string Name="—", White="—", Primaries="";
        internal bool Matrix;
        // Relative linear sRGB, not a measurement of emitted light or DDC gains.
        internal double[] WhiteRgb;
    }

    internal static class ColorSources
    {
        const int MaxBytes=4*1024*1024;

        [StructLayout(LayoutKind.Sequential)]
        struct Point { internal int X,Y; }
        [DllImport("user32.dll")] static extern bool GetPhysicalCursorPos(out Point p);
        [DllImport("user32.dll")] static extern IntPtr SetThreadDpiAwarenessContext(IntPtr context);
        [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr window);
        [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr window,IntPtr dc);
        [DllImport("gdi32.dll")] static extern uint GetPixel(IntPtr dc,int x,int y);
        [DllImport("gdi32.dll",CharSet=CharSet.Unicode)]
        static extern IntPtr CreateDC(string driver,string device,string port,IntPtr mode);
        [DllImport("gdi32.dll",CharSet=CharSet.Unicode)]
        static extern bool GetICMProfile(IntPtr dc,ref uint length,StringBuilder path);
        [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);

        internal static bool Matches(Panel selected,Panel live)
        {
            return selected!=null && live!=null && string.IsNullOrEmpty(live.Error) &&
                Config.ValidId(selected.Id) && !string.IsNullOrWhiteSpace(live.DeviceName) &&
                string.Equals(selected.Id,live.Id,StringComparison.OrdinalIgnoreCase) &&
                string.Equals(selected.DeviceName,live.DeviceName,StringComparison.OrdinalIgnoreCase);
        }

        internal static bool Contains(Panel live,int x,int y)
        {
            return live!=null && x>=live.Left && y>=live.Top &&
                (long)x-live.Left<live.Width && (long)y-live.Top<live.Height;
        }

        internal static int[] Pixel(uint color)
        {
            // COLORREF is 0x00bbggrr. CLR_INVALID must never look like white.
            if (color>0xffffff) return null;
            return new[]{(int)(color&255),(int)((color>>8)&255),(int)(color>>16)};
        }

        // One point, once, on explicit request. Match the physical pixel and
        // fresh monitor bounds even on a mixed-DPI desktop with negative origins.
        internal static int[] Pick(Panel screen)
        {
            try {
                IntPtr previous=SetThreadDpiAwarenessContext(new IntPtr(-3)); // PER_MONITOR_AWARE
                if (previous==IntPtr.Zero) return null;
                try {
                    Panel live=Displays.ColorScreen(screen);
                    Point p,after;
                    if (live==null || !GetPhysicalCursorPos(out p) || !Contains(live,p.X,p.Y)) return null;
                    IntPtr dc=GetDC(IntPtr.Zero);
                    if (dc==IntPtr.Zero) return null;
                    uint color;
                    try { color=GetPixel(dc,p.X,p.Y); }
                    finally { ReleaseDC(IntPtr.Zero,dc); }
                    if (!GetPhysicalCursorPos(out after) || after.X!=p.X || after.Y!=p.Y ||
                        !Contains(Displays.ColorScreen(live),p.X,p.Y)) return null;
                    return Pixel(color);
                } finally { SetThreadDpiAwarenessContext(previous); }
            } catch (SystemException) { return null; }
        }

        static string ProfilePath(string name)
        {
            IntPtr dc=CreateDC(name,name,null,IntPtr.Zero);
            if (dc==IntPtr.Zero) return null;
            try {
                var path=new StringBuilder(32768);
                uint length=(uint)path.Capacity;
                return GetICMProfile(dc,ref length,path) ? path.ToString() : null;
            } finally { DeleteDC(dc); }
        }

        internal static ColorProfile Profile(Panel screen)
        {
            var result=new ColorProfile();
            try {
                Panel live=Displays.ColorScreen(screen);
                if (live==null) return result;
                string path=ProfilePath(live.DeviceName);
                if (string.IsNullOrEmpty(path) || path.Length<4 || path[1]!=':' || path[2]!='\\' ||
                    path.IndexOf(':',2)>=0) return result;
                string name=Path.GetFileName(path);
                if (string.IsNullOrWhiteSpace(name)) return result;
                result.Name=name;
                string extension=Path.GetExtension(name);
                if ((!extension.Equals(".icm",StringComparison.OrdinalIgnoreCase) &&
                     !extension.Equals(".icc",StringComparison.OrdinalIgnoreCase)) ||
                    new DriveInfo(path.Substring(0,3)).DriveType!=DriveType.Fixed ||
                    (File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0) return result;
                using (var input=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read))
                using (var reader=new BinaryReader(input)) {
                    long length=input.Length;
                    if (length>=132 && length<=MaxBytes) {
                        byte[] data=reader.ReadBytes((int)length);
                        if (data.Length==length) result=Parse(data);
                    }
                }
                result.Name=name;
                return Displays.ColorScreen(live)!=null ? result : new ColorProfile();
            } catch (SystemException) { return result; }
        }

        // ICC.1 RGB display matrix/TRC subset. No LUT evaluation, activation,
        // profile installation or color-transform calls on untrusted bytes.
        internal static ColorProfile Parse(byte[] data)
        {
            if (data==null || data.Length<132 || data.Length>MaxBytes) return new ColorProfile();
            return new Icc(data).Read();
        }

        sealed class Icc
        {
            readonly byte[] data;
            struct Tag { internal int Offset,Size; }
            readonly Dictionary<string,Tag> tags=new Dictionary<string,Tag>(StringComparer.Ordinal);
            internal Icc(byte[] data) { this.data=data; }

            int U16(int p) { return (data[p]<<8)|data[p+1]; }
            int I32(int p) { return (U16(p)<<16)|U16(p+2); }
            double Fixed(int p) { return I32(p)/65536.0; }
            string Code(int p) { return Encoding.ASCII.GetString(data,p,4); }

            bool Directory()
            {
                if (I32(0)!=data.Length || (data[8]!=2 && data[8]!=4) || Code(36)!="acsp" ||
                    Code(12)!="mntr" || Code(16)!="RGB " || Code(20)!="XYZ " || !D50(Vector(68))) return false;
                int count=I32(128);
                if (count<7 || count>256 || 132+12*count>data.Length) return false;
                int start=132+12*count;
                for (int i=132; i<start; i+=12) {
                    string name=Code(i);
                    int offset=I32(i+4),size=I32(i+8);
                    if (tags.ContainsKey(name) || offset<start || (offset&3)!=0 ||
                        size<8 || size>data.Length || offset>data.Length-size) return false;
                    // ICC permits identical payloads (often all three curves).
                    // Partial overlap or different lengths at one address are ambiguous.
                    foreach (Tag t in tags.Values)
                        if (offset<t.Offset+t.Size && t.Offset<offset+size &&
                            (offset!=t.Offset || size!=t.Size)) return false;
                    tags.Add(name,new Tag { Offset=offset,Size=size });
                }
                return true;
            }

            double[] Vector(int p)
            {
                return new[]{Fixed(p),Fixed(p+4),Fixed(p+8)};
            }

            static bool D50(double[] v)
            {
                return v!=null && Math.Abs(v[0]-.9642)<.001 && Math.Abs(v[1]-1)<.001 && Math.Abs(v[2]-.8249)<.001;
            }

            double[] Xyz(string name)
            {
                Tag tag;
                if (!tags.TryGetValue(name,out tag) || tag.Size!=20 || Code(tag.Offset)!="XYZ " ||
                    I32(tag.Offset+4)!=0) return null;
                return Vector(tag.Offset+8);
            }

            bool Curve(string name)
            {
                Tag t;
                if (!tags.TryGetValue(name,out t) || t.Size<12 || I32(t.Offset+4)!=0) return false;
                int p=t.Offset;
                if (Code(p)=="curv") {
                    int n=I32(p+8);
                    if (n<0 || n>65536 || t.Size!=12+2*n) return false;
                    if (n==0) return true; // linear
                    if (n==1) return U16(p+12)>0 && U16(p+12)<=16*256;
                    int first=U16(p+12),last=first;
                    for (int j=1; j<n; ++j) {
                        int y=U16(p+12+2*j);
                        if (y<last) return false;
                        last=y;
                    }
                    return last>first;
                }
                if (Code(p)!="para" || U16(p+10)!=0) return false;
                int kind=U16(p+8);
                int[] parameters={1,3,4,5,7};
                if (kind>4 || t.Size!=12+4*parameters[kind]) return false;
                double g=Fixed(p+12);
                if (g<=0 || g>16) return false;
                if (kind==0) return true;
                double a=Fixed(p+16),b=Fixed(p+20);
                if (a<=0 || a+b<=0) return false;
                double c=kind>=2 ? Fixed(p+24) : 0;
                double e=kind==4 ? Fixed(p+32) : kind==2 ? c : 0;
                double end=Math.Pow(a+b,g)+e;
                if (end<=0 || end>1.01) return false;
                if (kind<3) return c>=0 && end>c;
                double d=Fixed(p+28),f=kind==4 ? Fixed(p+36) : 0;
                if (c<0 || d<0 || d>1 || f<0 || a*d+b<-.0001) return false;
                return Math.Abs(Math.Pow(Math.Max(0,a*d+b),g)+e-(c*d+f))<.01 && end>f;
            }

            static double Det(double[] a,double[] b,double[] c)
            {
                return a[0]*(b[1]*c[2]-b[2]*c[1])-a[1]*(b[0]*c[2]-b[2]*c[0])+a[2]*(b[0]*c[1]-b[1]*c[0]);
            }

            // Solve chad * native = PCS. The nine s15Fixed16 values are
            // row-major. Recover both white and primaries in the same space.
            double[] Native(double[] v)
            {
                Tag t;
                if (!tags.TryGetValue("chad",out t) || t.Size!=44 ||
                    Code(t.Offset)!="sf32" || I32(t.Offset+4)!=0) return null;
                int p=t.Offset+8;
                var a=new[]{Fixed(p),Fixed(p+12),Fixed(p+24)};
                var b=new[]{Fixed(p+4),Fixed(p+16),Fixed(p+28)};
                var c=new[]{Fixed(p+8),Fixed(p+20),Fixed(p+32)};
                double det=Det(a,b,c);
                if (det<.05 || det>10) return null;
                return new[]{Det(v,b,c)/det,Det(a,v,c)/det,Det(a,b,v)/det};
            }

            static string Xy(double[] v)
            {
                double sum=v[0]+v[1]+v[2];
                return string.Format(CultureInfo.InvariantCulture,"({0:0.0000}, {1:0.0000})",v[0]/sum,v[1]/sum);
            }

            static bool Primary(double[] v)
            {
                // Adapted wide-gamut colorants can be slightly negative.
                return v!=null && v[0]>=-.05 && v[1]>0 && v[2]>=-.05 &&
                    v[0]+v[1]+v[2]>.02 && v[0]+v[1]+v[2]<3;
            }

            static string Primaries(double[] r,double[] g,double[] b)
            {
                return "R "+Xy(r)+"  G "+Xy(g)+"  B "+Xy(b);
            }

            internal ColorProfile Read()
            {
                var result=new ColorProfile();
                if (!Directory() || !Curve("rTRC") || !Curve("gTRC") || !Curve("bTRC")) return result;
                var w=Xyz("wtpt");
                var r=Xyz("rXYZ");
                var g=Xyz("gXYZ");
                var b=Xyz("bXYZ");
                if (w==null || w[0]<=0 || w[2]<=0 || Math.Abs(w[1]-1)>.01 || (data[8]==4 && !D50(w)) ||
                    !Primary(r) || !Primary(g) || !Primary(b) || Det(r,g,b)<.001) return result;
                var pcs=Vector(68);
                for (int i=0; i<3; ++i)
                    if (Math.Abs(r[i]+g[i]+b[i]-pcs[i])>.015) return result;
                result.Matrix=true;
                result.Primaries="PCS D50 · "+Primaries(r,g,b);

                // The header and v4 wtpt are PCS D50, not measured screen
                // white. Never infer a correction from D50 alone, a legacy
                // device wtpt, an identity adaptation or a singular matrix.
                var white=Native(pcs);
                if (!D50(w) || white==null || D50(white) || Math.Abs(white[1]-1)>.02) return result;
                r=Native(r); g=Native(g); b=Native(b);
                if (!Primary(r) || !Primary(g) || !Primary(b)) return result;
                double x=white[0],y=white[1],z=white[2];
                double[] rgb={
                    3.2404542*x-1.5371385*y-.4985314*z,
                    -.9692660*x+1.8760108*y+.0415560*z,
                    .0556434*x-.2040259*y+1.0572252*z
                };
                double max=Math.Max(rgb[0],Math.Max(rgb[1],rgb[2]));
                if (max<=0 || Math.Min(rgb[0],Math.Min(rgb[1],rgb[2]))<.15*max) return result;
                for (int i=0; i<3; ++i) rgb[i]/=max;
                result.White=Xy(white);
                result.Primaries=Primaries(r,g,b);
                result.WhiteRgb=rgb;
                return result;
            }
        }
    }
}
