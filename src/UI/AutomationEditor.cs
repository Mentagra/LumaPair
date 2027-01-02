using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using Microsoft.Win32;

namespace LumaPair
{
    internal sealed partial class Interface
    {
        void ManualOverride()
        {
            initialDesktopUntil=0;
            if (c.HasBrightnessRules) c.FollowRules=false;
        }

        internal void ToggleAutomation()
        {
            var panel=Get<StackPanel>("AutomationBody");
            bool show=panel.Visibility!=Visibility.Visible;
            panel.Visibility=show ? Visibility.Visible : Visibility.Collapsed;
            Get<Button>("AutomationButton").Content=L.Text("Automation")+(show ? "  ▴" : "  ▾");
            foreach(var item in Get<StackPanel>("Modes").Children.OfType<FrameworkElement>().SkipWhile(x=>x!=panel).Skip(1))
                item.Visibility=show ? Visibility.Collapsed : Visibility.Visible;
        }

        internal void TogglePresentation(int minutes)
        {
            c.PresentationEnd = minutes<=0 ? 0 : DateTime.UtcNow.AddMinutes(Math.Min(minutes,240)).Ticks;
            save(false);
            foreach(var update in updates) update();
        }

        Button SceneAction(string label,Action click,bool primary=false)
        {
            var button=new Button {
                Content=label, Style=(Style)Window.FindResource(typeof(Button)),
                Padding=new Thickness(11,6,11,6), Margin=new Thickness(0,3,7,3), MinHeight=32
            };
            if (primary) {
                button.Background=Color("#FFEED8");
                button.Foreground=Color("#A43D08");
            }
            button.Click+=delegate { click(); };
            return button;
        }

        void AutomationCard(StackPanel page)
        {
            page.Children.Add(new TextBlock { Style=(Style)Window.FindResource("Title"),
                Text=L.Text("Automation"), Margin=new Thickness(0,20,0,10) });
            var list=new StackPanel();
            Window.RegisterName("AutoRules",list);
            page.Children.Add(new Border { Style=(Style)Window.FindResource("Card"), Child=list });
            var buttons=new WrapPanel { Margin=new Thickness(16,10,9,10) };
            buttons.Children.Add(SceneAction(L.Text("Workspaces"),()=>EditWorkspaces(false),true));
            buttons.Children.Add(SceneAction(L.Text("Saved groups"),()=>EditWorkspaces(true)));
            buttons.Children.Add(SceneAction(L.Text("Weekly schedule"),EditSchedule));
            buttons.Children.Add(SceneAction(L.Text("App profiles"),EditPrograms));
            list.Children.Add(buttons);
            var follow=Option("AutoRules","\uE823",L.Text("Automatic brightness"),
                L.Text("App profiles take priority over the weekly schedule. Moving a slider turns these rules off."),
                c.FollowRules,enabled=>c.FollowRules=enabled);
            updates.Add(()=>follow.IsChecked=c.FollowRules);

            var transition=Choice(L.Text("Smooth transitions"),new[]{0,500,1000,2000,3000,5000,10000},
                c.FadeMs,n=>n==0 ? L.Text("Disabled") : (n/1000.0).ToString("0.###",CultureInfo.CurrentCulture)+" "+L.Text("s"),
                n=>c.FadeMs=n,168);
            var fadeRow=new DockPanel();
            DockPanel.SetDock(transition,Dock.Right);
            fadeRow.Children.Add(transition);
            fadeRow.Children.Add(Glyph("\uE9D9",true));
            fadeRow.Children.Add(SceneText(L.Text("Smooth transitions"),true));
            list.Children.Add(Row(fadeRow,true,10));

            var presentation=new DockPanel();
            var duration=new ComboBox { Width=108, Margin=new Thickness(6,0,8,0), VerticalAlignment=VerticalAlignment.Center };
            AutomationProperties.SetName(duration,L.Text("Presentation and cinema"));
            var minutes=new[]{15,30,60,120,240};
            foreach(int m in minutes) duration.Items.Add(ModeMinutes(m));
            duration.SelectedIndex=2;
            var toggle=SceneAction(L.Text("Turn on"),()=>TogglePresentation(
                c.Presenting(DateTime.UtcNow.Ticks) ? 0 : minutes[Math.Max(0,duration.SelectedIndex)]),true);
            Window.RegisterName("PresentationButton",toggle);
            toggle.VerticalAlignment=VerticalAlignment.Center;
            var controls=new StackPanel { Orientation=Orientation.Horizontal };
            controls.Children.Add(duration);
            controls.Children.Add(toggle);
            DockPanel.SetDock(controls,Dock.Right);
            presentation.Children.Add(controls);
            presentation.Children.Add(Glyph("\uE714",true));
            var notes=new StackPanel();
            notes.Children.Add(SceneText(L.Text("Presentation and cinema"),true));
            notes.Children.Add(SceneText(L.Text("Skip idle dimming and blanking. Lid and lock rules stay on."),false));
            presentation.Children.Add(notes);
            list.Children.Add(Row(presentation,true,12));
            updates.Add(delegate {
                bool on=c.Presenting(DateTime.UtcNow.Ticks);
                toggle.Content=on ? L.Text("Turn off") : L.Text("Turn on");
                AutomationProperties.SetName(toggle,L.Text("Presentation and cinema")+" · "+toggle.Content);
                duration.Visibility=on ? Visibility.Collapsed : Visibility.Visible;
                toggle.ToolTip=on ? L.Text("Presentation and cinema")+" · "+
                    new DateTime(c.PresentationEnd,DateTimeKind.Utc).ToLocalTime().ToShortTimeString() : null;
            });
        }

        static TextBlock SceneText(string label,bool title)
        {
            var text=Text(label,title ? 14 : 13,title);
            text.TextWrapping=TextWrapping.Wrap;
            text.Margin=new Thickness(0,3,7,3);
            return text;
        }

        Window SceneDialog(string title, Window owner)
        {
            var dialog=new Window {
                Owner=owner ?? Window, Language=Window.Language, FlowDirection=Window.FlowDirection,
                FontFamily=Window.FontFamily, Icon=Window.Icon, Title=title, ShowInTaskbar=false,
                WindowStartupLocation=WindowStartupLocation.CenterOwner,
                SizeToContent=SizeToContent.Height,Width=Math.Min(530,SystemParameters.WorkArea.Width-16),
                MaxHeight=SystemParameters.WorkArea.Height-16,MinWidth=350
            };
            Theme.StyleWindow(dialog);
            return dialog;
        }

        static ScrollViewer SceneScroll(StackPanel items)
        {
            return new ScrollViewer { Content=items, VerticalScrollBarVisibility=ScrollBarVisibility.Auto,
                Background=Color("#FFFFFF"), HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled };
        }

        static ComboBox ScenePercent(string label,int initial)
        {
            var choice=new ComboBox { Width=100, Margin=new Thickness(7,3,7,3) };
            AutomationProperties.SetName(choice,label);
            for(int i=0;i<=100;i++) choice.Items.Add(i+" %");
            choice.SelectedIndex=initial;
            return choice;
        }

        internal void EditRange(Panel panel,Window owner)
        {
            if (panel==null || !Config.ValidId(panel.Id)) return;
            var dialog=SceneDialog(L.Text("Brightness range"),owner);
            dialog.Content=RangeEditor(panel,dialog.Close);
            dialog.ShowDialog();
        }

        internal ScrollViewer RangeEditor(Panel panel,Action close)
        {
            var items=new StackPanel { Margin=new Thickness(20) };
            items.Children.Add(SceneText(DisplayName(panel),true));
            items.Children.Add(SceneText(L.Text("Power and timer limits can lower brightness below this range."),false));
            var row=new WrapPanel { Margin=new Thickness(0,10,0,10) };
            var min=ScenePercent(L.Text("Minimum"),c.Floor(panel.Id));
            var max=ScenePercent(L.Text("Maximum"),c.Ceiling(panel.Id));
            row.Children.Add(SceneText(L.Text("Minimum"),true)); row.Children.Add(min);
            row.Children.Add(SceneText(L.Text("Maximum"),true)); row.Children.Add(max);
            items.Children.Add(row);
            var error=SceneText("",false);
            items.Children.Add(error);
            var footer=new WrapPanel { HorizontalAlignment=HorizontalAlignment.Right };
            footer.Children.Add(SceneAction(L.Text("Cancel"),close));
            footer.Children.Add(SceneAction(L.Text("Save"),delegate {
                if (!c.Range(panel.Id,min.SelectedIndex,max.SelectedIndex)) {
                    error.Text=L.Text("The minimum must not exceed the maximum.");
                    return;
                }
                save(false);
                close();
            },true));
            items.Children.Add(footer);
            return SceneScroll(items);
        }

        void EditPrograms()
        {
            var dialog=SceneDialog(L.Text("App profiles"),Window);
            dialog.Content=ProgramEditor(dialog,dialog.Close);
            dialog.ShowDialog();
        }

        internal ScrollViewer ProgramEditor(Window owner,Action close)
        {
            var items=new StackPanel { Margin=new Thickness(20) };
            items.Children.Add(SceneText(L.Text("When this app is in front, set linked displays to the chosen level. Only the file name is saved."),false));
            var list=new ListBox { Height=136,Margin=new Thickness(0,10,0,12), Background=Color("#F6F6FB"),Foreground=Color("#232840") };
            AutomationProperties.SetName(list,L.Text("App profiles"));
            items.Children.Add(list);
            var hint=SceneText("",false);
            items.Children.Add(SceneText(L.Text("Application file name"),true));
            var name=new TextBox { MaxLength=104,Margin=new Thickness(0,3,7,3),Padding=new Thickness(7),
                Background=Color("#F6F6FB"),Foreground=Color("#232840"),FlowDirection=FlowDirection.LeftToRight };
            AutomationProperties.SetName(name,L.Text("Application file name"));
            var picker=new DockPanel();
            var browse=SceneAction(L.Text("Choose EXE"),delegate {
                var file=new OpenFileDialog { Filter="EXE (*.exe)|*.exe",CheckFileExists=true,Multiselect=false };
                if (file.ShowDialog(owner)==true) name.Text=Path.GetFileName(file.FileName);
            });
            DockPanel.SetDock(browse,Dock.Right); picker.Children.Add(browse); picker.Children.Add(name);
            items.Children.Add(picker);
            items.Children.Add(hint);
            var level=ScenePercent(L.Text("Automatic brightness"),c.Manual);
            list.SelectionChanged+=delegate {
                var entry=list.SelectedItem as ListBoxItem;
                if(entry==null) return;
                name.Text=(string)entry.Tag;
                level.SelectedIndex=c.ProgramLevel(name.Text);
            };
            Action refresh=delegate {
                list.Items.Clear();
                foreach(string key in c.Programs)
                    list.Items.Add(new ListBoxItem { Tag=key,Content=key+"    ·    "+ModePercent(c.ProgramLevel(key)),
                        Foreground=Color("#232840"),Padding=new Thickness(8,4,8,4) });
                hint.Text=list.Items.Count==0 ? L.Text("No saved apps") : "";
            };
            refresh();
            var footer=new WrapPanel { Margin=new Thickness(0,6,0,0) };
            footer.Children.Add(level);
            footer.Children.Add(SceneAction(L.Text("Save"),delegate {
                if(!c.SetProgram(name.Text,level.SelectedIndex)) {
                    hint.Text=L.Text("Enter a valid EXE name. You can save up to 40 apps.");
                    return;
                }
                save(false);
                refresh();
                name.Clear();
            },true));
            footer.Children.Add(SceneAction(L.Text("Delete"),delegate {
                var entry=list.SelectedItem as ListBoxItem;
                if (entry==null) return;
                c.RemoveProgram((string)entry.Tag);
                refresh(); name.Clear(); save(false);
            }));
            footer.Children.Add(SceneAction(L.Text("Close"),close));
            items.Children.Add(footer);
            return SceneScroll(items);
        }
    }
}
