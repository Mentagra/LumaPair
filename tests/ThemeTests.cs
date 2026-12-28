using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace LumaPair
{
    internal static partial class Tests
    {
        static void Themes(string folder, View view)
        {
            Expect(Theme.Resolve(0,false,false)==Theme.Palette.Light &&
                   Theme.Resolve(0,true,false)==Theme.Palette.Dark,"Windows app theme");
            Expect(Theme.Resolve(1,true,false)==Theme.Palette.Light &&
                   Theme.Resolve(2,false,false)==Theme.Palette.Dark,"explicit theme overrides Windows");
            Expect(Prefs.Decode(k=>null).ThemeChoice==0 &&
                   Prefs.Decode(k=>k=="ThemeChoice" ? (object)3 : null).ThemeChoice==0 &&
                   Prefs.Decode(k=>k=="ThemeChoice" ? (object)(-1) : null).ThemeChoice==0,"old or malformed theme");
            for (int i=0; i<=2; i++) {
                var fields = new Dictionary<string,object>();
                Prefs.Encode(new Config { ThemeChoice=i }, (key,value)=>fields[key]=value);
                var roundTrip = Prefs.Decode(key=>fields.ContainsKey(key) ? fields[key] : null);
                Expect(roundTrip.ThemeChoice==i && Theme.Resolve(i,false,true)==Theme.Palette.Contrast,
                    "theme profile and high contrast priority "+i);
            }
            var original = Theme.Current;
            try {
                Theme.Select(Theme.Palette.Dark);
                Expect(Theme.Dark && !Theme.Select(Theme.Palette.Dark),"same theme avoids rebuild");
                foreach (var token in new[] { "#20243C", "#606880", "#5A48C9", "#AA4708" }) {
                    Expect(Theme.Brush(token).IsFrozen && Theme.Brush(token)==Theme.Brush(token),"cached "+token);
                    Expect((Luminance(Theme.Brush(token))+.05)/(Luminance(Theme.Brush("#FFFFFF"))+.05)>=4.5,
                        "dark contrast "+token);
                }
                var config = new Config { ThemeChoice=2, Enabled=true };
                config.Linked.Add(view.Panels[1].Id);
                var ui = new Interface(config,true,b=>{},b=>true,delegate{});
                ui.Render(view);
                int changes = 0;
                ui.ThemeChanged = delegate { changes++; };
                var picker = ui.Get<ComboBox>("ThemeChoice");
                Expect(picker.IsEnabled && picker.SelectedIndex==2 && picker.Items.Count==3,"dark picker");
                Expect(ui.Window.Background==Theme.Brush("#FFFFFF") &&
                    ((SolidColorBrush)ui.Get<DockPanel>("Root").Background).Color==Theme.Brush("#F6F6FB").Color,
                    "consistent dark palette for XAML and native window");
                foreach (var section in new[]{"Screens","App","Modes","Events"})
                    Capture(ui,folder,section,802,697,"dark-"+section.ToLowerInvariant());
                Capture(ui,folder,"App",646,460,"dark-settings-small",true);
                RenderPanel(new Interface.QuickPanel(ui,delegate{}).Body,folder,"dark-tray");
                RenderPanel(ui.TrayOptions(),folder,"dark-tray-options");
                var shortcuts = ui.ShortcutEditor(delegate{});
                Expect(Controls<TextBox>(shortcuts).All(t=>t.Foreground==Theme.Brush("#20243C")),"dark shortcut fields");
                RenderPanel(shortcuts,folder,"dark-shortcuts");
                var editor = ui.NameEditor(view.Panels[1],delegate{});
                var field = Controls<TextBox>(editor).Single();
                Expect(((SolidColorBrush)field.Foreground).Color==Theme.Brush("#22253F").Color &&
                    ((SolidColorBrush)field.Background).Color==Theme.Brush("#FBFBFE").Color,"dark editor");
                Expect(ui.AboutContent().Background==Theme.Brush("#FFFFFF") &&
                    ui.HelpContent().Background==Theme.Brush("#FFFFFF"),"dark auxiliary windows");
                var pause = DateTime.UtcNow.AddHours(1).Ticks;
                config.TimerEnd = pause;
                picker.SelectedIndex=1;
                picker.SelectedIndex=0;
                Expect(changes==2 && config.ThemeChoice==0 && config.TimerEnd==pause &&
                    config.Enabled && config.Linked.Contains(view.Panels[1].Id),"theme does not alter automation");
                ui.Window.Close();
                L.Select("en");
                var english = new Interface(new Config { ThemeChoice=2 },true,b=>{},b=>true,delegate{});
                english.Render(view);
                Capture(english,folder,"Screens",802,697,"en-dark-screens");
                english.Window.Close();
                L.Select("ru");
                Theme.Select(Theme.Palette.Contrast);
                var system = new Config { ThemeChoice=2 };
                var contrast = new Interface(system,true,b=>{},b=>true,delegate{});
                contrast.Render(view);
                var locked = contrast.Get<ComboBox>("ThemeChoice");
                Expect(!locked.IsEnabled && locked.SelectedIndex==3 && system.ThemeChoice==2,
                    "contrast display preserves saved choice");
                Expect(Theme.Brush("#FFFFFF").Color==SystemColors.WindowColor &&
                    Theme.Brush("#20243C").Color==SystemColors.WindowTextColor,"contrast uses Windows colors");
                Capture(contrast,folder,"Screens",802,697,"contrast-screens");
                contrast.Window.Close();
            } finally { Theme.Select(original); }
        }

        static double Linear(byte component)
        {
            double channel = component / 255.0;
            return channel <= .04045 ? channel / 12.92 : Math.Pow((channel + .055) / 1.055,2.4);
        }
        static double Luminance(SolidColorBrush brush)
        {
            var c = brush.Color;
            return .2126 * Linear(c.R) + .7152 * Linear(c.G) + .0722 * Linear(c.B);
        }
    }
}
