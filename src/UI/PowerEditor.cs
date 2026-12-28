using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace LumaPair
{
    internal sealed partial class Interface
    {
        // Keep the checkbox as the master switch. Clearing it preserves the
        // selection so that re-enabling never silently changes the power mode.
        FrameworkElement PowerControls(Panel panel, CheckBox enabled, string label)
        {
            bool custom = c.PowerMode(panel.Id) != 0 || c.PowerEvents(panel.Id) != PowerEvent.All;
            string tip = L.Text("Power-off rules") + " · " + label;
            var edit = new Button {
                Content="\uE713", FontFamily=new FontFamily("Segoe MDL2 Assets"), FontSize=15,
                Width=26, Height=29, VerticalAlignment=VerticalAlignment.Center, Padding=new Thickness(0),
                ToolTip=tip, IsEnabled=enabled.IsEnabled, Foreground=Color(custom ? "#9A3D0D" : "#606880"),
                Background=custom ? Color("#FFF0DC") : Brushes.Transparent,
                BorderBrush=custom ? Color("#EEB273") : Brushes.Transparent
            };
            AutomationProperties.SetName(edit,tip);
            edit.Click += delegate { EditPower(panel,Window); };
            var line = new StackPanel { Orientation=Orientation.Horizontal };
            line.Children.Add(enabled);
            line.Children.Add(edit);
            return line;
        }

        internal void EditPower(Panel panel, Window owner)
        {
            if (panel == null || panel.BuiltIn || !Config.ValidId(panel.Id)) return;
            var dialog = new Window {
                Owner=owner, Icon=Window.Icon, FontFamily=Window.FontFamily,
                Language=Window.Language, FlowDirection=Window.FlowDirection,
                Title=L.Text("Power-off rules"), ShowInTaskbar=false, ResizeMode=ResizeMode.NoResize,
                WindowStartupLocation=WindowStartupLocation.CenterOwner, SizeToContent=SizeToContent.Height,
                Width=Math.Min(480,SystemParameters.WorkArea.Width-16),
                MaxHeight=Math.Max(150,SystemParameters.WorkArea.Height-16)
            };
            Theme.StyleWindow(dialog);
            dialog.Content = new ScrollViewer {
                Content=PowerEditor(panel,delegate { dialog.DialogResult = true; }),
                VerticalScrollBarVisibility=ScrollBarVisibility.Auto
            };
            dialog.ShowDialog();
        }

        // The dialog edits a draft. No power transition is possible until Save.
        internal FrameworkElement PowerEditor(Panel panel, Action close)
        {
            if (panel == null || panel.BuiltIn || !Config.ValidId(panel.Id))
                throw new ArgumentException("Expected an external display.","panel");
            string id = panel.Id;
            var form = new StackPanel { Background=Color("#FFFFFF") };
            var title = new DockPanel();
            title.Children.Add(Glyph("\uE7F4",true));
            var name = Text(DisplayName(panel),17,true);
            if (Window.FlowDirection == FlowDirection.RightToLeft && name.Text.Length > 0 && name.Text[0] < 128) {
                name.FlowDirection = FlowDirection.LeftToRight;
                name.TextAlignment = TextAlignment.Right;
            }
            name.TextWrapping = TextWrapping.Wrap;
            title.Children.Add(name);
            form.Children.Add(Row(title,false,13));
            var hint = Text(L.Text("Only rules enabled in Events apply. This monitor wakes when its last rule ends."),13,false);
            hint.TextWrapping = TextWrapping.Wrap;
            hint.Margin = new Thickness(19,0,19,12);
            form.Children.Add(hint);

            Action update = null;
            Func<string,bool,bool,OptionSwitch> option = (caption,initial,global) => {
                var box = new OptionSwitch { Style=(Style)Window.FindResource("Switch"), IsChecked=initial };
                AutomationProperties.SetName(box,caption);
                box.Click += delegate { update(); };
                var labels = new StackPanel { VerticalAlignment=VerticalAlignment.Center, Margin=new Thickness(0,0,8,0) };
                var head = Text(caption,14,true);
                head.TextWrapping = TextWrapping.Wrap;
                labels.Children.Add(head);
                if (!global) {
                    var note = Text(L.Text("Disabled in Events"),12,false);
                    AutomationProperties.SetHelpText(box,note.Text);
                    note.TextWrapping = TextWrapping.Wrap;
                    labels.Children.Add(note);
                }
                var action = new Button { Style=(Style)Window.FindResource("OptionAction"), Content=labels };
                AutomationProperties.SetName(action,caption);
                action.Click += delegate { box.Activate(); };
                box.IsEnabledChanged += delegate { action.IsEnabled=box.IsEnabled; labels.Opacity=box.IsEnabled ? 1 : .6; };
                var row = new DockPanel();
                DockPanel.SetDock(box,Dock.Right);
                row.Children.Add(box);
                row.Children.Add(action);
                form.Children.Add(Row(row,true,6));
                return box;
            };
            var enabled = option(L.Text("Power-off rules"),c.Blackout.Contains(id),true);
            enabled.Tag = "Master";
            var mask = c.PowerEvents(id);
            var lid = option(L.Text("When the lid closes"),(mask & PowerEvent.Lid)!=0,c.Lid);
            var locked = option(L.Text("When Windows locks"),(mask & PowerEvent.Lock)!=0,c.Lock);
            var idle = option(L.Text("When idle"),(mask & PowerEvent.Idle)!=0,c.Idle);
            Func<PowerEvent> selected = () => (lid.IsChecked==true ? PowerEvent.Lid : 0) |
                (locked.IsChecked==true ? PowerEvent.Lock : 0) | (idle.IsChecked==true ? PowerEvent.Idle : 0);

            var method = new ComboBox { Style=(Style)Window.FindResource(typeof(ComboBox)), Margin=new Thickness(0,8,0,8) };
            AutomationProperties.SetName(method,L.Text("Power management"));
            Func<string,string> format = text => Window.FlowDirection == FlowDirection.RightToLeft ?
                text.Replace("D6 = ","\u200ED6\u200E = \u200E") : text;
            method.Items.Add(format(L.Text("Use global setting") + (c.Deep ? "  ·  D6 = 5" : "  ·  D6 = 4")));
            method.Items.Add(format(L.Text("Standby") + "  ·  D6 = 4"));
            method.Items.Add(format(L.Text("Full power-off") + "  ·  D6 = 5"));
            int[] modes = {0,4,5};
            method.SelectedIndex = Array.IndexOf(modes,c.PowerMode(id));
            // Scrolling the dialog must not opt the monitor into full power-off.
            method.PreviewMouseWheel += delegate(object sender,MouseWheelEventArgs e) {
                if (method.IsDropDownOpen) return;
                e.Handled=true;
                var dialog = Window.GetWindow(method);
                var viewer = dialog == null ? null : dialog.Content as ScrollViewer;
                if (viewer != null) viewer.ScrollToVerticalOffset(viewer.VerticalOffset - e.Delta * .4);
            };
            var options = new StackPanel();
            options.Children.Add(Text(L.Text("Power management"),14,true));
            options.Children.Add(method);
            var warning = Text(format(deepNote),13,false);
            warning.TextWrapping = TextWrapping.Wrap;
            options.Children.Add(warning);
            form.Children.Add(Row(options,true,13));

            var bar = new StackPanel();
            var validation = Text(L.Text("Select at least one event."),13,false);
            validation.TextWrapping = TextWrapping.Wrap;
            validation.Foreground = Color("#A45219");
            validation.Margin = new Thickness(0,0,0,9);
            bar.Children.Add(validation);
            var controls = new WrapPanel { HorizontalAlignment=HorizontalAlignment.Right };
            var style = (Style)Window.FindResource(typeof(Button));
            var reset = new Button { Style=style, Content=L.Text("Reset to defaults") };
            var cancel = new Button { Style=style, Content=L.Text("Discard"), IsCancel=true };
            var submit = new Button { Style=style, Content=L.Text("Save"), IsDefault=true,
                Foreground=Color("#9A3D0D"), Background=Color("#FFF0DC") };
            foreach (var b in new[] {reset,cancel,submit}) {
                b.Margin = new Thickness(7,3,0,3);
                b.Padding = new Thickness(11,7,11,7);
                controls.Children.Add(b);
            }
            bar.Children.Add(controls);
            form.Children.Add(Row(bar,true,12));
            update = delegate {
                bool active = enabled.IsChecked == true;
                lid.IsEnabled = locked.IsEnabled = idle.IsEnabled = method.IsEnabled = active;
                bool valid = !active || selected() != PowerEvent.None;
                validation.Visibility = valid ? Visibility.Collapsed : Visibility.Visible;
                submit.IsEnabled = valid;
                submit.Opacity = valid ? 1 : .5;
            };
            reset.Click += delegate {
                lid.IsChecked=locked.IsChecked=idle.IsChecked=true;
                method.SelectedIndex=0;
                update();
            };
            submit.Click += delegate {
                bool active = enabled.IsChecked == true;
                PowerEvent events = selected();
                if (method.SelectedIndex < 0 || method.SelectedIndex >= modes.Length ||
                    (active && events == PowerEvent.None)) return;
                if (active) c.Blackout.Add(id);
                else c.Blackout.Remove(id);
                c.SetPower(id,events == PowerEvent.None ? mask : events,modes[method.SelectedIndex]);
                rowKey = "";
                if (view != null) Render(view);
                save(false);
                close();
            };
            update();
            return form;
        }
    }
}
