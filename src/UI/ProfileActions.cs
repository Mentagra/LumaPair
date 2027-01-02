using System;
using System.Diagnostics;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using Microsoft.Win32;

namespace LumaPair
{
    internal sealed partial class Interface
    {
        internal Func<Config,bool> ImportProfile;

        Button FileAction(string name, string label, string symbol)
        {
            var content = new StackPanel { Orientation=Orientation.Horizontal };
            content.Children.Add(new TextBlock {
                Text=symbol, FontFamily=new System.Windows.Media.FontFamily("Segoe MDL2 Assets"),
                FontWeight=FontWeights.Normal, FontSize=15, VerticalAlignment=VerticalAlignment.Center,
                Margin=new Thickness(0,0,8,0)
            });
            content.Children.Add(new TextBlock { Text=label, VerticalAlignment=VerticalAlignment.Center });
            var button = new Button { Name=name, Content=content, Padding=new Thickness(11,6,11,6),
                Margin=new Thickness(0,4,9,0) };
            Window.RegisterName(name,button);
            AutomationProperties.SetName(button,label);
            return button;
        }

        void BuildFiles()
        {
            var panel = Get<StackPanel>("App");
            var actions = new WrapPanel { Margin=new Thickness(1,10,0,0) };
            var export = FileAction("ExportProfile",L.Text("Export profile"),"\uE74E");
            var import = FileAction("ImportProfile",L.Text("Import profile"),"\uE8E5");
            var check = FileAction("CheckUpdates",L.Text("Check for updates"),"\uE895");
            export.ToolTip = ProfilePrivacy();
            import.ToolTip = L.Text("Brightness and rules apply immediately. Startup, pauses and timers stay unchanged.");
            check.ToolTip = "https://github.com/Mentagra/LumaPair/releases/latest";
            export.Click += delegate { ExportSettings(); };
            import.Click += delegate { ImportSettings(); };
            check.Click += delegate { CheckUpdates(check); };
            actions.Children.Add(export);
            actions.Children.Add(import);
            actions.Children.Add(check);
            panel.Children.Insert(panel.Children.Count-1,actions);
        }

        static string ProfilePrivacy()
        {
            return L.Text("This file includes screen names and identifiers. Keep it private.")+"\n"+
                L.Text("Workspaces")+" · "+L.Text("Saved groups")+" · "+L.Text("Weekly schedule")+" · "+L.Text("App profiles");
        }

        void ExportSettings()
        {
            var dialog = new SaveFileDialog { Title=L.Text("Export profile"), FileName="LumaPair.json",
                Filter="LumaPair (*.json)|*.json", DefaultExt=".json", AddExtension=true, OverwritePrompt=true };
            try {
                if (dialog.ShowDialog(Window) != true || !Window.IsVisible) return;
                ProfileFile.Save(dialog.FileName,c);
            } catch (Exception) {
                if (Window.IsVisible) MessageBox.Show(Window,L.Text("Could not export the profile."),"LumaPair");
                return;
            }
            MessageBox.Show(Window,L.Text("Profile saved.") + "\n\n" +
                ProfilePrivacy(),"LumaPair");
        }

        void ImportSettings()
        {
            var dialog = new OpenFileDialog { Title=L.Text("Import profile"), Filter="LumaPair (*.json)|*.json",
                CheckFileExists=true, Multiselect=false };
            Config next;
            try {
                if (dialog.ShowDialog(Window) != true || !Window.IsVisible) return;
                next = ProfileFile.Load(dialog.FileName,c);
            } catch (Exception) {
                if (Window.IsVisible)
                    MessageBox.Show(Window,L.Text("Choose a valid LumaPair JSON file up to 256 KB."),"LumaPair");
                return;
            }
            var screens = CurrentScreens();
            if (screens.Length == 0) {
                MessageBox.Show(Window,L.Text("No screens found. Check the cable and click Refresh."),"LumaPair");
                return;
            }
            try { PrepareImport(next,screens); }
            catch (System.IO.InvalidDataException) {
                MessageBox.Show(Window,L.Text("Choose a valid LumaPair JSON file up to 256 KB."),"LumaPair");
                return;
            }
            var preview = new Window { Owner=Window, Language=Window.Language, FlowDirection=Window.FlowDirection,
                Title=L.Text("Import profile"), Icon=Window.Icon, ShowInTaskbar=false, FontFamily=Window.FontFamily,
                WindowStartupLocation=WindowStartupLocation.CenterOwner, ResizeMode=ResizeMode.NoResize,
                SizeToContent=SizeToContent.Height, Width=Math.Min(510,SystemParameters.WorkArea.Width-16),
                MaxHeight=SystemParameters.WorkArea.Height-16 };
            Theme.StyleWindow(preview);
            preview.Content = ProfilePreview(next,delegate { preview.DialogResult=true; });
            if (preview.ShowDialog() != true || !Window.IsVisible) return;
            if (!screens.SequenceEqual(CurrentScreens())) {
                MessageBox.Show(Window,L.Text("Screen disconnected or connection changed"),"LumaPair");
                return;
            }
            if (ImportProfile == null || !ImportProfile(next))
                MessageBox.Show(Window,Prefs.SaveFailure(L.Text("Could not apply the profile. Check shortcuts and write permissions.")),"LumaPair");
        }

        string[] CurrentScreens()
        {
            return view==null ? new string[0] : view.Panels.Select(p=>p.Id).Where(Config.ValidId)
                .OrderBy(id=>id,StringComparer.Ordinal).ToArray();
        }

        internal void PrepareImport(Config next, string[] screens)
        {
            // A profile from another computer must not trigger first-run discovery
            // and authorize brightness or full power-off on unrelated local screens.
            next.Known.UnionWith(c.Known);
            next.Known.UnionWith(screens);
            next.Known.UnionWith(next.Linked);
            next.Known.UnionWith(next.Blackout);
            ProfileFile.ValidateServiceSize(next);
        }

        internal FrameworkElement ProfilePreview(Config next, Action approve)
        {
            var body = new DockPanel { Margin=new Thickness(20) };
            var buttons = new WrapPanel { HorizontalAlignment=HorizontalAlignment.Right, Margin=new Thickness(0,14,0,0) };
            var cancel = new Button { Content=L.Text("Cancel"), IsDefault=true, IsCancel=true };
            var commit = new Button { Content=L.Text("Replace profile"), Margin=new Thickness(10,0,0,0),
                Background=Color("#FFF0DC"), Foreground=Color("#9A3D0D") };
            commit.Click += delegate { approve(); };
            cancel.Style = commit.Style = (Style)Window.FindResource(typeof(Button));
            buttons.Children.Add(cancel);
            buttons.Children.Add(commit);
            DockPanel.SetDock(buttons,Dock.Bottom);
            body.Children.Add(buttons);

            var fields = new StackPanel();
            var head = Text(L.Text("Replace the current profile?"),19,true);
            head.TextWrapping = TextWrapping.Wrap;
            fields.Children.Add(head);
            var warning = Text(L.Text("Brightness and rules apply immediately. Startup, pauses and timers stay unchanged."),13,false);
            warning.TextWrapping = TextWrapping.Wrap;
            warning.Margin = new Thickness(0,7,0,12);
            fields.Children.Add(warning);
            Action<string,string> row = (name,value) => {
                var line = new DockPanel { Margin=new Thickness(0,4,0,4) };
                var key = Text(name,13,false);
                key.TextWrapping = TextWrapping.Wrap;
                key.Width = 232;
                var item = Text(value,13,true);
                item.TextWrapping = TextWrapping.Wrap;
                item.TextAlignment = TextAlignment.Right;
                line.Children.Add(key);
                line.Children.Add(item);
                fields.Children.Add(line);
            };
            Func<bool,string> flag = on => on ? L.Text("Yes") : L.Text("No");
            int lang = Array.IndexOf(L.Codes,next.Language);
            row(L.Text("Language"),lang < 0 ? L.Text("Use Windows language") : L.Names[lang]);
            row(L.Text("Theme"),new[] { L.Text("Match Windows"), L.Text("Light"), L.Text("Dark") }[next.ThemeChoice]);
            var panels=view==null ? new Panel[0] : view.Panels.Where(p=>Config.ValidId(p.Id)).ToArray();
            Func<Panel,string> nameOf=p=>next.Alias(p.Id).Length>0?next.Alias(p.Id):L.Device(p.Name);
            Func<Func<Panel,bool>,string> names=include=>{
                string list=String.Join(", ",panels.Where(include).Select(nameOf));
                return list.Length>0 ? list : "—";
            };
            row(L.Text("My screens"),panels.Length.ToString());
            row(L.Text("Sync"),names(p=>next.Linked.Contains(p.Id)));
            row(L.Text("Turn off monitors"),names(p=>!p.BuiltIn && next.Blackout.Contains(p.Id)));
            var chosen=panels.FirstOrDefault(p=>p.Id==next.Source);
            string source=next.Source==Config.Adaptive ? L.Text("Last screen adjusted") :
                next.Source=="auto" ? L.Text("Built-in laptop display") :
                chosen!=null ? nameOf(chosen) : L.Text("Selected screen unavailable");
            row(L.Text("Brightness source"),next.Source == "manual" ?
                L.Text("Manual slider") + " · " + next.Manual+" %" : source);
            row(L.Text("Quick presets"),String.Join(" · ",next.Presets.Select(n => n+"%")));
            row(L.Text("When the lid closes"),flag(next.Lid));
            row(L.Text("Stay awake with the lid closed when plugged in"),flag(next.Hold));
            row(L.Text("Fully power off monitors"),names(p=>!p.BuiltIn && next.Blackout.Contains(p.Id)
                && next.EffectiveMode(p.Id)==5));
            row(L.Text("Global shortcuts"),flag(next.Hotkeys));
            row(L.Text("Alt + wheel adjusts the screen under the pointer"),flag(next.ScreenWheel));
            body.Children.Add(new ScrollViewer { Content=fields, VerticalScrollBarVisibility=ScrollBarVisibility.Auto });
            return new Border { Background=Color("#FFFFFF"), Child=body };
        }

        async void CheckUpdates(Button check)
        {
            if (!check.IsEnabled) return;
            object previous = check.Content;
            check.IsEnabled = false;
            check.Content = L.Text("Checking GitHub…");
            Version latest;
            try { latest = await UpdateCheck.Check(); }
            catch (Exception) {
                if (Window.IsVisible) MessageBox.Show(Window,L.Text("Could not check GitHub. Try again later."),"LumaPair");
                return;
            } finally {
                check.IsEnabled = true;
                check.Content = previous;
            }
            if (!Window.IsVisible) return;
            if (!UpdateCheck.IsUpdate(latest)) {
                MessageBox.Show(Window,L.Text("You have the latest version.") + "\n\nLumaPair " + VersionText,"LumaPair");
                return;
            }
            string message = "LumaPair " + VersionText + "  →  " + latest + "\n\n" +
                L.Text("An update is available. Open the release on GitHub?");
            if (MessageBox.Show(Window,message,"LumaPair",MessageBoxButton.YesNo,MessageBoxImage.Information,
                MessageBoxResult.No) != MessageBoxResult.Yes) return;
            try { Process.Start(new ProcessStartInfo(UpdateCheck.Tag + latest.ToString(3)) { UseShellExecute=true }); }
            catch (Exception) { MessageBox.Show(Window,UpdateCheck.Tag + latest.ToString(3),"LumaPair"); }
        }
    }
}
