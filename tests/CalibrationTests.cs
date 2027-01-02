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
            BrightnessFactsTests.Run(Expect);
            MeasuredCurveTests.Run(Expect);
            TestBrightnessFit(folder,view);
            TestBrightnessNotes(folder,view);
            TestIndividualReturn(view);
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

        static void TestIndividualReturn(View sample)
        {
            var v=new View { Level=31,Status=sample.Status,Panels=sample.Panels.Select(p=>p.Copy()).ToList() };
            var laptop=v.Panels[0];
            var desk=v.Panels[1];
            laptop.Percent=31;
            desk.Percent=19;
            var c=new Config { ShowIndicator=false };
            var curve=new[]{0,15,33,62,100};
            c.SetCalibration(desk.Id,curve);
            c.SetOffset(desk.Id,4);
            var ui=new Interface(c,true,b=>{},b=>true,delegate{});
            ui.Render(v);
            var rows=ui.Get<StackPanel>("MonitorRows");
            Func<int,ComboBox> picker=i=>Controls<ComboBox>(rows.Children[i]).Single();
            Action<int> reset=delegate(int index) {
                var box=picker(index);
                int last=box.Items.Count-1;
                Expect(((string)box.Items[last]).StartsWith(L.Text("Use calibrated brightness")),
                    "individual target offers a return to calibration");
                box.SelectedIndex=last;
            };
            ui.SetIndividual(desk.Id,40);
            Expect(c.Source=="manual" && c.Individual.Count==1 && c.Individual[desk.Id]==40,
                "temporary desk level follows an automatic source");
            reset(2);
            Expect(c.Source=="auto" && c.BeforeIndividual==null && !c.Individual.Any() &&
                c.Offset(desk.Id)==0 && (string)picker(2).SelectedItem=="19 %" &&
                ui.Get<ComboBox>("Source").SelectedIndex==0,"reset resumes laptop and calibrated level immediately");
            laptop.Percent=32;
            ui.Render(v);
            Expect((string)picker(2).SelectedItem=="20 %","a resumed receiver tracks subsequent laptop changes");

            // A curve on the source freezes its level while the user edits another
            // display. This hold alone must not keep the session in manual mode.
            c.SetCalibration(laptop.Id,curve);
            var spare=new Panel { Id=new string('C',64),Name="Extra",Connection="HDMI",Percent=54 };
            v.Panels.Add(spare);
            ui.Render(v);
            ui.SetIndividual(desk.Id,41);
            ui.SetIndividual(spare.Id,54);
            Expect(c.Individual[laptop.Id]==32 && c.Individual.Count==3,"two edits and a frozen source");
            var copy=c.Copy();
            var ids=v.Panels.Select(p=>p.Id).ToArray();
            var layout=Workspace.Create("Check","manual",55,false,ids,ids);
            Expect(copy.StoreWorkspace(null,layout) && copy.ChooseWorkspace(layout,v.Panels) &&
                !copy.Individual.Any() && copy.ChooseWorkspace(null,v.Panels),"switch away and back during editing");
            copy.RemoveIndividual(desk.Id);
            copy.RemoveIndividual(spare.Id);
            Expect(copy.Source=="auto" && !copy.Individual.Any() && c.Individual.Count==3,
                "workspace restoration and snapshots retain independent temporary holds");
            reset(2);
            Expect(c.Source=="manual" && c.Individual[spare.Id]==54,"keep the other explicit level");
            var sync=Controls<CheckBox>(rows.Children[3]).Single(x=>
                AutomationProperties.GetName(x).StartsWith(L.Text("Sync brightness —")));
            sync.IsChecked=false;
            sync.RaiseEvent(new RoutedEventArgs(CheckBox.ClickEvent));
            Expect(c.Source=="auto" && !c.Linked.Contains(spare.Id) && !c.Individual.Any(),
                "unlinking the last edit releases the frozen source without relinking the receiver");
            var settings=new Dictionary<string,object>();
            Prefs.Encode(c,(k,value)=>settings[k]=value);
            var portable=ProfileFile.Decode(ProfileFile.Encode(c),new Config());
            Expect(Prefs.Decode(k=>settings[k]).Source=="auto" && !settings.ContainsKey("heldLevels") &&
                portable.Source=="auto" && !portable.Linked.Contains(spare.Id) && portable.Calibrated(desk.Id,31)==19,
                "restart and portable profile preserve source, curve and opt-out");

            ui.SetIndividual(desk.Id,38);
            ui.SetIndividual(laptop.Id,46);
            reset(2);
            Expect(c.Source=="manual" && c.Individual[laptop.Id]==46,"editing a held screen makes it explicit");
            reset(1);
            Expect(c.Source=="auto" && !c.Individual.Any(),"last explicit source edit released");
            c.Source=laptop.Id;
            ui.Render(v);
            ui.SetIndividual(desk.Id,45);
            Expect(c.SetCalibration(desk.Id,new[]{0,18,40,72,100}) && c.Source==laptop.Id &&
                !c.Individual.Any(),"saving a curve resumes a pinned source");
            ui.Render(v);
            ui.SetIndividual(desk.Id,45);
            ui.QuickPreset(1);
            ui.SetIndividual(desk.Id,50);
            reset(2);
            Expect(c.Source=="manual" && c.Manual==c.Presets[1] && !c.Individual.Any(),
                "an explicit shared preset supersedes the previous temporary session");
            ui.Window.Close();
        }

        static void TestBrightnessNotes(string folder,View sample)
        {
            var v=new View { Level=31,Status=sample.Status,Panels=sample.Panels.Select(x=>x.Copy()).ToList() };
            var source=v.Panels[0];
            var external=v.Panels[1];
            source.Percent=31;
            external.Percent=19;
            var c=new Config { Enabled=true, Source="auto", FollowRules=true };
            c.SetCalibration(external.Id,new[]{0,15,33,62,100});
            var ui=new Interface(c,true,b=>{},b=>true,delegate{});
            ui.Render(v);
            var rows=ui.Get<StackPanel>("MonitorRows");
            var row=rows.Children[2];
            Func<string> note=()=>String.Join(" ",Controls<TextBlock>(rows.Children[2])
                .Where(t=>t.Visibility==Visibility.Visible && (t.Text.StartsWith(L.Text("Brightness calibration")) ||
                    t.Text.StartsWith(L.Text("Individual brightness")))).Select(t=>t.Text));
            var offset=Controls<ComboBox>(row).Single();
            Expect(note().Contains("31 % → 19 %") && (string)offset.SelectedItem=="19 %",
                "calibrated level is selected before manual adjustment");
            offset.SelectedItem="15 %";
            Expect(c.Offset(external.Id)==-4 && (string)offset.SelectedItem=="15 %" &&
                !note().Contains("−4") && note().Contains("15 %") && external.Percent==19,
                "manual change shows a target without rewriting the live level");
            external.Percent=15;
            ui.Render(v);
            Capture(ui,folder,"Screens",802,697,"brightness-calibrated");
            v.Cap=13;
            ui.Render(v);
            Expect((string)offset.SelectedItem=="13 %" && !offset.Items.Contains("14 %") &&
                c.Offset(external.Id)==-4 && note().Contains("13 %"),"cap affects offered levels, not the saved correction");
            offset.SelectedItem="10 %";
            Expect(c.Offset(external.Id)==-9 && (string)offset.SelectedItem=="10 %","selection below the current limit");
            offset.SelectedIndex=offset.Items.Count-1;
            Expect(c.Offset(external.Id)==0 && (string)offset.SelectedItem=="13 %","reset while capped");
            v.Cap=100;
            ui.Render(v);
            offset.SelectedItem="16 %";
            Expect(c.Offset(external.Id)==-3 && (string)offset.SelectedItem=="16 %","percentage maps to signed correction");
            source.Percent=32;
            ui.Render(v);
            Expect(row==rows.Children[2] && note().Contains("32 % → 20 %") && (string)offset.SelectedItem=="17 %",
                "follow a moving source in place");
            c.Range(external.Id,18,42);
            ui.Render(v);
            Expect(note().Contains(L.Text("After manual adjustment")+"  17 %") &&
                note().Contains(L.Text("Brightness range")) && (string)offset.SelectedItem=="18 %",
                "distinguish a persistent adjustment from the effective display floor");
            var editor=ui.CalibrationEditor(external,delegate {});
            Expect(Controls<TextBlock>(editor).Any(t=>t.Text.Contains(L.Text("Brightness range")) &&
                t.Text.Contains("17 %") && t.Text.Contains("18 – 42 %")),
                "the calibration preview explains a limit applied after the correction");
            c.Range(external.Id,0,100);
            ui.Render(v);
            var sync=Controls<CheckBox>(row).First(x=>AutomationProperties.GetName(x).StartsWith(L.Text("Sync brightness —")));
            sync.IsChecked=false;
            sync.RaiseEvent(new RoutedEventArgs(CheckBox.ClickEvent));
            Expect(note()=="" && !offset.IsEnabled,"hide correction for unlinked monitor");
            sync.IsChecked=true;
            sync.RaiseEvent(new RoutedEventArgs(CheckBox.ClickEvent));
            Expect((string)offset.SelectedItem=="17 %" && c.Offset(external.Id)==-3,"restore correction when relinked");
            c.Enabled=false;
            ui.Render(v);
            Expect(note()=="" && !offset.IsEnabled && (string)offset.SelectedItem=="—","no active target claimed during pause");
            c.Enabled=true;
            v.Conflict=true;
            ui.Render(v);
            Expect(note()=="","conflicting controller has no calculated status");
            v.Conflict=false;
            v.Cap=100;
            c.Source=Config.Adaptive;
            v.SourceId=external.Id;
            ui.Render(v);
            Expect(note()=="","do not correct the source itself");
            c.Source="manual";
            c.Manual=31;
            c.Individual[external.Id]=14;
            ui.Render(v);
            var localBox=Controls<ComboBox>(rows.Children[2]).Single();
            Expect(note().Contains("14 %") && (string)localBox.SelectedItem=="14 %","local override bypasses both adjustments");
            localBox.SelectedItem="72 %";
            Expect(c.Individual[external.Id]==72 && c.Offset(external.Id)==-3,
                "editing temporary individual level cannot change calibration or persistent offset");
            v.Automatic=true;
            ui.Render(v);
            Expect(note().Contains("31 % → 19 %") && note().Contains("16 %"),"automatic mode uses the shared calculation");
            v.Automatic=false;
            v.SourceId=null;
            ui.Render(v);
            ui.Get<Slider>("Level").Value=47;
            Expect(note().Contains("47 % → 31 %") && note().Contains("28 %"),"slider refresh does not wait for the worker");
            c.Range(external.Id,18,42);
            ui.Render(v);
            Expect(!localBox.Items.Contains("17 %") && !localBox.Items.Contains("43 %") &&
                localBox.Items.Contains("18 %") && localBox.Items.Contains("42 %"),"advanced brightness bounds");
            v.Cap=8;
            ui.Render(v);
            Expect((string)localBox.SelectedItem=="8 %" && !localBox.Items.Contains("18 %"),"active cap below display minimum");
            v.Cap=100;
            c.Range(external.Id,0,100);
            foreach (int n in new[]{0,1,24,25,49,50,51,72,99,100}) {
                c.Manual=n;
                ui.Render(v);
                int start=c.Calibrated(external.Id,n);
                int lo=Math.Max(0,start-50), hi=Math.Min(100,start+50);
                Expect((string)localBox.SelectedItem==c.SharedTarget(external.Id,n)+" %","percent after resync");
                for (int i=lo;i<=hi;++i) {
                    localBox.SelectedItem=i+" %";
                    Expect(c.SharedTarget(external.Id,n)==i && (string)localBox.SelectedItem==i+" %",
                        "all displayed targets round-trip at "+n+" to "+i);
                }
            }
            localBox.SelectedIndex=localBox.Items.Count-1;
            Expect(c.Offset(external.Id)==0 && (string)localBox.SelectedItem=="100 %","reset to full brightness");
            Capture(ui,folder,"Screens",646,550,"target-small",true);
            v.PowerStates=new Dictionary<string,PowerEvent> { {external.Id,PowerEvent.None} };
            ui.Render(v);
            Expect(note()=="","ignore stale hardware levels while waking up");
            ui.Window.Close();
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
            ui.StoreCalibration=(value,publish)=>publish();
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
