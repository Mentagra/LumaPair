using System;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;

namespace LumaPair
{
    internal sealed partial class Interface
    {
        internal static readonly int[] PauseMinutes = { 5, 15, 30, 60, 120 };
        readonly DispatcherTimer pauseTimer = new DispatcherTimer();
        readonly Func<bool,string> configureKeys;
        internal Func<bool> KeysRegistered;
        bool keysRequested, editingKeys;
        string keyError = "";
        ShortcutSet displayedKeys;
        bool displayedActive;
        string keySummary;
        TextBlock keyHint;
        CheckBox keySwitch;

        void BuildActions()
        {
            var pause = Get<Button>("Pause");
            var menu = new ContextMenu { PlacementTarget = pause, Placement = PlacementMode.Top };
            menu.Background = Color("#FFFFFF");
            menu.BorderBrush = Color("#DBDCEE");
            foreach (int n in PauseMinutes) {
                int minutes = n;
                var item = new MenuItem { Style=(Style)Window.FindResource("PauseItem"), Header = Duration(minutes), Padding = new Thickness(9,5,14,5) };
                item.Click += delegate { PauseFor(minutes); };
                menu.Items.Add(item);
            }
            pause.Click += delegate {
                if (!c.Enabled) Toggle();
                else menu.IsOpen = true;
            };
            Get<Button>("ReturnSource").Click += delegate { ReturnToSource(); };
            pauseTimer.Tick += delegate { CheckPause(DateTime.UtcNow.Ticks); };
            Window.Activated += delegate { CheckPause(DateTime.UtcNow.Ticks); };
            Window.Closed += delegate { pauseTimer.Stop(); modeClock.Stop(); };
            ScheduleResume();

            keySwitch = Switch(c.Hotkeys, L.Text("Enable global shortcuts"), b => {
                c.Hotkeys = b;
                keyError = "";
                UpdateKeys();
            });
            keyHint = new TextBlock { Style = (Style)Window.FindResource("Sub") };
            keySwitch.ToolTip = L.Text("On some keyboard layouts these shortcuts may conflict with AltGr.");
            var edit = new Button { Content = L.Text("Customize"), Margin = new Thickness(0,0,14,0) };
            AutomationProperties.SetName(edit,L.Text("Global shortcuts") + " · " + L.Text("Customize"));
            edit.Click += delegate { EditShortcuts(); };
            var actions = new StackPanel { Orientation=Orientation.Horizontal, VerticalAlignment=VerticalAlignment.Center };
            actions.Children.Add(edit);
            actions.Children.Add(keySwitch);
            Get<StackPanel>("ModeOptions").Children.Add(ModeRow("\uE765", L.Text("Global shortcuts"), keyHint, actions, true));
        }

        bool CanRegisterKeys()
        {
            return c.Hotkeys && QuickAvailable;
        }

        string ShortcutSummary()
        {
            if (c.Shortcuts == ShortcutSet.Default)
                return L.Text("Ctrl+Alt+PgUp / PgDn for brightness. Ctrl+Alt+1–4 for presets.");
            return "↑ " + ShortcutSet.Name(c.Shortcuts[0]) + "    ↓ " + ShortcutSet.Name(c.Shortcuts[1]) + "\n" +
                String.Join("   ·   ",presetLabels.Select((label,i) => label + "  " + ShortcutSet.Name(c.Shortcuts[i+2])));
        }

        void ShortcutHints()
        {
            if (displayedKeys == c.Shortcuts && displayedActive == keysRequested) return;
            displayedKeys = c.Shortcuts;
            displayedActive = keysRequested;
            keySummary = ShortcutSummary();
            for (int i=0; i<presetLabels.Length; ++i) {
                string hint = AutomationProperties.GetName(presetButtons[i]) + "  ·  " +
                    AutomationProperties.GetAcceleratorKey(presetButtons[i]);
                if (keysRequested) hint += "  ·  " + ShortcutSet.Name(c.Shortcuts[i+2]);
                presetButtons[i].ToolTip = quickButtons[i].ToolTip = hint;
            }
        }

        internal void RetryKeys()
        {
            keysRequested = false;
            UpdateKeys();
        }

        void UpdateKeys()
        {
            if (keyHint == null) return;
            bool requested = !editingKeys && CanRegisterKeys();
            // A lost message window invalidates the whole group even if the
            // user preference and screen availability have not changed.
            if (requested != keysRequested || (requested && KeysRegistered!=null && !KeysRegistered())) {
                keysRequested = requested;
                keyError = configureKeys == null ? "" : configureKeys(requested);
                if (requested && !String.IsNullOrEmpty(keyError)) {
                    // A failed registration rolled the entire set back. Keep the switch truthful.
                    keySwitch.IsChecked = keysRequested = c.Hotkeys = false;
                    save(false);
                }
            }
            ShortcutHints();
            keyHint.Text = !String.IsNullOrEmpty(keyError) ? keyError :
                c.Hotkeys && !requested ? L.Text("Shortcuts are released while screen control is unavailable.") :
                keySummary;
            keyHint.Foreground = Color(String.IsNullOrEmpty(keyError) ? "#606880" : "#A45219");
        }

        internal static string Duration(int minutes)
        {
            return minutes == 60 ? L.Text("1 hour") : minutes == 120 ? L.Text("2 hours") : minutes + " " + L.Text("min");
        }

        internal string PauseLabel()
        {
            if (c.PauseEnd <= 0) return L.Text("Paused until you resume");
            var end = new DateTime(c.PauseEnd, DateTimeKind.Utc).ToLocalTime();
            return L.Text("Paused until") + " " + end.ToString("HH:mm", CultureInfo.InvariantCulture);
        }

        internal void PauseFor(int minutes)
        {
            if (Conflict || !c.Enabled || !PauseMinutes.Contains(minutes)) return;
            c.PauseFor(minutes, DateTime.UtcNow.Ticks);
            ApplyPauseState();
        }

        void ScheduleResume()
        {
            pauseTimer.Stop();
            if (c.Enabled || c.PauseEnd <= 0) return;
            // Recheck the absolute deadline after sleep, clock changes and while hidden in the tray.
            long remaining = c.PauseEnd - DateTime.UtcNow.Ticks;
            pauseTimer.Interval = TimeSpan.FromTicks(Math.Max(TimeSpan.TicksPerMillisecond * 25,
                Math.Min(TimeSpan.TicksPerSecond * 15, remaining)));
            pauseTimer.Start();
        }

        internal void CheckPause(long now)
        {
            if (c.ResumeIfDue(now)) ApplyPauseState();
            else ScheduleResume();
        }

        void ApplyPauseState()
        {
            ScheduleResume();
            if (view != null) Render(view);
            else Label();
            save(c.Enabled);
        }

        int CurrentLevel()
        {
            if (view!=null && view.Automatic && c.FollowRules) return view.Level;
            if (c.Source == "manual") return c.Manual;
            if (view == null) return -1;
            string id = view.ActiveSource(c);
            if (id == null) return -1;
            Panel source = view.Panels.Find(p => p.Usable && p.Id == id);
            return source == null ? -1 : source.Percent;
        }

        void ChooseSource(string value)
        {
            if (value == c.Source) return;
            ManualOverride();
            c.ClearIndividual();
            if (value == "manual") {
                c.LastSource = c.Source;
                int level = CurrentLevel();
                if (level >= 0) c.Manual = level;
            }
            c.Source = value;
            if (view != null) Render(view);
            save(true);
        }

        Panel PreviousSource()
        {
            if (view == null || c.Source != "manual") return null;
            if (c.LastSource == Config.Adaptive) return view.Panels.FirstOrDefault(CanAdjust);
            if (c.LastSource != "auto") return view.Panels.Find(p => p.Id == c.LastSource && view.Live(p));
            var candidates = view.Panels.Where(p => p.BuiltIn && view.Live(p)).Take(2).ToArray();
            return candidates.Length == 1 ? candidates[0] : null;
        }

        internal bool CanReturn { get { return PreviousSource() != null; } }

        internal void ReturnToSource()
        {
            if (CanReturn) ChooseSource(c.LastSource);
        }

        void UpdateActions()
        {
            UpdateKeys();
            var pause = Get<Button>("Pause");
            pause.Tag = c.Enabled ? "Menu" : "Resume";
            pause.Content = c.Enabled ? L.Text("Set pause duration") : L.Text("Resume");
            pause.ToolTip = c.Enabled ? L.Text("Pause control for the selected time") : L.Text("Resume control now");
            pause.Visibility = Conflict ? Visibility.Collapsed : Visibility.Visible;
            var source = PreviousSource();
            var back = Get<Button>("ReturnSource");
            back.Visibility = source == null ? Visibility.Collapsed : Visibility.Visible;
            if (source != null) back.ToolTip = c.LastSource == Config.Adaptive ? L.Text("Last screen adjusted") :
                L.Text("Follow screen «") + DisplayName(source) + "»";
        }

        string DisplayName(Panel panel)
        {
            string alias = c.Alias(panel.Id);
            return alias.Length == 0 ? L.Device(panel.Name) : alias;
        }

        FrameworkElement NameControl(Panel panel, string displayName)
        {
            var title = Text(displayName,14,true);
            if (L.Current == "ar" && displayName.Length > 0 && displayName[0] < 128)
                title.FlowDirection = FlowDirection.LeftToRight;
            title.TextTrimming = TextTrimming.CharacterEllipsis;
            if (!Config.ValidId(panel.Id)) return title;
            var edit = new Button {
                Style = (Style)Window.FindResource("Rename"), Content = title,
                ToolTip = L.Text("Rename in LumaPair ·") + " " + L.Device(panel.Name) + " · " + L.Message(panel.Connection)
            };
            AutomationProperties.SetName(edit,L.Text("Rename screen «") + displayName + "»");
            edit.Click += delegate {
                var dialog = new Window {
                    Owner=Window, Language=Window.Language, FlowDirection=Window.FlowDirection, Icon=Window.Icon, Title=L.Text("Screen name"), ShowInTaskbar=false,
                    FontFamily=Window.FontFamily, ResizeMode=ResizeMode.NoResize,
                    WindowStartupLocation=WindowStartupLocation.CenterOwner, SizeToContent=SizeToContent.WidthAndHeight
                };
                dialog.Content = NameEditor(panel, delegate { dialog.DialogResult = true; });
                Theme.StyleWindow(dialog);
                dialog.ShowDialog();
            };
            return edit;
        }

        internal Border NameEditor(Panel panel, Action close)
        {
            var parent = new StackPanel();
            var heading = Text(L.Device(panel.Name) + "   ·   " + L.Message(panel.Connection),16,true);
            heading.TextWrapping = TextWrapping.Wrap;
            parent.Children.Add(heading);
            var field = new TextBox {
                Style=(Style)Window.FindResource(typeof(TextBox)), MaxLength=32, Text=c.Alias(panel.Id), FontSize=15, Padding=new Thickness(9,6,9,6),
                Margin=new Thickness(0,13,0,4), BorderBrush=Color("#7764D8"), CaretBrush=Color("#5344B4")
            };
            AutomationProperties.SetName(field,L.Text("Screen name in LumaPair"));
            field.Loaded += delegate { field.Focus(); field.SelectAll(); };
            parent.Children.Add(field);
            parent.Children.Add(new TextBlock { Style=(Style)Window.FindResource("Sub"),
                Text=L.Text("Up to 32 characters. Clear the field to restore the original name. This only changes the name in LumaPair.") });
            var actions = new StackPanel { Orientation=Orientation.Horizontal, HorizontalAlignment=HorizontalAlignment.Right,
                Margin=new Thickness(0,18,0,0) };
            var style = (Style)Window.FindResource(typeof(Button));
            actions.Children.Add(new Button { Style=style, Content=L.Text("Discard"), IsCancel=true });
            var submit = new Button { Style=style, Content=L.Text("Save"), Margin=new Thickness(9,0,0,0), IsDefault=true,
                Foreground=Color("#9A3D0D"), Background=Color("#FFF0DC") };
            submit.Click += delegate {
                string before = c.Alias(panel.Id);
                c.SetAlias(panel.Id, field.Text);
                if (before != c.Alias(panel.Id)) {
                    rowKey = choiceKey = "";
                    if (view != null) Render(view);
                    save(false);
                }
                close();
            };
            actions.Children.Add(submit);
            parent.Children.Add(actions);
            return new Border { Background=Color("#FFFFFF"), Width=394,
                Padding=new Thickness(22,20,22,18), Child=parent };
        }
    }
}
