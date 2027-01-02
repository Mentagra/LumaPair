using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace LumaPair
{
    internal static partial class Tests
    {
        // No native windows, registry I/O or real display access. The editor
        // receives only synthetic panels and in-memory monitor responses.
        static void RgbEditorTests()
        {
            var series=new[]{140,141,142,149,143,139,135,148,143};
            var pairs=Interface.RgbEditor.SplitReadings(series,3);
            Expect(pairs.Length==2 && pairs[0].SequenceEqual(series.Take(6)) &&
                pairs[1].SequenceEqual(series.Take(3).Concat(series.Skip(6))),
                "each adjusted screen uses the same laptop reading in local screen order");
            Expect(Interface.RgbEditor.SplitReadings(series,2)==null &&
                Interface.RgbEditor.SplitReadings(pairs[0],3)==null &&
                Interface.RgbEditor.SplitReadings(null,2)==null,
                "a batch cannot omit screens or add a monitor");
            series[8]=255;
            Expect(Interface.RgbEditor.SplitReadings(series,3)==null && pairs[1][5]==143,
                "a bad third screen rejects the whole batch without changing an accepted reading");
            var full=Enumerable.Repeat(138,3*PhoneSession.MaxScreens).ToArray();
            Expect(Interface.RgbEditor.SplitReadings(full,PhoneSession.MaxScreens).Length==PhoneSession.MaxScreens-1,
                "full set of numbered screens fits the measurement protocol");
            // Only synthetic adapter addresses. Never enumerate local networks,
            // open a real listener, or create monitor windows in this fixture.
            var adapters=new ComboBox();
            var mask=IPAddress.Parse("255.255.255.0");
            var wifi=new PhoneSession.Adapter("wifi",IPAddress.Parse("192.168.42.12"),mask);
            var lan=new PhoneSession.Adapter("ethernet",IPAddress.Parse("10.40.0.18"),mask);
            Expect(Interface.RgbEditor.RefreshAddresses(adapters,new[]{wifi,lan})==wifi &&
                adapters.SelectedIndex==0 && adapters.Items.Count==2,"phone defaults to first LAN and offers both");
            adapters.SelectedIndex=1;
            var refreshed=new PhoneSession.Adapter("ethernet",IPAddress.Parse(lan.Address.ToString()),mask);
            Expect(Interface.RgbEditor.RefreshAddresses(adapters,new[]{refreshed,wifi})==refreshed &&
                adapters.SelectedIndex==0,"regenerating preserves an explicit adapter after reordering");
            Expect(Interface.RgbEditor.RefreshAddresses(adapters,new[]{wifi})==null &&
                adapters.SelectedIndex==0,"a missing adapter never starts another LAN silently");
            Expect(Interface.RgbEditor.RefreshAddresses(adapters,new[]{wifi})==wifi,
                "explicit retry uses the remaining adapter");
            var replacement=new PhoneSession.Adapter("ethernet",wifi.Address,mask);
            Expect(Interface.RgbEditor.RefreshAddresses(adapters,new[]{replacement})==null &&
                adapters.SelectedItem==replacement && replacement.ToString()==wifi.Address.ToString(),
                "reusing an address on another interface requires a new click and displays only IPv4");
            Expect(Interface.RgbEditor.RefreshAddresses(adapters,new[]{replacement})==replacement,
                "the explicit retry can select the replacement interface");
            Expect(Interface.RgbEditor.RefreshAddresses(adapters,new PhoneSession.Adapter[0])==null &&
                adapters.SelectedIndex==-1,"no QR on an empty adapter list");
            foreach (string stage in new[]{"base","review","preview","retryref","retrytarget"}) {
                Expect(Interface.RgbEditor.OfferPhoneCode(stage,true,false) &&
                    !Interface.RgbEditor.OfferPhoneCode(stage,true,true),
                    "offer the existing code only after the phone stops checking in during "+stage);
            }
            foreach (string stage in new[]{"wait","confirm","timeout","missed","reverted","saved","check"})
                Expect(!Interface.RgbEditor.OfferPhoneCode(stage,true,false),
                    "do not bring the QR back while confirming or after "+stage);
            Expect(Interface.RgbEditor.OfferPhoneCode("base",false,false) &&
                !Interface.RgbEditor.EndSessionNow(true,false,true) &&
                Interface.RgbEditor.EndSessionNow(true,false,false) &&
                Interface.RgbEditor.EndSessionNow(false,true,true),
                "allow an in-flight replacement, never keep an expired listener or a missing display");
            var laptop=new Panel { Id=new string('B',64),DeviceName="B",BuiltIn=true,Name="Laptop",
                Width=1500,Height=900,Connection="Internal",Percent=41 };
            var main=new Panel { Id=new string('A',64),DeviceName="A",Primary=true,Name="Main",
                Left=-1920,Width=1920,Height=1080,Connection="DP",Percent=41 };
            var target=new Panel { Id=new string('C',64),DeviceName="C",Name="Desk",
                Left=1500,Width=1920,Height=1080,Connection="HDMI",Percent=41 };
            var view=new View { Panels=new List<Panel>{laptop,main,target},Level=41 };
            var config=new Config { Enabled=true,Source="manual" };
            var ui=new Interface(config,true,scan=>{},startup=>true,delegate{});
            try {
                ui.Render(view);
                var rowButtons=Controls<Button>(ui.Get<StackPanel>("MonitorRows"))
                    .Where(x=>x.Content as string=="RGB").ToArray();
                Expect(rowButtons.Length==2 && rowButtons.All(x=>AutomationProperties.GetName(x).Contains(L.Text("RGB balance"))),
                    "external rows expose named RGB actions");
                var original=new RgbLevels(50,50,45,100,90,80,11);
                RgbOpeningTests(ui,view,target,original);
                RgbLayoutTests(ui,config,view,target,original);
                var actual=original;
                string journal=null;
                int writes=0, reads=0;
                ui.RequestControl=(id,command,cancel,done)=>{
                    Expect(id==target.Id && !cancel(),"only the target receives RGB requests");
                    if (command==MonitorCommand.ReadRgb) ++reads;
                    else {
                        Expect(command.ExpectedRgb.Same(actual) && journal!=null,"record the previous balance before changing it");
                        actual=command.TargetRgb;
                        ++writes;
                    }
                    done(new MonitorReply { Rgb=actual,Confirmed=command.TargetRgb!=null });
                };
                using (var editor=new Interface.RgbEditor(ui,target,k=>journal,(k,v)=>journal=v)) {
                    editor.Load();
                    var body=editor.Body;
                    var picker=Controls<ComboBox>(body).Single();
                    var camera=Controls<Button>(body).Single(b=>b.Content as string==L.Text("Phone camera")+" · QR");
                    Expect(camera.ToolTip!=null && !Controls<Image>(body).Any(i=>i.Source!=null),
                        "a manual refresh keeps phone pairing off and explains the local session");
                    Expect(picker.Items.Count==2 && picker.Text.StartsWith("Laptop",StringComparison.Ordinal),
                        "default to the laptop reference even when an external monitor is primary");
                    picker.SelectedIndex=1;
                    var sliders=Controls<Slider>(body).ToArray();
                    Expect(sliders.Length==3 && sliders[1].Maximum==90 && sliders[2].Value==45,
                        "show the correct native scales and gains");
                    Func<string,Button> button=key=>Controls<Button>(body).Single(b=>b.Content as string==L.Text(key));
                    Action<string> click=key=>{
                        var b=button(key);
                        Expect(b.IsEnabled && b.Visibility==Visibility.Visible,"available RGB action "+key);
                        b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    };
                    click("Warm");
                    click("Warm");
                    Expect(sliders[2].Value==38,"warm starts from the original blue gain every time");
                    click("Cool");
                    Expect(sliders[0].Value==44 && sliders[2].Value==45,"cool restarts from the original balance");
                    click("Reading");
                    Expect(sliders[2].Value==30,"reading has stronger blue reduction");
                    click("Neutral");
                    Expect(!button("Preview for 20 seconds").IsEnabled,"unchanged settings cannot be applied");
                    sliders[0].Value=49;
                    click("Warmer");
                    Expect(writes==0 && reads==1 && journal==null,"all choices are local drafts");
                    click("Preview for 20 seconds");
                    Expect(writes==1 && actual.Red==49 && actual.Blue==44 && !sliders[0].IsEnabled,
                        "lock the editor during preview");
                    click("Revert");
                    Expect(original.Same(actual) && writes==2,"revert preview");
                    click("Reading");
                    click("Preview for 20 seconds");
                    click("Keep changes");
                    Expect(reads==2 && writes==3 && actual.Blue==30,"keep only a freshly confirmed value");
                    click("Neutral");
                    Expect(sliders[2].Value==45,"neutral recalls the first recorded gains");
                    click("Saved balance");
                    Expect(sliders[2].Value==30 && writes==3,"recall by explicit draft action");
                    view.Panels.Remove(target);
                    editor.Load();
                    Expect(reads==2 && writes==3 && !button("Preview for 20 seconds").IsEnabled,
                        "no RGB access after removal");
                }
            } finally { ui.Window.Close(); }
        }

        static void RgbLayoutTests(Interface ui,Config uiConfig,View view,Panel target,RgbLevels original)
        {
            var connected=view.Panels;
            try {
                foreach (string change in new[]{"move","resize","removed","duplicate","mirrored","overlap","remapped",
                    "offline","sleep","paused"}) {
                    string journal=null;
                    int writes=0;
                    var actual=original;
                    ui.RequestControl=(id,cmd,cancel,done)=>{
                        Expect(id==target.Id && !cancel(),"layout updates stay on the selected output");
                        if (cmd!=MonitorCommand.ReadRgb) {
                            Expect(cmd.ExpectedRgb.Same(actual) && cmd.RestoringRgb==(writes==1),
                                "layout rollback is guarded by the actual trial gains");
                            ++writes;
                            actual=cmd.TargetRgb;
                        }
                        done(new MonitorReply { Rgb=actual,Confirmed=cmd.TargetRgb!=null });
                    };
                    view.Panels=connected.Select(p=>p.Copy()).ToList();
                    var live=view.Panels.Single(p=>p.Id==target.Id);
                    using (var editor=new Interface.RgbEditor(ui,target,k=>journal,(k,v)=>journal=v)) {
                        editor.Open(delegate{});
                        foreach (var label in new[]{"Warm","Preview for 20 seconds"})
                            Controls<Button>(editor.Body).Single(b=>b.Content as string==L.Text(label))
                                .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                        Expect(writes==1 && !original.Same(actual),"layout fixture starts in a real preview");
                        if (change=="resize") live.Width+=100;
                        else live.Left+=100;
                        if (change=="removed") view.Panels.Remove(live);
                        if (change=="duplicate") view.Panels.Add(live.Copy());
                        if (change=="mirrored") view.Panels[1].DeviceName=live.DeviceName;
                        if (change=="overlap") view.Panels[1].Left=live.Left;
                        if (change=="remapped") live.DeviceName="other";
                        if (change=="offline") live.Error="offline";
                        if (change=="sleep") view.BlockKeys=true;
                        if (change=="paused") uiConfig.Enabled=false;
                        editor.OnView();
                        editor.OnView();
                        bool restored=change=="move" || change=="resize";
                        var history=RgbHistory.Decode(journal,original);
                        Expect(writes==(restored ? 2 : 1) && original.Same(actual)==restored &&
                            (history.Previous==null)==restored && history.Saved==null,
                            "restore DDC only on a verified layout change: "+change);
                        if (restored) {
                            editor.Load();
                            Expect(Controls<Slider>(editor.Body).All(s=>s.IsEnabled) && writes==2,
                                "a manual refresh accepts the new layout without another SET");
                        }
                    }
                    view.BlockKeys=false;
                    uiConfig.Enabled=true;
                }
            } finally { view.Panels=connected; view.BlockKeys=false; uiConfig.Enabled=true; }
        }

        static void RgbOpeningTests(Interface ui,View view,Panel target,RgbLevels original)
        {
            // Stop at the handoff to the camera tool. No dialog, adapters,
            // listener, physical displays or user profile are needed here.
            int launches=0,reads=0;
            Action launch=()=>++launches;
            Action<MonitorReply> finish=null;
            Func<bool> cancelled=null;
            ui.RequestControl=(id,command,cancel,done)=>{
                Expect(id==target.Id && command==MonitorCommand.ReadRgb && !cancel(),
                    "opening RGB can only read the selected output");
                ++reads;
                finish=done;
                cancelled=cancel;
            };
            var ok=new MonitorReply { Rgb=original };
            string record=null;
            Func<Interface.RgbEditor> create=()=>new Interface.RgbEditor(ui,target,k=>record,
                (k,v)=>{ throw new InvalidOperationException("Opening RGB must not save a new balance"); });
            using (var editor=create()) {
                editor.Open(launch);
                editor.Open(launch);
                Expect(reads==1 && launches==0,"one read before pairing even if the dialog renders again");
                finish(ok);
                finish(ok);
                Expect(reads==1 && launches==1,"a valid pair opens the camera once without a second read");
                editor.Load();
                finish(ok);
                editor.Open(launch);
                Expect(reads==2 && launches==1,"refresh and later renders cannot reopen an ended pairing");
            }
            using (var editor=create()) {
                editor.Open(launch);
                finish(null);
                editor.Load();
                finish(ok);
                editor.Open(launch);
                Expect(launches==1 && Controls<Slider>(editor.Body).All(x=>x.IsEnabled),
                    "a failed first read followed by Refresh stays in the manual editor");
            }
            using (var editor=create()) {
                editor.Open(launch);
                var reference=view.Panels.First(p=>p.BuiltIn);
                int old=reference.Left;
                reference.Left+=1;
                editor.OnView();
                reference.Left=old;
                finish(ok);
                Expect(launches==1,"a changed reference invalidates a delayed initial read");
            }
            using (var editor=create()) {
                editor.Open(launch);
            }
            Expect(cancelled(),"disposing the editor cancels its initial read");
            finish(ok);
            Expect(launches==1,"late replies cannot pair after the dialog closes");
            var connected=view.Panels;
            try {
                var mirror=connected.First(p=>p.BuiltIn).Copy();
                mirror.Left=target.Left;
                view.Panels=new List<Panel> { target,mirror };
                using (var editor=create()) {
                    editor.Open(launch);
                    finish(ok);
                    Expect(launches==1 && Controls<ComboBox>(editor.Body).Single().Items.Count==0,
                        "mirrored screens leave the channels available without opening a camera");
                }
            } finally { view.Panels=connected; }
            record=new RgbHistory(original,null,RgbBalance.Preset(original,RgbLook.Warm)).Encode();
            using (var editor=create()) {
                editor.Open(launch);
                finish(ok);
                Expect(launches==1 && Controls<Button>(editor.Body).Any(b=>b.Visibility==Visibility.Visible &&
                    b.Content as string==L.Text("Previous RGB")),"offer interrupted preview recovery before pairing");
            }
        }
    }
}
