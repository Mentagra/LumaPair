using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;

namespace LumaPair
{
    internal sealed partial class Interface
    {
        internal Action<string, MonitorCommand, Func<bool>, Action<MonitorReply>> RequestControl;

        // Drafts live only in the editor. No command reaches the device until
        // the user presses its own button. These values never enter a profile.
        internal sealed class MonitorEditor
        {
            readonly Interface ui;
            readonly string id, name;
            readonly Button refresh;
            readonly TextBlock status;
            readonly StackPanel rows=new StackPanel();
            internal readonly StackPanel Body=new StackPanel { Background=Color("#FFFFFF") };
            internal Func<string,bool> Confirm;
            volatile int sequence;
            bool busy, closed;

            internal MonitorEditor(Interface ui,Panel panel)
            {
                this.ui=ui;
                id=panel.Id;
                name=ui.DisplayName(panel);
                var title=new DockPanel();
                title.Children.Add(Glyph("\uE7F4",true));
                var label=Text(name,17,true);
                label.TextWrapping=TextWrapping.Wrap;
                title.Children.Add(label);
                Body.Children.Add(Row(title,false,13));
                status=Text("",13,false);
                status.TextWrapping=TextWrapping.Wrap;
                status.Margin=new Thickness(19,0,19,12);
                Body.Children.Add(status);
                Body.Children.Add(rows);
                var actions=new WrapPanel { HorizontalAlignment=HorizontalAlignment.Right };
                refresh=ButtonFor(L.Text("Refresh"));
                refresh.Click+=delegate { Load(); };
                var close=ButtonFor(L.Text("Close"));
                close.Margin=new Thickness(7,0,0,0);
                close.IsCancel=true;
                actions.Children.Add(refresh);
                actions.Children.Add(close);
                Body.Children.Add(Row(actions,true,12));
            }

            internal void Show(Window owner)
            {
                var w=new Window {
                    Owner=owner, Title=L.Text("Monitor controls"), Icon=ui.Window.Icon, ShowInTaskbar=false,
                    FontFamily=ui.Window.FontFamily, FlowDirection=ui.Window.FlowDirection, Language=ui.Window.Language,
                    WindowStartupLocation=WindowStartupLocation.CenterOwner, SizeToContent=SizeToContent.Height,
                    ResizeMode=ResizeMode.NoResize, Width=Math.Min(488,SystemParameters.WorkArea.Width-16),
                    MaxHeight=Math.Max(150,SystemParameters.WorkArea.Height-16), UseLayoutRounding=true,
                    Content=new ScrollViewer { VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Content=Body }
                };
                Theme.StyleWindow(w);
                Confirm=change=>MessageBox.Show(w,name+"\n"+change+"\n\n"+
                    L.Text("The image may disappear. LumaPair cannot switch back automatically. Use the monitor buttons to return. Continue?"),
                    L.Text("Switch input"),MessageBoxButton.YesNo,MessageBoxImage.Warning,
                    MessageBoxResult.No)==MessageBoxResult.Yes;
                w.ContentRendered+=delegate { if (sequence==0) Load(); };
                w.Closed+=delegate { Invalidate(); };
                w.ShowDialog();
            }

            internal void Invalidate()
            {
                if (closed) return;
                closed=true;
                ++sequence;
                rows.IsEnabled=refresh.IsEnabled=false;
                status.Text=L.Text("Selected screen unavailable");
            }

            Button ButtonFor(string caption)
            {
                return new Button { Style=(Style)ui.Window.FindResource(typeof(Button)),
                    Content=caption,Padding=new Thickness(12,7,12,7) };
            }

            bool Available()
            {
                return !closed && ui.RequestControl!=null && ui.c.Enabled && MonitorCommand.Enabled(ui.view,id);
            }

            internal void Load() { Submit(MonitorCommand.Refresh); }

            void Submit(MonitorCommand command)
            {
                if (busy || command==null) return;
                if (!Available()) { Invalidate(); return; }
                int request=++sequence;
                busy=true;
                status.Text=L.Text("Checking…");
                rows.IsEnabled=refresh.IsEnabled=false;
                ui.RequestControl(id,command,()=>request!=sequence,reply=>{
                    if (request!=sequence) return;
                    if (!Available()) { Invalidate(); return; }
                    busy=false;
                    rows.IsEnabled=refresh.IsEnabled=true;
                    rows.Children.Clear();
                    bool change=command.Code!=0;
                    if (reply==null || change!=reply.Confirmed) {
                        status.Text=change ? L.Text("Change not confirmed. Check the monitor and refresh.") :
                            L.Text("Could not access screens. Click Refresh.");
                        return;
                    }
                    if (reply.Contrast>=0) Level(reply,MonitorFeatures.Contrast,L.Text("Contrast"),reply.Contrast,reply.ContrastMax);
                    if (reply.Volume>=0) Level(reply,MonitorFeatures.Volume,L.Text("Volume"),reply.Volume,reply.VolumeMax);
                    if (reply.CanSwitch) Inputs(reply);
                    status.Text=rows.Children.Count==0 ? L.Text("No supported controls found. Check DDC/CI in the monitor menu.") :
                        change ? L.Text("Change confirmed.") : L.Text("Only controls reported by this monitor are available.");
                });
            }

            void Level(MonitorReply reply,byte code,string title,int raw,int max)
            {
                var row=new StackPanel();
                var header=new DockPanel();
                var value=Text("",14,true);
                value.Foreground=Color("#5A48C9");
                DockPanel.SetDock(value,Dock.Right);
                header.Children.Add(value);
                header.Children.Add(Text(title,14,true));
                row.Children.Add(header);
                var controls=new DockPanel { Margin=new Thickness(0,5,0,0) };
                var apply=ButtonFor(L.Text("Apply"));
                AutomationProperties.SetName(apply,L.Text("Apply")+" · "+title);
                apply.Margin=new Thickness(12,0,0,0);
                DockPanel.SetDock(apply,Dock.Right);
                controls.Children.Add(apply);
                var slider=new Slider {
                    Style=(Style)ui.Window.FindResource("Brightness"),
                    Minimum=code==MonitorFeatures.Volume?1:0, Maximum=max, Value=raw, TickFrequency=1,
                    IsSnapToTickEnabled=true, SmallChange=1, LargeChange=Math.Max(1,max/10)
                };
                AutomationProperties.SetName(slider,title);
                var track=new Grid();
                track.Children.Add(new Border { Height=6,Margin=new Thickness(9,0,9,0),CornerRadius=new CornerRadius(3),
                    Background=Color("#E2E5F0") });
                track.Children.Add(slider);
                controls.Children.Add(track);
                row.Children.Add(controls);
                rows.Children.Add(Row(row,true,12));
                Action changed=delegate {
                    int target=(int)Math.Round(slider.Value);
                    value.Text=Displays.Percent((uint)target,(uint)max)+" %";
                    value.ToolTip=target+" / "+max;
                    apply.IsEnabled=target!=raw;
                };
                slider.ValueChanged+=delegate { changed(); };
                apply.Click+=delegate { Submit(MonitorCommand.Change(code,(int)Math.Round(slider.Value),reply,false)); };
                changed();
            }

            void Inputs(MonitorReply reply)
            {
                var row=new StackPanel();
                row.Children.Add(Text(L.Text("Input source"),14,true));
                var controls=new DockPanel { Margin=new Thickness(0,5,0,0) };
                var apply=ButtonFor(L.Text("Switch input"));
                apply.Margin=new Thickness(12,0,0,0);
                apply.IsEnabled=false;
                DockPanel.SetDock(apply,Dock.Right);
                controls.Children.Add(apply);
                var box=new ComboBox { Style=(Style)ui.Window.FindResource(typeof(ComboBox)) };
                AutomationProperties.SetName(box,L.Text("Input source"));
                var ports=new List<int>();
                for (int code=15; code<=18; ++code) {
                    if ((MonitorFeatures.Port(code) & reply.Ports)==0) continue;
                    ports.Add(code);
                    box.Items.Add(MonitorFeatures.Name(code));
                }
                box.SelectedIndex=ports.IndexOf(reply.Input);
                box.PreviewMouseWheel+=delegate(object sender,MouseWheelEventArgs args) {
                    if (!box.IsDropDownOpen) args.Handled=true;
                };
                box.SelectionChanged+=delegate {
                    apply.IsEnabled=box.SelectedIndex>=0 && ports[box.SelectedIndex]!=reply.Input;
                };
                apply.Click+=delegate {
                    if (busy || !Available() || box.SelectedIndex<0 || Confirm==null) return;
                    int target=ports[box.SelectedIndex];
                    string change=MonitorFeatures.Name(reply.Input)+" → "+MonitorFeatures.Name(target);
                    if (target==reply.Input || !Confirm(change) || !Available()) return;
                    Submit(MonitorCommand.Change(MonitorFeatures.Input,target,reply,true));
                };
                controls.Children.Add(box);
                row.Children.Add(controls);
                rows.Children.Add(Row(row,true,12));
            }
        }
    }
}
