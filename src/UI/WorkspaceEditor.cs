using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace LumaPair
{
    internal sealed partial class Interface
    {
        bool CanUseGroup(Workspace item)
        {
            return item!=null && item.Group && QuickAvailable && !view.RestoringAttached &&
                item.Screens.All(id=>view.Panels.Count(p=>p.Id==id)==1 && CanAdjust(view.Panels.Find(p=>p.Id==id)));
        }

        void ApplyGroup(Workspace item,string selected,HashSet<string> extra)
        {
            if (!CanUseGroup(item) || !item.Screens.Contains(selected)) return;
            extra.Clear();
            extra.UnionWith(item.Screens);
            extra.Remove(selected);
            c.SelectGroup(item);
            SetGroupLevel(selected,extra,item.Level);
        }

        internal void AddSavedGroups(ContextMenu menu,string selected,HashSet<string> extra,Action refresh)
        {
            bool first=true;
            foreach (var item in c.SavedWorkspaces(true).Where(w=>w.Screens.Contains(selected))) {
                if (first) menu.Items.Add(new Separator());
                first=false;
                var entry=new MenuItem { Header=item.Name+"  ·  "+item.Level+" %", IsEnabled=CanUseGroup(item) };
                entry.Click+=delegate {
                    if (!c.SavedWorkspaces(true).Contains(item)) return;
                    ApplyGroup(item,selected,extra);
                    refresh();
                };
                menu.Items.Add(entry);
            }
        }

        internal void EditWorkspaces(bool groups)
        {
            var dialog=new Window {
                Owner=Window, Icon=Window.Icon, FontFamily=Window.FontFamily, Language=Window.Language,
                FlowDirection=Window.FlowDirection, WindowStartupLocation=WindowStartupLocation.CenterOwner,
                Title=groups ? L.Text("Saved groups") : L.Text("Workspaces"), ShowInTaskbar=false,
                Width=Math.Min(525,SystemParameters.WorkArea.Width-16),
                Height=Math.Min(groups ? 545 : 675,SystemParameters.WorkArea.Height-16),
                MinHeight=285, MinWidth=345, UseLayoutRounding=true
            };
            Theme.StyleWindow(dialog);
            var editor=new WorkspaceEditor(this,groups,dialog.Close);
            dialog.Content=editor.Body;
            updates.Add(editor.Validate);
            try { dialog.ShowDialog(); }
            finally { updates.Remove(editor.Validate); }
        }

        // A draft stays bound to the screens shown when the editor opened.
        // Recheck the live inventory on every action, including after hotplug.
        internal sealed class WorkspaceEditor
        {
            readonly Interface ui;
            readonly Config c;
            readonly bool groups;
            readonly Action close;
            readonly List<Panel> inventory;
            readonly List<string> sources=new List<string>();
            readonly List<Workspace> entries;
            readonly StackPanel form=new StackPanel { Margin=new Thickness(20,16,20,6) };
            readonly StackPanel levelRow=new StackPanel();
            readonly TextBlock note=Text("",13,false), warning=Text("",13,false), number=Text("",14,true);
            readonly Button remove,restore;
            bool loading,confirm;
            Workspace current,draft;
            internal readonly DockPanel Body=new DockPanel { Background=Color("#FFFFFF") };
            internal readonly ComboBox Picker, Source;
            internal readonly TextBox Name;
            internal readonly Slider Level;
            internal readonly List<CheckBox> Members=new List<CheckBox>();
            internal readonly CheckBox Automatic;
            internal readonly Button Save,Apply;

            internal WorkspaceEditor(Interface ui,bool groups,Action close)
            {
                this.ui=ui;
                this.c=ui.c;
                this.groups=groups;
                this.close=close;
                inventory=ui.view==null ? new List<Panel>() : ui.view.Panels.ToList();
                entries=c.SavedWorkspaces(groups).ToList();
                var footer=new StackPanel();
                warning.TextWrapping=TextWrapping.Wrap;
                warning.Foreground=Color("#A45219");
                footer.Children.Add(warning);
                var bar=new WrapPanel { HorizontalAlignment=HorizontalAlignment.Right };
                var cancel=ButtonFor(L.Text("Cancel"),close);
                cancel.IsCancel=true;
                Save=ButtonFor(L.Text("Save"),()=>Commit(false));
                Apply=ButtonFor(L.Text("Save and apply"),()=>Commit(true));
                Apply.Foreground=Color("#9A3D0D"); Apply.Background=Color("#FFF0DC");
                foreach (var button in new[]{cancel,Save,Apply}) bar.Children.Add(button);
                footer.Children.Add(bar);
                var bottom=Row(footer,true,10);
                DockPanel.SetDock(bottom,Dock.Bottom);
                Body.Children.Add(bottom);
                var scroll=new ScrollViewer { Content=form,VerticalScrollBarVisibility=ScrollBarVisibility.Auto };
                Body.Children.Add(scroll);
                note.Text=groups ? L.Text("Select synced screens. Applying a group switches to manual control.") :
                    L.Text("A workspace applies only when the connected screens match exactly.");
                note.TextWrapping=TextWrapping.Wrap;
                note.Margin=new Thickness(0,0,0,12);
                form.Children.Add(note);
                Picker=Combo(groups ? L.Text("Saved groups") : L.Text("Workspaces"),scroll);
                string active=groups ? c.ActiveGroup : c.ActiveWorkspace;
                Picker.Items.Add("+  "+L.Text("New"));
                foreach (var entry in entries)
                    Picker.Items.Add((entry.Name==active ? "✓  " : "")+entry.Name+"  ·  "+entry.Screens.Count);
                form.Children.Add(Picker);
                var tools=new WrapPanel();
                restore=ButtonFor(L.Text("Use original settings"),delegate {
                    if (ui.view!=null && c.ChooseWorkspace(null,ui.view.Panels)) Finish();
                });
                if (!groups) tools.Children.Add(restore);
                remove=ButtonFor(L.Text("Delete"),delegate {
                    if (current==null) return;
                    if (!confirm) { confirm=true; remove.Content=L.Text("Confirm deletion"); return; }
                    c.RemoveWorkspace(current);
                    Finish();
                });
                tools.Children.Add(remove);
                form.Children.Add(tools);
                Heading(L.Text("Name"));
                Name=new TextBox { Style=(Style)ui.Window.FindResource(typeof(TextBox)), Padding=new Thickness(9,6,9,6),
                    MaxLength=Workspace.MaxName, FontSize=14 };
                AutomationProperties.SetName(Name,L.Text("Name"));
                form.Children.Add(Name);
                Automatic=Toggle(L.Text("Apply automatically"));
                if (!groups) form.Children.Add(Automatic);
                Source=Combo(L.Text("Brightness source"),scroll);
                if (!groups) {
                    Heading(L.Text("Brightness source"));
                    form.Children.Add(Source);
                    AddSource("manual",L.Text("Manual slider"));
                    AddSource("auto",L.Text("Built-in laptop display"));
                    AddSource(Config.Adaptive,L.Text("Last screen adjusted"));
                    foreach (var p in inventory) AddSource(p.Id,Label(p));
                }
                number.Margin=new Thickness(0,10,0,0);
                levelRow.Children.Add(number);
                Level=new Slider { Style=(Style)ui.Window.FindResource("Brightness"),Maximum=100,TickFrequency=1 };
                AutomationProperties.SetName(Level,groups ? L.Text("Individual brightness") : L.Text("Shared brightness"));
                var track=new Grid();
                track.Children.Add(new Border { Height=6,Margin=new Thickness(9,0,9,0),CornerRadius=new CornerRadius(3),
                    Background=Color("#E2E5F0") });
                track.Children.Add(Level);
                levelRow.Children.Add(track);
                form.Children.Add(levelRow);
                Heading(groups ? L.Text("Select screens") : L.Text("Brightness sync"));
                foreach (var p in inventory) {
                    var member=Toggle(Label(p));
                    Members.Add(member);
                    form.Children.Add(member);
                }
                Name.TextChanged+=delegate { Changed(); };
                Source.SelectionChanged+=delegate { Changed(); };
                Level.ValueChanged+=delegate { Changed(); };
                Picker.SelectionChanged+=delegate { Load(); };
                Picker.SelectedIndex=entries.FindIndex(item=>item.Name==active)+1;
            }

            string Label(Panel p)
            {
                return (inventory.IndexOf(p)+1)+"  ·  "+ui.DisplayName(p)+"  ·  "+L.Message(p.Connection);
            }
            void Heading(string label)
            {
                var head=Text(label,14,true);
                head.Margin=new Thickness(0,11,0,5);
                head.TextWrapping=TextWrapping.Wrap;
                form.Children.Add(head);
            }
            ComboBox Combo(string label,ScrollViewer scroll)
            {
                var box=new ComboBox { Style=(Style)ui.Window.FindResource(typeof(ComboBox)), MaxDropDownHeight=270 };
                AutomationProperties.SetName(box,label);
                box.PreviewMouseWheel+=(sender,e)=>{
                    if (box.IsDropDownOpen) return;
                    e.Handled=true;
                    scroll.ScrollToVerticalOffset(scroll.VerticalOffset-e.Delta*.4);
                };
                return box;
            }
            void AddSource(string id,string name) { sources.Add(id); Source.Items.Add(name); }
            CheckBox Toggle(string caption)
            {
                var label=Text(caption,14,false);
                label.TextWrapping=TextWrapping.Wrap;
                var box=new CheckBox { Content=label, Margin=new Thickness(1,8,0,2), VerticalContentAlignment=VerticalAlignment.Center };
                AutomationProperties.SetName(box,caption);
                box.Click+=delegate { Changed(); };
                return box;
            }
            Button ButtonFor(string label,Action action)
            {
                var button=new Button { Content=label, Style=(Style)ui.Window.FindResource(typeof(Button)),
                    Margin=new Thickness(0,4,7,0),Padding=new Thickness(10,6,10,6) };
                button.Click+=delegate { action(); };
                return button;
            }
            void Load()
            {
                loading=true;
                current=Picker.SelectedIndex>0 ? entries[Picker.SelectedIndex-1] : null;
                remove.Visibility=current==null ? Visibility.Collapsed : Visibility.Visible;
                Name.Text=current==null ? "" : current.Name;
                Automatic.IsChecked=current==null ? !entries.Any(x=>x.Automatic && x.Matches(inventory)) : current.Automatic;
                string source=c.Individual.Count>0 && c.BeforeIndividual!=null ? c.BeforeIndividual : c.Source;
                Source.SelectedIndex=sources.IndexOf(current==null ? source : current.Source);
                int shared=ui.CurrentLevel();
                Level.Value=current!=null ? current.Level : shared>=0 ? shared : c.Manual;
                for (int i=0;i<inventory.Count;++i)
                    Members[i].IsChecked=current==null ? c.Linked.Contains(inventory[i].Id) : current.Synced.Contains(inventory[i].Id);
                loading=false;
                Changed();
            }
            void Changed()
            {
                if (loading) return;
                confirm=false;
                remove.Content=L.Text("Delete");
                Validate();
            }

            internal void Validate()
            {
                if (loading) return;
                var live=ui.view;
                var ids=inventory.Select(p=>p.Id).ToArray();
                bool present=live!=null && ids.Length>0 && ids.Length<=Workspace.MaxScreens &&
                    ids.All(Config.ValidId) && ids.Distinct().Count()==ids.Length &&
                    live.Panels.Count==ids.Length && ids.All(id=>live.Panels.Count(p=>p.Id==id)==1);
                var checkedIds=new List<string>();
                for (int i=0;i<Members.Count;++i) {
                    bool adjustable=present && ui.CanAdjust(live.Panels.Find(p=>p.Id==ids[i]));
                    Members[i].IsEnabled=!groups || adjustable || Members[i].IsChecked==true;
                    if (Members[i].IsChecked==true) checkedIds.Add(ids[i]);
                }
                bool same=current==null || (groups ? !current.Screens.Except(ids).Any() : current.Matches(inventory));
                int n=(int)Math.Round(Level.Value);
                number.Text=(groups ? L.Text("Individual brightness") : L.Text("Shared brightness"))+"  ·  "+n+" %";
                string source=groups ? "group" : Source.SelectedIndex<0 ? null : sources[Source.SelectedIndex];
                levelRow.Visibility=groups || source=="manual" ? Visibility.Visible : Visibility.Collapsed;
                string name=Name.Text.Trim();
                draft=Workspace.Create(name,source,n,!groups && Automatic.IsChecked==true,
                    groups ? checkedIds.ToArray() : ids,checkedIds);
                bool noSource=source==null || (source=="auto" && inventory.Count(p=>p.BuiltIn)!=1) ||
                    (source==Config.Adaptive && checkedIds.Count==0);
                bool valid=present && same && !noSource && c.CanStoreWorkspace(current,draft);
                bool busy=live==null || live.Conflict || live.Dark || live.RestoringAttached || live.BlockKeys || !c.Enabled;
                restore.Visibility=c.ActiveWorkspace==null ? Visibility.Collapsed : Visibility.Visible;
                Save.IsEnabled=valid;
                Apply.IsEnabled=valid && !busy && (!groups || ui.CanUseGroup(draft));
                Save.Opacity=Save.IsEnabled ? 1 : .5;
                Apply.Opacity=Apply.IsEnabled ? 1 : .5;
                warning.Text=!present || !same ? L.Text("Screen disconnected or connection changed") :
                    noSource ? L.Text("Selected screen unavailable") :
                    groups && checkedIds.Count==0 ? L.Text("Select screens in the Sync column.") :
                    !Workspace.ValidName(name) ? "" :
                    !valid && !groups && Automatic.IsChecked==true && entries.Any(w=>w!=current && w.Automatic && w.Matches(inventory)) ?
                        L.Text("Only one automatic workspace per screen setup.") :
                    !valid ? L.Text("Choose a unique name. Maximum 16 entries.") :
                    !busy && !Apply.IsEnabled ? L.Text("Select screens in the Sync column.") : "";
                warning.Visibility=warning.Text.Length==0 ? Visibility.Collapsed : Visibility.Visible;
            }

            void Commit(bool apply)
            {
                Validate();
                if (!(apply ? Apply : Save).IsEnabled || !c.StoreWorkspace(current,draft)) return;
                if (apply && groups) {
                    ui.ApplyGroup(draft,draft.Screens[0],new HashSet<string>());
                    close();
                    return;
                }
                if (apply) c.ChooseWorkspace(draft,ui.view.Panels);
                Finish();
            }
            void Finish()
            {
                ui.rowKey=ui.choiceKey=null;
                if (ui.view!=null) ui.Render(ui.view);
                ui.save(false);
                close();
            }
        }
    }
}
