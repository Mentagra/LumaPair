using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;

namespace LumaPair
{
    internal static partial class ControllerTests
    {
        static int[] Commands(Fake f, string id)
        {
            return f.Modes.Where((n,i)=>f.PowerTargets[i]==id).ToArray();
        }

        static void DisplayPower(Action<bool,string> expect)
        {
            var remote=new Fake { MissingDesk=true };
            remote.C.SetPower(remote.Desk.Id,PowerEvent.Idle,5);
            remote.C.Linked.Add(remote.Spare.Id);
            remote.C.DimIdle=true;
            remote.C.DimMinutes=1;
            remote.C.DimCap=12;
            remote.At(0);
            remote.S.IdleSeconds=80;
            expect(!remote.At(1000).Dark && remote.Modes.Count==0 && remote.Spare.Percent==12,
                "a disconnected idle-only target does not block dimming here");
            remote.MissingDesk=false;
            remote.At(2000,true);
            expect(remote.At(3000).Dark && remote.Modes.SequenceEqual(new[]{5}),"idle power follows reconnection");
            var slow=new Fake();
            long completed=0;
            slow.Loop=new Controller(slow,new HashSet<string>(),()=>completed);
            slow.S.Lid=0;
            slow.At(0);
            slow.S.Lid=1;
            completed=5200;
            slow.At(100);
            expect(slow.At(6799).BlockKeys && slow.Scans==0 && !slow.At(6800).BlockKeys && slow.Scans==1,
                "wait 1600 ms after wake completion even when DDC took five seconds");
            // Every nonempty per-display mask, both inherited and explicit
            // power modes, and every order of starting/ending three triggers.
            foreach (bool service in new[] {false,true}) {
                for (int n=1; n<=7; ++n) {
                    foreach (int method in new[] {0,4,5}) {
                        var f = new Fake();
                        var session = new PolicySession();
                        f.C.Deep = n%2==1;
                        string desk = f.Desk.Id, spare = f.Spare.Id;
                        f.C.Blackout.Add(spare);
                        var mask = (PowerEvent)n;
                        f.C.SetPower(desk,mask,method);
                        f.C.SetPower(spare,PowerEvent.Idle,4);
                        var expected = new List<int>();
                        var other = new List<int>();
                        var random = new Random(811+n);
                        bool dark = false, idle = false;
                        for (int i=0; i<50; ++i) {
                            PowerEvent now = (PowerEvent)(i<8 ? i : i==49 ? 0 : random.Next(8));
                            f.S.Lid=(now & PowerEvent.Lid)!=0 ? 0 : 1;
                            f.S.Locked=(now & PowerEvent.Lock)!=0;
                            f.S.IdleSeconds=(now & PowerEvent.Idle)!=0 ? 60 : 0;
                            if (service) {
                                var request = PolicySession.Request(i==0 ? f.C : null,f.S);
                                f.S.Decision = Policy.Unpack(session.Decide(request,f.S.Lid,f.S.Supply).Pack());
                            }
                            bool next = (now & mask)!=0, nextIdle = (now & PowerEvent.Idle)!=0;
                            if (next!=dark) expected.Add(next ? (method==0 ? (f.C.Deep?5:4) : method) : 1);
                            if (nextIdle!=idle) other.Add(nextIdle ? 4 : 1);
                            var view = f.At(i*30);
                            dark=next; idle=nextIdle;
                            expect(view.Dark==(dark||idle) && view.Pending==(dark?1:0)+(idle?1:0) &&
                                view.PowerReason(desk)==(now&mask) && view.PowerReason(spare)==(now&PowerEvent.Idle) &&
                                !view.AwaitingWake(desk) && !view.AwaitingWake(spare) &&
                                f.Saved.Contains(desk)==dark && f.Saved.Contains(spare)==idle,
                                "independent blackout frame "+n+" "+method+" "+now+" service="+service);
                        }
                        expect(Commands(f,desk).SequenceEqual(expected) && Commands(f,spare).SequenceEqual(other) &&
                            f.Saved.Count==0 && !f.Unsafe,"one OFF and one wake per blackout, per display");
                    }
                }
            }

            var g = new Fake();
            string a = g.Desk.Id, b = g.Spare.Id;
            g.C.Blackout.Add(b);
            g.C.SetPower(a,PowerEvent.Lid,5);
            g.C.SetPower(b,PowerEvent.Lock,4);
            g.S.IdleSeconds=100;
            var empty = g.At(0);
            expect(!empty.Dark && !empty.BlockKeys && g.Modes.Count==0 && g.Levels.Count==1,
                "no enabled display for current event keeps brightness active");
            g.S.Lid=0;
            g.S.Locked=true;
            var first = g.At(100);
            g.S.Supply=0;
            g.S.Locked=false;
            var retained = g.At(200);
            expect(retained.Pending==1 && retained.PowerReason(a)==PowerEvent.Lid &&
                Commands(g,b).SequenceEqual(new[]{4,1}) && g.Holds.SequenceEqual(new[]{true,false}),
                "AC loss holds only the monitor blanked by the lid");
            expect(!retained.Same(first) && first.PowerReason(b)==PowerEvent.Lock,
                "published power state is an immutable snapshot");
            g.C.SetPower(a,PowerEvent.Idle,5);
            var changed = g.At(300);
            expect(changed.Pending==1 && changed.PowerReason(a)==PowerEvent.Idle && !changed.Same(retained) &&
                Commands(g,a).SequenceEqual(new[]{5}),"change reason without flicker or losing update");
            g.C.SetPower(a,PowerEvent.Lock,5);
            expect(g.At(400).Pending==0 && Commands(g,a).SequenceEqual(new[]{5,1}),
                "deselecting the last matching event restores a monitor");
            g.C.SetPower(a,PowerEvent.All,5);
            g.S.IdleSeconds=0;
            g.S.Locked=true;
            g.At(500);
            g.S.Locked=false;
            expect(g.At(600).Pending==0 && !g.Unsafe,
                "AC-only lid rule on battery cannot keep a lock-only blackout alive");

            var h = new Fake {PowerState=1};
            h.C.Deep=true;
            h.C.Blackout.Add(b);
            h.C.SetPower(a,PowerEvent.All,4);
            h.S.Lid=0;
            h.At(0);
            for (int i=1; i<9; ++i) { h.Loop.TopologyChanged(i*7000); h.At(i*7000+1500); }
            var warning = h.At(71000);
            expect(warning.StandbyWarning && warning.StandbyDisplay==a && h.Checks==2 &&
                Commands(h,a).SequenceEqual(new[]{4,4}) && Commands(h,b).SequenceEqual(new[]{5}),
                "standby override obeys retry bound while inherited full power-off remains silent");
            h.C.SetPower(a,PowerEvent.All,5);
            h.C.SetPower(b,PowerEvent.All,4);
            expect(!h.At(72000).StandbyWarning && Commands(h,a).SequenceEqual(new[]{4,4,5}) &&
                Commands(h,b).SequenceEqual(new[]{5}) && h.Checks==3,
                "escalate confirmed awake screen only, do not probe acknowledged full power-off");
            h.C.Enabled=false;
            expect(h.At(73000).Pending==0 && Commands(h,a).Last()==1 && Commands(h,b).Last()==1 && !h.Unsafe,
                "pause restores both independent power modes");

            var f1 = new Fake();
            f1.C.Blackout.Add(b);
            f1.C.SetPower(a,PowerEvent.Lock,4);
            f1.C.SetPower(b,PowerEvent.Lid,5);
            f1.S.Lid=0; f1.S.Locked=true;
            f1.At(0);
            f1.S.Locked=false;
            f1.PowerTimeout=true;
            var waiting = f1.At(100);
            expect(waiting.AwaitingWake(a) && waiting.PowerReason(b)==PowerEvent.Lid &&
                !String.IsNullOrEmpty(waiting.Error) && waiting.Pending==2,
                "wake timeout does not clear another display's blackout");
            f1.PowerTimeout=false;
            f1.At(4099);
            expect(Commands(f1,a).SequenceEqual(new[]{4,1}),"failed wake respects retry delay");
            expect(f1.At(4100).Pending==1 && Commands(f1,a).SequenceEqual(new[]{4,1,1}) &&
                Commands(f1,b).SequenceEqual(new[]{5}) && !f1.Unsafe,"wake retry while other display remains off");
            f1.S.Locked=true;
            f1.At(4200);
            f1.Restart();
            f1.S.Lid=-1;
            f1.S.Locked=false;
            var restored=f1.At(0);
            expect(restored.Pending==1 && restored.PowerReason(b)==PowerEvent.Lid &&
                !f1.Saved.Contains(a),"restart before first lid signal retains only lid participants");
            f1.S.Lid=1;
            expect(f1.At(100).Pending==0 && !f1.Unsafe,"open after restart restores last monitor");

            var served = new Fake();
            served.C.Blackout.Add(b);
            served.C.SetPower(a,PowerEvent.Lock,4);
            served.C.SetPower(b,PowerEvent.Lid,5);
            served.S.Lid=-1;
            var sessionState = new PolicySession();
            served.S.Decision=sessionState.Decide(PolicySession.Request(served.C,served.S),0,1);
            expect(served.At(0).PowerReason(b)==PowerEvent.Lid &&
                served.Modes.SequenceEqual(new[]{5}) && served.Saved.SetEquals(new[]{b}),
                "service lid sample is applied before desktop sensor initializes");
            served.S.Decision=null;
            served.S.Lid=0;
            served.S.Locked=true;
            expect(served.At(100).Pending==2 && served.Modes.SequenceEqual(new[]{5,4}),
                "service disconnect does not interrupt an ongoing blackout");
            served.S.Locked=false;
            served.S.Decision=new PolicySession().Decide(PolicySession.Request(served.C,served.S),0,1);
            expect(served.At(200).Pending==1 && served.Saved.SetEquals(new[]{b}) &&
                Commands(served,a).SequenceEqual(new[]{4,1}),"service reconnect preserves independent recovery");
            served.S.Lid=1;
            served.S.Decision=sessionState.Decide(PolicySession.Request(served.C,served.S),1,1);
            expect(served.At(300).Pending==0 && Commands(served,b).SequenceEqual(new[]{5,1}) &&
                !served.Unsafe,"service releases last display");
            var failing = new Fake { PowerTimeout=true };
            failing.C.SetPower(a,PowerEvent.Lock,5);
            failing.S.Locked=true;
            expect(failing.At(0).Pending==1,"uncertain full power-off keeps restore record");
            failing.S.Locked=false;
            failing.S.Lid=0;
            failing.S.Conflict=true;
            expect(failing.At(100).AwaitingWake(a) && failing.Modes.Count==1,"conflict delays failed OFF recovery");
            failing.S.Conflict=false;
            failing.PowerTimeout=false;
            expect(failing.At(200).Pending==0 && failing.Modes.SequenceEqual(new[]{5,1}) && !failing.Unsafe,
                "failed OFF recovers even while unrelated lid trigger is active");
        }
    }

    internal static partial class Tests
    {
        static void PowerSettings(string folder, View sample)
        {
            string a=sample.Panels[1].Id, b=new string('f',64);
            var c = new Config { Deep=true };
            c.Blackout.Add(a);
            c.SetPower(a,PowerEvent.Lid|PowerEvent.Idle,4);
            c.SetPower(b,PowerEvent.Lock,5);
            var copy = c.Copy();
            c.SetPower(a,PowerEvent.All,0);
            Expect(c.PowerRules().Length==1 && c.PowerEvents(a)==PowerEvent.All && c.EffectiveMode(a)==5 &&
                copy.PowerEvents(a)==(PowerEvent.Lid|PowerEvent.Idle) && copy.EffectiveMode(a)==4,"power profile copy");
            var fields = new Dictionary<string,object>();
            Prefs.Encode(copy,(k,v)=>fields[k]=v);
            var decoded = Prefs.Decode(k=>fields[k]);
            Expect(decoded.PowerEvents(a)==(PowerEvent.Lid|PowerEvent.Idle) && decoded.PowerMode(a)==4 &&
                decoded.PowerEvents(b)==PowerEvent.Lock && decoded.PowerMode(b)==5 &&
                decoded.Blackout.SetEquals(new[]{a}),"profile preserves inactive overrides and selected displays");
            fields["PowerRules"]=new string[] { null,"",a+"=1:3",a+"=1/5",a+"=0:4",a+"=8:5",a+"=1:4 ",
                "invalid=1:4",new string('Z',64)+"=1:5",a+"=a:b" };
            Expect(Prefs.Decode(k=>fields[k]).PowerRules().Length==0,"malformed masks and actions ignored");
            foreach (int mode in new[]{1,2,3,6,9,-1}) c.SetPower(a,PowerEvent.Lid,mode);
            Expect(c.PowerMode(a)==0,"no arbitrary DDC commands through preferences");
            // A 1.3 sender uses the same wire format without the two new arrays.
            var legacy = new Config { Deep=true };
            legacy.Blackout.Add(a);
            var bytes = PolicySession.Request(legacy,new State { Local=true,Lid=0,Supply=1 });
            foreach (string name in new[]{"PowerRules","Calibration"}) {
                var field = System.Text.Encoding.UTF8.GetBytes(name);
                int startField = Enumerable.Range(1,bytes.Length-field.Length)
                    .First(i=>bytes[i-1]==field.Length && bytes.Skip(i).Take(field.Length).SequenceEqual(field)) - 1;
                int endField = startField + 1 + field.Length + 1 + sizeof(int);
                bytes = bytes.Take(startField).Concat(bytes.Skip(endField)).ToArray();
            }
            var migration = new PolicySession();
            Expect(migration.Decide(bytes,0,1).Blank && migration.Profile.EffectiveMode(a)==5 &&
                migration.Profile.PowerEvents(a)==PowerEvent.All,"older tray profile on upgraded service");
            var service = new PolicySession();
            var s = new State { Local=true,Locked=true,Lid=1,Supply=1 };
            var p = service.Decide(PolicySession.Request(copy,s),1,1);
            Expect(!p.Blank && service.Profile.PowerMode(a)==4 && service.Profile.PowerMode(b)==5,
                "service filters global events and receives per-display actions");
            copy.Lock=true;
            Expect(!service.Decide(PolicySession.Request(copy,s),1,1).Blank,"disabled monitor cannot activate service blank");
            copy.Blackout.Add(b);
            Expect(service.Decide(PolicySession.Request(copy,s),1,1).Blank,"live power profile on existing service connection");
            s.Locked=false;
            s.Lid=-1;
            s.Decision = Policy.Unpack(service.Decide(PolicySession.Request(null,s),0,1).Pack());
            Expect(Rules.ActivePower(copy,s)==PowerEvent.Lid,"agent uses service lid reading");
            s.Decision=null; s.Lid=0;
            Expect(Rules.ActivePower(copy,s)==PowerEvent.Lid,"service fallback uses local triggers");

            var original=Theme.Current;
            try {
                foreach (var palette in new[]{Theme.Palette.Light,Theme.Palette.Dark,Theme.Palette.Contrast}) {
                    Theme.Select(palette);
                    foreach (string tag in L.Codes) {
                        L.Select(tag);
                        var config=new Config {Lock=true,Deep=false};
                        var saved=0;
                        var ui=new Interface(config,true,scan=>saved++,v=>true,delegate{});
                        ui.Render(sample);
                        int start=saved, closed=0;
                        var gear=Controls<Button>(ui.Get<StackPanel>("MonitorRows")).Where(x=>
                            AutomationProperties.GetName(x).StartsWith(L.Text("Power-off rules")+" · ")).ToArray();
                        Expect(gear.Length==1 && gear[0].IsEnabled,"power editor limited to external "+tag);
                        var form=ui.PowerEditor(sample.Panels[1],delegate {closed++;});
                        form.Language=ui.Window.Language;
                        form.FlowDirection=ui.Window.FlowDirection;
                        TextElement.SetFontFamily(form,ui.Window.FontFamily);
                        form.Measure(new Size(460,Double.PositiveInfinity));
                        int height=(int)Math.Ceiling(form.DesiredSize.Height);
                        form.Arrange(new Rect(0,0,460,height));
                        form.UpdateLayout();
                        Expect(height>250 && height<720,"power editor layout "+tag+" "+palette);
                        var boxes=Controls<CheckBox>(form).ToArray();
                        var method=Controls<ComboBox>(form).Single();
                        var buttons=Controls<Button>(form).ToArray();
                        var save=buttons.Single(x=>x.IsDefault);
                        var reset=buttons.Single(x=>Object.Equals(x.Content,L.Text("Reset to defaults")));
                        Expect(boxes.Length==4 && boxes.All(x=>x.IsChecked==true) && method.SelectedIndex==0 &&
                            method.Items.Count==3 && save.IsEnabled && save.ActualHeight>0,"default power draft "+tag);
                        Action<int,bool> toggle=(i,on)=> {
                            boxes[i].IsChecked=on;
                            boxes[i].RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                        };
                        toggle(1,false); toggle(2,false); toggle(3,false);
                        Expect(!save.IsEnabled,"empty active event mask blocked "+tag);
                        reset.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                        Expect(boxes.All(x=>x.IsChecked==true) && save.IsEnabled,"reset masks "+tag);
                        toggle(3,false); method.SelectedIndex=2;
                        Expect(saved==start && config.PowerMode(a)==0 && config.PowerEvents(a)==PowerEvent.All,
                            "editing never changes live power rules "+tag);
                        form.UpdateLayout();
                        if (tag=="ru" || tag=="en" || tag=="ar")
                            Image(form,folder,tag+"-power-"+palette.ToString().ToLowerInvariant(),460,height);
                        save.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                        Expect(closed==1 && saved==start+1 && config.PowerMode(a)==5 &&
                            config.PowerEvents(a)==(PowerEvent.Lid|PowerEvent.Lock) && config.Blackout.Contains(a),
                            "commit power rules atomically "+tag);
                        var again = ui.PowerEditor(sample.Panels[1],delegate {closed++;});
                        boxes=Controls<CheckBox>(again).ToArray();
                        toggle(0,false);
                        Expect(boxes.Skip(1).All(x=>!x.IsEnabled) && !Controls<ComboBox>(again).Single().IsEnabled,
                            "per-display master switch "+tag);
                        Controls<Button>(again).Single(x=>x.IsDefault).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                        Expect(!config.Blackout.Contains(a) && config.PowerMode(a)==5 &&
                            config.PowerEvents(a)==(PowerEvent.Lid|PowerEvent.Lock),"remember disabled display settings "+tag);
                        // The per-screen setting can override global full power-off.
                        config.Deep=true;
                        config.Blackout.Add(a);
                        config.SetPower(a,PowerEvent.All,4);
                        var alert = new View { Panels=sample.Panels, Level=sample.Level, Status=sample.Status,
                            StandbyWarning=true, StandbyDisplay=a };
                        ui.Render(alert);
                        var status=ui.Get<TextBlock>("Status");
                        var link=status.Inlines.OfType<Hyperlink>().Single();
                        Expect(Object.Equals(link.Tag,a) && link.Inlines.OfType<Run>().Single().Text==L.Text("Power-off rules"),
                            "standby warning links to the affected monitor "+tag);
                        config.SetPower(a,PowerEvent.All,0);
                        ui.Render(alert);
                        Expect(!status.Inlines.OfType<Hyperlink>().Any(),"inherited full power-off clears warning "+tag);
                        ui.Window.Close();
                    }
                }
            } finally { L.Select("ru"); Theme.Select(original); }
        }
    }
}
