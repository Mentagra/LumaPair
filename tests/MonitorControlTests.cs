using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace LumaPair
{
    // In-memory MCCS responses only. The tests never open a monitor or show a modal window.
    internal static class MonitorControlTests
    {
        const string Caps="(prot(monitor)type(lcd)model(Sample)vcp(10 12 60(01 0F 11) 62 D6(01 04 05))mccs_ver(2.2))";
        const byte Contrast=MonitorFeatures.Contrast, Volume=MonitorFeatures.Volume, Input=MonitorFeatures.Input;

        sealed class Fake
        {
            internal string Features=Caps;
            internal uint ContrastValue=40, VolumeValue=21, Source=17, Power=1, Limit=80;
            internal int Writes, Reads, Queries, DropAfter;
            internal bool Accept=true, Echo=true, Present=true, LoseSignal, ChangedLimit;
            internal byte Fail;

            bool Read(byte feature,out uint current,out uint max)
            {
                ++Reads;
                current=feature==Contrast?ContrastValue:feature==Volume?VolumeValue:feature==Input?Source:Power;
                max=feature==Contrast?Limit:feature==Volume?100u:0;
                if (ChangedLimit && Writes>0) ++max;
                if (DropAfter==Reads) Present=false;
                return feature!=Fail;
            }

            bool Write(byte feature,uint level)
            {
                if (!Present || ++Writes>1) throw new Exception("Duplicate or stale SET");
                if (LoseSignal) Present=false;
                if (!Accept || !Echo) return Accept;
                switch(feature) {
                    case Contrast: ContrastValue=level; break;
                    case Volume: VolumeValue=level; break;
                    case Input: Source=level; break;
                    default: throw new Exception("Unexpected VCP code");
                }
                return true;
            }

            internal MonitorReply Send(MonitorCommand command)
            {
                return command.Execute(()=>{ ++Queries; return Features; },Read,Write,()=>Present,delay=>{});
            }
        }

        internal static void Run(Action<bool,string> expect)
        {
            var caps=MonitorFeatures.Parse(Caps);
            expect(caps.HasContrast && caps.HasVolume && caps.Ports==5,"advertised DP 1 and HDMI 1");
            expect(MonitorFeatures.Parse("(VCP (12 60(10 12)62))").Ports==10,"case, spacing and adjacent codes");
            foreach (string text in new[] {null,"", "(model(vcp(60(11 12))))","(vcp(12 D6(10 11 12)))",
                "(vcp(60))","(vcp(60(11 12))","(vcp(60(11 12))vcp(60(0F)))","(vcp(60(11 XX)))",
                "(vcp(60(11 12) 60(0F 10)))","(vcp(60(11 12)))junk","(vcp(60(010 11)))",
                "(vcp(60(01 02 03 04 FF)))",new string(' ',8193)+Caps })
                expect(MonitorFeatures.Parse(text).Ports==0,"reject malformed or unsupported source list");
            var device=new Fake();
            var report=MonitorReply.Decode(device.Send(MonitorCommand.Refresh).Encode());
            expect(report.Contrast==40 && report.ContrastMax==80 && report.Volume==21 && report.VolumeMax==100 &&
                report.Input==17 && report.Ports==5 && report.CanSwitch && !report.Confirmed && device.Writes==0,
                "capabilities and actual values, no trial writes");
            var partial=new Fake { Fail=Volume, Features="(vcp(12 62 60(11)))" }.Send(MonitorCommand.Refresh);
            expect(partial.Contrast==40 && partial.Volume<0 && !partial.CanSwitch,"per-feature detection and no alternative input");
            var unsupported=new Fake { Features=null };
            var empty=unsupported.Send(MonitorCommand.Refresh);
            expect(empty.Contrast<0 && empty.Volume<0 && !empty.CanSwitch && unsupported.Reads==1,
                "no DDC controls without a capabilities reply");
            var asleep=new Fake { Power=4 };
            expect(asleep.Send(MonitorCommand.Refresh)==null && asleep.Reads==1 && asleep.Queries==0,
                "sleeping monitor never probed for controls");
            foreach (int level in new[] {0,255,300})
                expect(new Fake { VolumeValue=(uint)level }.Send(MonitorCommand.Refresh).Volume<0,"reserved or invalid volume");
            expect(MonitorCommand.Change(Volume,0,report,false)==null && MonitorCommand.Change(Volume,101,report,false)==null &&
                MonitorCommand.Change(Contrast,81,report,false)==null && MonitorCommand.Change(Contrast,40,report,false)==null &&
                MonitorCommand.Change(0xd6,5,report,false)==null, "reject invalid, redundant and non-editor controls");
            expect(MonitorCommand.Change(Input,15,report,false)==null && MonitorCommand.Change(Input,18,report,true)==null &&
                MonitorCommand.Change(Input,17,report,true)==null,"only explicit confirmed switches to another advertised input");
            var contrast=MonitorCommand.Change(Contrast,60,report,false);
            var volume=MonitorCommand.Change(Volume,50,report,false);
            var input=MonitorCommand.Change(Input,15,report,true);
            foreach (var command in new[] {MonitorCommand.Refresh,contrast,volume,input}) {
                var args=("--io monitor ID "+command.Arguments()).Split(' ');
                var wire=MonitorCommand.Parse(args);
                expect(wire!=null && wire.Arguments()==command.Arguments(),"bounded control worker protocol");
            }
            foreach (string invalid in new[] {"control 96 17 0 15","switch 96 17 0 20","control 214 1 5 4",
                "switch 18 15 0 17","control 98 12 100 0","control 18 10 80 81","control 18 -1 80 40",
                "control 18 40 80 40","control 274 10 80 50","switch 96 17 0 15 extra"})
                expect(MonitorCommand.Parse(("--io monitor ID "+invalid).Split(' '))==null,"reject unsafe worker command");
            foreach (var r in new[] { new MonitorReply {Volume=0,VolumeMax=254}, new MonitorReply {Contrast=110,ContrastMax=100},
                new MonitorReply {Input=17,Ports=1}, new MonitorReply {Ports=42} }) {
                bool rejected=false;
                try { MonitorReply.Decode(r.Encode()); } catch (InvalidDataException) { rejected=true; }
                expect(rejected,"invalid wire reply");
            }
            foreach (var cmd in new[] {contrast,volume,input}) {
                var f=new Fake();
                var ok=MonitorReply.Decode(f.Send(cmd).Encode());
                expect(ok.Confirmed && f.Writes==1 && ok.Contrast==(cmd==contrast?60:40) &&
                    ok.Volume==(cmd==volume?50:21) && ok.Input==(cmd==input?15:17),"one write and readback");
                foreach (var failed in new[] {new Fake { Accept=false },new Fake { Echo=false },new Fake { LoseSignal=true }})
                    expect(failed.Send(cmd)==null && failed.Writes==1,"no replay after refusal, stale reply or signal loss");
                foreach (var changed in new[] {new Fake { Present=false },new Fake { DropAfter=3 },new Fake { Power=4 },
                    new Fake { Features=null }, new Fake { Fail=cmd.Code }})
                    expect(changed.Send(cmd)==null && changed.Writes==0,"abort before SET on changed device state");
            }
            foreach (var f in new[] {new Fake { Source=15 },new Fake { Features="(vcp(60(10 11)))" }})
                expect(f.Send(input)==null && f.Writes==0,"source or offered inputs changed before confirmation");
            foreach (var f in new[] {new Fake { Limit=90 },new Fake { ContrastValue=30 }})
                expect(f.Send(contrast)==null && f.Writes==0,"front-panel changes invalidate a draft");
            var changedLimit=new Fake { ChangedLimit=true };
            expect(changedLimit.Send(contrast)==null && changedLimit.Writes==1,"changed scale cannot confirm a write");
            Editor(expect,report);
        }

        static IEnumerable<T> Children<T>(DependencyObject root) where T:FrameworkElement
        {
            foreach (object item in LogicalTreeHelper.GetChildren(root)) {
                var child=item as FrameworkElement;
                if (child==null) continue;
                if (child is T) yield return (T)child;
                foreach (var nested in Children<T>(child)) yield return nested;
            }
        }

        static void Editor(Action<bool,string> expect,MonitorReply report)
        {
            string id=new string('A',64);
            var screen=new Panel { Id=id, Name="External", Connection="HDMI", Percent=40, Error="" };
            var v=new View { Panels=new List<Panel>{screen}, Level=40 };
            expect(MonitorCommand.Enabled(v,id),"known external display");
            foreach (int n in Enumerable.Range(0,5)) {
                v.Pending=n==0?1:0; v.Dark=n==1; v.BlockKeys=n==2; v.Conflict=n==3; screen.BuiltIn=n==4;
                expect(!MonitorCommand.Enabled(v,id),"unavailable monitor editor "+n);
            }
            screen.BuiltIn=false;
            v.Panels.Add(screen.Copy());
            expect(!MonitorCommand.Enabled(v,id),"ambiguous external display");
            v.Panels.RemoveAt(1);
            var config=new Config { Enabled=true, Source="manual" };
            var ui=new Interface(config,true,scan=>{},startup=>true,delegate{});
            try {
                ui.Render(v);
                int commands=0, confirmations=0;
                Func<bool> cancelled=null;
                Action<MonitorReply> complete=null;
                MonitorCommand last=null;
                ui.RequestControl=(key,cmd,abort,reply)=>{
                    expect(key==id,"editor retains selected identity");
                    ++commands; last=cmd; cancelled=abort; complete=reply;
                };
                var editor=new Interface.MonitorEditor(ui,screen);
                editor.Load();
                expect(commands==1 && last==MonitorCommand.Refresh,"opening reads capabilities only");
                complete(report);
                var sliders=Children<Slider>(editor.Body).ToArray();
                var box=Children<ComboBox>(editor.Body).Single();
                var change=Children<Button>(editor.Body).Single(b=>(string)b.Content==L.Text("Switch input"));
                expect(sliders.Length==2 && sliders[0].Maximum==80 && sliders[1].Minimum==1 &&
                    box.Items.Count==2 && !change.IsEnabled,"editor shows only advertised controls and safe limits");
                sliders[0].Value=70;
                box.SelectedIndex=0;
                expect(commands==1 && change.IsEnabled,"draft controls never send live writes");
                editor.Confirm=warning=>{++confirmations;return false;};
                change.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                expect(commands==1 && confirmations==1,"cancel input change");
                editor.Confirm=warning=>{++confirmations;return true;};
                change.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                expect(commands==2 && confirmations==2 && last.Code==Input && last.Target==15 && !cancelled(),
                    "confirm one advertised input change");
                editor.Invalidate();
                expect(cancelled(),"close cancels pending monitor action");
                complete(new MonitorReply());
                expect(!change.IsEnabled,"late reply cannot reactivate an invalidated editor");
                config.Enabled=false;
                new Interface.MonitorEditor(ui,screen).Load();
                expect(commands==2,"paused application cannot submit monitor controls");
            } finally { ui.Window.Close(); }
        }
    }
}
