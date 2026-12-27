using System;
using System.ComponentModel;
using System.Reflection;
using System.Threading;
using System.Windows;
using System.Windows.Threading;
using Forms = System.Windows.Forms;

[assembly: AssemblyTitle("LumaPair")]
[assembly: AssemblyCompany("LumaPair")]
[assembly: AssemblyProduct("LumaPair")]
[assembly: AssemblyDescription("Brightness sync and monitor control")]
[assembly: AssemblyVersion("1.2.2.0")]
[assembly: AssemblyFileVersion("1.2.2.0")]
[assembly: System.Runtime.InteropServices.DefaultDllImportSearchPaths(System.Runtime.InteropServices.DllImportSearchPath.System32)]

namespace LumaPair
{
    internal sealed class Program : IDisposable
    {
        readonly Application app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        readonly DispatcherTimer saveTimer = new DispatcherTimer { Interval=TimeSpan.FromMilliseconds(300) };
        readonly Config config;
        readonly Engine engine;
        Interface ui;
        readonly Hotkeys hotkeys;
        readonly Forms.NotifyIcon tray;
        Forms.ContextMenuStrip menu;
        readonly System.Drawing.Icon icon;
        readonly RegisteredWaitHandle activation;
        bool exiting;

        Program(EventWaitHandle activate)
        {
            config = Prefs.Load();
            L.Select(config.Language);
            hotkeys = new Hotkeys(n => ui.Adjust(n), i => ui.ApplyPreset(i));
            ui = CreateInterface();
            app.SessionEnding += delegate { exiting=true; };
            app.Exit += delegate { exiting=true; hotkeys.Dispose(); };
            app.DispatcherUnhandledException += delegate(object sender, DispatcherUnhandledExceptionEventArgs e) {
                if (exiting) return;
                e.Handled = true;
                MessageBox.Show(L.Text("LumaPair will close. Check your display connections and start the app again."),
                    "LumaPair",MessageBoxButton.OK,MessageBoxImage.Warning);
                Exit();
            };
            saveTimer.Tick += delegate { Flush(); };
            menu = CreateMenu();
            icon = System.Drawing.Icon.ExtractAssociatedIcon(Assembly.GetExecutingAssembly().Location);
            tray = new Forms.NotifyIcon { Icon = icon, Text="LumaPair", ContextMenuStrip=menu, Visible=true };
            tray.MouseClick += delegate(object sender, Forms.MouseEventArgs e) {
                if (e.Button == Forms.MouseButtons.Left) Open();
            };
            activation = ThreadPool.RegisterWaitForSingleObject(activate,
                delegate { if (!exiting) app.Dispatcher.BeginInvoke(new Action(Open)); }, null,Timeout.Infinite,false);
            engine = new Engine(config, v => app.Dispatcher.BeginInvoke(new Action(delegate {
                if (exiting) return;
                ui.Render(v);
                TrayStatus(v);
            })));
        }

        void TrayStatus(View v)
        {
            string text = "LumaPair · " + (v.Conflict ? L.Text("Waiting for MonitorOff") : !config.Enabled ? ui.PauseLabel() :
                    v.Dark ? L.Text("Monitors off") : v.Level < 0 ? L.Text("No source") : v.Level+" %");
            tray.Text = text.Length <= 63 ? text : text.Substring(0,62)+"…";
        }

        Interface CreateInterface()
        {
            bool? startup = null;
            try { startup = Prefs.AutoStart; } catch (Exception) { }
            var result = new Interface(config,startup,Save,SetStartup,Exit,hotkeys.Configure,PolicyClient.Installed);
            result.Window.Closing += Closing;
            result.LanguageChanged = delegate {
                Save(false);
                app.Dispatcher.BeginInvoke(new Action(ChangeLanguage));
            };
            return result;
        }

        void ChangeLanguage()
        {
            if (exiting) return;
            string previous = L.Current;
            L.Select(config.Language);
            if (previous == L.Current) return;
            // Keep the controller, timers in the profile and registered hotkeys intact.
            var old = ui;
            var window = old.Window;
            var bounds = window.RestoreBounds;
            ui = CreateInterface();
            app.MainWindow = ui.Window;
            if (!bounds.IsEmpty && bounds.Width > 0 && bounds.Height > 0) {
                ui.Window.WindowStartupLocation = WindowStartupLocation.Manual;
                ui.Window.Left = bounds.Left;
                ui.Window.Top = bounds.Top;
                ui.Window.Width = bounds.Width;
                ui.Window.Height = bounds.Height;
            }
            ui.Window.WindowState = window.WindowState;
            if (old.LastView != null) {
                ui.Render(old.LastView);
                TrayStatus(old.LastView);
            }
            ui.Show("App");
            var previousMenu = menu;
            tray.ContextMenuStrip = menu = CreateMenu();
            previousMenu.Dispose();
            if (window.IsVisible) ui.Window.Show();
            window.Closing -= Closing;
            window.Close();
            ui.Get<System.Windows.Controls.ComboBox>("LanguageChoice").Focus();
        }

        Forms.ContextMenuStrip CreateMenu()
        {
            var menu = new Forms.ContextMenuStrip();
            if (L.Current == "ar") menu.RightToLeft = Forms.RightToLeft.Yes;
            menu.Items.Add(L.Text("Open LumaPair"),null,delegate { Open(); });
            var toggle = new Forms.ToolStripMenuItem(L.Text("Enable"),null,delegate { ui.Toggle(); });
            menu.Items.Add(toggle);
            var pause = new Forms.ToolStripMenuItem(L.Text("Set pause duration"));
            foreach (int n in Interface.PauseMinutes) {
                int minutes = n;
                pause.DropDownItems.Add(Interface.Duration(n),null,delegate { ui.PauseFor(minutes); });
            }
            menu.Items.Add(pause);
            var presets = new Forms.ToolStripMenuItem(L.Text("Quick presets"));
            var names = Interface.PresetNames;
            for (int i = 0; i < names.Length; i++) {
                int index = i;
                presets.DropDownItems.Add(names[i],null,delegate { ui.ApplyPreset(index); });
            }
            menu.Items.Add(presets);
            var restore = new Forms.ToolStripMenuItem(L.Text("Restore source"),null,delegate { ui.ReturnToSource(); });
            menu.Items.Add(restore);
            menu.Items.Add(L.Text("Refresh screens"),null,delegate { engine.Refresh(); });
            menu.Items.Add(new Forms.ToolStripSeparator());
            menu.Items.Add(L.Text("Quit"),null,delegate { Exit(); });
            menu.Opening += delegate {
                ui.CheckPause(DateTime.UtcNow.Ticks);
                pause.Visible = config.Enabled && !ui.Conflict;
                restore.Visible = ui.CanReturn;
                presets.Enabled = ui.CanApplyMode();
                for (int i = 0; i < config.Presets.Length; i++)
                    presets.DropDownItems[i].Text = names[i] + "    " + config.Presets[i] + " %";
                toggle.Enabled = !ui.Conflict || config.Enabled;
                toggle.Text = config.Enabled ? L.Text("Pause") :
                    config.PauseEnd > 0 ? L.Text("Resume now   ·") + "   " + ui.PauseLabel() : L.Text("Resume");
            };
            return menu;
        }

        void Save(bool scan)
        {
            saveTimer.Stop();
            saveTimer.Start();
            engine.Configure(config,scan);
        }
        void Flush()
        {
            if (!saveTimer.IsEnabled) return;
            saveTimer.Stop();
            try { Prefs.Save(config); }
            catch { MessageBox.Show(L.Text("Could not save settings to your Windows profile."),"LumaPair"); }
        }
        bool SetStartup(bool value)
        {
            try { Prefs.AutoStart = value; return true; }
            catch { MessageBox.Show(L.Text("Windows blocked the change to startup settings."),"LumaPair"); return false; }
        }

        void Open()
        {
            if (exiting) return;
            if (!ui.Window.IsVisible) { ui.Window.Show(); engine.Refresh(); }
            if (ui.Window.WindowState == WindowState.Minimized) ui.Window.WindowState = WindowState.Normal;
            ui.Window.Activate();
        }
        void Closing(object sender, CancelEventArgs e)
        {
            if (exiting) return;
            e.Cancel = true;
            if (config.ToTray) ui.Window.Hide();
            else app.Dispatcher.BeginInvoke(new Action(Exit));
        }
        void Exit()
        {
            if (exiting) return;
            exiting = true;
            ui.Window.Hide();
            tray.Visible=false;
            app.Shutdown();
        }
        public void Dispose()
        {
            exiting=true;
            activation.Unregister(null);
            hotkeys.Dispose();
            tray.Dispose();
            menu.Dispose();
            icon.Dispose();
            Flush();
            engine.Dispose();
        }

        [STAThread]
        internal static int Main(string[] args)
        {
            if (args.Length > 0 && args[0] == "--io") return Transport.Child(args);
            if (args.Length == 1 && args[0] == "--service") {
                if (Environment.UserInteractive) return 2;
                using (var service = new LumaService())
                    System.ServiceProcess.ServiceBase.Run(service);
                return 0;
            }
            bool migrate = args.Length == 1 && args[0] == "--migrate";
            if (!migrate && (args.Length > 1 || (args.Length == 1 && args[0] != "--tray"))) return 2;
            int result = LegacyUpgrade.Run();
            if (result != 0 && result != 3010) {
                L.Select("system");
                string warning = result == 32 ?
                    L.Text("Close the old LumaPair from the tray, then reopen the new version to finish the update.") :
                    L.Text("Could not finish the update.") + " (" + result + ")";
                MessageBox.Show(warning, "LumaPair", MessageBoxButton.OK, MessageBoxImage.Warning);
                return result;
            }
            if (migrate) return result;
            bool first;
            try {
                using (var activate = new EventWaitHandle(false,EventResetMode.AutoReset,@"Local\LumaPair.Main.1",out first)) {
                    if (!first) { if (args.Length == 0) activate.Set(); return 0; }
                    using (var program = new Program(activate)) {
                        if (args.Length == 0) program.ui.Window.Show();
                        return program.app.Run();
                    }
                }
            } catch (Exception e) {
                MessageBox.Show(L.Text("Could not start LumaPair. Check access to your Windows profile.") + "\n"+e.GetBaseException().Message,
                    "LumaPair",MessageBoxButton.OK,MessageBoxImage.Error);
                return 1;
            }
        }
    }
}
