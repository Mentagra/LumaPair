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
            offsets[1].SelectedItem = "7 %";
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
        static void DelayedLaptop(List<Panel> panels)
        {
            long start=System.Diagnostics.Stopwatch.GetTimestamp(),second=System.Diagnostics.Stopwatch.Frequency;
            foreach (string mode in new[]{"ready","DDC","WMI","preset","source","opt out","pause","expired","desktop",
                "slider","hotkey","tray","individual","second"}) {
                var laptop=panels[0].Copy();
                var desk=panels[1].Copy();
                desk.Percent=mode=="DDC" || mode=="desktop" ? -1 : 34;
                var v=new View { Level=-1,Panels=new List<Panel>{desk},Status="Синхронизация включена" };
                var c=new Config { ShowIndicator=false };
                c.Presets[1]=34;
                var other=new Panel { Id=new string('F',64),Name="USB-C",Connection="DP",Percent=-1 };
                if (mode=="second") v.Panels.Add(other);
                var ui=new Interface(c,true,_=>{},_=>true,delegate {});
                ui.Render(v,start);
                if (desk.Usable) Expect(c.Source=="manual" && c.Manual==34,"immediate external slider "+mode);
                if (mode=="preset") ui.QuickPreset(1);
                if (mode=="hotkey") ui.QuickAdjust(1);
                if (mode=="slider") ui.Get<Slider>("Level").Value=28;
                if (mode=="tray") new Interface.QuickPanel(ui,delegate {}).Shared.Value=29;
                if (mode=="individual") ui.SetIndividual(desk.Id,34);
                if (mode=="second") ui.Render(v,start+second);
                if (mode=="source") {
                    ui.Get<ComboBox>("Source").SelectedIndex=2;
                    ui.Get<ComboBox>("Source").SelectedIndex=1;
                }
                if (mode=="opt out") {
                    var sync=Controls<CheckBox>(ui.Get<StackPanel>("MonitorRows")).First(b=>
                        AutomationProperties.GetName(b).StartsWith(L.Text("Sync brightness —")));
                    sync.IsChecked=false;
                    sync.RaiseEvent(new RoutedEventArgs(CheckBox.ClickEvent));
                }
                if (mode=="pause") { ui.Toggle(); ui.Toggle(); }
                if (mode=="WMI") laptop.Percent=-1;
                if (mode=="desktop") desk.Percent=32;
                else v.Panels.Add(laptop);
                ui.Render(v,start+(mode=="expired" ? 20 : 4)*second);
                if (mode=="ready" || mode=="DDC" || mode=="WMI" || mode=="second") {
                    Expect(c.Source=="auto" && (mode=="ready" || c.SyncCandidates.Contains(
                        mode=="DDC" ? desk.Id : mode=="second" ? other.Id : laptop.Id)),
                        "initial discovery waits for the missing reading "+mode);
                    desk.Percent=34;
                    laptop.Percent=64;
                    other.Percent=25;
                    ui.Render(v,start+6*second);
                    Expect(c.Linked.SetEquals(v.Panels.Select(p=>p.Id)) && c.SyncCandidates.Count==0 &&
                        c.Resolve(v.Panels)==laptop.Id && !Rules.CanWrite(c,laptop,laptop.Id,34) &&
                        Rules.CanWrite(c,desk,laptop.Id,64),"finish first laptop and DDC discovery "+mode);
                } else {
                    Expect(c.Source=="manual" && !c.Linked.Contains(laptop.Id) &&
                        c.Linked.Contains(desk.Id)==(mode!="opt out") && !c.SyncCandidates.Any() &&
                        (mode!="hotkey" || c.Manual==39) && (mode!="slider" || c.Manual==28) &&
                        (mode!="tray" || c.Manual==29) && (mode!="individual" || c.Individual[desk.Id]==34) &&
                        (mode!="preset" || c.Manual==c.Presets[1]) && (mode!="desktop" || c.Manual==32),
                        "desktop fallback respects user choice and expiry "+mode);
                }
                ui.Window.Close();
            }
        }

        static void ReconnectTests()
        {
            var source=new Panel { Id=new string('a',64), BuiltIn=true, Percent=31 };
            var desk=new Panel { Id=new string('b',64), Percent=15 };
            var v=new View { Panels=new List<Panel>{source,desk}, SourceId=source.Id };
            var s=new State { Local=true, Display=1, Lid=1 };
            var c=new Config { Source="auto" };
            c.Learn(v.Panels);
            var tracker=new ColorReconnect();
            int attempts=0, epoch=0;
            Action<long,bool> tick=(t,busy)=>tracker.Observe(c,v,s,t,epoch,busy,(laptop,target)=>{
                Expect(target==desk && laptop==source,"only restore in laptop to external direction");
                attempts++;
            });
            tick(0,false);
            tick(1999,false);
            tick(2300,true);
            Expect(attempts==0,"wait for a stable display and idle hardware queue");
            tick(2500,false);
            desk.Primary=true;
            tick(5500,false);
            v.Error="scan";
            v.Panels.Remove(desk);
            tick(7000,false);
            v.Error=null;
            v.Panels.Add(desk);
            tick(8000,false);
            tick(11000,false);
            Expect(attempts==1,"one start, no color writes on refresh, primary change or errors");
            Action<long> reconnect=t=>{
                v.Panels.Remove(desk);
                tick(t,false);
                v.Panels.Add(desk);
                tick(t+500,false);
            };
            reconnect(12000);
            tick(15000,false);
            Expect(attempts==2,"second attempt only on observed return");
            reconnect(16000);
            epoch+=2;
            tick(19000,false);
            tick(22000,false);
            Expect(attempts==2,"opening and closing the RGB editor invalidates queued work");
            c.Linked.Remove(desk.Id);
            reconnect(23000);
            c.Linked.Add(desk.Id);
            tick(26000,false);
            Expect(attempts==2,"opt-out never arms an automatic color change");
            c.Source="manual";
            reconnect(27000);
            tick(30000,false);
            c.Source="auto";
            s.Locked=true;
            reconnect(31000);
            s.Locked=false;
            tick(34000,false);
            Expect(attempts==2,"respect manual source and locked session");
            reconnect(35000);
            ++epoch;
            tick(38000,false);
            ++epoch;
            tick(41000,false);
            Expect(attempts==2,"an active editor owns the monitor");
            v.BlockKeys=true;
            v.SourceId=null;
            reconnect(42000);
            v.BlockKeys=false;
            v.SourceId=source.Id;
            desk.Percent=-1;
            tick(46000,false);
            desk.Percent=15;
            tick(48000,false);
            Expect(attempts==2,"delayed DDC still requires a stable interval");
            tick(50100,false);
            Expect(attempts==3,"a connecting display is not an opt-out");
        }

        static void DelayedProfileSave()
        {
            int calls=0,warnings=0,stored=0;
            var profile=new Config { Manual=41 };
            bool writable=false;
            var timer=new DeferredSave(delegate {
                ++calls;
                if (!writable) throw new UnauthorizedAccessException();
                stored=profile.Manual;
            },()=>++warnings);
            timer.Start();
            timer.Flush();
            Expect(timer.IsEnabled,"a pending retry still represents unsaved local edits");
            writable=true;
            timer.Flush(true);
            Expect(calls==2 && stored==41 && warnings==0 && !timer.IsEnabled,
                "exit retries a delayed profile write after access returns");
            timer.Flush(true);
            Expect(calls==2,"successful shutdown flush is not repeated");

            int attempts=0,alerts=0;
            var busy=new DeferredSave(delegate {
                if (++attempts==1) throw new TimeoutException();
            },()=>++alerts);
            busy.Start();
            busy.Flush();
            busy.Flush(true);
            Expect(attempts==2 && alerts==0 && !busy.IsEnabled,
                "brief profile mutex contention must not discard the final write");

            calls=0;
            writable=false;
            timer.Start();
            timer.Flush();
            writable=true;
            timer.Flush();
            timer.Flush(true);
            Expect(calls==2 && warnings==0,"an automatic retry succeeds without an alert or extra shutdown write");

            calls=0;
            writable=false;
            timer.Start();
            timer.Flush();
            timer.Flush();
            for (int i=0;i<8;i++) timer.Flush();
            Expect(calls==2 && warnings==1 && timer.IsEnabled,
                "a persistent error stops the timer, preserves local edits and warns once");
            writable=true;
            profile.Manual=53;
            timer.Flush(true);
            Expect(calls==3 && stored==53 && warnings==1,"shutdown still saves the current profile after a failed retry");

            calls=warnings=0;
            writable=false;
            timer.Start();
            timer.Flush();
            timer.Stop(); // successful import, or a conflicting transaction
            Expect(!timer.IsEnabled,"import discards any pending save of the previous profile");
            writable=true;
            timer.Flush();
            timer.Flush(true);
            Expect(calls==1 && stored==53 && warnings==0,"a replacement profile cancels both queued and exit writes");

            calls=0;
            writable=false;
            timer.Start();
            timer.Flush();
            profile.Manual=64;
            timer.Start();
            timer.Flush();
            writable=true;
            timer.Flush();
            timer.Flush(true);
            Expect(calls==3 && stored==64 && warnings==0,"a new edit starts its own retry with the latest settings");

            foreach (var error in new Exception[]{new InvalidOperationException("conflict",new IOException()),
                new AggregateException(new IOException(),new UnauthorizedAccessException())}) {
                foreach (bool onRetry in new[]{false,true}) {
                    calls=warnings=0;
                    var failed=new DeferredSave(delegate {
                        if (++calls==1 && onRetry) throw new IOException();
                        throw error;
                    },()=>++warnings);
                    failed.Start();
                    failed.Flush();
                    failed.Flush();
                    failed.Flush(true);
                    Expect(calls==(onRetry ? 2 : 1) && warnings==1 && !failed.IsEnabled,
                        "no retry after "+error.GetType().Name);
                }
            }

            calls=warnings=0;
            var denied=new DeferredSave(delegate { ++calls; throw new System.Security.SecurityException(); },()=>++warnings);
            for (int i=0;i<3;i++) {
                denied.Start();
                denied.Flush();
                denied.Flush();
            }
            denied.Flush(true);
            denied.Flush(true);
            Expect(calls==7 && warnings==1,"repeated edits and a failed exit cannot spam warnings or keep retrying");

            calls=warnings=0;
            var changed=new DeferredSave(delegate {
                if (++calls<=2) throw new IOException();
                throw new Prefs.WriteConflictException(null);
            },()=>++warnings);
            for (int i=0;i<3;i++) {
                changed.Start();
                changed.Flush();
                changed.Flush();
            }
            Expect(calls==4 && warnings==2 && !changed.IsEnabled,
                "report a restart requirement once even after warning about an earlier I/O failure");
        }

        [STAThread]
        internal static int Main(string[] args)
        {
            // Transport starts the executing assembly. In the test binary this
            // is always a fixture, never the production hardware entry point.
            if (args.Length>0 && args[0]=="--io") return ProcessTests.Child(args);
            try {
                L.Select("ru");
                DelayedProfileSave();
                RuleTests.Run(Expect);
                PolicyTests.Run(Expect);
                LegacyUpgradeTests.Run(Expect);
                ControllerTests.Run(Expect);
                ReconnectTests();
                AdaptiveTests.Run(Expect);
                DisplaysTests.Run(Expect);
                ProcessTests.Run(Expect);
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
                DelayedLaptop(decoded);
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
