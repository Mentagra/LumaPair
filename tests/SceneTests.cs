using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;

namespace LumaPair
{
    internal static class SceneTests
    {
        sealed class Desktop : Devices
        {
            internal readonly Panel Laptop = new Panel { Id=new string('a',64), BuiltIn=true, Name="Notebook", Percent=50 };
            internal readonly Panel Left = new Panel { Id=new string('b',64), Name="Left", Percent=32 };
            internal readonly Panel Right = new Panel { Id=new string('c',64), Name="Right", Percent=45 };
            internal readonly List<int> Values = new List<int>();
            internal readonly List<int> PowerModes = new List<int>();
            internal readonly State State=new State { Local=true, Supply=1, Lid=1, Display=1, Hour=10,
                UtcTicks=new DateTime(2026,12,28,10,0,0,DateTimeKind.Local).ToUniversalTime().Ticks };
            internal readonly Config C=new Config { Source="manual", Manual=75 };
            readonly Controller loop;
            internal Desktop()
            {
                C.Linked.UnionWith(new[]{Left.Id,Right.Id});
                C.Blackout.Add(Left.Id);
                loop=new Controller(this,new HashSet<string>());
            }
            internal View At(long now) { return loop.Step(C,State,now,false,false,()=>false); }
            internal override List<Panel> Scan() { return new List<Panel>{Laptop.Copy(),Left.Copy(),Right.Copy()}; }
            internal override int Read(string id) { return Laptop.Percent; }
            internal override int ReadExternal(string id) { return id==Left.Id ? Left.Percent : Right.Percent; }
            internal override int CheckPower(string id) { return 4; }
            internal override Panel Set(string id,int n)
            {
                if (id!=Left.Id && id!=Right.Id) throw new InvalidOperationException();
                Panel p = id==Left.Id ? Left : Right;
                p.Percent=n;
                Values.Add(n);
                return p.Copy();
            }
            internal override string Power(string id,int mode)
            {
                if (id!=Left.Id && id!=Right.Id) return Transport.Failure;
                PowerModes.Add(mode);
                return "";
            }
            internal override void Save(HashSet<string> ids) { }
            internal override bool Hold(bool value) { return true; }
        }

        internal static void Run(Action<bool,string> expect)
        {
            var f=new Desktop();
            var c=f.C;
            expect(c.SetProgram(" Viewer.EXE ",80) && c.ProgramLevel("viewer")==80,"executable matching ignores case and extension");
            foreach(string bad in new[]{null,"",".exe","x.",@"C:\app.exe","../viewer","a/b","*.exe","line\nbreak"})
                expect(!c.SetProgram(bad,50),"reject paths and invalid identifiers");
            expect(!c.SetProgram("app",101) && !c.SetProgram("app",-1),"program bounds");
            expect(c.Range(f.Left.Id,30,55) && !c.Range(f.Left.Id,90,20) && !c.Range("x",20,50),"validate range");
            expect(c.SetWeekly(new[]{new WeeklyInterval(127,540,660,10,10)}),"daily scene");
            c.Individual[f.Right.Id]=37;
            var timed=f.At(0);
            expect(timed.Automatic && !timed.ProgramRule && f.Left.Percent==30 && f.Right.Percent==10,"weekly override and floor");
            f.State.Foreground="VIEWER.EXE";
            var program=f.At(1000);
            expect(program.Automatic && program.ProgramRule && f.Left.Percent==55 && f.Right.Percent==80,"app priority and ceiling");
            c.Battery=true; c.BatteryCap=15; f.State.Supply=0; f.At(2000);
            expect(f.Left.Percent==15 && f.Right.Percent==15,"battery cap beats app and minimum");
            f.State.Supply=1;
            f.State.Foreground="unmatched.exe";
            f.At(3000);
            expect(f.Left.Percent==30 && f.Right.Percent==10,"app exits into schedule");
            f.State.UtcTicks+=TimeSpan.TicksPerHour;
            expect(!f.At(4000).Automatic && f.Left.Percent==55 && f.Right.Percent==37 && c.Manual==75,
                "end of interval restores individual and shared targets");
            f.State.Foreground="viewer.exe";
            c.FollowRules=false;
            expect(!f.At(5000).Automatic && !c.WatchPrograms,"manual override suppresses rules");
            c.FollowRules=true;
            c.Source="auto";
            f.At(6000);
            f.State.Foreground=null; f.Laptop.Percent=42;
            f.At(23000);
            expect(f.Left.Percent==42 && f.Right.Percent==42,"live source restored on focus change");
            Profiles(expect,c,f);
            Presentation(expect);
            Fades(expect);
            Editors(expect);
        }

        static void Profiles(Action<bool,string> expect,Config c,Desktop f)
        {
            c.FadeMs=2000;
            var copy=c.Copy();
            copy.RemoveProgram("viewer"); copy.Range(f.Left.Id,0,100);
            expect(c.ProgramLevel("viewer")==80 && c.Floor(f.Left.Id)==30 && copy.Ceiling(f.Left.Id)==100,
                "snapshot does not mutate profiles");
            var round=ProfileFile.Decode(ProfileFile.Encode(c),new Config());
            expect(round.FadeMs==2000 && round.Ceiling(f.Left.Id)==55 && round.ProgramLevel("viewer")==80 &&
                round.WriteWeekly().SequenceEqual(c.WriteWeekly()),"extended profile round trip");
            var wire=PolicySession.Request(c,f.State);
            expect(!Encoding.UTF8.GetString(wire).Contains("viewer.exe"),"keep app identities out of service pipe");
            using(var input=typeof(SceneTests).Assembly.GetManifestResourceStream("legacy-profile"))
            using(var stream=new MemoryStream()) {
                input.CopyTo(stream);
                var previous=ProfileFile.Decode(stream.ToArray(),new Config());
                expect(previous.Manual==43 && previous.Deep && previous.Lock && previous.Language=="ru" &&
                    previous.Alias(new string('d',64))=="Desk" && !previous.HasBrightnessRules && previous.FadeMs==0,
                    "read actual 1.4.1 serializer fixture with no automation enabled");
            }
            var broken=new Config();
            broken.ReadAutomation(new[]{"-1=app.exe","123=bad.exe","1=../bad.exe"},new[]{f.Right.Id+"=82:13"});
            expect(!broken.WatchPrograms && broken.Ceiling(f.Right.Id)==100,"corrupt automation entries ignored");
            for(int i=0;i<40;i++) expect(broken.SetProgram("program"+i,10),"rule slots");
            expect(!broken.SetProgram("extra",10) && broken.SetProgram("program0",56),"bounded rules allow edits");
        }

        static void Presentation(Action<bool,string> expect)
        {
            foreach(bool service in new[]{false,true}) {
                var f=new Desktop();
                f.C.Idle=f.C.DimIdle=f.C.Lock=true;
                f.C.PresentationEnd=f.State.UtcTicks+TimeSpan.TicksPerMinute;
                var session=new PolicySession();
                Action sample=delegate {
                    f.State.IdleSeconds=3600;
                    if (f.C.Presenting(f.State.UtcTicks)) f.State.IdleSeconds=0;
                    if(service) f.State.Decision=session.Decide(PolicySession.Request(f.C,f.State),f.State.Lid,1);
                };
                sample();
                var v=f.At(0);
                expect(v.Presenting && !v.Dark && v.Cap==100,"presentation suppresses only idle actions");
                f.State.Lid=0; sample();
                expect(f.At(100).Dark && f.PowerModes.SequenceEqual(new[]{4}),"presentation respects lid");
                f.State.Locked=true; f.State.Lid=1; sample();
                expect(f.At(120).Dark && f.PowerModes.Count==1,"lock retains blackout");
                f.State.Locked=false; sample();
                f.At(150);
                expect(f.PowerModes.SequenceEqual(new[]{4,1}),"unlock wakes once");
                f.State.UtcTicks=f.C.PresentationEnd; sample();
                v=f.At(60000);
                expect(!v.Presenting && v.Dark && v.Cap==f.C.DimCap,"idle rules resume at deadline");
            }
        }

        static void Fades(Action<bool,string> expect)
        {
            var f=new Desktop();
            f.C.FadeMs=1000;
            f.At(0);
            expect(f.Values.Count==0,"fade starts at existing level");
            f.At(500);
            expect(f.Left.Percent>32 && f.Left.Percent<75 && f.Right.Percent>45 && f.Right.Percent<75,
                "two screens advance from independent levels");
            f.At(1400);
            expect(f.Left.Percent==75 && f.Right.Percent==75,"slow device reaches endpoint");
            f.C.Manual=0; f.At(1500); f.At(1800);
            int before=f.Left.Percent;
            f.C.Manual=99; f.At(1850); f.At(2200);
            expect(f.Left.Percent>before && f.Left.Percent<99,"retarget an in-flight transition");
            f.C.TimerEnd=f.State.UtcTicks+TimeSpan.TicksPerHour; f.C.TimerCap=10; f.At(2250);
            expect(f.Left.Percent==10 && f.Right.Percent==10,"timer cap applies immediately");
            f.C.TimerEnd=0; f.At(2300);
            int writes=f.Values.Count;
            f.State.Lid=0; f.At(2550); f.At(4000);
            expect(f.Values.Count==writes && f.PowerModes.SequenceEqual(new[]{4}),"no intermediate brightness writes in blackout");
            var fade=new Transitions();
            foreach(int goal in new[]{0,20,85,100}) {
                int value=50;
                for(int t=0;t<=2000;t+=100) {
                    int next=fade.Next(f.Left.Id,value,goal,2000,t);
                    expect(Math.Abs(next-goal)<=Math.Abs(value-goal),"monotone transition");
                    value=next;
                }
                expect(value==goal && !fade.Pending,"no pending timer after fade");
            }
        }

        static void Editors(Action<bool,string> expect)
        {
            var f=new Desktop();
            var ui=new Interface(f.C,false,scan=>{},b=>true,delegate{});
            try {
                ui.Render(f.At(0));
                foreach(var editor in new[]{ui.RangeEditor(f.Left,delegate{}),ui.ProgramEditor(ui.Window,delegate{})}) {
                    editor.Measure(new Size(420,310)); editor.Arrange(new Rect(0,0,420,310)); editor.UpdateLayout();
                    expect(editor.ExtentWidth<=editor.ViewportWidth+1,"editor fits compact width");
                }
                ui.TogglePresentation(60);
                expect(f.C.Presenting(DateTime.UtcNow.Ticks),"start a time-limited exception");
                ui.TogglePresentation(0);
                expect(!f.C.Presenting(DateTime.UtcNow.Ticks),"cancel presentation");
                f.C.SetProgram("viewer",30);
                f.State.Foreground="viewer.exe";
                ui.Render(f.At(1000));
                ui.SetIndividual(f.Left.Id,42);
                expect(!f.C.FollowRules && f.C.Individual[f.Right.Id]==30 &&
                    f.C.Individual[f.Left.Id]==42,"freeze peers on an individual manual override");
            } finally { ui.Window.Close(); }
            var other=new Desktop();
            string oldId=new string('e',64);
            var screenIds=new[]{other.Laptop.Id,other.Left.Id,other.Right.Id};
            other.C.StoreWorkspace(null,Workspace.Create("Dock","manual",62,true,screenIds,new[]{other.Left.Id}));
            var next=new Controller(other,new HashSet<string>{oldId});
            var waiting=next.Step(other.C,other.State,0,false,false,()=>false);
            var dock=new Interface(other.C,false,scan=>{},b=>true,delegate{});
            try {
                dock.Render(waiting);
                expect(waiting.Pending==1 && waiting.AwaitingWake(oldId),"failed wake remains pending");
                expect(!waiting.RestoringAttached && other.C.ActiveWorkspace=="Dock" && other.Values.Count==0,
                    "an absent monitor must not prevent switching desks");
                next.Step(other.C,other.State,200,false,false,()=>false);
                expect(other.Left.Percent==62 && other.Right.Percent==45,"active desk ignores a detached pending display");
            } finally { dock.Window.Close(); }
        }
    }
}
