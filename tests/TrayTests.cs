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
        static void RenderPanel(FrameworkElement body,string folder,string name)
        {
            body.Measure(new Size(500,620));
            Size size = body.DesiredSize;
            body.Arrange(new Rect(size));
            body.UpdateLayout();
            Image(body,folder,name,(int)Math.Ceiling(size.Width),(int)Math.Ceiling(size.Height));
        }

        static void TrayTests(string folder,List<Panel> displays)
        {
            var original = Prefs.Decode(k => null);
            Expect(original.QuickTray && original.TrayWheel && !original.ScreenWheel && original.ShowIndicator,
                "upgraded profiles get local tray controls and no global wheel gesture");
            var v = new View { Level=64, Panels=displays.Select(p=>p.Copy()).ToList() };
            var left = v.Panels[0];
            var right = v.Panels[1];
            left.DeviceName = "DISPLAY1";
            right.DeviceName = "DISPLAY2";
            var c = new Config { ScreenWheel=true, ShowIndicator=false };
            int saved = 0;
            var ui = new Interface(c,true,b=>++saved,b=>true,delegate{});
            var panel = new Interface.QuickPanel(ui,delegate{});
            Expect(!panel.Shared.IsEnabled && !ui.QuickAvailable && ui.WheelDevices().Length==0,"tray before scan");
            ui.Render(v);
            panel.Refresh();
            RenderPanel(panel.Body,folder,"tray-ru");
            Expect(panel.Shared.IsEnabled && panel.Shared.Value == 64 && ui.WheelDevices().Length==2,"two tray displays");
            Expect(Controls<Slider>(panel.Rows).Count()==2,"each linked display gets a slider");
            ui.WheelOnDisplay("DISPLAY2",-2);
            ui.WheelOnDisplay("DISPLAY2",1);
            Expect(c.Source=="manual" && c.LastSource=="auto" && c.Manual==64 &&
                c.Individual.Count==1 && c.Individual[right.Id]==59,"rapid steps without delayed hardware feedback");
            panel.Refresh();
            Controls<Slider>(panel.Rows).First().Value=17;
            Expect(c.Individual[left.Id]==17 && c.Individual[right.Id]==59,"independent sliders");
            right.DeviceName=left.DeviceName;
            ui.WheelOnDisplay("DISPLAY1",1);
            Expect(c.Individual[left.Id]==17 && ui.WheelDevices().Length==0,"ignore ambiguous device");
            right.DeviceName="DISPLAY2";
            v.Cap=25;
            ui.WheelOnDisplay("DISPLAY1",4);
            Expect(c.Individual[left.Id]==25,"pointer adjustment respects cap");
            var profile = new Dictionary<string,object>();
            Prefs.Encode(c,(k,x)=>profile[k]=x);
            var loaded = Prefs.Decode(k=>profile[k]);
            Expect(loaded.ScreenWheel && !loaded.ShowIndicator && loaded.Individual.Count==0 && loaded.Source=="auto",
                "settings round trip but temporary adjustments are not calibration");
            panel.Shared.Value=19;
            Expect(c.Individual.Count==0 && c.Manual==19,"shared adjustment clears temporary levels");
            v.Cap=100;
            ui.WheelOnDisplay("DISPLAY2",1);
            ui.ReturnToSource();
            Expect(c.Source=="auto" && c.Individual.Count==0,"source restores sync");
            c.Range(right.Id,54,64);
            int beforeLimit=saved;
            ui.WheelOnDisplay("DISPLAY2",1);
            Expect(c.Source=="auto" && !c.Individual.Any() && saved==beforeLimit,
                "a wheel step at the display ceiling keeps the laptop in control");
            ui.WheelOnDisplay("DISPLAY2",-4);
            Expect(c.Individual[right.Id]==54,"pointer level follows the display floor");
            ui.WheelOnDisplay("DISPLAY2",4);
            Expect(c.Individual[right.Id]==64,"pointer level follows the display ceiling");
            ui.ReturnToSource();
            c.Range(right.Id,0,100);
            c.SetProgram("test.exe",64);
            v.Automatic=true;
            ui.WheelOnDisplay("DISPLAY2",-1);
            ui.WheelOnDisplay("DISPLAY2",-1);
            Expect(!c.FollowRules && c.Individual[right.Id]==54,
                "successive steps after leaving a rule use the temporary level before the next engine view");
            v.Automatic=false;
            c.RemoveProgram("test.exe");
            c.FollowRules=true;
            ui.ReturnToSource();
            c.Linked.Remove(right.Id);
            ui.WheelOnDisplay("DISPLAY2",1);
            Expect(c.Source=="auto" && !c.Individual.Any(),"ignore unlinked device");
            c.Linked.Add(right.Id);
            ui.QuickPreset(1);
            Expect(c.Manual==c.Presets[1],"tray preset");
            ui.QuickAdjust(2);
            Expect(c.Manual==c.Presets[1]+2*c.Step,"tray wheel step");
            for(int i=0;i<4;i++) {
                c.Enabled=i!=0;
                v.Dark=i==1;
                v.BlockKeys=i==2;
                v.Conflict=i==3;
                ui.Render(v);
                panel.Refresh();
                int prior=saved;
                ui.QuickAdjust(1);
                ui.QuickPreset(0);
                ui.WheelOnDisplay("DISPLAY1",1);
                Expect(!panel.Shared.IsEnabled && ui.WheelDevices().Length==0 && prior==saved,"guard tray "+i);
            }
            v.Conflict=false;
            ui.Render(v);
            var options=ui.TrayOptions();
            RenderPanel(options,folder,"tray-options");
            Expect(Controls<CheckBox>(options).Count()==4,"tray settings");
            var badge=ui.IndicatorBody();
            ui.Meter("Studio 27",42);
            RenderPanel(badge,folder,"indicator");
            var popup=ui.PreparePanel(delegate{});
            Expect(popup.ShowActivated && popup.Topmost && !popup.ShowInTaskbar && popup.AllowsTransparency,
                "compact popup keeps the taskbar clear");
            if (Environment.UserInteractive)
                Expect(new System.Windows.Interop.WindowInteropHelper(popup).EnsureHandle()!=IntPtr.Zero && !popup.IsVisible,
                    "real but invisible popup HWND with no user input");
            popup.Close();
            var reopened=ui.PreparePanel(delegate{});
            Expect(popup!=reopened,"reopen after a system close");
            ui.CloseFlyouts();
            foreach (int x in new[]{-1792,-977,-1}) foreach(int y in new[]{0,850}) {
                var point=Interface.Locate(new Rect(-1792,0,1792,860),new Size(360,418),new Point(x,y),false);
                Expect(point.X>=-1792 && point.X+360<=0 && point.Y>=0 && point.Y+418<=860,"negative desktop coordinates");
            }
            ui.Window.Close();
            foreach(string lang in L.Codes) {
                L.Select(lang);
                ui=new Interface(new Config(),true,b=>{},b=>true,delegate{});
                ui.Render(v);
                var quick=new Interface.QuickPanel(ui,delegate{});
                var body=quick.Body;
                body.Measure(new Size(360,620));
                body.Arrange(new Rect(body.DesiredSize));
                body.UpdateLayout();
                Expect(body.DesiredSize.Width<=360 && body.DesiredSize.Height<620 && quick.Shared.ActualWidth>245,
                    "compact panel fits "+lang);
                Expect(Controls<Button>(body).All(b=>b.Visibility!=Visibility.Visible || b.ActualWidth>0),
                    "tray actions visible "+lang);
                if(lang=="en" || lang=="ar" || lang=="de") RenderPanel(body,folder,"tray-"+lang);
                ui.Window.Close();
            }
            L.Select("ru");
            TrayOverflow();
        }

        static void TrayOverflow()
        {
            var v = new View { Level=40, Panels=Enumerable.Range(0,10).Select(i=>new Panel {
                Id=new string((char)('0'+i),64), Name="Studio "+i+" — extra wide display with a long name",
                DeviceName="DISPLAY"+i, Percent=40, BuiltIn=i==0, Connection=i==0 ? "eDP" : "HDMI"
            }).ToList() };
            var palette=Theme.Current;
            try {
                foreach (var choice in new[] { Theme.Palette.Light,Theme.Palette.Dark,Theme.Palette.Contrast }) {
                    Theme.Select(choice);
                    foreach (string lang in L.Codes) {
                        L.Select(lang);
                        var c=new Config { ScreenWheel=true, ShowIndicator=false };
                        var ui=new Interface(c,null,b=>{},b=>true,delegate{},service:true);
                        ui.Render(v);
                        var quick=new Interface.QuickPanel(ui,delegate{});
                        ui.WheelOnDisplay("DISPLAY7",1);
                        quick.Refresh();
                        var body=quick.Body;
                        body.Measure(new Size(360,350));
                        body.Arrange(new Rect(0,0,360,350));
                        body.UpdateLayout();
                        string context=lang+" "+choice;
                        Expect(c.Individual.Count==1 && c.Individual[v.Panels[7].Id]==45,"single target "+context);
                        Expect(Controls<Slider>(quick.Rows).Count()==10 && ((ScrollViewer)body.Child).ScrollableHeight>0,
                            "compact overflow "+context);
                        foreach (var b in Controls<Button>(body).Where(x=>x.Visibility==Visibility.Visible)) {
                            var text=b.Template.FindName("Bg",b) as Border;
                            Expect(text!=null && text.Child.DesiredSize.Width<=b.ActualWidth+1,"tray button fits "+context);
                        }
                        ui.Window.Close();
                    }
                }
            } finally { L.Select("ru"); Theme.Select(palette); }
        }
    }
}
