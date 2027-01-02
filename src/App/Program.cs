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
[assembly: AssemblyVersion("2.0.0.0")]
[assembly: AssemblyFileVersion("2.0.0.20")]
[assembly: AssemblyInformationalVersion("2.0.0")]
[assembly: System.Runtime.InteropServices.DefaultDllImportSearchPaths(System.Runtime.InteropServices.DllImportSearchPath.System32)]

namespace LumaPair
{
    internal sealed class Program : IDisposable
    {
        readonly Application app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        readonly DeferredSave saveTimer;
        Config config;
        readonly Engine engine;
        Interface ui;
        readonly Hotkeys hotkeys;
        readonly Forms.NotifyIcon tray;
        readonly WheelInput wheel;
        Forms.ContextMenuStrip menu;
        readonly System.Drawing.Icon icon;
        readonly RegisteredWaitHandle activation;
        bool exiting;

        Program(EventWaitHandle activate)
        {
            config = Prefs.Load();
            saveTimer=new DeferredSave(()=>Prefs.Save(config),
                ()=>MessageBox.Show(Prefs.SaveFailure(L.Text("Could not save settings to your Windows profile.")),"LumaPair"));
            L.Select(config.Language);
            hotkeys = new Hotkeys(n => ui.QuickAdjust(n), i => ui.QuickPreset(i));
            Theme.Select(Theme.Read(config.ThemeChoice));
            ui = CreateInterface(config);
            app.SessionEnding += delegate { exiting=true; };
            app.Exit += delegate { exiting=true; hotkeys.Dispose(); };
            app.DispatcherUnhandledException += delegate(object sender, DispatcherUnhandledExceptionEventArgs e) {
                if (exiting) return;
                e.Handled = true;
                MessageBox.Show(L.Text("LumaPair will close. Check your display connections and start the app again."),
                    "LumaPair",MessageBoxButton.OK,MessageBoxImage.Warning);
                Exit();
            };
            Microsoft.Win32.SystemEvents.UserPreferenceChanged += PreferenceChanged;
            menu = CreateMenu();
            icon = System.Drawing.Icon.ExtractAssociatedIcon(Assembly.GetExecutingAssembly().Location);
            tray = new Forms.NotifyIcon { Icon = icon, Text="LumaPair", ContextMenuStrip=menu, Visible=true };
            wheel = new WheelInput(tray, n => { if (!exiting && config.TrayWheel) ui.QuickAdjust(n); },
                (device,n) => { if (!exiting && config.ScreenWheel) ui.WheelOnDisplay(device,n); });
            wheel.AvailabilityChanged = ok => { if (!exiting) ui.RefreshFlyouts(ok); };
            tray.MouseClick += delegate(object sender, Forms.MouseEventArgs e) {
                if (e.Button != Forms.MouseButtons.Left || exiting) return;
                if (!config.QuickTray) Open();
                else ui.Popup(Open);
            };
            tray.MouseDoubleClick += delegate(object sender, Forms.MouseEventArgs e) {
                if (e.Button == Forms.MouseButtons.Left) Open();
            };
            activation = ThreadPool.RegisterWaitForSingleObject(activate,
                delegate { if (!exiting) app.Dispatcher.BeginInvoke(new Action(Open)); }, null,Timeout.Infinite,false);
            engine = new Engine(config, v => app.Dispatcher.BeginInvoke(new Action(delegate {
                if (exiting) return;
                if (v.LaptopInput!=null) {
                    if (!engine.ResumeLaptop(v,config)) return;
                    Save(false);
                }
                ui.Render(v);
                TrayStatus(v);
            })));
        }

        void TrayStatus(View v)
        {
            UpdateTray();
            string text = "LumaPair · " + (v.Conflict ? L.Text("Waiting for MonitorOff") : !config.Enabled ? ui.PauseLabel() :
                    v.Dark ? L.Text("Monitors off") : v.Level < 0 ? L.Text("No source") : v.Level+" %");
            tray.Text = text.Length <= 63 ? text : text.Substring(0,62)+"…";
        }

        Interface CreateInterface(Config profile)
        {
            bool? startup = null;
            try { startup = Prefs.AutoStart; } catch (Exception) { }
            // Rendering a candidate can discover devices or encounter unavailable
            // keys. Those changes must not reach the old profile or running agent.
            var result = new Interface(profile,startup,scan => { if (profile == config) Save(scan); },SetStartup,Exit,
                enable => hotkeys.Configure(enable,profile.Shortcuts),PolicyClient.Installed);
            result.KeysRegistered = () => hotkeys.Enabled;
            result.Window.Closing += Closing;
            result.StoreCalibration = (candidate,publish) => {
                if (exiting || result!=ui || profile!=config) throw new InvalidOperationException();
                try { ProfileFile.Commit(saveTimer.IsEnabled ? config : null,candidate,Prefs.SaveAndPublish,publish); }
                catch (Exception failure) {
                    if (failure is Prefs.WriteConflictException || failure is AggregateException) saveTimer.Stop();
                    throw;
                }
            };
            result.CalibrationSaved = () => { Save(false); saveTimer.Stop(); };
            result.TestCurve = trial => {
                if (exiting || result!=ui || profile!=config) return null;
                return engine.Preview(trial);
            };
            result.RgbEditing = () => engine.MarkRgbEditor();
            result.CurrentLayout = () => engine.CurrentLayout(result.LastView);
            result.PointSaved = check => engine.PointSaved(check);
            result.ManualRequested = () => engine.ManualRequested();
            result.RequestProbe = (id,cancel,done) => engine.Diagnose(id,cancel,
                report => { if (!exiting) app.Dispatcher.BeginInvoke(new Action(() => done(report))); });
            result.RequestControl = (id,command,cancel,done) => engine.Control(id,command,cancel,
                reply => { if (!exiting) app.Dispatcher.BeginInvoke(new Action(() => done(reply))); },result.LastView);
            result.LanguageChanged = delegate { Save(false); QueueAppearance("LanguageChoice"); };
            result.ThemeChanged = delegate { Save(false); QueueAppearance("ThemeChoice"); };
            result.ImportProfile = next => result == ui && ApplyProfile(next);
            return result;
        }

        bool ApplyProfile(Config next)
        {
            if (exiting) return false;
            bool hadKeys = hotkeys.Enabled;
            ProfileFile.KeepSession(next,config); // a pause can expire during confirmation
            try {
                // A new editor initially believes it owns no keys. Explicitly
                // release old bindings even if the imported profile disables them.
                if (hotkeys.Configure(false).Length != 0) throw new InvalidOperationException();
                L.Select(next.Language);
                Theme.Select(Theme.Read(next.ThemeChoice));
                Rebuild(next,null);
                return true;
            } catch (Exception) {
                L.Select(config.Language);
                Theme.Select(Theme.Read(config.ThemeChoice));
                if (hotkeys.Configure(hadKeys,config.Shortcuts).Length != 0)
                    ui.RetryKeys();
                return false;
            }
        }

        void PreferenceChanged(object sender, Microsoft.Win32.UserPreferenceChangedEventArgs args)
        {
            // The system event may arrive on a worker thread or while a modal editor is open.
            QueueAppearance(null);
        }

        void QueueAppearance(string focus)
        {
            if (exiting) return;
            app.Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(delegate { ChangeAppearance(focus); }));
        }

        bool deferred;
        void ChangeAppearance(string focus)
        {
            if (exiting || deferred) return;
            foreach (Window dialog in ui.Window.OwnedWindows) {
                if (!dialog.IsVisible || !dialog.ShowActivated) continue;
                deferred = true;
                dialog.Closed += delegate { deferred = false; QueueAppearance(focus); };
                return;
            }
            string previous = L.Current;
            L.Select(config.Language);
            if (!Theme.Select(Theme.Read(config.ThemeChoice)) && previous == L.Current) return;
            Rebuild(config,focus);
        }

        void Rebuild(Config next, string focus)
        {
            var old = ui;
            var window = old.Window;
            var bounds = window.RestoreBounds;
            var previousMenu = menu;
            bool activate = window.IsActive;
            bool importing = next != config;
            bool requestedKeys = next.Hotkeys;
            var replacement = CreateInterface(next);
            Forms.ContextMenuStrip nextMenu = null;
            try {
                var target = replacement.Window;
                if (!bounds.IsEmpty && bounds.Width > 0 && bounds.Height > 0) {
                    target.WindowStartupLocation = WindowStartupLocation.Manual;
                    target.Left = bounds.Left;
                    target.Top = bounds.Top;
                    target.Width = bounds.Width;
                    target.Height = bounds.Height;
                }
                target.WindowState = window.WindowState;
                if (old.LastView != null) replacement.Render(old.LastView);
                if (importing && requestedKeys && !next.Hotkeys) throw new InvalidOperationException();
                replacement.Show(old.ActivePage);
                replacement.Get<System.Windows.Controls.ScrollViewer>("Page").ScrollToVerticalOffset(
                    old.Get<System.Windows.Controls.ScrollViewer>("Page").VerticalOffset);
                nextMenu = CreateMenu();
                Action publish = delegate {
                    if (window.IsVisible) {
                        target.ShowActivated = activate;
                        target.Show();
                    }
                    tray.ContextMenuStrip = nextMenu;
                    app.MainWindow = target;
                };
                if (importing) ProfileFile.Commit(saveTimer.IsEnabled ? config : null,next,Prefs.SaveAndPublish,publish);
                else publish();
            } catch (Exception failure) {
                if (failure is Prefs.WriteConflictException || failure is AggregateException) saveTimer.Stop();
                tray.ContextMenuStrip = previousMenu;
                app.MainWindow = window;
                if (nextMenu != null) nextMenu.Dispose();
                replacement.Window.Closing -= Closing;
                replacement.Window.Close();
                throw;
            }
            config = next;
            ui = replacement;
            menu = nextMenu;
            if (importing) {
                saveTimer.Stop();
                engine.Configure(config,true);
            }
            previousMenu.Dispose();
            old.CloseFlyouts();
            window.Closing -= Closing;
            window.Close();
            if (ui.LastView != null) TrayStatus(ui.LastView);
            else UpdateTray();
            if (activate && focus != null) ui.Get<System.Windows.Controls.ComboBox>(focus).Focus();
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
                presets.DropDownItems.Add(names[i],null,delegate { ui.QuickPreset(index); });
            }
            menu.Items.Add(presets);
            var restore = new Forms.ToolStripMenuItem(L.Text("Restore source"),null,delegate { ui.ReturnToSource(); });
            menu.Items.Add(restore);
            var resumeRules = new Forms.ToolStripMenuItem(L.Text("Resume automatic brightness"),null,delegate {
                config.FollowRules=true;
                Save(false);
            });
            menu.Items.Add(resumeRules);
            var cinema = new Forms.ToolStripMenuItem();
            cinema.Click += delegate { ui.TogglePresentation(config.Presenting(DateTime.UtcNow.Ticks) ? 0 : 60); };
            menu.Items.Add(cinema);
            menu.Items.Add(L.Text("Refresh screens"),null,delegate { engine.Refresh(); });
            menu.Items.Add(new Forms.ToolStripSeparator());
            menu.Items.Add(L.Text("Quit"),null,delegate { Exit(); });
            menu.Opening += delegate {
                ui.CheckPause(DateTime.UtcNow.Ticks);
                pause.Visible = config.Enabled && !ui.Conflict;
                restore.Visible = ui.CanReturn;
                resumeRules.Visible=config.Enabled && !ui.Conflict && !config.FollowRules && config.HasBrightnessRules;
                cinema.Enabled=config.Enabled && !ui.Conflict;
                cinema.Checked=config.Presenting(DateTime.UtcNow.Ticks);
                cinema.Text=L.Text("Presentation and cinema")+" · "+(cinema.Checked?L.Text("Turn off"):Interface.Duration(60));
                presets.Enabled = ui.QuickAvailable;
                for (int i = 0; i < config.Presets.Length; i++)
                    presets.DropDownItems[i].Text = names[i] + "    " + config.Presets[i] + " %";
                toggle.Enabled = !ui.Conflict || config.Enabled;
                toggle.Text = config.Enabled ? L.Text("Pause") :
                    config.PauseEnd > 0 ? L.Text("Resume now   ·") + "   " + ui.PauseLabel() : L.Text("Resume");
            };
            Theme.StyleMenu(menu);
            return menu;
        }

        void Save(bool scan)
        {
            if (ui!=null) ui.BrightnessRevision++;
            saveTimer.Start();
            engine.Configure(config,scan);
            UpdateTray();
        }

        void UpdateTray()
        {
            bool ok = wheel.Configure(config.TrayWheel && ui.QuickAvailable, ui.WheelDevices());
            ui.RefreshFlyouts(ok);
        }
        bool SetStartup(bool value)
        {
            try { Prefs.AutoStart = value; return true; }
            catch { MessageBox.Show(L.Text("Windows blocked the change to startup settings."),"LumaPair"); return false; }
        }

        void Open()
        {
            if (exiting) return;
            ui.HidePanel();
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
            if (ui!=null && ui.DeferRgbExit(Exit)) return;
            if (ui!=null && ui.DeferBrightnessExit(Exit)) return;
            exiting = true;
            ui.CloseFlyouts();
            ui.Window.Hide();
            tray.Visible=false;
            app.Shutdown();
        }
        public void Dispose()
        {
            exiting=true;
            Microsoft.Win32.SystemEvents.UserPreferenceChanged -= PreferenceChanged;
            activation.Unregister(null);
            wheel.Dispose();
            hotkeys.Dispose();
            tray.Dispose();
            menu.Dispose();
            icon.Dispose();
            saveTimer.Flush(true);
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

    internal sealed class DeferredSave
    {
        readonly DispatcherTimer timer=new DispatcherTimer();
        readonly Action write, warn;
        bool dirty, retried, warned, warnedConflict;

        // An import must also account for an edit waiting only for shutdown.
        internal bool IsEnabled { get { return dirty; } }

        internal DeferredSave(Action write, Action warn)
        {
            this.write=write;
            this.warn=warn;
            timer.Tick+=delegate { Flush(); };
        }

        internal void Start()
        {
            timer.Stop();
            dirty=true;
            retried=false;
            timer.Interval=TimeSpan.FromMilliseconds(300);
            timer.Start();
        }

        // A committed import supersedes any queued changes to the old profile.
        internal void Stop()
        {
            timer.Stop();
            dirty=retried=warned=warnedConflict=false;
        }

        internal void Flush(bool final=false)
        {
            if (!dirty || (!final && !timer.IsEnabled)) return;
            timer.Stop();
            try { write(); }
            catch (Exception error) {
                // Retry a temporary storage failure once. A conflict or failed
                // rollback must never cause another write, including on exit.
                bool temporary=error is System.IO.IOException || error is UnauthorizedAccessException ||
                    error is TimeoutException ||
                    error is System.Security.SecurityException;
                if (temporary && !final && !retried) {
                    retried=true;
                    timer.Interval=TimeSpan.FromMilliseconds(1500);
                    timer.Start();
                    return;
                }
                // Preserve unsaved edits for shutdown without polling a failed
                // store or repeating the warning on every adjustment.
                dirty=temporary && !final;
                bool conflict=error is Prefs.WriteConflictException;
                if (!warned || (conflict && !warnedConflict)) {
                    warned=true;
                    warnedConflict=conflict;
                    warn();
                }
                return;
            }
            Stop();
        }
    }
}
