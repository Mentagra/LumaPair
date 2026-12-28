using System;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;

namespace LumaPair
{
    internal sealed partial class Interface
    {
        internal void EditSchedule()
        {
            var dialog = new Window {
                Owner=Window, Language=Window.Language, FlowDirection=Window.FlowDirection,
                FontFamily=Window.FontFamily, Icon=Window.Icon, Title=L.Text("Weekly schedule"),
                ShowInTaskbar=false, WindowStartupLocation=WindowStartupLocation.CenterOwner,
                Width=Math.Min(602,SystemParameters.WorkArea.Width-16),
                Height=Math.Min(510,SystemParameters.WorkArea.Height-16), MinWidth=360, MinHeight=245
            };
            Theme.StyleWindow(dialog);
            dialog.Content = ScheduleEditor(delegate { dialog.Close(); });
            dialog.ShowDialog();
        }

        Button WeeklyButton(string label, Action click, bool accent = false)
        {
            var button = new Button { Content=label, Style=(Style)Window.FindResource(typeof(Button)),
                Margin=new Thickness(5,3,0,3), Padding=new Thickness(11,7,11,7) };
            if (accent) {
                button.Background=Color("#FFEED8");
                button.Foreground=Color("#A43D08");
            }
            button.Click += delegate { click(); };
            return button;
        }

        static string WeeklyTime(int value)
        {
            return String.Format(CultureInfo.InvariantCulture,"{0:00}:{1:00}",value/60,value%60);
        }

        static string WeeklyDay(int day, bool full)
        {
            var format = CultureInfo.GetCultureInfo(L.Current).DateTimeFormat;
            var index = (DayOfWeek)((day+1)%7);
            return full ? format.GetDayName(index) : format.GetAbbreviatedDayName(index);
        }

        static TextBlock WeeklyLabel(string message, bool header)
        {
            var label = Text(message,header ? 16 : 13,header);
            label.TextWrapping=TextWrapping.Wrap;
            label.Margin=new Thickness(0,3,0,5);
            return label;
        }

        internal DockPanel ScheduleEditor(Action close)
        {
            var root = new DockPanel { Background=Color("#FFFFFF") };
            var footer = new WrapPanel { Margin=new Thickness(17,5,20,13), HorizontalAlignment=HorizontalAlignment.Right };
            DockPanel.SetDock(footer,Dock.Bottom);
            root.Children.Add(footer);
            var body = new StackPanel { Margin=new Thickness(20,13,20,2) };
            var scroll = new ScrollViewer { Content=body, VerticalScrollBarVisibility=ScrollBarVisibility.Auto };
            root.Children.Add(scroll);
            Action back = close;
            root.KeyDown += delegate(object sender, KeyEventArgs e) {
                if (e.Key == Key.Escape) { e.Handled=true; back(); }
            };

            Action<int> display = null;
            display = index => {
                body.Children.Clear();
                footer.Children.Clear();
                scroll.ScrollToHome();
                var entries = c.WeeklyDraft();
                Action showList = () => display(-1);
                bool editing = index >= 0;
                back = editing ? showList : close;
                body.Children.Add(WeeklyLabel(editing ? (index == entries.Count ? L.Text("Add interval") :
                    L.Text("Edit interval")) : L.Text("Weekly schedule"),true));
                body.Children.Add(WeeklyLabel(L.Text("Brightness changes gradually in local time. Overnight intervals start on the selected days."),false));
                if (editing) {
                    WeeklyForm(body,footer,scroll,index,showList);
                    return;
                }

                if (entries.Count == 0) body.Children.Add(WeeklyLabel(L.Text("No intervals yet."),false));
                for (int i=0; i<entries.Count; i++) {
                    int slot=i;
                    var item = entries[slot];
                    string names = String.Join(", ",Enumerable.Range(0,7).Where(item.Includes).Select(d => WeeklyDay(d,false)));
                    string summary = WeeklyTime(item.Start)+" – "+WeeklyTime(item.End)+(item.End<item.Start ? " (+1)" : "")+
                        "    ·    "+item.From+" % → "+item.To+" %";
                    var card = new StackPanel();
                    var row = new DockPanel();
                    var toggle = new OptionSwitch { Style=(Style)Window.FindResource("Switch"), IsChecked=item.Enabled,
                        Margin=new Thickness(0,0,8,0), ToolTip=names+"  "+summary };
                    AutomationProperties.SetName(toggle,names+"  "+summary);
                    toggle.Click += delegate {
                        entries[slot]=new WeeklyInterval(item.Days,item.Start,item.End,item.From,item.To,toggle.IsChecked==true);
                        if (c.SetWeekly(entries)) save(false);
                    };
                    row.Children.Add(toggle);
                    var actions = new StackPanel { Orientation=Orientation.Horizontal, VerticalAlignment=VerticalAlignment.Center };
                    DockPanel.SetDock(actions,Dock.Right);
                    row.Children.Add(actions);
                    var details = new StackPanel();
                    var numbers = WeeklyLabel(summary,true);
                    numbers.FontSize=14;
                    numbers.FlowDirection=FlowDirection.LeftToRight;
                    if (Window.FlowDirection==FlowDirection.RightToLeft) numbers.TextAlignment=TextAlignment.Right;
                    details.Children.Add(numbers);
                    details.Children.Add(WeeklyLabel(names,false));
                    row.Children.Add(details);
                    card.Children.Add(row);
                    var confirm = new WrapPanel { Visibility=Visibility.Collapsed, HorizontalAlignment=HorizontalAlignment.Right };
                    confirm.Children.Add(WeeklyLabel(L.Text("Delete this interval?"),false));
                    var no = WeeklyButton(L.Text("No"),delegate { confirm.Visibility=Visibility.Collapsed; });
                    confirm.Children.Add(no);
                    confirm.Children.Add(WeeklyButton(L.Text("Yes"),delegate {
                        entries.RemoveAt(slot);
                        if (c.SetWeekly(entries)) save(false);
                        showList();
                    }));
                    card.Children.Add(confirm);
                    var edit = WeeklyButton(L.Text("Edit"),() => display(slot));
                    var remove = WeeklyButton(L.Text("Delete"),delegate { confirm.Visibility=Visibility.Visible; no.Focus(); });
                    AutomationProperties.SetName(edit,L.Text("Edit")+" "+names+"  "+summary);
                    AutomationProperties.SetName(remove,L.Text("Delete")+" "+names+"  "+summary);
                    actions.Children.Add(edit);
                    actions.Children.Add(remove);
                    body.Children.Add(new Border { CornerRadius=new CornerRadius(10), Background=Color("#F6F6FB"),
                        Padding=new Thickness(8,5,11,5), Margin=new Thickness(0,7,0,0), Child=card });
                }
                footer.Children.Add(WeeklyButton(L.Text("Close"),close));
                if (entries.Count < WeeklyInterval.MaxCount)
                    footer.Children.Add(WeeklyButton(L.Text("Add interval"),() => display(entries.Count),true));
            };
            display(-1);
            return root;
        }

        ComboBox WeeklyPart(string label, int count, int value, ScrollViewer scroll)
        {
            var box = new ComboBox { Style=(Style)Window.FindResource(typeof(ComboBox)), Width=70, ToolTip=label };
            AutomationProperties.SetName(box,label);
            for (int i=0; i<count; i++) box.Items.Add(i.ToString("00",CultureInfo.InvariantCulture));
            box.SelectedIndex=value;
            box.PreviewMouseWheel += delegate(object sender,MouseWheelEventArgs e) {
                if (box.IsDropDownOpen) return;
                e.Handled=true;
                scroll.ScrollToVerticalOffset(scroll.VerticalOffset-e.Delta*.4);
            };
            return box;
        }

        void WeeklyForm(StackPanel body, WrapPanel footer, ScrollViewer scroll, int index, Action showList)
        {
            var entries = c.WeeklyDraft();
            bool adding = index == entries.Count;
            if (adding) entries.Add(new WeeklyInterval(127,420,540,30,70));
            var item = entries[index];
            var days = new CheckBox[7];
            var choices = new WrapPanel { Margin=new Thickness(0,6,0,4) };
            for (int d=0; d<7; d++) {
                days[d] = new CheckBox { Content=WeeklyDay(d,false), IsChecked=item.Includes(d), ToolTip=WeeklyDay(d,true),
                    Foreground=Color("#232840"), FontSize=14, VerticalContentAlignment=VerticalAlignment.Center,
                    Margin=new Thickness(0,4,15,4), Padding=new Thickness(4,2,1,2) };
                AutomationProperties.SetName(days[d],WeeklyDay(d,true));
                choices.Children.Add(days[d]);
            }
            body.Children.Add(choices);
            var times = new ComboBox[4];
            var sliders = new Slider[2];
            var levels = new TextBlock[2];
            for (int i=0; i<2; i++) {
                var group = new StackPanel();
                int minute = i == 0 ? item.Start : item.End;
                string time = i == 0 ? L.Text("Start time") : L.Text("End time");
                var line = new DockPanel();
                var clock = new StackPanel { Orientation=Orientation.Horizontal, FlowDirection=FlowDirection.LeftToRight };
                times[2*i]=WeeklyPart(time+" · "+L.Text("Hours"),24,minute/60,scroll);
                times[2*i+1]=WeeklyPart(time+" · "+L.Text("Minutes"),60,minute%60,scroll);
                clock.Children.Add(times[2*i]);
                clock.Children.Add(Text(" : ",16,true));
                clock.Children.Add(times[2*i+1]);
                DockPanel.SetDock(clock,Dock.Right);
                line.Children.Add(clock);
                line.Children.Add(WeeklyLabel(time,true));
                group.Children.Add(line);
                string title = i == 0 ? L.Text("Start brightness") : L.Text("End brightness");
                var label = WeeklyLabel(title,false);
                levels[i]=Text("",14,true);
                var valueRow = new DockPanel { Margin=new Thickness(0,3,0,0) };
                levels[i].Foreground=Color("#5A48C9");
                DockPanel.SetDock(levels[i],Dock.Right);
                valueRow.Children.Add(levels[i]);
                valueRow.Children.Add(label);
                group.Children.Add(valueRow);
                var track = new Grid { FlowDirection=FlowDirection.LeftToRight };
                track.Children.Add(new Border { Height=6, CornerRadius=new CornerRadius(3), Background=Color("#CCCFE4"),
                    Margin=new Thickness(8,0,8,0) });
                sliders[i]=new Slider { Style=(Style)Window.FindResource("Brightness"), Maximum=100,
                    TickFrequency=1, SmallChange=1, LargeChange=5, Value=i == 0 ? item.From : item.To };
                AutomationProperties.SetName(sliders[i],title);
                track.Children.Add(sliders[i]);
                group.Children.Add(track);
                body.Children.Add(new Border { Background=Color("#F6F6FB"), CornerRadius=new CornerRadius(10),
                    Padding=new Thickness(12,7,12,4), Margin=new Thickness(0,5,0,2), Child=group });
            }

            var status = WeeklyLabel("",false);
            body.Children.Add(status);
            footer.Children.Add(WeeklyButton(L.Text("Cancel"),showList));
            var apply = WeeklyButton(L.Text("Save"),delegate {
                if (!c.SetWeekly(entries)) return;
                save(false);
                showList();
            },true);
            apply.IsDefault=true;
            footer.Children.Add(apply);
            Action validate = delegate {
                int mask=0;
                for (int d=0; d<7; d++) if (days[d].IsChecked==true) mask |= 1 << d;
                int start=times[0].SelectedIndex*60+times[1].SelectedIndex;
                int end=times[2].SelectedIndex*60+times[3].SelectedIndex;
                int from=(int)Math.Round(sliders[0].Value), to=(int)Math.Round(sliders[1].Value);
                levels[0].Text=from+" %";
                levels[1].Text=to+" %";
                bool complete=times.All(box => box.SelectedIndex>=0);
                entries[index]=new WeeklyInterval(mask,complete ? start : -1,end,from,to,item.Enabled);
                bool ok=WeeklyInterval.Valid(entries);
                apply.IsEnabled=ok;
                apply.Opacity=ok ? 1 : .5;
                status.Foreground=Color(ok ? "#606880" : "#A45219");
                status.Text=mask==0 ? L.Text("Select at least one day.") :
                    !complete || start==end ? L.Text("Choose different start and end times to activate the schedule.") :
                    !ok ? L.Text("Intervals cannot overlap, even when switched off.") :
                    WeeklyTime(start)+" – "+WeeklyTime(end)+(end<start ? " (+1)" : "")+"    ·    "+from+" % → "+to+" %";
                if (ok) status.FlowDirection=FlowDirection.LeftToRight;
                else status.FlowDirection=Window.FlowDirection;
                AutomationProperties.SetHelpText(apply,status.Text);
            };
            foreach (var day in days) {
                day.Checked += delegate { validate(); };
                day.Unchecked += delegate { validate(); };
            }
            foreach (var part in times) part.SelectionChanged += delegate { validate(); };
            foreach (var value in sliders) value.ValueChanged += delegate { validate(); };
            validate();
        }
    }
}
