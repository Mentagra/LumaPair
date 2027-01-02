using System;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace LumaPair
{
    internal sealed partial class Interface
    {
        internal Action<Config,Action> StoreCalibration;
        internal Action CalibrationSaved;

        void NotifyCalibration()
        {
            if (CalibrationSaved!=null) CalibrationSaved();
            else save(false);
        }

        string CommitCalibration(string id,Func<Config,bool> update,Func<bool> valid=null)
        {
            string failure=L.Text("The new settings could not be saved.");
            var next=c.Copy();
            if (StoreCalibration==null || !update(next) || (valid!=null && !valid())) return failure;
            try {
                StoreCalibration(next,delegate {
                    if (valid!=null && !valid()) throw new OperationCanceledException();
                    c.AcceptCalibration(id,next);
                });
                return null;
            } catch (Exception error) {
                return error is AggregateException || error is Prefs.WriteConflictException ?
                    Prefs.SaveFailure(L.Text("Could not save settings to your Windows profile.")) : failure;
            }
        }

        internal void EditCalibration(Panel panel, Window owner)
        {
            if (panel == null || !Config.ValidId(panel.Id)) return;
            var dialog = new Window {
                Owner=owner ?? Window, Language=Window.Language, FlowDirection=Window.FlowDirection,
                FontFamily=Window.FontFamily, Icon=Window.Icon, Title=L.Text("Brightness calibration"),
                ShowInTaskbar=false, ResizeMode=ResizeMode.NoResize,
                WindowStartupLocation=WindowStartupLocation.CenterOwner, SizeToContent=SizeToContent.Height,
                Width=Math.Min(506,SystemParameters.WorkArea.Width-16), MaxHeight=SystemParameters.WorkArea.Height-16
            };
            Theme.StyleWindow(dialog);
            dialog.Content = CalibrationEditor(panel, delegate { dialog.DialogResult=true; });
            dialog.ShowDialog();
        }

        Slider CurveRow(StackPanel rows, TextBlock title, int value, TextBlock output)
        {
            var row = new DockPanel { Margin=new Thickness(0,2,0,2), FlowDirection=FlowDirection.LeftToRight };
            title.Width = 58;
            row.Children.Add(title);
            output.Width = 62;
            output.TextAlignment = TextAlignment.Right;
            output.Foreground = Color("#5A48C9");
            DockPanel.SetDock(output,Dock.Right);
            row.Children.Add(output);
            var slider = new Slider { Style=(Style)Window.FindResource("Brightness"),
                Maximum=100, TickFrequency=1, SmallChange=1, LargeChange=5, Value=value };
            var track = new Grid();
            track.Children.Add(new Border { Height=6, Background=Color("#CCCFE4"), Margin=new Thickness(8,0,8,0),
                CornerRadius=new CornerRadius(3) });
            track.Children.Add(slider);
            row.Children.Add(track);
            rows.Children.Add(row);
            return slider;
        }

        internal DockPanel CalibrationEditor(Panel panel, Action close)
        {
            var draft = c.Calibration(panel.Id);
            var original = (int[])draft.Clone();
            var measured = c.ConfirmedLevels(panel.Id);
            bool explicitReset = false;
            var root = new DockPanel { Background=Color("#FFFFFF") };
            var stack = new StackPanel { Margin=new Thickness(22,14,22,0) };
            var name = Text(DisplayName(panel),19,true);
            name.TextTrimming = TextTrimming.CharacterEllipsis;
            name.ToolTip = name.Text;
            if (L.Current == "ar" && name.Text.Length>0 && name.Text[0]<128) {
                name.FlowDirection = FlowDirection.LeftToRight;
                name.TextAlignment = TextAlignment.Right;
            }
            stack.Children.Add(name);
            var tip = Text(L.Text("Match each source level to this screen. Preview includes the offset and current limit. Changes apply only after saving."),13,false);
            tip.TextWrapping = TextWrapping.Wrap;
            tip.Margin = new Thickness(0,5,0,10);
            stack.Children.Add(tip);
            if (measured!=null) {
                string active=view==null || view.Automatic ? null : view.ActiveSource(c);
                var note=Text(L.Text("Confirmed levels")+"   "+BrightnessDialog.FormatPoints(measured)+
                    "\n"+L.Text("Editing these five levels replaces all confirmed points when you save."),13,false);
                if (Config.ValidId(active) && active!=panel.Id && !c.Measured(panel.Id,active).Any(n=>n>=0))
                    note.Text+="\n"+L.Text("This calibration belongs to another reference screen. It is inactive for the current source.");
                note.TextWrapping=TextWrapping.Wrap;
                note.Margin=new Thickness(0,0,0,8);
                stack.Children.Add(note);
            }
            var plot = new Canvas { Width=416, Height=104, FlowDirection=FlowDirection.LeftToRight };
            for (int i=0; i<=4; i++) {
                var grid = Color("#E2E5F0");
                plot.Children.Add(new Line { X1=8, X2=408, Y1=8+i*22, Y2=8+i*22, Stroke=grid });
                plot.Children.Add(new Line { X1=8+i*100, X2=8+i*100, Y1=8, Y2=96, Stroke=grid });
            }
            plot.Children.Add(new Line { X1=8, X2=408, Y1=96, Y2=8, Stroke=Color("#606880"),
                StrokeDashArray=new DoubleCollection { 4,4 } });
            var line = new Polyline { Stroke=Color("#5A48C9"), StrokeThickness=2.5 };
            plot.Children.Add(line);
            var points = new Ellipse[5];
            for (int i=0; i<5; i++) {
                points[i] = new Ellipse { Width=9, Height=9, Fill=Color("#5A48C9") };
                plot.Children.Add(points[i]);
                Canvas.SetLeft(points[i],3.5+100*i);
            }
            var marker = new Ellipse { Width=13, Height=13, Fill=Color("#DD5A13"),
                Stroke=Color("#FFFFFF"), StrokeThickness=2 };
            plot.Children.Add(marker);
            stack.Children.Add(new Border { CornerRadius=new CornerRadius(12), Background=Color("#F6F6FB"),
                Padding=new Thickness(5), Child=new Viewbox { Child=plot, Stretch=Stretch.Uniform,
                FlowDirection=FlowDirection.LeftToRight, MaxHeight=104 }, Margin=new Thickness(0,0,0,8) });

            var sliders = new Slider[5];
            var outputs = new TextBlock[5];
            for (int i=0; i<5; i++) {
                outputs[i] = Text("",14,true);
                sliders[i] = CurveRow(stack,Text(i*25+" %",14,true),draft[i],outputs[i]);
                AutomationProperties.SetName(sliders[i],L.Text("Source brightness")+" "+i*25+" %");
            }
            var title = Text(L.Text("Preview"),14,true);
            title.Margin = new Thickness(0,9,0,1);
            stack.Children.Add(title);
            var previewOutput = Text("",14,true);
            int source = CurrentLevel();
            var input = Text("",14,true);
            var preview = CurveRow(stack,input,source<0 ? 50 : source,previewOutput);
            AutomationProperties.SetName(preview,L.Text("Preview"));
            var footer = new StackPanel { Margin=new Thickness(22,5,22,14) };
            var status = Text("",13,false);
            status.TextWrapping = TextWrapping.Wrap;
            status.Margin = new Thickness(0,0,0,6);
            footer.Children.Add(status);
            var style = (Style)Window.FindResource(typeof(Button));
            var reset = new Button { Style=style, Content=L.Text("Reset to defaults") };
            var submit = new Button { Style=style, IsDefault=true, Content=L.Text("Save"),
                Background=Color("#FFEED8"), Foreground=Color("#A43D08") };
            var actions = new WrapPanel { HorizontalAlignment=HorizontalAlignment.Right };
            foreach (var b in new[] { reset, new Button { Style=style, Content=L.Text("Discard"), IsCancel=true }, submit }) {
                b.Margin = new Thickness(6,3,0,0);
                actions.Children.Add(b);
            }
            footer.Children.Add(actions);
            DockPanel.SetDock(footer,Dock.Bottom);
            root.Children.Add(footer);
            root.Children.Add(new ScrollViewer { Content=stack, VerticalScrollBarVisibility=ScrollBarVisibility.Auto });
            Action render = delegate {
                line.Points.Clear();
                for (int i=0; i<5; i++) {
                    draft[i] = (int)Math.Round(sliders[i].Value);
                    outputs[i].Text = draft[i]+" %";
                    double y = 96-.88*draft[i];
                    Canvas.SetTop(points[i],y-4.5);
                    line.Points.Add(new Point(8+100*i,y));
                }
                int x = (int)Math.Round(preview.Value);
                bool unchanged=measured!=null && !explicitReset && draft.SequenceEqual(original);
                if (unchanged) {
                    line.Points.Clear();
                    for (int n=0;n<=100;n++)
                        line.Points.Add(new Point(8+4*n,96-.88*c.Calibrated(panel.Id,n)));
                }
                int calibrated = unchanged ? c.Calibrated(panel.Id,x) : Config.Interpolate(draft,x);
                int adjustment = c.Offset(panel.Id);
                int adjusted = Math.Max(0,Math.Min(100,calibrated+adjustment));
                int bounded = c.ClampLevel(panel.Id,adjusted);
                int cap = view == null ? 100 : view.Cap;
                input.Text = x+" %";
                previewOutput.Text = Math.Min(cap,bounded)+" %";
                Canvas.SetLeft(marker,1.5+4*x);
                Canvas.SetTop(marker,89.5-.88*calibrated);
                bool valid = Config.ValidCurve(draft);
                submit.IsEnabled = valid;
                submit.Opacity = valid ? 1 : .5;
                status.Text = valid ? L.Text("Brightness calibration")+"  "+x+" % → "+calibrated+" %"+
                    (adjustment!=0 ? "   ·   "+L.Text("After manual adjustment")+"  "+adjusted+" %" : "")+
                    (bounded!=adjusted ? "   ·   "+L.Text("Brightness range")+"  "+
                        c.Floor(panel.Id)+" – "+c.Ceiling(panel.Id)+" %" : "")+
                    (cap < 100 ? "   ·   "+L.Text("Brightness capped at")+" "+cap+" %" : "") :
                    L.Text("Each level must be at least as high as the previous one.");
                if (valid && view != null && view.ActiveSource(c)==panel.Id)
                    status.Text += "\n"+L.Text("This screen is the source. Its curve applies only when it receives brightness.");
                status.Foreground = Color(valid ? "#606880" : "#A45219");
            };
            foreach (var slider in sliders.Concat(new[]{preview})) slider.ValueChanged += delegate { render(); };
            reset.Click += delegate {
                explicitReset=true;
                for (int i=0; i<5; ++i) sliders[i].Value=i*25;
                render();
            };
            submit.Click += delegate {
                if (!Config.ValidCurve(draft)) return;
                if ((explicitReset && measured!=null) || !draft.SequenceEqual(original)) {
                    string failure=CommitCalibration(panel.Id,next=>next.SetCalibration(panel.Id,draft));
                    if (failure!=null) {
                        status.Text=failure;
                        status.Foreground=Color("#A45219");
                        return;
                    }
                    if (view != null) Render(view);
                    NotifyCalibration();
                }
                close();
            };
            render();
            return root;
        }
    }
}
