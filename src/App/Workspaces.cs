using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace LumaPair
{
    // Names are for presentation only. Match the entire Windows inventory by
    // display ID, independent of enumeration order, desktop layout or aliases.
    internal sealed class Workspace
    {
        internal const int MaxScreens = 16, MaxName = 32, MaxEntries = 16;
        internal readonly string Name, Source;
        internal readonly bool Automatic;
        internal readonly int Level;
        internal readonly IList<string> Screens, Synced;
        internal bool Group { get { return Source == "group"; } }

        Workspace(string name, string source, int level, bool automatic, string[] screens, string[] linked)
        {
            Name=name;
            Source=source;
            Automatic=automatic;
            Level=level;
            Screens=Array.AsReadOnly(screens);
            Synced=Array.AsReadOnly(linked);
        }

        internal static bool ValidName(string name)
        {
            if (String.IsNullOrWhiteSpace(name) || name.Length>MaxName || name!=name.Trim()) return false;
            for (int i=0;i<name.Length;++i) {
                char ch=name[i];
                if (Char.IsControl(ch) || ch=='\u2028' || ch=='\u2029') return false;
                if (Char.IsSurrogate(ch)) {
                    if (!Char.IsSurrogatePair(name,i)) return false;
                    ++i;
                }
            }
            return true;
        }

        internal static Workspace Create(string name,string source,int level,bool automatic,
            IEnumerable<string> displays,IEnumerable<string> linked)
        {
            if (!ValidName(name) || level<0 || level>100 || displays==null || linked==null) return null;
            var ids=displays.OrderBy(id=>id,StringComparer.Ordinal).ToArray();
            var targets=linked.OrderBy(id=>id,StringComparer.Ordinal).ToArray();
            if (ids.Length==0 || ids.Length>MaxScreens || !ids.All(Config.ValidId) ||
                ids.Distinct(StringComparer.OrdinalIgnoreCase).Count()!=ids.Length ||
                targets.Distinct().Count()!=targets.Length || targets.Except(ids).Any()) return null;
            if (source=="group") {
                if (automatic || !targets.SequenceEqual(ids)) return null;
            } else if (source!="auto" && source!="manual" && source!=Config.Adaptive &&
                !ids.Contains(source)) return null;
            return new Workspace(name,source,level,automatic,ids,targets);
        }

        internal bool Matches(IList<Panel> panels)
        {
            if (panels==null || panels.Count!=Screens.Count) return false;
            foreach (string id in Screens) {
                int count=0;
                for (int i=0;i<panels.Count;++i) if (panels[i].Id==id) ++count;
                if (count!=1) return false;
            }
            return true;
        }

        // The final field may contain separators. Each ID is stored once, with
        // its sync bit, keeping a whole record within the JSON reader's limit.
        internal string Encode()
        {
            return (Automatic ? "A|" : "M|")+Source+"|"+Level.ToString(CultureInfo.InvariantCulture)+"|"+
                String.Join(",",Screens.Select(id=>(Synced.Contains(id) ? "+" : "-")+id))+"|"+Name;
        }

        internal static Workspace Decode(string text)
        {
            if (String.IsNullOrEmpty(text) || text.Length>2048) return null;
            string[] parts=text.Split(new[]{'|'},5);
            int value;
            if (parts.Length!=5 || (parts[0]!="A" && parts[0]!="M") ||
                !Int32.TryParse(parts[2],NumberStyles.None,CultureInfo.InvariantCulture,out value)) return null;
            var screens=new List<string>();
            var linked=new List<string>();
            foreach (string item in parts[3].Split(',')) {
                if (item.Length!=65 || (item[0]!='+' && item[0]!='-')) return null;
                string id=item.Substring(1);
                screens.Add(id);
                if (item[0]=='+') linked.Add(id);
            }
            return Create(parts[4],parts[1],value,parts[0]=="A",screens,linked);
        }
    }

    internal sealed partial class Config
    {
        // Keep only the fields a workspace can override. Changes to the theme,
        // power rules, calibration and other settings survive a desk change.
        sealed class OriginalLevels
        {
            readonly string source,last,before;
            readonly int level;
            readonly string[] linked,held;
            readonly Dictionary<string,int> individual;
            readonly Workspace group;

            internal OriginalLevels(Config c)
            {
                source=c.Source; last=c.LastSource; before=c.BeforeIndividual; level=c.Manual;
                linked=c.Linked.ToArray();
                held=c.heldLevels.ToArray();
                individual=new Dictionary<string,int>(c.Individual);
                group=c.selectedGroup;
            }
            internal void Restore(Config c)
            {
                c.Source=source; c.LastSource=last; c.BeforeIndividual=before; c.Manual=level;
                c.Linked=new HashSet<string>(linked);
                c.Individual=new Dictionary<string,int>(individual);
                c.heldLevels=new List<string>(held);
                c.selectedGroup=group!=null && c.workspaces.Contains(group) ? group : null;
            }
        }

        List<Workspace> workspaces=new List<Workspace>();
        OriginalLevels original;
        Workspace activeWorkspace, overrideDesk, selectedGroup;
        enum Choice { Saved, Original }
        Choice choice;

        internal string ActiveWorkspace { get { return activeWorkspace==null ? null : activeWorkspace.Name; } }
        internal string ActiveGroup
        {
            get {
                return selectedGroup!=null && Source=="manual" &&
                    selectedGroup.Screens.All(id=>Linked.Contains(id) && Individual.ContainsKey(id))
                    ? selectedGroup.Name : null;
            }
        }

        internal IEnumerable<Workspace> SavedWorkspaces(bool groups)
        {
            return workspaces.Where(item=>item.Group==groups);
        }
        internal void CopyWorkspaces()
        {
            // Saved entries and the original snapshot are immutable.
            workspaces=new List<Workspace>(workspaces);
        }
        internal Config BaseProfile()
        {
            if (original==null) return this;
            var c=(Config)MemberwiseClone();
            original.Restore(c);
            c.original=null;
            c.activeWorkspace=c.overrideDesk=c.selectedGroup=null;
            return c;
        }
        internal string[] WriteWorkspaces()
        {
            return workspaces.Select(w=>w.Encode()).ToArray();
        }
        internal void ReadWorkspaces(string[] values)
        {
            LeaveWorkspace();
            overrideDesk=selectedGroup=null;
            workspaces.Clear();
            if (values==null) return;
            foreach (string record in values) StoreWorkspace(null,Workspace.Decode(record));
        }

        internal bool CanStoreWorkspace(Workspace old,Workspace item)
        {
            if (item==null || (old!=null && (old.Group!=item.Group || !workspaces.Contains(old)))) return false;
            int count=0;
            foreach (var entry in workspaces) {
                if (entry==old || entry.Group!=item.Group) continue;
                if (String.Equals(entry.Name,item.Name,StringComparison.OrdinalIgnoreCase) ||
                    (entry.Automatic && item.Automatic && entry.Screens.SequenceEqual(item.Screens))) return false;
                ++count;
            }
            return count<Workspace.MaxEntries;
        }

        internal bool StoreWorkspace(Workspace old,Workspace item)
        {
            if (!CanStoreWorkspace(old,item)) return false;
            if (old==null) workspaces.Add(item);
            else {
                workspaces[workspaces.IndexOf(old)]=item;
                if (old==selectedGroup) selectedGroup=null;
                if (old==overrideDesk) overrideDesk=old.Screens.SequenceEqual(item.Screens) ? item : null;
                if (old==activeWorkspace) LeaveWorkspace();
            }
            return true;
        }

        internal void RemoveWorkspace(Workspace item)
        {
            if (!workspaces.Remove(item)) return;
            if (item==activeWorkspace) LeaveWorkspace();
            if (item==overrideDesk) overrideDesk=null;
            if (item==selectedGroup) selectedGroup=null;
        }

        void LeaveWorkspace()
        {
            if (original!=null) {
                original.Restore(this);
                original=null;
            }
            activeWorkspace=null;
        }
        Workspace MatchDesk(IList<Panel> panels)
        {
            if (overrideDesk!=null && overrideDesk.Matches(panels)) return choice==Choice.Original ? null : overrideDesk;
            foreach (var item in workspaces)
                if (item.Automatic && item.Matches(panels)) return item;
            return null;
        }
        internal bool WorkspaceChanged(IList<Panel> panels)
        {
            return (overrideDesk!=null && !overrideDesk.Matches(panels)) || MatchDesk(panels)!=activeWorkspace;
        }
        internal bool SwitchWorkspace(IList<Panel> panels)
        {
            // A shared adjustment or Restore source ends group editing. A
            // later temporary selection must not edit the old saved record.
            if (selectedGroup!=null && ActiveGroup==null) selectedGroup=null;
            bool expired=overrideDesk!=null && !overrideDesk.Matches(panels);
            if (expired) overrideDesk=null;
            var next=MatchDesk(panels);
            if (next==activeWorkspace) return expired;
            LeaveWorkspace();
            if (next==null) return true;
            original=new OriginalLevels(this);
            activeWorkspace=next;
            selectedGroup=null;
            ClearIndividual();
            if (next.Source=="manual" && Source!="manual") LastSource=Source;
            Source=next.Source;
            Manual=next.Level;
            Linked=new HashSet<string>(next.Synced);
            return true;
        }

        // Manual choices apply only for this exact inventory, until it changes.
        internal bool ChooseWorkspace(Workspace item,IList<Panel> panels)
        {
            if (item==null) {
                if (activeWorkspace==null) return false;
                overrideDesk=activeWorkspace;
                choice=Choice.Original;
            } else {
                if (item.Group || !workspaces.Contains(item) || !item.Matches(panels)) return false;
                overrideDesk=item;
                choice=Choice.Saved;
            }
            LeaveWorkspace();
            SwitchWorkspace(panels);
            return true;
        }

        internal void SelectGroup(Workspace item)
        {
            selectedGroup=item!=null && item.Group && workspaces.Contains(item) ? item : null;
        }
        internal void RememberGroup(string id,HashSet<string> group,int level)
        {
            var item=selectedGroup;
            if (item==null) return;
            if (group==null || !item.Screens.Contains(id) || !item.Screens.All(member=>
                Linked.Contains(member) && Individual.ContainsKey(member) && (member==id || group.Contains(member))) ||
                group.Any(member=>!item.Screens.Contains(member))) {
                selectedGroup=null;
                return;
            }
            level=Math.Max(0,Math.Min(100,level));
            if (item.Level==level) return;
            var next=Workspace.Create(item.Name,"group",level,false,item.Screens,item.Screens);
            if (StoreWorkspace(item,next)) selectedGroup=next;
        }
    }
}
