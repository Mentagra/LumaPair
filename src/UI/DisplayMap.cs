using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

namespace LumaPair
{
    internal static class DesktopLayout
    {
        internal static Rect[] Fit(IList<Panel> displays, double width, double height, out bool exact)
        {
            var boxes = new Rect[displays.Count];
            exact = boxes.Length > 0;
            var bounds = Rect.Empty;
            for (int i = 0; i < boxes.Length; i++) {
                var p = displays[i];
                if (p.Width <= 0 || p.Height <= 0) { exact=false; break; }
                boxes[i] = new Rect(p.Left,p.Top,p.Width,p.Height);
                bounds.Union(boxes[i]);
                for (int j=0; j<i; ++j) {
                    var hit = Rect.Intersect(boxes[i],boxes[j]);
                    if (hit.Width>0 && hit.Height>0) exact=false;
                }
            }
            if (exact) {
                double scale = Math.Min(width/bounds.Width,height/bounds.Height);
                double x = (width - scale*bounds.Width)/2, y = (height - scale*bounds.Height)/2;
                for (int i=0; i<boxes.Length; ++i) {
                    Rect r = boxes[i];
                    boxes[i]=new Rect(x+(r.X-bounds.X)*scale,y+(r.Y-bounds.Y)*scale,r.Width*scale,r.Height*scale);
                    if (boxes[i].Width < 38 || boxes[i].Height < 32) exact=false;
                }
            }
            // Missing or mirrored geometry must not suggest a spatial order or obscure a device.
            if (!exact && boxes.Length!=0) {
                int cols=Math.Min(6,boxes.Length);
                int rows=(boxes.Length+cols-1)/cols;
                double w=width/cols, h=Math.Max(42,height/rows);
                for (int i=0; i<boxes.Length; ++i) boxes[i]=new Rect(i%cols*w,i/cols*h,w,h);
            }
            return boxes;
        }
    }

    internal sealed partial class Interface
    {
        internal Action<string,Func<bool>,Action<ProbeReport>> RequestProbe;
        DisplayMap inspector;

        void Inspect(string id,bool diagnose)
        {
            if (inspector!=null) return;
            var dialog = new Window {
                Owner=Window, WindowStartupLocation=WindowStartupLocation.CenterOwner, Icon=Window.Icon,
                FlowDirection=Window.FlowDirection, Language=Window.Language, FontFamily=Window.FontFamily,
                Width=Math.Min(644,SystemParameters.WorkArea.Width-16), MinWidth=440, MinHeight=330,
                Height=Math.Min(715,SystemParameters.WorkArea.Height-16), Title=L.Text("Screen map"),
                ShowInTaskbar=false, UseLayoutRounding=true
            };
            Theme.StyleWindow(dialog);
            inspector = new DisplayMap(this,dialog,id,diagnose);
            dialog.Content=inspector.Body;
            try { dialog.ShowDialog(); }
            finally { inspector.Cancel(); inspector=null; }
        }

        internal sealed class DisplayMap
        {
            readonly Interface ui;
            readonly Config c;
            readonly Window dialog;
            internal readonly DockPanel Body = new DockPanel();
            internal readonly ComboBox Picker;
            internal readonly Canvas Map = new Canvas { Height=170, FlowDirection=FlowDirection.LeftToRight };
            internal readonly StackPanel Detail = new StackPanel();
            readonly TextBlock hint=Text("",12,false), banner=Text("",13,false);
            readonly Button explanation, check, run, monitor, rgbButton;
            MonitorEditor editor;
            readonly WrapPanel actions = new WrapPanel();
            readonly StackPanel controls=new StackPanel();
            readonly Slider slider;
            readonly Button group;
            readonly HashSet<string> extra = new HashSet<string>();
            readonly List<string> choices=new List<string>();
            readonly List<Action> tiles=new List<Action>();
            string selected, signature, actionKey;
            bool inspecting, filling, busy, finished;
            volatile int sequence;
            ProbeReport result;
            string measuredAt;

            internal DisplayMap(Interface ui,Window dialog,string id,bool diagnose)
            {
                this.ui=ui;
                c=ui.c;
                this.dialog=dialog;
                selected=id;
                inspecting=diagnose;
                Body.Background=Color("#F6F6FB");
                Body.FlowDirection=ui.Window.FlowDirection;
                Body.Language=ui.Window.Language;
                var footer=new DockPanel { Margin=new Thickness(18,10,18,12) };
                var close=ActionButton(L.Text("Close"),null);
                close.IsCancel=true;
                DockPanel.SetDock(close,Dock.Right);
                footer.Children.Add(close);
                banner.TextWrapping=TextWrapping.Wrap;
                banner.Margin=new Thickness(0,0,8,0);
                footer.Children.Add(banner);
                DockPanel.SetDock(footer,Dock.Bottom);
                Body.Children.Add(footer);
                var root=new StackPanel { Margin=new Thickness(18,14,18,0) };
                Body.Children.Add(new ScrollViewer { Content=root,VerticalScrollBarVisibility=ScrollBarVisibility.Auto });
                Picker=new ComboBox { Style=(Style)ui.Window.FindResource(typeof(ComboBox)),MaxDropDownHeight=280 };
                AutomationProperties.SetName(Picker,L.Text("Device"));
                Picker.SelectionChanged+=delegate {
                    if (!filling && Picker.SelectedIndex>=0) Choose(choices[Picker.SelectedIndex]);
                };
                root.Children.Add(Picker);
                Map.SizeChanged+=delegate { Draw(); };
                root.Children.Add(Map);
                hint.TextWrapping=TextWrapping.Wrap;
                hint.Margin=new Thickness(2,0,2,9);
                root.Children.Add(hint);

                var content=new StackPanel { Margin=new Thickness(16,12,16,12) };
                var tabs=new UniformGrid { Columns=2 };
                explanation=ActionButton(L.Text("Why this brightness?"),()=>Page(false));
                check=ActionButton(L.Text("Diagnostics"),()=>Page(true));
                explanation.Margin=new Thickness(0,0,4,0);
                check.Margin=new Thickness(4,0,0,0);
                tabs.Children.Add(explanation);
                tabs.Children.Add(check);
                content.Children.Add(tabs);
                var levelRow = new DockPanel { Margin=new Thickness(0,11,0,0) };
                group=ActionButton(L.Text("Group"),PickGroup);
                DockPanel.SetDock(group,Dock.Right);
                group.Margin=new Thickness(10,0,0,0);
                levelRow.Children.Add(group);
                slider=new Slider { Maximum=100, TickFrequency=1, Style=(Style)ui.Window.FindResource("Brightness") };
                AutomationProperties.SetName(slider,L.Text("Individual brightness"));
                slider.ValueChanged+=delegate {
                    if (filling || !slider.IsEnabled || !ui.QuickAvailable) return;
                    int value=(int)Math.Round(slider.Value);
                    ui.SetGroupLevel(selected,extra,value);
                    Refresh();
                };
                var track=new Grid();
                track.Children.Add(new Border { Height=6,Margin=new Thickness(9,0,9,0),CornerRadius=new CornerRadius(3),
                    Background=Color("#E2E5F0") });
                track.Children.Add(slider);
                levelRow.Children.Add(track);
                controls.Children.Add(levelRow);
                content.Children.Add(controls);
                Detail.Margin=new Thickness(1,9,1,4);
                content.Children.Add(Detail);
                run=ActionButton(L.Text("Run check"),Start);
                monitor=ActionButton(L.Text("Monitor controls"),EditMonitor);
                monitor.Margin=new Thickness(0,6,0,0);
                rgbButton=ActionButton(L.Text("RGB balance"),()=>ui.EditRgb(selected,dialog));
                rgbButton.Margin=new Thickness(7,6,0,0);
                var tools=new WrapPanel();
                run.Margin=new Thickness(0,6,7,0);
                tools.Children.Add(run);
                tools.Children.Add(monitor);
                tools.Children.Add(rgbButton);
                content.Children.Add(tools);
                content.Children.Add(actions);
                root.Children.Add(new Border { Style=(Style)ui.Window.FindResource("Card"),Child=content });
                Refresh();
            }

            Button ActionButton(string label,Action command)
            {
                var b=new Button { Content=label, Padding=new Thickness(12,7,12,7),
                    Style=(Style)ui.Window.FindResource(typeof(Button)) };
                if (command!=null) b.Click+=delegate { command(); };
                return b;
            }

            Panel Current()
            {
                return ui.view==null ? null : ui.view.Panels.Find(p=>p.Id==selected);
            }

            internal void Choose(string id)
            {
                if (selected==id) return;
                selected=id;
                ResetProbe();
                extra.Clear();
                Refresh();
            }

            void Page(bool probe)
            {
                inspecting=probe;
                Refresh();
            }

            internal void Cancel()
            {
                ++sequence;
                if (editor!=null) editor.Invalidate();
            }

            void EditMonitor()
            {
                Panel p=Current();
                if (editor!=null || p==null || !monitor.IsEnabled || busy) return;
                editor=new MonitorEditor(ui,p);
                try { editor.Show(dialog); }
                finally {
                    editor.Invalidate();
                    editor=null;
                    ResetProbe();
                    Refresh();
                }
            }
            void ResetProbe()
            {
                Cancel();
                result=null;
                busy=finished=false;
            }

            void PickGroup()
            {
                var menu=new ContextMenu { PlacementTarget=group,Placement=PlacementMode.Bottom,
                    Style=ui.Window.TryFindResource(typeof(ContextMenu)) as Style };
                foreach (var p in ui.view.Panels.Where(ui.CanAdjust)) {
                    string id=p.Id;
                    var entry=new MenuItem { Header=ui.DisplayName(p),IsCheckable=true,StaysOpenOnClick=true,
                        IsEnabled=id!=selected,IsChecked=id==selected || extra.Contains(id) };
                    entry.Click+=delegate {
                        if (entry.IsChecked) extra.Add(id); else extra.Remove(id);
                        Refresh();
                    };
                    menu.Items.Add(entry);
                }
                ui.AddSavedGroups(menu,selected,extra,Refresh);
                menu.IsOpen=true;
            }

            internal void Refresh()
            {
                if (filling) return;
                filling=true;
                try {
                    var v=ui.view;
                    var list=v==null ? new List<Panel>() : v.Panels;
                    var key=String.Join("|",list.Select(x=>x.Id+":"+ui.DisplayName(x)+":"+x.Connection+":"+
                        x.DeviceName+":"+x.Left+":"+x.Top+":"+x.Width+":"+x.Height+":"+x.Primary));
                    if (key!=signature) {
                        signature=key;
                        ResetProbe();
                        choices.Clear();
                        Picker.Items.Clear();
                        foreach (var item in list) {
                            choices.Add(item.Id);
                            Picker.Items.Add(choices.Count+"   ·   "+ui.DisplayName(item)+"   ·   "+L.Message(item.Connection));
                        }
                        if (!choices.Contains(selected)) {
                            var focus=list.FirstOrDefault(x=>!x.BuiltIn) ?? list.FirstOrDefault();
                            selected=focus==null ? null : focus.Id;
                            extra.Clear();
                        }
                        Draw();
                    }
                    Picker.SelectedIndex=choices.IndexOf(selected);
                    foreach(var update in tiles) update();
                    var p=Current();
                    extra.RemoveWhere(id=>!list.Any(x=>x.Id==id && ui.CanAdjust(x)));
                    bool available=p!=null;
                    Detail.Children.Clear();
                    explanation.IsEnabled=check.IsEnabled=available;
                    Highlight(explanation,!inspecting);
                    Highlight(check,inspecting);
                    controls.Visibility = available && !inspecting ? Visibility.Visible : Visibility.Collapsed;
                    run.Visibility = available && inspecting ? Visibility.Visible : Visibility.Collapsed;
                    run.IsEnabled = available && !busy && !v.Dark && !v.Conflict && v.Pending==0 && ui.RequestProbe!=null;
                    monitor.Visibility=available && !p.BuiltIn ? Visibility.Visible : Visibility.Collapsed;
                    monitor.IsEnabled=available && !busy && ui.RequestControl!=null && c.Enabled &&
                        MonitorCommand.Enabled(v,selected);
                    rgbButton.Visibility=monitor.Visibility;
                    rgbButton.IsEnabled=monitor.IsEnabled;
                    if (editor!=null && !monitor.IsEnabled) editor.Invalidate();
                    banner.Text="";
                    if (!available) {
                        actionKey=null;
                        actions.Children.Clear();
                        Message(L.Text("No screens found. Check the cable and click Refresh."));
                        return;
                    }
                    group.IsEnabled=slider.IsEnabled=ui.QuickAvailable && ui.CanAdjust(p);
                    group.IsEnabled &= list.Count(ui.CanAdjust)>1;
                    group.Content=L.Text("Group")+(extra.Count==0 ? "" : "  ·  "+(extra.Count+1));
                    if (!slider.IsMouseCaptureWithin) slider.Value=ui.CanAdjust(p)?ui.LocalLevel(p):0;
                    if (inspecting) Diagnostics(p); else Explain(p);
                    Actions(p);
                } finally { filling=false; }
            }

            void Highlight(Button b,bool active)
            {
                b.Background=Color(active ? "#FFEED8" : "#FFFFFF");
                b.Foreground=Color(active ? "#A43D08" : "#606880");
            }

            void Actions(Panel p)
            {
                actions.Visibility=inspecting ? Visibility.Collapsed : Visibility.Visible;
                if (inspecting) return;
                string key=selected+"|"+ui.CanReturn+"|"+signature;
                if (key==actionKey) return;
                actionKey=key;
                actions.Children.Clear();
                if (ui.CanReturn) AddAction(L.Text("Restore source"),()=>{ui.ReturnToSource(); Refresh();});
                if (!Config.ValidId(p.Id)) return;
                AddAction(L.Text("Brightness calibration"),()=>{ui.EditCalibration(p,dialog); Refresh();});
                AddAction(L.Text("Brightness range"),()=>{ui.EditRange(p,dialog); Refresh();});
                if (!p.BuiltIn) AddAction(L.Text("Power-off rules"),()=>{ui.EditPower(p,dialog); Refresh();});
            }

            void AddAction(string name, Action command)
            {
                var b=ActionButton(name,command);
                b.Margin=new Thickness(0,7,7,0);
                actions.Children.Add(b);
            }

            void Draw()
            {
                Map.Children.Clear();
                tiles.Clear();
                if (ui.view==null || Map.ActualWidth<30) return;
                var list=ui.view.Panels;
                bool exact;
                Rect[] boxes=DesktopLayout.Fit(list,Map.ActualWidth-12,146,out exact);
                Map.Height=Math.Max(170,boxes.Length==0 ? 0 : boxes.Max(r=>r.Bottom)+24);
                hint.Text=list.Count==0 ? "" : exact ? L.Text("Select a screen to see its settings.") :
                    L.Text("Showing a list because the layout is unavailable or overlaps.");
                for(int i=0;i<list.Count;i++) Tile(list[i],i,boxes[i]);
            }

            void Tile(Panel item,int i,Rect box)
            {
                string id=item.Id, name=ui.DisplayName(item);
                var b=ActionButton("",()=>Choose(id));
                b.Width=Math.Max(12,box.Width-6);
                b.Height=Math.Max(12,box.Height-6);
                b.Padding=new Thickness(0);
                b.ToolTip=name;
                AutomationProperties.SetName(b,(i+1)+" "+name);
                var label=Text("",box.Height<53?12:17,true);
                label.HorizontalAlignment=HorizontalAlignment.Center;
                var text=new StackPanel { Width=Math.Max(0,b.Width-10) };
                text.Children.Add(label);
                var device=Text(name,12,false);
                device.TextTrimming=TextTrimming.CharacterEllipsis;
                device.HorizontalAlignment=HorizontalAlignment.Stretch;
                device.TextAlignment=TextAlignment.Center;
                device.Margin=new Thickness(0,3,0,0);
                device.FlowDirection=ui.Window.FlowDirection;
                if(b.Height>60 && b.Width>80) text.Children.Add(device);
                b.Content=text;
                Canvas.SetLeft(b,box.Left+9);
                Canvas.SetTop(b,box.Top+15);
                Map.Children.Add(b);
                Action update=delegate {
                    var panel=ui.view.Panels[i];
                    bool focus=id==selected;
                    b.Background=Color(focus ? "#FFEED8" : "#FFFFFF");
                    b.BorderBrush=Color(focus ? "#DD5A13" : "#DBDCEE");
                    b.BorderThickness=new Thickness(focus?2:1);
                    label.Foreground=Color(focus ? "#A43D08" : "#5A48C9");
                    device.Foreground=Color(focus ? "#A43D08" : "#606880");
                    label.Text=(item.Primary && b.Width>100 ? "★  " : "")+(i+1)+
                        (b.Width>104 ? "    "+(ui.view.Live(panel) ? panel.Percent+" %" : "—") : "");
                };
                tiles.Add(update);
                update();
            }

            void Message(string text)
            {
                var tip=Text(text,13,false);
                tip.TextWrapping=TextWrapping.Wrap;
                tip.Margin=new Thickness(0,6,0,5);
                Detail.Children.Add(tip);
            }

            void Pair(string label,string value,bool accent=false)
            {
                var row=new DockPanel { Margin=new Thickness(0,4,0,4) };
                var right=Text(value,14,true);
                right.Foreground=Color(accent ? "#5A48C9" : "#20243C");
                right.TextTrimming=TextTrimming.CharacterEllipsis;
                right.MaxWidth=202;
                right.ToolTip=value;
                DockPanel.SetDock(right,Dock.Right);
                row.Children.Add(right);
                var head=Text(label,13,false);
                head.TextWrapping=TextWrapping.Wrap;
                head.Margin=new Thickness(0,0,10,0);
                row.Children.Add(head);
                Detail.Children.Add(row);
            }

            static string Percent(int n) { return n<0 ? "—" : n+" %"; }

            void Explain(Panel p)
            {
                var v=ui.view;
                var reason=v.PowerReason(p.Id);
                if (reason!=PowerEvent.None) {
                    Pair(L.Text("Power management"),c.EffectiveMode(p.Id)==5?L.Text("Full power-off"):L.Text("Standby"),true);
                    if ((reason&PowerEvent.Lid)!=0) Message(L.Text("When the lid closes"));
                    if ((reason&PowerEvent.Lock)!=0) Message(L.Text("When Windows locks"));
                    if ((reason&PowerEvent.Idle)!=0) Message(L.Text("When idle"));
                    return;
                }
                if (v.AwaitingWake(p.Id)) { Message(L.Text("Waiting for the monitor to confirm power-on")); return; }
                Pair(L.Text("Reported brightness"),p.Usable ? Percent(p.Percent) : "—",true);
                if (v.Conflict) { Message(L.Text("MonitorOff is controlling brightness")); return; }
                if (!c.Enabled) { Message(ui.PauseLabel()); return; }
                if (v.Dark || v.BlockKeys) { Message(L.Message(v.Status)); return; }
                if (!p.Usable) { Message(L.Message(p.Error) ?? L.Text("Could not reach the monitor")); return; }
                string sourceId=v.ActiveSource(c);
                var source=v.Panels.Find(x=>x.Id==sourceId);
                if (source!=null && p.Id==source.Id) { Message(L.Text("This screen sets the shared brightness.")); return; }
                if (!c.Linked.Contains(p.Id)) { Message(L.Text("Select screens in the Sync column.")); return; }
                int basis=ui.CurrentLevel();
                if (basis<0) { Message(L.Text("Source unavailable. Select another screen or switch to manual control.")); return; }
                int local;
                bool automatic=v.Automatic && c.FollowRules;
                if(!automatic && c.Source=="manual" && c.Individual.TryGetValue(p.Id,out local)) {
                    Pair(L.Text("Individual brightness"),Percent(local));
                    banner.Text=L.Text("A shared adjustment resets individual levels.");
                } else {
                    Pair(automatic ? (v.ProgramRule ? L.Text("App profiles") : L.Text("Weekly schedule")) :
                        source==null?L.Text("Manual slider"):ui.DisplayName(source),Percent(basis));
                    int calibrated=c.Calibrated(p.Id,basis,automatic ? null : sourceId);
                    if (calibrated!=basis) Pair(L.Text("Brightness calibration"),Percent(calibrated));
                    if (c.Offset(p.Id)!=0)
                        Pair(L.Text("After manual adjustment"),Percent(Math.Max(0,Math.Min(100,calibrated+c.Offset(p.Id)))));
                }
                if(c.Floor(p.Id)>0 || c.Ceiling(p.Id)<100)
                    Pair(L.Text("Brightness range"),Percent(c.Floor(p.Id))+" – "+Percent(c.Ceiling(p.Id)));
                int requested=automatic ? c.SharedTarget(p.Id,basis) : c.Requested(p.Id,basis,sourceId);
                if (v.Cap<100) {
                    if ((v.Limits&LimitCause.Battery)!=0) Pair(L.Text("Battery limit"),Percent(v.Cap));
                    if ((v.Limits&LimitCause.Idle)!=0) Pair(L.Text("Idle brightness limit"),Percent(v.Cap));
                    if ((v.Limits&LimitCause.Schedule)!=0)
                        Pair(L.Text("On a schedule")+"  ·  "+L.Text("End time")+" "+c.End.ToString("00")+":00",Percent(v.Cap));
                    if ((v.Limits&LimitCause.Timer)!=0)
                        Pair(L.Text("Brightness timer")+"  ·  "+new DateTime(c.TimerEnd,DateTimeKind.Utc)
                            .ToLocalTime().ToString("HH:mm"),Percent(v.Cap));
                    if (v.Limits==LimitCause.None) Pair(L.Text("Brightness limits"),Percent(v.Cap));
                }
                Pair(L.Text("Target brightness"),Percent(Math.Min(requested,v.Cap)),true);
            }

            internal void Start()
            {
                if(!run.IsEnabled || busy || Current()==null) return;
                ResetProbe();
                busy=true;
                Refresh();
                int request=sequence;
                string id=selected;
                ui.RequestProbe(id,()=>request!=sequence,report=>{
                    if (request!=sequence || selected!=id || Current()==null) return;
                    result=report;
                    finished=true;
                    busy=false;
                    measuredAt=DateTime.Now.ToString("HH:mm:ss");
                    Refresh();
                });
            }

            void Diagnostics(Panel p)
            {
                banner.Text=L.Text("Read-only check. A response does not guarantee that the monitor accepts changes.");
                if (busy) { Message(L.Text("Checking…")); return; }
                if (!run.IsEnabled) { Message(L.Message(ui.view.Status) ?? L.Text("Waiting for the screen to wake")); return; }
                if (!finished) {
                    Pair(L.Text("Device"),p.BuiltIn?"WMI":"DDC/CI");
                    Pair(L.Text("Reported brightness"),p.Usable ? Percent(p.Percent) : "—");
                    if (!p.BuiltIn) Message(L.Text("Enable DDC/CI in the monitor menu. Try a direct cable without a dock and extend your desktop. Some models lock brightness in HDR. Check your screen selections after changing ports."));
                    if(!p.Usable) Message(L.Message(p.Error) ?? "");
                    return;
                }
                if(result==null) { Message(L.Text("Could not access screens. Click Refresh.")); return; }
                Pair(L.Text("Reported brightness")+"  ·  "+measuredAt,Read(result.Brightness));
                if (p.BuiltIn) {
                    if (result.Brightness<0) Message(L.Text("Windows did not report screen brightness"));
                    return;
                }
                Pair(L.Text("Contrast")+"  ·  0x12",Read(result.Contrast));
                Pair(L.Text("Volume")+"  ·  0x62",Read(result.Volume));
                string port=MonitorFeatures.Name(result.Input);
                Pair(L.Text("Input source")+"  ·  0x60",result.Input<0 ? L.Text("No response") :
                    (port==null?"":port+"  ·  ")+"0x"+result.Input.ToString("X2"));
                Pair(L.Text("Power management")+"  ·  0xD6",result.Power<0 ? L.Text("No response") :
                    result.Power==1 ? L.Text("On") : "D6 = "+result.Power);
                if(result.Brightness<0) Message(result.Power>1?L.Text("Monitors off"):L.Text("Brightness unavailable. Check DDC/CI in the monitor menu"));
            }
            static string Read(int n) { return n<0 ? L.Text("No response") : Percent(n); }
        }
    }
}
