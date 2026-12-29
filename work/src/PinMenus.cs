using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

// These changes are confined to Kaplya's own saved preferences. No Windows
// shortcuts are deleted or created and no underlying taskbar is modified.
static partial class BarShortcuts
{
    const string PackagePrefix=@"shell:AppsFolder\";
    public static bool IsPackagedEntry(string path){
        return !string.IsNullOrEmpty(path)&&path.StartsWith(PackagePrefix,StringComparison.OrdinalIgnoreCase)
            &&PackageId(path.Substring(PackagePrefix.Length));
    }
    public static Entry PinEntry(string path){
        try{
            if(IsPackagedEntry(path)){
                var packaged=FromShell(path,true);
                if(packaged!=null)packaged.Key=path.Substring(PackagePrefix.Length);
                return packaged;
            }
            if(!Prefs.Allowed(path))return null;
            if(Path.GetExtension(path).Equals(".lnk",StringComparison.OrdinalIgnoreCase)){
                var entry=FromShell(path,false)??new Entry(path);
                entry.Key=TargetKey(path);
                if(entry.Icon==null)entry.Icon=Native.FileIcon(path);
                return entry;
            }
            var app=new Entry(path){Key=Path.GetFileNameWithoutExtension(path),Icon=Native.FileIcon(path)};
            try{
                string title=FileVersionInfo.GetVersionInfo(path).FileDescription;
                if(!string.IsNullOrWhiteSpace(title))app.Name=title.Trim();
            }catch{}
            return app;
        }catch{return null;}
    }
    public static Entry PinFromWindow(TaskItem task){
        if(task==null)return null;
        try{
            string key=Native.ExplorerFolderClass(task.ClassName)?"explorer":String.IsNullOrWhiteSpace(task.Key)?ProcessKey(task.Pid):task.Key;
            if(Native.ExplorerFolderClass(task.ClassName))return PinEntry(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),"explorer.exe"));
            if(PackageId(key)){
                var app=PinEntry(PackagePrefix+key);
                if(app!=null)return app;
            }
            using(var process=Process.GetProcessById(task.Pid)){
                string name=process.ProcessName;
                // Pin an actual program, not a generic shell frame or runtime broker.
                if(new[]{"ApplicationFrameHost","RuntimeBroker","ShellExperienceHost","StartMenuExperienceHost"}.Contains(name,StringComparer.OrdinalIgnoreCase))return null;
                // Never pin explorer.exe merely because a shell-owned, non-folder window shares its process.
                if(name.Equals("explorer",StringComparison.OrdinalIgnoreCase))return null;
                string path=process.MainModule.FileName;
                var entry=PinEntry(path);
                if(entry!=null){
                    if(!string.IsNullOrEmpty(key))entry.Key=key;
                    if(entry.Icon==null)entry.Icon=task.Icon;
                }
                return entry;
            }
        }catch{return null;}
    }
}

partial class Dock
{
    bool pinMenuOpen;
    GlassWindow currentPinWindow;
    bool SamePinPath(Entry a,Entry b){
        return a!=null&&b!=null&&String.Equals(a.Path,b.Path,StringComparison.OrdinalIgnoreCase);
    }
    static bool ExplorerKey(string key){return new[]{"explorer","explorer.exe","Windows.Explorer","Microsoft.Windows.Explorer"}.Contains(key,StringComparer.OrdinalIgnoreCase);}
    bool IsExplorerEntry(Entry e){return e!=null&&(String.Equals(e.Path,explorer,StringComparison.OrdinalIgnoreCase)||ExplorerKey(e.Key));}
    static bool WindowsSettingsKey(string key){
        return !String.IsNullOrWhiteSpace(key)&&(new[]{"systemsettings","systemsettings.exe","windows-settings","windows.immersivecontrolpanel","ms-settings:"}.Contains(key,StringComparer.OrdinalIgnoreCase)||key.StartsWith("windows.immersivecontrolpanel_",StringComparison.OrdinalIgnoreCase));
    }
    bool IsWindowsSettingsEntry(Entry e){
        return e!=null&&(WindowsSettingsKey(e.Key)||String.Equals(e.Path,Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),"ImmersiveControlPanel","SystemSettings.exe"),StringComparison.OrdinalIgnoreCase));
    }
    Entry WindowsSettingsEntry(){
        string path=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),"ImmersiveControlPanel","SystemSettings.exe");
        return new Entry(path){Name=Art.L("Настройки"),Key="windows-settings"};
    }
    string DockPinKey(Entry e){
        if(IsExplorerEntry(e))return "explorer";
        if(IsWindowsSettingsEntry(e))return "windows-settings";
        return String.IsNullOrWhiteSpace(e.Key)?"path:"+(e.Path??""):e.Key;
    }
    static string DockTaskKey(TaskItem t){
        if(Native.ExplorerFolderClass(t.ClassName)||ExplorerKey(t.Key))return "explorer";
        if(WindowsSettingsKey(t.Key)||(String.Equals(t.ClassName,"ApplicationFrameWindow",StringComparison.Ordinal)&&String.Equals(t.Key,"ApplicationFrameHost",StringComparison.OrdinalIgnoreCase)&&new[]{"Settings","Параметры","Настройки"}.Contains(t.Title,StringComparer.OrdinalIgnoreCase)))return "windows-settings";
        return String.IsNullOrWhiteSpace(t.Key)?"pid:"+t.Pid:t.Key;
    }
    bool SamePinApp(Entry a,Entry b){return a!=null&&b!=null&&(SamePinPath(a,b)||String.Equals(DockPinKey(a),DockPinKey(b),StringComparison.OrdinalIgnoreCase));}
    bool DefaultExplorerVisible(){
        return !pref.HiddenImports.Contains(explorer)&&!shortcuts.Concat(pref.Pins).Any(IsExplorerEntry);
    }
    Entry DefaultExplorerEntry(){return new Entry(explorer){Name=Art.L("Проводник"),Key="explorer"};}
    System.Collections.Generic.List<Entry> MenuPinnedEntries(){
        // The canonical explorer.exe marker remains authoritative even if Windows re-imports its shortcut later.
        var imports=shortcuts.Where(x=>!pref.HiddenImports.Contains(x.Path)&&(!IsExplorerEntry(x)||!pref.HiddenImports.Contains(explorer)));
        var list=imports.Concat(pref.Pins).GroupBy(DockPinKey,StringComparer.OrdinalIgnoreCase).Select(g=>g.First()).ToList();
        if(DefaultExplorerVisible())list.Insert(0,DefaultExplorerEntry());
        return list.OrderBy(x=>{int n=pref.PinOrder.FindIndex(p=>String.Equals(p,x.Path,StringComparison.OrdinalIgnoreCase));return n<0?Int32.MaxValue:n;}).ToList();
    }
    bool PinIsVisible(Entry e){return e!=null&&MenuPinnedEntries().Any(p=>SamePinApp(p,e));}
    bool UnhideImportedPin(Entry e){
        if(IsExplorerEntry(e)){
            pref.HiddenImports.Remove(explorer);
            foreach(var p in shortcuts.Where(IsExplorerEntry))pref.HiddenImports.Remove(p.Path);
            return true; // default Explorer or its re-enabled imported pin is always available
        }
        var imported=shortcuts.Where(p=>SamePinApp(p,e)).ToList();
        foreach(var p in imported)pref.HiddenImports.Remove(p.Path);
        return imported.Count>0;
    }
    Entry PinForWindow(TaskItem task){
        if(task==null)return null;
        string key=DockTaskKey(task);
        var matches=shortcuts.Concat(pref.Pins).Where(p=>String.Equals(DockPinKey(p),key,StringComparison.OrdinalIgnoreCase)).ToList();
        var existing=matches.FirstOrDefault(PinIsVisible)??matches.FirstOrDefault();
        if(existing!=null)return existing;
        if(key=="explorer")return DefaultExplorerEntry();
        if(key=="windows-settings")return WindowsSettingsEntry();
        var detected=BarShortcuts.PinFromWindow(task);
        if(detected==null)return null;
        var exact=shortcuts.Concat(pref.Pins).FirstOrDefault(p=>SamePinApp(p,detected));
        return exact??detected;
    }
    // Temporary tiles don't persist a pin and never launch a stale process path. Cache only the metadata for an existing group.
    readonly System.Collections.Generic.Dictionary<string,Tuple<int,Entry>> runningDockEntries=new System.Collections.Generic.Dictionary<string,Tuple<int,Entry>>(StringComparer.OrdinalIgnoreCase);
    Entry RunningDockEntry(string key,TaskItem task){
        if(key=="explorer")return DefaultExplorerEntry();
        if(key=="windows-settings")return WindowsSettingsEntry();
        var matched=shortcuts.Concat(pref.Pins).FirstOrDefault(p=>String.Equals(DockPinKey(p),key,StringComparison.OrdinalIgnoreCase));
        if(matched!=null)return matched;
        Tuple<int,Entry> cached;
        if(runningDockEntries.TryGetValue(key,out cached)&&cached.Item1==task.Pid)return cached.Item2;
        if(runningDockEntries.Count>128)runningDockEntries.Clear();
        var entry=BarShortcuts.PinFromWindow(task)??new Entry(""){Key=task.Key,Name=String.IsNullOrWhiteSpace(task.Key)?task.Title:task.Key,Icon=task.Icon};
        if(String.IsNullOrWhiteSpace(entry.Name))entry.Name=task.Title;
        runningDockEntries[key]=Tuple.Create(task.Pid,entry);return entry;
    }
    void ToggleKaplyaPin(Entry e){
        if(e==null)return;
        if(PinIsVisible(e)){
            // An imported Windows pin is hidden ONLY inside Kaplya.
            foreach(var imported in shortcuts.Where(p=>SamePinApp(p,e)))pref.HiddenImports.Add(imported.Path);
            pref.Pins.RemoveAll(p=>SamePinApp(p,e));
            if(IsExplorerEntry(e))pref.HiddenImports.Add(explorer);
        }else{
            if(!UnhideImportedPin(e)){
                if(pref.Pins.Count>=10){
                    MessageBox.Show(Art.L("Достигнут лимит: 10 собственных закрепленных приложений. Сначала убери одно из них."),"Капля");
                    return;
                }
                if(!Prefs.Allowed(e.Path)){
                    MessageBox.Show(Art.L("Не удалось определить запускаемый ярлык приложения."),"Капля");
                    return;
                }
                if(!pref.Pins.Any(p=>SamePinApp(p,e)))pref.Pins.Add(e);
            }
        }
        pref.Save();
        Build();
        if(panel!=null&&page=="overflow"&&overflow!=null)DrawOverflow(); else if(panel!=null&&page=="home")Open("home",true);
    }
    void PinContextMenu(Button button,Func<Entry> resolve)
    {
        button.PreviewMouseRightButtonUp+=(sender,args)=>{
            args.Handled=true;
            Entry entry=null;
            try{entry=resolve();}catch{}
            if(currentPinWindow!=null){var old=currentPinWindow;currentPinWindow=null;old.Close();}
            GlassWindow popup=null;
            try{
                bool pinned=PinIsVisible(entry);
                string label=entry==null?Art.L("Не удалось определить ярлык"):pinned?Art.L("Убрать из панели задач"):Art.L("Закрепить на панели задач жидкого стекла");
                double w=entry==null?310:pinned?255:365,h=50;
                // The exact same glass renderer, palette, blur, highlights and
                // water effects as the four islands, with a fully pill-shaped rim.
                popup=new GlassWindow(false,pref.Shade){Owner=panel??this,ShowActivated=true,Waves=pref.WaterOn};
                var menu=popup;
                menu.Title=Art.L("Капля · Ярлык");
                menu.Configure(w,h,h/2,pref.Shade,pref.Motion);
                var row=Art.Row();row.HorizontalAlignment=HorizontalAlignment.Center;
                var icon=Art.Glyph(pinned?"\uE77A":"\uE718",17,"DDF8FF");
                icon.Margin=new Thickness(0,0,10,0);
                row.Children.Add(icon);
                row.Children.Add(Art.Txt(label,13,"F7FCFF",true));
                var action=Art.Btn(row,label,w-12,h-10,()=>{
                    menu.Close();
                    ToggleKaplyaPin(entry);
                },pref.Motion,false);
                action.IsEnabled=entry!=null;
                action.HorizontalAlignment=HorizontalAlignment.Center;
                action.VerticalAlignment=VerticalAlignment.Center;
                menu.Body.Children.Add(action);

                Point a=button.PointToScreen(new Point(0,0));
                Point b=button.PointToScreen(new Point(button.ActualWidth,button.ActualHeight));
                var work=System.Windows.Forms.Screen.FromPoint(new System.Drawing.Point((int)a.X,(int)a.Y)).WorkingArea;
                double scale=Scale>0?Scale:1;
                double left,top;
                if(panel==null){
                    left=(a.X+b.X)/(2*scale)-w/2;
                    top=pref.Top?b.Y/scale+8:a.Y/scale-h-8;
                }else{
                    left=b.X/scale+8;
                    if(left+w>work.Right/scale-6)left=a.X/scale-w-8;
                    top=(a.Y+b.Y)/(2*scale)-h/2;
                }
                menu.Left=Math.Max(work.Left/scale+6,Math.Min(work.Right/scale-w-6,left));
                menu.Top=Math.Max(work.Top/scale+6,Math.Min(work.Bottom/scale-h-6,top));
                menu.PreviewKeyDown+=(s,e)=>{if(e.Key==System.Windows.Input.Key.Escape){e.Handled=true;menu.Close();}};
                menu.Deactivated+=(s,e)=>{if(currentPinWindow==menu)menu.Dispatcher.BeginInvoke(new Action(()=>{
                    if(currentPinWindow==menu&&!menu.IsActive)menu.Close();
                }));};
                menu.Closed+=(s,e)=>{
                    if(currentPinWindow==menu){currentPinWindow=null;pinMenuOpen=false;Later();}
                };
                currentPinWindow=menu;
                pinMenuOpen=true;
                menu.Show();
                menu.Activate();
            }catch(Exception err){
                if(currentPinWindow==popup){currentPinWindow=null;pinMenuOpen=false;}
                if(popup!=null&&popup.IsVisible)popup.Close();
                Debug.WriteLine("Kaplya glass menu: "+err.Message);
            }
        };
    }
}

