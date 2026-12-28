using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace LumaPair
{
    internal static partial class Tests
    {
        static int checks;
        static void Expect(bool ok,string name)
        {
            ++checks;
            if (!ok) throw new Exception("Failed: "+name);
        }
        static void Image(FrameworkElement root,string folder,string name,int w,int h)
        {
            var bmp = new RenderTargetBitmap(w,h,96,96,PixelFormats.Pbgra32);
            bmp.Render(root);
            var enc = new PngBitmapEncoder();
            enc.Frames.Add(BitmapFrame.Create(bmp));
            using (var file = File.Create(Path.Combine(folder,name+".png"))) enc.Save(file);
        }

        static void Capture(Interface ui,string folder,string page,int w,int h,string name,bool bottom=false)
        {
            ui.Show(page);
            FrameworkElement root = ui.Get<DockPanel>("Root");
            root.Measure(new Size(w,h));
            root.Arrange(new Rect(0,0,w,h));
            root.UpdateLayout();
            if (bottom) {
                ui.Get<ScrollViewer>("Page").ScrollToEnd();
                root.UpdateLayout();
            }
            Image(root,folder,name,w,h);
            Expect(root.ActualWidth == w,"layout "+name);
            if (h == 697) Expect(ui.Get<ScrollViewer>("Page").ScrollableHeight < 1, "default height "+name);
        }

        static IEnumerable<T> Controls<T>(DependencyObject parent) where T : FrameworkElement
        {
            foreach (object item in LogicalTreeHelper.GetChildren(parent)) {
                var child = item as FrameworkElement;
                if (child == null) continue;
                if (child is T) yield return (T)child;
                foreach (var nested in Controls<T>(child)) yield return nested;
            }
        }

        static void About(Interface ui,string folder)
        {
            // Render the actual dialog body without showing a modal window,
            // opening a mail client or touching the user's clipboard.
            var open = ui.Get<Button>("About");
            Expect(open.IsEnabled && open.Focusable && open.ActualWidth > 0 &&
                (string)open.Content == "О программе", "about action on settings page");
            var body = ui.AboutContent();
            TextElement.SetFontFamily(body,ui.Window.FontFamily);
            body.Measure(new Size(Double.PositiveInfinity,Double.PositiveInfinity));
            int w = (int)Math.Ceiling(body.DesiredSize.Width), h = (int)Math.Ceiling(body.DesiredSize.Height);
            body.Arrange(new Rect(0,0,w,h));
            body.UpdateLayout();
            Image(body,folder,"about",w,h);
            var text = Controls<TextBlock>(body).ToArray();
            Expect(text.Any(t => t.Name=="Author" && t.Text=="Антон Цуканов (Mentagra)"), "about author");
            string version = typeof(Interface).Assembly.GetName().Version.ToString(3);
            Expect(text.Any(t => t.Text.Contains(version)), "about build version");
            var link = text.SelectMany(t => t.Inlines.OfType<Hyperlink>()).Single(l => l.Name=="Email");
            string address = link.Inlines.OfType<Run>().Single().Text;
            Expect(address=="anton.tsu@gmail.com" && link.NavigateUri.OriginalString=="mailto:"+address, "about email target");
            Expect(Controls<Button>(body).Any(b => AutomationProperties.GetName(b)=="Скопировать адрес электронной почты"),
                "about copy action");
            Expect(Controls<Button>(body).Any(b => b.IsDefault && b.IsCancel), "about keyboard close");
        }

        static void Modes(string folder,List<Panel> displays)
        {
            var c = new Config { Enabled=true };
            var view = new View { Level=64, Status="Синхронизация включена",
                Panels=displays.Select(p=>p.Copy()).ToList() };
            int saved = 0;
            var ui = new Interface(c,true,b=>++saved,b=>true,delegate{});
            ui.Render(view);
            var tab = ui.Get<RadioButton>("ModesTab");
            tab.IsChecked = true;
            var page = ui.Get<StackPanel>("Modes");
            Expect(page.Visibility==Visibility.Visible && ui.Get<StackPanel>("Screens").Visibility==Visibility.Collapsed,
                "modes tab navigation");
            Capture(ui,folder,"Modes",802,697,"modes");
            Capture(ui,folder,"Modes",646,460,"modes-small");
            var buttons = Controls<Button>(page).ToArray();
            var presets = Enumerable.Range(1,4).Select(i=>buttons.Single(b=>
                AutomationProperties.GetAcceleratorKey(b)=="Alt+"+i)).ToArray();
            var fields = Controls<ComboBox>(page).ToArray();
            var edit = fields.Single(b=>AutomationProperties.GetName(b)=="Яркость режима «Чтение»");
            int before = saved;
            edit.SelectedItem = "47 %";
            Expect(saved>before && c.Presets[1]==47 && c.Source=="auto", "edit a preset without applying it");
            for (int i=0;i<4;i++) {
                ui.Show("Modes");
                before = saved;
                presets[i].RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Expect(saved>before && c.Source=="manual" && c.Manual==c.Presets[i], "apply preset "+i);
            }

            ui.Show("Modes");
            var step = fields.Single(b=>AutomationProperties.GetName(b)=="Шаг изменения яркости");
            step.SelectedItem = "10 %";
            Expect(c.Step==10, "brightness step selection");
            ui.Adjust(1);
            ui.Adjust(1);
            Expect(c.Manual==100 && ui.Get<Slider>("Level").Value==100, "upper step limit");
            ui.Adjust(-1);
            Expect(c.Manual==90 && ui.Get<TextBlock>("Value").Text=="90 %", "step updates the slider label");
            ui.ApplyPreset(0);
            ui.Adjust(-1);
            ui.Adjust(-1);
            Expect(c.Manual==0 && ui.Get<Slider>("Level").Value==0, "lower step limit");
            var rows = ui.Get<StackPanel>("MonitorRows");
            var offsets = Controls<ComboBox>(rows).ToArray();
            Expect(offsets.Length==2 && offsets.All(x=>x.IsEnabled), "manual offset controls for both displays");
            offsets[1].SelectedItem = "+7";
            Expect(c.Offset(displays[1].Id)==7 && c.Offset(displays[0].Id)==0, "offset only affects the chosen screen");
            var sync = Controls<CheckBox>(rows).First(x=>AutomationProperties.GetName(x).EndsWith(displays[1].Name));
            sync.IsChecked = false;
            sync.RaiseEvent(new RoutedEventArgs(CheckBox.ClickEvent));
            Expect(!offsets[1].IsEnabled && c.Offset(displays[1].Id)==7, "unlinked offset is preserved");
            sync.IsChecked = true;
            sync.RaiseEvent(new RoutedEventArgs(CheckBox.ClickEvent));
            Expect(offsets[1].IsEnabled && c.Linked.Contains(displays[1].Id), "relink restores offset control");
            var idle = Controls<CheckBox>(page).Single(x=>AutomationProperties.GetName(x)=="При бездействии");
            idle.IsChecked = true;
            idle.RaiseEvent(new RoutedEventArgs(CheckBox.ClickEvent));
            Expect(c.DimIdle && !c.Idle, "idle dimming is independent of blanking");

            var timer = buttons.Single(b=>Object.Equals(b.Content,"Запустить"));
            var presentation = ui.Get<Button>("PresentationButton");
            presentation.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Expect(c.Presenting(DateTime.UtcNow.Ticks) && c.TimerEnd==0,"presentation leaves the brightness timer alone");
            presentation.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Expect(!c.Presenting(DateTime.UtcNow.Ticks) && c.TimerEnd==0,"cancel presentation independently");
            var minutes = fields.Single(b=>AutomationProperties.GetName(b)=="Длительность таймера");
            var cap = fields.Single(b=>AutomationProperties.GetName(b)=="Предел яркости по таймеру");
            minutes.SelectedItem = "30 мин";
            cap.SelectedItem = "40 %";
            long start = DateTime.UtcNow.Ticks;
            timer.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Expect(c.TimerEnd>=start+TimeSpan.FromMinutes(30).Ticks && c.TimerCap==40 &&
                !minutes.IsEnabled && !cap.IsEnabled && Object.Equals(timer.Content,"Отменить"), "start and lock timer");
            Capture(ui,folder,"Modes",802,697,"modes-timer");
            ui.Toggle();
            ui.Render(view);
            int previous = c.Manual;
            Expect(!c.Enabled && presets.All(b=>!b.IsEnabled) && timer.IsEnabled, "pause allows timer cancellation");
            presets[0].RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            ui.Adjust(1);
            Expect(c.Manual==previous, "paused mode action does not change brightness");
            timer.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Expect(c.TimerEnd==0 && minutes.IsEnabled && cap.IsEnabled && !timer.IsEnabled, "cancel on pause");
            ui.Toggle();
            view.Conflict = true;
            ui.Render(view);
            Expect(presets.All(b=>!b.IsEnabled) && !timer.IsEnabled, "conflict blocks presets and starting timer");
            view.Conflict = false;
            c.TimerEnd = DateTime.UtcNow.AddSeconds(-1).Ticks;
            ui.Render(view);
            Expect(timer.IsEnabled && minutes.IsEnabled && cap.IsEnabled && Object.Equals(timer.Content,"Запустить"),
                "expired timer is editable");
            ui.Window.Close();
        }

        static void ButtonLayout(List<Panel> displays)
        {
            var c = new Config { Step=7 };
            var view = new View { Level=64, Status="Синхронизация включена",
                Panels=displays.Select(p=>p.Copy()).ToList() };
            int saves = 0;
            var ui = new Interface(c,true,b=>++saves,b=>true,delegate{});
            ui.Render(view);
            var plus = ui.Get<Button>("Increase");
            var minus = ui.Get<Button>("Decrease");
            Expect(plus.IsEnabled && minus.IsEnabled && plus.Width>=32 && minus.Width>=32,"step buttons");
            plus.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Expect(c.Source=="manual" && c.Manual==71,"increase from source by selected step");
            minus.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Expect(c.Manual==64,"decrease by selected step");
            ui.Toggle();
            int before = saves;
            plus.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Expect(!minus.IsEnabled && !plus.IsEnabled && c.Manual==64 && before==saves &&
                (string)ui.Get<Button>("Pause").Tag=="Resume","paused step buttons and resume affordance");
            ui.Toggle();
            ui.Show("Events");
            var offRules = ui.Get<StackPanel>("OffRules");
            var lid = Controls<CheckBox>(offRules).First();
            var action = Controls<Button>(offRules).First();
            before = saves;
            action.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Expect(lid.IsChecked==false && !c.Lid && saves==before+1,"label toggles the same setting once");
            action.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Expect(lid.IsChecked==true && c.Lid && saves==before+2,"label restores the setting");
            var go = ui.Get<Button>("SelectMonitors");
            Expect(go.Visibility==Visibility.Visible && c.Blackout.Count!=0,"always offer monitor selection");
            go.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Expect(ui.Get<RadioButton>("ScreensTab").IsChecked==true,"direct return to screens");
            ui.Window.Close();
        }

        static void Actions(string folder,List<Panel> displays)
        {
            var c = new Config();
            int saved = 0;
            bool busy = false;
            var requests = new List<bool>();
            var ui = new Interface(c,false,b=>++saved,b=>true,delegate{},enable => {
                requests.Add(enable);
                return enable && busy ? "Сочетание Ctrl+Alt+1 уже занято. Системные сочетания LumaPair отключены." : "";
            });
            var v = new View { Level=64, Status="Синхронизация включена",
                Panels=displays.Select(p=>p.Copy()).ToList() };
            var desk = v.Panels[1];
            desk.Percent = 43;
            ui.Render(v);
            var source = ui.Get<ComboBox>("Source");
            var back = ui.Get<Button>("ReturnSource");
            var pause = ui.Get<Button>("Pause");
            var level = ui.Get<Slider>("Level");
            var status = ui.Get<TextBlock>("Status");
            var keys = Controls<CheckBox>(ui.Get<StackPanel>("Modes")).Single(x =>
                AutomationProperties.GetName(x) == "Системные сочетания клавиш");
            Action<bool> pressKeys = on => {
                keys.IsChecked = on;
                keys.RaiseEvent(new RoutedEventArgs(CheckBox.ClickEvent));
            };
            Expect(requests.Count==0 && !c.Hotkeys && !ui.CanReturn,"new profile does not reserve shortcuts");
            pressKeys(true);
            ui.Render(v);
            Expect(requests.SequenceEqual(new[]{true}),"enable system shortcuts once");
            source.SelectedIndex = 2;
            Expect(c.Source==desk.Id && level.Value==43,"source switches to actual panel level immediately");
            ui.Adjust(1);
            Expect(c.Manual==48 && c.LastSource==desk.Id && ui.CanReturn,"adjust uses the selected source");
            ui.ApplyPreset(1);
            Expect(c.LastSource==desk.Id && back.Visibility==Visibility.Visible,"preset keeps previous source");
            v.Panels.RemoveAt(1);
            ui.Render(v);
            ui.ReturnToSource();
            Expect(!ui.CanReturn && c.Source=="manual" && back.Visibility==Visibility.Collapsed,
                "missing source never silently falls back to a different display");
            desk.Percent=58;
            v.Panels.Add(desk);
            ui.Render(v);
            back.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Expect(c.Source==desk.Id && level.Value==58 && !ui.CanReturn,"reconnected source supplies its current value");
            source.SelectedIndex=0;
            source.SelectedIndex=1;
            Expect(c.LastSource=="auto" && c.Manual==64 && ui.CanReturn,"manual via picker also remembers auto");
            c.SetOffset(desk.Id,-6);
            var second = v.Panels[0].Copy();
            second.Id=new string('F',64);
            v.Panels.Add(second);
            ui.Render(v);
            Expect(!ui.CanReturn,"two usable internal screens are ambiguous");
            v.Panels.Remove(second);
            ui.Render(v);
            int before=saved;
            bool closed=false;
            var editor=ui.NameEditor(desk,delegate { closed=true; });
            var text=Controls<TextBox>(editor).Single();
            var submit=Controls<Button>(editor).Single(b=>b.IsDefault);
            text.Text="  Справа  ";
            editor.Measure(new Size(Double.PositiveInfinity,Double.PositiveInfinity));
            int w=(int)Math.Ceiling(editor.DesiredSize.Width), h=(int)Math.Ceiling(editor.DesiredSize.Height);
            editor.Arrange(new Rect(0,0,w,h));
            editor.UpdateLayout();
            Image(editor,folder,"rename",w,h);
            submit.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Expect(closed && saved>before && c.Alias(desk.Id)=="Справа" && desk.Name=="Studio 27",
                "save name in profile only");
            Expect(((string)source.Items[2]).StartsWith("Справа") && Controls<TextBlock>(ui.Get<StackPanel>("MonitorRows"))
                .Any(t=>t.Text=="Справа"),"rename updates row and source choices immediately");
            Capture(ui,folder,"Screens",802,697,"return");
            Capture(ui,folder,"Screens",646,590,"return-small");
            text.Text="";
            submit.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Expect(((string)source.Items[2]).StartsWith(desk.Name),"clear custom display name");
            ui.PauseFor(30);
            long end=c.PauseEnd;
            Expect(end>DateTime.UtcNow.Ticks && !c.Enabled && !level.IsEnabled && !requests.Last() &&
                status.Text.StartsWith("Пауза до") && (string)pause.Content=="Продолжить","timed pause releases keys");
            Capture(ui,folder,"Screens",802,697,"pause");
            ui.CheckPause(end-1);
            Expect(!c.Enabled && c.PauseEnd==end,"pause remains until its deadline");
            ui.CheckPause(end);
            Expect(c.Enabled && c.PauseEnd==0 && level.IsEnabled && requests.Last(),"deadline resumes automatically");
            ui.PauseFor(5);
            pause.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Expect(c.Enabled && c.PauseEnd==0 && requests.Last(),"early resume cancels deadline");
            ui.Toggle();
            ui.CheckPause(DateTime.MaxValue.Ticks);
            Expect(!c.Enabled && c.PauseEnd==0,"indefinite pause cannot expire");
            ui.Toggle();
            v.Conflict=true;
            ui.Render(v);
            Expect(!requests.Last() && pause.Visibility==Visibility.Collapsed,"MonitorOff releases keys");
            v.Conflict=false;
            v.BlockKeys=true;
            ui.Render(v);
            Expect(!requests.Last(),"session lock does not reserve keys");
            v.BlockKeys=false;
            busy=true;
            ui.Render(v);
            int attempts=requests.Count;
            Expect(!c.Hotkeys && keys.IsChecked==false && status.Text.Contains("занято"),"busy shortcut resets toggle");
            ui.Render(v);
            Expect(requests.Count==attempts,"busy hotkeys do not spin");
            busy=false;
            pressKeys(true);
            ui.Render(v);
            Expect(c.Hotkeys && requests.Count==attempts+1 && requests.Last() && !status.Text.Contains("занято"),
                "retry after hotkey conflict");
            pressKeys(false);
            Expect(!requests.Last() && !c.Hotkeys,"user disables shortcuts");
            ui.Window.Close();
        }

        static void Desktop(string folder, Panel external)
        {
            var c = new Config();
            var view = new View { Level = -1, Panels = new List<Panel> { external.Copy() },
                Status="Синхронизация включена" };
            var ui = new Interface(c,null,b=>{},b=>false,delegate{});
            ui.Render(view);
            Expect(c.Source == "manual" && c.Manual == external.Percent, "desktop starts at current level");
            Expect(c.Enabled && c.Lid && !c.Deep && !c.Hold && !c.Lock && !c.Idle && !c.Battery &&
                !c.Night && c.BatteryLid && c.Blackout.SetEquals(new[]{external.Id}), "brightness and lid enabled by default");
            Capture(ui,folder,"Events",802,697,"first");
            Capture(ui,folder,"Screens",802,697,"manual");
            var row = ui.Get<StackPanel>("MonitorRows").Children[1];
            view.Panels[0].Percent = 27;
            ui.Render(view);
            Expect(row == ui.Get<StackPanel>("MonitorRows").Children[1],"updates keep existing controls");
            ui.Get<ComboBox>("Source").SelectedIndex=0;
            view.Panels.Add(new Panel { Id=new string('D',64), Name="USB-C", Connection="DP", Percent=45 });
            ui.Render(view);
            Expect(c.Source=="auto", "hotplug preserves explicit source");
            ui.Get<ComboBox>("Source").SelectedIndex=2;
            Expect(c.Source == external.Id,"external source selection");
            view.Panels.RemoveAt(0);
            ui.Render(view);
            Expect(c.Source == external.Id,"missing explicit external does not select another panel");
            ui.Window.Close();
        }
        [STAThread]
        internal static int Main(string[] args)
        {
            try {
                L.Select("ru");
                RuleTests.Run(Expect);
                PolicyTests.Run(Expect);
                LegacyUpgradeTests.Run(Expect);
                ControllerTests.Run(Expect);
                AdaptiveTests.Run(Expect);
                DisplaysTests.Run(Expect);
                ProbeTests.Run(Expect);
                MonitorControlTests.Run(Expect);
                RgbHardwareTests();
                RgbChartTests();
                RgbTrialTests();
                ColorSourcesTests();
                PhoneSessionTests();
                PairingQrTests();
                ColorMatchTests();
                RgbEditorTests();
                WorkspaceTests.Run(Expect);
                ScheduleTests.Run(Expect);
                SceneTests.Run(Expect);
                HotkeyTests.Run(Expect);
                WheelTests.Run(Expect);
                if (args.Length==2 && args[1]=="--native-keys") HotkeyTests.Native(Expect);
                string builtIn = new string('A',64), desk = new string('B',64);
                var view = new View {
                    Level = 64, Status = "Синхронизация включена",
                    Panels = new List<Panel> {
                        new Panel { Name="Встроенный экран", Connection="eDP", BuiltIn=true, Id=builtIn, Percent=64 },
                        new Panel { Name="Studio 27", Connection="DisplayPort", Id=desk, Percent=64 }
                    }
                };
                var decoded = Transport.Decode(Transport.Encode(view.Panels));
                Expect(decoded[0].BuiltIn && decoded[0].Name=="Встроенный экран" && decoded[1].Id==desk,"wire format");
                Expect(!Config.ValidId("not an id") && !Config.ValidId(desk + " ") && !Config.ValidId(desk + "\n"),"strict device input");
                Languages(args[0],view);
                TrayTests(args[0],decoded);
                MapTests(args[0],decoded);
                Themes(args[0],view);
                CalibrationTests(args[0],view);
                PowerSettings(args[0],view);
                Desktop(args[0],decoded[1]);
                ButtonLayout(decoded);
                ModeShortcuts(decoded);
                ShortcutChanges(decoded);
                Modes(args[0],decoded);
                Actions(args[0],decoded);
                var c = new Config { Enabled=true, Lid=true, Lock=true, Night=true, Hold=true };
                c.Blackout.Add(desk);
                c.Linked.Add(desk);
                var ui = new Interface(c,true,b=>{},b=>true,delegate{});
                ui.Render(view);
                string folder = args[0];
                ProfileTests(folder);
                Capture(ui,folder,"Screens",802,697,"screens");
                Capture(ui,folder,"Events",802,697,"events");
                Capture(ui,folder,"App",802,697,"settings");
                About(ui,folder);
                Capture(ui,folder,"App",646,460,"settings-small");
                Capture(ui,folder,"App",646,460,"settings-small-bottom",true);
                Capture(ui,folder,"Events",646,460,"small");
                view.Panels[1].Error = "Яркость недоступна. Проверьте DDC/CI в меню монитора";
                view.Panels[1].Name = "Очень длинное имя монитора с указанием модели и производителя";
                view.Panels[1].Percent = -1;
                view.Conflict = true;
                view.Status = "Яркостью уже управляет MonitorOff. LumaPair не отправляет команды.";
                c.Enabled = false;
                ui.Render(view);
                Capture(ui,folder,"Screens",646,625,"offline");
                ui.Toggle();
                Expect(!c.Enabled,"conflicting master switch");
                view.Conflict=false;
                ui.Render(view);
                Expect(!ui.Get<Slider>("Level").IsEnabled, "pause visibly disables slider");
                ui.Toggle();
                Expect(c.Enabled && ui.Get<Slider>("Level").IsEnabled, "resume enables slider");
                ui.Get<Slider>("Level").Value = 24;
                Expect(c.Source=="manual" && c.Manual==24,"drag to manual");
                ui.Get<ComboBox>("Source").SelectedIndex = 0;
                Expect(c.Source=="auto","return from manual");
                ui.Toggle();
                Expect(!c.Enabled,"global pause");
                view.Panels.Clear(); view.Level = -1;
                ui.Render(view);
                Expect(ui.Get<StackPanel>("MonitorRows").Children.Count==1,"disconnected UI");
                ui.Window.Close();
                Console.WriteLine("Passed {0} checks; offscreen windows rendered.",checks);
                return 0;
            } catch(Exception e) { Console.Error.WriteLine(e); return 1; }
        }
    }
}
