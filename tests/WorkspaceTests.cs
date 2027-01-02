using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;

namespace LumaPair
{
    internal static partial class ControllerTests
    {
        // Reuse the controller fixture, which replaces every hardware operation.
        internal static void WorkspaceTransitions(Action<bool,string> expect)
        {
            var f=new Fake();
            f.C.FadeMs=0;
            var desk=Workspace.Create("Work","manual",43,true,
                new[]{f.Desk.Id,f.Laptop.Id,f.Spare.Id},new[]{f.Spare.Id});
            f.C.StoreWorkspace(null,desk);
            var initial=f.At(0);
            expect(f.Levels.Count==0 && f.C.SwitchWorkspace(initial.Panels),
                "wait for matching desk before issuing a brightness command");
            f.At(100);
            expect(f.Levels.SequenceEqual(new[]{43}) && f.Spare.Percent==43 && f.Desk.Percent==25 && !f.Unsafe,
                "workspace brightness only reaches its own receivers");
            f.MissingDesk=true;
            f.Spare.Percent=10;
            var changed=f.At(500,true);
            expect(f.Levels.Count==1 && f.C.SwitchWorkspace(changed.Panels) && f.C.Source=="auto",
                "never apply a partial saved desk");
            f.At(800);
            expect(f.Levels.Count==1 && f.Spare.Percent==10 && !f.Unsafe,"base sync membership restored");

            f=new Fake();
            f.Laptop.Name="Laptop";
            f.Desk.Name="Monitor";
            f.Spare.Name="Spare";
            f.C.StoreWorkspace(null,desk);
            initial=f.At(0);
            var ui=new Interface(f.C,true,delegate{},b=>true,delegate{});
            try {
                ui.Render(initial);
                expect(f.C.ChooseWorkspace(null,initial.Panels),"opt out of automatic desk");
                f.ScanTimeout=true;
                var failed=f.At(500,true);
                expect(failed.Panels.Count==0 && !String.IsNullOrEmpty(failed.Error),"inventory timed out");
                ui.Render(failed);
                f.ScanTimeout=false;
                ui.Render(f.At(1500,true));
                expect(f.C.ActiveWorkspace==null,"failed inventory does not cancel manual override");
                f.EmptyScan=true;
                ui.Render(f.At(1600,true));
                f.EmptyScan=false;
                ui.Render(f.At(1800,true));
                expect(f.C.ActiveWorkspace==null,"empty scan during wake keeps manual override");
                f.MissingDesk=true;
                ui.Render(f.At(2000,true));
                f.MissingDesk=false;
                ui.Render(f.At(2500,true));
                expect(f.C.ActiveWorkspace==desk.Name,"real change of screens expires the override");
            } finally { ui.Window.Close(); }

            var reports=new List<View>();
            var publisher=new ViewPublisher(reports.Add);
            publisher.Update(f.C,initial,false);
            publisher.Update(f.C,initial,false);
            expect(reports.Count==1,"coalesce equal successful views");
            publisher.Failure();
            expect(reports.Count==2 && reports[1].BlockKeys && reports[1].Panels.Count==0,
                "worker failure disables keys on the error view");
            publisher.Update(f.C,initial,false);
            publisher.Update(f.C,initial,false);
            expect(reports.Count==3 && reports[2]==initial,"same inventory is visible again after worker recovery");
            publisher.Update(f.C,initial,true);
            publisher.Update(new Config(),initial,false);
            expect(reports.Count==5,"rescan and configuration changes still force reports");
        }
    }

    internal static class WorkspaceTests
    {
        internal static void Run(Action<bool,string> expect)
        {
            string a=new string('A',64), b=new string('B',64), d=new string('C',64);
            string[] ids={a,b};
            var screens=new List<Panel> {
                new Panel {Id=a,BuiltIn=true,Name="LCD",Connection="eDP",Percent=45},
                new Panel {Id=b,Name="TV",Connection="HDMI",Percent=25}
            };
            var single=new[]{screens[0]};
            var c=new Config { Source=Config.Adaptive,Manual=77,LastSource=d };
            c.Linked.UnionWith(new[]{a,d});
            var work=Workspace.Create("Desk | Дом 🌙","manual",28,true,ids,new[]{b});
            var video=Workspace.Create("Video",b,45,false,ids,new[]{a});
            var travel=Workspace.Create("Travel","auto",40,true,new[]{a},new[]{a});
            var pair=Workspace.Create("Pair","group",67,false,ids,ids);
            expect(c.StoreWorkspace(null,work) && c.StoreWorkspace(null,video) &&
                c.StoreWorkspace(null,travel) && c.StoreWorkspace(null,pair),"store workspaces and independent groups");
            expect(!c.StoreWorkspace(null,work) &&
                !c.StoreWorkspace(null,Workspace.Create("Other","auto",1,true,ids,ids)) &&
                !c.StoreWorkspace(null,Workspace.Create("pAIR","group",1,false,ids,ids)),
                "no ambiguous automatic match or duplicate names");
            expect(!work.Matches(single) && !work.Matches(new[]{screens[0],screens[0]}) &&
                !work.Matches(new[]{screens[0],screens[1],new Panel{Id=d}}) &&
                work.Matches(new[]{screens[1],screens[0]}),"exact device set in either order");
            expect(c.WorkspaceChanged(screens) && c.SwitchWorkspace(screens) && c.ActiveWorkspace==work.Name &&
                c.Source=="manual" && c.Manual==28 && c.Linked.SetEquals(new[]{b}),"activate exact desk");
            c.Manual=22; c.Linked.Clear(); c.Step=8;
            expect(!c.SwitchWorkspace(screens) && c.Manual==22 && c.Linked.Count==0,
                "repeated render preserves manual changes");
            var values=new Dictionary<string,object>();
            Prefs.Encode(c,(k,v)=>values.Add(k,v));
            var loaded=Prefs.Decode(k=>values[k]);
            expect(loaded.ActiveWorkspace==null && loaded.Manual==77 && loaded.Source==Config.Adaptive &&
                loaded.Linked.SetEquals(new[]{a,d}) && loaded.Step==8 &&
                loaded.WriteWorkspaces().SequenceEqual(c.WriteWorkspaces()),"persist base values and saved snapshots");
            var json=ProfileFile.Encode(c);
            var imported=ProfileFile.Decode(json,new Config());
            expect(imported.WriteWorkspaces().SequenceEqual(c.WriteWorkspaces()) && imported.Manual==77,
                "portable profile round trip");
            string old=Encoding.UTF8.GetString(ProfileFile.Encode(new Config())).Replace("  \"Workspaces\": [],\n","");
            expect(!old.Contains("\"Workspaces\"") && ProfileFile.Decode(Encoding.UTF8.GetBytes(old),c)
                .WriteWorkspaces().Length==0,"older profiles have no desks");
            var clone=c.Copy();
            clone.RemoveWorkspace(work);
            expect(clone.Source==Config.Adaptive && clone.ActiveWorkspace==null && c.ActiveWorkspace==work.Name &&
                c.WriteWorkspaces().Length==4,"copy and delete active workspace independently");
            expect(c.ChooseWorkspace(video,screens) && !c.SwitchWorkspace(screens) && c.Source==b &&
                !c.ChooseWorkspace(video,single) && c.Source==b,"explicit source with complete inventory only");
            var edited=Workspace.Create("Video 2","manual",55,false,ids,new[]{a});
            expect(c.StoreWorkspace(video,edited) && c.SwitchWorkspace(screens) && c.ActiveWorkspace=="Video 2" &&
                c.Manual==55 && c.Source=="manual","editing a manual desk keeps the selection");
            expect(c.ChooseWorkspace(null,screens) && !c.SwitchWorkspace(screens) && c.ActiveWorkspace==null &&
                c.Source==Config.Adaptive && c.LastSource==d && c.Linked.SetEquals(new[]{a,d}) && c.Manual==77,
                "explicit restore suppresses automatic choice until reconnect");
            expect(c.SwitchWorkspace(single) && c.ActiveWorkspace=="Travel" &&
                c.SwitchWorkspace(screens) && c.ActiveWorkspace==work.Name &&
                c.SwitchWorkspace(new[]{new Panel{Id=d}}) && c.ActiveWorkspace==null && c.Manual==77 && c.Step==8,
                "switch directly between two desks without replacing the base snapshot");
            var wire=work.Encode();
            loaded.ReadWorkspaces(new[]{null,"",wire.Replace("|28|","|101|"),wire.Replace(a,b),
                wire.Replace("manual",d),wire+"\n",wire.Replace("+","!"),new string('x',2049)});
            expect(loaded.WriteWorkspaces().Length==0,"reject unsafe records and invalid IDs");
            loaded.ReadWorkspaces(null);
            expect(!loaded.WorkspaceChanged(screens),"old registry with no workspaces");
            loaded.Linked.UnionWith(ids);
            loaded.Source="manual";
            loaded.BeforeIndividual="auto";
            loaded.Individual[a]=loaded.Individual[b]=35;
            var night=Workspace.Create("Night","group",12,false,ids,ids);
            loaded.StoreWorkspace(null,pair);
            loaded.StoreWorkspace(null,night);
            loaded.SelectGroup(pair);
            var secondary=new HashSet<string>{b};
            loaded.RememberGroup(a,secondary,35);
            expect(loaded.SavedWorkspaces(true).Select(g=>g.Level).SequenceEqual(new[]{35,12}),
                "groups sharing screens retain independent levels");
            loaded.Individual.Clear();
            loaded.SwitchWorkspace(screens);
            loaded.Individual[a]=loaded.Individual[b]=64;
            loaded.RememberGroup(a,secondary,64);
            expect(loaded.ActiveGroup==null && loaded.SavedWorkspaces(true).First().Level==35,
                "temporary map selection cannot change an old saved group");
            ControllerTests.WorkspaceTransitions(expect);
            Editor(expect,screens);
        }

        static void Editor(Action<bool,string> expect,List<Panel> screens)
        {
            var palette=Theme.Current;
            var language=L.Current;
            try {
                foreach (string tag in L.Codes) {
                    L.Select(tag);
                    Theme.Select(tag=="ar" ? Theme.Palette.Contrast :
                        tag=="ru" || tag=="de" ? Theme.Palette.Dark : Theme.Palette.Light);
                    var c=new Config();
                    int saved=0, closed=0;
                    var ui=new Interface(c,true,b=>++saved,b=>true,delegate{});
                    var view=new View { Panels=screens,Level=45 };
                    ui.Render(view);
                    int start=saved;
                    var groups=new Interface.WorkspaceEditor(ui,true,()=>++closed);
                    var desk=new Interface.WorkspaceEditor(ui,false,()=>++closed);
                    foreach (var editor in new[]{groups,desk}) {
                        editor.Body.FlowDirection=ui.Window.FlowDirection;
                        editor.Body.Language=ui.Window.Language;
                        editor.Body.Measure(new Size(440,510));
                        editor.Body.Arrange(new Rect(0,0,440,510));
                        editor.Body.UpdateLayout();
                        expect(!editor.Save.IsEnabled && editor.Body.ActualWidth==440 &&
                            editor.Apply.ActualHeight>0,"editor layout and required name "+tag);
                    }
                    groups.Name.Text="Pair";
                    groups.Level.Value=32;
                    expect(saved==start && groups.Apply.IsEnabled && c.Source=="auto","group draft is passive "+tag);
                    groups.Apply.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    expect(closed==1 && c.ActiveGroup=="Pair" && c.Individual.Count==2 &&
                        c.Individual.Values.All(n=>n==32) && c.BeforeIndividual=="auto","apply named group "+tag);
                    var menu=new ContextMenu();
                    var extra=new HashSet<string>();
                    ui.AddSavedGroups(menu,screens[0].Id,extra,delegate{});
                    var item=menu.Items.OfType<MenuItem>().Single();
                    item.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                    ui.SetGroupLevel(screens[0].Id,extra,51);
                    expect(extra.SetEquals(new[]{screens[1].Id}) && c.SavedWorkspaces(true).Single().Level==51,
                        "map adjusts only selected saved group "+tag);
                    ui.ReturnToSource();
                    expect(c.Source=="auto" && c.ActiveGroup==null && c.Individual.Count==0,
                        "restore source leaves saved group available "+tag);
                    desk.Name.Text="Desk";
                    desk.Source.SelectedIndex=0;
                    desk.Level.Value=39;
                    desk.Apply.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    expect(closed==2 && c.ActiveWorkspace=="Desk" && c.Source=="manual" && c.Manual==39,
                        "save and apply workspace "+tag);
                    var editorAfter=new Interface.WorkspaceEditor(ui,true,delegate{});
                    editorAfter.Picker.SelectedIndex=1;
                    var partial=new View { Panels=new List<Panel>{screens[0]},Level=45 };
                    ui.Render(partial);
                    editorAfter.Apply.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    expect(c.ActiveWorkspace==null && c.Source=="auto" && c.Individual.Count==0 &&
                        !editorAfter.Apply.IsEnabled && c.SavedWorkspaces(true).Single().Level==51,
                        "hotplug rejects stale draft and restores original source "+tag);
                    ui.Window.Close();
                }
            } finally { L.Select(language); Theme.Select(palette); }
        }
    }
}
