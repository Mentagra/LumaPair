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
                    PhonePlacementTests(p,from,work,scale);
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
            PhonePlacementTests(small,from,narrow,1);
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
                        PhoneChartPixels(true,direction,344,244);
                        PhoneChartPixels(false,direction,224,292);
                    }
                }
            } finally { Theme.Select(current); }
            CameraLayoutTests();
            CameraSurfaceTests();
            ExtraCameraTests(a,b);
            PhonePinTests();
            using (var charts=new RgbCharts()) {
                Expect(!charts.Show(null,a,b,"",""),"abort comparison without a visible editor");
                charts.Dispose();
                charts.PhonePattern(true);
                Expect(!charts.AddPhoneChart(b,"Desk",3),"an inactive camera cannot open extra windows");
                charts.PinPhone(true);
                Expect(!charts.PhoneMinimized,"a disposed chart cannot pin or restore a dialog");
                charts.PinPhone(false);
                charts.PhonePattern(false);
            }
        }

        static void CameraSurfaceTests()
        {
            var work=new Rect(2560,0,3200,1904);
            var box=RgbCharts.PhoneBounds(work,Rect.Empty,2);
            Expect(box==new Rect(3252,24,1816,1856),"physical placement on a 200% secondary panel");
            var chart=new RgbCharts.ChartFrame("Laptop",1);
            chart.ScaleCaption(2);
            chart.Pin(true);
            var pixels=ChartRaster(chart,(int)box.Width,(int)box.Height);
            var row=pixels.Skip(948*1816).Take(1816).ToArray();
            int pink=unchecked((int)0xffff1060);
            int left=Array.IndexOf(row,pink),right=Array.LastIndexOf(row,pink);
            Expect(left==97 && right==1718 && row[908]==unchecked((int)0xff808080),
                "magenta frame spans 1622 physical pixels and is centered");
            Expect(pixels[136*1816+908]!=pink && pixels[137*1816+908]==pink &&
                pixels[1758*1816+908]==pink && pixels[1759*1816+908]!=pink,
                "only the caption scales above the square on a mixed DPI desktop");
        }

        static void ExtraCameraTests(Panel a,Panel b)
        {
            var third=new Panel { Id=new string('C',64), DeviceName=@"\\.\DISPLAY3",
                Left=1920, Top=-80, Width=2560, Height=1440 };
            Expect(RgbCharts.Independent(a,third) && RgbCharts.Independent(b,third),
                "the third display can lie on the other side of the reference");
            var duplicate=third.Copy();
            duplicate.Id=b.Id;
            Expect(!RgbCharts.Independent(b,duplicate),"duplicate hardware identity cannot get another number");
            duplicate=third.Copy();
            duplicate.DeviceName=a.DeviceName;
            Expect(!RgbCharts.Independent(a,duplicate),"independent screens must have different GDI names");
            duplicate=third.Copy();
            duplicate.Left--;
            Expect(!RgbCharts.Independent(a,duplicate),"one-pixel overlap prevents a third target");

            int[] second=ChartRaster(new RgbCharts.ChartFrame("Desk",2),224,244);
            foreach (int n in new[]{3,10}) {
                var extra=new RgbCharts.ChartFrame(new string('W',100),n);
                extra.Pin(true);
                var raster=ChartRaster(extra,224,244);
                var labels=Controls<TextBlock>(extra).ToArray();
                Expect(labels.Length==2 && labels[0].Text==n.ToString(System.Globalization.CultureInfo.InvariantCulture) &&
                    labels[0].ActualWidth>0 && labels[0].FontSize>labels[1].FontSize &&
                    labels[1].Text.StartsWith(L.Text("Open LumaPair"),StringComparison.Ordinal),
                    "a long pinned caption retains a prominent screen number");
                extra.Pin(false);
                Expect(labels[0].Text==n.ToString(System.Globalization.CultureInfo.InvariantCulture) &&
                    second.Skip(20*224).SequenceEqual(raster.Skip(20*224)),
                    "additional numbers never alter the turquoise target or its neutral patch");
            }
        }

        static void CameraLayoutTests()
        {
            // Physical pixels, not the 1600x950 logical size of a 200% panel.
            var laptop=new Rect(0,0,3200,1900);
            var desk=new Rect(-2560,-210,2560,1400);
            var preferred=new Size(462,708);
            var minimum=new Size(328,305);
            var normal=RgbCharts.Arrange(laptop,desk,1,preferred,minimum);
            var dock=RgbCharts.CameraEditor(laptop,desk,preferred,minimum,1);
            var reference=RgbCharts.PhoneBounds(laptop,dock,2);
            var adjusted=RgbCharts.PhoneBounds(desk,dock,1);
            Expect(reference.Width==1812 && reference.Left+reference.Width/2==1600 &&
                reference.Top==24 && reference.Bottom==1876,"200% laptop occupies full work height at the physical center");
            Expect(adjusted.Width==1356 && adjusted.Top==desk.Top+12 && adjusted.Bottom==desk.Bottom-12 &&
                dock.Left==desk.Left+12 && dock.Size==preferred && !adjusted.IntersectsWith(dock),
                "left-hand monitor uses full height before QR with editor on outer edge");
            Expect(normal.Reference.Size==new Size(620,490) && normal.Target.Size==normal.Reference.Size &&
                adjusted.Width>normal.Target.Width && reference.Width>normal.Reference.Width,
                "camera sizing leaves the equal-sized visual comparison intact");
            var right=new Rect(3200,240,2560,1400);
            dock=RgbCharts.CameraEditor(laptop,right,preferred,minimum,1);
            Expect(dock.Right==right.Right-12 && RgbCharts.PhoneBounds(right,dock,1).Width==adjusted.Width,
                "right-hand monitor mirrors the editor without changing marker size");
            foreach (var target in new[] { new Rect(0,-1920,1080,1880),new Rect(0,2000,1080,1880),
                new Rect(-640,-321,640,480),new Rect(-1280,56,1280,688),new Rect(-900,-960,900,1600) }) {
                var editor=RgbCharts.CameraEditor(laptop,target,preferred,minimum,1);
                var chart=RgbCharts.PhoneBounds(target,editor,1);
                double maximum=Math.Min(Math.Min(target.Width-24,target.Height-44),
                    Math.Max(target.Width-36-minimum.Width,target.Height-56-minimum.Height));
                Expect(!editor.IsEmpty && target.Contains(editor) && editor.Width>=minimum.Width &&
                    editor.Height>=minimum.Height && target.Contains(chart) && chart.Width==maximum &&
                    !chart.IntersectsWith(editor),"maximize camera square without covering controls on compact and portrait displays");
            }
            Expect(RgbCharts.CameraEditor(laptop,Rect.Empty,preferred,minimum,1).IsEmpty &&
                RgbCharts.CameraEditor(laptop,laptop,preferred,minimum,1).IsEmpty &&
                RgbCharts.CameraEditor(laptop,new Rect(-250,0,250,250),preferred,minimum,1).IsEmpty,
                "reject missing, overlapping and unusable work areas");
        }

        static void PhonePlacementTests(RgbCharts.Placement p,Rect from,Rect to,double scale)
        {
            // Window positions come from the desktop. Only caption height
            // and padding depend on the scale of the respective window.
            var originalReference=p.Reference;
            var originalTarget=p.Target;
            var adjusted=RgbCharts.PhoneBounds(p.TargetWork,p.Editor,scale);
            var expanded=RgbCharts.PhoneBounds(p.TargetWork,Rect.Empty,scale);
            var dock=RgbCharts.CameraEditor(from,to,p.Editor.Size,
                new Size(Math.Ceiling(328*scale),Math.Ceiling(280*scale)),scale);
            var camera=RgbCharts.PhoneBounds(to,dock,scale);
            Expect(!dock.IsEmpty && to.Contains(dock) && to.Contains(camera) &&
                !camera.IntersectsWith(dock) && camera.Width>=adjusted.Width,
                "docking editor grows the marker or retains its maximum size");
            double gap=Math.Ceiling(12*scale), header=Math.Ceiling(20*scale);
            Expect(RgbCharts.NeedsRoom(p,from,scale,scale) && RgbCharts.NeedsRoom(p,to,scale,scale) &&
                !RgbCharts.NeedsRoom(p,p.Editor,scale,scale) && !RgbCharts.NeedsRoom(p,Rect.Empty,scale,scale),
                "make room on session start only if the editor blocks a usable target");
            Expect(p.ReferenceWork==from && p.TargetWork==to &&
                !adjusted.IsEmpty && to.Contains(adjusted) && !adjusted.IntersectsWith(p.Editor) &&
                adjusted.Height==adjusted.Width+header,"phone target and caption fit outside the editor");
            Expect(expanded.Width==Math.Min(to.Width,to.Height-header)-2*gap &&
                expanded.Width>=adjusted.Width && to.Contains(expanded),
                "minimizing grants the entire free work area to the target");
            foreach (double referenceDpi in new[]{1.0,1.25,1.5,2.0}) {
                var reference=RgbCharts.PhoneBounds(p.ReferenceWork,p.Editor,referenceDpi);
                Expect(!reference.IsEmpty && from.Contains(reference) &&
                    reference.Width==from.Height-Math.Ceiling(20*referenceDpi)-2*Math.Ceiling(12*referenceDpi) &&
                    reference.Width>=Math.Min(p.Reference.Width,p.Reference.Height-20*scale) &&
                    !reference.IntersectsWith(adjusted),
                    "the reference grows independently of target size and DPI");
            }
            Expect(p.Reference==originalReference && p.Target==originalTarget &&
                adjusted==RgbCharts.PhoneBounds(p.TargetWork,p.Editor,scale),
                "minimize and restore preserve both placements without rounding drift");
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

            var work=new Rect(-1920,-160,1920,1040);
            foreach (var moved in new[] {
                new Rect(-2010,0,480,740), new Rect(-480,0,610,720),
                new Rect(-1650,-260,1500,520), new Rect(-1880,490,1860,640),
                new Rect(-1170,-40,540,760) }) {
                var box=RgbCharts.PhoneBounds(work,moved,1.25);
                var padded=moved;
                padded.Inflate(14,14);
                Expect(!box.IsEmpty && work.Contains(box) && !box.IntersectsWith(padded) &&
                    box.Height==box.Width+25 && RgbCharts.AboveWindows(box,moved,false),
                    "dragging or straddling monitors reflows the chart away from the editor");
            }
            Expect(RgbCharts.PhoneBounds(work,work,1).IsEmpty &&
                RgbCharts.PhoneBounds(Rect.Empty,editor,1).IsEmpty &&
                RgbCharts.PhoneBounds(new Rect(0,0,200,4),editor,2).IsEmpty &&
                RgbCharts.PhoneBounds(work,editor,double.NaN).IsEmpty &&
                RgbCharts.PhoneBounds(work,editor,double.PositiveInfinity).IsEmpty,
                "avoid a bogus topmost placement if there is no usable space");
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
            var labels=Controls<TextBlock>(phone).ToArray();
            Expect(labels.Length==2 && labels[0].Text==(reference ? "1" : "2"),
                "the reference and first adjusted screen have stable numbers");
            var label=labels[1];
            string caption=label.Text;
            chart.Pin(true);
            chart.Pin(true);
            Expect(label.Text.StartsWith(L.Text("Open LumaPair"),StringComparison.Ordinal) &&
                label.Text.EndsWith(caption,StringComparison.Ordinal) && chart.Cursor!=null,
                "the active session advertises a click to return in the localized caption");
            var pixels=ChartRaster(chart,width,height);

            // The 224 px outer square gives a 12 px quiet band on each
            // edge, a 24 px colored rim and a 120 px gray center.
            int left=(width-224)/2+12,top=20+(height-20-224)/2+12;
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
