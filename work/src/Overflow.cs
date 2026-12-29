using System;
using System.Linq;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Interop;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Collections.Generic;
using UIA=System.Windows.Automation;
using static Art;

// Read-only sources. Never edit the user's taskbar or invoke its buttons.
static partial class BarShortcuts {
#if CHECK
public static void Inspect()
{
    var root = UIA.AutomationElement.FromHandle(FindWindow("Shell_TrayWnd", null));
    var all = root.FindAll(UIA.TreeScope.Descendants, UIA.Condition.TrueCondition)
                  .Cast<UIA.AutomationElement>();
    foreach (var e in all)
    {
        string cn = e.Current.ClassName ?? "";
        string aid = e.Current.AutomationId ?? "";
        if (cn.Contains("TaskList") || aid.StartsWith("Appid:"))
        {
            string info = $"{e.Current.ClassName} | {e.Current.AutomationId} | X={e.Current.BoundingRectangle.Left}";
            if (aid.Contains(":\\"))
            {
                var parts = aid.Split(new[] { "\\" }, StringSplitOptions.RemoveEmptyEntries);
                info += $" | {parts.Last()}";
            }
            Console.WriteLine(info);
        }
    }
}
#endif
    [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern IntPtr FindWindow(string c,string title);
    [DllImport("user32.dll")]static extern IntPtr GetShellWindow();
    [DllImport("user32.dll")]static extern uint GetWindowThreadProcessId(IntPtr h,out int pid);
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode)]static extern int GetApplicationUserModelId(IntPtr process,ref int length,StringBuilder id);
    [DllImport("shell32.dll",CharSet=CharSet.Unicode)]static extern int SHParseDisplayName(string name,IntPtr context,out IntPtr pidl,uint attr,IntPtr flags);
    [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]struct Info{
        public IntPtr icon;public int index;public uint attributes;
        [MarshalAs(UnmanagedType.ByValTStr,SizeConst=260)]public string name;
        [MarshalAs(UnmanagedType.ByValTStr,SizeConst=80)]public string type;
    }
    [DllImport("shell32.dll",CharSet=CharSet.Unicode)]static extern IntPtr SHGetFileInfo(IntPtr pidl,uint attr,ref Info info,uint size,uint flags);
    [DllImport("user32.dll")]static extern bool DestroyIcon(IntPtr icon);
    public static string ProcessKey(int pid){
        try{
            using(var process=Process.GetProcessById(pid)){
                string name=process.ProcessName;
                try{
                    int len=260;var id=new StringBuilder(len);
                    if(GetApplicationUserModelId(process.Handle,ref len,id)==0&&id.Length>0)return id.ToString();
                }catch{}
                return name;
            }
        }catch{return "";}
    }
    static Entry FromShell(string path,bool packaged){
        IntPtr item=IntPtr.Zero;var info=new Info();
        try{
            if(SHParseDisplayName(path,IntPtr.Zero,out item,0,IntPtr.Zero)!=0||item==IntPtr.Zero)return null;
            if(SHGetFileInfo(item,0,ref info,(uint)Marshal.SizeOf(info),0x8|0x100|0x200)==IntPtr.Zero)return null;
            var entry=new Entry(path);
            if(packaged)entry.Name=info.name;
            if(info.icon!=IntPtr.Zero){
                var icon=Imaging.CreateBitmapSourceFromHIcon(info.icon,Int32Rect.Empty,BitmapSizeOptions.FromEmptyOptions());
                icon.Freeze();entry.Icon=icon;
            }
            return entry;
        }catch{return null;}
        finally{
            if(info.icon!=IntPtr.Zero)DestroyIcon(info.icon);
            if(item!=IntPtr.Zero)Marshal.FreeCoTaskMem(item);
        }
    }
    static string TargetKey(string path){
        object shell=null,link=null;
        try{
            shell=Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
            link=shell.GetType().InvokeMember("CreateShortcut",System.Reflection.BindingFlags.InvokeMethod,null,shell,new object[]{path});
            string target=link.GetType().InvokeMember("TargetPath",System.Reflection.BindingFlags.GetProperty,null,link,null) as string;
            if(!String.IsNullOrWhiteSpace(target)&&target.EndsWith(".exe",StringComparison.OrdinalIgnoreCase))return Path.GetFileNameWithoutExtension(target);
        }catch{}
        finally{
            if(link!=null&&Marshal.IsComObject(link))Marshal.ReleaseComObject(link);
            if(shell!=null&&Marshal.IsComObject(shell))Marshal.ReleaseComObject(shell);
        }
        return Path.GetFileNameWithoutExtension(path);
    }
    public static bool PackageId(string id){
        return id!=null&&id.Length<160&&System.Text.RegularExpressions.Regex.IsMatch(id,@"\A[A-Za-z0-9.-]+_[A-Za-z0-9]+![A-Za-z0-9._-]+\z");
    }
static void AddPackaged(List<Entry> list)
{
    var tray = UIA.AutomationElement.FromHandle(
        FindWindow("Shell_TrayWnd", null));
    if (tray == null) return;
    var buttons = tray.FindAll(
        UIA.TreeScope.Descendants,
        new UIA.PropertyCondition(
            UIA.AutomationElement.ClassNameProperty,
            "Taskbar.TaskListButtonAutomationPeer"))
        .Cast<UIA.AutomationElement>()
        .OrderBy(b => b.Current.BoundingRectangle.Left);
    var ordered = new List<Entry>();
    foreach (var btn in buttons)
{
    string id = btn.Current.AutomationId;
    if (!id.StartsWith("Appid:")) continue;
    id = id.Substring(6).Trim();
    Entry e = null;
    if (PackageId(id))
    {
        e = FromShell(Path.Combine("shell:AppsFolder", id), true);
        if (e != null) e.Key = id;
    }
    else if (id.StartsWith("blender."))
    {
        try
        {
            string dir = Path.GetDirectoryName(Path.GetDirectoryName(list[0].Path));
            string file = Directory.GetFiles(
                Path.Combine(dir, "ImplicitAppShortcuts"),
                "Blender*.lnk",
                SearchOption.AllDirectories).FirstOrDefault();
            if (file != null)
            {
                e = FromShell(file, false);
                if (e != null) e.Key = "blender";
            }
        }
        catch { }
    }
    else
    {
        string[] keys  = { "Windows.Explorer", "MSEdge", "CapCut", "GogCom", "Bandicam", "Discord", "EpicGamesLauncher", "Happ", "Cloudflare" };
        string[] names = { "File Explorer", "Edge", "CapCut", "GOG", "Bandicam", "Discord", "Epic Games", "Happ", "Cloudflare" };
        for (int i = 0; i < keys.Length; i++)
        {
            if (id.IndexOf(keys[i], StringComparison.OrdinalIgnoreCase) >= 0)
            {
                e = list.FirstOrDefault(x => x.Name.IndexOf(names[i], StringComparison.OrdinalIgnoreCase) >= 0);
                break;
            }
        }
    }
    if (e != null && !ordered.Any(x => x.Path == e.Path)) ordered.Add(e);
}
    foreach (var e in list)
        if (!ordered.Any(x => x.Key == e.Key)) ordered.Add(e);
    list.Clear();
    list.AddRange(ordered);
}
    public static List<Entry> Read(){
        var list=new List<Entry>();
        var root=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),@"Microsoft\Internet Explorer\Quick Launch\User Pinned\TaskBar");
        try{
            foreach(var path in Directory.EnumerateFiles(root,"*.lnk").Take(100)){
                if(!Prefs.Allowed(path)||(File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0)continue;
                var entry=FromShell(path,false)??new Entry(path);
                entry.Key=TargetKey(path);
                list.Add(entry);
            }
        }catch(IOException){}catch(UnauthorizedAccessException){}
        try{AddPackaged(list);}catch(Exception){}
        return list;
    }
    internal static List<Entry> Missing(IEnumerable<Entry> pins,IEnumerable<Entry> shortcuts,IEnumerable<TaskItem> tasks){
        var seen=new HashSet<string>(new[]{"explorer","File Explorer","Проводник","Kaplya","Капля"},StringComparer.OrdinalIgnoreCase);
        foreach(var t in tasks)if(!String.IsNullOrWhiteSpace(t.Key))seen.Add(t.Key);
        foreach(var p in pins){seen.Add(p.Name);if(!String.IsNullOrWhiteSpace(p.Key))seen.Add(p.Key);}
        var result=new List<Entry>();
        foreach(var p in shortcuts){
            if(seen.Contains(p.Name)||!String.IsNullOrEmpty(p.Key)&&seen.Contains(p.Key))continue;
            result.Add(p);seen.Add(p.Name);
            if(!String.IsNullOrEmpty(p.Key))seen.Add(p.Key);
        }
        return result;
    }
}

partial class Dock {
void ApplyIslandLayout(){
    Surface.Clip=null;
    foreach(var old in Surface.Children.OfType<System.Windows.Shapes.Path>().ToArray())Surface.Children.Remove(old);
    if(!Flexible)return;
    // The base glass already has rounded ends. A single clip also keeps
    // animated highlights inside the dock without drawing a second rim.
    if(pref.UnifiedIslands){
        Surface.Clip=new RectangleGeometry(new Rect(0,0,Width,Height),Height/2,Height/2);
        return;
    }
    if(Width<450)return;
    double radius=Height/2,last=0;var g=new GeometryGroup();
    Action<double,double> part=(l,r)=>{if(r-l>1)g.Children.Add(new RectangleGeometry(new Rect(l,0,r-l,Height),radius,radius));};
    foreach(double cut in islandCuts){
        if(cut<=last+8||cut>=Width-8)continue;
        part(last,cut-4);last=cut+4;
    }
    part(last,Width);
    Surface.Clip=g;
    Surface.Children.Add(new System.Windows.Shapes.Path{Data=g,Stretch=Stretch.None,IsHitTestVisible=false,Stroke=Grad(90,"CAFFFFFF","28FFFFFF","92D4CAFF"),StrokeThickness=2});
}void HomeGrid()
{
    

    content.Add(Option(Art.L("Поиск приложений и окон"), "\uE721", 372, () => Open("search")));

    Label(Art.L("С панели задач"));

    var grid = new System.Windows.Controls.Primitives.UniformGrid { Columns = 4 };

    foreach (var pin in MenuPinnedEntries())
    {
        var stack = new StackPanel();
        stack.Children.Add(pin.Icon == null ? (UIElement)Glyph("\uECAA", 26) : Pic(pin.Icon, 28));
        var title = Txt(pin.Name, 11);
        title.TextAlignment = TextAlignment.Center;
        title.Width = 84;
        title.Margin = new Thickness(0, 5, 0, 0);
        stack.Children.Add(title);
        var appButton=Btn(stack,pin.Name,93,68,()=>Run(pin.Path),pref.Motion);
        grid.Children.Add(appButton);
        PinContextMenu(appButton,()=>pin);
    }

    content.Add(grid);

    Label(Art.L("Быстрые настройки"));

    var row1 = Row();
    row1.Add(Option("Wi-Fi", "", 186, () => Run("ms-settings:network-wifi")));
    row1.Add(Option("Bluetooth", "", 186, () => Run("ms-settings:bluetooth")));
    content.Add(row1);

    var row2 = Row();
    row2.Add(Option(Art.L("Звук"), "", 186, () => Run("ms-settings:sound")));
    row2.Add(Option(Art.L("Экран"), "", 186, () => Run("ms-settings:display")));
    content.Add(row2);

    var row3 = Row();
    row3.Add(Option(Art.L("Все окна"), "", 186, () => Open("windows")));
    row3.Add(Option(Art.L("Закрепить"), "", 186, () => Browse()));
    content.Add(row3);

    
}
    int visiblePins,visibleTasks;
    bool readingBar,loadedBar;
    List<Entry> shortcuts=new List<Entry>();
    async void ReadBar(){
 if (readingBar || closing || (loadedBar && pref.ReplaceBar && session.Started)) return;
 readingBar=true;
 try{
 var fresh=await System.Threading.Tasks.Task.Run(BarShortcuts.Read);
 if(closing)return;
 shortcuts=fresh;loadedBar=true;Build();
 #if !CHECK
 if(!closing&&pref.ReplaceBar&&!session.Started)SetReplacement(true);
 #endif
 }catch{
 #if !CHECK
 if(!closing&&pref.ReplaceBar&&!session.Started)SetReplacement(true);
 #endif
 }finally{readingBar=false;}
 if(!closing&&page=="overflow"&&panel!=null)DrawOverflow();
 if(page=="home"&&panel!=null)refreshHome?.Invoke();
}
    StackPanel overflow;
    void DrawOverflow(){
        overflow.Children.Clear();
        int n=0;
        void Group(string title,int count){
            var line=overflow.Add(Row());line.Margin=new Thickness(6,6,0,6);
            line.Add(Txt(title,13,"D9F6FF",true));
            line.Add(Txt(count.ToString(),12,"92DAEE",true)).Margin=new Thickness(8,0,0,0);
        }
        void Link(string title,ImageSource icon,Action click,bool live=false,Entry imported=null,TaskItem running=null){
            var row=new DockPanel{Margin=new Thickness(12,0,12,0)};
            var box=row.Add(new Grid{Width=28,Height=28});
            box.Add(icon==null?(UIElement)Glyph(live?"\uE7C4":"\uECAA",21):Pic(icon,25));
            var end=row.Add(live?(UIElement)Round(3,B("8AF8FF")):Glyph("\uE8A7",12,"B6DDEC"));
            if(live){end.SetValue(WidthProperty,6.0);end.SetValue(HeightProperty,6.0);}
            DockPanel.SetDock(end,System.Windows.Controls.Dock.Right);
            row.Add(Txt(title,14)).Margin=new Thickness(13,0,10,0);
            var link = Btn(row, title, W, 44, click, pref.Motion);
if(running!=null)PinContextMenu(link,()=>PinForWindow(running));
else if(imported!=null)ImportMenu(link,imported);
overflow.Add(link); n++;
        }
        var windows=tasks.Where(t=>!taskButtons.ContainsKey(t.Handle)).ToList();
        if(windows.Count>0){
            Group(Art.L("Открытые окна"),windows.Count);
            foreach(var task in windows)Link(task.Title,task.Icon,()=>Switch(task),true,null,task);
        }
        var runningKeys=new HashSet<string>(tasks.Select(DockTaskKey),StringComparer.OrdinalIgnoreCase);
        var hiddenPins=MenuPinnedEntries().Where(p=>!visibleDockPins.Contains(p.Path)&&!runningKeys.Contains(DockPinKey(p))).ToList();
        if(hiddenPins.Count>0){
            Group(Art.L("Закреплено в «Капле»"),hiddenPins.Count);
            foreach(var pin in hiddenPins)Link(pin.Name,pin.Icon,()=>Run(pin.Path),false,pin);
        }
        var extra=shortcuts.Where(item=>(pref.HiddenImports.Contains(item.Path)||(IsExplorerEntry(item)&&pref.HiddenImports.Contains(explorer)))&&!PinIsVisible(item)&&!runningKeys.Contains(DockPinKey(item))).GroupBy(DockPinKey,StringComparer.OrdinalIgnoreCase).Select(g=>g.First()).ToList();
        if(extra.Count>0){
            Group(Art.L("С панели задач Windows"),extra.Count);
            foreach(var pin in extra)Link(pin.Name,pin.Icon,()=>Run(pin.Path),false,pin);
        }
        if(n==0)overflow.Add(Txt(!loadedBar&&readingBar?Art.L("Загружаю ярлыки…"):Art.L("Все доступные значки уже на панели"),14,"D1E8F5")).Margin=new Thickness(7,10,0,16);
        panel.Height=Math.Min(Math.Min(560,area.Height-Height-48),92+overflow.Children.OfType<StackPanel>().Count()*32+Math.Max(1,n)*44);
        Position();
    }
}








// Compositor-only thumbnail of the exact running window associated with a dock shortcut.
// No images are captured, saved or sent anywhere.
partial class Dock {
    readonly System.Windows.Threading.DispatcherTimer appPreviewHold=new System.Windows.Threading.DispatcherTimer{Interval=TimeSpan.FromMilliseconds(420)};
    readonly System.Windows.Threading.DispatcherTimer appPreviewWatch=new System.Windows.Threading.DispatcherTimer{Interval=TimeSpan.FromMilliseconds(80)};
    Button appPreviewButton;
    TaskItem appPreviewTarget; // first valid window, kept for existing diagnostics
    List<TaskItem> appPreviewTargets;
    readonly Dictionary<IntPtr,TextBlock> appPreviewTitles=new Dictionary<IntPtr,TextBlock>();
    Entry appPreviewPin;
    GlassWindow appPreview;
    long appPreviewLeave;
    readonly Stopwatch appPreviewClock=Stopwatch.StartNew();
    [StructLayout(LayoutKind.Sequential)] struct AppPreviewRect{public int Left,Top,Right,Bottom;}
    [StructLayout(LayoutKind.Sequential)] struct AppPreviewSize{public int Width,Height;}
    [StructLayout(LayoutKind.Sequential)] struct AppThumbnailProperties{
        public uint Flags;public AppPreviewRect Destination,Source;public byte Opacity;
        [MarshalAs(UnmanagedType.Bool)]public bool Visible;
        [MarshalAs(UnmanagedType.Bool)]public bool SourceClientOnly;
    }
    [DllImport("dwmapi.dll",EntryPoint="DwmRegisterThumbnail")]static extern int AppThumbRegister(IntPtr dest,IntPtr src,out IntPtr thumb);
    [DllImport("dwmapi.dll",EntryPoint="DwmQueryThumbnailSourceSize")]static extern int AppThumbSourceSize(IntPtr thumb,out AppPreviewSize size);
    [DllImport("dwmapi.dll",EntryPoint="DwmUpdateThumbnailProperties")]static extern int AppThumbUpdate(IntPtr thumb,ref AppThumbnailProperties props);
    [DllImport("dwmapi.dll",EntryPoint="DwmUnregisterThumbnail")]static extern int AppThumbUnregister(IntPtr thumb);
    [DllImport("user32.dll",EntryPoint="GetWindowThreadProcessId")]static extern uint AppPreviewPid(IntPtr hwnd,out int pid);
    [DllImport("user32.dll",EntryPoint="GetClientRect")]static extern bool AppPreviewClientRect(IntPtr hwnd,out AppPreviewRect rc);
    [DllImport("user32.dll",EntryPoint="PostMessageW")]static extern bool AppPreviewPost(IntPtr hwnd,uint msg,IntPtr w,IntPtr l);
    void SetupAppPreviews(){
        appPreviewHold.Tick+=(s,e)=>{appPreviewHold.Stop();TryShowAppPreview();};
        appPreviewWatch.Tick+=(s,e)=>WatchAppPreview();
        PreviewKeyDown+=(s,e)=>{if(e.Key==System.Windows.Input.Key.Escape)CloseAppPreview();};
        Closed+=(s,e)=>CloseAppPreview();
    }
    bool AppPreviewBlocked(){return closing||hidden||!IsVisible||panel!=null||dialog||pinMenuOpen||pinDragActive||islandDragActive;}
    bool ValidAppPreview(TaskItem target){
        if(target==null||target.Handle==IntPtr.Zero||!Native.IsWindow(target.Handle))return false;
        int pid;AppPreviewPid(target.Handle,out pid);
        return pid==target.Pid&&tasks.Any(t=>t.Handle==target.Handle&&t.Pid==target.Pid);
    }
    void QueueAppPreview(Button btn,List<TaskItem> targets,Entry pin,bool immediate){
        CloseAppPreview();
        if(AppPreviewBlocked()||btn==null||targets==null||!targets.Any(ValidAppPreview))return;
        appPreviewButton=btn;appPreviewTargets=targets;appPreviewTarget=targets.First(ValidAppPreview);appPreviewPin=pin;appPreviewLeave=0;
        if(immediate)TryShowAppPreview(true);else appPreviewHold.Start();
    }
    void WirePreviewSelection(Button btn,List<TaskItem> targets,Entry pin){QueueAppPreview(btn,targets,pin,true);}
    void WireAppPreview(Button btn,List<TaskItem> targets,Entry pin){
        btn.MouseEnter+=(s,e)=>{
            if(ReferenceEquals(appPreviewButton,btn)&&appPreview!=null){appPreviewLeave=0;return;}
            if(System.Windows.Input.Mouse.LeftButton==System.Windows.Input.MouseButtonState.Pressed||System.Windows.Input.Mouse.RightButton==System.Windows.Input.MouseButtonState.Pressed)return;
            QueueAppPreview(btn,targets,pin,false);
        };
        btn.MouseLeave+=(s,e)=>{
            if(!ReferenceEquals(appPreviewButton,btn))return;
            appPreviewHold.Stop();
            if(appPreview==null)CloseAppPreview();else appPreviewLeave=appPreviewClock.ElapsedMilliseconds;
        };
        btn.PreviewMouseLeftButtonDown+=(s,e)=>CloseAppPreview();
        btn.PreviewMouseRightButtonDown+=(s,e)=>CloseAppPreview();
        btn.Unloaded+=(s,e)=>{if(ReferenceEquals(appPreviewButton,btn))CloseAppPreview();};
    }
    void UpdateAppPreviewTitles(){
        if(appPreview==null)return;
        foreach(var pair in appPreviewTitles){
            var live=tasks.FirstOrDefault(t=>t.Handle==pair.Key);
            if(live!=null&&pair.Value.Text!=live.Title)pair.Value.Text=live.Title;
        }
    }
    void CloseAppPreview(){
        appPreviewHold.Stop();appPreviewWatch.Stop();
        var old=appPreview;appPreview=null;appPreviewButton=null;appPreviewTarget=null;appPreviewTargets=null;appPreviewPin=null;appPreviewLeave=0;appPreviewTitles.Clear();
        if(old!=null){try{old.Close();}catch{}if(!closing)Later();}
    }
    bool CursorOverAppPreview(){
        if(appPreview==null)return false;
        try{
            if(appPreview.IsMouseOver)return true;
            Native.RectI r;var h=new WindowInteropHelper(appPreview).Handle;var p=System.Windows.Forms.Cursor.Position;
            return h!=IntPtr.Zero&&Native.GetWindowRect(h,out r)&&p.X>=r.l&&p.X<r.r&&p.Y>=r.t&&p.Y<r.b;
        }catch{return false;}
    }
    void WatchAppPreview(){
        if(appPreview==null||AppPreviewBlocked()||appPreviewTargets==null||!appPreviewTargets.Any(ValidAppPreview)||appPreviewButton==null||!appPreviewButton.IsLoaded){CloseAppPreview();return;}
        bool over=appPreviewButton.IsMouseOver||CursorOverAppPreview();
        if(!over&&(System.Windows.Input.Mouse.LeftButton==System.Windows.Input.MouseButtonState.Pressed||System.Windows.Input.Mouse.RightButton==System.Windows.Input.MouseButtonState.Pressed)){CloseAppPreview();return;}
        if(over)appPreviewLeave=0;
        else if(appPreviewLeave==0)appPreviewLeave=appPreviewClock.ElapsedMilliseconds;
        else if(appPreviewClock.ElapsedMilliseconds-appPreviewLeave>420){CloseAppPreview();return;}
        edgeHoldUntil=Math.Max(edgeHoldUntil,edgeClock.ElapsedMilliseconds+280);
    }
    void TryShowAppPreview(bool explicitClick=false){
        var btn=appPreviewButton;var pin=appPreviewPin;
        var targets=appPreviewTargets==null?new List<TaskItem>():appPreviewTargets.Where(ValidAppPreview).ToList();
        if(btn==null||!btn.IsLoaded||(!explicitClick&&!btn.IsMouseOver)||targets.Count==0||pin==null||AppPreviewBlocked()||System.Windows.Input.Mouse.LeftButton==System.Windows.Input.MouseButtonState.Pressed||System.Windows.Input.Mouse.RightButton==System.Windows.Input.MouseButtonState.Pressed){CloseAppPreview();return;}
        GlassWindow pop=null;
        var thumbnails=new List<IntPtr>();int generation=0;
        void ReleaseThumbnails(){foreach(var handle in thumbnails){try{if(handle!=IntPtr.Zero)AppThumbUnregister(handle);}catch{}}thumbnails.Clear();}
        try{
            EdgeShowNow();SizeFor(true,true);
            var a=btn.PointToScreen(new Point(0,0));var b=btn.PointToScreen(new Point(btn.ActualWidth,btn.ActualHeight));
            var work=System.Windows.Forms.Screen.FromPoint(new System.Drawing.Point((int)a.X,(int)a.Y)).WorkingArea;double scale=Scale>0?Scale:1;
            double availableWidth=work.Width/scale;
            double cardWidth=Math.Min(264,Math.Max(150,availableWidth-32));
            int slots=Math.Max(1,Math.Min(4,(int)((availableWidth-24)/(cardWidth+8))));
            slots=Math.Min(slots,targets.Count);
            bool paged=targets.Count>slots;
            double previewHeight=Math.Min(146,Math.Max(55,work.Height/scale-(paged?125:95)));
            double w=Math.Min(availableWidth-10,slots*(cardWidth+8)+16),h=previewHeight+(paged?112:76);
            int pageIndex=0,numberOfPages=(targets.Count+slots-1)/slots;
            // DWM requires a top-level non-layered destination. It owns live compositor thumbnails only.
            pop=new GlassWindow(true,pref.Shade){Owner=this,ShowActivated=false,AllowsTransparency=false,Background=Art.B(Art.LightTheme?"FFE2F1FA":"FF0B1725"),Waves=false};
            var menu=pop;menu.Title=Art.L("Капля · ")+pin.Name;menu.Configure(w,h,22,pref.Shade,pref.Motion);
            menu.Left=Math.Max(work.Left/scale+5,Math.Min(work.Right/scale-w-5,(a.X+b.X)/(2*scale)-w/2));
            menu.Top=Math.Max(work.Top/scale+5,Math.Min(work.Bottom/scale-h-5,pref.Top?b.Y/scale+8:a.Y/scale-h-8));
            void DrawPage(){
                int currentGeneration=++generation;ReleaseThumbnails();appPreviewTitles.Clear();menu.Body.Children.Clear();
                var layout=new StackPanel{Margin=new Thickness(10,8,10,6),VerticalAlignment=VerticalAlignment.Center};
                var row=Art.Row();row.HorizontalAlignment=HorizontalAlignment.Center;layout.Children.Add(row);
                foreach(var task in targets.Skip(pageIndex*slots).Take(slots)){
                    if(!ValidAppPreview(task))continue;
                    var card=new StackPanel{Width=cardWidth,Margin=new Thickness(4,0,4,0),Background=Brushes.Transparent,Cursor=System.Windows.Input.Cursors.Hand};
                    row.Children.Add(card);
                    var header=Art.Row();header.Height=33;card.Children.Add(header);
                    bool settingsWindow=DockTaskKey(task)=="windows-settings";
                    var icon=settingsWindow?null:task.Icon??pin.Icon;
                    header.Children.Add(settingsWindow?(UIElement)Art.Glyph("\uE713",20,"B9E6FF"):icon!=null?(UIElement)Art.Pic(icon,23):Art.Glyph("\uE8A5",20,"9FEAFF"));
                    var title=Art.Txt(String.IsNullOrWhiteSpace(task.Title)?pin.Name:task.Title,13,"F6FCFF",true);title.Width=Math.Max(45,cardWidth-65);title.Margin=new Thickness(8,0,0,0);title.TextTrimming=TextTrimming.CharacterEllipsis;header.Children.Add(title);appPreviewTitles[task.Handle]=title;
                    var closeButton=Art.Btn(Art.Glyph("\uE711",12),Art.L("Закрыть окно"),26,28,()=>{},pref.Motion);header.Children.Add(closeButton);
                    var host=new Grid{Width=cardWidth,Height=previewHeight,ClipToBounds=true};
                    var backdrop=new Border{CornerRadius=new CornerRadius(12),Background=Art.LightTheme?Art.Grad(75,"FFE1F0F9","FFD1E7F5","FFE8F4FB"):Art.Grad(75,"FF162938","FF0E1929","FF162638"),BorderBrush=Art.B("55DBF5FF"),BorderThickness=new Thickness(1)};host.Children.Add(backdrop);
                    var fallback=new StackPanel{HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center};
                    fallback.Children.Add(icon!=null?(UIElement)Art.Pic(icon,42):Art.Glyph("\uE8A5",38,"9FEAFF"));
                    var hint=Art.Txt(Native.IsIconic(task.Handle)?Art.L("Свёрнутое окно"):Art.L("Миниатюра недоступна"),11,"CADFEB");hint.HorizontalAlignment=HorizontalAlignment.Center;hint.Margin=new Thickness(0,8,0,0);fallback.Children.Add(hint);host.Children.Add(fallback);card.Children.Add(host);
                    var action=Art.Txt(Art.L("Открыть окно"),12,"C8EAFE",true);action.HorizontalAlignment=HorizontalAlignment.Center;action.Margin=new Thickness(0,8,0,0);card.Children.Add(action);
                    card.PreviewMouseLeftButtonUp+=(sender,args)=>{
                        if(!ReferenceEquals(appPreview,menu))return;args.Handled=true;
                        bool valid=ValidAppPreview(task),wantsClose=closeButton.IsMouseOver;
                        CloseAppPreview();if(!valid)return;
                        if(wantsClose)AppPreviewPost(task.Handle,0x10,IntPtr.Zero,IntPtr.Zero);
                        else{active=IntPtr.Zero;Switch(task);}
                    };
                    // A distinct click event also permits keyboard/accessibility invocation of the close button.
                    closeButton.Click+=(sender,args)=>{if(!ReferenceEquals(appPreview,menu))return;bool valid=ValidAppPreview(task);CloseAppPreview();if(valid)AppPreviewPost(task.Handle,0x10,IntPtr.Zero,IntPtr.Zero);};
                    menu.Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded,new Action(()=>{
                        if(!ReferenceEquals(appPreview,menu)||currentGeneration!=generation||!ValidAppPreview(task))return;
                        IntPtr thumb=IntPtr.Zero;
                        try{
                            var dest=new WindowInteropHelper(menu).Handle;
                            if(dest==IntPtr.Zero||AppThumbRegister(dest,task.Handle,out thumb)<0||thumb==IntPtr.Zero)return;
                            thumbnails.Add(thumb);
                            AppPreviewSize source;if(AppThumbSourceSize(thumb,out source)<0||source.Width<=0||source.Height<=0)return;
                            var presentation=PresentationSource.FromVisual(menu);if(presentation==null||presentation.CompositionTarget==null)return;
                            var matrix=presentation.CompositionTarget.TransformToDevice;
                            var at=host.TranslatePoint(new Point(0,0),menu);var origin=matrix.Transform(at);
                            int x=(int)Math.Round(origin.X)+3,y=(int)Math.Round(origin.Y)+3;
                            int aw=(int)Math.Floor(host.ActualWidth*matrix.M11)-6,ah=(int)Math.Floor(host.ActualHeight*matrix.M22)-6;
                            if(aw<=0||ah<=0)return;
                            double fit=Math.Min((double)aw/source.Width,(double)ah/source.Height);int tw=Math.Max(1,(int)(source.Width*fit)),th=Math.Max(1,(int)(source.Height*fit));
                            int left=x+(aw-tw)/2,top=y+(ah-th)/2;
                            AppPreviewRect client;if(!AppPreviewClientRect(dest,out client)||left<0||top<0||left+tw>client.Right||top+th>client.Bottom)return;
                            var props=new AppThumbnailProperties{Flags=1|4|8|16,Destination=new AppPreviewRect{Left=left,Top=top,Right=left+tw,Bottom=top+th},Opacity=255,Visible=true,SourceClientOnly=false};
                            if(AppThumbUpdate(thumb,ref props)>=0)fallback.Visibility=Visibility.Collapsed;
                        }catch(Exception err){Debug.WriteLine("Kaplya DWM preview: "+err.Message);}
                    }));
                }
                if(paged){
                    var nav=Art.Row();nav.Margin=new Thickness(0,6,0,0);nav.HorizontalAlignment=HorizontalAlignment.Center;
                    var prev=Art.Btn(Art.Glyph("\uE76B",14),Art.L("Предыдущая страница"),32,26,()=>{if(pageIndex>0){pageIndex--;DrawPage();}},pref.Motion);
                    prev.IsEnabled=pageIndex>0;nav.Children.Add(prev);
                    var count=Art.Txt((pageIndex+1)+" / "+numberOfPages,12,"E6F7FF",true);count.Margin=new Thickness(8,0,8,0);nav.Children.Add(count);
                    var next=Art.Btn(Art.Glyph("\uE76C",14),Art.L("Следующая страница"),32,26,()=>{if(pageIndex+1<numberOfPages){pageIndex++;DrawPage();}},pref.Motion);
                    next.IsEnabled=pageIndex+1<numberOfPages;nav.Children.Add(next);layout.Children.Add(nav);
                }
                menu.Body.Children.Add(layout);
                menu.UpdateLayout();
            }
            menu.PreviewKeyDown+=(sender,args)=>{if(args.Key==System.Windows.Input.Key.Escape){args.Handled=true;CloseAppPreview();}};
            menu.Closed+=(sender,args)=>{
                generation++;ReleaseThumbnails();
                if(ReferenceEquals(appPreview,menu)){appPreview=null;appPreviewButton=null;appPreviewTarget=null;appPreviewTargets=null;appPreviewPin=null;appPreviewTitles.Clear();appPreviewWatch.Stop();appPreviewHold.Stop();if(!closing)Later();}
            };
            appPreview=menu;menu.Show();DrawPage();appPreviewLeave=0;appPreviewWatch.Start();
        }catch(Exception e){Debug.WriteLine("Kaplya app preview: "+e.Message);ReleaseThumbnails();if(pop!=null){try{pop.Close();}catch{}}CloseAppPreview();}
    }
}
