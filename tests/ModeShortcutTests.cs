using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace LumaPair
{
    internal static partial class Tests
    {
        static void ModeShortcuts(List<Panel> displays)
        {
            var c = new Config();
            var view = new View { Level=64, Status="Синхронизация включена",
                Panels=displays.Select(p=>p.Copy()).ToList() };
            int saved = 0;
            var ui = new Interface(c, true, b=>++saved, b=>true, delegate{});
            ui.Render(view);
            var grid = ui.Get<Grid>("QuickPresets");
            var quick = Controls<Button>(grid).OrderBy(b=>Grid.GetColumn(b)).ToArray();
            var modes = ui.Get<StackPanel>("Modes");
            var full = Enumerable.Range(1,4).Select(i=>Controls<Button>(modes).Single(b=>
                AutomationProperties.GetAcceleratorKey(b)=="Alt+"+i)).ToArray();
            var names = Interface.PresetNames;
            Expect(grid.ColumnDefinitions.Count==4 && quick.Length==4 &&
                quick.All(b=>Grid.GetRow(b)==0 && b.Height==34), "four compact preset buttons in one row");
            Func<int,bool> highlighted = index => new[] { quick, full }.All(row =>
                row.Select((b,i)=>(b.BorderThickness.Left==2)==(i==index)).All(ok=>ok));
            Expect(highlighted(-1), "automatic brightness starts without a highlighted preset");
            for (int i=0; i<quick.Length; ++i) {
                var button = quick[i];
                string percent = c.Presets[i]+" %";
                Expect(Grid.GetColumn(button)==i && button.IsEnabled &&
                    button.Content.ToString().Contains(names[i]) && button.Content.ToString().Contains(percent) &&
                    AutomationProperties.GetName(button).Contains(percent) &&
                    AutomationProperties.GetAcceleratorKey(button)=="Alt+"+(i+1), "preset shortcut label "+i);
                int before = saved;
                button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Expect(saved>before && c.Source=="manual" && c.Manual==c.Presets[i] &&
                    highlighted(i) && modes.Visibility==Visibility.Collapsed, "apply in place and highlight both rows "+i);
            }

            var edit = Controls<ComboBox>(modes).Single(b=>
                AutomationProperties.GetName(b)==L.Text("Brightness for preset «")+names[1]+"»");
            edit.SelectedItem = c.Manual+" %";
            Expect(highlighted(-1) && quick[1].Content.ToString().Contains(c.Manual+" %"),
                "duplicate preset levels clear the selection immediately");
            edit.SelectedItem = "47 %";
            Expect(highlighted(3) && quick[1].Content.ToString().Contains("47 %") &&
                AutomationProperties.GetName(quick[1]).Contains("47 %"), "editing restores a unique match without applying");
            quick[1].RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Expect(c.Manual==47 && highlighted(1), "quick action applies edited value");
            var level = ui.Get<Slider>("Level");
            level.Value = 46;
            Expect(highlighted(-1), "manual slider movement clears the highlight without waiting for a render");
            level.Value = c.Presets[0];
            Expect(highlighted(0), "manual slider matching a preset highlights it");
            full[2].RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Expect(highlighted(2), "full preset button also highlights the quick action");
            view.Panels.First(p=>p.BuiltIn).Percent = c.Manual;
            ui.ReturnToSource();
            Expect(c.Source=="auto" && level.Value==c.Manual && highlighted(-1),
                "return to a matching source still clears the highlight");

            Action<string> blocked = reason => {
                int before = saved;
                quick[0].RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Expect(quick.Concat(full).All(b=>!b.IsEnabled) && saved==before && c.Source=="auto",
                    reason+" blocks both preset rows");
            };
            ui.Toggle();
            blocked("pause");
            ui.Toggle();
            view.Conflict = true;
            ui.Render(view);
            blocked("conflict");
            view.Conflict = false;
            c.Linked.Clear();
            ui.Render(view);
            blocked("no linked screens");
            ui.Window.Close();
        }
    }
}
