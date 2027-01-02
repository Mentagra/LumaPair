using System;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Threading;

namespace LumaPair
{
    internal sealed partial class Interface
    {
        internal Func<BrightnessPreview,object> TestCurve;
        internal Action<BrightnessPreview> PointSaved;
        internal Action ManualRequested;
        internal int BrightnessRevision;
        BrightnessDialog brightnessDialog;
        DispatcherTimer exitWait;
        string returningId;
        object returnTicket;
        readonly Stopwatch returning=new Stopwatch();

        internal bool BrightnessReturned()
        {
            // A key press or cap change can move the normal target during
            // rollback. Validate the worker ticket against that same reading.
            return returningId==null || (view!=null && returnTicket!=null && view.BrightnessReturn==returnTicket &&
                view.AppliedPreview==null && view.Panels!=null && view.Level>=0 && Config.ValidId(view.SourceId) &&
                view.Panels.Any(p=>p.Id==returningId && view.Live(p) &&
                    p.Percent==Math.Min(view.Cap,c.SharedTarget(returningId,view.Level,view.SourceId))));
        }

        internal bool DeferBrightnessExit(Action exit)
        {
            if (exitWait!=null) return true;
            if (brightnessDialog!=null) brightnessDialog.Close();
            if (returningId==null || returning.ElapsedMilliseconds>=6000) return false;
            exitWait=new DispatcherTimer { Interval=TimeSpan.FromMilliseconds(150) };
            exitWait.Tick+=delegate {
                if (returning.ElapsedMilliseconds<6000 &&
                    (returning.ElapsedMilliseconds<700 || !BrightnessReturned())) return;
                exitWait.Stop();
                exitWait=null;
                returningId=null;
                exit();
            };
            exitWait.Start();
            return true;
        }

        void MatchBrightness(string id,Window owner)
        {
            Panel reference,receiver;
            if (!BrightnessFit.Pair(c,view,id,out reference,out receiver)) {
                MessageBox.Show(owner,L.Text("Choose a screen as the brightness source and turn on sync for this monitor."),
                    L.Text("Match brightness"),MessageBoxButton.OK,MessageBoxImage.Information);
                return;
            }
            if (brightnessDialog!=null) return;
            brightnessDialog=new BrightnessDialog(this,reference,receiver);
            try { brightnessDialog.Open(owner); }
            finally { brightnessDialog=null; }
        }

        internal sealed class BrightnessDialog
        {
            readonly Interface ui;
            readonly Panel source,target;
            readonly int revision,cap;
            readonly TextBlock description,maximum,values,tip,status,confirmed,notice,next;
            readonly TextBlock[] outputs=new TextBlock[5];
            readonly Slider adjust;
            readonly Button test,keep,restart,current;
            readonly DispatcherTimer poll=new DispatcherTimer { Interval=TimeSpan.FromMilliseconds(200) };
            readonly Stopwatch elapsed=new Stopwatch();
            readonly Stopwatch awaitingReadback=new Stopwatch();
            readonly Func<long> clock;
            internal readonly DockPanel Body=new DockPanel { Background=Color("#FFFFFF") };
            Window window;
            BrightnessCards cards;
            int[] initial,draft,saved,estimate;
            string blocked,saveError;
            bool replacedReference;
            bool pending,started,closed,ready,obsolete;
            int sent=-1;
            BrightnessPreview trial;
            long deadline,verificationUntil;
            bool restoring,unconfirmed;

            internal BrightnessDialog(Interface owner,Panel reference,Panel receiver,Func<long> clock=null)
            {
                ui=owner;
                this.clock=clock ?? Stopwatch.GetTimestamp;
                source=reference.Copy();
                target=receiver.Copy();
                revision=ui.BrightnessRevision;
                cap=ui.view.Cap;
                var content=new StackPanel { Margin=new Thickness(20,14,20,8) };
                var footer=new StackPanel { Margin=new Thickness(20,8,20,14) };
                var buttons=new WrapPanel { HorizontalAlignment=HorizontalAlignment.Right };
                status=Line(footer,"",13,true);
                var cancel=Button(buttons,L.Text("Cancel"));
                cancel.IsCancel=true;
                test=Button(buttons,L.Text("Test for 90 seconds"));
                test.IsEnabled=false;
                test.Click+=delegate { Start(); };
                keep=Button(buttons,L.Text("Save this point"));
                keep.IsEnabled=false;
                keep.Visibility=Visibility.Collapsed;
                keep.Click+=delegate { Commit(); };
                footer.Children.Add(buttons);
                DockPanel.SetDock(footer,Dock.Bottom);
                Body.Children.Add(footer);
                Body.Children.Add(new ScrollViewer { Content=content,VerticalScrollBarVisibility=ScrollBarVisibility.Auto });
                Line(content,ui.DisplayName(target),19,true);
                Line(content,L.Text("Reference screen")+"   "+ui.DisplayName(source)+"  ·  "+source.Percent+" %",13,false);
                description=Line(content,L.Text("Refreshing screens…"),14,true);
                maximum=Line(content,"",13,false);
                var box=new StackPanel { Margin=new Thickness(14,8,14,10) };
                content.Children.Add(new Border { Background=Color("#F6F6FB"),CornerRadius=new CornerRadius(10),
                    Child=box,Margin=new Thickness(0,8,0,10) });
                values=Line(box,"",17,true);
                values.Foreground=Color("#5A48C9");
                adjust=new Slider { Style=(Style)ui.Window.FindResource("Brightness"),Minimum=0,Maximum=100,
                    IsEnabled=false,TickFrequency=1,SmallChange=1,LargeChange=5,IsSnapToTickEnabled=true };
                AutomationProperties.SetName(adjust,L.Text("Target brightness"));
                adjust.ValueChanged+=delegate { if (ready) Choose((int)Math.Round(adjust.Value)); };
                box.Children.Add(adjust);
                tip=Line(box,"",12,false);
                var actions=new WrapPanel();
                current=Button(actions,L.Text("Use the current level"));
                current.Click+=delegate { adjust.Value=Limited(target.Percent); };
                restart=Button(actions,L.Text("Start over"));
                restart.Click+=delegate { StartOver(); };
                current.IsEnabled=restart.IsEnabled=false;
                content.Children.Add(actions);
                confirmed=Line(content,"",14,true);
                notice=Line(content,"",13,false);
                next=Line(content,"",13,false);
                var points=new System.Windows.Controls.Primitives.UniformGrid { Rows=1,Columns=5,Margin=new Thickness(0,7,0,2) };
                for(int i=0;i<5;i++) {
                    var point=new StackPanel();
                    Line(point,(i*25)+" %",12,false).TextAlignment=TextAlignment.Center;
                    outputs[i]=Line(point,"—",13,true);
                    outputs[i].TextAlignment=TextAlignment.Center;
                    outputs[i].Foreground=Color("#5A48C9");
                    points.Children.Add(point);
                }
                points.ToolTip=L.Text("Source brightness")+" → "+L.Text("Target brightness");
                content.Children.Add(points);
                poll.Tick+=delegate { Tick(); };
            }

            static TextBlock Line(StackPanel host,string value,int size,bool bold)
            {
                var line=Text(value,size,bold);
                line.TextWrapping=TextWrapping.Wrap;
                line.Margin=new Thickness(0,3,0,4);
                host.Children.Add(line);
                return line;
            }

            Button Button(WrapPanel host,string label)
            {
                var b=new Button { Style=(Style)ui.Window.FindResource(typeof(Button)),Content=label,
                    Padding=new Thickness(9,6,9,6),Margin=new Thickness(5,3,0,3) };
                host.Children.Add(b);
                return b;
            }

            internal void Open(Window owner)
            {
                window=new Window { Title=L.Text("Match brightness"),Owner=owner,Icon=owner.Icon,
                    FontFamily=owner.FontFamily,Language=owner.Language,FlowDirection=owner.FlowDirection,
                    WindowStartupLocation=WindowStartupLocation.CenterOwner,ShowInTaskbar=false,
                    ResizeMode=ResizeMode.NoResize,Width=Math.Min(520,SystemParameters.WorkArea.Width-16),
                    Height=Math.Min(646,SystemParameters.WorkArea.Height-16),Content=Body };
                Theme.StyleWindow(window);
                window.Closed+=delegate { Close(); };
                window.Loaded+=async delegate {
                    var data=await Task.Run(()=>BrightnessFacts.Read(source,target));
                    if (!closed) Prepare(data);
                };
                try { window.ShowDialog(); }
                finally { Close(); }
            }

            internal void Prepare(BrightnessFacts facts)
            {
                if (closed || ready || obsolete) return;
                estimate=BrightnessFit.Estimate(facts,source.BuiltIn,target.BuiltIn);
                saved=ui.c.Measured(target.Id,source.Id);
                var previous=ui.c.MeasurementBasis(target.Id);
                replacedReference=previous!=null && !saved.Any(n=>n>=0);
                if (estimate!=null)
                    maximum.Text=L.Text("Full-screen white, rated maximum")+"   "+
                        Math.Round(facts.SourceNits)+" → "+Math.Round(facts.TargetNits)+" cd/m²   ·   RGB   "+
                        String.Join("/",facts.SourceRgb)+" → "+String.Join("/",facts.TargetRgb);
                else maximum.Visibility=Visibility.Collapsed;
                adjust.Minimum=Math.Min(cap,ui.c.Floor(target.Id));
                adjust.Maximum=Math.Min(cap,ui.c.Ceiling(target.Id));
                initial=replacedReference ? null : previous;
                Configure();
                test.IsEnabled=true;
                Highlight(test);
                Tick();
                if (!obsolete && window!=null) poll.Start();
            }

            internal void StartOver()
            {
                if (!ready || closed || obsolete) return;
                saved=Enumerable.Repeat(-1,101).ToArray();
                initial=null;
                Configure();
            }

            void Configure()
            {
                ready=false;
                bool continuing=saved.Any(y=>y>=0);
                if (initial==null) initial=estimate ?? new[]{0,25,50,75,100};
                description.Text=continuing ? L.Text("Brightness calibration") :
                    estimate==null ? L.Text("No reliable display data. Start from the current level and compare by eye.") :
                    L.Text("Estimate from display data");
                int suggested=continuing ? ui.c.Calibrated(target.Id,source.Percent) :
                    estimate==null ? target.Percent : Config.Interpolate(initial,source.Percent);
                adjust.Value=Limited(suggested);
                adjust.IsEnabled=adjust.Maximum>adjust.Minimum;
                current.IsEnabled=adjust.IsEnabled;
                restart.Visibility=confirmed.Visibility=continuing ? Visibility.Visible : Visibility.Collapsed;
                restart.IsEnabled=continuing;
                confirmed.Text=continuing ? L.Text("Confirmed levels")+"   "+FormatPoints(saved) : "";
                notice.Text=(replacedReference ? L.Text("The reference screen changed. Saving will start a new calibration.")+"\n" : "")+
                    (continuing && ui.c.Offset(target.Id)==0 ? L.Text("The curve will keep the other confirmed levels.") :
                    L.Text("Saving replaces the previous curve and clears the manual adjustment for this screen."));
                int suggestion=new[]{25,50,75}.FirstOrDefault(n=>saved[n]<0 && n!=source.Percent);
                next.Text=continuing ? (suggestion>0 ? L.Text("Adjust the source brightness, then reopen Match brightness to add another point.") : "") :
                    L.Text("Match the light gray bars and save this level. Repeat at low, medium and high brightness with your usual brightness keys.");
                if (suggestion>0) next.Text+="\n"+L.Text("Next suggested source level")+"   "+suggestion+" %";
                next.Visibility=next.Text.Length==0 ? Visibility.Collapsed : Visibility.Visible;
                ready=true;
                Choose((int)adjust.Value);
            }

            internal static string FormatPoints(int[] points)
            {
                return String.Join("   ·   ",Enumerable.Range(0,101).Where(x=>points[x]>=0)
                    .Select(x=>x+" % → "+points[x]+" %"));
            }

            static void Highlight(Button button)
            {
                button.Background=Color("#FFEED8");
                button.Foreground=Color("#A43D08");
            }

            void Choose(int chosen)
            {
                draft=(int[])saved.Clone();
                draft[source.Percent]=chosen;
                var table=Config.FitMeasured(initial,draft);
                bool clipped=(adjust.Minimum>0 && chosen==adjust.Minimum) ||
                    (adjust.Maximum<100 && chosen==adjust.Maximum) || adjust.Maximum==adjust.Minimum;
                blocked=clipped ? L.Text("A brightness limit is active. Remove the limit before saving this point.") :
                    table==null ? L.Text("This conflicts with another confirmed level. Check the source and brightness, or start over.") : null;
                for (int i=0;i<5;i++) outputs[i].Text=blocked==null ? "↓  "+table[i*25]+" %" : "—";
                values.Text=L.Text("Before")+"  "+target.Percent+" %    →    "+L.Text("After")+"  "+chosen+" %";
                tip.Text=blocked ?? (chosen>=95 ? L.Text("The monitor is near its limit. For a closer match, lower the source brightness.") :
                    L.Text("Brightness calibration")+"   "+source.Percent+" % → "+chosen+" %");
                tip.Foreground=Color(blocked!=null || chosen>=95 ? "#934012" : "#535068");
                pending=started;
                keep.IsEnabled=false;
            }

            int Limited(int value) { return Math.Min(cap,ui.c.ClampLevel(target.Id,value)); }

            bool Current(out Panel receiver)
            {
                Panel reference;
                return BrightnessFit.Pair(ui.c,ui.view,target.Id,out reference,out receiver) &&
                    ui.BrightnessRevision==revision && ui.view.Cap==cap &&
                    reference.Id==source.Id && reference.Percent==source.Percent &&
                    ColorSources.Matches(source,reference) && ColorSources.Matches(target,receiver);
            }

            void Start()
            {
                if (!ready || closed || started || obsolete || !test.IsEnabled) return;
                Tick();
                if (obsolete) return;
                cards=BrightnessCards.Show(window,source,target);
                if (cards==null) { status.Text=L.Text("Could not access screens. Click Refresh."); return; }
                cards.Closed+=delegate { if (started && !closed) End(false); };
                BeginTrial();
            }

            internal void BeginTrial()
            {
                if (started || closed || obsolete || !ready) return;
                test.Visibility=Visibility.Collapsed;
                keep.Visibility=Visibility.Visible;
                Highlight(keep);
                started=pending=true;
                elapsed.Restart();
                deadline=Stopwatch.GetTimestamp()+90L*Stopwatch.Frequency;
                restoring=false;
                unconfirmed=false;
                saveError=null;
                Tick();
            }

            internal void Tick()
            {
                if (closed || obsolete) return;
                Panel live;
                if (!Current(out live)) { End(true); return; }
                if (!started) {
                    if (restoring && ui.BrightnessReturned()) {
                        restoring=false;
                        status.Text=saveError ?? (unconfirmed ? L.Text("This monitor did not confirm the requested level. Try a nearby value.") :
                            L.Text("Preview ended. Previous values restored."));
                    } else if (restoring && ui.returning.ElapsedMilliseconds>=6000)
                        status.Text=(saveError==null ? "" : saveError+"\n")+L.Text("The monitor has not confirmed this level yet.");
                    return;
                }
                if (elapsed.Elapsed.TotalSeconds>=90) { End(false); return; }
                if (pending) {
                    sent=Limited(draft[source.Percent]);
                    trial=new BrightnessPreview { SourceId=source.Id,TargetId=target.Id,SourceLevel=source.Percent,
                        TargetLevel=sent,Cap=cap,Until=deadline };
                    if (ui.TestCurve==null || ui.TestCurve(trial)==null) {
                        End(true);
                        return;
                    }
                    pending=false;
                    awaitingReadback.Restart();
                }
                if (ui.view.RefusedPreview==trial) {
                    saveError=L.Text("Could not save settings to your Windows profile.");
                    End(false);
                    status.Text=saveError;
                    return;
                }
                bool acknowledged=ui.view.AppliedPreview==trial && live.Percent==sent && String.IsNullOrEmpty(ui.view.Error);
                bool verifying=trial.VerifyOf!=null;
                if (acknowledged && !verifying) awaitingReadback.Restart();
                if (verifying ? clock()>=verificationUntil : awaitingReadback.ElapsedMilliseconds>=6000) {
                    unconfirmed=true;
                    End(false);
                    return;
                }
                if (verifying && acknowledged) {
                    SaveVerified();
                    return;
                }
                keep.IsEnabled=!verifying && acknowledged && blocked==null;
                keep.Opacity=keep.IsEnabled ? 1 : .55;
                status.Text=L.Text("Revert in")+" "+(90-(int)elapsed.Elapsed.TotalSeconds)+" "+L.Text("s")+
                    (acknowledged ? "" : "  ·  "+L.Text("The monitor has not confirmed this level yet."));
            }

            void End(bool invalid)
            {
                bool restore=started;
                started=pending=false;
                elapsed.Stop();
                obsolete=invalid;
                if (restore && ui.TestCurve!=null) {
                    ui.returningId=target.Id;
                    ui.returning.Restart();
                    ui.returnTicket=ui.TestCurve(null);
                    restoring=true;
                }
                if (cards!=null) { cards.Dispose(); cards=null; }
                keep.IsEnabled=false;
                keep.Visibility=Visibility.Collapsed;
                test.Visibility=Visibility.Visible;
                test.IsEnabled=!invalid;
                if (invalid) poll.Stop();
                current.IsEnabled=adjust.IsEnabled=!invalid && adjust.Maximum>adjust.Minimum;
                restart.IsEnabled=!invalid && restart.Visibility==Visibility.Visible;
                status.Text=invalid ? L.Text("Brightness settings changed. Close this window and try again.") :
                    L.Text("Reverting…");
            }

            internal void Commit()
            {
                if (!started || pending || closed || !keep.IsEnabled) return;
                Tick();
                if (!started || !keep.IsEnabled || blocked!=null || draft[source.Percent]!=sent) return;
                // The earlier acknowledgement can be almost 90 seconds old.
                // Wait for a separate read of this exact pair before changing
                // the profile. Closing or timing out cancels this request too.
                trial=trial.Verification();
                keep.IsEnabled=current.IsEnabled=restart.IsEnabled=adjust.IsEnabled=false;
                status.Text=L.Text("Refreshing screens…");
                // Save reads the pair serially or runs a full inventory (e.g.
                // an external adaptive source). Allow one second for the worker
                // signal and UI poll, always within the original preview.
                int scanMs=Transport.InventoryTimeoutMs+ui.view.Panels.Count(p=>!p.BuiltIn)*Transport.ReadTimeoutMs;
                int waitMs=Math.Max(2*Transport.ReadTimeoutMs,scanMs)+1000;
                verificationUntil=Math.Min(trial.Until,clock()+waitMs*Stopwatch.Frequency/1000);
                if (ui.TestCurve==null || ui.TestCurve(trial)==null) End(true);
            }

            void SaveVerified()
            {
                if (!trial.Live || blocked!=null || draft[source.Percent]!=sent) {
                    End(false);
                    return;
                }
                saveError=ui.CommitCalibration(target.Id,next=>next.SetMeasured(target.Id,source.Id,initial,draft),
                    ()=>trial.Live && (ui.CurrentLayout==null || ui.CurrentLayout()));
                if (saveError!=null) {
                    End(false);
                    status.Text=saveError+"\n"+status.Text;
                    return;
                }
                started=false;
                ui.returningId=null;
                if (ui.PointSaved!=null) ui.PointSaved(trial);
                ui.NotifyCalibration();
                ui.RefreshCalculations();
                Close();
                if (window!=null) window.Close();
            }

            internal void Close()
            {
                if (closed) return;
                closed=true;
                poll.Stop();
                if (started) End(false);
                if (cards!=null) { cards.Dispose(); cards=null; }
            }
        }
    }
}
