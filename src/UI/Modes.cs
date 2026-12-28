using System;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace LumaPair
{
    internal sealed partial class Interface
    {
        internal static string[] PresetNames
        {
            get { return new[] { L.Text("Night"), L.Text("Reading"), L.Text("Work"), L.Text("Day") }; }
        }
        readonly Button[] presetButtons = new Button[4], quickButtons = new Button[4];
        readonly string[] presetLabels = PresetNames;
        int highlightedPreset = -1;
        readonly DispatcherTimer modeClock = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        ComboBox timerMinutes, timerCap;
        Button timerToggle;
        TextBlock modeHint, timerHint;
        bool showingCountdown;

        static string ModePercent(int value) { return value + " %"; }
        static string ModeMinutes(int value)
        {
            return value >= 120 && value % 60 == 0 ? value / 60 + " " + L.Text("h") : value + " " + L.Text("min");
        }

        void BuildModes()
        {
            var page = Get<StackPanel>("Modes");
            var title = (Style)Window.FindResource("Title");
            var card = (Style)Window.FindResource("Card");
            var sub = (Style)Window.FindResource("Sub");
            var top=new DockPanel { LastChildFill=true };
            var automation=SceneAction(L.Text("Automation")+"  ▾",ToggleAutomation,true);
            automation.Margin=new Thickness(4,0,0,0);
            automation.Padding=new Thickness(12,3,12,3);
            automation.MinHeight=29;
            DockPanel.SetDock(automation,Dock.Right);
            Window.RegisterName("AutomationButton",automation);
            top.Children.Add(automation);
            top.Children.Add(new TextBlock { Text = L.Text("Quick presets"), Style = title });
            page.Children.Add(top);
            modeHint = new TextBlock { Style = sub, Margin = new Thickness(0,4,0,12) };
            page.Children.Add(modeHint);
            var grid = new Grid { Margin = new Thickness(6,15,6,15) };
            page.Children.Add(new Border { Style = card, Child = grid });
            var quickGrid = Get<Grid>("QuickPresets");
            string[] icons = { "\uE708", "\uE736", "\uE7F8", "\uE706" };
            string[] shades = { "#EEEBFF", "#E8F2FF", "#F7EAF8", "#FFF0DC" };
            string[] inks = { "#5141BB", "#265895", "#854392", "#A9410B" };
            for (int i = 0; i < presetLabels.Length; ++i) {
                int index = i;
                string name = presetLabels[i];
                grid.ColumnDefinitions.Add(new ColumnDefinition());
                var column = new StackPanel { Margin = new Thickness(9,0,9,0) };
                Grid.SetColumn(column, i);
                grid.Children.Add(column);
                var label = new StackPanel { Orientation = Orientation.Horizontal };
                label.Children.Add(new TextBlock {
                    FontFamily = new FontFamily("Segoe MDL2 Assets"), FontWeight = FontWeights.Normal,
                    Text = icons[i], FontSize = 17, Margin = new Thickness(0,1,8,0),
                    VerticalAlignment = VerticalAlignment.Center
                });
                label.Children.Add(new TextBlock { Text = name, VerticalAlignment = VerticalAlignment.Center });
                string shortcut = "Alt+" + (i + 1);
                string action = L.Text("Apply preset «") + name + "»";
                presetButtons[i] = new Button {
                    Content = label, Height = 43, Padding = new Thickness(3,0,3,0), FontSize = 14
                };
                quickButtons[i] = new Button {
                    Height = 34, Padding = new Thickness(3,0,3,0), FontSize = 13,
                    Margin = new Thickness(i == 0 ? 0 : 4,0,i == presetLabels.Length - 1 ? 0 : 4,0)
                };
                foreach (var button in new[] { presetButtons[i], quickButtons[i] }) {
                    button.Background = Color(shades[i]);
                    button.Foreground = Color(inks[i]);
                    AutomationProperties.SetName(button, action);
                    AutomationProperties.SetAcceleratorKey(button, shortcut);
                    button.Click += delegate { ApplyPreset(index); };
                }
                quickGrid.ColumnDefinitions.Add(new ColumnDefinition());
                Grid.SetColumn(quickButtons[i], i);
                quickGrid.Children.Add(quickButtons[i]);
                column.Children.Add(presetButtons[i]);
                var percent = Choice(L.Text("Brightness for preset «") + name + "»", Enumerable.Range(0,101),
                    c.Presets[i], ModePercent, n => { c.Presets[index] = n; UpdateModes(); }, 98);
                percent.Margin = new Thickness(0,9,0,0);
                column.Children.Add(percent);
            }

            var automationBody=new StackPanel { Visibility=Visibility.Collapsed };
            Window.RegisterName("AutomationBody",automationBody);
            page.Children.Add(automationBody);
            AutomationCard(automationBody);
            page.Children.Add(new TextBlock {
                Text = L.Text("Brightness controls"), Style = title, Margin = new Thickness(0,20,0,12)
            });
            var options = new StackPanel();
            Window.RegisterName("ModeOptions", options);
            page.Children.Add(new Border { Style = card, Child = options });
            int[] times = { 1,2,3,5,10,15,20,30,45,60,90,120,180,240 };
            var limits = Enumerable.Range(1,100);
            timerCap = Choice(L.Text("Timer brightness limit"), limits, c.TimerCap,
                ModePercent, n => c.TimerCap = n, 90);
            timerMinutes = Choice(L.Text("Timer duration"), times.Concat(new[] { 360,480,720,1440 }), c.TimerMinutes,
                ModeMinutes, n => c.TimerMinutes = n, 104);
            timerToggle = new Button { MinWidth = 104, Height = 35, Padding = new Thickness(9,4,9,4),
                VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4,0,0,0) };
            timerToggle.Click += delegate {
                // A click on a visible Cancel button must not restart an expiring timer.
                if (showingCountdown) c.TimerEnd = 0;
                else if (c.Enabled && !Conflict && view != null)
                    c.TimerEnd = DateTime.UtcNow.AddMinutes(c.TimerMinutes).Ticks;
                else return;
                UpdateModes();
                save(false);
            };
            var timerControls = LimitControls(timerCap, L.Text("for"), timerMinutes);
            timerControls.Children.Add(timerToggle);
            timerHint = new TextBlock { Style = sub };
            options.Children.Add(ModeRow("\uE823", L.Text("Brightness timer"), timerHint, timerControls, false));

            var idleCap = Choice(L.Text("Idle brightness limit"), limits, c.DimCap,
                ModePercent, n => c.DimCap = n, 90);
            var idleMinutes = Choice(L.Text("Time before dimming"), times, c.DimMinutes,
                ModeMinutes, n => c.DimMinutes = n, 104);
            Option("ModeOptions", "\uE706", L.Text("When idle"), L.Text("Until you move the mouse or press a key."),
                c.DimIdle, b => c.DimIdle = b, LimitControls(idleCap, L.Text("after"), idleMinutes));

            var step = Choice(L.Text("Brightness increment"), new[] { 1,2,3,4,5,10,15,20,25,50,100 },
                c.Step, ModePercent, n => c.Step = n, 90);
            options.Children.Add(ModeRow("\uE962", L.Text("Step size"),
                new TextBlock { Style = sub, Text = L.Text("For + and − keys and scrolling over the slider.") }, step, true));
            page.Children.Add(new TextBlock { Style = sub, Margin = new Thickness(2,11,2,0),
                Text = L.Text("When several limits apply, the lowest one wins.") });

            modeClock.Tick += delegate { UpdateCountdown(); };
            page.IsVisibleChanged += delegate { UpdateModes(); };
            // Dragging in manual mode updates the model without a full Render.
            Get<Slider>("Level").ValueChanged += delegate { if (!filling) HighlightPreset(); };
            UpdateModes();
        }

        static StackPanel LimitControls(ComboBox cap, string after, ComboBox duration)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            row.Children.Add(Text(L.Text("to"),13,false));
            row.Children.Add(cap);
            row.Children.Add(Text(after,13,false));
            row.Children.Add(duration);
            return row;
        }

        static Border ModeRow(string icon, string title, TextBlock hint, FrameworkElement controls, bool line)
        {
            var body = new DockPanel();
            body.Children.Add(Glyph(icon, true));
            DockPanel.SetDock(controls, Dock.Right);
            body.Children.Add(controls);
            var labels = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0,0,10,0) };
            var head = Text(title,14,true);
            head.TextWrapping = TextWrapping.Wrap;
            labels.Children.Add(head);
            labels.Children.Add(hint);
            body.Children.Add(labels);
            return Row(body, line, 13);
        }

        internal bool CanApplyMode()
        {
            return c.Enabled && !Conflict && view != null && view.Panels.Any(p => c.Linked.Contains(p.Id) &&
                !view.AwaitingWake(p.Id) && view.PowerReason(p.Id)==PowerEvent.None);
        }

        void HighlightPreset()
        {
            int match = c.Source == "manual" && c.Individual.Count == 0 ? Array.IndexOf(c.Presets, c.Manual) : -1;
            if (match >= 0 && match != Array.LastIndexOf(c.Presets, c.Manual)) match = -1;
            if (match == highlightedPreset) return;
            foreach (var buttons in new[] { presetButtons, quickButtons }) {
                if (highlightedPreset >= 0) {
                    buttons[highlightedPreset].ClearValue(Control.BorderBrushProperty);
                    buttons[highlightedPreset].ClearValue(Control.BorderThicknessProperty);
                }
                if (match >= 0) {
                    buttons[match].BorderBrush = buttons[match].Foreground;
                    buttons[match].BorderThickness = new Thickness(2);
                }
            }
            highlightedPreset = match;
        }

        void UpdateModes()
        {
            if (timerToggle == null) return;
            bool canApply = CanApplyMode();
            for (int i = 0; i < quickButtons.Length; ++i) {
                string percent = ModePercent(c.Presets[i]);
                string text = presetLabels[i] + "   " + percent;
                if (Object.Equals(quickButtons[i].Content, text)) continue;
                quickButtons[i].Content = text;
                AutomationProperties.SetName(quickButtons[i], AutomationProperties.GetName(presetButtons[i]) + ", " + percent);
            }
            foreach (var button in presetButtons.Concat(quickButtons)) {
                button.IsEnabled = canApply;
                button.Opacity = canApply ? 1 : .5;
            }
            HighlightPreset();
            modeHint.Text = Conflict ? L.Text("Presets and the timer are unavailable while MonitorOff controls brightness.") :
                !c.Enabled ? L.Text("Turn on LumaPair to apply presets and start the timer.") :
                view == null ? L.Text("Looking for screens…") :
                !canApply ? L.Text("Select screens in the Sync column on the Screens tab.") :
                L.Text("Set the brightness below each preset. Click a preset or press Alt+1–4 to apply it.");
            UpdateCountdown();
        }

        void UpdateCountdown()
        {
            long ticks = c.TimerEnd - DateTime.UtcNow.Ticks;
            showingCountdown = ticks > 0;
            timerCap.IsEnabled = timerMinutes.IsEnabled = !showingCountdown;
            timerToggle.IsEnabled = showingCountdown || (c.Enabled && !Conflict && view != null);
            timerToggle.Opacity = timerToggle.IsEnabled ? 1 : .5;
            timerToggle.Content = showingCountdown ? L.Text("Cancel") : L.Text("Start");
            if (showingCountdown) {
                long seconds = (ticks + TimeSpan.TicksPerSecond - 1) / TimeSpan.TicksPerSecond;
                string hours = seconds < 3600 ? "" : seconds / 3600 + " " + L.Text("h") + " ";
                timerHint.Text = L.Text("Time left") + " " + hours + seconds / 60 % 60 + " " + L.Text("min") + " " + (seconds % 60).ToString("00") + " " + L.Text("s");
            } else timerHint.Text = L.Text("Temporarily limit brightness.");
            // The engine tracks the UTC deadline independently, including in the tray.
            modeClock.IsEnabled = showingCountdown && Get<StackPanel>("Modes").IsVisible;
        }
    }
}
