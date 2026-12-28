using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;

namespace LumaPair
{
    internal static partial class Tests
    {
        static void Languages(string folder, View view)
        {
            var region = Thread.CurrentThread.CurrentCulture;
            var language = Thread.CurrentThread.CurrentUICulture;
            try {
                Thread.CurrentThread.CurrentCulture = CultureInfo.GetCultureInfo("de-DE");
                Thread.CurrentThread.CurrentUICulture = CultureInfo.GetCultureInfo("fr-CA");
                L.Select(new Config().Language);
                Expect(L.Current=="fr", "Windows UI language takes priority over regional formats");
                L.Select("ru");
                Expect(L.Current=="ru", "manual override takes priority over Windows UI");
                Expect(L.Resolve("system","sv-SE")=="en" && L.Resolve("system",null)=="en","unsupported language");
                Expect(L.Resolve("system","zh-HK")=="zh-Hant" && L.Resolve("system","zh-TW")=="zh-Hant" &&
                    L.Resolve("system","zh-Hant-CN")=="zh-Hant" && L.Resolve("system","zh-Hans-TW")=="zh-Hans" &&
                    L.Resolve("system","zh-CN")=="zh-Hans","Chinese scripts and regions");
                Expect(L.Resolve("system","pt-PT")=="pt" && L.Resolve("system","es-MX")=="es" &&
                    L.Resolve("system","uk-UA")=="uk","regional variants");
                Expect(Prefs.Decode(k=>null).Language=="system" && Prefs.Decode(k=>"../zz").Language=="system",
                    "missing or invalid preference follows Windows");
                Expect(L.Codes.Distinct().Count()==L.Names.Length && L.Codes.Length==16, "language menu");
                var resources = typeof(L).Assembly.GetManifestResourceNames();
                Expect(resources.Count(x=>x.StartsWith("locale."))==L.Codes.Length,"exact catalog set");
                foreach (string tag in L.Codes) {
                    Expect(resources.Contains("locale."+tag), "embedded "+tag);
                    LocalizedWindow(folder,view,tag);
                }
            } finally {
                Thread.CurrentThread.CurrentCulture = region;
                Thread.CurrentThread.CurrentUICulture = language;
                L.Select("ru");
            }
        }

        static void LocalizedHelp(Interface ui, string folder, string tag)
        {
            var help = ui.HelpContent();
            help.Language = ui.Window.Language;
            help.FlowDirection = ui.Window.FlowDirection;
            TextElement.SetFontFamily(help,ui.Window.FontFamily);
            string author = (tag=="ru" || tag=="uk" ? "Антон Цуканов" : "Anton Tsukanov") + " (Mentagra)";
            var credit = Controls<TextBlock>(help).Single(t=>t.Name=="Author");
            Expect(credit.Text==author && Controls<TextBlock>(ui.AboutContent()).Single(t=>t.Name=="Author").Text==author,
                tag+" consistent help and about author");
            var email = Controls<TextBlock>(help).SelectMany(t=>t.Inlines.OfType<Hyperlink>()).Single(l=>l.Name=="Email");
            Expect(email.NavigateUri.OriginalString=="mailto:anton.tsu@gmail.com",tag+" help email");
            Expect(Controls<Button>(help).Any(b=>b.IsCancel && (string)b.Content==L.Text("Got it")),tag+" help close");
            var scroll = Controls<ScrollViewer>(help).Single();
            foreach (int h in new[]{481,330}) {
                help.Measure(new Size(496,h));
                help.Arrange(new Rect(0,0,496,h));
                help.UpdateLayout();
                var pos = credit.TranslatePoint(new Point(),help);
                Expect(credit.ActualHeight>0 && credit.ActualHeight<30 && pos.Y>=scroll.ActualHeight &&
                    pos.Y+credit.ActualHeight<=h,tag+" visible help credit "+h);
                if (h==481 && (tag=="ru" || tag=="en" || tag=="ar")) Image(help,folder,tag+"-help",496,h);
                scroll.ScrollToEnd();
                help.UpdateLayout();
                Expect(scroll.VerticalOffset>0 && credit.TranslatePoint(new Point(),help)==pos,tag+" fixed help footer "+h);
            }
        }

        static void LocalizedService(string folder, string tag, View sample)
        {
            var config = new Config();
            var ui = new Interface(config,null,b=>{},b=>{throw new Exception("Unexpected startup change");},
                delegate{},service:true);
            var options = ui.Get<StackPanel>("StartupRules");
            var status = Controls<TextBlock>(options).Single(t=>t.Name=="ServiceStatus");
            Expect(status.Text==L.Text("Connecting…") &&
                Controls<TextBlock>(options).Any(t=>t.Text==L.Text("Windows service")),tag+" service connecting");
            var tray = Controls<CheckBox>(options).Single();
            Expect(AutomationProperties.GetName(tray)==L.Text("Close to the system tray") && tray.IsEnabled,
                tag+" service keeps only tray switch");
            var view = new View { Panels=sample.Panels, Status=sample.Status, Level=sample.Level, Service=true };
            ui.Render(view);
            string connected = L.Text("Settings sent. The agent starts at sign-in.");
            Expect(status.Text==connected,tag+" service received settings");
            if (tag=="ru" || tag=="en") Capture(ui,folder,"App",802,697,tag+"-service");
            view.Service=false;
            ui.Render(view);
            Expect(status.Text==L.Text("Service unavailable. The app applies the rules."),tag+" service fallback");
            if (tag=="ru" || tag=="en") Capture(ui,folder,"App",646,460,tag+"-service-offline");
            tray.IsChecked=false;
            tray.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            view.Service=true;
            ui.Render(view);
            Expect(status.Text==connected && !config.ToTray,tag+" service recovery preserves tray choice");
            ui.Window.Close();
        }

        static void LocalizedStandby(Interface ui, Config config, View sample, string folder, string tag)
        {
            var view = new View { Panels=sample.Panels, Level=sample.Level, Status=sample.Status, StandbyWarning=true };
            var status = ui.Get<TextBlock>("Status");
            ui.Render(view);
            var link = status.Inlines.OfType<Hyperlink>().Single();
            Expect(status.Text.Contains(L.Text("The monitor wakes by itself.")) &&
                link.Inlines.OfType<Run>().Single().Text.Contains(L.Text("Fully power off monitors")),
                tag+" localized standby warning and destination");
            ui.Render(view);
            Expect(link==status.Inlines.OfType<Hyperlink>().Single(),tag+" preserve warning focus");
            var root = ui.Get<DockPanel>("Root");
            root.Measure(new Size(802,697));
            root.Arrange(new Rect(0,0,802,697));
            root.UpdateLayout();
            Expect(status.ActualHeight>0 && status.ActualHeight<=34,tag+" standby footer fits "+status.ActualHeight);
            if (tag=="en" || tag=="ru") Image(root,folder,tag+"-standby",802,697);
            link.RaiseEvent(new RoutedEventArgs(Hyperlink.ClickEvent));
            Expect(ui.Get<StackPanel>("App").Visibility==Visibility.Visible && !config.Deep,
                tag+" standby link opens settings without changing power mode");
            view.Error=Transport.Timeout;
            ui.Render(view);
            Expect(status.Text==L.Message(Transport.Timeout) && !status.Inlines.OfType<Hyperlink>().Any(),
                tag+" communication error takes priority");
            view.Error=null;
            view.Conflict=true;
            ui.Render(view);
            Expect(!status.Inlines.OfType<Hyperlink>().Any(),tag+" service conflict takes priority");
            view.Conflict=false;
            ui.Render(view);
            ui.Render(sample);
            Expect(status.Text==L.Message(sample.Status) && !status.Inlines.OfType<Hyperlink>().Any() && !config.Deep,
                tag+" clear resolved standby warning");
            ui.Show("Screens");
        }

        // ContentPresenter creates the visible caption inside its visual tree.
        // Checking Button.Content alone misses an empty or clipped template.
        static IEnumerable<TextBlock> ButtonText(DependencyObject parent)
        {
            for (int i=0; i<VisualTreeHelper.GetChildrenCount(parent); ++i) {
                var child = VisualTreeHelper.GetChild(parent,i);
                if (child is TextBlock) yield return (TextBlock)child;
                else foreach (var text in ButtonText(child)) yield return text;
            }
        }

        static Rect FooterText(Button button, FrameworkElement root, string expected, string context)
        {
            var label = ButtonText(button).SingleOrDefault(t=>t.Text==expected);
            Expect(label!=null && label.ActualWidth>0 && label.ActualHeight>0 &&
                label.Foreground!=null && label.Foreground.Opacity>0,context+" visible text "+expected);
            // Compare with the unconstrained single-line size, using the same font and script.
            var natural = new TextBlock {
                Text=expected, FontFamily=label.FontFamily, FontSize=label.FontSize,
                FontWeight=label.FontWeight, FontStyle=label.FontStyle, Language=label.Language,
                FlowDirection=label.FlowDirection, UseLayoutRounding=label.UseLayoutRounding
            };
            TextOptions.SetTextFormattingMode(natural,TextOptions.GetTextFormattingMode(label));
            natural.Measure(new Size(Double.PositiveInfinity,Double.PositiveInfinity));
            Expect(natural.DesiredSize.Width<=label.ActualWidth+1 &&
                natural.DesiredSize.Height<=label.ActualHeight+1,context+" full caption "+expected);
            // IsVisible is false for the entire offscreen window. Inspect each template layer instead.
            var box = new Rect(label.RenderSize);
            UIElement node = label;
            for (;;) {
                var area = new Rect(node.RenderSize);
                var clip = VisualTreeHelper.GetClip(node);
                if (clip!=null) area.Intersect(clip.Bounds);
                if (!area.IsEmpty) area.Inflate(1,1);
                Expect(node.Visibility==Visibility.Visible && node.Opacity>0 && area.Contains(box),
                    context+" unclipped "+expected+" in "+node.GetType().Name);
                if (node==root) return box;
                var parent = (UIElement)VisualTreeHelper.GetParent(node);
                box = node.TransformToAncestor(parent).TransformBounds(box);
                node = parent;
            }
        }

        static void LocalizedFooter(Interface ui, string folder, string tag, bool paused)
        {
            var root = ui.Get<DockPanel>("Root");
            var pause = ui.Get<Button>("Pause");
            var help = ui.Get<Button>("Help");
            string caption = paused ? L.Text("Resume") : L.Text("Set pause duration");
            if (!paused && tag=="ru") Expect(caption=="Пауза на время","Russian pause caption");
            foreach (int width in new[]{646,802,1216}) {
                int height = width==646 ? 460 : 697;
                root.Measure(new Size(width,height));
                root.Arrange(new Rect(0,0,width,height));
                root.UpdateLayout();
                string context = tag+" "+width+" "+(paused ? "resume" : "pause");
                Rect label = FooterText(pause,root,caption,context);
                Rect info = FooterText(help,root,L.Text("Help"),context);
                Expect(pause.IsEnabled && help.IsEnabled && !label.IntersectsWith(info) &&
                    ButtonText(pause).Count()==(paused ? 1 : 2),context+" distinct footer actions");
                if (!paused) {
                    Rect icon = FooterText(pause,root,"\uE70E",context);
                    Expect(!icon.IntersectsWith(label) && !icon.IntersectsWith(info),context+" separate menu icon");
                }
                if (tag=="ru") Image(root,folder,"ru-footer-"+(paused ? "resume-" : "pause-")+width,width,height);
            }
        }

        static void LocalizedWindow(string folder, View view, string tag)
        {
            L.Select(tag);
            Expect(L.Current==tag && L.Resolve("system",tag)==tag,"select "+tag);
            Expect(L.Message("Действует ограничение яркости до 17 %")==L.Text("Brightness capped at")+" 17 %",
                tag+" cap with value");
            Expect(L.Message("Studio — Ошибка связи с драйвером (0xDEAD)")==
                "Studio — "+L.Text("Driver communication error (0x")+"DEAD)",tag+" driver status");
            Expect(L.Message("Встроенный экран — "+Transport.Timeout)==L.Text("Built-in display")+" — "+
                L.Text("Monitor timed out"),tag+" internal display status");
            Expect(L.Device("Встроенный экран №2")==L.Text("Built-in display")+" №2" &&
                L.Device("Studio №3")=="Studio №3",tag+" numbered display names");
            string desk = view.Panels[1].Id;
            var c = new Config { Enabled=true, Lid=true, Lock=true, Night=true, Hold=true };
            c.Blackout.Add(desk);
            c.Linked.Add(desk);
            var ui = new Interface(c,true,b=>{},b=>true,delegate{});
            ui.Render(view);
            Expect(Controls<CheckBox>(ui.Get<StackPanel>("StartupRules")).Any(b=>
                AutomationProperties.GetName(b)==L.Text("Start with Windows")),tag+" standalone startup switch");
            LocalizedService(folder,tag,view);
            LocalizedHelp(ui,folder,tag);
            LocalizedShortcutEditor(ui,folder,tag);
            LocalizedStandby(ui,c,view,folder,tag);
            LocalizedFooter(ui,folder,tag,false);
            var picker = ui.Get<ComboBox>("LanguageChoice");
            Expect(picker.Items.Count==L.Codes.Length+1 && picker.SelectedIndex==0 &&
                (string)picker.Text==L.Text("Use Windows language"),tag+" default picker");
            Expect((ui.Window.FlowDirection==FlowDirection.RightToLeft)==(tag=="ar"),tag+" reading order");
            Expect(ui.Get<TextBlock>("Status").Text==L.Text("Sync is on") &&
                ui.Get<TextBlock>("HeroTitle").Text==L.Text("Source brightness"),tag+" labels and status");
            Expect((string)ui.Get<Button>("About").Content==L.Text("About") &&
                AutomationProperties.GetName(picker)==L.Text("Interface language"),tag+" XAML labels");
            var root = ui.Get<DockPanel>("Root");
            string[] pages = { "Screens","Modes","Events","App" };
            foreach (string page in pages) {
                ui.Show(page);
                foreach (int width in new[]{802,646}) {
                    int height = width==802 ? 697 : 460;
                    root.Measure(new Size(width,height));
                    root.Arrange(new Rect(0,0,width,height));
                    root.UpdateLayout();
                    var tabs = ui.Get<StackPanel>("Tabs");
                    double needed = tabs.Children.OfType<RadioButton>().Sum(t => t.DesiredSize.Width);
                    Expect(needed <= tabs.ActualWidth+1,tag+" navigation at "+width+" "+needed+"/"+tabs.ActualWidth);
                    Expect(ui.Get<StackPanel>(page).ActualWidth>500,tag+" "+page+" layout");
                    if (page=="App") {
                        var theme = ui.Get<ComboBox>("ThemeChoice");
                        Expect(picker.ActualWidth>=210 && theme.ActualWidth>=166 && theme.SelectedIndex==0 &&
                            theme.Items.Count==3 && AutomationProperties.GetName(theme)==L.Text("Theme"),
                            tag+" language and theme pickers");
                        foreach (var item in ui.Get<DockPanel>("Preferences").Children.OfType<TextBlock>()) {
                            if (item.Visibility==Visibility.Collapsed) continue;
                            var natural = new TextBlock { Text=item.Text, Language=item.Language,
                                FontFamily=item.FontFamily, FontSize=item.FontSize, FontWeight=item.FontWeight };
                            TextOptions.SetTextFormattingMode(natural,TextOptions.GetTextFormattingMode(item));
                            natural.Measure(new Size(Double.PositiveInfinity,Double.PositiveInfinity));
                            Expect(natural.DesiredSize.Width<=item.ActualWidth+1,
                                tag+" preference label "+item.Text+" at "+width);
                        }
                    }
                    if (tag=="en" && width==802)
                        Expect(ui.Get<ScrollViewer>("Page").ScrollableHeight < 1,"default English "+page);
                    if (tag=="en" || tag=="ar" || tag=="de" || tag=="hi" || tag=="ja")
                        Image(root,folder,tag+"-"+(page=="App"?"settings":page.ToLowerInvariant())+
                            (width==802?"":"-small"),width,height);
                    if (page=="Modes") {
                        var automation=ui.Get<Button>("AutomationButton");
                        automation.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                        root.UpdateLayout();
                        Expect(ui.Get<StackPanel>("AutomationBody").Visibility==Visibility.Visible &&
                            ui.Get<StackPanel>("ModeOptions").IsVisible==false &&
                            ui.Get<ScrollViewer>("Page").ScrollableWidth<1,tag+" automation layout "+width);
                        if (tag=="en" || tag=="ru" || tag=="ar" || tag=="de")
                            Image(root,folder,tag+"-automation-"+width,width,height);
                        automation.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                        root.UpdateLayout();
                        Expect(ui.Get<StackPanel>("AutomationBody").Visibility==Visibility.Collapsed,
                            tag+" return to standard controls");
                    }
                }
            }
            ui.Get<ComboBox>("Source").SelectedIndex=1;
            Expect(ui.CanReturn && (string)ui.Get<Button>("ReturnSource").Content==L.Text("Restore source"),
                tag+" source restore");
            c.SetAlias(desk,"Right");
            if (tag=="en") {
                c.SetOffset(desk,-6);
                var editor = ui.NameEditor(view.Panels[1],delegate{});
                TextElement.SetFontFamily(editor,ui.Window.FontFamily);
                editor.Measure(new Size(Double.PositiveInfinity,Double.PositiveInfinity));
                int w=(int)Math.Ceiling(editor.DesiredSize.Width), h=(int)Math.Ceiling(editor.DesiredSize.Height);
                editor.Arrange(new Rect(0,0,w,h));
                editor.UpdateLayout();
                Image(editor,folder,"en-rename",w,h);
            }
            ui.Show("Screens");
            ui.PauseFor(30);
            LocalizedFooter(ui,folder,tag,true);
            long deadline = c.PauseEnd;
            c.TimerEnd = DateTime.UtcNow.AddHours(1).Ticks;
            long timer = c.TimerEnd;
            int changes = 0;
            ui.LanguageChanged = delegate { ++changes; };
            picker.SelectedIndex=Array.IndexOf(L.Codes,tag)+1;
            Expect(c.Language==tag && changes==1 && !c.Enabled && c.PauseEnd==deadline && c.TimerEnd==timer,
                tag+" changing language keeps both deadlines");
            var settings = new Dictionary<string,object>();
            Prefs.Encode(c,(key,value)=>settings[key]=value);
            var saved = Prefs.Decode(key=>settings.ContainsKey(key)?settings[key]:null);
            Expect(saved.Language==tag && saved.Alias(desk)=="Right" && saved.PauseEnd==deadline &&
                saved.TimerEnd==timer,tag+" preference round trip");
            picker.SelectedIndex=0;
            Expect(changes==2 && c.Language=="system",tag+" back to Windows");
            ui.Window.Close();
            if (tag=="en") {
                var restored = new Interface(saved,true,b=>{},b=>true,delegate{});
                var manual = new View { Level=64, Status=view.Status, Panels=view.Panels.Select(p=>p.Copy()).ToList() };
                manual.Panels[1].Percent=58;
                restored.Render(manual);
                Expect(restored.Get<ComboBox>("LanguageChoice").SelectedIndex==1 &&
                    (string)restored.Get<Button>("Pause").Content=="Resume","restore language and pause");
                restored.Toggle();
                Capture(restored,folder,"Screens",802,697,"en-return");
                restored.Window.Close();
            }
        }
    }
}
