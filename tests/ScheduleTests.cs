using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace LumaPair
{
    internal static class ScheduleTests
    {
        static void Levels(Action<bool,string> expect)
        {
            var monday = new DateTime(2026,12,28);
            var c = new Config();
            expect(c.WeeklyLevel(monday)==-1 && c.WriteWeekly().Length==0,"weekly empty by default");
            var morning = new WeeklyInterval(31,420,540,0,100);
            var night = new WeeklyInterval(96,1380,60,100,0);
            var adjacent = new WeeklyInterval(1,60,120,55,55);
            var draft = new[] { morning,night,adjacent,new WeeklyInterval(127,720,780,50,50,false) };
            expect(c.SetWeekly(draft),"weekly multiple days and adjacent endpoints accepted");
            draft[0]=null;
            c.WeeklyDraft().Clear();
            expect(c.WeeklyLevel(monday)==50 && c.WeeklyLevel(monday.AddHours(1))==55 &&
                c.WeeklyLevel(monday.AddHours(2))==-1,"overnight spill and half-open endpoints");
            expect(c.WeeklyLevel(DateTime.MinValue)==50 && c.WeeklyLevel(DateTime.MaxValue)==-1,
                "weekly calendar endpoints do not overflow");
            expect(c.WeeklyLevel(monday.AddHours(7).AddSeconds(36))==1 &&
                c.WeeklyLevel(monday.AddHours(7).AddSeconds(36).AddTicks(-1))==0 &&
                c.WeeklyLevel(monday.AddHours(9).AddTicks(-1))==100,"sub-minute interpolation");
            expect(c.WeeklyLevel(monday.AddDays(6).AddHours(23).AddSeconds(36))==100,
                "descending interpolation rounds the resulting level");
            bool exact=true;
            for (int minute=0; minute<10080; minute++) {
                int d=minute/1440, t=minute%1440;
                int wanted=-1;
                if (d<5 && t>=420 && t<540) wanted=(int)Math.Round((t-420)*100m/120,MidpointRounding.AwayFromZero);
                if ((d==0 || d==6) && t<60) wanted=(int)Math.Round((60-t)*100m/120,MidpointRounding.AwayFromZero);
                if (d>=5 && t>=1380) wanted=(int)Math.Round((1500-t)*100m/120,MidpointRounding.AwayFromZero);
                if (d==0 && t>=60 && t<120) wanted=55;
                exact &= c.WeeklyLevel(monday.AddMinutes(minute))==wanted;
            }
            expect(exact,"weekly independent reference across all 10080 minutes and New Year");
            foreach (var overlap in new[] {
                new WeeklyInterval(1,59,60,5,5), new WeeklyInterval(64,1200,1381,5,5),
                new WeeklyInterval(64,1300,120,5,5), new WeeklyInterval(1,0,1,5,5,false),night
            }) expect(!c.SetWeekly(new[]{night,overlap}) && c.WeeklyLevel(monday)==50,
                "weekly reject overlap without changing live plan");
            var records = c.WriteWeekly();
            expect(records.SequenceEqual(new[]{"31,420,540,0,100,1","96,1380,60,100,0,1",
                "1,60,120,55,55,1","127,720,780,50,50,0"}),"weekly canonical records");
            var restored = new Config();
            restored.ReadWeekly(records);
            records[0]="";
            expect(restored.WriteWeekly().SequenceEqual(c.WriteWeekly()) &&
                restored.WeeklyLevel(monday.AddHours(12))==-1,"weekly isolated storage and disabled interval");
            foreach (string bad in new[] { null,"","1,0,60,10,10","1,0,60,10,10,1,0","1,0,60,10,10,2",
                "00,0,60,10,10,1","0,0,60,10,10,1","128,0,60,10,10,1","1,0,0,10,10,1","1,0,1440,10,10,1",
                "1,1440,60,10,10,1","1,-1,60,10,10,1","1,0,60,-1,10,1","1,0,60,10,101,1","1,0,60,101,10,1",
                "x,0,60,10,10,1","1,0,60,10,10,1 ","01,0,60,10,10,1","1,0,60,10,10,1\0","1,539,600,40,50,1",
                new string('9',300) }) {
                restored.ReadWeekly(new[]{morning.Encode(),bad});
                expect(restored.WriteWeekly().Length==0,"weekly damaged schedule discarded atomically");
            }
            var many = Enumerable.Range(0,WeeklyInterval.MaxCount+1).Select(i =>
                new WeeklyInterval(127,i,i+1,100,100).Encode()).ToArray();
            restored.ReadWeekly(many.Take(WeeklyInterval.MaxCount).ToArray());
            expect(restored.WriteWeekly().Length==WeeklyInterval.MaxCount,"weekly storage boundary");
            restored.ReadWeekly(many);
            expect(restored.WriteWeekly().Length==0,"weekly oversized list rejected");
            restored.ReadWeekly(new[]{"127,1439,1438,100,100,1"});
            expect(restored.WeeklyLevel(monday)==100,"weekly longest canonical record");
            restored.ReadWeekly(null);
            expect(restored.WeeklyLevel(monday)==-1,"weekly absent profile");
        }

        internal static void Run(Action<bool,string> expect)
        {
            Levels(expect);
            var c = new Config();
            c.ReadWeekly(new[]{"17,1380,80,90,0,1","127,480,540,40,50,0"});
            var copy=c.Copy();
            c.ReadWeekly(null);
            byte[] json=ProfileFile.Encode(copy);
            var next=ProfileFile.Decode(json,c);
            expect(copy.WriteWeekly().Length==2 && next.WriteWeekly().SequenceEqual(copy.WriteWeekly()),
                "weekly copy and JSON profile round trip");
            string damaged=Encoding.UTF8.GetString(json).Replace("17,1380,80,90,0,1","17,1380,80,101,0,1");
            bool rejected=false;
            try { ProfileFile.Decode(Encoding.UTF8.GetBytes(damaged),c); }
            catch (InvalidDataException) { rejected=true; }
            expect(rejected,"weekly invalid profile rejected");
            string original=L.Current;
            try {
                foreach (string language in L.Codes) {
                    L.Select(language);
                    Editor(expect,language);
                }
            } finally { L.Select(original); }
        }

        static IEnumerable<T> Controls<T>(DependencyObject parent) where T : FrameworkElement
        {
            foreach (object item in LogicalTreeHelper.GetChildren(parent)) {
                var child=item as FrameworkElement;
                if (child==null) continue;
                if (child is T) yield return (T)child;
                foreach (var nested in Controls<T>(child)) yield return nested;
            }
        }

        static void Editor(Action<bool,string> expect, string language)
        {
            var c=new Config();
            int saves=0;
            var ui=new Interface(c,true,b=>++saves,b=>true,delegate{});
            try {
                bool closed=false;
                var body=ui.ScheduleEditor(delegate { closed=true; });
                body.Language=ui.Window.Language;
                body.FlowDirection=ui.Window.FlowDirection;
                int initial=saves;
                Func<string,Button> find=label => Controls<Button>(body).Single(button=>(string)button.Content==L.Text(label));
                Action<string> click=label => find(label).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                click("Add interval");
                var days=Controls<CheckBox>(body).ToArray();
                var times=Controls<ComboBox>(body).ToArray();
                var sliders=Controls<Slider>(body).ToArray();
                expect(days.Length==7 && times.Length==4 && sliders.Length==2 &&
                    times.All(box=>!String.IsNullOrEmpty(AutomationProperties.GetName(box))),language+" schedule controls");
                foreach (var box in days) box.IsChecked=false;
                expect(!find("Save").IsEnabled,language+" schedule empty selection");
                days[6].IsChecked=true;
                times[0].SelectedIndex=times[2].SelectedIndex;
                expect(!find("Save").IsEnabled,language+" schedule zero duration");
                times[0].SelectedIndex=23;
                times[1].SelectedIndex=15;
                times[2].SelectedIndex=1;
                times[3].SelectedIndex=45;
                sliders[0].Value=85;
                sliders[1].Value=15;
                body.Measure(new Size(410,320));
                body.Arrange(new Rect(0,0,410,320));
                body.UpdateLayout();
                var submit=find("Save");
                expect(submit.IsEnabled && saves==initial && submit.TranslatePoint(new Point(),body).Y+submit.ActualHeight<=321 &&
                    Controls<ScrollViewer>(body).Single().ScrollableHeight>0,language+" schedule fixed save and scrollable draft");
                click("Save");
                expect(saves==initial+1 && c.WriteWeekly().Single()=="64,1395,105,85,15,1",language+" schedule commit");
                click("Add interval");
                times=Controls<ComboBox>(body).ToArray();
                times[0].SelectedIndex=1;
                expect(!find("Save").IsEnabled,language+" schedule previous Sunday overlap");
                click("Cancel");
                click("Edit");
                Controls<Slider>(body).First().Value=40;
                click("Cancel");
                expect(saves==initial+1 && c.WriteWeekly().Single()=="64,1395,105,85,15,1",language+" schedule cancellation");
                click("Edit");
                Controls<Slider>(body).Last().Value=0;
                click("Save");
                var toggle=Controls<CheckBox>(body).Single();
                toggle.IsChecked=false;
                toggle.RaiseEvent(new RoutedEventArgs(CheckBox.ClickEvent));
                expect(saves==initial+3 && c.WriteWeekly().Single()=="64,1395,105,85,0,0",language+" schedule edit and disable");
                click("Delete");
                click("No");
                expect(saves==initial+3 && c.WriteWeekly().Length==1,language+" schedule retain");
                click("Delete");
                click("Yes");
                click("Close");
                expect(closed && saves==initial+4 && c.WriteWeekly().Length==0,language+" schedule delete");
            } finally { ui.Window.Close(); }
        }
    }
}
