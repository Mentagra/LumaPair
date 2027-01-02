using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Forms = System.Windows.Forms;

namespace LumaPair
{
    internal sealed partial class Interface
    {
        Window panelWindow, indicator;
        QuickPanel panel;
        TextBlock indicatorTitle, indicatorNumber, wheelWarning;
        Border fill;
        readonly DispatcherTimer fade = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1350) };
        bool wheelOk = true;

        internal bool QuickAvailable
        {
            get {
                return CanApplyMode() && !view.Dark && !view.BlockKeys &&
                    view.Panels.Any(CanAdjust);
            }
        }

        internal string[] WheelDevices()
        {
            if (!c.ScreenWheel || !QuickAvailable) return Array.Empty<string>();
            return view.Panels.Where(p => CanAdjust(p) && !String.IsNullOrEmpty(p.DeviceName) &&
                view.Panels.Count(x => x.DeviceName == p.DeviceName) == 1).Select(p => p.DeviceName).ToArray();
        }

        bool CanAdjust(Panel p)
        {
            return p != null && view != null && view.Live(p) && Config.ValidId(p.Id) && c.Linked.Contains(p.Id);
        }

        internal void QuickAdjust(int steps)
        {
            if (!QuickAvailable || steps == 0 || CurrentLevel() < 0) return;
            Adjust(steps);
            Indicate(L.Text("Shared brightness"), c.Manual);
        }
        internal void QuickPreset(int index)
        {
            if (!QuickAvailable || index < 0 || index >= c.Presets.Length) return;
            ApplyPreset(index);
            Indicate(presetLabels[index], c.Manual);
        }

        int LocalLevel(Panel p)
        {
            return HasIndividual(p.Id) ? Math.Min(c.ClampLevel(p.Id,c.Individual[p.Id]),view.Cap) : p.Percent;
        }

        internal void WheelOnDisplay(string name, int steps)
        {
            if (!c.ScreenWheel || steps == 0 || String.IsNullOrEmpty(name) || !QuickAvailable) return;
            Panel[] matches = view.Panels.Where(x => x.DeviceName == name).ToArray();
            if (matches.Length != 1 || !CanAdjust(matches[0])) return;
            var p = matches[0];
            int current = LocalLevel(p);
            int n = Math.Min(view.Cap,c.ClampLevel(p.Id,current + steps * c.Step));
            // A wheel step against a limit must not disconnect the laptop source.
            if (n!=current) SetIndividual(p.Id,n);
            Indicate(DisplayName(p),n);
        }

        internal void SetIndividual(string id, int level)
        {
            SetGroupLevel(id,null,level);
        }

        internal void SetGroupLevel(string id, HashSet<string> group, int level)
        {
            if (!QuickAvailable) return;
            var p = view.Panels.Find(x => x.Id == id);
            if (!CanAdjust(p)) return;
            // Switching to manual freezes the old source. Its offset, if any,
            // must not move that screen when a different slider is dragged.
            bool freeze = view.Automatic && c.FollowRules;
            ManualOverride();
            if (c.Individual.Count == 0) c.BeforeIndividual = c.Source;
            if (c.Source != "manual") {
                c.LastSource = c.Source;
                var source = view.ActiveSource(c);
                int shared = CurrentLevel();
                if (shared < 0) {
                    foreach (var screen in view.Panels.Where(CanAdjust))
                        c.SetIndividualLevel(screen.Id,screen.Percent,hold:true);
                } else {
                    c.Manual = shared;
                    if (c.Linked.Contains(source) && c.Requested(source,shared) != shared)
                        c.SetIndividualLevel(source,shared,hold:true);
                }
                c.Source = "manual";
            }
            if (freeze) foreach (var screen in view.Panels.Where(CanAdjust))
                c.SetIndividualLevel(screen.Id,screen.Percent,hold:true);
            c.SetIndividualLevel(id,Math.Min(view.Cap,Math.Max(0,level)));
            if (group!=null) foreach(var member in view.Panels)
                if (CanAdjust(member) && group.Contains(member.Id)) c.SetIndividualLevel(member.Id,c.Individual[id]);
            c.RememberGroup(id,group,level);
            Render(view);
            save(false);
        }

        Button TraySettingsButton()
        {
            var b = new Button { Content = L.Text("Tray controls"), Margin = new Thickness(0,0,12,0),
                Padding = new Thickness(10,6,10,6), VerticalAlignment = VerticalAlignment.Center };
            b.Click += delegate {
                var dlg = new Window { Owner=Window, WindowStartupLocation=WindowStartupLocation.CenterOwner,
                    ResizeMode=ResizeMode.NoResize, ShowInTaskbar=false, SizeToContent=SizeToContent.WidthAndHeight,
                    Title=L.Text("Tray controls"), FlowDirection=Window.FlowDirection, Language=Window.Language,
                    FontFamily=Window.FontFamily, Icon=Window.Icon };
                Theme.StyleWindow(dlg);
                dlg.Content = new ScrollViewer { Content=TrayOptions(), VerticalScrollBarVisibility=ScrollBarVisibility.Auto };
                dlg.MaxHeight = Math.Max(150,SystemParameters.WorkArea.Height-16);
                dlg.ShowDialog();
                wheelWarning = null;
            };
            return b;
        }

        internal FrameworkElement TrayOptions()
        {
            var body = new StackPanel { Width = 412, Background = Color("#FFFFFF") };
            Action<string,bool,Action<bool>> option = (label,initial,set) => {
                var row = new DockPanel();
                var toggle = Switch(initial,label,set);
                DockPanel.SetDock(toggle,Dock.Right);
                row.Children.Add(toggle);
                var caption = Text(label,14,true);
                caption.TextWrapping = TextWrapping.Wrap;
                caption.Margin = new Thickness(0,0,10,0);
                var link = new Button { Content = caption, Style=(Style)Window.FindResource("OptionAction") };
                AutomationProperties.SetName(link,label);
                link.Click += delegate { toggle.Activate(); };
                row.Children.Add(link);
                body.Children.Add(Row(row,body.Children.Count > 0,14));
            };
            option(L.Text("Open compact controls on a single click"),c.QuickTray,v => c.QuickTray = v);
            option(L.Text("Scroll over the tray icon to adjust brightness"),c.TrayWheel,v => c.TrayWheel = v);
            option(L.Text("Alt + wheel adjusts the screen under the pointer"),c.ScreenWheel,v => c.ScreenWheel = v);
            option(L.Text("Show brightness indicator"),c.ShowIndicator,v => c.ShowIndicator = v);
            wheelWarning = Text("",13,false);
            wheelWarning.TextWrapping = TextWrapping.Wrap;
            wheelWarning.Margin = new Thickness(18,5,18,4);
            body.Children.Add(wheelWarning);
            RefreshFlyouts(wheelOk);
            body.Children.Add(new Button { IsCancel=true, IsDefault=true, Content=L.Text("Close"),
                HorizontalAlignment=HorizontalAlignment.Right, Margin=new Thickness(16,8,16,16),
                Style=(Style)Window.FindResource(typeof(Button)) });
            return body;
        }

        internal void RefreshFlyouts(bool ok)
        {
            wheelOk = ok;
            if (wheelWarning != null) wheelWarning.Text = ok ? L.Text("A shared adjustment resets individual levels.") :
                L.Text("Mouse wheel control is unavailable.");
            if (panelWindow != null && panelWindow.IsVisible) panel.Refresh();
            if (indicator != null && (!c.ShowIndicator || !QuickAvailable)) HideIndicator();
        }

        // Use the work area under the pointer, including secondary displays with negative coordinates.
        internal static Point Locate(Rect area, Size size, Point cursor, bool center)
        {
            double x = center ? area.X + (area.Width-size.Width)/2 : cursor.X - size.Width/2;
            double y = center ? area.Bottom - size.Height - 38 :
                (cursor.Y < area.Y + area.Height/2 ? cursor.Y + 12 : cursor.Y - size.Height - 12);
            return new Point(Math.Max(area.Left+8,Math.Min(x,area.Right-size.Width-8)),
                Math.Max(area.Top+8,Math.Min(y,area.Bottom-size.Height-8)));
        }

        void Present(Window window, bool center)
        {
            var mouse = Forms.Cursor.Position;
            var work = Forms.Screen.FromPoint(mouse).WorkingArea;
            var scale = VisualTreeHelper.GetDpi(Window);
            var area = new Rect(work.Left/scale.DpiScaleX,work.Top/scale.DpiScaleY,
                work.Width/scale.DpiScaleX,work.Height/scale.DpiScaleY);
            window.MaxHeight = Math.Max(80,area.Height-16);
            window.MaxWidth = Math.Max(100,area.Width-16);
            var body = (FrameworkElement)window.Content;
            body.Measure(new Size(window.MaxWidth,window.MaxHeight));
            var position = Locate(area,body.DesiredSize,
                new Point(mouse.X/scale.DpiScaleX, mouse.Y/scale.DpiScaleY),center);
            window.Left=position.X;
            window.Top=position.Y;
            if (!window.IsVisible) window.Show();
        }

        Window Flyout(FrameworkElement content)
        {
            var box = new Window { ShowInTaskbar=false, Topmost=true, ShowActivated=false, WindowStyle=WindowStyle.None,
                AllowsTransparency=true, Background=Brushes.Transparent, ResizeMode=ResizeMode.NoResize,
                SizeToContent=SizeToContent.WidthAndHeight, FlowDirection=Window.FlowDirection, Language=Window.Language,
                UseLayoutRounding=true, Title="LumaPair", FontFamily=Window.FontFamily, Content=content };
            if (Theme.Dark) box.Resources[typeof(ScrollBar)] = Window.FindResource("NightScroll");
            return box;
        }

        internal Window PreparePanel(Action open)
        {
            if (panel == null) {
                panel = new QuickPanel(this,open);
                panelWindow = Flyout(panel.Body);
                panelWindow.ShowActivated = true;
                panelWindow.Deactivated += delegate { HidePanel(); };
                panelWindow.Closed += delegate { panelWindow=null; panel=null; };
                panelWindow.PreviewKeyDown += delegate(object sender,KeyEventArgs e) {
                    if (e.Key == Key.Escape) { e.Handled = true; HidePanel(); }
                };
            }
            return panelWindow;
        }

        internal void Popup(Action open)
        {
            CheckPause(DateTime.UtcNow.Ticks);
            if (panelWindow != null && panelWindow.IsVisible) { HidePanel(); return; }
            PreparePanel(open);
            HideIndicator();
            panel.Refresh();
            Present(panelWindow,false);
            panelWindow.Activate();
            panel.Shared.Focus();
        }

        internal void HidePanel()
        {
            if (panelWindow != null && panelWindow.IsVisible) panelWindow.Hide();
        }

        internal void CloseFlyouts()
        {
            fade.Stop();
            if (panelWindow != null) panelWindow.Close();
            if (indicator != null) indicator.Close();
        }

        // The non-activating overlay must also let clicks pass through to the current app.
        [DllImport("user32.dll", EntryPoint="GetWindowLongPtrW")]
        static extern IntPtr GetStyle(IntPtr hwnd,int index);
        [DllImport("user32.dll", EntryPoint="SetWindowLongPtrW")]
        static extern IntPtr SetStyle(IntPtr hwnd,int index,IntPtr bits);

        static Border Hero(FrameworkElement child)
        {
            return new Border { Background = Theme.HighContrast ? SystemColors.WindowBrush : (Brush)new LinearGradientBrush(
                    System.Windows.Media.Color.FromRgb(54,43,138),System.Windows.Media.Color.FromRgb(108,79,192),12),
                CornerRadius = new CornerRadius(14), Padding = new Thickness(16,12,16,10), Child = child };
        }

        static TextBlock White(string label,double size)
        {
            var t = Text(label,size,true);
            t.Foreground = Theme.HighContrast ? SystemColors.WindowTextBrush : Brushes.White;
            t.TextTrimming = TextTrimming.CharacterEllipsis;
            return t;
        }

        internal FrameworkElement IndicatorBody()
        {
            var body = new StackPanel { Width=228 };
            var row = new DockPanel();
            indicatorNumber = White("",18);
            DockPanel.SetDock(indicatorNumber,Dock.Right);
            row.Children.Add(indicatorNumber);
            var sun = White("\uE706",18);
            sun.FontFamily = new FontFamily("Segoe MDL2 Assets");
            sun.Margin = new Thickness(0,0,10,0);
            sun.Foreground = Theme.HighContrast ? SystemColors.WindowTextBrush : Brushes.Orange;
            row.Children.Add(sun);
            indicatorTitle = White("",13);
            indicatorTitle.Margin = new Thickness(0,0,8,0);
            row.Children.Add(indicatorTitle);
            body.Children.Add(row);
            fill = new Border { Background = Theme.HighContrast ? SystemColors.HighlightBrush : Brushes.Orange, CornerRadius = new CornerRadius(3),
                HorizontalAlignment=HorizontalAlignment.Left };
            body.Children.Add(new Border { CornerRadius=new CornerRadius(3), Height=6, Background=Color("#4CFFFFFF"),
                Margin=new Thickness(0,9,0,4), Child=fill });
            return Hero(body);
        }

        internal void Meter(string label,int level)
        {
            indicatorTitle.Text = label;
            indicatorNumber.Text = level + " %";
            fill.Width = 228*level/100.0;
        }

        void Indicate(string label,int level)
        {
            if (!c.ShowIndicator || (panelWindow != null && panelWindow.IsVisible)) return;
            if (indicator == null) {
                indicator = Flyout(IndicatorBody());
                indicator.SourceInitialized += delegate {
                    IntPtr hwnd = new WindowInteropHelper(indicator).Handle;
                    SetStyle(hwnd,-20,new IntPtr(GetStyle(hwnd,-20).ToInt64() | 0x080000A0L));
                };
                indicator.Closed += delegate { indicator=null; fade.Stop(); fade.Tick -= OnHideTimer; };
                fade.Tick += OnHideTimer;
            }
            Meter(label,level);
            Present(indicator,true);
            fade.Stop();
            fade.Start();
        }

        void OnHideTimer(object sender,EventArgs e) { HideIndicator(); }
        void HideIndicator()
        {
            fade.Stop();
            if (indicator != null) indicator.Hide();
        }

        internal sealed class QuickPanel
        {
            readonly Interface ui;
            readonly Config settings;
            internal readonly Border Body;
            internal readonly Slider Shared;
            internal readonly StackPanel Rows = new StackPanel();
            readonly Button pause, restore;
            readonly Button[] presets = new Button[4];
            readonly TextBlock number, note;
            readonly List<Action> redraw = new List<Action>();
            string previous;
            bool painting;

            Button ActionButton(string label,Action action)
            {
                var b = new Button { Style=(Style)ui.Window.FindResource(typeof(Button)), Content=label,
                    Padding=new Thickness(10,6,10,6) };
                b.Click += delegate { action(); Refresh(); };
                return b;
            }

            Slider Level(string name, Action<int> update)
            {
                var s = new Slider { Style=(Style)ui.Window.FindResource("Brightness"), Maximum=100, TickFrequency=1 };
                AutomationProperties.SetName(s,name);
                s.PreviewMouseLeftButtonDown += delegate { ui.initialDesktopUntil=0; };
                s.ValueChanged += delegate {
                    if (painting || !s.IsEnabled || !ui.QuickAvailable) return;
                    update((int)Math.Round(s.Value));
                    Refresh();
                };
                s.PreviewMouseWheel += delegate(object sender, MouseWheelEventArgs e) {
                    if (e.Delta == 0 || Keyboard.Modifiers != ModifierKeys.None || !s.IsEnabled) return;
                    s.Value = Math.Max(0,Math.Min(s.Maximum,s.Value + Math.Sign(e.Delta)*settings.Step));
                    e.Handled = true;
                };
                return s;
            }

            internal QuickPanel(Interface ui, Action open)
            {
                this.ui = ui;
                settings = ui.c;
                var stack = new StackPanel { Margin=new Thickness(14,12,14,12) };
                var head = new DockPanel { Margin=new Thickness(2,0,0,12) };
                var app = ActionButton(L.Text("Open LumaPair"),open);
                DockPanel.SetDock(app,Dock.Right);
                head.Children.Add(app);
                head.Children.Add(new Image { Source=ui.Window.Icon, Width=28, Height=28, Margin=new Thickness(0,0,8,0) });
                var brand = Text("LumaPair",17,true);
                brand.FlowDirection = FlowDirection.LeftToRight;
                brand.HorizontalAlignment = HorizontalAlignment.Left;
                head.Children.Add(brand);
                stack.Children.Add(head);

                var hero = new StackPanel();
                var heading = new DockPanel();
                number = White("",24);
                DockPanel.SetDock(number,Dock.Right);
                heading.Children.Add(number);
                var title = White(L.Text("Shared brightness"),15);
                title.TextWrapping = TextWrapping.Wrap;
                heading.Children.Add(title);
                hero.Children.Add(heading);
                Shared = Level(L.Text("Shared brightness"),ui.SetManualLevel);
                hero.Children.Add(Shared);
                stack.Children.Add(Hero(hero));
                var grid = new UniformGrid { Columns=4, Margin=new Thickness(-3,8,-3,4) };
                for (int i=0; i<4; i++) {
                    int index = i;
                    var b = presets[i] = ActionButton("",() => ui.ApplyPreset(index));
                    b.Margin = new Thickness(3,0,3,0);
                    b.Padding = new Thickness(0,5,0,5);
                    b.ToolTip = ui.presetLabels[i];
                    grid.Children.Add(b);
                }
                stack.Children.Add(grid);
                stack.Children.Add(Rows);
                note = Text("",12,false);
                note.TextWrapping = TextWrapping.Wrap;
                note.Margin = new Thickness(2,6,2,4);
                stack.Children.Add(note);
                var bottom = new DockPanel { Margin=new Thickness(0,10,0,0), LastChildFill=false };
                pause = ActionButton("",ui.Toggle);
                restore = ActionButton(L.Text("Restore source"),ui.ReturnToSource);
                DockPanel.SetDock(restore,Dock.Right);
                bottom.Children.Add(pause);
                bottom.Children.Add(restore);
                stack.Children.Add(bottom);
                Body = new Border { Width=360, CornerRadius=new CornerRadius(18), BorderThickness=new Thickness(1),
                    Background=Color("#FFFFFF"), BorderBrush=Color("#E2E5F0"), FlowDirection=ui.Window.FlowDirection,
                    Child = new ScrollViewer { VerticalScrollBarVisibility=ScrollBarVisibility.Auto,
                        HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled, Content=stack, Focusable=false } };
                Refresh();
            }

            void AddRow(Panel p)
            {
                string id=p.Id, label=ui.DisplayName(p);
                var header = new DockPanel();
                var value = Text("",13,true);
                value.Foreground = Color("#5A48C9");
                DockPanel.SetDock(value,Dock.Right);
                header.Children.Add(value);
                var icon = Text(p.BuiltIn ? "\uE7F8" : "\uE7F4",15,false);
                icon.FontFamily = new FontFamily("Segoe MDL2 Assets");
                icon.Margin = new Thickness(0,0,8,0);
                header.Children.Add(icon);
                var name = Text(label,13,true);
                name.TextTrimming = TextTrimming.CharacterEllipsis;
                name.Margin = new Thickness(0,0,10,0);
                name.ToolTip = label;
                header.Children.Add(name);
                header.Margin = new Thickness(3,9,3,0);
                Rows.Children.Add(header);
                var track = new Grid();
                var slider = Level(label,n => ui.SetIndividual(id,n));
                track.Children.Add(new Border { Height=6, Background=Color("#E2E5F0"), Margin=new Thickness(8,0,8,0),
                    CornerRadius=new CornerRadius(3) });
                track.Children.Add(slider);
                Rows.Children.Add(track);
                redraw.Add(delegate {
                    var current = ui.view.Panels.Find(x => x.Id == id);
                    bool available = ui.CanAdjust(current);
                    slider.IsEnabled = available && ui.QuickAvailable;
                    slider.Opacity = slider.IsEnabled ? 1 : .45;
                    int n = available ? ui.LocalLevel(current) : 0;
                    slider.Value = n;
                    value.Text = available ? (slider.IsMouseCaptureWithin ? n : current.Percent)+" %" : "—";
                });
            }

            internal void Refresh()
            {
                if (painting) return;
                painting = true;
                try {
                    var v = ui.view;
                    bool ready = ui.QuickAvailable;
                    int level = ui.CurrentLevel();
                    number.Text = level < 0 ? "—" : level+" %";
                    Shared.IsEnabled = ready;
                    Shared.Opacity = ready ? 1 : .45;
                    Shared.Value = Math.Max(0,level);
                    for (int i=0; i<4; i++) {
                        var button = presets[i];
                        int n = settings.Presets[i];
                        button.IsEnabled = ready;
                        button.Opacity = ready ? 1 : .5;
                        button.Content = n + " %";
                        AutomationProperties.SetName(button, ui.presetLabels[i] + " " + button.Content);
                        bool selected = ui.highlightedPreset == i;
                        button.Background = Color(selected ? "#FFEED8" : "#F6F6FB");
                        button.Foreground = Color(selected ? "#A43D08" : "#5A48C9");
                    }
                    var displays = v == null ? new Panel[0] : v.Panels.Where(p => settings.Linked.Contains(p.Id))
                        .OrderByDescending(p => p.BuiltIn).ToArray();
                    string key = String.Join("|", displays.Select(p => p.Id+ui.DisplayName(p)));
                    if (key != previous) {
                        previous = key;
                        Rows.Children.Clear();
                        redraw.Clear();
                        foreach (var p in displays) AddRow(p);
                    }
                    foreach (var render in redraw) render();
                    pause.IsEnabled = !ui.Conflict || settings.Enabled;
                    pause.Content = settings.Enabled ? L.Text("Pause") : L.Text("Resume");
                    restore.Visibility = ui.CanReturn ? Visibility.Visible : Visibility.Collapsed;
                    note.Text = v == null ? L.Text("Looking for screens…") :
                        ui.Conflict ? L.Text("MonitorOff is controlling brightness") :
                        !settings.Enabled ? ui.PauseLabel() :
                        v.Dark ? L.Text("Monitors off") :
                        !String.IsNullOrEmpty(v.Error) ? L.Message(v.Error) :
                        v.BlockKeys ? L.Message(v.Status) :
                        !ready ? L.Text("Select screens in the Sync column.") :
                        v.Cap < 100 ? L.Text("Brightness capped at")+" "+v.Cap+" %" :
                        settings.Individual.Count > 0 ? L.Text("A shared adjustment resets individual levels.") :
                        settings.Source == "manual" ? L.Text("Manual slider") : L.Text("Source brightness");
                } finally { painting=false; }
            }
        }
    }
}
