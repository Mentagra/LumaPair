using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace LumaPair
{
    internal static partial class Tests
    {
        // Use synthetic desktop coordinates and measure the WPF contents off
        // screen. These checks must never show windows or read a real monitor.
        internal static void RgbChartTests()
        {
            var a=new Panel { Id=new string('A',64), DeviceName=@"\\.\DISPLAY1", BuiltIn=true,
                Width=1920, Height=1080 };
            var b=new Panel { Id=new string('B',64), DeviceName=@"\\.\DISPLAY2",
                Left=-2560, Top=-380, Width=2560, Height=1440 };
            Expect(RgbCharts.CanCompare(a,b),"compare adjacent screens with a negative desktop origin");
            Expect(!RgbCharts.CanCompare(b,a) && !RgbCharts.CanCompare(a,null) &&
                !RgbCharts.CanCompare(null,b),"reject an internal adjustment target or missing screens");
            var invalid=b.Copy();
            invalid.DeviceName=a.DeviceName.ToLowerInvariant();
            Expect(!RgbCharts.CanCompare(a,invalid),"reject a cloned GDI source");
            invalid=b.Copy();
            invalid.Id=a.Id.ToLowerInvariant();
            Expect(!RgbCharts.CanCompare(a,invalid),"reject a duplicate screen identity");
            invalid=b.Copy();
            invalid.Left++;
            Expect(!RgbCharts.CanCompare(a,invalid),"one pixel overlap is ambiguous");
            invalid=b.Copy();
            invalid.Height=0;
            Expect(!RgbCharts.CanCompare(a,invalid),"reject missing geometry");
            invalid=b.Copy();
            invalid.Left=Int32.MaxValue;
            Expect(!RgbCharts.CanCompare(a,invalid),"reject overflowing screen geometry");
            invalid=b.Copy();
            invalid.DeviceName=" ";
            Expect(!RgbCharts.CanCompare(a,invalid),"reject a missing GDI name");

            var from=new Rect(0,32,1920,1008);
            var preferred=new Size(454,680);
            var minimum=new Size(328,280);
            foreach (var work in new[] {new Rect(-2520,-380,2520,1400), new Rect(1920,0,1920,1040),
                new Rect(0,-1920,1080,1880),new Rect(0,1080,1080,1880)}) {
                foreach (double scale in new[]{1.0,1.25,1.5,1.75,2.0}) {
                    var p=RgbCharts.Arrange(from,work,scale,preferred,minimum);
                    Expect(p!=null && RgbCharts.Fits(from,work,p.Reference,p.Target,p.Editor),
                        "charts and controls respect every taskbar edge");
                    Expect(!p.Editor.IntersectsWith(p.Target) && p.Reference.Size==p.Target.Size &&
                        p.Editor.Width>=minimum.Width*scale && p.Editor.Height>=minimum.Height*scale,
                        "same sample size with room for a usable editor");
                    if (work.X<0) Expect(p.Target.Left>p.Editor.Right,"left-hand display");
                    else if (work.X>0) Expect(p.Target.Right<p.Editor.Left,"right-hand display");
                    else if (work.Y<0) Expect(p.Target.Top>p.Editor.Bottom,"upper portrait display");
                    else Expect(p.Target.Bottom<p.Editor.Top,"lower portrait display");
                }
            }
            Expect(RgbCharts.Arrange(from,Rect.Empty,1,preferred,minimum)==null &&
                RgbCharts.Arrange(from,from,1,preferred,minimum)==null &&
                RgbCharts.Arrange(from,new Rect(-400,0,400,310),1,preferred,minimum)==null,
                "never cover controls or fall back to a mirrored desktop");
            var narrow=new Rect(1920,0,640,480);
            var small=RgbCharts.Arrange(from,narrow,1,preferred,minimum);
            Expect(small!=null && small.Editor.Width<preferred.Width && small.Editor.Height<preferred.Height,
                "compact layout can shrink the scrollable editor");
            Expect(!RgbCharts.Fits(from,narrow,Rect.Empty,small.Target,small.Editor) &&
                !RgbCharts.Fits(from,narrow,small.Reference,small.Reference,small.Editor) &&
                !RgbCharts.Fits(from,narrow,small.Reference,small.Editor,small.Editor) &&
                !RgbCharts.Fits(from,narrow,small.Reference,small.Target,new Rect(2540,20,320,330)),
                "missing window, substituted monitor, overlap or clipping cannot pass placement checks");
            var current=Theme.Current;
            try {
                foreach (var palette in new[]{Theme.Palette.Light,Theme.Palette.Dark}) {
                    Theme.Select(palette);
                    foreach (var direction in new[]{FlowDirection.LeftToRight,FlowDirection.RightToLeft}) {
                        var content=RgbCharts.Pattern("Role",new string('W',100));
                        content.FlowDirection=direction;
                        content.Measure(new Size(200,152));
                        content.Arrange(new Rect(0,0,200,152));
                        var patches=Controls<Border>(content).ToArray();
                        Expect(patches.Length==4 && patches.All(p=>p.ActualWidth>0 && p.ActualHeight>0),
                            "all four samples remain visible with a long screen name");
                        byte[] levels={255,192,128,64};
                        for (int i=0;i<levels.Length;++i) {
                            byte n=levels[i];
                            var brush=(SolidColorBrush)patches[i].Background;
                            Expect(brush.IsFrozen && brush.Color==Color.FromRgb(n,n,n),
                                "opaque neutral RGB samples bypass theme tint");
                        }
                        PhoneChartPixels(true,direction,320,224);
                        PhoneChartPixels(false,direction,208,264);
                    }
                }
            } finally { Theme.Select(current); }
            PhonePinTests();
            using (var charts=new RgbCharts()) {
                Expect(!charts.Show(null,a,b,"",""),"abort comparison without a visible editor");
                charts.Dispose();
                charts.PhonePattern(true);
                charts.PinPhone(true);
                Expect(!charts.PhoneMinimized,"a disposed chart cannot pin or restore a dialog");
                charts.PinPhone(false);
                charts.PhonePattern(false);
            }
        }

        static void PhonePinTests()
        {
            foreach (bool pinned in new[]{false,true}) {
                foreach (bool notice in new[]{false,true})
                    foreach (bool parent in new[]{false,true}) {
                        Expect(RgbCharts.MinimizedForPhone(pinned,Visibility.Visible,WindowState.Minimized,
                            notice,parent)==pinned,"only active sessions retain targets on editor minimize");
                        Expect(!RgbCharts.MinimizedForPhone(pinned,Visibility.Visible,WindowState.Normal,notice,parent),
                            "ordinary visible editor stays in its current state");
                        Expect(RgbCharts.MinimizedForPhone(pinned,Visibility.Hidden,WindowState.Normal,notice,parent)==
                            (pinned && notice && parent),"require both native parent notice and a minimized ancestor");
                        Expect(!RgbCharts.MinimizedForPhone(pinned,Visibility.Collapsed,WindowState.Minimized,
                            notice,parent),"never treat explicit collapse as shell minimization");
                    }
            }
            Expect(!RgbCharts.MinimizedForPhone(true,Visibility.Hidden,WindowState.Minimized,false,true),
                "explicit Hide ends the pin even if both windows were minimized");
            var target=new Rect(-600,0,500,320);
            var editor=new Rect(-100,0,420,640);
            Expect(RgbCharts.AboveWindows(target,editor,false),"adjacent chart stays above ordinary windows");
            editor.X-=1;
            Expect(!RgbCharts.AboveWindows(target,editor,false) &&
                !RgbCharts.AboveWindows(target,Rect.Empty,false),"protect editor controls at one-pixel overlap or missing bounds");
            Expect(RgbCharts.AboveWindows(target,editor,true) && RgbCharts.AboveWindows(target,Rect.Empty,true),
                "a minimized editor cannot cover the targets");
        }

        static int[] ChartRaster(FrameworkElement chart,int width,int height)
        {
            chart.Measure(new Size(width,height));
            chart.Arrange(new Rect(0,0,width,height));
            chart.UpdateLayout();
            var image=new RenderTargetBitmap(width,height,96,96,PixelFormats.Pbgra32);
            image.Render(chart);
            var pixels=new int[width*height];
            image.CopyPixels(pixels,width*4,0);
            return pixels;
        }

        static void PhoneChartPixels(bool reference,FlowDirection direction,int width,int height)
        {
            var chart=new RgbCharts.ChartFrame("Role",new string('W',100),reference) { FlowDirection=direction };
            var normal=chart.Child;
            var before=ChartRaster(chart,width,height);
            chart.PhonePattern(true);
            var phone=chart.Child;
            chart.PhonePattern(true);
            Expect(chart.Child==phone && phone!=normal,"phone mode is idempotent");
            var label=Controls<TextBlock>(phone).Single();
            string caption=label.Text;
            chart.Pin(true);
            chart.Pin(true);
            Expect(label.Text.StartsWith(L.Text("Open LumaPair"),StringComparison.Ordinal) &&
                label.Text.EndsWith(caption,StringComparison.Ordinal) && chart.Cursor!=null,
                "the active session advertises a click to return in the localized caption");
            var pixels=ChartRaster(chart,width,height);

            // Both aspect ratios leave a 200 px square below the 20 px
            // caption, with a 24 px colored rim and a 120 px gray center.
            int left=(width-200)/2,top=20+(height-24-200)/2;
            int frame=reference ? 0xff1060 : 0x00f5d0;
            bool accurate=true;
            for (int y=20;y<height;++y)
                for (int x=0;x<width;++x) {
                    int distance=Math.Min(Math.Min(x-left,left+199-x),Math.Min(y-top,top+199-y));
                    int rgb=distance<0 ? 0x262626 : distance<24 ? frame : distance<40 ? 0x101010 : 0x808080;
                    if (pixels[y*width+x]!=(unchecked((int)0xff000000)|rgb)) accurate=false;
                }
            Expect(accurate,reference ? "pixel-exact magenta reference chart" : "pixel-exact turquoise target chart");
            chart.Pin(false);
            chart.Pin(false);
            Expect(chart.IsPhone && chart.Child==phone && chart.Cursor==null && label.Text==caption,
                "ending a session releases the action but leaves the camera tab intact");
            chart.Pin(true);
            chart.PhonePattern(false);
            chart.PhonePattern(false);
            Expect(!chart.IsPhone && chart.Cursor==null && chart.Child==normal &&
                before.SequenceEqual(ChartRaster(chart,width,height)) &&
                Controls<Border>(normal).Count()==4,"leaving phone mode restores the original four-patch raster");
        }
    }
}
