using System;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

namespace LumaPair
{
    // Passive SDR samples. This tool never changes a display setting or
    // moves the editor. Both cards disappear if either screen is lost.
    internal sealed class BrightnessCards : IDisposable
    {
        readonly Window owner;
        readonly Window[] cards=new Window[2];
        readonly Rect[] work={Rect.Empty,Rect.Empty};
        readonly double[] scale=new double[2];
        readonly DispatcherTimer timer=new DispatcherTimer { Interval=TimeSpan.FromSeconds(90) };
        readonly HwndSource editor;
        bool disposed,queued,hooked;
        internal event EventHandler Closed;

        BrightnessCards(Window owner)
        {
            this.owner=owner;
            editor=PresentationSource.FromVisual(owner) as HwndSource;
        }

        static SolidColorBrush Gray(byte level)
        {
            // Theme colors would tint or invert the white field in dark mode.
            var brush=new SolidColorBrush(Color.FromRgb(level,level,level));
            brush.Freeze();
            return brush;
        }

        internal static Viewbox Pattern(string title)
        {
            var body=new DockPanel { Width=420,Height=420,Background=Gray(28) };
            var caption=new TextBlock { Text=title,Foreground=Gray(230),FontSize=16,
                FontWeight=FontWeights.SemiBold,TextAlignment=TextAlignment.Center,
                TextTrimming=TextTrimming.CharacterEllipsis,Margin=new Thickness(14,10,14,3) };
            DockPanel.SetDock(caption,Dock.Top);
            body.Children.Add(caption);
            var bands=new UniformGrid { Columns=1,Rows=4,Margin=new Thickness(14,3,14,9) };
            foreach (byte level in new byte[]{255,200,150,90})
                bands.Children.Add(new Border { Background=Gray(level),CornerRadius=new CornerRadius(6),
                    Margin=new Thickness(0,5,0,5) });
            body.Children.Add(bands);
            return new Viewbox { Stretch=Stretch.Fill,Child=body };
        }

        // Use the same unobstructed areas as the phone charts, but give both
        // cards the same logical size. Only sizes scale, never desktop origins.
        internal static Rect[] Layout(Rect first,Rect second,Rect editor,double a,double b)
        {
            if (editor.IsEmpty || Overlap(first,second) || !(a>=1 && a<=5 && b>=1 && b<=5)) return null;
            var left=RgbCharts.PhoneBounds(first,editor,a);
            var right=RgbCharts.PhoneBounds(second,editor,b);
            if (left.IsEmpty || right.IsEmpty) return null;
            double edge=Math.Floor(Math.Min(480,Math.Min(left.Width/a,right.Width/b)));
            return new[]{Center(left,Math.Floor(edge*a)),Center(right,Math.Floor(edge*b))};
        }

        static Rect Center(Rect area,double side)
        {
            return new Rect(Math.Floor(area.X+(area.Width-side)/2),
                Math.Floor(area.Y+(area.Height-side)/2),side,side);
        }

        static bool Overlap(Rect a,Rect b)
        {
            var hit=Rect.Intersect(a,b);
            return hit.Width>0 && hit.Height>0;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct Bounds { internal int X,Y,Right,Bottom; }
        [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]
        struct Info {
            internal int Size;
            internal Bounds Screen,Work;
            internal int Flags;
            [MarshalAs(UnmanagedType.ByValTStr,SizeConst=32)] internal string Name;
        }

        delegate bool MonitorCallback(IntPtr monitor,IntPtr dc,IntPtr rect,IntPtr data);
        [DllImport("user32.dll")] static extern bool EnumDisplayMonitors(IntPtr dc,IntPtr rect,MonitorCallback callback,IntPtr data);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern bool GetMonitorInfo(IntPtr monitor,ref Info info);
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr hwnd,out Bounds rect);
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr hwnd,IntPtr after,int x,int y,int w,int h,uint flags);
        [DllImport("user32.dll")] static extern IntPtr SetThreadDpiAwarenessContext(IntPtr context);
        [DllImport("shcore.dll")] static extern int GetScaleFactorForMonitor(IntPtr monitor,out int percent);

        sealed class Pixels : IDisposable
        {
            readonly IntPtr previous;
            internal Pixels()
            {
                previous=SetThreadDpiAwarenessContext(new IntPtr(-3));
                if (previous==IntPtr.Zero) throw new Win32Exception();
            }
            public void Dispose() { SetThreadDpiAwarenessContext(previous); }
        }

        bool Resolve(Panel source,Panel target)
        {
            // Validate against the inventory in its original coordinate space.
            // Look up physical work areas by handle, never by nearest monitor.
            var monitors=new IntPtr[2];
            if (!EnumDisplayMonitors(IntPtr.Zero,IntPtr.Zero,delegate(IntPtr h,IntPtr dc,IntPtr rect,IntPtr data) {
                var info=new Info { Size=Marshal.SizeOf(typeof(Info)) };
                if (!GetMonitorInfo(h,ref info)) return false;
                int i=String.Equals(info.Name,source.DeviceName,StringComparison.OrdinalIgnoreCase) ? 0 :
                    String.Equals(info.Name,target.DeviceName,StringComparison.OrdinalIgnoreCase) ? 1 : -1;
                if (i<0) return true;
                var p=i==0 ? source : target;
                var s=info.Screen;
                if (monitors[i]!=IntPtr.Zero || s.X!=p.Left || s.Y!=p.Top ||
                    s.Right-s.X!=p.Width || s.Bottom-s.Y!=p.Height) return false;
                monitors[i]=h;
                return true;
            },IntPtr.Zero)) return false;
            using (new Pixels()) for (int i=0;i<2;i++) {
                var info=new Info { Size=Marshal.SizeOf(typeof(Info)) };
                int percent;
                if (monitors[i]==IntPtr.Zero || !GetMonitorInfo(monitors[i],ref info) ||
                    !String.Equals(info.Name,i==0 ? source.DeviceName : target.DeviceName,StringComparison.OrdinalIgnoreCase) ||
                    GetScaleFactorForMonitor(monitors[i],out percent)!=0 || percent<100 || percent>500) return false;
                var w=info.Work;
                if (w.Right<=w.X || w.Bottom<=w.Y) return false;
                work[i]=new Rect(w.X,w.Y,w.Right-w.X,w.Bottom-w.Y);
                scale[i]=percent/100.0;
            }
            return true;
        }

        static Rect Actual(IntPtr hwnd)
        {
            Bounds r;
            if (!GetWindowRect(hwnd,out r) || r.Right<=r.X || r.Bottom<=r.Y) return Rect.Empty;
            return new Rect(r.X,r.Y,r.Right-r.X,r.Bottom-r.Y);
        }

        bool Place()
        {
            if (disposed || editor==null || editor.IsDisposed || !owner.IsVisible ||
                owner.WindowState==WindowState.Minimized) return false;
            using (new Pixels()) {
                var bounds=Actual(editor.Handle);
                var boxes=Layout(work[0],work[1],bounds,scale[0],scale[1]);
                if (boxes==null) return false;
                for (int i=0;i<2;i++) {
                    var hwnd=new WindowInteropHelper(cards[i]).Handle;
                    var b=boxes[i];
                    const uint NoActivate=0x10,NoOwnerZOrder=0x200;
                    if (!SetWindowPos(hwnd,editor.Handle,(int)b.X,(int)b.Y,(int)b.Width,(int)b.Height,
                        NoActivate|NoOwnerZOrder)) return false;
                    var actual=Actual(hwnd);
                    if (actual.IsEmpty || !work[i].Contains(actual) || Overlap(actual,bounds)) return false;
                }
            }
            return true;
        }

        static IntPtr Passive(IntPtr hwnd,int msg,IntPtr w,IntPtr l,ref bool handled)
        {
            if (msg!=0x21) return IntPtr.Zero; // WM_MOUSEACTIVATE
            handled=true;
            return new IntPtr(4); // MA_NOACTIVATEANDEAT
        }

        bool Open(Panel source,Panel target)
        {
            if (editor==null || !Resolve(source,target)) return false;
            for (int i=0;i<2;i++) {
                string title=i==0 ? L.Text("Reference screen") : L.Text("Adjusted screen");
                // Siblings of the modal editor stay below it in the z-order.
                var card=cards[i]=new Window { Owner=owner.Owner,WindowStyle=WindowStyle.None,
                    WindowStartupLocation=WindowStartupLocation.Manual,ResizeMode=ResizeMode.NoResize,
                    IsEnabled=false,Focusable=false,ShowActivated=false,ShowInTaskbar=false,
                    FontFamily=owner.FontFamily,Language=owner.Language,FlowDirection=owner.FlowDirection,
                    UseLayoutRounding=true,Title=title,Background=Gray(28),Content=Pattern(title) };
                IntPtr handle;
                using (new Pixels()) handle=new WindowInteropHelper(card).EnsureHandle();
                var surface=HwndSource.FromHwnd(handle);
                if (surface==null) return false;
                surface.AddHook(Passive);
                // Each card lives on its own monitor. A DPI change there may
                // leave the editor's DPI unchanged.
                surface.AddHook(LayoutMessage);
            }
            if (!Place()) return false;
            foreach (var card in cards) card.Show();
            if (!Place()) return false;
            owner.Closed+=End;
            owner.StateChanged+=End;
            owner.IsVisibleChanged+=VisibilityChanged;
            owner.LocationChanged+=Move;
            owner.SizeChanged+=Move;
            editor.AddHook(LayoutMessage);
            hooked=true;
            timer.Tick+=End;
            timer.Start();
            return true;
        }

        internal static BrightnessCards Show(Window owner,Panel source,Panel target)
        {
            if (owner==null || !owner.CheckAccess() || !owner.IsVisible || owner.WindowState==WindowState.Minimized ||
                !RgbCharts.Independent(source,target)) return null;
            var pair=new BrightnessCards(owner);
            try { if (pair.Open(source,target)) return pair; }
            catch (InvalidOperationException) { }
            catch (Win32Exception) { }
            catch (COMException) { }
            catch (EntryPointNotFoundException) { }
            catch (DllNotFoundException) { }
            pair.Dispose();
            return null;
        }

        internal static bool LayoutChanged(bool placed,int msg,long value)
        {
            // Initial placement can itself cross DPI boundaries. From then on
            // invalidate both cards on WM_DISPLAYCHANGE, WM_DPICHANGED or SPI_SETWORKAREA.
            return placed && (msg==0x7e || msg==0x2e0 || (msg==0x1a && value==0x2f));
        }

        IntPtr LayoutMessage(IntPtr hwnd,int msg,IntPtr w,IntPtr l,ref bool handled)
        {
            if (!disposed && LayoutChanged(hooked,msg,w.ToInt64()))
                owner.Dispatcher.BeginInvoke(DispatcherPriority.Send,new Action(Dispose));
            return IntPtr.Zero;
        }

        void Move(object sender,EventArgs args)
        {
            if (disposed || queued) return;
            queued=true;
            owner.Dispatcher.BeginInvoke(DispatcherPriority.Render,new Action(delegate {
                queued=false;
                if (disposed) return;
                try { if (Place()) return; }
                catch (InvalidOperationException) { }
                catch (Win32Exception) { }
                Dispose();
            }));
        }

        void VisibilityChanged(object sender,DependencyPropertyChangedEventArgs args) { if (!owner.IsVisible) Dispose(); }
        void End(object sender,EventArgs args) { Dispose(); }

        public void Dispose()
        {
            if (disposed) return;
            disposed=true;
            timer.Stop();
            timer.Tick-=End;
            owner.Closed-=End;
            owner.StateChanged-=End;
            owner.IsVisibleChanged-=VisibilityChanged;
            owner.LocationChanged-=Move;
            owner.SizeChanged-=Move;
            if (hooked && !editor.IsDisposed) editor.RemoveHook(LayoutMessage);
            foreach (var card in cards) if (card!=null) card.Close();
            var closed=Closed;
            if (closed!=null) closed(this,EventArgs.Empty);
        }
    }
}
