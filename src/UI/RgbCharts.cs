using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Forms = System.Windows.Forms;

namespace LumaPair
{
    // The two SDR charts contain identical samples. Camera charts identify
    // displays by role and number. No sampling or monitor commands here.
    internal sealed class RgbCharts : IDisposable
    {
        Window owner, referenceChart, targetChart;
        Window normalReference, normalTarget;
        Placement placement, camera;
        DispatcherTimer watch;
        bool pinned, hiddenByParent, physical, wasMaximized;
        double referenceScale, targetScale;
        Rect savedEditor;
        readonly List<ExtraChart> extraCharts=new List<ExtraChart>();

        sealed class ExtraChart
        {
            internal Window Window;
            internal Panel Screen;
            internal int Number;
            internal Rect Work;
            internal double Scale;
        }

        internal static bool CanCompare(Panel reference, Panel target)
        {
            return Independent(reference,target) && !target.BuiltIn;
        }

        internal static bool Independent(Panel a,Panel b)
        {
            return Valid(a) && Valid(b) &&
                !String.Equals(a.Id,b.Id,StringComparison.OrdinalIgnoreCase) &&
                !String.Equals(a.DeviceName,b.DeviceName,StringComparison.OrdinalIgnoreCase) &&
                !Overlap(Bounds(a),Bounds(b));
        }

        static bool Valid(Panel p)
        {
            return p != null && Config.ValidId(p.Id) && !String.IsNullOrWhiteSpace(p.DeviceName) &&
                p.Width>0 && p.Height>0 && (long)p.Left+p.Width<=Int32.MaxValue &&
                (long)p.Top+p.Height<=Int32.MaxValue;
        }

        static Rect Bounds(Panel p) { return new Rect(p.Left,p.Top,p.Width,p.Height); }

        static bool Overlap(Rect a, Rect b)
        {
            Rect hit=Rect.Intersect(a,b);
            return hit.Width>0 && hit.Height>0;
        }

        // Screen.FromRectangle silently substitutes the nearest monitor when
        // unplugged. Require both the device name and the expected geometry.
        static Rect WorkArea(Forms.Screen[] screens, Panel panel)
        {
            Rect result=Rect.Empty;
            foreach (var screen in screens) {
                if (!String.Equals(screen.DeviceName,panel.DeviceName,StringComparison.OrdinalIgnoreCase)) continue;
                var b=screen.Bounds;
                if (!result.IsEmpty || Bounds(panel)!=new Rect(b.X,b.Y,b.Width,b.Height)) return Rect.Empty;
                var w=screen.WorkingArea;
                result=Rect.Intersect(Bounds(panel),new Rect(w.X,w.Y,w.Width,w.Height));
            }
            return result;
        }

        internal sealed class Placement
        {
            internal Rect Reference, Target, Editor;
            internal Rect ReferenceWork, TargetWork;
            internal Panel ReferenceScreen, TargetScreen;
        }

        // Work areas are already in desktop coordinates. Scale the requested
        // sizes and gaps, never the origin of a secondary monitor.
        internal static Placement Arrange(Rect from, Rect to, double scale, Size desired, Size minimum)
        {
            if (from.IsEmpty || to.IsEmpty || Overlap(from,to) || !(scale>0) ||
                Double.IsInfinity(scale) || desired.IsEmpty || minimum.IsEmpty) return null;
            double gap=Math.Ceiling(12*scale);
            double minW=Math.Ceiling(minimum.Width*scale), minH=Math.Ceiling(minimum.Height*scale);
            double chartW=Math.Ceiling(200*scale), chartH=Math.Ceiling(152*scale);
            var layout=new Placement { ReferenceWork=from, TargetWork=to };
            from.Inflate(-gap,-gap);
            to.Inflate(-gap,-gap);
            if (from.Width<chartW || from.Height<chartH || to.Width<minW || to.Height<minH) return null;
            bool side=to.Width>=minW+gap+chartW, stacked=to.Height>=minH+gap+chartH;
            if (!side && !stacked) return null;
            side=side && (!stacked || to.Width>=to.Height);
            double w=Math.Min(Math.Max(minW,Math.Round(desired.Width*scale)),to.Width-(side?gap+chartW:0));
            double h=Math.Min(Math.Max(minH,Math.Round(desired.Height*scale)),to.Height-(side?0:gap+chartH));
            double cw=Math.Min(Math.Min(from.Width,Math.Round(620*scale)),to.Width-(side?gap+w:0));
            double ch=Math.Min(Math.Min(from.Height,Math.Round(490*scale)),to.Height-(side?0:gap+h));
            layout.Reference=Centered(from,cw,ch);
            layout.Target=Centered(to,cw,ch);
            layout.Editor=Centered(to,w,h);
            // Keep both samples towards one another, leaving the controls on
            // the outer edge. Portrait targets use a vertical split.
            if (side) {
                bool first=from.Left+from.Width/2<=to.Left+to.Width/2;
                double x=Math.Floor(to.Left+(to.Width-w-gap-cw)/2);
                layout.Target.X=first?x:x+w+gap;
                layout.Editor.X=first?x+cw+gap:x;
            } else {
                bool first=from.Top+from.Height/2<=to.Top+to.Height/2;
                double y=Math.Floor(to.Top+(to.Height-h-gap-ch)/2);
                layout.Target.Y=first?y:y+h+gap;
                layout.Editor.Y=first?y+ch+gap:y;
            }
            return layout;
        }

        static Rect Centered(Rect area,double width,double height)
        {
            return new Rect(Math.Floor(area.Left+(area.Width-width)/2),
                Math.Floor(area.Top+(area.Height-height)/2),width,height);
        }

        const double CaptionHeight=20;

        // The camera needs as many pixels as possible on each patch. The two
        // phone targets can have different sizes, unlike the visual comparison.
        // Keep the window square below its caption, in desktop coordinates.
        internal static Rect PhoneBounds(Rect work,Rect editor,double scale)
        {
            if (work.IsEmpty || !(scale>0) || Double.IsInfinity(scale)) return Rect.Empty;
            double margin=Math.Ceiling(12*scale), header=Math.Ceiling(CaptionHeight*scale);
            work.Inflate(-margin,-margin);
            if (work.IsEmpty) return Rect.Empty;
            if (!editor.IsEmpty) editor.Inflate(margin,margin);
            Rect best=Rect.Empty;
            if (editor.IsEmpty || !Overlap(work,editor)) {
                FitSquare(ref best,work,header);
            } else {
                // Every unobstructed square is wholly inside at least one of
                // these four strips, even when the editor straddles displays.
                Rect cut=Rect.Intersect(work,editor);
                FitSquare(ref best,new Rect(work.X,work.Y,cut.Left-work.Left,work.Height),header);
                FitSquare(ref best,new Rect(cut.Right,work.Y,work.Right-cut.Right,work.Height),header);
                FitSquare(ref best,new Rect(work.X,work.Y,work.Width,cut.Top-work.Top),header);
                FitSquare(ref best,new Rect(work.X,cut.Bottom,work.Width,work.Bottom-cut.Bottom),header);
            }
            return best.Width>=Math.Ceiling(100*scale) ? best : Rect.Empty;
        }

        internal static bool NeedsRoom(Placement layout,Rect editor,double fromScale,double toScale)
        {
            return !editor.IsEmpty && (PhoneBounds(layout.ReferenceWork,editor,fromScale).IsEmpty ||
                PhoneBounds(layout.TargetWork,editor,toScale).IsEmpty);
        }

        // Place the controls against the outer edge on entry only. Reserve
        // their full size when possible. On compact displays narrow the
        // scrollable editor only as far as it actually enlarges the square.
        internal static Rect CameraEditor(Rect from,Rect to,Size preferred,Size minimum,double scale)
        {
            if (from.IsEmpty || to.IsEmpty || Overlap(from,to) || preferred.IsEmpty || minimum.IsEmpty ||
                !(scale>0) || Double.IsInfinity(scale))
                return Rect.Empty;
            double gap=Math.Ceiling(12*scale), header=Math.Ceiling(CaptionHeight*scale);
            Rect free=to;
            free.Inflate(-gap,-gap);
            if (free.Width<minimum.Width || free.Height<minimum.Height) return Rect.Empty;
            double w=Math.Max(minimum.Width,Math.Min(preferred.Width,free.Width));
            double h=Math.Max(minimum.Height,Math.Min(preferred.Height,free.Height));
            double side=Math.Max(minimum.Width,Math.Min(w,free.Width-gap-(free.Height-header)));
            double rows=Math.Max(minimum.Height,Math.Min(h,free.Height-gap-header-free.Width));
            var leftRight=Centered(free,side,h);
            var topBottom=Centered(free,w,rows);
            leftRight.X=from.Left+from.Width/2<=to.Left+to.Width/2 ? free.Right-side : free.Left;
            topBottom.Y=from.Top+from.Height/2<=to.Top+to.Height/2 ? free.Bottom-rows : free.Top;
            var a=PhoneBounds(to,leftRight,scale);
            var b=PhoneBounds(to,topBottom,scale);
            if (a.IsEmpty && b.IsEmpty) return Rect.Empty;
            return a.Width>b.Width || (a.Width==b.Width && to.Width>=to.Height) ? leftRight : topBottom;
        }

        static void FitSquare(ref Rect best,Rect area,double header)
        {
            double side=Math.Floor(Math.Min(area.Width,area.Height-header));
            if (side>0 && side>best.Width) best=Centered(area,side,side+header);
        }

        // Actual sRGB solids must bypass Theme.Brush, including in dark mode.
        static SolidColorBrush Gray(byte level)
        {
            var brush=new SolidColorBrush(Color.FromRgb(level,level,level));
            brush.Freeze();
            return brush;
        }

        internal static DockPanel Pattern(string role,string name)
        {
            var body=new DockPanel { Background=Gray(38), LastChildFill=true };
            var header=new StackPanel { Margin=new Thickness(12,9,12,4) };
            header.Children.Add(new TextBlock { Text=role, FontSize=15, FontWeight=FontWeights.SemiBold,
                Foreground=Gray(255), TextAlignment=TextAlignment.Center, TextTrimming=TextTrimming.CharacterEllipsis });
            header.Children.Add(new TextBlock { Text=name, FontSize=12, Foreground=Gray(210),
                TextAlignment=TextAlignment.Center, TextTrimming=TextTrimming.CharacterEllipsis });
            DockPanel.SetDock(header,Dock.Top);
            body.Children.Add(header);
            var samples=new Grid { Margin=new Thickness(7,0,7,7), FlowDirection=FlowDirection.LeftToRight };
            samples.RowDefinitions.Add(new RowDefinition { Height=new GridLength(2,GridUnitType.Star) });
            samples.RowDefinitions.Add(new RowDefinition());
            for (int i=0;i<3;++i) samples.ColumnDefinitions.Add(new ColumnDefinition());
            byte[] levels={255,192,128,64};
            for (int i=0;i<levels.Length;++i) {
                var patch=new Border { Background=Gray(levels[i]), Margin=new Thickness(3),
                    CornerRadius=new CornerRadius(5) };
                Grid.SetRow(patch,i==0?0:1);
                Grid.SetColumn(patch,i==0?0:i-1);
                Grid.SetColumnSpan(patch,i==0?3:1);
                samples.Children.Add(patch);
            }
            body.Children.Add(samples);
            return body;
        }

        // Keep the original chart intact so returning from phone mode never
        // leaves different sample sizes, hidden patches or a stale role.
        internal sealed class ChartFrame : Decorator
        {
            readonly DockPanel normal;
            readonly string caption;
            readonly int number;

            internal ChartFrame(string role,string name,bool reference)
            {
                number=reference ? 1 : 2;
                caption=role+" · "+name;
                Child=normal=Pattern(role,name);
            }

            internal ChartFrame(string caption,int number)
            {
                this.caption=caption;
                this.number=number;
                Child=PhoneChart(caption,number);
            }

            PhoneHeader Header { get { return (PhoneHeader)((DockPanel)Child).Children[0]; } }

            internal void ScaleCaption(double factor)
            {
                Header.LayoutTransform=new ScaleTransform(factor,factor);
            }

            internal void PhonePattern(bool active)
            {
                if (active==IsPhone) return;
                Pin(false);
                Child=active ? PhoneChart(caption,number) : normal;
            }

            internal bool IsPhone { get { return Child!=normal; } }

            internal void Pin(bool active)
            {
                if (!IsPhone) return;
                var label=Header.Caption;
                label.Text=active ? L.Text("Open LumaPair")+"  ·  "+caption : caption;
                label.TextDecorations=active ? TextDecorations.Underline : null;
                Cursor=active ? Cursors.Hand : null;
            }
        }

        // Reserve the number's width before trimming even a long localized
        // caption. Pinning changes the action text, never the screen number.
        sealed class PhoneHeader : DockPanel
        {
            internal readonly TextBlock Caption;

            internal PhoneHeader(string caption,int number)
            {
                Height=CaptionHeight;
                HorizontalAlignment=HorizontalAlignment.Center;
                Children.Add(new TextBlock {
                    Text=number.ToString(CultureInfo.InvariantCulture), FontSize=18, FontWeight=FontWeights.Bold,
                    Foreground=Gray(255), Margin=new Thickness(6,0,0,0), FlowDirection=FlowDirection.LeftToRight,
                    LineHeight=CaptionHeight, LineStackingStrategy=LineStackingStrategy.BlockLineHeight
                });
                Caption=new TextBlock { Text=caption, FontSize=12, Padding=new Thickness(6,2,6,0),
                    Foreground=Gray(225), TextTrimming=TextTrimming.CharacterEllipsis };
                Children.Add(Caption);
            }
        }

        static DockPanel PhoneChart(string caption,int number)
        {
            var chart=new DockPanel { Background=Gray(38), UseLayoutRounding=false };
            var label=new PhoneHeader(caption,number);
            DockPanel.SetDock(label,Dock.Top);
            chart.Children.Add(label);

            // Fixed camera geometry in a 100-unit square. Solid fills avoid
            // strokes straddling the expected boundaries at 12 and 20.
            var frame=new SolidColorBrush(number==1 ? Color.FromRgb(255,16,96) : Color.FromRgb(0,245,208));
            frame.Freeze();
            var square=new Border { Width=100, Height=100, Background=frame,
                Child=new Border { Margin=new Thickness(12), Background=Gray(16),
                    Child=new Border { Margin=new Thickness(8), Background=Gray(128) } } };
            RenderOptions.SetEdgeMode(square,EdgeMode.Aliased);
            // A quiet band scales with the marker. The old four-pixel gap
            // could disappear entirely after camera blur and downsampling.
            var surround=new Border { Padding=new Thickness(6), Background=Gray(38), Child=square };
            chart.Children.Add(new Viewbox { Stretch=Stretch.Uniform, StretchDirection=StretchDirection.Both,
                HorizontalAlignment=HorizontalAlignment.Center, VerticalAlignment=VerticalAlignment.Center,
                FlowDirection=FlowDirection.LeftToRight, Child=surround });
            return chart;
        }

        internal void PhonePattern(bool active)
        {
            if (referenceChart==null || targetChart==null || active==(camera!=null)) return;
            if (active) EnterCamera();
            else { PinPhone(false); LeaveCamera(); }
        }

        // The WPF process is system-DPI-aware. Native work areas and window
        // rectangles must share one coordinate space on mixed-scale desktops.
        // Switch for native calls and creation of the camera HWNDs only.
        [DllImport("user32.dll")] static extern IntPtr SetThreadDpiAwarenessContext(IntPtr context);
        delegate bool MonitorCallback(IntPtr monitor,IntPtr dc,IntPtr rect,IntPtr data);
        [DllImport("user32.dll")]
        static extern bool EnumDisplayMonitors(IntPtr dc,IntPtr rect,MonitorCallback callback,IntPtr data);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)]
        static extern bool GetMonitorInfo(IntPtr monitor,ref MonitorInfo info);
        [DllImport("shcore.dll")] static extern int GetScaleFactorForMonitor(IntPtr monitor,out int percent);

        [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]
        struct MonitorInfo {
            internal int Size;
            internal WindowBounds Monitor,Work;
            internal int Flags;
            [MarshalAs(UnmanagedType.ByValTStr,SizeConst=32)] internal string Device;
        }

        struct DesktopPixels : IDisposable
        {
            readonly IntPtr previous;
            internal DesktopPixels(bool enable)
            {
                previous=IntPtr.Zero;
                if (enable) {
                    try { previous=SetThreadDpiAwarenessContext(new IntPtr(-3)); }
                    catch (EntryPointNotFoundException) { }
                }
            }
            internal bool Active { get { return previous!=IntPtr.Zero; } }
            public void Dispose() { if (Active) SetThreadDpiAwarenessContext(previous); }
        }

        // Resolve by the original GDI names. A newly opened chart's logical
        // center may be on the wrong physical monitor at a DPI boundary.
        static bool CameraArea(string device,out Rect work,ref double scale)
        {
            Rect area=Rect.Empty;
            double dpi=scale;
            bool ok=EnumDisplayMonitors(IntPtr.Zero,IntPtr.Zero,delegate(IntPtr monitor,IntPtr dc,IntPtr rect,IntPtr data) {
                var info=new MonitorInfo { Size=Marshal.SizeOf(typeof(MonitorInfo)) };
                if (!GetMonitorInfo(monitor,ref info)) return false;
                if (!String.Equals(info.Device,device,StringComparison.OrdinalIgnoreCase)) return true;
                var w=info.Work;
                if (w.Right<=w.Left || w.Bottom<=w.Top || !area.IsEmpty) return false;
                area=new Rect(w.Left,w.Top,w.Right-w.Left,w.Bottom-w.Top);
                int percent;
                if (GetScaleFactorForMonitor(monitor,out percent)==0 && percent>=100 && percent<=500)
                    dpi=percent/100.0;
                return true;
            },IntPtr.Zero);
            work=area;
            scale=dpi;
            return ok && !area.IsEmpty;
        }

        bool CameraWork()
        {
            Rect from,to;
            double a=referenceScale,b=targetScale;
            if (!CameraArea(placement.ReferenceScreen.DeviceName,out from,ref a) ||
                !CameraArea(placement.TargetScreen.DeviceName,out to,ref b) || Overlap(from,to)) return false;
            camera.ReferenceWork=from;
            camera.TargetWork=to;
            referenceScale=a;
            targetScale=b;
            return true;
        }

        // SetWindowPos alone cannot change the DPI awareness of an existing
        // HWND. A system-aware chart can still render a half-sized surface on
        // a 200% display even when its DWM rectangle is correct.
        Window CameraWindow(string title,Rect work,double scale,int number)
        {
            var frame=new ChartFrame(title,number);
            var box=PhoneBounds(work,Rect.Empty,scale);
            var window=ChartWindow(number.ToString(CultureInfo.InvariantCulture)+" · "+title,
                frame,box,VisualTreeHelper.GetDpi(owner).DpiScaleX);
            try {
                using (var pixels=new DesktopPixels(physical)) {
                    if (physical && !pixels.Active) throw new InvalidOperationException();
                    new WindowInteropHelper(window).EnsureHandle();
                }
                // WPF can retain system DIPs even on a per-monitor HWND.
                // Scale only the caption. The square stretches to the client.
                frame.ScaleCaption(scale/VisualTreeHelper.GetDpi(window).DpiScaleX);
                return window;
            } catch {
                window.Close();
                throw;
            }
        }

        void OpenCameraCharts()
        {
            if (physical && !PhoneBounds(camera.ReferenceWork,Rect.Empty,referenceScale).IsEmpty &&
                !PhoneBounds(camera.TargetWork,Rect.Empty,targetScale).IsEmpty) {
                Window first=null,second=null;
                try {
                    first=CameraWindow(referenceChart.Title,camera.ReferenceWork,referenceScale,1);
                    second=CameraWindow(targetChart.Title,camera.TargetWork,targetScale,2);
                } catch (InvalidOperationException) { }
                  catch (Win32Exception) { }
                if (second!=null) {
                    normalReference=referenceChart;
                    normalTarget=targetChart;
                    normalReference.Hide();
                    normalTarget.Hide();
                    referenceChart=first;
                    targetChart=second;
                    return;
                }
                if (first!=null) first.Close();
            }
            ((ChartFrame)referenceChart.Content).PhonePattern(true);
            ((ChartFrame)targetChart.Content).PhonePattern(true);
        }

        // Append only after successfully placing this window. Existing targets
        // and numbers stay intact if a monitor vanishes while pairing.
        internal bool AddPhoneChart(Panel panel,string name,int number)
        {
            if (camera==null || owner==null || pinned || number<3 || !owner.IsVisible ||
                !Independent(placement.ReferenceScreen,panel) || !Independent(placement.TargetScreen,panel))
                return false;
            foreach (var chart in extraCharts)
                if (chart.Number==number || !Independent(chart.Screen,panel)) return false;

            Window window=null;
            try {
                var work=WorkArea(Forms.Screen.AllScreens,panel);
                if (work.IsEmpty) return false;
                double scale=VisualTreeHelper.GetDpi(owner).DpiScaleX;
                if (physical) {
                    using (var pixels=new DesktopPixels(true)) {
                        if (!pixels.Active || !CameraArea(panel.DeviceName,out work,ref scale)) return false;
                    }
                }
                if (Overlap(work,camera.ReferenceWork) || Overlap(work,camera.TargetWork)) return false;
                foreach (var chart in extraCharts)
                    if (Overlap(work,chart.Work)) return false;
                var box=PhoneBounds(work,Actual(owner,physical),scale);
                if (box.IsEmpty) return false;
                window=CameraWindow(L.Text("Adjusted screen")+" · "+name,work,scale,number);
                window.Show();
                if (!Position(window,box,new WindowInteropHelper(owner).Handle,physical) ||
                    Actual(window,physical)!=box) return false;
                extraCharts.Add(new ExtraChart { Window=window, Screen=panel.Copy(), Number=number,
                    Work=work, Scale=scale });
                window=null;
                return true;
            } catch (InvalidOperationException) { return false; }
              catch (Win32Exception) { return false; }
              catch (COMException) { return false; }
            finally { if (window!=null) window.Close(); }
        }

        void CloseExtraCharts()
        {
            foreach (var chart in extraCharts) chart.Window.Close();
            extraCharts.Clear();
        }

        void EnterCamera()
        {
            wasMaximized=owner.WindowState==WindowState.Maximized;
            if (wasMaximized) owner.WindowState=WindowState.Normal;
            referenceScale=VisualTreeHelper.GetDpi(referenceChart).DpiScaleX;
            targetScale=VisualTreeHelper.GetDpi(targetChart).DpiScaleX;
            camera=new Placement { ReferenceWork=placement.ReferenceWork, TargetWork=placement.TargetWork };
            using (var pixels=new DesktopPixels(true)) physical=pixels.Active && CameraWork();
            savedEditor=Actual(owner,physical);
            var minimum=new Size(Math.Ceiling(owner.MinWidth*targetScale),Math.Ceiling(owner.MinHeight*targetScale));
            camera.Editor=CameraEditor(camera.ReferenceWork,camera.TargetWork,savedEditor.Size,minimum,targetScale);
            if (!camera.Editor.IsEmpty && !savedEditor.IsEmpty && owner.WindowState==WindowState.Normal)
                Position(owner,camera.Editor,IntPtr.Zero,physical);
            OpenCameraCharts();
            owner.LocationChanged+=RefreshCamera;
            owner.SizeChanged+=RefreshCamera;
            RefreshCamera(owner,EventArgs.Empty);
        }

        void LeaveCamera()
        {
            owner.LocationChanged-=RefreshCamera;
            owner.SizeChanged-=RefreshCamera;
            camera=null;
            CloseExtraCharts();
            if (owner.IsVisible && owner.WindowState==WindowState.Normal && !savedEditor.IsEmpty) {
                Position(owner,savedEditor,IntPtr.Zero,physical);
                if (wasMaximized) owner.WindowState=WindowState.Maximized;
            }
            physical=false;
            if (normalReference!=null) {
                referenceChart.Close();
                targetChart.Close();
                referenceChart=normalReference;
                targetChart=normalTarget;
                normalReference=normalTarget=null;
                if (owner.IsVisible && owner.WindowState!=WindowState.Minimized) {
                    referenceChart.Show();
                    targetChart.Show();
                }
            } else {
                ((ChartFrame)referenceChart.Content).PhonePattern(false);
                ((ChartFrame)targetChart.Content).PhonePattern(false);
            }
            var handle=new WindowInteropHelper(owner).Handle;
            Position(referenceChart,placement.Reference,handle);
            Position(targetChart,placement.Target,handle);
        }

        [DllImport("user32.dll")]
        static extern bool SetWindowPos(IntPtr handle,IntPtr after,int x,int y,int width,int height,uint flags);

        [StructLayout(LayoutKind.Sequential)]
        struct WindowBounds { internal int Left, Top, Right, Bottom; }

        [DllImport("user32.dll")]
        static extern bool GetWindowRect(IntPtr handle,out WindowBounds bounds);

        [DllImport("user32.dll")] static extern bool IsIconic(IntPtr handle);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr handle);
        [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr handle,int command);
        [DllImport("user32.dll",EntryPoint="GetWindowLongW")] static extern int GetWindowLong(IntPtr handle,int index);

        static Rect Actual(Window w,bool pixels=false)
        {
            var handle=new WindowInteropHelper(w).Handle;
            WindowBounds b;
            using (var scope=new DesktopPixels(pixels)) {
                if (!GetWindowRect(handle,out b) || b.Right<=b.Left || b.Bottom<=b.Top) return Rect.Empty;
            }
            return new Rect(b.Left,b.Top,(double)b.Right-b.Left,(double)b.Bottom-b.Top);
        }

        // The window manager can adjust a requested size when crossing DPI
        // boundaries. Never report success with both charts on one display.
        internal static bool Fits(Rect from,Rect to,Rect reference,Rect target,Rect editor)
        {
            return !reference.IsEmpty && !target.IsEmpty && !editor.IsEmpty &&
                from.Contains(reference) && to.Contains(target) && to.Contains(editor) &&
                !Overlap(target,editor) && !Overlap(reference,target);
        }

        static bool Position(Window window,Rect box,IntPtr after,bool pixels=false)
        {
            const uint NoActivate=0x10, NoOwnerZOrder=0x200, NoZOrder=0x4;
            var handle=new WindowInteropHelper(window).Handle;
            using (var scope=new DesktopPixels(pixels))
                return SetWindowPos(handle,after,(int)box.X,(int)box.Y,
                    (int)box.Width,(int)box.Height,NoActivate|NoOwnerZOrder|(after==IntPtr.Zero?NoZOrder:0u));
        }

        Window Chart(string role,string name,Rect box,double scale,bool reference)
        {
            return ChartWindow(role+" · "+name,new ChartFrame(role,name,reference),box,scale);
        }

        Window ChartWindow(string title,ChartFrame content,Rect box,double scale)
        {
            // Siblings of the modal editor can stay below it even when the
            // user drags it over a sample. Neither chart accepts activation.
            return new Window {
                Owner=owner.Owner, WindowStyle=WindowStyle.None, ResizeMode=ResizeMode.NoResize,
                ShowActivated=false, ShowInTaskbar=false, IsEnabled=false, Focusable=false,
                Left=box.Left/scale, Top=box.Top/scale, Width=box.Width/scale, Height=box.Height/scale,
                WindowStartupLocation=WindowStartupLocation.Manual, Title=title,
                FontFamily=owner.FontFamily, FlowDirection=owner.FlowDirection, Language=owner.Language,
                UseLayoutRounding=true, Background=Gray(38), Content=content
            };
        }

        internal bool Show(Window editor,Panel reference,Panel target,string referenceName,string targetName)
        {
            Dispose();
            if (!CanCompare(reference,target) || editor==null || !editor.IsVisible ||
                editor.WindowState!=WindowState.Normal) return false;
            try {
                var screens=Forms.Screen.AllScreens;
                double scale=VisualTreeHelper.GetDpi(editor).DpiScaleX;
                var from=WorkArea(screens,reference);
                var to=WorkArea(screens,target);
                var layout=Arrange(from,to,scale,
                    new Size(editor.ActualWidth,editor.ActualHeight),new Size(editor.MinWidth,editor.MinHeight));
                if (layout==null || !Position(editor,layout.Editor,IntPtr.Zero)) return false;
                owner=editor;
                referenceChart=Chart(L.Text("Reference screen"),referenceName,layout.Reference,scale,true);
                targetChart=Chart(L.Text("Adjusted screen"),targetName,layout.Target,scale,false);
                referenceChart.Show();
                targetChart.Show();
                var handle=new WindowInteropHelper(editor).Handle;
                if (Position(referenceChart,layout.Reference,handle) && Position(targetChart,layout.Target,handle) &&
                    Fits(from,to,Actual(referenceChart),Actual(targetChart),Actual(editor))) {
                    placement=layout;
                    placement.ReferenceScreen=reference.Copy();
                    placement.TargetScreen=target.Copy();
                    owner.Closed+=Closed;
                    owner.StateChanged+=StateChanged;
                    owner.IsVisibleChanged+=VisibilityChanged;
                    return true;
                }
            } catch (InvalidOperationException) { }
              catch (Win32Exception) { }
            Dispose();
            return false;
        }

        // A normal minimize leaves a WPF dialog visible. Win+D can instead
        // minimize its parent, which sends SW_PARENTCLOSING and makes WPF
        // mark the dialog Hidden. An explicit Hide is never a minimize.
        internal static bool MinimizedForPhone(bool active,Visibility visibility,WindowState state,
            bool parentNotice,bool parentMinimized)
        {
            return active && (visibility==Visibility.Visible ? state==WindowState.Minimized :
                visibility==Visibility.Hidden && parentNotice && parentMinimized);
        }

        Window MinimizedParent()
        {
            for (Window w=owner.Owner; w!=null; w=w.Owner) {
                if (w.Visibility!=Visibility.Visible) continue;
                if (w.WindowState==WindowState.Minimized || IsIconic(new WindowInteropHelper(w).Handle)) return w;
            }
            return null;
        }

        internal bool PhoneMinimized
        {
            get {
                return pinned && owner!=null && MinimizedForPhone(true,owner.Visibility,owner.WindowState,
                    hiddenByParent,hiddenByParent && MinimizedParent()!=null);
            }
        }

        IntPtr EditorMessage(IntPtr handle,int message,IntPtr wParam,IntPtr reason,ref bool handled)
        {
            const int Show=0x18, ParentClosing=1;
            if (message==Show)
                hiddenByParent=wParam==IntPtr.Zero && reason==new IntPtr(ParentClosing);
            return IntPtr.Zero;
        }

        static IntPtr ChartMessage(IntPtr handle,int message,IntPtr wParam,IntPtr lParam,ref bool handled)
        {
            const int MouseActivate=0x21, DoNotActivate=3;
            if (message!=MouseActivate) return IntPtr.Zero;
            handled=true;
            return new IntPtr(DoNotActivate);
        }

        void OpenEditor(object sender,MouseButtonEventArgs e)
        {
            if (!pinned || owner==null) return;
            e.Handled=true;
            // Only this explicit user click can restore the editor. Let
            // Windows unhide owned dialogs. Never call Show on the editor.
            if (PhoneMinimized) {
                var parent=MinimizedParent();
                if (parent!=null) parent.WindowState=WindowState.Normal;
            }
            if (!pinned || owner==null || !owner.IsVisible || owner.Visibility!=Visibility.Visible) return;
            if (owner.WindowState==WindowState.Minimized) owner.WindowState=WindowState.Normal;
            owner.Activate();
        }

        void PinChart(Window chart,bool active)
        {
            var source=PresentationSource.FromVisual(chart) as HwndSource;
            if (source==null || source.IsDisposed) return;
            if (active) {
                // A popup owned by the main window would be hidden along
                // with it. Keep an independent lifetime only for this session.
                chart.Owner=null;
                source.AddHook(ChartMessage);
                chart.MouseLeftButtonUp+=OpenEditor;
            } else {
                chart.MouseLeftButtonUp-=OpenEditor;
                source.RemoveHook(ChartMessage);
                chart.Topmost=false;
                chart.Owner=owner.Owner;
            }
            chart.IsEnabled=active;
            ((ChartFrame)chart.Content).Pin(active);
        }

        bool EditorCoversChart(Rect editor)
        {
            if (editor.IsEmpty) return false;
            if (NeedsRoom(camera,editor,referenceScale,targetScale)) return true;
            foreach (var chart in extraCharts)
                if (PhoneBounds(chart.Work,editor,chart.Scale).IsEmpty) return true;
            return false;
        }

        // Only the QR session pins the charts. The camera tab already owns
        // their expanded layout. The timer also covers native hiding
        // and minimize events that do not change WPF WindowState.
        internal void PinPhone(bool active)
        {
            if (pinned==active || owner==null || camera==null) return;
            var source=PresentationSource.FromVisual(owner) as HwndSource;
            if (active) {
                if (!owner.IsVisible || source==null || source.IsDisposed ||
                    !((ChartFrame)referenceChart.Content).IsPhone || !((ChartFrame)targetChart.Content).IsPhone) return;
                // The editor may have been maximized or enlarged since the
                // original comparison. Make room once on Create QR, never
                // fight a subsequent move or force a minimized dialog open.
                if (!camera.Editor.IsEmpty && owner.WindowState!=WindowState.Minimized &&
                    EditorCoversChart(Actual(owner,physical))) {
                    if (owner.WindowState==WindowState.Maximized) owner.WindowState=WindowState.Normal;
                    Position(owner,camera.Editor,IntPtr.Zero,physical);
                }
                pinned=true;
                source.AddHook(EditorMessage);
                watch=new DispatcherTimer(DispatcherPriority.Background,owner.Dispatcher) {
                    Interval=TimeSpan.FromMilliseconds(400) };
                watch.Tick+=RefreshCamera;
                watch.Start();
            } else StopPin();
            PinChart(referenceChart,active);
            PinChart(targetChart,active);
            foreach (var chart in extraCharts) PinChart(chart.Window,active);
            StateChanged(owner,EventArgs.Empty);
        }

        void StopPin()
        {
            pinned=hiddenByParent=false;
            if (watch!=null) {
                watch.Stop();
                watch.Tick-=RefreshCamera;
                watch=null;
            }
            var source=PresentationSource.FromVisual(owner) as HwndSource;
            if (source!=null && !source.IsDisposed) source.RemoveHook(EditorMessage);
        }

        internal static bool AboveWindows(Rect chart,Rect editor,bool minimized)
        {
            return minimized || (!editor.IsEmpty && !Overlap(chart,editor));
        }

        void RefreshCamera(object sender,EventArgs args)
        {
            if (camera==null || owner==null || owner.Dispatcher.HasShutdownStarted) return;
            bool minimized=PhoneMinimized;
            if (!minimized && (!owner.IsVisible || owner.WindowState==WindowState.Minimized)) return;
            var editor=minimized ? Rect.Empty : Actual(owner,physical);
            PlacePhone(referenceChart,camera.ReferenceWork,referenceScale,editor,minimized);
            PlacePhone(targetChart,camera.TargetWork,targetScale,editor,minimized);
            foreach (var chart in extraCharts) PlacePhone(chart.Window,chart.Work,chart.Scale,editor,minimized);
        }

        void PlacePhone(Window chart,Rect work,double scale,Rect editor,bool minimized)
        {
            // A full-screen editor or a transient failure to read its bounds
            // must never leave a topmost window blocking the session controls.
            var box=PhoneBounds(work,editor,scale);
            if (box.IsEmpty) box=PhoneBounds(work,Rect.Empty,scale);
            if (!box.IsEmpty) EnsureChart(chart,box,pinned && AboveWindows(box,editor,minimized));
        }

        void EnsureChart(Window chart,Rect box,bool top)
        {
            const int ExtendedStyle=-20, TopmostStyle=8;
            var handle=new WindowInteropHelper(chart).Handle;
            if (handle==IntPtr.Zero) return;
            bool hidden=IsIconic(handle) || !IsWindowVisible(handle);
            bool nativeTop=(GetWindowLong(handle,ExtendedStyle)&TopmostStyle)!=0;
            bool change=hidden || nativeTop!=top || chart.Topmost!=top || Actual(chart,physical)!=box;
            if (!change) return;
            if (!chart.IsVisible) chart.Show();
            if (hidden) ShowWindow(handle,4); // SW_SHOWNOACTIVATE
            chart.Topmost=top;
            Position(chart,box,top ? new IntPtr(-1) : new WindowInteropHelper(owner).Handle,physical);
        }

        void StateChanged(object sender,EventArgs args)
        {
            if (pinned) { RefreshCamera(sender,args); return; }
            if (!owner.IsVisible || owner.WindowState==WindowState.Minimized) {
                referenceChart.Hide();
                targetChart.Hide();
                foreach (var chart in extraCharts) chart.Window.Hide();
            } else {
                if (!referenceChart.IsVisible) referenceChart.Show();
                if (!targetChart.IsVisible) targetChart.Show();
                foreach (var chart in extraCharts)
                    if (!chart.Window.IsVisible) chart.Window.Show();
                RefreshCamera(sender,args);
            }
        }

        void VisibilityChanged(object sender,DependencyPropertyChangedEventArgs args)
        {
            if (!(bool)args.NewValue) {
                if (!pinned) { Dispose(); return; }
                // WPF can raise IsVisibleChanged before our WM_SHOWWINDOW
                // hook sees the reason. Resolve it after this native message.
                owner.Dispatcher.BeginInvoke(new Action(delegate {
                    if (owner==sender && !owner.IsVisible && !PhoneMinimized) Dispose();
                }));
            } else if (owner!=null) StateChanged(sender,EventArgs.Empty);
        }

        void Closed(object sender,EventArgs args) { Dispose(); }

        public void Dispose()
        {
            if (owner==null) return;
            if (pinned) StopPin();
            owner.LocationChanged-=RefreshCamera;
            owner.SizeChanged-=RefreshCamera;
            camera=null;
            physical=false;
            owner.Closed-=Closed;
            owner.StateChanged-=StateChanged;
            owner.IsVisibleChanged-=VisibilityChanged;
            owner=null;
            placement=null;
            CloseExtraCharts();
            if (referenceChart!=null) referenceChart.Close();
            if (targetChart!=null) targetChart.Close();
            if (normalReference!=null) normalReference.Close();
            if (normalTarget!=null) normalTarget.Close();
            normalReference=normalTarget=null;
            referenceChart=targetChart=null;
        }
    }
}
