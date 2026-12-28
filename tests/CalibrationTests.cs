using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Shapes;

namespace LumaPair
{
    internal static partial class Tests
    {
        static void CalibrationTests(string folder, View view)
        {
            string id = view.Panels[1].Id;
            var profile = new Config { Source=Config.Adaptive, LastSource=Config.Adaptive };
            var defaults = new[]{0,25,50,75,100};
            var curve = new[]{4,16,38,68,95};
            Expect(profile.SetCalibration(id,curve) && profile.Linked.Count==0 &&
                profile.Calibration(id).SequenceEqual(curve) && profile.Calibrated(id,100)==95,
                "curve does not grant screen access");
            int previous = 0;
            for (int n=0; n<=100; n++) {
                int mapped = profile.Calibrated(id,n);
                Expect(mapped>=previous && mapped>=4 && mapped<=95 && profile.Calibrated(null,n)==n &&
                    (n%25!=0 || mapped==curve[n/25]),"monotone calibrated brightness at "+n);
                previous=mapped;
            }
            var snapshot = profile.Copy();
            curve[0]=11;
            profile.Calibration(id)[0]=12;
            Expect(profile.Calibrated(id,0)==4 && profile.Calibrated(id,60)==50,
                "curve is isolated from both caller and editor arrays");
            Expect(profile.SetCalibration(id,defaults) && profile.WriteCalibration().Length==0 &&
                snapshot.Calibrated(id,60)==50,"reset removes only live curve");
            foreach (var bad in new int[][] {null,new int[3],new int[6],new[]{-1,5,10,70,80},
                new[]{0,5,10,70,101},new[]{0,1,26,25,97}})
                Expect(!snapshot.SetCalibration(id,bad) && snapshot.Calibrated(id,60)==50,"reject malformed points");
            Expect(!snapshot.SetCalibration("wrong",defaults) && !snapshot.SetCalibration(null,defaults),"invalid identities rejected");
            snapshot.SetOffset(id,8);
            var state = new State { Local=true, Supply=1, Display=1, Lid=1 };
            Expect(Rules.Target(snapshot,state,60,id)==58 && Rules.Target(snapshot,state,100,id)==100,
                "curve before offset and endpoint clamp");
            snapshot.TimerCap=37;
            snapshot.TimerEnd=100;
            Expect(Rules.Target(snapshot,state,60,id)==37,"limits applied last");
            snapshot.Source="manual";
            snapshot.Individual[id]=14;
            Expect(Rules.Target(snapshot,state,60,id)==14,"absolute screen override bypasses correction");
            snapshot.Source=Config.Adaptive;
            var records = new Dictionary<string,object>();
            Prefs.Encode(snapshot,(k,v)=>records[k]=v);
            var restored=Prefs.Decode(k=>records.ContainsKey(k)?records[k]:null);
            Expect(restored.Source==Config.Adaptive && restored.LastSource==Config.Adaptive &&
                restored.Calibrated(id,60)==50 && restored.Offset(id)==8,"profile restores source, correction and curve");
            records["Calibration"]=new[]{null,"",id+"=-1,25,50,75,99",id+"=4,25,23,75,85",id+"=1,2,x,4,5",
                id+"=5,25,50,75",id+"=5,25,50,75,101",id+"=3,3,4,4,4,4"};
            Expect(Prefs.Decode(k=>records[k]).Calibration(id).SequenceEqual(defaults),"corrupted records ignored");

            var oldTheme=Theme.Current;
            string oldLanguage=L.Current;
            try {
                foreach (var language in L.Codes) foreach (Theme.Palette palette in Enum.GetValues(typeof(Theme.Palette))) {
                    L.Select(language);
                    Theme.Select(palette);
                    TestCurveLayout(folder,view,language,palette);
                }
            } finally { Theme.Select(oldTheme); L.Select(oldLanguage); }
        }

        static void TestCurveLayout(string folder, View sample, string language, Theme.Palette palette)
        {
            var view = new View { Level=64, Status=sample.Status, Panels=sample.Panels.Select(p=>p.Copy()).ToList(), Cap=60 };
            var first=view.Panels[0];
            var desk=view.Panels[1];
            var c=new Config();
            c.SetOffset(desk.Id,5);
            int saves=0;
            var ui=new Interface(c,true,b=>++saves,b=>true,delegate{});
            ui.Render(view);
            var choices = ui.Get<ComboBox>("Source");
            choices.SelectedItem=L.Text("Last screen adjusted");
            view.SourceId=desk.Id;
            ui.Render(view);
            Expect(c.Source==Config.Adaptive && view.ActiveSource(c)==desk.Id &&
                Controls<CheckBox>(ui.Get<StackPanel>("MonitorRows")).Count(b=>
                    AutomationProperties.GetName(b).StartsWith(L.Text("Sync brightness —")))==2,
                language+" active adaptive source can be unlinked");
            bool closed=false;
            int before=saves;
            var body = ui.CalibrationEditor(desk,delegate { closed=true; });
            body.Language=ui.Window.Language;
            body.FlowDirection=ui.Window.FlowDirection;
            TextElement.SetFontFamily(body,ui.Window.FontFamily);
            var sliders=Controls<Slider>(body).ToArray();
            var submit=Controls<Button>(body).Single(b=>b.IsDefault);
            var reset=Controls<Button>(body).Single(b=>(string)b.Content==L.Text("Reset to defaults"));
            Expect(sliders.Length==6 && sliders.All(s=>!String.IsNullOrEmpty(AutomationProperties.GetName(s))),
                language+" five controls plus preview");
            sliders[2].Value=90;
            Expect(!submit.IsEnabled && saves==before,language+" decreasing segment rejected");
            reset.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Expect(sliders[2].Value==50 && submit.IsEnabled && saves==before,language+" reset edits local draft only");
            sliders[0].Value=4;
            sliders[1].Value=15;
            sliders[2].Value=38;
            sliders[3].Value=68;
            sliders[4].Value=95;
            sliders[5].Value=60;
            Expect(Controls<TextBlock>(body).Any(t=>t.Text=="55 %") &&
                Controls<Polyline>(body).Single().Points.Count==5 &&
                c.Calibrated(desk.Id,60)==60 && saves==before,language+" preview reflects curve and offset only in draft");
            sliders[5].Value=90;
            Expect(Controls<TextBlock>(body).Any(t=>t.Text=="60 %"),language+" preview reflects cap");
            sliders[5].Value=60;
            body.Measure(new Size(490,640));
            int height=(int)Math.Ceiling(body.DesiredSize.Height);
            body.Arrange(new Rect(0,0,490,height));
            body.UpdateLayout();
            Expect(sliders.All(s=>s.ActualWidth>260) && Controls<ScrollViewer>(body).Single().ScrollableHeight<1,
                language+" "+palette+" all calibration controls visible");
            if (language=="en" || language=="ru" || language=="ar")
                Image(body,folder,language+"-calibration-"+palette,490,height);
            body.Measure(new Size(410,330));
            body.Arrange(new Rect(0,0,410,330));
            body.UpdateLayout();
            Expect(submit.TranslatePoint(new Point(),body).Y+submit.ActualHeight<=331 &&
                Controls<ScrollViewer>(body).Single().ScrollableHeight>0,language+" small viewport scroll with fixed save");
            submit.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Expect(closed && saves==before+1 && c.Calibrated(desk.Id,60)==50 && c.Offset(desk.Id)==5,
                language+" single commit preserves offset");
            ui.SetIndividual(first.Id,12);
            Expect(c.Source=="manual" && c.LastSource==Config.Adaptive && ui.CanReturn &&
                c.Individual[desk.Id]==desk.Percent,language+" local adjustment preserves calibrated source brightness");
            ui.ReturnToSource();
            Expect(c.Source==Config.Adaptive && !c.Individual.Any(),language+" restore adaptive mode");
            ui.Window.Close();
        }
    }
}
