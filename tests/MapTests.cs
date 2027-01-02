using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace LumaPair
{
    internal static partial class Tests
    {
        static void MapTests(string folder, List<Panel> sample)
        {
            var first=sample[0].Copy();
            var second=sample[1].Copy();
            first.Width=1920; first.Height=1080; first.Primary=true;
            second.Left=-2560;second.Top=-360;second.Width=2560;second.Height=1440;
            var v=new View { Panels=new List<Panel>{first,second}, Level=64 };
            bool exact;
            var boxes=DesktopLayout.Fit(v.Panels,560,150,out exact);
            Expect(exact && boxes[1].Left<boxes[0].Left && boxes[1].Top<boxes[0].Top &&
                boxes[1].Width>boxes[0].Width && boxes[0].Right<=560.01,"relative positions and scale");
            var same=first.Copy();
            boxes=DesktopLayout.Fit(new[]{first,same},560,150,out exact);
            Expect(!exact && boxes[1].Left>=boxes[0].Right,"clone layout fallback");
            same.Top=-1080;
            boxes=DesktopLayout.Fit(new[]{first,same},560,150,out exact);
            Expect(exact && boxes[1].Bottom<=boxes[0].Top+.01,"vertically stacked screens");
            var c=new Config { Night=true, Start=22, End=7, NightCap=30,
                Battery=true,BatteryCap=35,DimIdle=true,DimCap=30,DimMinutes=1 };
            var s=new State { Local=true, Supply=0, Display=1, Lid=1, Hour=0, IdleSeconds=80 };
            LimitCause reasons;
            Expect(Rules.Cap(c,s,out reasons)==30 && reasons==(LimitCause.Idle|LimitCause.Schedule),"tied limits");
            s.Hour=7;
            Expect(Rules.Cap(c,s,out reasons)==30 && reasons==LimitCause.Idle,"end of night across midnight");
            s.IdleSeconds=10;
            Expect(Rules.Cap(c,s,out reasons)==35 && reasons==LimitCause.Battery,"active battery cap");
            c.TimerEnd=60000; c.TimerCap=15;
            Expect(Rules.Cap(c,s,out reasons)==15 && reasons==LimitCause.Timer,"timer overrides battery");
            v.Cap=30; v.Limits=LimitCause.Schedule;
            c.SetOffset(second.Id,5);
            second.Percent=30;
            var ui=new Interface(c,true,b=>{},b=>true,delegate{});
            ui.Render(v);
            var map=new Interface.DisplayMap(ui,ui.Window,second.Id,false);
            Func<string,bool> has = text=>Controls<TextBlock>(map.Detail).Any(t=>t.Text.Contains(text));
            Expect(has("07:00") && has(L.Text("After manual adjustment")) && has("69 %") && has("30 %"),
                "explanation of manual setting and active cap");
            c.SetCalibration(second.Id,new[] {0,16,38,65,95});
            map.Refresh();
            Expect(has(L.Text("Brightness calibration")) && has(c.Calibrated(second.Id,64)+" %"),"curve precedes offset and cap");
            c.SetPower(second.Id,PowerEvent.Lid|PowerEvent.Lock,5);
            v.PowerStates=new Dictionary<string,PowerEvent>{{second.Id,PowerEvent.Lid|PowerEvent.Lock}};
            map.Refresh();
            Expect(has(L.Text("Full power-off")) && has(L.Text("When the lid closes")) &&
                has(L.Text("When Windows locks")) && !has("30 %"),"show both reasons without stale brightness");
            v.PowerStates[second.Id]=PowerEvent.None;
            map.Refresh();
            Expect(has(L.Text("Waiting for the monitor to confirm power-on")),"awaiting power confirmation");
            c.Source=Config.Adaptive;
            c.Linked.Remove(first.Id);
            c.ScreenWheel=true;
            second.DeviceName="SIMULATED";
            v.Pending=1;v.Level=-1;
            ui.Render(v);
            ui.SetGroupLevel(second.Id,null,82);
            Expect(!ui.QuickAvailable && ui.WheelDevices().Length==0 && c.Source==Config.Adaptive &&
                !ui.Get<Slider>("Level").IsEnabled,"no wheel, slider or source switch until wake confirmation");
            c.Source="auto";
            c.Linked.Add(first.Id);
            v.Pending=0;v.Level=64;
            v.PowerStates=null;
            ui.Render(v);
            map.Choose(first.Id);
            Expect(has(L.Text("This screen sets the shared brightness.")),"source is read only");
            v.Conflict=true;
            map.Refresh();
            Expect(has(L.Text("MonitorOff is controlling brightness")),"conflicting service");
            v.Conflict=false;
            v.Cap=100; v.Limits=LimitCause.None;
            ui.SetGroupLevel(second.Id,new HashSet<string>{first.Id},42);
            Expect(c.Individual.Count==2 && c.Individual[first.Id]==42 && c.Individual[second.Id]==42,"one group level");
            ui.ReturnToSource();
            Expect(!c.Individual.Any() && c.Offset(second.Id)==5,"restore after temporary group");
            Action<ProbeReport> complete=null;
            Func<bool> cancelled=null;
            ui.RequestProbe=(id,abort,done)=>{cancelled=abort;complete=done;};
            map=new Interface.DisplayMap(ui,ui.Window,second.Id,true);
            map.Start();
            Expect(complete!=null && !cancelled(),"explicit check");
            map.Choose(first.Id);
            Expect(cancelled(),"changing selection cancels diagnostics");
            complete(new ProbeReport {Brightness=99});
            Expect(!has("99 %"),"ignore late reply for previous selection");
            map.Choose(second.Id);
            map.Start();
            complete(null);
            Expect(has(L.Text("Could not access screens. Click Refresh.")),"timeout recovery");
            map.Start();
            complete(new ProbeReport {Brightness=30,Contrast=52,Power=1,Input=17});
            Expect(has("52 %") && has("0x11") && has(L.Text("No response")),"partial diagnostics report");
            v.Panels.Clear();
            map.Refresh();
            Expect(map.Picker.Items.Count==0 && map.Map.Children.Count==0,"disconnect with diagnostics open");
            ui.Window.Close();
            v.Panels.Add(first); v.Panels.Add(second);
            v.Cap=30; v.Limits=LimitCause.Schedule;
            foreach(string lang in L.Codes) {
                L.Select(lang);
                var config=new Config { Night=true, NightCap=30,End=7 };
                config.SetOffset(second.Id,5);
                config.SetCalibration(second.Id,new[] {0,16,38,65,95});
                ui=new Interface(config,true,b=>{},b=>true,delegate{});
                ui.Render(v);
                ui.RequestProbe=(id,abort,done)=>done(new ProbeReport {Brightness=30,Contrast=52,Power=1,Input=17});
                foreach(bool diagnosis in new[]{false,true}) {
                    map=new Interface.DisplayMap(ui,ui.Window,second.Id,diagnosis);
                    if(diagnosis) map.Start();
                    foreach (int width in new[]{628,424}) {
                        int height=width==628?670:375;
                        var body=map.Body;
                        body.Measure(new Size(width,height));
                        body.Arrange(new Rect(0,0,width,height));
                        body.UpdateLayout();
                        Expect(map.Map.Children.Count==2 && map.Picker.SelectedIndex==1 && map.Map.ActualWidth>320,
                            "selectable screen map "+lang+" "+width);
                        if((lang=="ru"||lang=="en"||lang=="ar") && width==628)
                            Image(body,folder,lang+(diagnosis?"-diagnostics":"-map"),width,height);
                    }
                }
                ui.Window.Close();
            }
            L.Select("ru");
        }
    }
}
