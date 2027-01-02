using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;

namespace LumaPair
{
    internal sealed partial class Interface
    {
        static readonly string[] Sections = { "Screens", "Modes", "Events", "App" };
        internal readonly Window Window;
        readonly Config c;
        readonly Action<bool> save;
        readonly List<string> choices = new List<string>();
        readonly Dictionary<string,TextBlock> levels = new Dictionary<string,TextBlock>();
        readonly Dictionary<string,TextBlock> calculations = new Dictionary<string,TextBlock>();
        readonly List<Action> updates = new List<Action>();
        readonly string deepNote = L.Text("If a monitor wakes up by itself, use D6 = 5 instead of D6 = 4. You may need its power button to turn it back on.");
        const string Contact = "anton.tsu@gmail.com";
        static readonly string VersionText = UpdateCheck.DisplayVersion;
        bool filling;
        long initialDesktopUntil;
        View view;
        internal View LastView { get { return view; } }
        internal Action LanguageChanged, ThemeChanged;
        internal string ActivePage { get; private set; }
        string rowKey = "", choiceKey = "";
        internal bool Conflict { get { return view != null && view.Conflict; } }
        internal T Get<T>(string name) where T : FrameworkElement { return (T)Window.FindName(name); }

        internal static Brush Color(string value)
        {
            return Theme.Brush(value);
        }

        internal Interface(Config config, bool? startup, Action<bool> save, Func<bool,bool> setStartup, Action exit,
            Func<bool,string> configureKeys = null, bool service = false)
        {
            c = config;
            this.save = save;
            updates.Add(RefreshCalculations);
            this.configureKeys = configureKeys;
            using (Stream raw = Assembly.GetExecutingAssembly().GetManifestResourceStream("ui"))
            using (var input = new GZipStream(raw, CompressionMode.Decompress))
                Window = L.ReadWindow(input);
            Theme.StyleWindow(Window);
            Rect area = SystemParameters.WorkArea;
            if (area.Height > 12) Window.Height = Math.Min(Window.Height,area.Height - 12);
            if (area.Width > 12) Window.Width = Math.Min(Window.Width,area.Width - 12);
            using (var img = System.Drawing.Icon.ExtractAssociatedIcon(Assembly.GetExecutingAssembly().Location)) {
                var mark = Imaging.CreateBitmapSourceFromHIcon(img.Handle,Int32Rect.Empty,
                    System.Windows.Media.Imaging.BitmapSizeOptions.FromEmptyOptions());
                mark.Freeze();
                Get<Image>("Mark").Source = mark;
                Window.Icon = mark;
            }
            var tabs = Sections.Select(name => Get<RadioButton>(name+"Tab")).ToArray();
            var icons = tabs.Select(t => t.Tag).ToArray();
            Get<DockPanel>("Root").SizeChanged += delegate(object sender,SizeChangedEventArgs e) {
                Get<TextBlock>("Brand").Visibility = e.NewSize.Width < 758 ? Visibility.Collapsed : Visibility.Visible;
                for (int i=0; i<tabs.Length; i++)
                    tabs[i].Tag = e.NewSize.Width < 720 ? null : icons[i];
            };
            Window.KeyDown += delegate(object sender,KeyEventArgs e) {
                Key key = e.Key == Key.System ? e.SystemKey : e.Key;
                var mods = Keyboard.Modifiers;
                if (key == Key.F1) Help();
                else if (key == Key.F5) save(true);
                else if (mods == ModifierKeys.Control && key >= Key.D1 && key <= Key.D4)
                    Show(Sections[key - Key.D1]);
                else if (mods == ModifierKeys.Alt && key >= Key.D1 && key <= Key.D4)
                    ApplyPreset(key - Key.D1);
                else if ((mods == ModifierKeys.None || mods == ModifierKeys.Shift) &&
                         (key == Key.OemPlus || key == Key.Add || key == Key.OemMinus || key == Key.Subtract)) {
                    var combo = Keyboard.FocusedElement as ComboBox;
                    if (combo != null && combo.IsDropDownOpen) return;
                    Adjust(key == Key.OemPlus || key == Key.Add ? 1 : -1);
                }
                else return;
                e.Handled = true;
            };
            foreach (string section in Sections) {
                string current = section;
                Get<RadioButton>(current + "Tab").Checked += delegate { Show(current); };
            }
            Get<Button>("Refresh").Click += delegate {
                Get<TextBlock>("Status").Text = L.Text("Refreshing screens…");
                save(true);
            };
            Get<Button>("Exit").Click += delegate { exit(); };
            Get<Button>("OpenMap").Click += delegate { Inspect(null,false); };
            Get<Button>("Diagnose").Click += delegate { Inspect(null,true); };
            Get<Button>("SelectMonitors").Click += delegate {
                Show("Screens");
                Get<ScrollViewer>("Page").ScrollToEnd();
            };
            Get<Button>("Help").Click += delegate { Help(); };
            Get<TextBlock>("Version").Text = "LumaPair   " + VersionText + "   ·   Windows x64";
            Get<Button>("About").Click += delegate {
                var dialog = new Window {
                    Owner=Window, Language=Window.Language, FlowDirection=Window.FlowDirection, Title = L.Text("About"), Icon = Window.Icon, Content = AboutContent(),
                    WindowStartupLocation = WindowStartupLocation.CenterOwner, ResizeMode = ResizeMode.NoResize,
                    FontFamily = Window.FontFamily, SizeToContent = SizeToContent.WidthAndHeight,
                    ShowInTaskbar = false
                };
                Theme.StyleWindow(dialog);
                dialog.ShowDialog();
            };
            Get<CheckBox>("Enabled").Click += delegate { Toggle(); };
            Get<Button>("Decrease").Click += delegate { Adjust(-1); };
            Get<Button>("Increase").Click += delegate { Adjust(1); };
            Get<Slider>("Level").PreviewMouseLeftButtonDown += delegate { initialDesktopUntil=0; };
            Get<Slider>("Level").ValueChanged += delegate {
                Slider slider = Get<Slider>("Level");
                if (filling || view == null || !slider.IsEnabled) return;
                SetManualLevel((int)Math.Round(slider.Value));
            };
            Get<Slider>("Level").PreviewMouseWheel += delegate(object sender,MouseWheelEventArgs e) {
                if (e.Delta == 0 || Keyboard.Modifiers != ModifierKeys.None) return;
                Adjust(Math.Sign(e.Delta));
                e.Handled = true;
            };
            Get<ComboBox>("Source").SelectionChanged += delegate {
                var box = Get<ComboBox>("Source");
                if (filling || box.SelectedIndex < 0) return;
                string value = choices[box.SelectedIndex];
                ChooseSource(value);
            };
            var picker = Get<ComboBox>("LanguageChoice");
            picker.Items.Add(L.Text("Use Windows language"));
            foreach (var name in L.Names) picker.Items.Add(name);
            picker.SelectedIndex = Array.IndexOf(L.Codes,c.Language) + 1;
            var theme = Get<ComboBox>("ThemeChoice");
            theme.Items.Add(L.Text("Match Windows"));
            theme.Items.Add(L.Text("Light"));
            theme.Items.Add(L.Text("Dark"));
            theme.SelectedIndex = c.ThemeChoice;
            theme.IsEnabled = !Theme.HighContrast;
            if (Theme.HighContrast) {
                theme.Opacity = 1;
                theme.Items.Add(L.Text("High contrast"));
                theme.SelectedIndex = 3;
            }
            theme.SelectionChanged += delegate {
                if (theme.SelectedIndex < 0 || theme.SelectedIndex > 2 || theme.SelectedIndex == c.ThemeChoice) return;
                c.ThemeChoice = theme.SelectedIndex;
                if (ThemeChanged != null) ThemeChanged();
            };
            Get<DockPanel>("Preferences").SizeChanged += delegate(object sender,SizeChangedEventArgs e) {
                Get<TextBlock>("AppTitle").Visibility = e.NewSize.Width < 705 ? Visibility.Collapsed : Visibility.Visible;
            };
            MouseWheelEventHandler scroll = delegate(object sender, MouseWheelEventArgs e) {
                if (((ComboBox)sender).IsDropDownOpen) return;
                e.Handled = true;
                var page = Get<ScrollViewer>("Page");
                page.ScrollToVerticalOffset(page.VerticalOffset - e.Delta * .4);
            };
            picker.PreviewMouseWheel += scroll;
            theme.PreviewMouseWheel += scroll;
            KeyEventHandler select = delegate(object sender, KeyEventArgs e) {
                var field = (ComboBox)sender;
                if (!field.IsDropDownOpen && (e.Key == Key.Up || e.Key == Key.Down)) {
                    field.IsDropDownOpen = true;
                    e.Handled = true;
                }
            };
            picker.PreviewKeyDown += select;
            theme.PreviewKeyDown += select;
            picker.SelectionChanged += delegate {
                if (picker.SelectedIndex < 0) return;
                string next = picker.SelectedIndex == 0 ? "system" : L.Codes[picker.SelectedIndex-1];
                if (c.Language == next) return;
                c.Language = next;
                if (LanguageChanged != null) LanguageChanged();
            };
            BuildOptions(startup, setStartup, service);
            BuildFiles();
            BuildModes();
            BuildActions();
            Show("Screens");
            Label();
        }

        internal void Show(string name)
        {
            ActivePage = name;
            foreach (string section in Sections)
                Get<StackPanel>(section).Visibility = section == name ? Visibility.Visible : Visibility.Collapsed;
            Get<RadioButton>(name + "Tab").IsChecked = true;
            Get<ScrollViewer>("Page").ScrollToHome();
        }

        internal void Toggle()
        {
            if (!c.Enabled && Conflict) return;
            c.Enabled = !c.Enabled;
            c.PauseEnd = 0;
            ApplyPauseState();
        }

        internal void ApplyPreset(int index)
        {
            if (index >= 0 && index < c.Presets.Length && CanApplyMode()) SetManualLevel(c.Presets[index]);
        }

        internal void Adjust(int direction)
        {
            if (!CanApplyMode()) return;
            int level = CurrentLevel();
            if (level >= 0) SetManualLevel(Math.Max(0, Math.Min(100, level + direction * c.Step)));
        }

        void SetManualLevel(int level)
        {
            ManualOverride();
            c.ClearIndividual();
            bool switched = c.Source != "manual";
            if (switched) c.LastSource = c.Source;
            c.Manual = level;
            c.Source = "manual";
            Get<TextBlock>("Value").Text = level + " %";
            if (switched || Get<Slider>("Level").Value != level) Render(view);
            else RefreshCalculations();
            save(false);
            if (view!=null && view.JournalUnavailable && ManualRequested!=null) ManualRequested();
        }

        void Label()
        {
            var toggle = Get<CheckBox>("Enabled");
            toggle.IsEnabled = !Conflict || c.Enabled;
            toggle.IsChecked = c.Enabled;
            Get<TextBlock>("OnLabel").Text = Conflict ? L.Text("Waiting") : c.Enabled ? L.Text("On") : L.Text("Paused");
            var slider = Get<Slider>("Level");
            bool any = view != null && view.Panels.Any(p => c.Linked.Contains(p.Id) &&
                !view.AwaitingWake(p.Id) && view.PowerReason(p.Id)==PowerEvent.None);
            slider.IsEnabled = c.Enabled && !Conflict && any;
            slider.Opacity = slider.IsEnabled ? 1.0 : 0.45;
            slider.ToolTip = Conflict ? L.Text("MonitorOff is controlling brightness") :
                !c.Enabled ? L.Text("Turn on the switch at the top right first") :
                !any ? L.Text("Select screens in the Sync column") :
                L.Text("Drag the slider or scroll over it to switch to manual control");
            var decrease = Get<Button>("Decrease");
            var increase = Get<Button>("Increase");
            decrease.IsEnabled = increase.IsEnabled = slider.IsEnabled && CurrentLevel() >= 0;
            decrease.ToolTip = decrease.IsEnabled ? L.Text("Decrease brightness by one step") + "  ·  −" + c.Step + " %" : slider.ToolTip;
            increase.ToolTip = increase.IsEnabled ? L.Text("Increase brightness by one step") + "  ·  +" + c.Step + " %" : slider.ToolTip;
            UpdateModes();
            UpdateActions();
            if (keysRequested && increase.IsEnabled) {
                increase.ToolTip += "  ·  " + ShortcutSet.Name(c.Shortcuts[0]);
                decrease.ToolTip += "  ·  " + ShortcutSet.Name(c.Shortcuts[1]);
            }
        }

        sealed class OptionSwitch : CheckBox
        {
            internal void Activate() { if (IsEnabled) OnClick(); }
        }

        OptionSwitch Switch(bool initial, string tip, Action<bool> update)
        {
            var box = new OptionSwitch { Style = (Style)Window.FindResource("Switch"), IsChecked = initial,
                ToolTip = tip, HorizontalAlignment = HorizontalAlignment.Center };
            AutomationProperties.SetName(box,tip);
            box.Click += delegate {
                update(box.IsChecked == true);
                foreach (var change in updates) change();
                save(false);
            };
            return box;
        }
        static TextBlock Text(string str, double size, bool bold)
        {
            return new TextBlock { Text = str, FontSize = size, FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal,
                VerticalAlignment = VerticalAlignment.Center, Foreground = Color(bold ? "#232840" : "#606880") };
        }

        static Border Glyph(string icon, bool accent)
        {
            var t = Text(icon,19,false);
            t.FontFamily = new FontFamily("Segoe MDL2 Assets");
            t.HorizontalAlignment = HorizontalAlignment.Center;
            t.Foreground = Color(accent ? "#5A48C9" : "#566588");
            return new Border { Width=38, Height=38, CornerRadius = new CornerRadius(10), Child=t,
                Margin=new Thickness(0,0,14,0), VerticalAlignment=VerticalAlignment.Center,
                Background=Color(accent ? "#EFECFF" : "#F0F3FA") };
        }
        static Border Row(FrameworkElement body, bool line, double pad)
        {
            return new Border { BorderBrush=Color("#EBECF4"), BorderThickness = new Thickness(0,line ? 1 : 0,0,0),
                Padding = new Thickness(19,pad,16,pad), Child=body };
        }

        ComboBox Choice(string name, IEnumerable<int> values, int initial, Func<int,string> label, Action<int> onChange, int width)
        {
            var options = values.Distinct().ToList();
            if (!options.Contains(initial)) { options.Add(initial); options.Sort(); }
            var box = new ComboBox { Width=width, Margin=new Thickness(6,0,8,0), ToolTip=name };
            AutomationProperties.SetName(box,name);
            foreach (var n in options) box.Items.Add(label(n));
            box.SelectedIndex = options.IndexOf(initial);
            box.SelectionChanged += delegate {
                if (box.SelectedIndex == -1) return;
                int previousStep = c.Step;
                onChange(options[box.SelectedIndex]);
                if (c.Step != previousStep) Label();
                foreach (var change in updates) change();
                save(false);
            };
            return box;
        }

        CheckBox Option(string group, string icon, string title, string description, bool initial,
                    Action<bool> change, FrameworkElement extra = null)
        {
            var parent = Get<StackPanel>(group);
            var row = new DockPanel();
            var sw = Switch(initial,title, change);
            DockPanel.SetDock(sw,Dock.Right);
            row.Children.Add(sw);
            if (extra != null) { DockPanel.SetDock(extra,Dock.Right); row.Children.Add(extra); }
            var stack = new StackPanel { VerticalAlignment=VerticalAlignment.Center, Margin=new Thickness(0,0,10,0) };
            var head = Text(title,14,true);
            head.TextWrapping = TextWrapping.Wrap;
            stack.Children.Add(head);
            if (!String.IsNullOrEmpty(description)) {
                var sub = new TextBlock { Text=description, Style=(Style)Window.FindResource("Sub") };
                stack.Children.Add(sub);
            }
            var label = new DockPanel();
            label.Children.Add(Glyph(icon,true));
            label.Children.Add(stack);
            var action = new Button { Style=(Style)Window.FindResource("OptionAction"), Content=label };
            AutomationProperties.SetName(action,title);
            action.Click += delegate { sw.Activate(); };
            sw.IsEnabledChanged += delegate { action.IsEnabled=sw.IsEnabled; };
            row.Children.Add(action);
            parent.Children.Add(Row(row,parent.Children.Count != 0,
                group == "StartupRules" || group == "PowerRules" ? 11 : 13));
            return sw;
        }

        void ServiceStatus()
        {
            var row = new DockPanel();
            row.Children.Add(Glyph("\uE713",true));
            var details = new StackPanel { VerticalAlignment=VerticalAlignment.Center };
            details.Children.Add(Text(L.Text("Windows service"),14,true));
            var status = new TextBlock { Name="ServiceStatus", Style=(Style)Window.FindResource("Sub") };
            details.Children.Add(status);
            row.Children.Add(details);
            Get<StackPanel>("StartupRules").Children.Add(Row(row,false,11));
            var normal = status.Foreground;
            var warning = Color("#AA4708");
            updates.Add(delegate {
                status.Text = view == null ? L.Text("Connecting…") : view.Service ?
                    L.Text("Settings sent. The agent starts at sign-in.") :
                    L.Text("Service unavailable. The app applies the rules.");
                status.Foreground = view != null && !view.Service ? warning : normal;
            });
        }

        void BuildOptions(bool? startup, Func<bool,bool> setStartup, bool service)
        {
            Option("OffRules","\uE7F8",L.Text("When the lid closes"),L.Text("On AC and battery power by default."),c.Lid,b => c.Lid=b);
            Option("OffRules","\uE72E",L.Text("When Windows locks"),L.Text("Until you unlock the computer."),c.Lock,b => c.Lock=b);
            var idle = Choice(L.Text("Idle time"),new[] {1,2,3,5,10,15,20,30,45,60,90,120},c.Minutes,
                n => n+" " + L.Text("min"),n => c.Minutes=n,104);
            Option("OffRules","\uE823",L.Text("When idle"),L.Text("Until you move the mouse or press a key."),c.Idle,b => c.Idle=b,idle);
            int[] levels = Enumerable.Range(1,20).Select(n=>n*5).ToArray();
            var cap = Choice(L.Text("Battery limit"),levels,c.BatteryCap,n=>n+" %",n => c.BatteryCap=n,90);
            Option("Caps","\uE850",L.Text("On battery power"),L.Text("Keep brightness at or below this level."),c.Battery,b=>c.Battery=b,cap);
            var period = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment=VerticalAlignment.Center };
            Func<int,string> hour = n => n.ToString("00",CultureInfo.InvariantCulture)+":00";
            period.Children.Add(Choice(L.Text("Start time"),Enumerable.Range(0,24),c.Start,hour,n=>c.Start=n,81));
            period.Children.Add(Text("–",14,false));
            period.Children.Add(Choice(L.Text("End time"),Enumerable.Range(0,24),c.End,hour,n=>c.End=n,81));
            period.Children.Add(Choice(L.Text("Scheduled limit"),levels,c.NightCap,n=>n+" %",n=>c.NightCap=n,84));
            Option("Caps","\uE708",L.Text("On a schedule"),L.Text("Local time"),c.Night,b=>c.Night=b,period);
            if (service) ServiceStatus();
            else {
                CheckBox launch = null;
                launch = Option("StartupRules","\uE768",L.Text("Start with Windows"),
                    startup.HasValue ? L.Text("Start in the system tray when you sign in.") : L.Text("Windows restricted access to startup settings."),
                    startup == true,b => { if (!setStartup(b)) launch.IsChecked = !b; });
                launch.IsEnabled = startup.HasValue;
            }
            Option("StartupRules","\uE896",L.Text("Close to the system tray"),L.Text("Right-click the tray icon for the full menu."),c.ToTray,b=>c.ToTray=b,TraySettingsButton());
            Option("PowerRules","\uE7F8",L.Text("Turn off monitors on battery too"),L.Text("Extends the lid rule. Windows sleep settings take priority."),c.BatteryLid,b=>c.BatteryLid=b);
            Option("PowerRules","\uE945",L.Text("Stay awake with the lid closed when plugged in"),L.Text("Requires the lid rule. Set the lid action to “Do nothing” in Windows."),c.Hold,b=>c.Hold=b);
            Option("PowerRules","\uE7E8",L.Text("Fully power off monitors"),deepNote,c.Deep,b=>c.Deep=b);
            updates.Add(delegate {
                Get<TextBlock>("NightNote").Text = c.Night && c.Start == c.End ?
                    L.Text("Choose different start and end times to activate the schedule.") :
                    L.Text("LumaPair will wake the selected monitors when all power-off rules end.");
                int count = view == null ? 0 : view.Panels.Count(p=>Rules.CanBlank(c,p));
                Get<TextBlock>("EventTip").Text = count == 0 ?
                    L.Text("First select monitors in the Off column on the Screens tab.") :
                    L.Text("External monitors selected for power-off —") + " " + count + L.Text(". The built-in display stays on.");
            });
            foreach (var update in updates) update();
        }

        static string Short(string name)
        {
            return name.Length <= 36 ? name : name.Substring(0,34)+"…";
        }
        void Sources(List<Panel> displays)
        {
            var box = Get<ComboBox>("Source");
            string key = String.Join("|",displays.Select(p=>p.Id+p.Name+p.Connection+p.Usable))+c.Source;
            if (key == choiceKey) return;
            choiceKey = key;
            choices.Clear();
            box.Items.Clear();
            choices.Add("auto");
            var builtIn = displays.Where(p=>p.BuiltIn).ToArray();
            string alias = builtIn.Length == 1 ? c.Alias(builtIn[0].Id) : "";
            box.Items.Add(alias.Length == 0 ? L.Text("Built-in laptop display") : alias + "   " + L.Text("·   Internal"));
            choices.Add("manual");
            box.Items.Add(L.Text("Manual slider"));
            foreach (var p in displays.Where(p=>p.Usable && (!p.BuiltIn || displays.Count(x=>x.BuiltIn)>1 || c.Source == p.Id))) {
                choices.Add(p.Id);
                box.Items.Add(Short(DisplayName(p)) + "   ·   " + L.Message(p.Connection));
            }
            choices.Add(Config.Adaptive);
            box.Items.Add(L.Text("Last screen adjusted"));
            if (!choices.Contains(c.Source)) {
                choices.Add(c.Source);
                box.Items.Add(L.Text("Selected screen unavailable"));
            }
            box.SelectedIndex = choices.IndexOf(c.Source);
        }


        static Grid Columns()
        {
            var grid = new Grid();
            foreach (int w in new[] { 0, 70, 94, 116, 78 })
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = w == 0 ? new GridLength(1, GridUnitType.Star) : new GridLength(w) });
            return grid;
        }
        static void Cell(Grid grid, int index, FrameworkElement child)
        {
            if (index > 0) child.HorizontalAlignment = HorizontalAlignment.Center;
            Grid.SetColumn(child,index);
            grid.Children.Add(child);
        }
        const string SyncHelp="Choose the brightness you want on this screen. It will keep following the source. The list respects calibration and active limits.";

        // The stored correction follows the source. Show the actual percentage
        // it produces here, including calibration, per-panel bounds and caps.
        sealed class BrightnessPicker
        {
            internal readonly ComboBox Box=new ComboBox { Width=88, Margin=new Thickness(2,0,4,0) };
            internal int Low=-1, High=-1, Reset=-1;
            internal bool Updating;

            internal void Refresh(int low,int high,int value,int reset)
            {
                Updating=true;
                try {
                    bool active=value>=0;
                    if (Low!=low || High!=high || Reset!=reset || Box.Items.Count==0) {
                        Box.IsDropDownOpen=false;
                        Box.Items.Clear();
                        Low=low; High=high; Reset=reset;
                        if (!active) Box.Items.Add("—");
                        else {
                            for (int i=low;i<=high;++i) Box.Items.Add(i+" %");
                            if (reset>=0) Box.Items.Add(L.Text("Use calibrated brightness")+"  ·  "+reset+" %");
                        }
                    }
                    Box.IsEnabled=active && (low<high || reset>=0);
                    Box.SelectedIndex=active ? value-low : 0;
                } finally { Updating=false; }
            }
        }

        readonly Dictionary<string,BrightnessPicker> targets=new Dictionary<string,BrightnessPicker>();

        BrightnessPicker MakeTarget(string id,string displayName)
        {
            var picker=new BrightnessPicker();
            var box=picker.Box;
            AutomationProperties.SetName(box,L.Text("Target brightness")+" · "+displayName);
            box.ToolTip=L.Text(SyncHelp);
            box.PreviewMouseWheel+=delegate(object sender,MouseWheelEventArgs e) {
                if (box.IsDropDownOpen) return;
                e.Handled=true;
                var page=Get<ScrollViewer>("Page");
                page.ScrollToVerticalOffset(page.VerticalOffset-e.Delta*.4);
            };
            box.SelectionChanged+=delegate {
                BrightnessPicker live;
                if (picker.Updating || filling || !box.IsEnabled || box.SelectedIndex<0 || view==null ||
                    !targets.TryGetValue(id,out live) || live!=picker) return;
                var panel=view.Panels.Find(p=>p.Id==id);
                int basis=CurrentLevel();
                string master=view.ActiveSource(c);
                if (!ShowsTarget(panel,basis,master)) { RefreshCalculations(); return; }
                int chosen=picker.Low+box.SelectedIndex;
                initialDesktopUntil=0;
                string previousSource=c.Source;
                // Never use the drop-down index as a monitor gain or brightness.
                if (chosen>picker.High) c.SetOffset(id,0);
                else if (HasIndividual(id)) {
                    SetIndividual(id,chosen);
                    return;
                } else {
                    int calibrated=c.Calibrated(id,basis,view.Automatic && c.FollowRules ? null : master);
                    int delta=chosen-calibrated;
                    if (chosen==Math.Min(view.Cap,c.ClampLevel(id,calibrated))) delta=0;
                    if (Math.Abs(delta)>Config.MaxOffset ||
                        Math.Min(view.Cap,c.ClampLevel(id,calibrated+delta))!=chosen) {
                        RefreshCalculations();
                        return;
                    }
                    c.SetOffset(id,delta);
                }
                if (previousSource!=c.Source) Render(view);
                else RefreshCalculations();
                save(false);
            };
            if (Config.ValidId(id)) targets[id]=picker;
            return picker;
        }

        bool HasIndividual(string id)
        {
            return !(view.Automatic && c.FollowRules) && c.Source=="manual" && c.Individual.ContainsKey(id);
        }

        bool ShowsTarget(Panel p,int basis,string master)
        {
            return basis>=0 && c.Enabled && !view.Conflict && !view.Dark && !view.BlockKeys &&
                CanAdjust(p) && p.Id!=master;
        }

        void RefreshCalculations()
        {
            if (view==null || calculations.Count==0) return;
            int basis=CurrentLevel();
            string master=view.ActiveSource(c);
            string reference=view.Automatic && c.FollowRules ? null : master;
            foreach (var p in view.Panels) {
                TextBlock note;
                BrightnessPicker picker;
                if (p.Id==null || !calculations.TryGetValue(p.Id,out note) ||
                    !targets.TryGetValue(p.Id,out picker)) continue;
                if (!ShowsTarget(p,basis,master)) {
                    note.Text="";
                    note.Visibility=Visibility.Collapsed;
                    picker.Refresh(-1,-1,-1,-1);
                    continue;
                }
                bool individual=HasIndividual(p.Id);
                int calibrated=c.Calibrated(p.Id,basis,reference);
                int requested=individual ? c.Requested(p.Id,basis,reference) : c.SharedTarget(p.Id,basis,reference);
                int goal=Math.Min(view.Cap,requested);
                int reset=Math.Min(view.Cap,c.ClampLevel(p.Id,calibrated));
                int min=individual ? 0 : calibrated-Config.MaxOffset;
                int max=individual ? 100 : calibrated+Config.MaxOffset;
                picker.Refresh(Math.Min(view.Cap,c.ClampLevel(p.Id,min)),Math.Min(view.Cap,c.ClampLevel(p.Id,max)),
                    goal,individual || c.Offset(p.Id)!=0 ? reset : -1);
                int beforeLimits=individual ? c.Individual[p.Id] : Math.Max(0,Math.Min(100,calibrated+c.Offset(p.Id)));
                string text="";
                if (individual) text=L.Text("Individual brightness")+"  "+beforeLimits+" %";
                else {
                    if (calibrated!=basis)
                        text=L.Text("Brightness calibration")+"  "+basis+" % → "+calibrated+" %";
                    else if (goal!=basis || c.Offset(p.Id)!=0)
                        text=L.Text("Shared brightness")+"  "+basis+" %";
                    if (c.Offset(p.Id)!=0)
                        text+="   ·   "+L.Text("After manual adjustment")+"  "+beforeLimits+" %";
                }
                if (beforeLimits!=requested)
                    text+=(text.Length==0 ? "" : "   ·   ")+L.Text("Brightness range")+"  "+
                        c.Floor(p.Id)+" – "+c.Ceiling(p.Id)+" %";
                if (goal<requested) text+=(text.Length==0 ? "" : "   ·   ")+L.Text("Brightness capped at")+" "+goal+" %";
                else if (goal!=p.Percent || beforeLimits!=requested)
                    text+=(text.Length==0 ? "" : "   ·   ")+L.Text("Target brightness")+"  "+goal+" %";
                note.Text=text;
                note.Visibility=text.Length==0 ? Visibility.Collapsed : Visibility.Visible;
            }
        }


        void Rows(List<Panel> displays)
        {
            string master = view.ActiveSource(c);
            bool adaptiveMode = c.Source == Config.Adaptive;
            string key = String.Join("|",displays.Select(p => p.Id+view.Live(p)+p.Name+p.Connection+p.Error))+master+adaptiveMode;
            if (rowKey == key) {
                foreach (var panel in displays) {
                    TextBlock level;
                    if (levels.TryGetValue(panel.Id,out level) && view.Live(panel)) level.Text = panel.Percent+" %";
                }
                return;
            }
            rowKey = key;
            levels.Clear();
            calculations.Clear();
            targets.Clear();
            var rows = Get<StackPanel>("MonitorRows");
            rows.Children.Clear();
            if (displays.Count == 0) {
                rows.Children.Add(Row(Text(L.Text("No screens found. Check the cable and click Refresh."),14,false),false,20));
                return;
            }
            var header = Columns();
            string[] labels = { L.Text("Device"),L.Text("Level"),L.Text("Set to"),L.Text("Sync"),L.Text("Off") };
            for (int i=0;i<labels.Length;++i) {
                var title=Text(labels[i],12,false);
                if (i==2) {
                    title.ToolTip=L.Text(SyncHelp);
                    title.MaxWidth=92;
                    title.TextAlignment=TextAlignment.Center;
                    title.TextWrapping=TextWrapping.Wrap;
                }
                Cell(header,i,title);
            }
            rows.Children.Add(Row(header,false,10));
            foreach (var panel in displays.OrderByDescending(p=>p.BuiltIn)) {
                var grid = Columns();
                bool source = panel.Id == master;
                var device = new DockPanel();
                device.Children.Add(Glyph(panel.BuiltIn ? "\uE7F8" : "\uE7F4",source));
                var name = new StackPanel { VerticalAlignment=VerticalAlignment.Center };
                string displayName = DisplayName(panel);
                if (!panel.BuiltIn && Config.ValidId(panel.Id)) {
                    var id=panel.Id;
                    var rgb=new Button { Content="RGB", ToolTip=L.Text("RGB balance"),
                        Style=(Style)Window.FindResource(typeof(Button)),Padding=new Thickness(7,4,7,4),
                        VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(5,0,4,0) };
                    AutomationProperties.SetName(rgb,L.Text("RGB balance")+" · "+displayName);
                    rgb.Click+=delegate { EditRgb(id,Window); };
                    DockPanel.SetDock(rgb,Dock.Right);
                    device.Children.Add(rgb);
                }
                name.Children.Add(NameControl(panel,displayName));
                var detail = Text(!String.IsNullOrEmpty(panel.Error) ? L.Message(panel.Error) : L.Message(panel.Connection),12,false);
                detail.TextWrapping = TextWrapping.Wrap;
                detail.Margin = new Thickness(0,2,4,0);
                if (!panel.Usable) detail.Foreground = Color("#A45219");
                if (source && adaptiveMode) {
                    detail.Text = L.Text("Source")+"   ·   "+detail.Text;
                    detail.Foreground = Color("#5A48C9");
                }
                if (!source && panel.Usable && Config.ValidId(panel.Id)) {
                    var info=new DockPanel();
                    DockPanel.SetDock(detail,Dock.Left);
                    info.Children.Add(detail);
                    var matchLabel=Text(L.Text("Match brightness"),12,false);
                    matchLabel.TextTrimming=TextTrimming.CharacterEllipsis;
                    matchLabel.Foreground=Color("#5A48C9");
                    var match=new Button { Content=matchLabel,ToolTip=L.Text("Match brightness"),
                        Style=(Style)Window.FindResource(typeof(Button)), Padding=new Thickness(0),
                        Margin=new Thickness(4,2,0,0),BorderThickness=new Thickness(0),
                        HorizontalAlignment=HorizontalAlignment.Left,Background=Brushes.Transparent };
                    string id=panel.Id;
                    AutomationProperties.SetName(match,L.Text("Match brightness")+" · "+displayName);
                    match.Click+=delegate { MatchBrightness(id,Window); };
                    info.Children.Add(match);
                    name.Children.Add(info);
                } else name.Children.Add(detail);
                device.Children.Add(name);
                Cell(grid,0,device);
                var level = Text(view.Live(panel) ? panel.Percent+" %" : "—",15,true);
                levels[panel.Id] = level;
                var explain = new Button { Content=level, ToolTip=L.Text("Why this brightness?"),
                    Style=(Style)Window.FindResource(typeof(Button)), Padding=new Thickness(5,3,5,3),
                    BorderThickness=new Thickness(0), Background=Brushes.Transparent };
                level.Foreground=Color("#5A48C9");
                AutomationProperties.SetName(explain,L.Text("Why this brightness?")+" "+displayName);
                explain.Click += delegate { Inspect(panel.Id,false); };
                Cell(grid,1,explain);
                if (source && !adaptiveMode) {
                    Cell(grid,2,Text("—",14,false));
                    var badge = Text(L.Text("Source"),12,true);
                    badge.Foreground = Color("#5A48C9");
                    Cell(grid,3,new Border { Background=Color("#F0EDFF"), CornerRadius=new CornerRadius(7),
                        Padding=new Thickness(9,4,9,4), VerticalAlignment=VerticalAlignment.Center, Child=badge });
                } else {
                    var target=MakeTarget(panel.Id,displayName);
                    Cell(grid,2,target.Box);
                    var sync = Switch(c.Linked.Contains(panel.Id),L.Text("Sync brightness —") + " "+displayName, b => {
                        initialDesktopUntil=0;
                        string previousSource=c.Source;
                        c.SyncCandidates.Remove(panel.Id);
                        if (b) c.Linked.Add(panel.Id);
                        else { c.Linked.Remove(panel.Id); c.RemoveIndividual(panel.Id); }
                        if (previousSource!=c.Source) Render(view);
                        else Label();
                    });
                    sync.IsEnabled = Config.ValidId(panel.Id) && (panel.Usable || c.Linked.Contains(panel.Id));
                    Cell(grid,3,sync);
                }
                if (panel.BuiltIn) Cell(grid,4,Text("—",14,false));
                else {
                    var off = Switch(c.Blackout.Contains(panel.Id),L.Text("Allow power-off rules —") + " "+displayName,b=>{
                        if (b) c.Blackout.Add(panel.Id); else c.Blackout.Remove(panel.Id);
                    });
                    off.IsEnabled = Config.ValidId(panel.Id);
                    Cell(grid,4,PowerControls(panel,off,displayName));
                }
                var note=Text("",12,false);
                note.Margin=new Thickness(49,2,4,0);
                note.TextWrapping=TextWrapping.Wrap;
                note.Foreground=Color("#5A48C9");
                note.ToolTip=L.Text(SyncHelp);
                note.Visibility=Visibility.Collapsed;
                if (Config.ValidId(panel.Id)) calculations[panel.Id]=note;
                grid.RowDefinitions.Add(new RowDefinition { Height=GridLength.Auto });
                grid.RowDefinitions.Add(new RowDefinition { Height=GridLength.Auto });
                Grid.SetRow(note,1);
                Grid.SetColumnSpan(note,grid.ColumnDefinitions.Count);
                grid.Children.Add(note);
                rows.Children.Add(Row(grid,true,8));
            }
        }

        void StandbyNotice(TextBlock status)
        {
            var panel = view.Panels.Find(p => !p.BuiltIn && p.Id == view.StandbyDisplay && Config.ValidId(p.Id));
            var current = status.Inlines.LastInline as Hyperlink;
            if (current != null && Object.Equals(current.Tag,panel == null ? null : panel.Id)) return;
            status.Text = L.Text("The monitor wakes by itself.") + " ";
            string arrow = Window.FlowDirection == FlowDirection.RightToLeft ? " ← " : " → ";
            string target = panel == null ? L.Text("Settings") + arrow + L.Text("Fully power off monitors") : L.Text("Power-off rules");
            var link = new Hyperlink(new Run(target)) {
                Tag=panel == null ? null : panel.Id,
                Foreground=Color("#5844BF"),
                ToolTip=new TextBlock { Text=deepNote, MaxWidth=320, TextWrapping=TextWrapping.Wrap }
            };
            link.Click += delegate {
                if (panel != null) { EditPower(panel,Window); return; }
                Show("App");
                Get<ScrollViewer>("Page").ScrollToEnd();
            };
            status.Inlines.Add(link);
        }

        internal void Render(View next)
        {
            Render(next,Stopwatch.GetTimestamp());
        }

        internal void Render(View next,long now)
        {
            view = next;
            if (rgbEditor!=null) rgbEditor.OnView();
            // Empty scans (including a worker failure) are retried. Do not
            // discard the user's desk choice until we have a real inventory.
            bool switched = next.Panels.Count!=0 && !next.Dark && !next.Conflict && !next.RestoringAttached
                && c.SwitchWorkspace(next.Panels);
            if (switched) rowKey=choiceKey="";
            bool first = !switched && c.Known.Count == 0;
            // Start a desktop immediately, but let a single late laptop finish
            // this first automatic selection. Never persist the grace period.
            bool externalOnly=!next.Panels.Any(p=>p.BuiltIn);
            if (switched || !c.Enabled || c.ActiveWorkspace!=null || c.Individual.Count!=0 ||
                (c.Source!="manual" && c.Source!="auto") || now>=initialDesktopUntil)
                initialDesktopUntil=0;
            if (first && c.Enabled && c.ActiveWorkspace==null && c.Source=="auto" &&
                externalOnly && next.Panels.Any(p=>Config.ValidId(p.Id)))
                initialDesktopUntil=now+12L*Stopwatch.Frequency;
            if (initialDesktopUntil!=0 && !externalOnly) {
                initialDesktopUntil=0;
                var laptop=next.Panels.First(p=>p.BuiltIn);
                if (next.Panels.Count(p=>p.BuiltIn)==1 && Config.ValidId(laptop.Id)) {
                    c.Source="auto";
                    // No known screens preceded this first desk. An explicit
                    // change of source, level or selection cancels this path.
                    c.SyncCandidates.UnionWith(c.Known.Except(c.Linked));
                    c.SyncCandidates.Add(laptop.Id);
                }
            }
            bool learned = c.Learn(next.Panels) || switched;
            if ((first && learned || initialDesktopUntil!=0) && next.StartDesktop(c,initialDesktopUntil!=0))
                learned=true;
            filling = true;
            try {
                Label();
                Sources(next.Panels);
                Rows(next.Panels);
                var slider = Get<Slider>("Level");
                bool manual = c.Source == "manual";
                int level = CurrentLevel();
                if (!slider.IsMouseCaptureWithin) {
                    slider.Value = Math.Max(0,level);
                    Get<TextBlock>("Value").Text = level < 0 ? "—" : level+" %";
                }
                Get<TextBlock>("HeroTitle").Text = manual ? L.Text("Shared brightness") : L.Text("Source brightness");
                if (next.Automatic && c.FollowRules)
                    Get<TextBlock>("HeroTitle").Text = next.ProgramRule ? L.Text("App profiles") : L.Text("Weekly schedule");
                Get<TextBlock>("ScreenTip").Text = !c.Enabled && !Conflict ?
                    L.Text("The slider is disabled while paused. Click Resume to control your screens again.") :
                    !Conflict && !slider.IsEnabled ? L.Text("Select screens in the Sync column.") :
                    c.Source == Config.Adaptive ? L.Text("Use the brightness keys or a monitor’s own controls. Other selected screens follow within a few seconds.") :
                    L.Text("Click a screen’s percentage to see how its brightness is calculated or adjust its calibration.");
                bool issue = next.JournalUnavailable || !String.IsNullOrEmpty(next.Error);
                bool standby = next.StandbyWarning && c.EffectiveMode(next.StandbyDisplay) == 4 &&
                    (next.StandbyDisplay == null || c.Blackout.Contains(next.StandbyDisplay)) && c.Enabled && !issue && !Conflict && String.IsNullOrEmpty(keyError);
                Get<System.Windows.Shapes.Ellipse>("StatusDot").Fill = Color(issue || standby || next.Conflict || (c.Enabled && (level < 0 || !String.IsNullOrEmpty(keyError))) ? "#D98C37" :
                    c.Enabled ? "#2AA583" : "#9DA5B7");
                var status = Get<TextBlock>("Status");
                if (standby) StandbyNotice(status);
                else status.Text = next.JournalUnavailable ? L.Text("Could not save settings to your Windows profile.") :
                    issue ? L.Message(next.Error) : !c.Enabled && !Conflict ? PauseLabel() :
                    !String.IsNullOrEmpty(keyError) && !Conflict ? keyError : L.Message(next.Status);
                if (!standby && !issue && c.Enabled && !next.Conflict && !next.Dark && !next.BlockKeys &&
                    String.IsNullOrEmpty(keyError)) {
                    var active = new[]{c.ActiveWorkspace,c.ActiveGroup,
                        next.Presenting ? L.Text("Presentation and cinema") : null,
                        !c.FollowRules && c.HasBrightnessRules ? L.Text("Automatic brightness")+" · "+L.Text("Disabled") : null};
                    string summary=String.Join("  ·  ",active.Where(x=>!String.IsNullOrEmpty(x)));
                    if (summary.Length>0) status.Text=summary;
                }
                foreach (var change in updates) change();
            } finally { filling=false; }
            if (learned) save(false);
            if (inspector != null) inspector.Refresh();
        }

        internal Border AboutContent()
        {
            var body = new StackPanel();
            var heading = new DockPanel { Margin = new Thickness(0,0,0,16) };
            heading.Children.Add(new Image { Source = Window.Icon, Width = 46, Height = 46, Margin = new Thickness(0,0,13,0) });
            var brand = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            var title = Text("Luma", 21, true);
            title.Inlines.Add(new Run("Pair") { Foreground = Color("#D45211") });
            brand.Children.Add(title);
            brand.Children.Add(Text(L.Text("Version") + " " + VersionText + "   ·   Windows x64", 13, false));
            heading.Children.Add(brand);
            body.Children.Add(heading);
            body.Children.Add(new Border { Height = 1, Background = Color("#E4E6EF"), Margin = new Thickness(0,0,0,14) });

            body.Children.Add(AuthorDetails());
            body.Children.Add(new Button {
                Content = L.Text("Close"), IsCancel = true, IsDefault = true, HorizontalAlignment = HorizontalAlignment.Right,
                Margin = new Thickness(0,18,0,0), Style = (Style)Window.FindResource(typeof(Button))
            });
            return new Border { Background = Color("#FFFFFF"), Width = 360, Padding = new Thickness(22,20,22,18), Child = body };
        }

        StackPanel AuthorDetails()
        {
            var body = new StackPanel();
            var author = Text(L.Text("Anton Tsukanov") + " (Mentagra)", 15, true);
            author.Name = "Author";
            author.TextWrapping = TextWrapping.Wrap;
            var mail = Text("", 14, false);
            if (Window.FlowDirection == FlowDirection.RightToLeft) {
                author.FlowDirection = mail.FlowDirection = FlowDirection.LeftToRight;
                author.TextAlignment = mail.TextAlignment = TextAlignment.Right;
            }
            var link = new Hyperlink(new Run(Contact)) {
                Name = "Email", Foreground = Color("#5844BF"), NavigateUri = new Uri("mailto:" + Contact),
                ToolTip = L.Text("Email the author")
            };
            link.RequestNavigate += delegate(object sender, System.Windows.Navigation.RequestNavigateEventArgs e) {
                e.Handled = true;
                try {
                    System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("mailto:" + Contact) {
                        UseShellExecute = true
                    });
                } catch (System.ComponentModel.Win32Exception) {
                    MessageBox.Show(L.Text("Could not open your email app. Use the button next to the address to copy it."), "LumaPair");
                }
            };
            mail.Inlines.Add(link);
            var copy = new Button {
                Content = "\uE8C8", FontFamily = new FontFamily("Segoe MDL2 Assets"), FontSize = 14,
                ToolTip = L.Text("Copy address"), Padding = new Thickness(7,6,7,6),
                Style = (Style)Window.FindResource(typeof(Button))
            };
            AutomationProperties.SetName(copy,L.Text("Copy email address"));
            copy.Click += delegate {
                try { Clipboard.SetText(Contact); copy.Content = "\uE73E"; copy.ToolTip = L.Text("Address copied"); }
                catch (System.Runtime.InteropServices.COMException) {
                    MessageBox.Show(L.Text("Clipboard busy. Try again."), "LumaPair");
                }
            };
            var emailRow = new DockPanel();
            DockPanel.SetDock(copy,Dock.Right);
            emailRow.Children.Add(copy);
            emailRow.Children.Add(mail);
            Action<string,FrameworkElement> row = (label,value) => {
                var line = new DockPanel { MinHeight=34 };
                var caption = Text(label,14,false);
                caption.Width = 78;
                line.Children.Add(caption);
                line.Children.Add(value);
                body.Children.Add(line);
            };
            row(L.Text("Author"),author);
            row(L.Text("Email"),emailRow);
            return body;
        }

        void Help()
        {
            var dialog = new Window { Owner=Window, Language=Window.Language, FlowDirection=Window.FlowDirection, Title=L.Text("LumaPair  ·  Help"), Width=512, Height=520,
                MaxHeight=SystemParameters.WorkArea.Height-20, ResizeMode=ResizeMode.NoResize,
                WindowStartupLocation=WindowStartupLocation.CenterOwner, Background=Color("#FFFFFF"),
                FontFamily=Window.FontFamily, ShowInTaskbar=false, Content=HelpContent() };
            Theme.StyleWindow(dialog);
            dialog.ShowDialog();
        }

        internal DockPanel HelpContent()
        {
            var content = new StackPanel { Margin = new Thickness(26,20,26,0) };
            Action<string,string> section = (title,body) => {
                var t = Text(title,17,true);
                t.TextWrapping = TextWrapping.Wrap;
                t.Margin = new Thickness(0,0,0,5);
                content.Children.Add(t);
                var b = Text(body,14,false);
                b.TextWrapping = TextWrapping.Wrap;
                b.Margin = new Thickness(0,0,0,16);
                content.Children.Add(b);
            };
            if (Conflict) section(L.Text("MonitorOff is running"),
                L.Text("MonitorOff controls these screens. LumaPair waits for the service to stop. To switch to LumaPair, stop MonitorOff in Windows Services. LumaPair leaves other apps unchanged."));
            section(L.Text("Brightness sync"),L.Text("Choose a source and enable sync for the screens you want to follow it. Turn on the switch at the top right. In manual mode, use the shared slider."));
            section(L.Text("Screen map"),L.Text("Click a screen’s percentage to see how its brightness is calculated or adjust its calibration."));
            section(L.Text("RGB balance"),L.Text("RGB balance changes the monitor’s own settings. Match by eye or use a colorimeter for precise results."));
            section(L.Text("Last screen adjusted"),L.Text("Use the brightness keys or a monitor’s own controls. Other selected screens follow within a few seconds."));
            section(L.Text("Custom names and restoring the source"),L.Text("Click a screen name to rename it in LumaPair. Clear the field to restore its original name. After a manual adjustment, click Restore source to follow your previous source at its current brightness."));
            section(L.Text("Timed pause"),L.Text("Click Set pause duration at the bottom of the window or in the tray menu. Control resumes automatically. Click Resume to return early. The top switch pauses indefinitely."));
            section(L.Text("Settings") + " → " + L.Text("Tray controls"),
                L.Text("Scroll over the tray icon to adjust brightness") + ". " +
                L.Text("A shared adjustment resets individual levels.") + " " +
                L.Text("Right-click the tray icon for the full menu."));
            section(L.Text("Global shortcuts"),L.Text("Enable or customize global shortcuts in Presets. Pausing LumaPair releases them.") + " " +
                ShortcutSummary() + " " +
                L.Text("On some keyboard layouts these shortcuts may conflict with AltGr."));
            section(L.Text("Presets and offsets"),L.Text(SyncHelp)+" "+
                L.Text("Offsets adjust individual screens by a number of percentage points. The lowest active limit applies after the offset. The timer and idle dimming temporarily cap brightness without moving the slider."));
            section(L.Text("Quick actions"),L.Text("In the window, press Alt+1–4 for presets or Ctrl+1–4 to switch tabs. Use + and − or scroll over the slider to adjust brightness by one step. Press F5 to refresh screens."));
            section(L.Text("Power-off rules"),L.Text("Select monitors in the Off column on Screens. Choose triggers in Events. Test locking and unlocking with one monitor first, keeping its power button within reach."));
            section(L.Text("If a screen does not respond"),L.Text("Enable DDC/CI in the monitor menu. Try a direct cable without a dock and extend your desktop. Some models lock brightness in HDR. Check your screen selections after changing ports."));
            section(L.Text("Laptop lid"),L.Text("Windows sleep settings take priority. LumaPair runs after sign-in and leaves the power plan unchanged. If a monitor stays off, use its power button."));
            var close = new Button { Content=L.Text("Got it"), IsCancel=true, MinWidth=100, Padding=new Thickness(12,6,12,6),
                Margin=new Thickness(14,0,0,0), VerticalAlignment=VerticalAlignment.Center, Style=(Style)Window.FindResource(typeof(Button)) };
            var actions = new DockPanel();
            DockPanel.SetDock(close,Dock.Right);
            actions.Children.Add(close);
            actions.Children.Add(AuthorDetails());
            var footer = new Border { Background=Color("#FAFAFD"), BorderBrush=Color("#E4E6EF"),
                BorderThickness=new Thickness(0,1,0,0), Padding=new Thickness(26,10,26,10), Child=actions };
            var panel = new DockPanel { Background=Color("#FFFFFF") };
            DockPanel.SetDock(footer,Dock.Bottom);
            panel.Children.Add(footer);
            panel.Children.Add(new ScrollViewer { Content=content, VerticalScrollBarVisibility=ScrollBarVisibility.Auto });
            return panel;
        }
    }
}
