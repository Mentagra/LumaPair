using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using Microsoft.Win32;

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

        static void ProfileConcurrentEdits()
        {
            string a=new string('A',64), b=new string('B',64);
            var old=new Config { Language="ja",Source="manual",Manual=31 };
            var next=old.Copy();
            next.Language="en";
            next.Source="auto";
            next.Manual=65;
            next.Known.UnionWith(new[]{a,b});
            next.SetAlias(a,"New");
            foreach (bool duringRetry in new[]{false,true}) {
                var data=new Dictionary<string,object>();
                Func<string,object> get=k=>data.ContainsKey(k) ? data[k] : null;
                Action<string,object> put=(k,v)=>{ if (v==null) data.Remove(k); else data[k]=v; };
                Prefs.Encode(old,put);
                data.Remove("Language");
                var failure=new IOException();
                Exception error=null;
                int restores=0;
                string[] external=null;
                try {
                    Prefs.SaveChanges(next,get,(key,item)=>{
                        if (key=="Source" && (string)item==old.Source && ++restores==1 && duringRetry) {
                            data[key]=b;
                            throw new IOException();
                        }
                        put(key,item);
                        if (key!="Aliases" || external!=null) return;
                        if (!duringRetry) data.Remove("Source");
                        data["Language"]="de";
                        data["Manual"]=65L;
                        Array.Reverse((string[])data["Known"]);
                        external=(string[])((string[])data["Known"]).Clone();
                        throw failure;
                    });
                } catch (Exception ex) { error=ex; }
                Expect(error is Prefs.WriteConflictException && error.InnerException==failure &&
                    (duringRetry ? restores==1 && (string)get("Source")==b :
                    restores==0 && get("Source")==null),"undo preserves a deletion or a change before retry");
                Expect((string)get("Language")=="de" && get("Manual") is long &&
                    ((string[])get("Known")).SequenceEqual(external) && ((string[])get("Aliases")).Length==0,
                    "undo restores only our exact writes, preserving external values, types and array order");
            }
        }

        static void ProfileTypedRecovery()
        {
            foreach (bool external in new[]{false,true}) {
                var previous=new Config { Language="ja" };
                var next=previous.Copy();
                next.Language="en";
                var data=new Dictionary<string,object>();
                Action<string,object> put=(k,v)=>data[k]=v;
                Prefs.Encode(previous,put);
                var kind=RegistryValueKind.ExpandString;
                var pending=new List<Prefs.Change>();
                int restores=0;
                Action<Config,Action> save=(value,publish)=>Prefs.SaveChanges(value,k=>data[k],(k,v)=>{
                    put(k,v);
                    kind=RegistryValueKind.String;
                },(k,v,t)=>{
                    if (++restores<=2) throw new IOException();
                    kind=t;
                    put(k,v);
                },publish,k=>kind,pending);
                Exception error=null;
                try { save(next,delegate { throw new IOException(); }); }
                catch (Exception ex) { error=ex; }
                Expect(error is AggregateException && pending.Count==1 && restores==2 &&
                    (string)data["Language"]=="en","keep only the value that could not be restored");
                if (external) kind=RegistryValueKind.ExpandString;
                error=null;
                try { save(previous,null); }
                catch (Exception ex) { error=ex; }
                Expect(pending.Count==0 && kind==RegistryValueKind.ExpandString && (external ?
                    error is Prefs.WriteConflictException && restores==2 && (string)data["Language"]=="en" :
                    error==null && restores==3 && (string)data["Language"]=="ja"),
                    "the next explicit attempt honors matching text of a different type and retains the old type");
            }
        }

        static void ProfileCommitConflicts()
        {
            foreach (bool pending in new[]{false,true})
            foreach (bool duringPublish in new[]{true,false}) {
                var previous=new Config { Language="ja",Source="manual",Manual=31 };
                var next=new Config { Language="en",Source="auto",Manual=70 };
                var data=new Dictionary<string,object>();
                Func<string,object> get=k=>data.ContainsKey(k) ? data[k] : null;
                Action<string,object> put=(k,v)=>data[k]=v;
                Prefs.Encode(previous,put);
                previous.Manual=42; // live settings can be ahead of the deferred save
                int published=0;
                var failure=new IOException();
                Action change=delegate { data["Language"]="de"; throw failure; };
                Exception error=null;
                try {
                    ProfileFile.Commit(pending ? previous : null,next,(profile,commit)=>Prefs.SaveChanges(profile,get,(k,v)=>{
                        put(k,v);
                        if (!duringPublish && k=="Source" && (string)v=="auto") change();
                    },publish:commit),delegate { ++published; change(); });
                } catch (Exception ex) { error=ex; }
                Expect((string)get("Language")=="de" && (int)get("Manual")== (pending ? 42 : 31) &&
                    (string)get("Source")=="manual" && published==(duringPublish ? 1 : 0) &&
                    error is Prefs.WriteConflictException && error.InnerException==failure,
                    "profile commit preserves a concurrent edit and pending local settings, publish="+duringPublish);
            }
        }

        static void ConcurrentSessions()
        {
            // A second Windows thread opens the same named object. Use a
            // random scope, never a user's production profile or journal.
            string scope=Guid.NewGuid().ToString("N");
            bool timedOut=false,ran=false,joined=false;
            using (var held=UserStoreLock.Open(scope)) {
                if (!held.WaitOne(1000)) throw new TimeoutException();
                try {
                    var thread=new System.Threading.Thread(delegate() {
                        try { UserStoreLock.Run(scope,()=>ran=true); }
                        catch (TimeoutException) { timedOut=true; }
                    }) { IsBackground=true };
                    thread.Start();
                    joined=thread.Join(5000);
                } finally { held.ReleaseMutex(); }
            }
            Expect(joined && timedOut && !ran,"a busy user profile never executes a competing transaction");
            Expect(UserStoreLock.Run(scope,()=>true),"a released user profile can be saved on retry");

            string id=new string('A',64);
            foreach (bool manual in new[]{false,true}) {
                var data=new Dictionary<string,object>();
                int writes=0, published=0;
                Func<string,object> get=k=>data.ContainsKey(k) ? data[k] : null;
                Action<string,object> put=(k,v)=>{ data[k]=v; writes++; };
                Prefs.Encode(new Config { Language="en" },put);
                var a=new Prefs.Session();
                var b=new Prefs.Session();
                var first=a.Load(get);
                var second=b.Load(get);
                Expect(second.SetCalibration(id,new[]{0,30,60,78,100}),"session B prepares calibration");
                b.Save(second,get,put);
                if (manual) first.Manual=29;
                else first.Language="ja";
                writes=0;
                bool refused=false;
                try { a.Save(first,get,put,publish:()=>published++); }
                catch (Prefs.WriteConflictException) { refused=true; }
                Expect(refused && writes==0 && published==0 && Prefs.Decode(get).Calibrated(id,50)==60,
                    "a stale session must not erase a newer calibration, manual="+manual);
                refused=false;
                try { a.Save(first,get,put); }
                catch (Prefs.WriteConflictException) { refused=true; }
                Expect(refused && writes==0,"a deferred or final save cannot adopt the conflicting generation");
                Expect(a.Conflicted && !b.Conflicted,"only the stale session requires a restart");
                var fresh=new Prefs.Session();
                var loaded=fresh.Load(get);
                loaded.Language="ja";
                bool deferred=false;
                fresh.Save(loaded,get,put,publish:delegate {
                    try { fresh.Save(first,get,put); }
                    catch (TimeoutException) { deferred=true; }
                });
                Expect(deferred && !fresh.Conflicted && (string)get("Language")=="ja",
                    "a nested save during publication cannot replace the snapshot or report a stale session");
                data["Restore"]=new[]{id};
                loaded.Manual=29;
                fresh.Save(loaded,get,put);
                Expect(writes==2 && Prefs.Decode(get).Calibrated(id,50)==60 && (int)get("Manual")==29 &&
                    (string)get("Language")=="ja" && ((string[])get("Restore")).Single()==id,
                    "a fresh session advances after each save and ignores independent power recovery");
            }

            foreach (bool external in new[]{false,true}) {
                var data=new Dictionary<string,object>();
                int writes=0,restores=0;
                Func<string,object> get=k=>data.ContainsKey(k) ? data[k] : null;
                Action<string,object> put=(k,v)=>{ data[k]=v; writes++; };
                var session=new Prefs.Session();
                var current=session.Load(get);
                Expect(ProfileFile.Encode(current).SequenceEqual(ProfileFile.Encode(new Config())),
                    "a missing profile loads the ordinary defaults");
                session.Save(current,get,put);
                var candidate=current.Copy();
                candidate.Language="ja";
                bool failed=false;
                try {
                    session.Save(candidate,get,put,(k,v,t)=>{ restores++; throw new IOException(); },
                        delegate { throw new IOException(); });
                } catch (AggregateException) { failed=true; }
                Expect(failed && restores==2 && (string)get("Language")=="ja",
                    "a persistent rollback failure keeps its exact unfinished write");
                if (external) {
                    var other=new Prefs.Session();
                    var changed=other.Load(get);
                    changed.Manual=32;
                    other.Save(changed,get,put);
                }
                writes=0;
                bool refused=false;
                try { session.Save(current,get,put); }
                catch (Prefs.WriteConflictException) { refused=true; }
                Expect(external ? refused && writes==0 && (string)get("Language")=="ja" && (int)get("Manual")==32 :
                    !refused && writes==1 && (string)get("Language")==current.Language,
                    "validate the whole profile before retrying an incomplete rollback");
            }
        }

        static void ProfileRecovery()
        {
            ConcurrentSessions();
            ProfileCommitConflicts();
            ProfileConcurrentEdits();
            ProfileTypedRecovery();
            string id=new string('A',64);
            var current=new Config { Language="ja",Source="manual" };
            current.SetAlias(id,"Before");
            var next=current.Copy();
            next.Language="en";
            next.Source="auto";
            next.SetAlias(id,"After");
            var data=new Dictionary<string,object>();
            Func<string,object> get=key=>data.ContainsKey(key) ? data[key] : null;
            Action<string,object> put=(key,value)=>{
                if (value==null) data.Remove(key);
                else data[key]=value;
            };
            var original=new IOException("Publish failed");
            // Fail after accepting the last write. Rollback must restore the
            // earlier fields even if a later field cannot be written back.
            foreach (bool persistent in new[]{false,true}) {
                Prefs.Encode(current,put);
                data.Remove("Language");
                data["Restore"]=new[]{id};
                int retries=0;
                Exception error=null;
                try {
                    Prefs.SaveChanges(next,get,(key,item)=>{
                        if (key=="Source" && (string)item==current.Source && (++retries==1 || persistent))
                            throw new IOException();
                        put(key,item);
                        if (key=="Aliases" && ((string[])item).Single()==id+"=After") throw original;
                    });
                } catch (Exception failure) { error=failure; }
                Expect(retries==2 && !data.ContainsKey("Language") && Prefs.Decode(get).Alias(id)=="Before" &&
                    ((string[])get("Restore")).Single()==id,"rollback continues across fields and restores missing values");
                Expect(persistent ? error is AggregateException && (string)get("Source")==next.Source :
                    error==original && (string)get("Source")==current.Source,"bounded retries preserve the original save failure");
                Prefs.SaveChanges(current,get,put);
                Expect((string)get("Source")==current.Source,"a later save repairs an unavailable value");
            }
            foreach (bool persistent in new[]{false,true}) {
                Prefs.Encode(current,put);
                int saves=0,restores=0,publishes=0;
                Exception error=null;
                try {
                    ProfileFile.Commit(null,next,(value,publish)=>{
                        saves++;
                        Prefs.SaveChanges(value,get,(key,item)=>{
                            if (key=="Source" && (string)item==current.Source && (++restores==1 || persistent))
                                throw new IOException("Restore failed");
                            put(key,item);
                        },publish:publish);
                    },delegate { publishes++; throw original; });
                } catch (Exception failure) { error=failure; }
                Expect(saves==1 && publishes==1 && restores==2,"retry a failed rollback exactly once without republishing");
                if (!persistent) {
                    Expect(error==original && Prefs.Decode(get).Alias(id)=="Before" &&
                        (string)get("Source")==current.Source && (string)get("Language")==current.Language,
                        "a temporary rollback error cannot leave part of an import in storage");
                } else {
                    var failures=error as AggregateException;
                    Expect(failures!=null && failures.InnerExceptions.Contains(original) &&
                        failures.InnerExceptions.Count==3,"surface both failed rollback attempts and the original failure");
                }
            }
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
            Expect(failed && writes.SequenceEqual(new[]{"Language","Language"}) && (string)get("Language")==c.Language,
                "ordinary saves undo completed fields before reporting a partial write");
            writes.Clear();
            save(next);
            Expect(writes.SequenceEqual(new[]{"Language","Source"}),"retry the full change from the restored snapshot");
            writes.Clear();
            failed=false;
            try { ProfileFile.Commit(null,c,(value,publish)=>Prefs.SaveChanges(value,get,put,publish:publish),
                delegate { throw new IOException(); }); }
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

        // A delete-pending name can still appear in a Windows directory listing
        // until another handle closes. Never accept a readable or persistent copy.
        static bool BackupAlone(string path)
        {
            string directory=Path.GetDirectoryName(path);
            var elapsed=System.Diagnostics.Stopwatch.StartNew();
            for (;;) {
                string[] files=Directory.GetFiles(directory);
                if (!files.Contains(path)) return false;
                if (files.Length==1) return true;
                foreach (string extra in files.Where(f=>f!=path)) {
                    try {
                        using (File.Open(extra,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete))
                            return false;
                    } catch (FileNotFoundException) {
                    } catch (UnauthorizedAccessException) { }
                }
                if (elapsed.ElapsedMilliseconds>=1000) return false;
                System.Threading.Thread.Sleep(20);
            }
        }

        static void ProfileTests(string folder)
        {
            ProfileRecovery();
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

            string directory=Directory.CreateDirectory(Path.Combine(folder,"profile-"+Guid.NewGuid().ToString("N"))).FullName;
            string path = Path.Combine(directory,"backup.json");
            try {
                ProfileFile.Save(path,c);
                c.Manual = 52;
                ProfileFile.Save(path,c);
                Expect(ProfileFile.Load(path,local).Manual==52, "atomic profile replacement");
                byte[] saved=File.ReadAllBytes(path);
                string leftover=Path.Combine(directory,"unexpected.tmp");
                File.WriteAllBytes(leftover,saved);
                try {
                    Expect(!BackupAlone(path),"a readable extra copy immediately fails backup isolation");
                } finally { File.Delete(leftover); }
                Expect(!BackupAlone(Path.Combine(directory,"missing.json")),"a missing backup never passes isolation");
                foreach (bool thrown in new[]{false,true}) {
                    bool failed=false;
                    try {
                        ProfileFile.Save(path,local,(file,payload)=>{
                            file.Write(payload,0,payload.Length/2);
                            if (thrown) throw new IOException("Disk full");
                        });
                    } catch (IOException) { failed=true; }
                    Expect(failed && File.ReadAllBytes(path).SequenceEqual(saved) &&
                        BackupAlone(path),"a failed or short disk write preserves the last backup without extra files");
                }
                using (var locked = File.Open(path,FileMode.Open,FileAccess.Read,FileShare.Read)) {
                    bool refused = false;
                    try { ProfileFile.Save(path,local); } catch (IOException) { refused=true; }
                    Expect(refused && ProfileFile.Load(path,local).Manual==52 && BackupAlone(path),
                        "locked destination survives failed export without leaving a temporary copy");
                }
            } finally { File.Delete(path); Directory.Delete(directory); }

            foreach (int failure in new[] { 0,1,2 }) {
                var stored=new Dictionary<string,object>();
                Action<string,object> put=(k,v)=>stored[k]=v;
                Prefs.Encode(local,put);
                bool published = false, failed = false, writeFailed=false;
                try {
                    ProfileFile.Commit(null,next,(value,publish)=>Prefs.SaveChanges(value,k=>stored[k],(k,v)=>{
                        put(k,v);
                        if (failure==1 && !writeFailed) { writeFailed=true; throw new IOException(); }
                    },publish:publish),delegate {
                        if (failure==2) throw new IOException();
                        published = true;
                    });
                } catch (IOException) { failed=true; }
                var expected=new Dictionary<string,object>();
                Prefs.Encode(failure==0 ? next : local,(k,v)=>expected[k]=v);
                Expect(failed==(failure!=0) && writeFailed==(failure==1) && published==(failure==0) && expected.All(p=>p.Value is string[] ?
                    ((string[])p.Value).SequenceEqual((string[])stored[p.Key]) : Object.Equals(p.Value,stored[p.Key])),
                    "profile rollback stage "+failure);
            }

            string release = UpdateCheck.Tag + "1.20.10";
            Expect(UpdateCheck.Parse(302,release) > new Version(1,9,99),"versions compare numerically");
            var stable = UpdateCheck.Parse(302,UpdateCheck.Tag + "2.0.0");
            var installed = new Version(2,0,0,1);
            Expect(!UpdateCheck.IsUpdate(new Version(1,6,0),installed,"2.0.0-preview.1"),"preview never offers a downgrade");
            Expect(UpdateCheck.IsUpdate(stable,installed,"2.0.0-preview.2"),"stable supersedes its own preview");
            Expect(UpdateCheck.FormatVersion("2.0.0-rc.1")=="2.0.0 RC1" &&
                UpdateCheck.FormatVersion("2.0.0-rc.2")=="2.0.0 RC2" &&
                UpdateCheck.FormatVersion("2.0.0-rc.3")=="2.0.0 RC3" &&
                UpdateCheck.FormatVersion("2.0.0-rc.4")=="2.0.0 RC4" &&
                UpdateCheck.FormatVersion("2.0.0-rc.12")=="2.0.0 RC12" &&
                UpdateCheck.FormatVersion("2.0.0")=="2.0.0","About identifies release candidates");
            Expect(UpdateCheck.IsUpdate(stable,installed,"2.0.0-rc.1") &&
                !UpdateCheck.IsUpdate(new Version(1,6,0),installed,"2.0.0-rc.1"),
                "offer the matching stable version to a release candidate without downgrading");
            Expect(UpdateCheck.FormatVersion("2.0.0-rc.6")=="2.0.0 RC6" &&
                UpdateCheck.IsUpdate(stable,new Version(2,0,0,19),"2.0.0-rc.6"),
                "the friendly RC6 name does not mask a stable update");
            Expect(UpdateCheck.DisplayVersion=="2.0.0" && !UpdateCheck.IsUpdate(stable),
                "stable installation never offers its own release again");
            Expect(UpdateCheck.IsUpdate(new Version(2,0,1)),
                "first stable patch supersedes the packaged file revision");
            Expect(UpdateCheck.IsUpdate(stable,new Version(1,6,0,0),"1.6.0"),
                "stable release upgrades the previous public version");
            Expect(!UpdateCheck.IsUpdate(stable,installed,"2.0.0"),"ignore the local file revision");
            Expect(UpdateCheck.IsUpdate(new Version(2,0,1),installed,"2.0.0"),"offer a later patch");
            Expect(!UpdateCheck.IsUpdate(new Version(1,6,0)),"installed build handles the current public release");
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
