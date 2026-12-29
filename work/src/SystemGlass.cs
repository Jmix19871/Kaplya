using System;
using System.Linq;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using System.Windows.Interop;
using System.Diagnostics;
using System.Threading;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;

// Change the compositor attributes of native windows. No changes to the user's theme files.
sealed class SystemGlass {
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern IntPtr FindWindowEx(IntPtr parent,IntPtr last,string cls,string caption);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int GetClassName(IntPtr h,StringBuilder s,int n);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h,out int pid);
    [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h,int id);
    [DllImport("user32.dll",EntryPoint="GetClassLongPtrW")] static extern IntPtr GetClassLongPtr(IntPtr h,int id);
    [DllImport("user32.dll",SetLastError=true)] static extern int SetWindowLong(IntPtr h,int id,int value);
    [DllImport("user32.dll",SetLastError=true)] static extern bool SetLayeredWindowAttributes(IntPtr h,uint key,byte alpha,int flags);
    [DllImport("user32.dll")] static extern bool GetLayeredWindowAttributes(IntPtr h,out uint key,out byte alpha,out int flags);
    [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h,int id,out int value,int size);
    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h,int id,ref int value,int size);
    const int Layered=0x80000,Ex=-20;
    const int Folder=1,Bar=2,Menu=4,App=8,Frame=16,Popup=32;
    IntPtr lastMiss;
    readonly Stopwatch missAge=Stopwatch.StartNew();
    sealed class Entry {
        public int Pid,Old,Group;
        public string Class;
        public byte Alpha;
        public bool Faded,Changed;
    }
    readonly Dictionary<IntPtr,Entry> targets=new Dictionary<IntPtr,Entry>();
    public bool Active {get;private set;}
    public int Count {get{return targets.Count;}}
    public int Faded {get{return targets.Values.Count(f=>f.Faded);}}
    int mask;
    public SystemGlass(int flags=63){mask=flags;}
    static string ClassOf(IntPtr h){
        var b=new StringBuilder(128);GetClassName(h,b,b.Capacity);return b.ToString();
    }
    static bool Same(IntPtr h,Entry f){
        int pid;GetWindowThreadProcessId(h,out pid);
        return pid!=0&&pid==f.Pid&&ClassOf(h)==f.Class;
    }
    internal static bool Shown(IntPtr h){
        int cloaked;
        return h!=IntPtr.Zero&&IsWindowVisible(h)&&!Native.IsIconic(h)&&
            DwmGetWindowAttribute(h,14,out cloaked,4)==0&&cloaked==0;
    }
    public void ClampMenu(IntPtr h,ref Native.RectI rect){
        if(!targets.TryGetValue(h,out var entry)||entry.Group!=Menu||Flyout(entry.Class))return;
        // The actual flyout can be much smaller than the transparent Start host.
        foreach(var pair in targets){
            if(pair.Key==h||pair.Value.Group!=Menu||Flyout(pair.Value.Class)||!Shown(pair.Key))continue;
            if(!Native.GetWindowRect(pair.Key,out var other))continue;
            if(other.l>=rect.l&&other.r<=rect.r&&other.t>=rect.t&&other.b<=rect.b&&other.r-other.l>=240&&other.b-other.t>=160){
                rect=other;return;
            }
        }
    }
    public bool FolderWake(IntPtr h){return h!=IntPtr.Zero&&ClassOf(h)=="CabinetWClass"&&Contains(h);}
    public bool DesktopWake(IntPtr h){
        if((mask&1024)==0||h==IntPtr.Zero||!Active||SystemParameters.HighContrast)return false;
        var name=ClassOf(h);return (name=="Progman"||name=="WorkerW")&&IsWindowVisible(h);
    }
    public bool FrameOnly(IntPtr h){return targets.TryGetValue(h,out var f)&&f.Group==Frame;}
    public bool Contains(IntPtr h){
        if(!Active||h==IntPtr.Zero||SystemParameters.HighContrast)return false;
        if(!targets.TryGetValue(h,out var f)){
            // A short-lived menu may open and close between shell sweeps.
            if(h==lastMiss&&missAge.ElapsedMilliseconds<150)return false;
            TryApply(h,new Dictionary<int,string>());
            if(!targets.TryGetValue(h,out f)){lastMiss=h;missAge.Restart();return false;}
        }
        return Same(h,f)&&Shown(h)&&(f.Faded||f.Changed||(f.Group==Frame&&f.Old==3));
    }
    static bool OwnAlpha(IntPtr h,Entry f){
        return GetLayeredWindowAttributes(h,out uint key,out byte a,out int flags)&&flags==2&&a==f.Alpha;
    }
    static void Restore(IntPtr h,Entry f){
        if(!Same(h,f))return;
        if(f.Faded&&OwnAlpha(h,f)){
            SetLayeredWindowAttributes(h,0,255,2);
            SetWindowLong(h,Ex,GetWindowLong(h,Ex)&~Layered);
        }
        int m;
        if(f.Changed&&DwmGetWindowAttribute(h,38,out m,4)==0&&m==3)
            DwmSetWindowAttribute(h,38,ref f.Old,4);
    }
    static bool Flyout(string c){
        switch(c){
        case "Xaml_WindowedPopupClass":case "Microsoft.UI.Content.PopupWindowSiteBridge":
        case "TopLevelWindowForOverflowXamlIsland":case "NotifyIconOverflowWindow":
        case "TaskListThumbnailWnd":case "ControlCenterWindow":case "#32768":return true;
        default:return false;
        }
    }
    internal static bool Bounded(int w,int h,int screenW,int screenH){
        return w>=48&&h>=20&&w<=screenW&&h<=screenH&&(w<screenW*.9||h<screenH*.9);
    }
    internal static bool VideoPlayer(string name){
        switch(name.ToLowerInvariant()){
        case "microsoft.media.player":case "videoui":case "video.ui":case "wmplayer":case "vlc":
        case "mpv":case "mpvnet":case "mpc-hc":case "mpc-hc64":case "mpc-be":case "mpc-be64":
        case "potplayermini":case "potplayermini64":case "kmplayer":case "kmplayer64":return true;
        default:return false;
        }
    }
    // ApplicationFrameHost can create the frame before the hosted app attaches.
    // Leave unidentified frames untouched and recheck when the child changes.
    static bool AllowFrame(IntPtr frame,Dictionary<int,string> names){
        IntPtr child=FindWindowEx(frame,IntPtr.Zero,"Windows.UI.Core.CoreWindow",null);
        if(child==IntPtr.Zero)return false;
        GetWindowThreadProcessId(child,out int pid);
        if(pid<=0)return false;
        if(!names.TryGetValue(pid,out string name)){
            try{using(var p=Process.GetProcessById(pid))name=p.ProcessName.ToLowerInvariant();}
            catch{return false;}
            names[pid]=name;
        }
        return !VideoPlayer(name);
    }
    internal static int Classify(string cls,string process,int mat,bool shellDialog=false){
        if(VideoPlayer(process))return 0;
        if(cls.StartsWith("Chrome_WidgetWin",StringComparison.OrdinalIgnoreCase)||cls.IndexOf("CefBrowser",StringComparison.OrdinalIgnoreCase)>=0)return 0;
        var app=new string(process.Where(Char.IsLetterOrDigit).Select(Char.ToLowerInvariant).ToArray());
        if(app.StartsWith("yandexmusic",StringComparison.Ordinal)||app.StartsWith("яндексмузыка",StringComparison.Ordinal)||app=="spotify")return 0;
        if(Flyout(cls)){
            if(process=="explorer"||process=="shellexperiencehost"||process=="shellhost")return Popup;
            if(process=="startmenuexperiencehost"||process=="searchhost")return Menu;
            if(process=="notepad"||process=="taskmgr"||process=="systemsettings"||process=="mspaint"||process=="calculatorapp")return Popup;
            return 0;
        }
        switch(cls){
        case "XamlExplorerHostIslandWindow":case "Progman":case "WorkerW":return 0;
        case "Shell_TrayWnd":case "Shell_SecondaryTrayWnd":return process=="explorer"?Bar:0;
        case "CabinetWClass":return process=="explorer"?Folder:0;
        case "Windows.UI.Core.CoreWindow":
            if(process=="startmenuexperiencehost"||process=="searchhost")return Menu;
            if(process=="shellexperiencehost"||process=="shellhost")return App;
            return 0;
        case "ApplicationFrameWindow":return process=="applicationframehost"?App:0;
        case "TaskManagerWindow":return process=="taskmgr"?App:0;
        case "Notepad":return process=="notepad"?App:0;
        case "#32770":
            if(process=="explorer"||process=="control"||process=="rundll32"||process=="notepad"||process=="mspaint"||process=="taskmgr")return App;
            if(shellDialog&&process!="credentialuibroker"&&process!="consent"&&process!="logonui")return App;
            return 0;
        case "WinUIDesktopWin32WindowClass":
            if(process=="mspaint"||process=="calculatorapp"||process=="systemsettings"||process=="microsoft.photos"||process=="shellhost"||process=="snippingtool"||process=="notepad"||process=="windowsclock")return App;
            break;
        }
        // Respect applications already using Acrylic. Only their title bar gets waves.
        return mat==2||mat==3||mat==4?Frame:0;
    }
    void TryApply(IntPtr h,Dictionary<int,string> names){
        int style=GetWindowLong(h,Ex);
        if((style&(Layered|0x20))!=0)return;
        string c=ClassOf(h);
        bool shell=c=="Windows.UI.Core.CoreWindow"||c=="Shell_TrayWnd"||c=="Shell_SecondaryTrayWnd";
        bool popup=Flyout(c);
        if(!shell&&((!popup&&(style&0x08000080)!=0)||!Shown(h)))return;
        if(DwmGetWindowAttribute(h,38,out int mat,4)!=0){
            if(!popup)return;
            mat=0;
        }
        if(!shell&&!popup&&mat!=2&&mat!=3&&mat!=4&&c!="CabinetWClass"&&c!="#32770"&&
           c!="ApplicationFrameWindow"&&c!="TaskManagerWindow"&&c!="Notepad"&&c!="WinUIDesktopWin32WindowClass")return;
        GetWindowThreadProcessId(h,out int pid);
        if(pid<=0)return;
        if(!names.TryGetValue(pid,out string n)){
            try{using(var p=Process.GetProcessById(pid))n=p.ProcessName.ToLowerInvariant();}
            catch{return;}
            names[pid]=n;
        }
        bool fileDialog=c=="#32770"&&FindWindowEx(h,IntPtr.Zero,"DUIViewWndClassName",null)!=IntPtr.Zero&&
            FindWindowEx(h,IntPtr.Zero,"ComboBoxEx32",null)!=IntPtr.Zero;
        if(c=="ApplicationFrameWindow"&&!AllowFrame(h,names))return;
        int group=Classify(c,n,mat,fileDialog);
        if(group==0||(mask&(group==Frame||group==Popup?App:group))==0)return;
        if(group==Frame&&((GetWindowLong(h,-16)&0x00C00000)!=0x00C00000||n=="kaplya"||n=="check"))return;
        if(!Shown(h)&&group!=Menu&&group!=Bar)return;
        if(!Native.GetWindowRect(h,out var r)||r.r-r.l<(popup?48:80)||r.b-r.t<20)return;
        if(popup){
            var screen=System.Windows.Forms.Screen.FromHandle(h).Bounds;
            if(!Bounded(r.r-r.l,r.b-r.t,screen.Width,screen.Height))return;
        }
        var f=new Entry{Pid=pid,Old=mat,Class=c,Group=group};
        int level=(mask>>5)&3;
        int basis=group==Bar?186:group==Menu?211:popup?222:group==Folder?221:233;
        f.Alpha=(byte)(level==0?basis-21:level==1?basis:(basis+255)/2);
        targets[h]=f;
        // Never fill the transparent margins of a full-screen Start or Search host.
        if(group!=Frame&&((group==Bar&&mat!=3)||(!shell&&!popup&&(mat==2||mat==4)))){
            int acrylic=3;
            f.Changed=DwmSetWindowAttribute(h,38,ref acrylic,4)==0;
        }
        if(group!=Frame)Fade(h,f);
    }
    static void Fade(IntPtr h,Entry f){
        int style=GetWindowLong(h,Ex);
        if((style&(Layered|0x20))!=0||(GetClassLongPtr(h,-26).ToInt64()&0x60)!=0)return;
        SetWindowLong(h,Ex,style|Layered);
        if((GetWindowLong(h,Ex)&Layered)==0)return;
        f.Faded=SetLayeredWindowAttributes(h,0,f.Alpha,2)&&OwnAlpha(h,f);
        if(!f.Faded)SetWindowLong(h,Ex,GetWindowLong(h,Ex)&~Layered);
    }
    public void SetMask(int next){
        if(next==mask)return;
        int changed=next^mask;
        if((changed&96)!=0)SetDensity((next>>5)&3);
        mask=next;
        if((changed&15)!=0){
            foreach(var item in targets.ToArray()){
                int group=item.Value.Group;
                int flag=group==Frame||group==Popup?App:group;
                if((mask&flag)!=0)continue;
                Restore(item.Key,item.Value);targets.Remove(item.Key);
            }
            lastMiss=IntPtr.Zero;
            Update();
        }
    }

    public void SetDensity(int level){
        if(level<0||level>2||((mask>>5)&3)==level)return;
        mask=(mask&~96)|(level<<5);
        foreach(var pair in targets.ToArray()){
            IntPtr h=pair.Key;var f=pair.Value;
            if(!Same(h,f))continue;
            int basis=f.Group==Bar?186:f.Group==Menu?211:Flyout(f.Class)?222:f.Group==Folder?221:233;
            byte next=(byte)(level==0?basis-21:level==1?basis:(basis+255)/2);
            if(f.Alpha==next)continue;
            if(!f.Faded||(GetWindowLong(h,Ex)&Layered)==0){f.Alpha=next;continue;}
            // Do not modify a window if its layered alpha is no longer ours.
            if(OwnAlpha(h,f)&&SetLayeredWindowAttributes(h,0,next,2))f.Alpha=next;
        }
    }

    public void Enable(){Active=true;Update();}
    public void Update(){
        if(!Active)return;
        if(SystemParameters.HighContrast){Reset();return;}
        var names=new Dictionary<int,string>();
        foreach(var k in targets.Keys.ToArray()){
            var f=targets[k];
            if(!Same(k,f)){targets.Remove(k);continue;}
            if(f.Class=="ApplicationFrameWindow"&&!AllowFrame(k,names)){Restore(k,f);targets.Remove(k);continue;}
            if(Flyout(f.Class)&&!Shown(k)){Restore(k,f);targets.Remove(k);continue;}
            if(f.Group==Bar&&f.Changed&&DwmGetWindowAttribute(k,38,out int mat,4)==0&&mat==f.Old){
                int acrylic=3;DwmSetWindowAttribute(k,38,ref acrylic,4);
            }
            // Explorer can rebuild its tray surface when Start opens.
            if(f.Faded&&(f.Group==Bar||f.Group==Menu)&&(GetWindowLong(k,Ex)&Layered)==0){
                f.Faded=false;Fade(k,f);
            }
        }
        var seen=new HashSet<IntPtr>();

        IntPtr h=IntPtr.Zero;
        while((h=FindWindowEx(IntPtr.Zero,h,null,null))!=IntPtr.Zero&&seen.Add(h)){
            if(!targets.ContainsKey(h)&&IsWindowVisible(h))TryApply(h,names);
        }
    }
    void Reset(){
        foreach(var item in targets)Restore(item.Key,item.Value);
        targets.Clear();lastMiss=IntPtr.Zero;
    }
    public void Disable(){Active=false;Reset();}
#if CHECK
    public string Report(){
        return String.Join(" | ",targets.Select(x=>x.Value.Class+" "+x.Value.Group+" "+x.Key.ToInt64().ToString("X")+" visible="+Shown(x.Key)+" acrylic="+x.Value.Changed+" alpha="+(OwnAlpha(x.Key,x.Value)?x.Value.Alpha:0)));
    }
#endif
}

// A small transparent canvas exists only during the wake. It cannot receive input.
// Local pixel refraction is off unless the user explicitly enables it.
sealed class WakeWindow:Window {
    [StructLayout(LayoutKind.Sequential)]struct Pt{public int X,Y;}
    [DllImport("user32.dll")]static extern bool GetCursorPos(out Pt p);
    [DllImport("user32.dll")]static extern IntPtr WindowFromPoint(Pt pt);
    [DllImport("user32.dll")]static extern IntPtr GetAncestor(IntPtr h,int type);
    [DllImport("user32.dll")]static extern int GetWindowLong(IntPtr h,int id);
    [DllImport("user32.dll")]static extern int SetWindowLong(IntPtr h,int id,int v);
    [DllImport("user32.dll")]static extern short GetAsyncKeyState(int vk);
    [DllImport("user32.dll")]static extern int GetSystemMetrics(int n);
    readonly Water water=new Water();
    bool primaryDown;
    public bool Animating {get{return water.Live;}}
    public void SetBrilliance(int value){water.Brilliance=value;}
    public void Bind(SystemGlass glass){water.SamplePointer=()=>Poll(glass);}
    IntPtr host;
    Pt previous;
    double ox,oy;
    double scale=1;
    const int W=464,H=304;
    readonly LocalLens lens;
    public WakeWindow(bool optical=false,int brilliance=1){
        water.Brilliance=brilliance;
        Title="Капля · Волны";WindowStyle=WindowStyle.None;AllowsTransparency=true;
        Background=Brushes.Transparent;ShowInTaskbar=false;ShowActivated=false;
        ResizeMode=ResizeMode.NoResize;Focusable=false;IsHitTestVisible=false;
        Topmost=true;Width=W;Height=H;
        var stack=new System.Windows.Controls.Grid{ClipToBounds=true};
        if(optical){
            var layer=new System.Windows.Controls.Canvas{IsHitTestVisible=false};
            lens=new LocalLens();layer.Children.Add(lens);
            stack.Children.Add(layer);water.External=lens;
        }
        stack.Children.Add(water);Content=stack;water.Setup(W,H,0);
        var helper=new WindowInteropHelper(this);
        var hwnd=helper.EnsureHandle();
        SetWindowLong(hwnd,-20,GetWindowLong(hwnd,-20)|0x080000A0);
        scale=HwndSource.FromHwnd(hwnd).CompositionTarget.TransformToDevice.M11;
    }
    void EndWake(){
        host=IntPtr.Zero;
        if(IsVisible)Hide();
        water.ClearWater();
    }
    public bool Poll(SystemGlass glass){
        if(!GetCursorPos(out Pt p)||SystemParameters.HighContrast||!SystemParameters.ClientAreaAnimation){
            EndWake();return false;
        }
        // Poll only the primary pointer button. Do not install any input hooks.
        bool down=(GetAsyncKeyState(GetSystemMetrics(23)==0?1:2)&0x8000)!=0;
        bool hit=down&&!primaryDown;
        primaryDown=down;
        return Trace(glass,p,hit);
    }
#if CHECK
    internal int LensPixels {get{return lens==null?0:lens.VisiblePixels;}}
    internal string TestPoint(SystemGlass glass,int x,int y){
        var p=new Pt{X=x,Y=y};
        var t=GetAncestor(WindowFromPoint(p),2);
        bool hit=Trace(glass,p,true);
        return t.ToInt64().ToString("X")+" active="+hit+" visible="+IsVisible+" drawn="+(water.Lit>0);
    }
#endif
    bool Trace(SystemGlass glass,Pt p,bool pressed=false){
        bool moved=previous.X!=p.X||previous.Y!=p.Y;previous=p;
        var target=GetAncestor(WindowFromPoint(p),2);
        bool desktop=glass.DesktopWake(target),folder=glass.FolderWake(target);
        bool motionWake=desktop||folder;
        if(!pressed&&!motionWake){
            if(!water.Live||host==IntPtr.Zero||host!=target||!glass.Contains(host)){if(IsVisible)EndWake();return false;}
            return true;
        }
        if(!moved&&!pressed&&!water.Live){if(IsVisible)EndWake();return false;}
        if(target==IntPtr.Zero||(!desktop&&!glass.Contains(target))||!Native.GetWindowRect(target,out var rect)){
            EndWake();return false;
        }
        glass.ClampMenu(target,ref rect);
        // Never cover minimize, maximize or close. Only the rest of the frame may ripple.
        if(!desktop&&(GetWindowLong(target,-16)&0x00C00000)==0x00C00000&&
            p.Y<=rect.t+(int)(55*scale)&&p.X>=rect.r-(int)(185*scale)){
            EndWake();return false;
        }
        if(p.X<rect.l||p.X>=rect.r||p.Y<rect.t||p.Y>=rect.b){EndWake();return false;}
        if(glass.FrameOnly(target)){
            rect.b=Math.Min(rect.b,rect.t+(int)(46*scale));
            if(p.Y>=rect.b){EndWake();return false;}
        }
        if(target!=host){
            EndWake();if(!moved&&!pressed)return false;
            host=target;
        }
        double x=p.X/scale,y=p.Y/scale;
        if(!IsVisible||Math.Abs(x-ox-W/2)>28||Math.Abs(y-oy-H/2)>20){
            double nx=2*Math.Round((x-W/2)/2),ny=2*Math.Round((y-H/2)/2);
            water.Shift((int)((nx-ox)/2),(int)((ny-oy)/2));
            ox=nx;oy=ny;
        }
        var bounds=new Rect(rect.l/scale-ox,rect.t/scale-oy,(rect.r-rect.l)/scale,(rect.b-rect.t)/scale);
        water.Feather(bounds);
        if(!(water.Clip is RectangleGeometry clip)||clip.Rect!=bounds)
            water.Clip=new RectangleGeometry(bounds,bounds.Height<86?0:9,bounds.Height<86?0:9);
        if(lens!=null){
            if(moved||pressed)lens.Follow(p.X,p.Y,rect,ox,oy,scale);
            else lens.Constrain(rect);
        }
        if(Left!=ox)Left=ox;
        if(Top!=oy)Top=oy;
        if(!IsVisible)Show();
        
        if(moved&&motionWake)water.Stroke(new Point(x-ox,y-oy));
        if(pressed)water.Splash(new Point(x-ox,y-oy));
        return true;
    }
}

// The companion owns the DWM changes and rolls them back even when the dock crashes.
sealed class ExplorerTipLease : IDisposable {
    const uint InfoTipMask=0x2000,InfoTipBit=1u<<11;
    const string Prefix="KaplyaInfoTipLease1|";
    static string Record {get{return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"KaplyaDock","explorer-tip-lease.txt");}}
    [StructLayout(LayoutKind.Sequential)]struct ShellState {
        public uint First,OldDword,OldUint;
        public int SortParam,SortDirection;
        public uint Version,Unused,Second;
    }
    [DllImport("shell32.dll")]static extern void SHGetSettings(ref uint flags,uint mask);
    [DllImport("shell32.dll")]static extern void SHGetSetSettings(ref ShellState state,uint mask,[MarshalAs(UnmanagedType.Bool)]bool set);
    readonly string token;
    ExplorerTipLease(string value){token=value;}
    static bool ReadShow(){
        uint flags=0;SHGetSettings(ref flags,InfoTipMask);return (flags&InfoTipBit)!=0;
    }
    static void SetShow(bool enabled){
        var shell=new ShellState();SHGetSetSettings(ref shell,InfoTipMask,false);
        if(enabled)shell.First|=InfoTipBit;else shell.First&=~InfoTipBit;
        SHGetSetSettings(ref shell,InfoTipMask,true);
    }
    static bool ProcessAlive(string value){
        var data=value.Split('|');int pid;long tick;
        if(data.Length!=3||!Int32.TryParse(data[1],out pid)||!Int64.TryParse(data[2],out tick))return false;
        try{using(var p=Process.GetProcessById(pid))return !p.HasExited&&p.StartTime.ToUniversalTime().Ticks==tick;}catch{return false;}
    }
    static void Restore(string expected){
        if(!File.Exists(Record))return;
        if(!String.Equals(File.ReadAllText(Record),expected,StringComparison.Ordinal)||!expected.StartsWith(Prefix,StringComparison.Ordinal))return;
        if(!ReadShow())SetShow(true);
        if(ReadShow()&&String.Equals(File.ReadAllText(Record),expected,StringComparison.Ordinal))File.Delete(Record);
    }
    public static void RecoverStale(){
        try{
            if(!File.Exists(Record))return;
            var old=File.ReadAllText(Record);
            if(old.StartsWith(Prefix,StringComparison.Ordinal)&&!ProcessAlive(old))Restore(old);
        }catch(Exception e){Debug.WriteLine("Kaplya infotip recovery: "+e.Message);}
    }
    public static ExplorerTipLease Acquire(){
        string value=null;
        try{
            for(int n=0;n<4&&File.Exists(Record);n++){RecoverStale();if(File.Exists(Record))Thread.Sleep(120);}
            if(File.Exists(Record)||!ReadShow())return null;
            using(var p=Process.GetCurrentProcess())value=Prefix+p.Id+"|"+p.StartTime.ToUniversalTime().Ticks;
            Directory.CreateDirectory(Path.GetDirectoryName(Record));
            using(var fs=new FileStream(Record,FileMode.CreateNew,FileAccess.Write,FileShare.Read)){
                var bytes=Encoding.UTF8.GetBytes(value);fs.Write(bytes,0,bytes.Length);fs.Flush(true);
            }
            SetShow(false);
            if(ReadShow()){Restore(value);return null;}
            return new ExplorerTipLease(value);
        }catch(Exception e){Debug.WriteLine("Kaplya infotip: "+e.Message);try{if(value!=null)Restore(value);}catch{}return null;}
    }
    public void Dispose(){try{Restore(token);}catch(Exception e){Debug.WriteLine("Kaplya infotip restore: "+e.Message);}}
}

sealed class GlassSession {
    System.IO.MemoryMappedFiles.MemoryMappedFile densityMap;
    System.IO.MemoryMappedFiles.MemoryMappedViewAccessor densityView;
    static string DensityName(int pid){return Name(pid)+"-density";}
    EventWaitHandle signal;
    Process worker;
    int flags;
    static string Name(int pid){return @"Local\Kaplya-Glass-187A9D-"+pid;}
    public bool Failed {get{return worker!=null&&worker.HasExited;}}
    public void Apply(int mask){
        if(worker!=null&&!worker.HasExited){
            if(mask==flags)return;
            if(densityView!=null){
                densityView.Write(0,mask);
                flags=mask;return;
            }
        }
        Finish();flags=mask;
        if((flags&15)==0&&(flags&1024)==0&&(flags&2048)==0)return;
        using(var self=Process.GetCurrentProcess()){
            signal=new EventWaitHandle(false,EventResetMode.ManualReset,Name(self.Id));
            try{
                densityMap=System.IO.MemoryMappedFiles.MemoryMappedFile.CreateNew(DensityName(self.Id),4,System.IO.MemoryMappedFiles.MemoryMappedFileAccess.ReadWrite);
                densityView=densityMap.CreateViewAccessor(0,4,System.IO.MemoryMappedFiles.MemoryMappedFileAccess.ReadWrite);
                densityView.Write(0,flags);
                worker=Process.Start(new ProcessStartInfo(self.MainModule.FileName,"--glass-session "+self.Id+" "+flags){
                    UseShellExecute=false,CreateNoWindow=true,WorkingDirectory=Path.GetDirectoryName(self.MainModule.FileName)});
            }catch{Finish();throw;}
        }
    }
    public void Finish(){
        if(signal!=null)signal.Set();
        if(worker!=null){
            if(!worker.WaitForExit(2500))throw new InvalidOperationException(Art.L("Оформление ещё восстанавливается."));
            worker.Dispose();worker=null;
        }
        if(densityView!=null){densityView.Dispose();densityView=null;}
        if(densityMap!=null){densityMap.Dispose();densityMap=null;}
        if(signal!=null){signal.Dispose();signal=null;}
    }
    public static int Run(string[] args){
        if(!int.TryParse(args[1],out int pid)||!int.TryParse(args[2],out int mask)||mask<1||mask>11999||(mask&12288)==12288||(mask&96)==96)return 1;
        try{
            using(var self=Process.GetCurrentProcess())
            using(var owner=Process.GetProcessById(pid))
            using(var stop=EventWaitHandle.OpenExisting(Name(pid))){
                if(self.Id==pid||owner.HasExited||owner.SessionId!=self.SessionId||stop.WaitOne(0)||
                    !String.Equals(owner.MainModule.FileName,self.MainModule.FileName,StringComparison.OrdinalIgnoreCase))return 2;
                Water.TargetFps=(mask&8192)!=0?180:(mask&4096)!=0?120:60;
                using var densityMap=System.IO.MemoryMappedFiles.MemoryMappedFile.OpenExisting(DensityName(pid),System.IO.MemoryMappedFiles.MemoryMappedFileRights.Read);
                using var densityView=densityMap.CreateViewAccessor(0,4,System.IO.MemoryMappedFiles.MemoryMappedFileAccess.Read);
                var glass=new SystemGlass(mask);
                var dispatcher=Dispatcher.CurrentDispatcher;
                WakeWindow wave=(mask&16)!=0?new WakeWindow((mask&128)!=0,(mask&256)!=0?0:(mask&512)!=0?2:1):null;
                if(wave!=null)wave.Bind(glass);
                ExplorerTipLease tips=null;
                int activeMask=mask;
                var tick=new DispatcherTimer(DispatcherPriority.Background);
                var clock=Stopwatch.StartNew();
                tick.Interval=TimeSpan.FromMilliseconds(40);
                tick.Tick+=(s,e)=>{
                    if(owner.HasExited||stop.WaitOne(0)){dispatcher.BeginInvokeShutdown(DispatcherPriority.Send);return;}
                    int next=densityView.ReadInt32(0);
                    if(next!=activeMask&&next>=0&&next<=11999&&(next&96)!=96&&(next&12288)!=12288){
                        int delta=next^activeMask;
                        if((delta&2048)!=0){
                            if((next&2048)!=0)tips=ExplorerTipLease.Acquire();
                            else if(tips!=null){tips.Dispose();tips=null;}
                        }
                        Water.TargetFps=(next&8192)!=0?180:(next&4096)!=0?120:60;
                        glass.SetMask(next);
                        int brilliance=(next&256)!=0?0:(next&512)!=0?2:1;
                        bool needsWave=(next&16)!=0;
                        if((wave!=null)!=needsWave||(needsWave&&(delta&128)!=0)){
                            if(wave!=null){wave.Close();wave=null;}
                            if(needsWave){wave=new WakeWindow((next&128)!=0,brilliance);wave.Bind(glass);}
                        }else if(wave!=null)wave.SetBrilliance(brilliance);
                        activeMask=next;
                    }
                    if(clock.ElapsedMilliseconds>360){clock.Restart();glass.Update();}
                    if(wave!=null){
                        if(!wave.Animating)wave.Poll(glass);
                        int ms=wave.Animating?75:20;
                        if(tick.Interval.TotalMilliseconds!=ms)tick.Interval=TimeSpan.FromMilliseconds(ms);
                    }else tick.Interval=TimeSpan.FromMilliseconds(200);
                };
                try{
                    if((mask&2048)!=0)tips=ExplorerTipLease.Acquire();
                    glass.Enable();tick.Start();Dispatcher.Run();
                }finally{
                    try{tick.Stop();glass.Disable();if(wave!=null)wave.Close();}
                    finally{if(tips!=null)tips.Dispose();}
                }
            }
            return 0;
        }catch{return 3;}
    }
}






