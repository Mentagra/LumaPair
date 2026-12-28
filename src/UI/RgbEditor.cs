using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;

namespace LumaPair
{
    internal sealed partial class Interface
    {
        RgbEditor rgbEditor;
        Action exitAfterRgb;

        void EditRgb(string id,Window owner)
        {
            if (rgbEditor!=null) return;
            if (!c.Enabled || RequestControl==null || !MonitorCommand.Enabled(view,id)) {
                MessageBox.Show(owner,L.Text("Preview unavailable. Enable LumaPair and wake both screens."),
                    L.Text("RGB balance"),MessageBoxButton.OK,MessageBoxImage.Information);
                return;
            }
            rgbEditor=new RgbEditor(this,view.Panels.Find(p=>p.Id==id));
            try { rgbEditor.Show(owner); }
            finally {
                rgbEditor.Dispose();
                rgbEditor=null;
                if (exitAfterRgb!=null) {
                    Window.Dispatcher.BeginInvoke(exitAfterRgb);
                    exitAfterRgb=null;
                }
            }
        }

        internal bool DeferRgbExit(Action exit)
        {
            if (rgbEditor==null) return false;
            exitAfterRgb=exit;
            rgbEditor.Close();
            return true;
        }

        // Reference patches are visual aids only. The reference ID never goes
        // into the command queue, including when the selected reference changes.
        internal sealed partial class RgbEditor : IDisposable
        {
            readonly Interface ui;
            readonly Panel target;
            readonly RgbTrial trial;
            readonly RgbCharts charts=new RgbCharts();
            readonly DispatcherTimer timer=new DispatcherTimer { Interval=TimeSpan.FromMilliseconds(250) };
            readonly List<Panel> choices=new List<Panel>();
            readonly ComboBox reference=new ComboBox();
            readonly CheckBox compare=new CheckBox();
            readonly StackPanel edits=new StackPanel();
            readonly Slider[] sliders=new Slider[3];
            readonly TextBlock[] values=new TextBlock[3];
            readonly TextBlock status=Note("",13), hint=Note("",12);
            readonly Button saved, previous, preview, keep, revert, refresh, close;
            readonly Dictionary<RgbLook,Button> looks=new Dictionary<RgbLook,Button>();
            internal readonly DockPanel Body=new DockPanel { Background=Color("#FFFFFF") };
            Window dialog;
            bool filling, rendered, disposed, closing, queuedClose;

            internal RgbEditor(Interface ui,Panel target)
                : this(ui,target,RgbHistory.Read,RgbHistory.Write) { }

            internal RgbEditor(Interface ui,Panel target,Func<string,string> read,Action<string,string> write)
            {
                this.ui=ui;
                this.target=target.Copy();
                var watch=Stopwatch.StartNew();
                trial=new RgbTrial(target.Id,()=>watch.ElapsedMilliseconds,read,write,
                    (cmd,cancel,done)=>ui.RequestControl(this.target.Id,cmd,cancel,done),Update);

                // Keep the countdown and undo action reachable while scrolling.
                var footer=new StackPanel();
                footer.Children.Add(status);
                var actions=new WrapPanel { HorizontalAlignment=HorizontalAlignment.Right };
                preview=Make(L.Text("Preview for 20 seconds"),StartPreview);
                keep=Make(L.Text("Keep changes"),delegate {
                    if (trial.Camera==null) trial.Keep();
                    else if (phone!=null && phone.Active && HasPair()) trial.Keep();
                    else EndPhone(true);
                });
                revert=Make(L.Text("Revert"),trial.Revert);
                refresh=Make(L.Text("Refresh"),Load);
                close=Make(L.Text("Close"),Close);
                Accent(preview,true);
                Accent(keep,true);
                actions.Children.Add(refresh);
                actions.Children.Add(preview);
                actions.Children.Add(revert);
                actions.Children.Add(keep);
                actions.Children.Add(close);
                footer.Children.Add(actions);
                var bottom=Row(footer,true,10);
                bottom.Background=Color("#F6F6FB");
                DockPanel.SetDock(bottom,Dock.Bottom);
                Body.Children.Add(bottom);
                var content=new StackPanel();
                Body.Children.Add(new ScrollViewer { Content=content,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,
                    HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled });

                var screens=new StackPanel();
                screens.Children.Add(Note(L.Text("Adjusted screen"),12));
                var name=Text(ui.DisplayName(target),18,true);
                name.TextWrapping=TextWrapping.Wrap;
                screens.Children.Add(name);
                compare.Content=Note(L.Text("Compare colors"),14);
                compare.Margin=new Thickness(0,9,0,5);
                compare.VerticalContentAlignment=VerticalAlignment.Center;
                AutomationProperties.SetName(compare,L.Text("Compare colors"));
                screens.Children.Add(compare);
                var label=Note(L.Text("Reference screen"),12);
                screens.Children.Add(label);
                reference.Style=(Style)ui.Window.FindResource(typeof(ComboBox));
                reference.Margin=new Thickness(0,3,0,5);
                AutomationProperties.SetName(reference,label.Text);
                screens.Children.Add(reference);
                screens.Children.Add(hint);
                content.Children.Add(Row(screens,false,13));
                reference.SelectionChanged+=delegate { if (!filling) Compare(); };
                compare.Click+=delegate { Compare(); };
                content.Children.Add(CreateMatchPanel());

                var presets=new StackPanel();
                presets.Children.Add(Text(L.Text("Presets"),15,true));
                var buttons=new WrapPanel();
                AddLook(buttons,RgbLook.Neutral,L.Text("Neutral"));
                AddLook(buttons,RgbLook.Warm,L.Text("Warm"));
                AddLook(buttons,RgbLook.Cool,L.Text("Cool"));
                AddLook(buttons,RgbLook.Reading,L.Text("Reading"));
                looks[RgbLook.Neutral].ToolTip=L.Text("Original RGB");
                saved=Make(L.Text("Saved balance"),()=>trial.Edit(trial.History.Saved));
                previous=Make(L.Text("Previous RGB"),()=>trial.Edit(trial.History.Previous));
                buttons.Children.Add(saved);
                buttons.Children.Add(previous);
                presets.Children.Add(buttons);
                edits.Children.Add(Row(presets,true,11));

                var fine=new StackPanel();
                fine.Children.Add(Text(L.Text("Fine tune"),15,true));
                fine.Children.Add(Channel(0,L.Text("Red"),"#E95845"));
                fine.Children.Add(Channel(1,L.Text("Green"),"#16A17B"));
                fine.Children.Add(Channel(2,L.Text("Blue"),"#5882EB"));
                var steps=new WrapPanel();
                steps.Children.Add(Make(L.Text("Warmer"),()=>Step(RgbStep.Warmer)));
                steps.Children.Add(Make(L.Text("Cooler"),()=>Step(RgbStep.Cooler)));
                steps.Children.Add(Make(L.Text("More green"),()=>Step(RgbStep.Green)));
                steps.Children.Add(Make(L.Text("More magenta"),()=>Step(RgbStep.Magenta)));
                fine.Children.Add(steps);
                edits.Children.Add(Row(fine,true,11));
                content.Children.Add(edits);
                content.Children.Add(Row(Note(L.Text("These values are stored on this PC and never applied automatically.")+
                    " "+L.Text("Keep the screen on until the preview ends."),12),true,9));

                timer.Tick+=delegate { trial.Tick(); Countdown(); };
                Update();
            }

            static TextBlock Note(string caption,int size)
            {
                var label=Text(caption,size,false);
                label.TextWrapping=TextWrapping.Wrap;
                return label;
            }

            Button Make(string caption,Action action)
            {
                var b=new Button { Content=caption,Padding=new Thickness(10,6,10,6),
                    Style=(Style)ui.Window.FindResource(typeof(Button)),Margin=new Thickness(0,6,6,0) };
                AutomationProperties.SetName(b,caption);
                b.Click+=delegate { action(); };
                return b;
            }

            static void Accent(Button b,bool active)
            {
                b.Background=Color(active ? "#FFEED8" : "#FFFFFF");
                b.Foreground=Color(active ? "#A43D08" : "#5A48C9");
                b.BorderBrush=Color(active ? "#FFB249" : "#DBDCEE");
            }

            void AddLook(WrapPanel panel,RgbLook look,string caption)
            {
                var button=Make(caption,()=>trial.Edit(RgbBalance.Preset(trial.History.Original,look)));
                looks.Add(look,button);
                panel.Children.Add(button);
            }

            void Step(RgbStep step) { trial.Edit(RgbBalance.Step(trial.Draft,step)); }

            DockPanel Channel(int index,string caption,string color)
            {
                var row=new DockPanel { Margin=new Thickness(0,6,0,0) };
                row.Children.Add(new Border { Width=9,Height=9,Background=Color(color),
                    CornerRadius=new CornerRadius(5),Margin=new Thickness(0,0,6,0) });
                var label=Note(caption,13);
                label.Width=74;
                row.Children.Add(label);
                var value=values[index]=Text("",13,true);
                value.FlowDirection=FlowDirection.LeftToRight;
                value.TextAlignment=TextAlignment.Right;
                value.Margin=new Thickness(8,0,0,0);
                DockPanel.SetDock(value,Dock.Right);
                row.Children.Add(value);
                var track=new Grid { FlowDirection=FlowDirection.LeftToRight };
                track.Children.Add(new Border { Height=6,CornerRadius=new CornerRadius(3),
                    Background=Color("#DBDCEE"),Margin=new Thickness(8,0,8,0) });
                var slider=sliders[index]=new Slider { Style=(Style)ui.Window.FindResource("Brightness"),
                    Minimum=0,TickFrequency=1,SmallChange=1 };
                AutomationProperties.SetName(slider,caption);
                slider.ValueChanged+=delegate {
                    if (filling || trial.State!=RgbTrial.Phase.Ready) return;
                    trial.Edit(RgbBalance.With(trial.Draft,(int)sliders[0].Value,
                        (int)sliders[1].Value,(int)sliders[2].Value));
                };
                track.Children.Add(slider);
                row.Children.Add(track);
                return row;
            }

            void Fill(int i,int value,int maximum)
            {
                sliders[i].Maximum=maximum;
                sliders[i].LargeChange=Math.Max(1,maximum/20);
                sliders[i].Value=value;
                values[i].Text=value+" / "+maximum;
            }

            void Countdown()
            {
                if (trial.State!=RgbTrial.Phase.Preview) return;
                var photo=trial.Camera;
                string prompt=photo==null ? L.Text("Keep the screen on until the preview ends.") :
                    photo.Improved ? L.Text("Closer match. Keep the result if it looks right.") :
                    L.Text("Take a new photo of the same patches now.");
                status.Text=L.Text("Revert in")+" "+trial.Remaining+" "+L.Text("s")+"  ·  "+prompt;
            }

            void Update()
            {
                if (disposed) return;
                bool ready=trial.State==RgbTrial.Phase.Ready;
                bool showing=trial.State==RgbTrial.Phase.Preview;
                bool idle=!trial.Busy && !showing && !trial.Closing;
                edits.IsEnabled=ready && idle && phone==null;
                edits.Opacity=edits.IsEnabled ? 1 : 0.6;
                edits.Visibility=trial.History==null ? Visibility.Collapsed : Visibility.Visible;
                reference.IsEnabled=idle && choices.Count>0 && compare.IsChecked==true;
                compare.IsEnabled=idle && choices.Count>0;
                refresh.IsEnabled=idle;
                close.IsEnabled=!trial.Closing;
                preview.IsEnabled=trial.CanPreview && (phone==null || trial.Camera!=null);
                preview.Content=trial.Camera!=null ? L.Text("Preview for 45 seconds") : L.Text("Preview for 20 seconds");
                AutomationProperties.SetName(preview,(string)preview.Content);
                keep.IsEnabled=trial.CanKeep;
                keep.Opacity=keep.IsEnabled ? 1 : 0.53;
                preview.Opacity=preview.IsEnabled ? 1 : 0.53;
                preview.Visibility=refresh.Visibility=showing ? Visibility.Collapsed : Visibility.Visible;
                keep.Visibility=revert.Visibility=showing ? Visibility.Visible : Visibility.Collapsed;
                previous.Visibility=trial.History!=null && trial.History.Previous!=null ? Visibility.Visible : Visibility.Collapsed;
                saved.Visibility=trial.History!=null && trial.History.Saved!=null ? Visibility.Visible : Visibility.Collapsed;
                if (trial.Draft!=null && trial.History!=null) {
                    filling=true;
                    try {
                        var d=trial.Draft;
                        Fill(0,d.Red,d.RedMax);
                        Fill(1,d.Green,d.GreenMax);
                        Fill(2,d.Blue,d.BlueMax);
                        foreach (var item in looks)
                            Accent(item.Value,d.Same(RgbBalance.Preset(trial.History.Original,item.Key)));
                    } finally { filling=false; }
                }
                status.Foreground=Color(showing || trial.State==RgbTrial.Phase.Unavailable ? "#A43D08" : "#232840");
                status.Text=trial.Message;
                UpdateMatch(idle);
                if (showing) { Countdown(); timer.Start(); }
                else timer.Stop();
                if (trial.Closing && !trial.Busy && !closing && !queuedClose && dialog!=null) {
                    queuedClose=true;
                    dialog.Dispatcher.BeginInvoke(new Action(Close));
                }
            }

            static bool SameScreen(Panel a,Panel b)
            {
                return b!=null && a.Id==b.Id && a.DeviceName==b.DeviceName && a.Left==b.Left && a.Top==b.Top &&
                    a.Width==b.Width && a.Height==b.Height && a.BuiltIn==b.BuiltIn;
            }

            bool Available()
            {
                return !disposed && ui.c.Enabled && ui.RequestControl!=null && MonitorCommand.Enabled(ui.view,target.Id)
                    && SameScreen(target,ui.view.Panels.Find(x=>x.Id==target.Id));
            }

            bool CanUse(Panel p)
            {
                var v=ui.view;
                return v.Panels.Count(x=>x.Id==p.Id)==1 && v.Panels.Any(x=>SameScreen(p,x)) &&
                    v.PowerReason(p.Id)==PowerEvent.None && !v.AwaitingWake(p.Id) && RgbCharts.CanCompare(p,target);
            }

            internal void OnView()
            {
                if (!rendered || disposed) return;
                if (!Available()) {
                    charts.Dispose();
                    trial.Interrupt();
                    ResetMatch();
                } else if (compare.IsChecked==true && reference.SelectedIndex>=0 && !CanUse(choices[reference.SelectedIndex])) {
                    charts.Dispose();
                    compare.IsChecked=false;
                    ResetMatch();
                    hint.Text=L.Text("Choose a different screen in extended desktop mode.");
                    if (trial.State==RgbTrial.Phase.Preview || trial.Busy) Close();
                }
            }

            void UpdateChartHint()
            {
                string compareHint=mode==MatchMode.Phone ?
                    L.Text("Fit both colored frames in one photo. The phone finds the centers automatically.") :
                    L.Text("Match the white and gray patches by eye. Only the adjusted screen changes.");
                hint.Text=compareHint+" "+L.Text("Use SDR and turn off Night light on both screens before comparing.");
            }

            void Compare()
            {
                ResetMatch();
                charts.Dispose();
                reference.IsEnabled=compare.IsChecked==true && choices.Count>0;
                hint.Text=L.Text("Choose a different screen in extended desktop mode.");
                if (compare.IsChecked!=true) {
                    if (choices.Count>0) hint.Text=L.Text("Use SDR and turn off Night light on both screens before comparing.");
                    return;
                }
                if (reference.SelectedIndex<0 || !Available()) return;
                var p=choices[reference.SelectedIndex];
                if (CanUse(p) && charts.Show(dialog,p,target,ui.DisplayName(p),ui.DisplayName(target))) {
                    matchPanel.Visibility=Visibility.Visible;
                    UpdateChartHint();
                }
                else compare.IsChecked=false;
            }

            internal void Load()
            {
                if (!Available()) {
                    charts.Dispose();
                    trial.Interrupt();
                    ResetMatch();
                    status.Text=L.Text("Preview unavailable. Enable LumaPair and wake both screens.");
                    return;
                }
                var last=reference.SelectedIndex<0 ? null : choices[reference.SelectedIndex];
                filling=true;
                try {
                    reference.Items.Clear();
                    choices.Clear();
                    foreach (var p in ui.view.Panels.Where(CanUse).OrderByDescending(x=>x.Primary).ThenByDescending(x=>x.BuiltIn)) {
                        choices.Add(p.Copy());
                        reference.Items.Add(ui.DisplayName(p)+"   ·   "+L.Message(p.Connection));
                    }
                    if (choices.Count>0) reference.SelectedIndex=Math.Max(0,choices.FindIndex(p=>SameScreen(p,last)));
                    compare.IsChecked=choices.Count>0 && (last==null || compare.IsChecked==true);
                } finally { filling=false; }
                if (dialog!=null) Compare();
                trial.Read();
            }

            internal void Show(Window owner)
            {
                dialog=new Window {
                    Owner=owner,Title=L.Text("RGB balance"),Icon=ui.Window.Icon,ShowInTaskbar=false,
                    FontFamily=ui.Window.FontFamily,FlowDirection=ui.Window.FlowDirection,Language=ui.Window.Language,
                    Width=Math.Min(462,SystemParameters.WorkArea.Width-16),MinWidth=328,MinHeight=305,
                    Height=Math.Min(708,SystemParameters.WorkArea.Height-16),UseLayoutRounding=true,
                    WindowStartupLocation=WindowStartupLocation.CenterOwner,Content=Body
                };
                Theme.StyleWindow(dialog);
                dialog.ContentRendered+=delegate { if (!rendered) { rendered=true; Load(); } };
                dialog.PreviewKeyDown+=delegate(object sender,KeyEventArgs args) {
                    if (args.Key==Key.Escape && !reference.IsDropDownOpen) { args.Handled=true; Close(); }
                };
                dialog.Closing+=delegate(object sender,System.ComponentModel.CancelEventArgs args) {
                    closing=true;
                    try { args.Cancel=!trial.RequestClose(); }
                    finally { closing=false; }
                };
                dialog.ShowDialog();
            }

            internal void Close()
            {
                if (!disposed && !closing && dialog!=null && dialog.IsVisible) dialog.Close();
            }

            public void Dispose()
            {
                disposed=true;
                timer.Stop();
                trial.Stop();
                ResetMatch();
                charts.Dispose();
            }
        }
    }
}
