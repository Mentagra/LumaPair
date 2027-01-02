using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;

namespace LumaPair
{
    internal static partial class Tests
    {
        static void CalibrationDisplayChanges(Config profile,View sample)
        {
            // Two displays above and left of the origin, with the editor on a
            // third monitor or moving across the boundary between the samples.
            var left=new Rect(-2560,-720,2560,1400);
            var right=new Rect(0,-1080,1920,1040);
            foreach (double a in new[]{1,1.25,1.5,2.0})
            foreach (double b in new[]{1,1.25,1.5,2.0})
            foreach (Rect editor in new[]{new Rect(200,90,530,590),new Rect(-170,-660,530,560),
                new Rect(-1530,-500,530,800),new Rect(330,-770,540,620)}) {
                var cards=BrightnessCards.Layout(left,right,editor,a,b);
                Expect(cards!=null && left.Contains(cards[0]) && right.Contains(cards[1]) &&
                    cards.All(card=>!card.IntersectsWith(editor) && card.Width==card.Height && card.Width>=100) &&
                    Math.Abs(cards[0].Width/a-cards[1].Width/b)<1,
                    "equal logical card size after an editor move across a mixed-DPI desktop");
            }
            Expect(!BrightnessCards.LayoutChanged(false,0x2e0,144) &&
                BrightnessCards.LayoutChanged(true,0x2e0,144) && BrightnessCards.LayoutChanged(true,0x7e,32) &&
                BrightnessCards.LayoutChanged(true,0x1a,0x2f) && !BrightnessCards.LayoutChanged(true,0x1a,0) &&
                !BrightnessCards.LayoutChanged(true,3,0),"invalidate a placed card on DPI, display or work area changes only");

            foreach (string scenario in new[]{"reorder","replace","renumber","clone source","clone target","duplicate ID"}) {
                var c=profile.Copy();
                var source=sample.Panels[0].Copy();
                var target=sample.Panels[1].Copy();
                var third=new Panel { Id=new string('C',64),DeviceName=@"\\.\DISPLAY3",Percent=40,
                    Left=1920,Top=-120,Width=1080,Height=1920,Name="Third" };
                source.DeviceName=@"\\.\DISPLAY1";
                source.Width=1920; source.Height=1080;
                target.DeviceName=@"\\.\DISPLAY2";
                target.Left=-2560; target.Top=-480; target.Width=2560; target.Height=1440;
                var view=new View { Level=source.Percent,SourceId=source.Id,Status=sample.Status,
                    Panels=new List<Panel>{source,target,third} };
                var ui=new Interface(c,true,_=>{},_=>true,delegate {});
                try {
                    ui.Render(view);
                    int saves=0;
                    BrightnessPreview running=null;
                    ui.TestCurve=trial=>{running=trial;return (object)trial ?? new object();};
                    ui.StoreCalibration=(value,publish)=>{ saves++; publish(); };
                    var dialog=new Interface.BrightnessDialog(ui,source,target);
                    dialog.Prepare(null);
                    Controls<Slider>(dialog.Body).Single().Value=82;
                    dialog.BeginTrial();
                    target.Percent=82;
                    view.AppliedPreview=running;
                    dialog.Tick();
                    dialog.Commit();
                    Expect(running!=null && running.VerifyOf==view.AppliedPreview,"pending calibration read "+scenario);
                    view.AppliedPreview=running;
                    view.Panels.Reverse();
                    switch (scenario) {
                        case "replace": target.Id=new string('D',64); break;
                        case "renumber": target.DeviceName=@"\\.\DISPLAY4"; break;
                        case "clone source": third.DeviceName=source.DeviceName.ToLowerInvariant(); break;
                        case "clone target": third.DeviceName=target.DeviceName; third.Percent=-1; break;
                        case "duplicate ID": third.Id=target.Id.ToLowerInvariant(); break;
                    }
                    dialog.Tick();
                    Expect(scenario=="reorder" ? saves==1 && c.Measured(target.Id,source.Id)[67]==82 :
                        saves==0 && running==null && c.ConfirmedLevels(sample.Panels[1].Id)==null,
                        "save only on the same two unique outputs after a fresh read "+scenario);
                    dialog.Close();
                } finally { ui.Window.Close(); }
            }
        }

        static void TestBrightnessVerificationTime(Config profile,View sample)
        {
            foreach (string scenario in new[]{"pair","inventory","timeout","trial end","mismatch"}) {
                var c=profile.Copy();
                var source=sample.Panels[0].Copy();
                var target=sample.Panels[1].Copy();
                if (scenario=="inventory") { source.BuiltIn=false; c.Source=Config.Adaptive; }
                var view=new View { Level=source.Percent,SourceId=source.Id,Status=sample.Status,
                    Panels=new List<Panel>{source,target} };
                var ui=new Interface(c,true,_=>{},_=>true,delegate {});
                try {
                    ui.Render(view);
                    int stores=0;
                    long now=0;
                    BrightnessPreview request=null;
                    ui.TestCurve=trial=>{request=trial;return (object)trial ?? new object();};
                    ui.StoreCalibration=(value,publish)=>{ stores++; publish(); };
                    var dialog=new Interface.BrightnessDialog(ui,source,target,()=>now);
                    dialog.Prepare(null);
                    Controls<Slider>(dialog.Body).Single().Value=82;
                    dialog.BeginTrial();
                    view.AppliedPreview=request;
                    target.Percent=82;
                    dialog.Tick();
                    long deadline=request.Until;
                    now=deadline-(scenario=="trial end" ? 7L : 80L)*Stopwatch.Frequency;
                    dialog.Commit();
                    var check=request;
                    Expect(check.VerifyOf==view.AppliedPreview && check.Until==deadline,
                        "save retains the preview deadline: "+scenario);
                    // Both reads take 3.05 s. The last preview ticket still
                    // cannot authorize a save while the worker is returning.
                    now+=6100L*Stopwatch.Frequency/1000;
                    dialog.Tick();
                    Expect(request==check && stores==0,"wait for both fresh readings: "+scenario);
                    view.AppliedPreview=check;
                    if (scenario=="inventory") now+=9L*Stopwatch.Frequency; // 15.1 s including the UI poll
                    if (scenario=="trial end") now=deadline;
                    if (scenario=="timeout") now+=7L*Stopwatch.Frequency;
                    if (scenario=="mismatch") target.Percent=81;
                    dialog.Tick();
                    if (scenario=="mismatch") {
                        Expect(stores==0 && request==check,"a timely reply still has to match the draft");
                        dialog.Close();
                    }
                    bool success=scenario=="pair" || scenario=="inventory";
                    Expect(success ? stores==1 && c.Measured(target.Id,source.Id)[67]==82 :
                        stores==0 && request==null && c.ConfirmedLevels(target.Id)==null && c.Offset(target.Id)==22,
                        "bound verification by the read budget and original trial: "+scenario);
                    dialog.Close();
                } finally { ui.Window.Close(); }
            }
        }

        static void CalibrationRestart(Config profile,View sample)
        {
            const string journal="CalibrationPendingV1";
            string source=sample.Panels[0].Id,target=sample.Panels[1].Id;
            var data=new Dictionary<string,object>();
            Action<string,object> put=(k,v)=>{ if (v==null) data.Remove(k); else data[k]=v; };
            Prefs.Encode(profile,put);
            Func<string,object> get=k=>data.ContainsKey(k) ? data[k] : null;
            var session=new Prefs.Session();
            var next=session.Load(get);
            var points=Enumerable.Repeat(-1,101).ToArray();
            points[67]=82;
            Expect(next.SharedTarget(target,67,source)==75 && next.Offset(target)==22 &&
                next.SetMeasured(target,source,new[]{0,25,50,75,100},points),"prepare a curve and offset replacement");
            int failed=0;
            bool denied=false;
            try {
                session.Save(next,get,(key,value)=>{
                    if (key=="Offsets") throw new IOException();
                    data[key]=value;
                },(key,value,kind)=>{
                    if (key=="Calibration") { failed++; throw new IOException(); }
                    data[key]=value;
                });
            } catch (AggregateException) { denied=true; }
            Expect(denied && failed==2,"persisting the measured point and both undo attempts failed");
            var interrupted=new Dictionary<string,object>(data);
            var restart=new Prefs.Session();
            var loaded=restart.Load(get);
            Expect(loaded.SharedTarget(target,67,source)==75 && loaded.Offset(target)==22 &&
                loaded.ConfirmedLevels(target)==null && Prefs.Decode(get).Calibrated(target,67)==82,
                "restart must not combine the new curve with the previous offset");
            failed=0;
            try {
                restart.Save(loaded,get,put,(k,v,t)=>{ failed++; throw new IOException(); });
            } catch (AggregateException) { }
            Expect(failed==2 && new Prefs.Session().Load(get).ConfirmedLevels(target)==null &&
                Prefs.Decode(get).Calibrated(target,67)==82,"a second failure leaves read-only recovery available");
            loaded.Language="ja";
            restart.Save(loaded,get,put);
            Expect(Prefs.Decode(get).SharedTarget(target,67,source)==75 && (string)get("Language")=="ja" &&
                get(journal)==null,"next save repairs the incomplete value before applying edits");

            data=new Dictionary<string,object>(interrupted);
            loaded=restart.Load(get);
            data["Offsets"]=new[]{target+"=7"};
            int writes=0;
            bool conflict=false;
            try { restart.Save(loaded,get,(k,v)=>writes++); }
            catch (Prefs.WriteConflictException) { conflict=true; }
            var foreign=new Prefs.Session().Load(get);
            Expect(conflict && writes==0 && foreign.Offset(target)==7 && foreign.Calibrated(target,67)==82,
                "never revert a different pair after recovery or on a fresh load");
            data=new Dictionary<string,object>(interrupted);
            data["Calibration"]=new[]{target+"=0,30,60,78,100"};
            Expect(new Prefs.Session().Load(get).Calibrated(target,50)==60,
                "the old offset alone does not identify a partially written curve");
            foreach (object invalid in new object[]{new string[1030],new[]{new string('X',291)},42,
                ((string[])interrupted[journal]).Concat(new[]{"extra"}).ToArray(),
                ((string[])interrupted[journal]).Select((x,i)=>i==2 ? new string('A',44) : x).ToArray()}) {
                data=new Dictionary<string,object>(interrupted);
                data[journal]=invalid;
                Expect(new Prefs.Session().Load(get).Calibrated(target,67)==82,
                    "ignore damaged, oversized and mistyped recovery data");
            }

            data.Clear();
            Prefs.Encode(profile,put);
            restart.Load(get);
            denied=false;
            try {
                restart.Save(next,get,put,(k,v,t)=>{
                    if (k=="Offsets") throw new IOException();
                    put(k,v);
                },()=>{ throw new IOException(); });
            } catch (AggregateException) { denied=true; }
            loaded=new Prefs.Session().Load(get);
            Expect(denied && Prefs.Decode(get).Offset(target)==0 && loaded.Offset(target)==22 &&
                loaded.SharedTarget(target,67,source)==75,"the opposite half remains recoverable after publish fails");

            // A crash at each boundary of the first write, including a legacy
            // profile that already had an adjustment but no Calibration field.
            foreach (bool empty in new[]{true,false}) {
                data.Clear();
                if (!empty) data["Offsets"]=new[]{target+"=22"};
                var fresh=new Prefs.Session();
                var candidate=fresh.Load(get);
                Expect(candidate.SetCalibration(target,new[]{0,30,60,78,100}),"prepare a first curve");
                candidate.SetOffset(target,7);
                int boundaries=0;
                fresh.Save(candidate,get,(k,v)=>{
                    put(k,v);
                    if (k!=journal && k!="Calibration" && k!="Offsets") return;
                    var state=new Prefs.Session().Load(get);
                    bool committed=k=="Offsets";
                    Expect(state.Calibrated(target,50)==(committed ? 60 : 50) &&
                        state.Offset(target)==(committed ? 7 : empty ? 0 : 22),
                        "restart at the first calibration save boundary "+k);
                    boundaries++;
                },(k,v,t)=>{ if (k==journal) throw new IOException(); put(k,v); });
                var complete=new Prefs.Session().Load(get);
                Expect(boundaries==3 && get(journal)!=null && complete.Calibrated(target,50)==60 &&
                    complete.Offset(target)==7,"a completed pair wins when journal deletion is denied");
                candidate.SetOffset(target,empty ? 0 : 22);
                fresh.Save(candidate,get,put,(k,v,t)=>{ if (k==journal) throw new IOException(); put(k,v); });
                Expect(((string[])get(journal)).Length==0 && new Prefs.Session().Load(get).Calibrated(target,50)==60,
                    "retire the previous journal before changing a single field back");
                fresh.Save(candidate,get,put);
                Expect(get(journal)==null,"retry harmless cleanup on the next save");
            }

            foreach (bool accepted in new[]{false,true}) {
                data.Clear();
                Prefs.Encode(profile,put);
                restart.Load(get);
                denied=false;
                try {
                    restart.Save(next,get,(k,v)=>{
                        if (accepted) put(k,v);
                        if (k==journal) throw new IOException();
                    });
                } catch (IOException) { denied=true; }
                Expect(denied && new Prefs.Session().Load(get).SharedTarget(target,67,source)==75,
                    "a failed journal write must leave the previous pair untouched");
                restart.Save(next,get,put);
                Expect(get(journal)==null && Prefs.Decode(get).SharedTarget(target,67,source)==82,
                    "retry a failed journal write including a lost reply");
            }
            data.Clear();
            Prefs.Encode(profile,put);
            data["Calibration"]=Enumerable.Repeat(target+"=0,30,60,78,100",513).ToArray();
            restart.Load(get);
            bool copied=false;
            restart.Save(next,get,(k,v)=>{ if (k==journal) copied=true; put(k,v); });
            Expect(!copied && Prefs.Decode(get).SharedTarget(target,67,source)==82,
                "a malformed over-limit profile can be normalized but never copied into the journal");
        }

        static void TestCalibrationStore(Config profile,View sample)
        {
            CalibrationRestart(profile,sample);
            var c=profile.Copy();
            var source=sample.Panels[0].Copy();
            var target=sample.Panels[1].Copy();
            var view=new View { Level=source.Percent,SourceId=source.Id,Status=sample.Status,
                Panels=new List<Panel>{source,target} };
            int published=0;
            var ui=new Interface(c,true,_=>published++,_=>true,delegate {});
            ui.Render(view);
            var data=new Dictionary<string,object>();
            Prefs.Encode(c,(key,value)=>data.Add(key,value));
            Func<string,object> get=key=>data.ContainsKey(key) ? data[key] : null;
            BrightnessPreview request=null;
            object ticket=null;
            ui.TestCurve=trial=>{request=trial;return (object)trial ?? (ticket=new object());};
            var dialog=new Interface.BrightnessDialog(ui,source,target);
            dialog.Prepare(null);
            Controls<Slider>(dialog.Body).Single().Value=82;
            int before=published;
            Action attempt=delegate {
                dialog.BeginTrial();
                target.Percent=82;
                view.AppliedPreview=request;
                dialog.Tick();
                dialog.Commit();
                Expect(request!=null && request.VerifyOf==view.AppliedPreview,"fresh verification on save retry");
                view.AppliedPreview=request;
                dialog.Tick();
                view.AppliedPreview=null;
            };
            int rollbacks=0,failedUndos=0;
            bool partial=false,denyRollback=false;
            var pendingUndo=new List<Prefs.Change>();
            ui.StoreCalibration=(value,publish)=>{
                Prefs.SaveChanges(value,get,(key,item)=>{
                    if (partial && key=="Calibration") {
                        rollbacks++;
                        if (denyRollback) { failedUndos++; throw new IOException(); }
                    }
                    if (key=="Offsets" && value!=c) {
                        partial=Prefs.Decode(get).Calibrated(target.Id,67)==82 && c.Offset(target.Id)==22;
                        throw new IOException();
                    }
                    data[key]=item;
                },publish:publish,pending:pendingUndo);
            };
            foreach (bool deny in new[]{false,true}) {
                denyRollback=deny;
                partial=false;
                attempt();
                Expect(partial && request==null && published==before && c.Offset(target.Id)==22 &&
                    c.ConfirmedLevels(target.Id)==null && rollbacks==(deny ? 3 : 1) && failedUndos==(deny ? 2 : 0),
                    "partial write and rollback errors never publish a measured point");
                view.Level=52;
                target.Percent=c.SharedTarget(target.Id,view.Level,source.Id);
                view.ConfirmReturn(c,target.Id,new object());
                Expect(!ui.BrightnessReturned(),"a stale rollback ticket cannot unblock exit");
                view.ConfirmReturn(c,target.Id,ticket);
                Expect(target.Percent!=75 && ui.BrightnessReturned(),
                    "a confirmed rollback follows the latest laptop input");
                view.Level=source.Percent;
                Expect(!ui.BrightnessReturned(),"an old receiver level alone cannot unblock exit");
                target.Percent=75;
                view.ConfirmReturn(c,target.Id,ticket);
                dialog.Tick();
                string failure=deny ? L.Text("Could not save settings to your Windows profile.") :
                    L.Text("The new settings could not be saved.");
                Expect(view.BrightnessReturn==ticket && Controls<TextBlock>(dialog.Body).Any(t=>t.Text==failure) &&
                    (Prefs.Decode(get).ConfirmedLevels(target.Id)!=null)==deny,
                    "receiver acknowledgement cannot hide a failed profile write or rollback");
            }
            Action<Config,Action> write=(value,publish)=>Prefs.SaveChanges(value,get,(key,item)=>data[key]=item,
                publish:publish,pending:pendingUndo);
            ui.StoreCalibration=(value,publish)=>write(value,()=>{request.Until=0;publish();});
            attempt();
            Expect(request==null && published==before && c.Offset(target.Id)==22 &&
                Prefs.Decode(get).SharedTarget(target.Id,67)==75,"expiry during storage rolls back before publication");
            bool currentLayout=true;
            ui.CurrentLayout=()=>currentLayout;
            ui.StoreCalibration=(value,publish)=>write(value,()=>{currentLayout=false;publish();});
            attempt();
            Expect(!currentLayout && request==null && published==before && c.Offset(target.Id)==22 &&
                Prefs.Decode(get).SharedTarget(target.Id,67)==75,
                "display changes during storage roll back even before the next view arrives");
            ui.CurrentLayout=null;
            ui.StoreCalibration=write;
            attempt();
            Expect(published==before+1 && c.Offset(target.Id)==0 && c.SharedTarget(target.Id,67)==82 &&
                Prefs.Decode(get).SharedTarget(target.Id,67)==82,"retry the identical point after a storage failure");

            c.SetOffset(target.Id,3);
            c.Source="manual";
            c.BeforeIndividual="auto";
            c.SetIndividualLevel(target.Id,30);
            c.SetIndividualLevel(source.Id,source.Percent,true);
            write(c,null);
            bool closed=false;
            var editor=ui.CalibrationEditor(target,delegate { closed=true; });
            Controls<Button>(editor).Single(b=>(string)b.Content==L.Text("Reset to defaults"))
                .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            var save=Controls<Button>(editor).Single(b=>b.IsDefault);
            ui.StoreCalibration=(value,publish)=>write(value,delegate { throw new IOException(); });
            save.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Expect(!closed && published==before+1 && c.Source=="manual" && c.Individual.Count==2 &&
                c.Measured(target.Id,source.Id)[67]==82 && Prefs.Decode(get).Calibrated(target.Id,67)==82 &&
                Controls<TextBlock>(editor).Any(t=>t.Text==L.Text("The new settings could not be saved.")),
                "failed manual reset leaves the editor, measured points and individual holds intact");
            ui.StoreCalibration=write;
            save.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Expect(closed && published==before+2 && c.Source=="auto" && c.Individual.Count==0 &&
                c.ConfirmedLevels(target.Id)==null && c.Offset(target.Id)==3 &&
                Prefs.Decode(get).SharedTarget(target.Id,67)==70,"manual retry publishes exactly the stored reset");
            ui.Window.Close();
        }

        static void TestBrightnessFit(string folder,View sample)
        {
            var white=new[]{100,100,100};
            var ratings=new BrightnessFacts { SourceNits=500,TargetNits=285,SourceRgb=white,TargetRgb=white };
            var plain=BrightnessFit.Estimate(ratings,true,false);
            ratings.TargetRgb=new[]{92,85,93};
            int[] draft=BrightnessFit.Estimate(ratings,true,false);
            Expect(Config.ValidCurve(draft) && draft[0]==0 && draft[4]==100 && draft[3]<100 &&
                draft[2]>plain[2] && draft[2]<draft[3],"LUT and peak headroom in proposed curve");
            Expect(BrightnessFit.Estimate(null,true,false)==null,"no metadata fallback");
            foreach(var n in new[]{Double.NaN,Double.NegativeInfinity,0,28,5000}) {
                ratings.TargetNits=n;
                Expect(BrightnessFit.Estimate(ratings,true,false)==null,"invalid nits");
            }
            ratings.TargetNits=285;
            ratings.TargetRgb=new[]{100,65};
            Expect(!BrightnessFit.Supported(ratings),"missing blue");
            ratings.TargetRgb=white;
            foreach(bool a in new[]{false,true}) foreach(bool b in new[]{false,true})
                foreach(var limit in new[]{50,150,285,500,950,2000}) {
                    ratings.TargetNits=limit;
                    var points=BrightnessFit.Estimate(ratings,a,b);
                    Expect(Config.ValidCurve(points) && points[0]==0 &&
                        (a!=b || limit!=500 || points.SequenceEqual(new[]{0,25,50,75,100})),
                        "monotonic result for mixed ranges");
                }
            ratings.TargetNits=285;
            ratings.TargetRgb=new[]{92,85,93};
            var original=new[]{0,15,33,62,100};
            Rect a1=new Rect(0,0,3200,1900),a2=new Rect(-2560,0,2560,1370);
            var bounds=BrightnessCards.Layout(a1,a2,new Rect(-1650,100,510,550),2,1);
            Expect(bounds!=null && a1.Contains(bounds[0]) && a2.Contains(bounds[1]) &&
                bounds[0].Width==2*bounds[1].Width &&
                BrightnessCards.Layout(a1,a1,new Rect(0,0,500,555),1,1)==null,
                "same-sized logical bars and no mirror ambiguity");
            var pattern=BrightnessCards.Pattern("Test");
            var patches=Controls<Border>(pattern).Select(p=>((SolidColorBrush)p.Background).Color).ToArray();
            Expect(patches.Select(p=>(int)p.R).SequenceEqual(new[]{255,200,150,90}) &&
                patches.All(p=>p.R==p.G && p.G==p.B && p.A==255),"neutral SDR patches");

            var source=new Panel { Id=new string('A',64),DeviceName="A",BuiltIn=true,Name="Built in",Percent=67 };
            var screen=new Panel { Id=new string('B',64),DeviceName="B",Name="Second",Connection="HDMI",Percent=75 };
            var view=new View { Level=67,Status=sample.Status,Panels=new System.Collections.Generic.List<Panel>{source,screen} };
            var profile=new Config();
            profile.Learn(view.Panels);
            profile.SetCalibration(screen.Id,original);
            profile.SetOffset(screen.Id,22);
            Panel from,to;
            Expect(BrightnessFit.Pair(profile,view,screen.Id,out from,out to) &&
                !BrightnessFit.Pair(profile,view,source.Id,out from,out to),"can fit only the receiver");
            profile.Source="manual";
            Expect(!BrightnessFit.Pair(profile,view,screen.Id,out from,out to),"manual is not a reference display");
            profile.Source="auto";
            view.Pending=1;
            Expect(!BrightnessFit.Pair(profile,view,screen.Id,out from,out to),"no probe while pending");
            view.Pending=0;
            view.Panels.Add(screen.Copy());
            Expect(!BrightnessFit.Pair(profile,view,screen.Id,out from,out to),"no duplicate display ids");
            view.Panels.RemoveAt(2);
            CalibrationDisplayChanges(profile,view);
            TestBrightnessVerificationTime(profile,view);
            TestCalibrationStore(profile,view);
            string oldLanguage=L.Current;
            try {
                foreach (string language in L.Codes) {
                    L.Select(language);
                    var cfg=profile.Copy();
                    int saved=0;
                    BrightnessPreview running=null,accepted=null;
                    var ui=new Interface(cfg,true,s=>saved++,b=>true,delegate{});
                    ui.StoreCalibration=(value,publish)=>publish();
                    ui.PointSaved=check=>accepted=check;
                    ui.TestCurve=trial=>{running=trial;return (object)trial ?? new object();};
                    screen.Percent=75;
                    ui.Render(view);
                    int before=saved;
                    var dlg=new Interface.BrightnessDialog(ui,source,screen);
                    dlg.Prepare(ratings);
                    var body=dlg.Body;
                    body.Language=ui.Window.Language;
                    body.FlowDirection=ui.Window.FlowDirection;
                    TextElement.SetFontFamily(body,ui.Window.FontFamily);
                    body.Measure(new Size(504,606));
                    body.Arrange(new Rect(0,0,504,606));
                    body.UpdateLayout();
                    Expect(Controls<Button>(body).Count()==5 && Controls<Slider>(body).Single().ActualWidth>300,
                        "match controls "+language);
                    if (language=="ru" || language=="en" || language=="ar")
                        Image(body,folder,language+"-match-brightness",504,606);
                    dlg.BeginTrial();
                    Expect(running!=null && running.TargetLevel==Config.Interpolate(draft,67) &&
                        running.SourceLevel==67 && cfg.Offset(screen.Id)==22 && saved==before,"preview isolated");
                    source.Percent=68;
                    dlg.Tick();
                    Expect(running==null && cfg.SharedTarget(screen.Id,67)==75 && saved==before,"source key rolls back");
                    dlg.Close();
                    source.Percent=67;
                    dlg=new Interface.BrightnessDialog(ui,source,screen);
                    dlg.Prepare(null);
                    dlg.BeginTrial();
                    Expect(running.TargetLevel==75,"fallback uses actual level");
                    dlg.Close();
                    Expect(running==null && cfg.Offset(screen.Id)==22,"cancel restores previous curve");
                    dlg=new Interface.BrightnessDialog(ui,source,screen);
                    dlg.Prepare(ratings);
                    dlg.BeginTrial();
                    view.RefusedPreview=running;
                    dlg.Tick();
                    Expect(running==null && accepted==null && saved==before &&
                        Controls<TextBlock>(dlg.Body).Any(t=>t.Text==L.Text("Could not save settings to your Windows profile.")),
                        "a rejected recovery marker stops the preview without pretending the monitor failed");
                    dlg.Close();
                    view.RefusedPreview=null;
                    dlg=new Interface.BrightnessDialog(ui,source,screen);
                    dlg.Prepare(ratings);
                    dlg.BeginTrial();
                    Controls<Slider>(dlg.Body).Single().Value=82;
                    dlg.Tick();
                    dlg.Commit();
                    Expect(running.TargetLevel==82 && saved==before,"no save without readback");
                    screen.Percent=82;
                    dlg.Tick();
                    dlg.Commit();
                    Expect(saved==before,"cached value is not the worker confirmation");
                    view.AppliedPreview=running;
                    dlg.Tick();
                    dlg.Commit();
                    Expect(running.VerifyOf==view.AppliedPreview && running.Until==view.AppliedPreview.Until &&
                        saved==before && cfg.Offset(screen.Id)==22,"Save requests a fresh check with the same deadline");
                    dlg.Tick();
                    Expect(saved==before && accepted==null,"an old preview acknowledgement cannot complete Save");
                    view.AppliedPreview=running;
                    dlg.Tick();
                    Expect(accepted==running && accepted.VerifyOf!=null,
                        "only a committed point releases this exact recovery marker");
                    view.AppliedPreview=null;
                    Expect(saved==before+1 && cfg.Offset(screen.Id)==0 && cfg.SharedTarget(screen.Id,67)==82 &&
                        cfg.SharedTarget(screen.Id,0)==0 && cfg.Linked.Contains(screen.Id) && cfg.Source=="auto",
                        "keep only confirmed target and keep sync");
                    var copy=ProfileFile.Decode(ProfileFile.Encode(cfg),new Config());
                    Expect(copy.SharedTarget(screen.Id,67)==82 && copy.Offset(screen.Id)==0,"portable fit roundtrip");
                    dlg=new Interface.BrightnessDialog(ui,source,screen);
                    dlg.Prepare(ratings);
                    dlg.BeginTrial();
                    Expect(running.TargetLevel==82,"keep exact saved level instead of recomputing estimate");
                    dlg.Close();
                    source.Percent=view.Level=25;
                    screen.Percent=cfg.SharedTarget(screen.Id,25);
                    dlg=new Interface.BrightnessDialog(ui,source,screen);
                    dlg.Prepare(ratings);
                    dlg.BeginTrial();
                    var adjust=Controls<Slider>(dlg.Body).Single();
                    adjust.Value=95;
                    dlg.Tick();
                    screen.Percent=95;
                    view.AppliedPreview=running;
                    dlg.Tick();
                    dlg.Commit();
                    Expect(saved==before+1 && cfg.Measured(screen.Id,source.Id)[25]==-1,"reject nonmonotonic point");
                    adjust.Value=15;
                    dlg.Tick();
                    screen.Percent=15;
                    view.AppliedPreview=running;
                    dlg.Tick();
                    dlg.Commit();
                    view.AppliedPreview=running;
                    dlg.Tick();
                    view.AppliedPreview=null;
                    Expect(saved==before+2 && cfg.Calibrated(screen.Id,67)==82 && cfg.Calibrated(screen.Id,25)==15,
                        "add a second point without disturbing the first");
                    dlg=new Interface.BrightnessDialog(ui,source,screen);
                    dlg.Prepare(null);
                    dlg.BeginTrial();
                    view.AppliedPreview=running;
                    dlg.Tick();
                    dlg.Commit();
                    var cancelled=running;
                    dlg.Close();
                    view.AppliedPreview=cancelled;
                    dlg.Tick();
                    Expect(running==null && saved==before+2,"closing during Save ignores a late acknowledgement");
                    view.AppliedPreview=null;
                    view.Cap=12;
                    dlg=new Interface.BrightnessDialog(ui,source,screen);
                    dlg.Prepare(null);
                    dlg.BeginTrial();
                    view.AppliedPreview=running;
                    screen.Percent=12;
                    dlg.Tick();
                    dlg.Commit();
                    Expect(running.TargetLevel==12 && cfg.Calibrated(screen.Id,25)==15 && saved==before+2,
                        "a cap cannot be learned");
                    dlg.StartOver();
                    dlg.Close();
                    view.AppliedPreview=null;
                    view.Cap=100;
                    Expect(cfg.Measured(screen.Id,source.Id)[67]==82 && running==null,"cancel reset keeps points");
                    source.Percent=view.Level=67;
                    var levels=Enumerable.Repeat(-1,101).ToArray();
                    levels[25]=15; levels[50]=60; levels[67]=90; levels[75]=100;
                    Expect(cfg.SetMeasured(screen.Id,source.Id,draft,levels),"seed four visual matches");
                    screen.Percent=90;
                    dlg=new Interface.BrightnessDialog(ui,source,screen);
                    dlg.Prepare(ratings);
                    dlg.BeginTrial();
                    view.AppliedPreview=running;
                    dlg.Tick();
                    var matched=dlg.Body;
                    matched.Language=ui.Window.Language;
                    matched.FlowDirection=ui.Window.FlowDirection;
                    TextElement.SetFontFamily(matched,ui.Window.FontFamily);
                    matched.Measure(new Size(504,606));
                    matched.Arrange(new Rect(0,0,504,606));
                    matched.UpdateLayout();
                    var savePoint=Controls<Button>(matched).Single(b=>(string)b.Content==L.Text("Save this point"));
                    Expect(savePoint.IsEnabled && savePoint.ActualWidth>0 && running.TargetLevel==90 &&
                        Controls<TextBlock>(matched).Any(t=>t.Text.Contains("67 % → 90 %") && t.Text.Contains("75 % → 100 %")),
                        "confirmed matches and action visible in "+language);
                    if (language=="ru" || language=="en")
                        Image(matched,folder,language+"-confirmed-brightness",504,606);
                    dlg.StartOver();
                    dlg.Tick();
                    Expect(running.TargetLevel==Config.Interpolate(draft,67),"reset starts at the estimate");
                    dlg.Close();
                    view.AppliedPreview=null;
                    var loaded=ProfileFile.Decode(ProfileFile.Encode(cfg),new Config());
                    Expect(loaded.Measured(screen.Id,source.Id).SequenceEqual(levels) &&
                        loaded.SharedTarget(screen.Id,50,source.Id)==60 && loaded.SharedTarget(screen.Id,67,source.Id)==90 &&
                        loaded.SharedTarget(screen.Id,74,source.Id)<100 && loaded.SharedTarget(screen.Id,80,source.Id)==100,
                        "cancel keeps all four points and actual saturation across save and reload");
                    var linear=new[]{0,25,50,75,100};
                    var extra=Enumerable.Repeat(-1,101).ToArray();
                    extra[25]=25; extra[38]=32; extra[50]=50;
                    Expect(cfg.SetMeasured(screen.Id,source.Id,linear,extra),"seed off-grid point");
                    var editor=ui.CalibrationEditor(screen,delegate{});
                    Controls<Slider>(editor).Last().Value=38;
                    Expect(Controls<TextBlock>(editor).Any(t=>t.Text.Contains("38 % → 32 %") &&
                        t.Text.StartsWith(L.Text("Brightness calibration"))),"show exact off-grid values");
                    Controls<Button>(editor).Single(b=>b.IsDefault).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    Expect(cfg.Calibrated(screen.Id,38)==32 && saved==before+2,"unchanged editor preserves calibration");
                    editor=ui.CalibrationEditor(screen,delegate{});
                    Controls<Button>(editor).Single(b=>(string)b.Content==L.Text("Reset to defaults"))
                        .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    Controls<Button>(editor).Single(b=>b.IsDefault).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    Expect(cfg.ConfirmedLevels(screen.Id)==null && saved==before+3,"explicit reset clears off-grid points");
                    ui.Window.Close();
                }
            } finally { L.Select(oldLanguage); }
        }
    }
}
