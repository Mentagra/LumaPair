using System;
using System.ComponentModel;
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
    // The two SDR charts contain identical samples. Only the phone target
    // frame identifies the display. No sampling or monitor commands here.
    internal sealed class RgbCharts : IDisposable
    {
        Window owner, referenceChart, targetChart;
        Placement placement;
        DispatcherTimer watch;
        bool pinned, hiddenByParent;

        internal static bool CanCompare(Panel reference, Panel target)
        {
            return Valid(reference) && Valid(target) && !target.BuiltIn &&
                !String.Equals(reference.Id,target.Id,StringComparison.OrdinalIgnoreCase) &&
                !String.Equals(reference.DeviceName,target.DeviceName,StringComparison.OrdinalIgnoreCase) &&
                !Overlap(Bounds(reference),Bounds(target));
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
            var layout=new Placement {
                Reference=Centered(from,cw,ch), Target=Centered(to,cw,ch), Editor=Centered(to,w,h)
            };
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
            readonly bool reference;

            internal ChartFrame(string role,string name,bool reference)
            {
                this.reference=reference;
                caption=role+" · "+name;
                Child=normal=Pattern(role,name);
            }

            internal void PhonePattern(bool active)
            {
                if (active==IsPhone) return;
                Pin(false);
                Child=active ? PhoneChart(caption,reference) : normal;
            }

            internal bool IsPhone { get { return Child!=normal; } }

            internal void Pin(bool active)
            {
                if (!IsPhone) return;
                var label=(TextBlock)((DockPanel)Child).Children[0];
                label.Text=active ? L.Text("Open LumaPair")+"  ·  "+caption : caption;
                label.TextDecorations=active ? TextDecorations.Underline : null;
                Cursor=active ? Cursors.Hand : null;
            }
        }

        static DockPanel PhoneChart(string caption,bool reference)
        {
            var chart=new DockPanel { Background=Gray(38), UseLayoutRounding=false };
            var label=new TextBlock { Text=caption, FontSize=12, Height=20, Padding=new Thickness(6,2,6,0),
                Foreground=Gray(225), TextAlignment=TextAlignment.Center, TextTrimming=TextTrimming.CharacterEllipsis };
            DockPanel.SetDock(label,Dock.Top);
            chart.Children.Add(label);

            // Fixed camera geometry in a 100-unit square. Solid fills avoid
            // strokes straddling the expected boundaries at 12 and 20.
            var frame=new SolidColorBrush(reference ? Color.FromRgb(255,16,96) : Color.FromRgb(0,245,208));
            frame.Freeze();
            var square=new Border { Width=100, Height=100, Background=frame,
                Child=new Border { Margin=new Thickness(12), Background=Gray(16),
                    Child=new Border { Margin=new Thickness(8), Background=Gray(128) } } };
            RenderOptions.SetEdgeMode(square,EdgeMode.Aliased);
            chart.Children.Add(new Viewbox { Stretch=Stretch.Uniform, StretchDirection=StretchDirection.Both,
                HorizontalAlignment=HorizontalAlignment.Center, VerticalAlignment=VerticalAlignment.Center,
                FlowDirection=FlowDirection.LeftToRight, Margin=new Thickness(4,0,4,4), Child=square });
            return chart;
        }

        internal void PhonePattern(bool active)
        {
            if (!active) PinPhone(false);
            if (referenceChart==null || targetChart==null) return;
            ((ChartFrame)referenceChart.Content).PhonePattern(active);
            ((ChartFrame)targetChart.Content).PhonePattern(active);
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

        static Rect Actual(Window w)
        {
            WindowBounds b;
            if (!GetWindowRect(new WindowInteropHelper(w).Handle,out b) ||
                b.Right<=b.Left || b.Bottom<=b.Top) return Rect.Empty;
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

        static bool Position(Window window,Rect box,IntPtr after)
        {
            const uint NoActivate=0x10, NoOwnerZOrder=0x200, NoZOrder=0x4;
            return SetWindowPos(new WindowInteropHelper(window).Handle,after,(int)box.X,(int)box.Y,
                (int)box.Width,(int)box.Height,NoActivate|NoOwnerZOrder|(after==IntPtr.Zero?NoZOrder:0u));
        }

        Window Chart(string role,string name,Rect box,double scale,bool reference)
        {
            // Siblings of the modal editor can stay below it even when the
            // user drags it over a sample. Neither chart accepts activation.
            return new Window {
                Owner=owner.Owner, WindowStyle=WindowStyle.None, ResizeMode=ResizeMode.NoResize,
                ShowActivated=false, ShowInTaskbar=false, IsEnabled=false, Focusable=false,
                Left=box.Left/scale, Top=box.Top/scale, Width=box.Width/scale, Height=box.Height/scale,
                WindowStartupLocation=WindowStartupLocation.Manual, Title=role+" · "+name,
                FontFamily=owner.FontFamily, FlowDirection=owner.FlowDirection, Language=owner.Language,
                UseLayoutRounding=true, Background=Gray(38), Content=new ChartFrame(role,name,reference)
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

        // Only the QR session pins the charts. Selecting the camera tab
        // merely changes the pattern. The timer also covers native hiding
        // and minimize events that do not change WPF WindowState.
        internal void PinPhone(bool active)
        {
            if (pinned==active || owner==null || placement==null) return;
            var source=PresentationSource.FromVisual(owner) as HwndSource;
            if (active) {
                if (!owner.IsVisible || source==null || source.IsDisposed ||
                    !((ChartFrame)referenceChart.Content).IsPhone || !((ChartFrame)targetChart.Content).IsPhone) return;
                pinned=true;
                source.AddHook(EditorMessage);
                owner.LocationChanged+=RefreshPinned;
                owner.SizeChanged+=RefreshPinned;
                watch=new DispatcherTimer(DispatcherPriority.Background,owner.Dispatcher) {
                    Interval=TimeSpan.FromMilliseconds(400) };
                watch.Tick+=RefreshPinned;
                watch.Start();
            } else StopPin();
            PinChart(referenceChart,active);
            PinChart(targetChart,active);
            StateChanged(owner,EventArgs.Empty);
        }

        void StopPin()
        {
            pinned=hiddenByParent=false;
            if (watch!=null) {
                watch.Stop();
                watch.Tick-=RefreshPinned;
                watch=null;
            }
            owner.LocationChanged-=RefreshPinned;
            owner.SizeChanged-=RefreshPinned;
            var source=PresentationSource.FromVisual(owner) as HwndSource;
            if (source!=null && !source.IsDisposed) source.RemoveHook(EditorMessage);
        }

        internal static bool AboveWindows(Rect chart,Rect editor,bool minimized)
        {
            return minimized || (!editor.IsEmpty && !Overlap(chart,editor));
        }

        void RefreshPinned(object sender,EventArgs args)
        {
            if (!pinned || owner==null || owner.Dispatcher.HasShutdownStarted) return;
            bool minimized=PhoneMinimized;
            if (!owner.IsVisible && !minimized) { Dispose(); return; }
            var editor=minimized ? Rect.Empty : Actual(owner);
            EnsureChart(referenceChart,placement.Reference,AboveWindows(placement.Reference,editor,minimized));
            EnsureChart(targetChart,placement.Target,AboveWindows(placement.Target,editor,minimized));
        }

        void EnsureChart(Window chart,Rect box,bool top)
        {
            const int ExtendedStyle=-20, TopmostStyle=8;
            var handle=new WindowInteropHelper(chart).Handle;
            if (handle==IntPtr.Zero) return;
            bool hidden=IsIconic(handle) || !IsWindowVisible(handle);
            bool nativeTop=(GetWindowLong(handle,ExtendedStyle)&TopmostStyle)!=0;
            bool change=hidden || nativeTop!=top || chart.Topmost!=top || Actual(chart)!=box;
            if (!change) return;
            if (!chart.IsVisible) chart.Show();
            if (hidden) ShowWindow(handle,4); // SW_SHOWNOACTIVATE
            chart.Topmost=top;
            Position(chart,box,top ? new IntPtr(-1) : new WindowInteropHelper(owner).Handle);
        }

        void StateChanged(object sender,EventArgs args)
        {
            if (pinned) { RefreshPinned(sender,args); return; }
            if (!owner.IsVisible || owner.WindowState==WindowState.Minimized) {
                referenceChart.Hide();
                targetChart.Hide();
            } else {
                if (!referenceChart.IsVisible) referenceChart.Show();
                if (!targetChart.IsVisible) targetChart.Show();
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
            owner.Closed-=Closed;
            owner.StateChanged-=StateChanged;
            owner.IsVisibleChanged-=VisibilityChanged;
            owner=null;
            placement=null;
            if (referenceChart!=null) referenceChart.Close();
            if (targetChart!=null) targetChart.Close();
            referenceChart=targetChart=null;
        }
    }
}
