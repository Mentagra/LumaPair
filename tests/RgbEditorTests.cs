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
        // No native windows, registry I/O or real display access. The editor
        // receives only synthetic panels and in-memory monitor responses.
        static void RgbEditorTests()
        {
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
                    Expect(picker.Items.Count==2 && picker.Text.StartsWith("Main",StringComparison.Ordinal),
                        "default to the primary reference without including the target");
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
    }
}
