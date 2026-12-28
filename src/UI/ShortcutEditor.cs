using System;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;

namespace LumaPair
{
    internal sealed partial class Interface
    {
        void EditShortcuts()
        {
            var dialog = new Window {
                Owner=Window, Language=Window.Language, FlowDirection=Window.FlowDirection, Icon=Window.Icon,
                Title=L.Text("Global shortcuts"), FontFamily=Window.FontFamily, ShowInTaskbar=false,
                WindowStartupLocation=WindowStartupLocation.CenterOwner, ResizeMode=ResizeMode.NoResize,
                SizeToContent=SizeToContent.Height, Width=Math.Min(526,SystemParameters.WorkArea.Width-16),
                MaxHeight=SystemParameters.WorkArea.Height-16, Background=Color("#FFFFFF")
            };
            Theme.StyleWindow(dialog);
            dialog.Content = ShortcutEditor(delegate { dialog.DialogResult = true; });
            BeginKeyEdit();
            try { dialog.ShowDialog(); }
            finally { EndKeyEdit(); }
        }

        // The active bindings must not preempt local input while recording a chord.
        // Keep the gate closed across engine refreshes, unlock and automatic resume.
        internal void BeginKeyEdit()
        {
            editingKeys = true;
            UpdateKeys();
        }

        internal void EndKeyEdit()
        {
            editingKeys = false;
            UpdateKeys();
            if (view != null) Render(view);
        }

        string CommitShortcuts(ShortcutSet next)
        {
            var previous = c.Shortcuts;
            c.Shortcuts = next;
            if (CanRegisterKeys() && configureKeys != null) {
                // Configure is synchronous and releases every partial registration on failure.
                // Never publish a conflicting draft to the worker or the profile.
                string error = configureKeys(true);
                if (!String.IsNullOrEmpty(error)) {
                    c.Shortcuts = previous;
                    return error;
                }
                keysRequested = true;
            }
            keyError = "";
            if (previous != next) save(false);
            return "";
        }

        internal sealed class ShortcutInput : TextBox
        {
            internal Action<uint> Changed;

            protected override void OnPreviewKeyDown(KeyEventArgs e)
            {
                Key key = e.Key == Key.System ? e.SystemKey : e.Key;
                if (Capture(key,Keyboard.Modifiers)) e.Handled = true;
                else base.OnPreviewKeyDown(e);
            }

            internal bool Capture(Key key, ModifierKeys mods)
            {
                if (key == Key.Tab || key == Key.Enter || key == Key.Escape ||
                    (key == Key.F4 && mods == ModifierKeys.Alt)) return false;
                if (key == Key.LeftCtrl || key == Key.RightCtrl || key == Key.LeftAlt || key == Key.RightAlt ||
                    key == Key.LeftShift || key == Key.RightShift || key == Key.LWin || key == Key.RWin)
                    return true;
                uint chord = ((uint)KeyInterop.VirtualKeyFromKey(key) << 16) | (uint)mods;
                Changed(ShortcutSet.Valid(chord) ? chord : 0);
                return true;
            }
        }

        internal DockPanel ShortcutEditor(Action close)
        {
            var draft = c.Shortcuts.Draft();
            var fields = new ShortcutInput[ShortcutSet.Count];
            var actions = new[] { L.Text("Increase brightness by one step"), L.Text("Decrease brightness by one step") }
                .Concat(PresetNames).ToArray();
            var form = new StackPanel { Margin=new Thickness(22,14,22,12) };
            var directions = Text(L.Text("Select a field and press Ctrl+Alt, Ctrl+Shift or Alt+Shift with a letter, digit, F1–F11, +, − or a navigation key."),14,false);
            directions.TextWrapping = TextWrapping.Wrap;
            directions.Margin = new Thickness(0,0,0,8);
            form.Children.Add(directions);

            var style = (Style)Window.FindResource(typeof(Button));
            var defaults = new Button { Style=style, Content=L.Text("Reset to defaults") };
            var cancel = new Button { Style=style, Content=L.Text("Discard"), IsCancel=true };
            var commit = new Button { Style=style, Content=L.Text("Save"), IsDefault=true,
                Foreground=Color("#9A3D0D"), Background=Color("#FFF0DC") };
            var notice = Text("",13,false);
            notice.TextWrapping = TextWrapping.Wrap;
            notice.Margin = new Thickness(0,0,0,10);
            Action<string> refresh = error => {
                bool valid = true;
                for (int i=0; i<fields.Length; i++) {
                    uint chord = draft[i];
                    bool duplicate = draft.Count(x => x == chord) > 1;
                    bool invalid = chord == 0 || duplicate;
                    if (invalid) valid = false;
                    if (duplicate && chord != 0) error = L.Text("Use a different shortcut for each action.");
                    fields[i].Text = chord == 0 ? "—" : ShortcutSet.Name(chord);
                    fields[i].BorderBrush = Color(invalid ? "#9A3D0D" : "#E2E5F0");
                }
                directions.Foreground = Color(draft.Contains(0u) ? "#9A3D0D" : "#606880");
                commit.IsEnabled = valid;
                commit.Opacity = valid ? 1 : .5;
                notice.Foreground = Color(error.Length == 0 ? "#606880" : "#9A3D0D");
                notice.Text = error.Length > 0 ? error : CanRegisterKeys() ?
                    L.Text("On some keyboard layouts these shortcuts may conflict with AltGr.") :
                    L.Text("Availability is checked when global shortcuts become active.");
            };
            for (int i=0; i<fields.Length; i++) {
                int index = i;
                var field = fields[i] = new ShortcutInput {
                    Style=(Style)Window.FindResource(typeof(TextBox)),
                    IsReadOnly=true, ContextMenu=null, Width=192, FontSize=14, Padding=new Thickness(6),
                    Background=Color("#F6F6FB"), Foreground=Color("#20243C"), FlowDirection=FlowDirection.LeftToRight,
                    HorizontalContentAlignment=HorizontalAlignment.Center, VerticalAlignment=VerticalAlignment.Center
                };
                AutomationProperties.SetName(field,actions[i]);
                InputMethod.SetIsInputMethodEnabled(field,false);
                field.Changed = value => { draft[index] = value; refresh(""); field.SelectAll(); };
                field.GotKeyboardFocus += delegate { field.SelectAll(); };
                var line = new DockPanel { Margin=new Thickness(0,5,0,5) };
                DockPanel.SetDock(field,Dock.Right);
                line.Children.Add(field);
                var label = Text(actions[i],14,true);
                label.TextWrapping = TextWrapping.Wrap;
                label.Margin = new Thickness(0,0,12,0);
                line.Children.Add(label);
                form.Children.Add(line);
            }
            defaults.Click += delegate { draft = ShortcutSet.Default.Draft(); refresh(""); };
            commit.Click += delegate {
                var next = ShortcutSet.Create(draft);
                if (next == null) return;
                string error = CommitShortcuts(next);
                if (error.Length == 0) close();
                else refresh(error);
            };
            fields[0].Loaded += delegate { fields[0].Focus(); };
            refresh("");
            var footer = new StackPanel { Margin=new Thickness(22,0,22,14) };
            footer.Children.Add(notice);
            var buttons = new WrapPanel { HorizontalAlignment=HorizontalAlignment.Right };
            foreach (var action in new[] { defaults, cancel, commit }) {
                action.Margin = new Thickness(6,3,0,0);
                buttons.Children.Add(action);
            }
            footer.Children.Add(buttons);
            DockPanel.SetDock(footer,Dock.Bottom);
            var root = new DockPanel { Background=Color("#FFFFFF") };
            root.Children.Add(footer);
            root.Children.Add(new ScrollViewer { Content=form, VerticalScrollBarVisibility=ScrollBarVisibility.Auto });
            return root;
        }
    }
}
