using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace LumaPair
{
    internal static partial class Tests
    {
        static bool InvalidProfile(byte[] bytes)
        {
            try { ProfileFile.Decode(bytes,new Config()); return false; }
            catch (InvalidDataException) { return true; }
            catch (ArgumentException) { return true; }
        }

        static void ProfileWrites()
        {
            string a = new string('a',64), b = new string('b',64);
            var data = new Dictionary<string,object> { { "Restore",new[]{b} }, { "Other",42 } };
            var writes = new List<string>();
            Func<string,object> get = key => data.ContainsKey(key) ? data[key] : null;
            Action<string,object> put = (key,value) => { writes.Add(key); data[key] = value; };
            Action<Config> save = profile => Prefs.SaveChanges(profile,get,put);
            var c = new Config { TimerEnd=DateTime.MaxValue.Ticks };
            c.Known.UnionWith(new[]{a,b});
            c.SetAlias(a,"Desk");
            c.SetAlias(b,"TV");
            save(c);
            var full = new Dictionary<string,object>();
            Prefs.Encode(c,(k,v)=>full.Add(k,v));
            Expect(writes.Count==full.Count && full.Keys.All(writes.Contains) && (int)data["Other"]==42 &&
                ((string[])data["Restore"]).Single()==b, "first save initializes only profile fields");
            writes.Clear();
            save(c.Copy());
            Expect(writes.Count==0,"unchanged profile skips all writes including arrays");
            c.Manual=31;
            save(c);
            Expect(writes.SequenceEqual(new[]{"Manual"}) && (int)get("Manual")==31,"single brightness write");

            writes.Clear();
            foreach (string key in new[]{"Known","Aliases","Shortcuts","Presets"})
                Array.Reverse((string[])data[key]);
            save(c);
            Expect(writes.SequenceEqual(new[]{"Shortcuts","Presets"}),"only positional arrays depend on order");
            writes.Clear();
            data["Known"]=new[]{a,a};
            data["Manual"]=31L;
            data["TimerEnd"]=0L;
            data.Remove("PowerRules");
            c.Presets[1]=34;
            c.SetAlias(a,"desk");
            save(c);
            Expect(writes.Count==6 && new[]{"Known","Manual","TimerEnd","PowerRules","Presets","Aliases"}.All(writes.Contains) &&
                get("Manual") is int && (long)get("TimerEnd")==c.TimerEnd && Prefs.Decode(get).Alias(a)=="desk",
                "repair external changes, duplicate IDs, wrong numeric type and missing empty array");

            writes.Clear();
            var next=c.Copy();
            next.Language="ja";
            next.Source="manual";
            bool failed=false;
            try {
                Prefs.SaveChanges(next,get,(key,value) => {
                    if (key=="Source") throw new IOException();
                    put(key,value);
                });
            } catch (IOException) { failed=true; }
            Expect(failed && writes.SequenceEqual(new[]{"Language"}),"partial profile write propagates the error");
            writes.Clear();
            save(next);
            Expect(writes.SequenceEqual(new[]{"Source"}),"retry only the unfinished field");
            writes.Clear();
            failed=false;
            try { ProfileFile.Commit(next,c,save,delegate { throw new IOException(); }); }
            catch (IOException) { failed=true; }
            Expect(failed && writes.Count==4 && (string)get("Language")=="ja" && (string)get("Source")=="manual",
                "failed import restores only changed fields");

            data.Clear();
            data["Lid"]=data["BatteryLid"]=0;
            data["Known"]=new[]{a};
            c=Prefs.Decode(get);
            save(c);
            Expect((int)get("Lid")==1 && (int)get("BatteryLid")==1 && ((string[])get("LidCandidates")).Single()==a,
                "migrated lid settings reach storage");
            c.Lid=c.BatteryLid=false;
            c.LidCandidates.Clear();
            save(c);
            data.Remove("LidCandidates");
            writes.Clear();
            save(c);
            Expect(writes.SequenceEqual(new[]{"LidCandidates"}) && !Prefs.Decode(get).Lid,
                "restore missing migration marker even when empty and preserve deliberate opt-out");
        }

        static void ProfileTests(string folder)
        {
            ProfileWrites();
            string desk = new string('A',64), other = new string('B',64);
            var c = new Config {
                Source="manual", Manual=46, ThemeChoice=2, Language="ja", Hotkeys=true,
                Lid=false, BatteryLid=false, TimerEnd=27, TimerMinutes=11, TimerCap=19
            };
            c.SetAlias(desk,"右 \"Monitor\" \\ 🌞");
            c.Known.UnionWith(new[]{desk,other});
            c.Linked.Add(desk);
            c.SetOffset(desk,-38);
            c.LidCandidates.Add(other);
            c.LastSource = other;
            var keys = ShortcutSet.Default.Draft();
            keys[0] = 0x410005;
            c.Shortcuts = ShortcutSet.Create(keys);
            var local = new Config { Enabled=false, PauseEnd=DateTime.MaxValue.Ticks,
                TimerMinutes=30, TimerCap=26, TimerEnd=12345 };
            byte[] bytes = ProfileFile.Encode(c);
            string json = Encoding.UTF8.GetString(bytes);
            foreach (string excluded in new[] { "Enabled","PauseEnd","TimerEnd","TimerMinutes","TimerCap","Restore",
                "AutoStart","LidCandidates","Individual","BeforeIndividual" })
                Expect(!json.Contains("\""+excluded+"\""),"profile excludes "+excluded);
            var next = ProfileFile.Decode(bytes,local);
            Expect(next.Language=="ja" && next.ThemeChoice==2 && next.Hotkeys && next.Shortcuts[0]==keys[0],
                "profile language, theme and custom shortcuts");
            Expect(next.Known.SetEquals(c.Known) && next.Linked.SetEquals(c.Linked) && next.Alias(desk)==c.Alias(desk) &&
                next.Offset(desk)==-38 && next.Manual==46 && next.LastSource==other, "profile screens, aliases and brightness");
            Expect(!next.Lid && !next.BatteryLid && next.LidCandidates.Count==0, "no legacy lid migration");
            Expect(!next.Enabled && next.PauseEnd==local.PauseEnd && next.TimerEnd==local.TimerEnd &&
                next.TimerMinutes==30 && next.TimerCap==26, "local pause and timer survive import");
            Expect(ProfileFile.Encode(next).SequenceEqual(bytes),"portable profile round trip");
            Expect(ProfileFile.Decode(Encoding.UTF8.GetPreamble().Concat(bytes).ToArray(),local).Language=="ja",
                "UTF-8 BOM allowed");
            // Cover optional schema extensions when built alongside the display
            // rules and calibration modules. Earlier files use empty defaults.
            foreach (string field in new[] { "Calibration", "PowerRules" }) {
                string empty = "\"" + field + "\": []";
                Expect(json.Contains(empty),field+" included in backups");
                bool curve = field=="Calibration";
                string setting = curve ? "2,20,46,80,98" : "3:5";
                string entry = "\"" + field + "\": [\"" + desk + "=" + setting + "\"]";
                string extended = json.Replace(empty,entry);
                if (curve) extended = extended.Replace("\"Source\": \"manual\"","\"Source\": \"adaptive\"")
                    .Replace("\"LastSource\": \"" + other + "\"","\"LastSource\": \"adaptive\"");
                var decoded = ProfileFile.Decode(Encoding.UTF8.GetBytes(extended),local);
                Expect(Encoding.UTF8.GetString(ProfileFile.Encode(decoded)).Contains(entry),field+" round-trip");
                if (curve) Expect(decoded.Source=="adaptive" && decoded.LastSource=="adaptive","adaptive source import");
                string malformed = extended.Replace(setting,curve ? "2,20,4,80,98" : "3:9");
                Expect(InvalidProfile(Encoding.UTF8.GetBytes(malformed)),field+" invalid entry");
                string older = json.Replace(empty+",","").Replace(",\n  "+empty,"");
                Expect(!older.Contains(empty) && !InvalidProfile(Encoding.UTF8.GetBytes(older)),field+" older profile");
            }
            Expect(InvalidProfile(new byte[] { 255,0,254 }) && InvalidProfile(new byte[ProfileFile.Limit+1]),
                "invalid encoding and oversized profile");
            var large=new Config();
            for (int id=0;id<450;id++) {
                string key=id.ToString("X64");
                large.Known.Add(key);
                large.Linked.Add(key);
                large.Blackout.Add(key);
            }
            bool overflow=false;
            try { ProfileFile.Encode(large); } catch (InvalidDataException) { overflow=true; }
            Expect(overflow,"reject backups exceeding the service frame limit");
            foreach (string invalid in new[] {
                "", "{}", json.TrimEnd().TrimEnd('}'), json + "[]", json.Replace("}",",}"),
                json.Replace("\"LumaPair\": 1","\"LumaPair\": 2"),
                json.Replace("\"LumaPair\": 1","\"LumaPair\": 01"),
                json.Replace("\"Manual\": 46","\"Manual\": 101"),
                json.Replace("\"Manual\": 46","\"Manual\": \"46\""),
                json.Replace("\"Manual\": 46","\"Manual\": 1.0"),
                json.Replace("\"Manual\": 46","\"Manual\": -1"),
                json.Replace("\"Manual\": 46","\"Manual\": 46, \"\\u004danual\": 46"),
                json.Replace("\"Manual\": 46","\"Manual\": 46, \"Unknown\": 1"),
                json.Replace("\"Manual\": 46","\"Manual\": 46, \"Restore\": []"),
                json.Replace("\"Manual\": 46","\"Manual\": 46, \"Enabled\": 1"),
                json.Replace("\"Manual\": 46","\"Manual\": 46, \"TimerEnd\": 1"),
                json.Replace("\"Manual\": 46","\"Manual\": 46, \"AutoStart\": 1"),
                json.Replace("\"Manual\": 46,",""),
                json.Replace("\"Language\": \"ja\"","\"Language\": \"unknown\""),
                json.Replace("\"Language\": \"ja\"","\"Language\": \"\\uD800\""),
                json.Replace("\"Language\": \"ja\"","\"Language\": {}"),
                json.Replace("\"Language\": \"ja\"","\"Language\": \"\\q\""),
                json.Replace("\"Hotkeys\": 1","\"Hotkeys\": 7"),
                json.Replace("00410005","00000000"),
                json.Replace("=-38","=-64"),
                json.Replace(desk,"bad-id"),
                json.Replace(other,desk),
                json.Replace("右","\\u0000")
            }) Expect(invalid != json && InvalidProfile(Encoding.UTF8.GetBytes(invalid)),"invalid profile rejected");

            string path = Path.Combine(folder,"profile-"+Guid.NewGuid().ToString("N")+".json");
            try {
                ProfileFile.Save(path,c);
                c.Manual = 52;
                ProfileFile.Save(path,c);
                Expect(ProfileFile.Load(path,local).Manual==52, "atomic profile replacement");
                using (var locked = File.Open(path,FileMode.Open,FileAccess.Read,FileShare.Read)) {
                    bool refused = false;
                    try { ProfileFile.Save(path,local); } catch (IOException) { refused=true; }
                    Expect(refused && ProfileFile.Load(path,local).Manual==52, "locked destination survives failed export");
                }
            } finally { File.Delete(path); }

            foreach (int failure in new[] { 0,1,2 }) {
                Config stored = local;
                bool published = false, failed = false;
                try {
                    ProfileFile.Commit(local,next,value => {
                        stored = value;
                        if (value==next && failure==1) throw new IOException();
                    },delegate {
                        if (failure==2) throw new IOException();
                        published = true;
                    });
                } catch (IOException) { failed=true; }
                Expect(failed==(failure!=0) && published==(failure==0) && stored==(failure==0 ? next : local),
                    "profile rollback stage "+failure);
            }

            string release = UpdateCheck.Tag + "1.20.10";
            Expect(UpdateCheck.Parse(302,release) > new Version(1,9,99),"versions compare numerically");
            foreach (string bad in new[] { null, "", "https://example.org/" + release,
                release.Replace("github.com","github.com.test"), release.Replace("https://","http://"),
                release.Replace("Mentagra","Someone"), release+"-beta",release+"?go",release+"#x",
                release+"/other",release+"\r\n",release+".0",UpdateCheck.Tag+"01.2.3" }) {
                bool refused = false;
                try { UpdateCheck.Parse(302,bad); } catch (InvalidDataException) { refused=true; }
                Expect(refused,"reject invalid update URL");
            }
            bool rejected = false;
            try { UpdateCheck.Parse(200,release); } catch (InvalidDataException) { rejected=true; }
            Expect(rejected,"ignore nonredirect release response");

            int changes = 0;
            var ui = new Interface(local,false,b=>++changes,b=>true,delegate{});
            foreach (string name in new[] { "ImportProfile","ExportProfile","CheckUpdates" }) {
                var button = ui.Get<Button>(name);
                Expect(button.IsEnabled && button.Focusable && AutomationProperties.GetName(button).Length>0,
                    name+" keyboard and accessible name");
            }
            var preview = ui.ProfilePreview(next,delegate { ++changes; });
            preview.Measure(new Size(490,600));
            preview.Arrange(new Rect(0,0,490,preview.DesiredSize.Height));
            preview.UpdateLayout();
            Image(preview,folder,"profile-preview",490,(int)Math.Ceiling(preview.DesiredSize.Height));
            var cancel = Controls<Button>(preview).Single(b=>b.IsCancel);
            var apply = Controls<Button>(preview).Single(b=>!b.IsCancel);
            Expect(cancel.IsDefault && !apply.IsDefault && changes==0, "import preview is passive and cancel is default");
            apply.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Expect(changes==1,"explicit import confirmation");
            var connected=new List<Panel>{
                new Panel { Id=desk, Name="Desk", Connection="HDMI", Percent=65 },
                new Panel { Id=other, BuiltIn=true, Name="LCD", Connection="eDP", Percent=30 }
            };
            ui.Render(new View { Panels=connected, Level=30 });
            var foreign=new Config { Deep=true, Lid=true };
            ui.PrepareImport(foreign,new[]{desk,other});
            Expect(!foreign.Learn(connected) && foreign.Linked.Count==0 && foreign.Blackout.Count==0,
                "no implicit power or brightness changes on another machine");
            foreign.Source=other;
            foreign.SetAlias(other,"My LCD");
            var approval=ui.ProfilePreview(foreign,delegate{});
            Expect(Controls<TextBlock>(approval).Any(t=>t.Text=="My LCD"),"preview explicit internal source by ID");
            foreign.Source=Config.Adaptive;
            foreign.Linked.UnionWith(new[]{desk,other});
            foreign.Blackout.Add(desk);
            foreign.SetPower(desk,PowerEvent.Lid,4);
            foreign.SetCalibration(desk,new[]{0,14,38,68,90});
            var backup=ProfileFile.Decode(ProfileFile.Encode(foreign),new Config());
            var service=new PolicySession();
            var result=service.Decide(PolicySession.Request(backup,new State{ Local=true,Lid=0,Supply=1 }),0,1);
            Expect(result.Blank && service.Profile.EffectiveMode(desk)==4 && service.Profile.Source==Config.Adaptive &&
                service.Profile.Requested(desk,50)==38,"import to service retains adaptive source, calibration and power rules");
            ui.Window.Close();
        }
    }
}
