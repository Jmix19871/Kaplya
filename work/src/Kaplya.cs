using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Diagnostics;
using System.Globalization;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Interop;
using System.Windows.Input;
using System.Windows.Threading;
using System.Windows.Automation;

using Forms = System.Windows.Forms;
using Shape = System.Windows.Shapes.Path;
using static Art;

[assembly: AssemblyTitle("Капля")]
[assembly: AssemblyDescription("Стеклянная панель для Windows 11")]
[assembly: AssemblyProduct("Капля")]
[assembly: AssemblyVersion("4.7.24.0")]

static class Native {
    [StructLayout(LayoutKind.Sequential)] struct Accent {public int state,flags; public uint color; public int anim;}
    [StructLayout(LayoutKind.Sequential)] struct Data {public int attribute; public IntPtr data; public int length;}
    [StructLayout(LayoutKind.Sequential)] public struct RectI {public int l,t,r,b;}
    [DllImport("user32")] static extern bool SetWindowCompositionAttribute(IntPtr w,ref Data a);
    [DllImport("user32")] static extern int SetWindowRgn(IntPtr w,IntPtr r,bool paint);
    [DllImport("gdi32")] static extern IntPtr CreateRoundRectRgn(int x,int y,int r,int b,int rx,int ry);
    [DllImport("gdi32")] static extern bool DeleteObject(IntPtr o);
    [DllImport("user32")] public static extern bool GetWindowRect(IntPtr w,out RectI r);
    [DllImport("user32")] public static extern IntPtr GetForegroundWindow();
    [DllImport("user32")] public static extern bool SetForegroundWindow(IntPtr w);
    [DllImport("user32")] public static extern bool ShowWindowAsync(IntPtr w,int n);
    [DllImport("user32")] public static extern bool IsIconic(IntPtr w);
    [DllImport("user32")] public static extern bool IsWindow(IntPtr w);
    [DllImport("user32")] static extern bool IsWindowVisible(IntPtr w);
    [DllImport("user32")] static extern int GetWindowLong(IntPtr w,int index);
    [DllImport("user32")] static extern int SetWindowLong(IntPtr w,int index,int value);
    [DllImport("user32")] static extern IntPtr GetWindow(IntPtr w,int cmd);
    [DllImport("user32")] static extern uint GetWindowThreadProcessId(IntPtr h,out int pid);
    [DllImport("user32",CharSet=CharSet.Unicode)] static extern int GetWindowText(IntPtr w,StringBuilder s,int n);
    [DllImport("user32",CharSet=CharSet.Unicode)] static extern int GetClassName(IntPtr w,StringBuilder s,int n);
    [DllImport("user32")] static extern IntPtr GetClassLongPtrW(IntPtr w,int index);
    [DllImport("user32")] static extern IntPtr SendMessageTimeout(IntPtr w,uint msg,IntPtr p,IntPtr l,uint flags,uint timeout,out IntPtr result);
    [DllImport("dwmapi")] static extern int DwmGetWindowAttribute(IntPtr w,int key,out int result,int size);
    delegate bool EnumFn(IntPtr w,IntPtr p);
    [DllImport("user32")] static extern bool EnumWindows(EnumFn fn,IntPtr p);
    static readonly int Self=Process.GetCurrentProcess().Id;
    public static void Tool(IntPtr h) {SetWindowLong(h,-20,GetWindowLong(h,-20)|0x80);}
    // Use the shell's blur compositor for the dock itself.
    public static void ClearGlass(IntPtr h) {Glass(h,0,1,false);SetWindowRgn(h,IntPtr.Zero,true);}
    public static bool Glass(IntPtr h,double radius,double scale,bool enable) {
        RectI r; GetWindowRect(h,out r);
        int d=(int)Math.Round(radius*scale*2);
        IntPtr clip=CreateRoundRectRgn(0,0,r.r-r.l+1,r.b-r.t+1,d,d);
        if(clip!=IntPtr.Zero && SetWindowRgn(h,clip,true)==0) DeleteObject(clip);
        var a=new Accent{state=enable ? 3 : 0};
        var info=new Data{attribute=19,length=Marshal.SizeOf(a)};
        info.data=Marshal.AllocHGlobal(info.length);
        try { Marshal.StructureToPtr(a,info.data,false);return SetWindowCompositionAttribute(h,ref info)&&enable; }
        catch(EntryPointNotFoundException){return false;}
        finally {Marshal.FreeHGlobal(info.data);}
    }
    [DllImport("user32.dll")] static extern bool IsZoomed(IntPtr h);
    public static bool Fullscreen(IntPtr h,Forms.Screen monitor) {
        // A maximized borderless desktop app can occupy the entire second
        // monitor when the primary monitor alone carries a taskbar.
        if(IsZoomed(h)){
            int style=GetWindowLong(h,-16);
            if((style&0x00C00000)==0x00C00000||(style&unchecked((int)0x80000000))==0)return false;
        }
        if(h==IntPtr.Zero||IsIconic(h))return false;
        var cls=new StringBuilder(100);GetClassName(h,cls,100);
        if(new[]{"Progman","WorkerW","Shell_TrayWnd","Shell_SecondaryTrayWnd"}.Contains(cls.ToString()))return false;
        RectI r;var b=monitor.Bounds;
        return GetWindowRect(h,out r)&&r.l<=b.Left&&r.t<=b.Top&&r.r>=b.Right&&r.b>=b.Bottom;
    }
    public static bool ExplorerFolderClass(string cls){return String.Equals(cls,"CabinetWClass",StringComparison.OrdinalIgnoreCase)||String.Equals(cls,"ExploreWClass",StringComparison.OrdinalIgnoreCase);}
    public static List<TaskItem> Windows() {
        var list=new List<TaskItem>(); var name=new StringBuilder(512);var cls=new StringBuilder(128);
        EnumWindows((w,p)=>{
            if(!IsWindowVisible(w))return true;
            cls.Clear();GetClassName(w,cls,cls.Capacity);string windowClass=cls.ToString();
            if(new[]{"Progman","WorkerW","SHELLDLL_DefView","Shell_TrayWnd","Shell_SecondaryTrayWnd","NotifyIconOverflowWindow","TopLevelWindowForOverflowXamlIsland","TaskListThumbnailWnd","#32768"}.Contains(windowClass,StringComparer.OrdinalIgnoreCase))return true;
            int pid; GetWindowThreadProcessId(w,out pid); if(pid==Self)return true;
            int ex=GetWindowLong(w,-20),cloaked;
            if((ex&0x08000080)!=0||((ex&0x40000)==0&&GetWindow(w,4)!=IntPtr.Zero))return true;
            if(GetWindowText(w,name,512)==0||name.ToString()=="Program Manager")return true;
            if(DwmGetWindowAttribute(w,14,out cloaked,4)==0&&cloaked!=0)return true;
            list.Add(new TaskItem{Handle=w,Title=name.ToString(),Pid=pid,ClassName=windowClass,Key=ExplorerFolderClass(windowClass)?"explorer":null});
            return true;
        },IntPtr.Zero);
        return list;
    }
    public static ImageSource Icon(IntPtr h) {
        try {
            IntPtr ic;SendMessageTimeout(h,0x7f,(IntPtr)1,IntPtr.Zero,2,35,out ic);
            if(ic==IntPtr.Zero)ic=GetClassLongPtrW(h,-14);
            if(ic==IntPtr.Zero)SendMessageTimeout(h,0x7f,IntPtr.Zero,IntPtr.Zero,2,35,out ic);
            if(ic!=IntPtr.Zero) {var b=Imaging.CreateBitmapSourceFromHIcon(ic,Int32Rect.Empty,BitmapSizeOptions.FromEmptyOptions());b.Freeze();return b;}
        }catch(Exception){}
        return null;
    }
    public static ImageSource FileIcon(string path) {
        try {
            using(var ico=System.Drawing.Icon.ExtractAssociatedIcon(path)){
                if(ico!=null){var im=Imaging.CreateBitmapSourceFromHIcon(ico.Handle,Int32Rect.Empty,BitmapSizeOptions.FromEmptyOptions());im.Freeze();return im;}
            }
        }catch(Exception){}
        return null;
    }
}
class TaskItem
{
    public IntPtr Handle;
    public string Title;
    public string Key;
    public string ClassName;
    public int Pid;
    public ImageSource Icon;
}

class Entry
{
    public string Path, Name, IconFile;
    public string Key;
    public ImageSource Icon;
    public Entry(string p) { Path = p; Name = System.IO.Path.GetFileNameWithoutExtension(p); }
}
class Prefs {
    public string Language="ru";
    public bool LightTheme,UnifiedIslands;
    public HashSet<string> HiddenImports = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    public List<string> PinOrder=new List<string>();
    public List<string> IslandOrder=new List<string>();
    public int Shade=0, Screen=0;
    public bool Top,Compact,Motion=true,AutoSize=true,WindowsGlass=true,ReplaceBar,BarGlass=true,StartGlass=true,AppsGlass=true,WaterOn=true,Optics,MusicVisualizer=true,EdgeAutoHide=true,GlassFolders=true,DesktopWaves;
    public bool NotificationIsland=true,QuietNotifications,HardwareIsland=true,DotIsland=true,SecurityIsland=true;
    public bool ConnectivityIsland=true;
    public string DotName="",DotUrl="",UpdateFeed=ReleaseFeedDefault();
    static string ReleaseFeedDefault(){
        try{
            using(var stream=Assembly.GetExecutingAssembly().GetManifestResourceStream("Kaplya.ReleaseFeed.txt")){
                if(stream==null)return "";
                using(var reader=new StreamReader(stream,Encoding.UTF8)){
                    string value=reader.ReadToEnd().Trim();Uri uri;
                    return value.Length<=600&&Uri.TryCreate(value,UriKind.Absolute,out uri)&&uri.Scheme==Uri.UriSchemeHttps&&String.IsNullOrEmpty(uri.UserInfo)?value:"";
                }
            }
        }catch{return "";}
    }
    public bool LaunchAtLogin=true;
    public bool HideExplorerTips=true;
    public int FrameRate=60;
    public int GlassLevel=1,Brilliance=1;
    public int Mask {get{return (WindowsGlass?1:0)|(BarGlass&&!ReplaceBar?2:0)|(StartGlass?4:0)|(AppsGlass?8:0)|(Motion&&WaterOn?16:0)|(GlassLevel<<5)|(Optics&&Motion&&WaterOn?128:0)|(Brilliance==0?256:Brilliance==2?512:0)|(DesktopWaves&&Motion&&WaterOn?1024:0)|(HideExplorerTips&&GlassFolders?2048:0)|(FrameRate==120?4096:FrameRate==180?8192:0);} }
    public List<Entry> Pins=new List<Entry>();
    string file=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"KaplyaDock","preferences.txt");
#if CHECK
    internal void UseTestFile(string path){file=path;}
#endif
    // Preserve legacy profiles. Only custom URLs need user-bound protection.
    static string SealUrl(string name,string value){
        if(String.IsNullOrEmpty(value)||value==UpdatePackage.Feed)return name+"="+value;
        byte[] data=Encoding.UTF8.GetBytes(value);
        try{
            return name+"-dpapi="+Convert.ToBase64String(System.Security.Cryptography.ProtectedData.Protect(
                data,Encoding.UTF8.GetBytes("Kaplya."+name),System.Security.Cryptography.DataProtectionScope.CurrentUser));
        }finally{Array.Clear(data,0,data.Length);}
    }
    static string UnsealUrl(string name,string encoded){
        try{
            byte[] bytes=System.Security.Cryptography.ProtectedData.Unprotect(Convert.FromBase64String(encoded),
                Encoding.UTF8.GetBytes("Kaplya."+name),System.Security.Cryptography.DataProtectionScope.CurrentUser);
            try{return Encoding.UTF8.GetString(bytes);}finally{Array.Clear(bytes,0,bytes.Length);}
        }catch(System.Security.Cryptography.CryptographicException){return "";}catch(FormatException){return "";}
    }
    internal void SecureOldUrls(){
        foreach(string path in new[]{file,file+".bak"}){
            string tmp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
            try{
                if(!File.Exists(path)||(File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0)continue;
                string[] lines=File.ReadAllLines(path);bool changed=false;
                for(int i=0;i<lines.Length;i++){
                    foreach(string name in new[]{"update-feed","dot-url"}){
                        if(!lines[i].StartsWith(name+"=",StringComparison.Ordinal))continue;
                        string next=SealUrl(name,lines[i].Substring(name.Length+1).Trim());
                        if(next!=lines[i]){lines[i]=next;changed=true;}
                    }
                }
                if(changed){
                    using(var fs=new FileStream(tmp,FileMode.CreateNew,FileAccess.Write,FileShare.None))
                    using(var writer=new StreamWriter(fs,Encoding.UTF8))foreach(var l in lines)writer.WriteLine(l);
                    File.Replace(tmp,path,null);
                }
            }catch(Exception e){System.Diagnostics.Debug.WriteLine("Settings migration: "+e.GetType().Name);}
            finally{try{if(File.Exists(tmp))File.Delete(tmp);}catch{}}
        }
    }
    void Commit(List<string> lines){
        string temp=file+"."+Guid.NewGuid().ToString("N")+".tmp";
        try{
            using(var stream=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None,4096,FileOptions.WriteThrough))
            using(var writer=new StreamWriter(stream,Encoding.UTF8)){
                foreach(string line in lines)writer.WriteLine(line);
                writer.Flush();stream.Flush(true);
            }
            SecureOldUrls();
            if(File.Exists(file))File.Replace(temp,file,file+".bak");
            else File.Move(temp,file);
        }finally{if(File.Exists(temp))File.Delete(temp);}
    }
    public static bool Allowed(string p){
        if(BarShortcuts.IsPackagedEntry(p))return true;
        return !string.IsNullOrEmpty(p)&&p.Length>3&&p[1]==':'&&p[2]=='\\'&&new[]{".exe",".lnk"}.Contains(Path.GetExtension(p).ToLowerInvariant())&&File.Exists(p);
    }
    internal void DefaultPrivacyForNewProfile(){
        if(!File.Exists(file)&&!File.Exists(file+".bak"))MusicVisualizer=NotificationIsland=Optics=false;
    }
    public void Read(bool lazyIcons=false){
        try {
            var entries=File.Exists(file)?File.ReadAllLines(file):new string[0];
            bool damaged=entries.Length==0||entries.Any(s=>s.IndexOf('\0')>=0);
            if(damaged){
                if(!File.Exists(file+".bak"))return;
                entries=File.ReadAllLines(file+".bak");
                if(entries.Any(s=>s.IndexOf('\0')>=0))return;
            }
            foreach(string line in entries){
                if(line.StartsWith("island-order=",StringComparison.Ordinal)){
                    var allowed=new[]{"leading","apps","dot","music","hardware","connectivity","right"};
                    IslandOrder=line.Substring(13).Split(',').Where(id=>allowed.Contains(id)).Distinct().ToList();
                }
                if(line.StartsWith("pin-order=",StringComparison.Ordinal)){
                    var value=line.Substring(10);
                    if(!String.IsNullOrWhiteSpace(value)&&PinOrder.Count<256&&!PinOrder.Contains(value,StringComparer.OrdinalIgnoreCase))PinOrder.Add(value);
                }
                if(line.StartsWith("hidden-import="))
    {
        var value = line.Substring(14).Trim();
        if (!string.IsNullOrEmpty(value))
        {
            HiddenImports.Add(value);
        }
    }
                if(line=="top")Top=true;
                if(line=="compact")Compact=true;
                if(line=="still")Motion=false;
                if(line=="fixed")AutoSize=false;
                if(line=="no-glass")WindowsGlass=false;
                if(line=="keep-windows-bar")ReplaceBar=false;
                if(!damaged&&line=="hide-windows-bar")ReplaceBar=true;
                if(line=="no-bar-glass")BarGlass=false;
                if(line=="no-menu-glass")StartGlass=false;
                if(line=="no-app-glass")AppsGlass=false;
                if(line=="no-water")WaterOn=false;
                if(!damaged&&line=="local-optics")Optics=true;
                if(line=="gentle-ripple")Brilliance=0;
                if(line=="bright-ripple")Brilliance=2;
                if(line=="clear-glass")GlassLevel=0;
                if(line=="soft-glass")GlassLevel=2;
                if(line=="no-music")MusicVisualizer=false;
                if(line=="no-edge-hide")EdgeAutoHide=false;
                if(line=="no-glass-folders")GlassFolders=false;
                if(line=="language=en")Language="en";else if(line=="language=ru")Language="ru";
                if(line=="light-theme")LightTheme=true;
                if(line=="no-autostart")LaunchAtLogin=false;
                if(line=="show-explorer-tips")HideExplorerTips=false;
                if(line.StartsWith("frame-rate=")&&int.TryParse(line.Substring(11),out int fps)&&(fps==60||fps==120||fps==180))FrameRate=fps;
                if(line=="unified-islands")UnifiedIslands=true;
                if(line=="no-notice-island")NotificationIsland=false;
                if(line=="quiet-notice-island")QuietNotifications=true;
                if(line=="no-hardware-island")HardwareIsland=false;
                if(line=="no-dot-island")DotIsland=false;
                if(line=="no-security-island")SecurityIsland=false;
                if(line=="no-connectivity-island")ConnectivityIsland=false;
                if(line.StartsWith("dot-name=",StringComparison.Ordinal))DotName=new string(line.Substring(9).Where(c=>!Char.IsControl(c)).Take(28).ToArray());
                if(line.StartsWith("dot-url-dpapi=",StringComparison.Ordinal))DotUrl=UnsealUrl("dot-url",line.Substring("dot-url-dpapi=".Length));
                if(line.StartsWith("update-feed-dpapi=",StringComparison.Ordinal))UpdateFeed=UnsealUrl("update-feed",line.Substring("update-feed-dpapi=".Length));
                if(line.StartsWith("dot-url=",StringComparison.Ordinal))DotUrl=line.Substring(8).Trim();
                if(line.StartsWith("update-feed=",StringComparison.Ordinal))UpdateFeed=line.Substring(12).Trim();
                if(line=="desktop-waves")DesktopWaves=true;
                int i;
                if(line.StartsWith("shade=")&&int.TryParse(line.Substring(6),out i)&&i>=0&&i<=2)Shade=i;
                if(line.StartsWith("screen=")&&int.TryParse(line.Substring(7),out i)&&i>=0)Screen=i;
                if(line.StartsWith("pin=")&&Pins.Count<10){
                    var path=line.Substring(4);
                    var saved=lazyIcons?(Allowed(path)?new Entry(path):null):BarShortcuts.PinEntry(path);
                    if(saved!=null)Pins.Add(saved);
                }
            }
        } catch(IOException){}catch(UnauthorizedAccessException){}
    }
    public void Save(){
        try{
            Directory.CreateDirectory(Path.GetDirectoryName(file));
            var lines=new List<string>{"shade="+Shade,"screen="+Screen};
            if(Top)lines.Add("top");if(Compact)lines.Add("compact");if(!Motion)lines.Add("still");if(!AutoSize)lines.Add("fixed");if(!WindowsGlass)lines.Add("no-glass");lines.Add(ReplaceBar?"hide-windows-bar":"keep-windows-bar");
            if(!BarGlass)lines.Add("no-bar-glass");if(!StartGlass)lines.Add("no-menu-glass");
            if(!AppsGlass)lines.Add("no-app-glass");if(!WaterOn)lines.Add("no-water");if(Optics)lines.Add("local-optics");
            if(Brilliance!=1)lines.Add(Brilliance==0?"gentle-ripple":"bright-ripple");
            if(GlassLevel!=1)lines.Add(GlassLevel==0?"clear-glass":"soft-glass");
            if(!MusicVisualizer)lines.Add("no-music");
            if(!EdgeAutoHide)lines.Add("no-edge-hide");
            if(!GlassFolders)lines.Add("no-glass-folders");
            lines.Add("language="+Language);
            if(LightTheme)lines.Add("light-theme");
            if(!LaunchAtLogin)lines.Add("no-autostart");
            if(!HideExplorerTips)lines.Add("show-explorer-tips");
            if(FrameRate!=60)lines.Add("frame-rate="+FrameRate);
            if(UnifiedIslands)lines.Add("unified-islands");
            if(!NotificationIsland)lines.Add("no-notice-island");
            if(QuietNotifications)lines.Add("quiet-notice-island");
            if(!HardwareIsland)lines.Add("no-hardware-island");
            if(!DotIsland)lines.Add("no-dot-island");
            if(!SecurityIsland)lines.Add("no-security-island");
            if(!ConnectivityIsland)lines.Add("no-connectivity-island");
            if(!String.IsNullOrEmpty(DotName))lines.Add("dot-name="+DotName);
            if(!String.IsNullOrEmpty(DotUrl))lines.Add(SealUrl("dot-url",DotUrl));
            if(!String.IsNullOrEmpty(UpdateFeed)||!String.IsNullOrEmpty(ReleaseFeedDefault()))lines.Add(SealUrl("update-feed",UpdateFeed));
            if(DesktopWaves)lines.Add("desktop-waves");
            var sortedImports = HiddenImports.OrderBy(x => x).ToList();
foreach (var import in sortedImports)
{
    lines.Add($"hidden-import={import}");
}
            if(IslandOrder.Count>0)lines.Add("island-order="+String.Join(",",IslandOrder));
            lines.AddRange(PinOrder.Select(path=>"pin-order="+path));
            lines.AddRange(Pins.Select(e=>"pin="+e.Path));Commit(lines);
        }catch(Exception e){MessageBox.Show(Art.L("Не удалось записать настройки.\n")+e.Message,"Капля");}
    }
}
// A single curved highlight flows between the dock buttons.
class LiquidLens:Grid {
    TranslateTransform shift=new TranslateTransform();
    ScaleTransform stretch=new ScaleTransform();
    bool showing;
    public LiquidLens(double h){
        IsHitTestVisible=false;VerticalAlignment=VerticalAlignment.Center;HorizontalAlignment=HorizontalAlignment.Left;
        Height=h;Width=h;Opacity=0;RenderTransformOrigin=new Point(.5,.5);
        var tr=new TransformGroup();tr.Children.Add(stretch);tr.Children.Add(shift);RenderTransform=tr;
        this.Add(Round(h/2,Grad(90,"75FFFFFF","1BDDF6FF","0D74CAFF","3C72DAFF","69DCFFFF"),Grad(80,"EEFFFFFF","5BF2FAFF","1BD5F5FF","C0DEFFFF"),1));
        this.Add(Round(h/2,Glow("7FCDFFFF",.25,.96,.72,.25),Glow("FFFFFFFE",.27,.05,.35,.35),2));
        this.Add(Round(h/2,null,Glow("C4FFFFFF",.78,.94,.32,.31),2.5)).Margin=new Thickness(1);
        var shine=this.Add(Round(h/2,Grad(90,"49FFFFFF","13EBFBFF","00FFFFFF")));
        shine.Margin=new Thickness(6,3,6,h*.48);
    }
    public void Flow(double center,double width,bool motion,bool soft=false,bool fixedBounds=false){
        var target=center-width/2;
        var dist=Math.Abs(shift.X-target);Width=width;
        if(fixedBounds){
            stretch.BeginAnimation(ScaleTransform.ScaleXProperty,null);stretch.BeginAnimation(ScaleTransform.ScaleYProperty,null);stretch.ScaleX=stretch.ScaleY=1;
        }else if(showing&&motion&&dist>1){
            var duration=TimeSpan.FromMilliseconds(240);
            stretch.BeginAnimation(ScaleTransform.ScaleXProperty,new DoubleAnimation(1.17,1,duration){EasingFunction=new CubicEase{EasingMode=EasingMode.EaseOut}});
            stretch.BeginAnimation(ScaleTransform.ScaleYProperty,new DoubleAnimation(.92,1,duration){EasingFunction=new CubicEase{EasingMode=EasingMode.EaseOut}});
        }
        Anim(shift,TranslateTransform.XProperty,target,200,showing&&motion&&!fixedBounds);
        if(motion) BeginAnimation(OpacityProperty,new DoubleAnimation(soft?.58:1,TimeSpan.FromMilliseconds(soft?205:120)));
        else {BeginAnimation(OpacityProperty,null);Opacity=soft?.58:1;}
        showing=true;
    }
    public void Fade(bool motion){showing=false;BeginAnimation(OpacityProperty,new DoubleAnimation(0,TimeSpan.FromMilliseconds(motion?240:0)));}
}
static class Art {
    public static bool English {get;private set;}
    public static void SetLanguage(string language){English=String.Equals(language,"en",StringComparison.Ordinal);}
    public static CultureInfo UiCulture {get{return English?CultureInfo.GetCultureInfo("en-US"):CultureInfo.GetCultureInfo("ru-RU");}}
    static readonly Dictionary<string,string> LanguageMap=new Dictionary<string,string>(StringComparer.Ordinal){
        ["Капля · Меню"]="Kaplya · Menu",
        ["Не удалось записать настройки.\n"]="Could not save settings.\n",
        ["Не удалось изменить оформление Windows.\n"]="Could not change Windows appearance.\n",
        ["Не удалось переключить панель Windows.\n"]="Could not change taskbar visibility.\n",
        ["Системное стекло остановлено. Для повторного запуска измени настройку стекла Windows."]="Windows glass stopped. Change a Windows glass setting to restart it.",
        ["Нужен HTTPS-адрес описания релиза."]="Enter an HTTPS address for the release manifest.",
        ["Сервер не вернул описание релиза."]="The server did not return the release manifest.",
        ["Описание релиза слишком большое."]="The release manifest is too large.",
        ["Некорректное описание версии."]="Invalid release manifest.",
        ["Закреплено в «Капле»"]="Pinned to Kaplya",
        ["С панели задач Windows"]="From the Windows taskbar",
        ["Загружаю ярлыки…"]="Loading shortcuts…",
        ["Все доступные значки уже на панели"]="All available icons are on the dock",
        ["Все окна"]="All windows",
        ["Рабочий стол не найден."]="Desktop not found.",
        ["Слишком много одноименных папок."]="Too many folders with the same name.",
        ["Не удалось создать папку Капли. "]="Could not create a Kaplya folder. ",
        ["Не удалось создать папку. "]="Could not create the folder. ",
        ["Громкость Windows"]="Windows volume",
        ["Не удалось открыть громкость. "]="Could not open the volume controls. ",
        ["Сейчас не удалось определить приложение, которое воспроизводит звук."]="Could not identify the app playing audio.",
        ["Не удалось открыть проигрыватель из фона.\nМедиасессия: "]="Could not bring the player to the foreground.\nMedia session: ",
        ["(нет)"]="(none)",
        ["\nПроцесс: "]="\nProcess: ",
        ["Не удалось определить источник звука. "]="Could not identify the audio source. ",
        ["Спектр звука • предыдущий / пауза / следующий"]="Audio spectrum • previous / pause / next",
        ["Визуализатор. Один клик: громкость. Два: источник звука."]="Visualizer. Click for volume. Double-click to open the audio source.",
        ["Спектр системного звука • предыдущий / пауза / следующий\n"]="System audio spectrum • previous / pause / next\n",
        ["Ожидание аудио"]="Waiting for audio",
        ["Ошибка WASAPI: "]="WASAPI error: ",
        ["Захват стандартного устройства вывода включен"]="Listening to the default audio output",
        ["Другое приложение"]="Other app",
        ["Непрочитанные в приложениях (не центр Windows): "]="Unread in apps (excluding Windows notifications): ",
        ["Достигнут лимит: 10 собственных закрепленных приложений. Сначала убери одно из них."]="You can pin up to 10 custom apps. Unpin one first.",
        ["Не удалось определить запускаемый ярлык приложения."]="Could not find a shortcut to launch this app.",
        ["Не удалось определить ярлык"]="Shortcut unavailable",
        ["Убрать из панели задач"]="Unpin from Kaplya",
        ["Закрепить на панели задач жидкого стекла"]="Pin to Kaplya",
        ["Капля · Ярлык"]="Kaplya · Shortcut",
        ["Изображение превышает 80 МБ."]="The image exceeds 80 MB.",
        ["Предыдущий фон пока не сохранён."]="No previous wallpaper saved yet.",
        ["Оформление ещё восстанавливается."]="Windows appearance is still being restored.",
        ["Предыдущая сессия ещё завершается."]="The previous session is still closing.",
        ["Капля · "]="Kaplya · ",
        ["Язык"]="Language",
        ["Панель Капли"]="Kaplya dock",
        ["Стекло панели"]="Dock glass",
        ["Чистое"]="Clear",
        ["Дымчатое"]="Smoked",
        ["Плотное"]="Opaque",
        ["Расположение"]="Position",
        ["Положение"]="Position",
        ["Сверху"]="Top",
        ["Снизу"]="Bottom",
        ["Экран "]="Display ",
        ["Экран"]="Display",
        ["Размер"]="Size",
        ["При наведении"]="On hover",
        ["Обычный"]="Normal",
        ["Маленький"]="Small",
        ["Блики и анимация"]="Highlights & motion",
        ["Островки"]="Islands",
        ["Вид островков"]="Island layout",
        ["Раздельные"]="Separate",
        ["Один общий"]="Unified",
        ["Музыкальный островок"]="Music island",
        ["Автоскрытие над окнами"]="Auto-hide over windows",
        ["Островок ChatGPT"]="ChatGPT island",
        ["Датчики производительности"]="Performance sensors",
        ["Уведомления и метки ярлыков"]="Notifications & badges",
        ["Безопасность Windows"]="Windows Security",
        ["Жидкое стекло Windows"]="Windows liquid glass",
        ["Стекло Windows"]="Windows glass",
        ["Стекло панели «Капля»"]="Kaplya dock glass",
        ["Прозрачность"]="Transparency",
        ["Прозрачность Windows и панели"]="Windows & dock transparency",
        ["Прозрачное"]="Transparent",
        ["Среднее"]="Medium",
        ["Области стекла"]="Glass areas",
        ["Панель задач"]="Taskbar",
        ["Пуск и поиск"]="Start & search",
        ["Проводник"]="File Explorer",
        ["Окна Windows"]="Windows apps",
        ["Кисть и капли"]="Ripples & drops",
        ["Капли на рабочем столе"]="Desktop drops",
        ["Яркость капли в Windows"]="Windows drop brightness",
        ["Мягкая"]="Soft",
        ["Заметная"]="Moderate",
        ["Яркая"]="Bright",
        ["Преломление в окнах Windows"]="Window refraction",
        ["Управление"]="Controls",
        ["Панель и приложения"]="Dock & apps",
        ["Папки Капли на рабочем столе"]="Kaplya desktop folders",
        ["Вернуть панель задач Windows"]="Restore Windows taskbar",
        ["Скрыть панель задач Windows"]="Hide Windows taskbar",
        ["Закреплённые приложения"]="Pinned apps",
        ["Параметры Windows"]="Windows settings",
        ["Как пользоваться"]="How to use",
        ["ПКМ по ярлыку — закрепить или убрать. Зажми и перетащи ярлык, чтобы изменить порядок. Один клик по спектру — громкость; два — играющее приложение."]="Right-click to pin or remove. Hold and drag to reorder. Click the music island once for volume, twice for the playing app.",
        ["Выйти из Капли"]="Exit Kaplya",
        ["Сбросить порядок островков"]="Reset island order",
        ["Автозагрузка при входе в Windows"]="Start when I sign in to Windows",
        ["Скрывать подсказки Windows"]="Hide Windows tooltips",
        ["Частота жидкой анимации"]="Liquid animation rate",
        ["Тема Капли"]="Kaplya theme",
        ["Тёмная"]="Dark",
        ["Светлая"]="Light",
        ["Фон рабочего стола"]="Desktop wallpaper",
        ["Пуск Капли · Ctrl+Alt+Пробел"]="Kaplya Start · Ctrl+Alt+Space",
        ["Пуск Капли"]="Kaplya Start",
        ["Настройки Капли"]="Kaplya settings",
        ["Поиск приложений"]="Search apps",
        ["Ещё · окна и ярлыки"]="More · windows & shortcuts",
        ["Календарь и таймер"]="Calendar & timer",
        ["Быстрые настройки"]="Quick settings",
        ["Пуск"]="Start",
        ["Настройки"]="Settings",
        ["Открытые окна"]="Open windows",
        ["Ещё"]="More",
        ["Поиск"]="Search",
        ["Календарь"]="Calendar",
        ["Производительность"]="Performance",
        ["Производительность ПК"]="PC performance",
        ["Уведомления"]="Notifications",
        ["Фоновые приложения"]="Background apps",
        ["Обновления"]="Updates",
        ["Закрыть"]="Close",
        ["Приложения"]="Apps",
        ["Название окна"]="Window title",
        ["Найти приложение или окно"]="Find an app or window",
        ["Закрепить"]="Pin",
        ["Открепить"]="Unpin",
        ["Закреплённые"]="Pinned",
        ["Закреплено"]="Pinned",
        ["Окна"]="Windows",
        ["Быстрый доступ"]="Quick access",
        ["Все приложения"]="All apps",
        ["Калькулятор"]="Calculator",
        ["Звук"]="Sound",
        ["Приложения из меню «Пуск»"]="Start menu apps",
        ["Ищу ярлыки…"]="Finding shortcuts…",
        ["Нет открытых окон"]="No open windows",
        ["Ничего не найдено"]="No results",
        ["Закрепить на панели"]="Pin to dock",
        ["Приложения и ярлыки|*.exe;*.lnk"]="Apps and shortcuts|*.exe;*.lnk",
        ["Переместить на следующий экран"]="Move to the next display",
        ["Рябь при движении и круги от капли при нажатии"]="Ripples on movement and splash on click",
        ["Участок до 224 × 144 пикселей у курсора обрабатывается в памяти без сохранения"]="Up to 224 × 144 pixels near the pointer are processed in memory, never saved",
        ["Следующий месяц"]="Next month",
        ["Предыдущий месяц"]="Previous month",
        ["Предыдущая страница"]="Previous page",
        ["Следующая страница"]="Next page",
        ["Сегодня"]="Today",
        ["Таймер"]="Timer",
        ["Сброс"]="Reset",
        [" мин"]=" min",
        ["Готово!"]="Done!",
        ["Время вышло"]="Time is up",
        ["ПН"]="MON",
        ["ВТ"]="TUE",
        ["СР"]="WED",
        ["ЧТ"]="THU",
        ["ПТ"]="FRI",
        ["СБ"]="SAT",
        ["ВС"]="SUN",
        ["Персональный помощник · два клика — ChatGPT"]="Personal assistant · double-click for ChatGPT",
        ["Персональный помощник · два клика — чат Dot"]="Personal assistant · double-click for Dot",
        ["ChatGPT запущен"]="ChatGPT is running",
        ["ChatGPT не обнаружен в фоне"]="ChatGPT is not running in the background",
        ["Перейти к чату "]="Open chat with ",
        ["Открыть приложение ChatGPT"]="Open ChatGPT",
        ["Имя твоего персонального помощника"]="Personal assistant name",
        ["Ссылка на чат Dot в ChatGPT (необязательно)"]="Dot chat URL (optional)",
        ["Сохранить имя и ссылку"]="Save name and URL",
        ["Укажи штатную HTTPS-ссылку chatgpt.com/dots."]="Enter an official HTTPS chatgpt.com/dots URL.",
        ["Хранится только указанное имя и ссылка. Общение происходит в официальном ChatGPT, с его авторизацией."]="Only the supplied name and URL are stored. Chat stays in the official signed-in ChatGPT app.",
        ["Скачать ChatGPT / Codex для Windows"]="Download ChatGPT / Codex for Windows",
        ["ПРОЦЕССОР"]="CPU",
        ["ОПЕРАТИВНАЯ ПАМЯТЬ"]="RAM",
        ["ВИДЕОКАРТА"]="GPU",
        ["Датчики обновляются каждые 2 с"]="Sensors refresh every 2 s",
        ["Вт"]="W",
        ["ГБ"]="GB",
        [" Вт"]=" W",
        [" ГБ"]=" GB",
        ["\nЗагрузка: "]="\nLoad: ",
        ["\nЗанято: "]="\nUsed: ",
        ["Обновление каждые 2 с · локальные датчики"]="Refresh every 2 s · local sensors",
        ["\n—: датчик недоступен. Для CPU включи передачу показаний WMI/Registry в уже установленном AIDA64 или WMI LibreHardwareMonitor."]="\n—: Sensor unavailable. For CPU, enable WMI/Registry sensor sharing in your installed AIDA64 or LibreHardwareMonitor.",
        ["Уведомления Windows"]="Windows notifications",
        [" активных уведомлений Windows"]=" active Windows notifications",
        ["Доступные счётчики приложений: "]="Available app counters: ",
        ["Общий счётчик не доступен в этой EXE-сборке."]="Total counter unavailable in this EXE build.",
        ["Разрешить доступ"]="Allow access",
        ["Центр уведомлений Windows"]="Windows Notification Center",
        ["Подсветка Капли: выкл."]="Kaplya indicator: off",
        ["Подсветка Капли: вкл."]="Kaplya indicator: on",
        ["Настройки баннеров Windows"]="Windows banner settings",
        ["Баннеры и «Не беспокоить» регулирует Windows. Цифры видны только там, где ОС или приложение предоставляет данные. Капля не читает текст сообщений."]="Windows manages banners and Do Not Disturb. Counts appear only when Windows or the app provides them. Kaplya does not read message text.",
        ["Уведомления Windows · двойной клик: центр Windows"]="Windows notifications · double-click for Notification Center",
        ["Фоновые приложения Капли"]="Kaplya background apps",
        ["Ярлык изменился или недоступен. Обнови список."]="Shortcut changed or is unavailable. Refresh the list.",
        ["Не удалось открыть приложение. Обнови список."]="Couldn't open the app. Refresh the list.",
        ["Поиск фоновых приложений…"]="Finding background apps…",
        ["Свёрнутые окна"]="Minimized windows",
        ["Работают в фоне"]="Running in background",
        ["Нет совпадающих фоновых приложений."]="No matching background apps.",
        ["Обновить список"]="Refresh list",
        ["Перечитать приложения"]="Refresh apps",
        ["Трей Капли показывает фоновые приложения по доступным ярлыкам. Нативные контекстные меню Windows не копируются."]="Kaplya shows background apps matched to existing shortcuts. Native Windows tray context menus are not copied.",
        ["Источник релизов ещё не настроен"]="Release source is not configured",
        ["Обновления проверяются по запросу"]="Updates are checked on request",
        ["Проверить"]="Check",
        ["Укажи источник релизов ниже."]="Set the release source below.",
        ["Проверяем…"]="Checking…",
        ["Доступна версия "]="Version available: ",
        ["Установлена актуальная версия."]="You are up to date.",
        ["Не удалось проверить: "]="Check failed: ",
        ["Обновить"]="Update",
        ["Источник обновлений"]="Update source",
        ["Укажи HTTPS-адрес манифеста. Встроенная установка доступна только из официального источника после подтверждения. Для других источников или старого формата откроется сайт."]="Enter an HTTPS manifest URL. Only the official feed allows installation after confirmation. Other feeds and older manifests open the website.",
        ["Поля update.txt: version, url. Для установки также нужны msi_url, sha256 и signature."]="The update.txt fields are version and url. Installation also requires msi_url, sha256 and signature.",
        ["Сохранить источник"]="Save source",
        ["Укажи корректную ссылку https://."]="Enter a valid HTTPS URL.",
        ["Назад в настройки"]="Back to settings",
        ["Назад к настройкам"]="Back to settings",
        ["Энергия"]="Energy",["Вдохновение"]="Dream",["Гармония"]="Balance",["Полночь"]="Midnight",
        ["Рассвет"]="Dawn",
        ["Хвойный"]="Evergreen",
        ["Обсидиан"]="Obsidian",
        ["Аметист"]="Amethyst",
        ["Океан"]="Ocean",
        ["Спокойствие"]="Calm",
        ["Тепло"]="Warmth",
        ["Сосредоточенность"]="Focus",
        ["Ночь"]="Night",
        ["Мечты"]="Dreams",
        ["Свежесть"]="Freshness",
        ["Выбери настроение рабочего стола"]="Choose a desktop mood",
        ["Фон меняется только после выбора."]="Wallpaper changes only after selection.",
        ["Не удалось изменить фон: "]="Couldn't change wallpaper: ",
        ["Установлен фон «"]="Wallpaper set: “",
        ["Выбрать своё изображение"]="Choose your image",
        ["Изображения|*.jpg;*.jpeg;*.png;*.bmp"]="Images|*.jpg;*.jpeg;*.png;*.bmp",
        ["Установлен собственный фон."]="Custom wallpaper set.",
        ["Вернуть предыдущий фон"]="Restore previous wallpaper",
        ["Предыдущий фон восстановлен."]="Previous wallpaper restored.",
        ["Настройки фона Windows"]="Windows wallpaper settings",
        ["Капля · Громкость"]="Kaplya · Volume",
        ["Капля · Сейчас играет"]="Kaplya · Now playing",
        ["Сейчас играет"]="Now playing",
        ["Название недоступно"]="Title unavailable",
        ["Исполнитель недоступен"]="Artist unavailable",
        ["Новая папка Капли"]="New Kaplya folder",
        ["Выбери категорию. Папка появится на рабочем столе."]="Choose a category. The folder will appear on your desktop.",
        ["Игры"]="Games",
        ["Заметки"]="Notes",
        ["Утилиты"]="Utilities",
        ["Проекты"]="Projects",
        ["Медиа"]="Media",
        ["Работа"]="Work",
        ["Разное"]="Miscellaneous",
        ["Отмена"]="Cancel",
        ["Открыть в Проводнике"]="Open in File Explorer",
        ["Открыть папку"]="Open folder",
        ["Пока пусто. Перетащи ярлыки или файлы в папку на рабочем столе."]="Empty for now. Drag shortcuts or files into the desktop folder.",
        ["Выбери новый локальный файл .exe или .lnk. Можно закрепить до 10 приложений."]="Choose a new local .exe or .lnk file. You can pin up to 10 apps.",
        ["Не удалось открыть приложение.\n"]="Couldn't open the app.\n",
        ["Капля уже работает. Нажми шестерёнку на панели, чтобы изменить оформление."]="Kaplya is already running. Click the gear on the dock to change appearance.",
        ["Капля уже работает. Вернуть панель задач Windows?"]="Kaplya is already running. Restore Windows taskbar?",
        ["Не удалось восстановить панель задач. Дождись запуска Проводника и снова открой Каплю."]="Couldn't restore the taskbar. Wait for File Explorer and reopen Kaplya.",
        ["Открыть окно"]="Open window",
        ["Окно недоступно"]="Window unavailable",
        ["Предпросмотр окна"]="Window preview",
        ["Предпросмотр недоступен"]="Preview unavailable",
        ["Закрыть окно"]="Close window",
        ["Свёрнутое окно"]="Minimized window",
        ["Миниатюра недоступна"]="Thumbnail unavailable",
        ["Плотность стекла"]="Glass density",
        ["Яркость капли"]="Drop brightness",
        ["Капля "]="Kaplya ",
        ["ПКМ по ярлыку — закрепить или убрать. Перетаскивание ярлыка меняет его позицию. Чтобы переместить целый островок, удерживай ЛКМ 0,5 с и перетащи; для группы ярлыков удерживай кнопку «…». Порядок сохраняется; сброс — кнопка ниже. Один клик по спектру — громкость; два — играющее приложение. Двойной клик по колокольчику — уведомления Windows."]="Right-click an icon to pin or remove it. Drag an icon to reorder. To move a whole island, hold the left mouse button for 0.5 s and drag; for the app group, hold the “…” button. Order is saved; reset it below. Click the spectrum once for volume, twice to open the player. Double-click the bell for Windows notifications.",
    };
    public static string L(string text){string value;return English&&text!=null&&LanguageMap.TryGetValue(text,out value)?value:text;}
    public static bool LightTheme;
    public static SolidColorBrush TextB(string s){
        if(!LightTheme||SystemParameters.HighContrast)return B(s);
        Color c=C(s);
        // Light glass needs opaque ink even on the most transparent setting.
        // Keep the hue of status/accent colours, but cap their brightness.
        int peak=Math.Max(c.R,Math.Max(c.G,c.B));
        int low=Math.Min(c.R,Math.Min(c.G,c.B));
        if(peak-low<45)c=Color.FromRgb(20,40,58);
        else {
            double factor=peak>82?82.0/peak:1;
            c=Color.FromRgb((byte)(c.R*factor),(byte)(c.G*factor),(byte)(c.B*factor));
        }
        return B(c.ToString().Substring(1));
    }
    // Keep input surfaces on the same contrast-aware palette as the menus.
    public static Brush InputFill(){return B(LightTheme&&!SystemParameters.HighContrast?"EFF6FBFF":"5A16253A");}
    // Separate the dock's translucent material from the frosted popup material.
    // Alpha is bounded to prevent busy wallpaper showing through menu text.
    internal static Color GlassTint(bool dock,int tone,bool panel=true){
        int i=Math.Max(0,Math.Min(2,tone));
        if(LightTheme&&!SystemParameters.HighContrast)
            return C((dock?new[]{"C8EFF7FC","D8E4F0FA","E8E7F1F7"}:new[]{"E4F2FAFF","ECEDF5FB","F4F4F9FD"})[i]);
        if(SystemParameters.HighContrast)
            return C((panel?new[]{"730D1E30","B70D1A2B","F4121B29"}:new[]{"18091B28","76131E2B","EC101A29"})[i]);
        // Bound dark glass density too: bright content behind the window
        // must not wash out the light text. Keep all three density levels.
        return C((dock?new[]{"D6091B28","DE131E2B","EC101A29"}:new[]{"E00D1E30","E80D1A2B","F4121B29"})[i]);
    }
    [ThreadStatic] static Dictionary<string,SolidColorBrush> solids;
    [ThreadStatic] static Dictionary<string,LinearGradientBrush> gradients;
    [ThreadStatic] static ControlTemplate buttonTemplate;
    static readonly FontFamily Symbols=new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets");
    public static Color C(string s){
        uint v;
        if((s.Length==6||s.Length==8)&&uint.TryParse(s,NumberStyles.HexNumber,CultureInfo.InvariantCulture,out v))
            return Color.FromArgb(s.Length==6?(byte)255:(byte)(v>>24),(byte)(v>>16),(byte)(v>>8),(byte)v);
        return (Color)ColorConverter.ConvertFromString("#"+s);
    }
    public static SolidColorBrush B(string s){
        if(solids==null)solids=new Dictionary<string,SolidColorBrush>();
        SolidColorBrush b;
        if(solids.TryGetValue(s,out b))return b;
        b=new SolidColorBrush(C(s));b.Freeze();
        if(solids.Count>=256)solids.Clear();
        return solids[s]=b;
    }
    public static LinearGradientBrush Grad(double angle,params string[] colors){
        if(gradients==null)gradients=new Dictionary<string,LinearGradientBrush>();
        string key=angle.ToString("R",CultureInfo.InvariantCulture)+":"+String.Join("/",colors);
        LinearGradientBrush existing;
        if(gradients.TryGetValue(key,out existing))return existing;
        var g=new LinearGradientBrush{StartPoint=new Point(0,0),EndPoint=new Point(Math.Cos(angle*Math.PI/180),Math.Sin(angle*Math.PI/180))};
        for(int i=0;i<colors.Length;i++)g.GradientStops.Add(new GradientStop(C(colors[i]),(double)i/(colors.Length-1)));
        g.Freeze();if(gradients.Count>=128)gradients.Clear();return gradients[key]=g;
    }
    public static RadialGradientBrush Glow(string color,double x,double y,double rx,double ry){
        var g=new RadialGradientBrush(C(color),C("00"+color.Substring(color.Length-6)));
        g.Center=g.GradientOrigin=new Point(x,y);g.RadiusX=rx;g.RadiusY=ry;return g;
    }
    public static readonly FontFamily Ui=new FontFamily("Segoe UI Variable Text, Segoe UI");
    public static readonly CultureInfo Ru=CultureInfo.GetCultureInfo("ru-RU");
    public static TextBlock Txt(string s,double n=14,string color="FFFFFF",bool bold=false){
        return new TextBlock{Text=s,FontFamily=Ui,FontSize=n,FontWeight=bold?FontWeights.SemiBold:FontWeights.Normal,Foreground=TextB(color),VerticalAlignment=VerticalAlignment.Center,TextTrimming=TextTrimming.CharacterEllipsis};
    }
    public static TextBlock Glyph(string s,double size=18,string color="F8FCFF"){
        var t=Txt(s,size,color);t.FontFamily=Symbols;t.HorizontalAlignment=HorizontalAlignment.Center;return t;
    }
    public static StackPanel Row(){return new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Center};}
    public static T Add<T>(this Panel parent,T child) where T:UIElement {parent.Children.Add(child);return child;}
    public static Border Round(double r,Brush fill,Brush stroke=null,double weight=1){
        return new Border{CornerRadius=new CornerRadius(r),Background=fill,BorderBrush=stroke,BorderThickness=new Thickness(stroke==null?0:weight)};
    }
    public static Grid Logo(double size){
        var g=new Grid{Width=size,Height=size};
        var v=g.Add(new Viewbox());var c=new Canvas{Width=48,Height=48};v.Child=c;
        Action<string,Brush> path=(s,fill)=>c.Add(new Shape{Data=Geometry.Parse(s),Fill=fill});
        var drop="M24,1 C20,8 6,20 6,29 A18,18 0 1 0 42,29 C42,20 28,8 24,1Z";
        path(drop,Grad(68,"F0FFFF","79F5FF","2EBAFF","6068FA","CCB9FF"));
        path(drop,Glow("DEFFFFFF",.23,.73,.40,.32));
        path("M8,30 C12,22 18,22 24,25 C32,30 37,25 39,22 C44,36 29,47 18,43 C12,41 8,36 8,30Z",Grad(82,"30FFFFFF","7E0750C3","C2AAFDFF"));
        path("M10,27 Q11,20 23,9 C17,20 17,24 10,27Z",B("DEFFFFFF"));
        path("M13,37 C21,44 33,40 39,30 C37,43 21,49 13,37Z",Grad(0,"50FFFFFF","FFFFFF","86B2FFFF"));
        return g;
    }
    public static Image Pic(ImageSource source,double n){
        var im=new Image{Source=source,Width=n,Height=n,Stretch=Stretch.Uniform};
        RenderOptions.SetBitmapScalingMode(im,BitmapScalingMode.HighQuality);return im;
    }
    public static void Anim(Animatable a,DependencyProperty p,double to,int ms,bool move){
        if(!move){a.BeginAnimation(p,null);a.SetValue(p,to);return;}
        a.BeginAnimation(p,new DoubleAnimation(to,TimeSpan.FromMilliseconds(ms)){EasingFunction=new CubicEase{EasingMode=EasingMode.EaseOut}});
    }
    public static Button Btn(UIElement item,string hint,double w,double h,Action click,bool motion=true,bool zoom=false,bool selected=false,bool localHover=false){
        var outer=new Grid{Width=w,Height=h,Background=Brushes.Transparent};
        var hover=outer.Add(Round(Math.Min(18,h/2),
            LightTheme&&!SystemParameters.HighContrast?Grad(75,"5CFFFFFF","386BCDEE","3DFFFFFF"):Grad(75,"28FFFFFF","166FDDFF","22FFFFFF"),
            Grad(55,"AFFFFFFF","19FFFFFF","60CAFBFF")));
        if(zoom||localHover)hover.Visibility=Visibility.Hidden;hover.Margin=new Thickness(1);hover.Opacity=selected?.95:0;
        var container=outer.Add(new Border{Child=item,VerticalAlignment=VerticalAlignment.Center,HorizontalAlignment=HorizontalAlignment.Stretch});
        if(zoom)container.Effect=new System.Windows.Media.Effects.DropShadowEffect{Color=Colors.Black,Opacity=.58,ShadowDepth=1,BlurRadius=5,Direction=270};
        var scale=new ScaleTransform(1,1);var shift=new TranslateTransform();
        var trans=new TransformGroup();trans.Children.Add(scale);trans.Children.Add(shift);
        container.RenderTransformOrigin=new Point(.5,.5);container.RenderTransform=trans;
        var b=new Button{Content=outer,Cursor=Cursors.Hand,Focusable=true,ToolTip=hint,Foreground=TextB("FFFFFF")};
        AutomationProperties.SetName(b,hint);ToolTipService.SetIsEnabled(b, false);
        if(buttonTemplate==null)buttonTemplate=new ControlTemplate(typeof(Button)){VisualTree=new FrameworkElementFactory(typeof(ContentPresenter))};
        b.Template=buttonTemplate;
        Action<bool,bool> change=(on,press)=>{
            var f=press?(localHover?.985:.91):(on&&zoom?1.19:1);
            Anim(scale,ScaleTransform.ScaleXProperty,f,180,motion);Anim(scale,ScaleTransform.ScaleYProperty,f,180,motion);
            Anim(shift,TranslateTransform.YProperty,on&&zoom?-2:0,170,motion);
            double opacity=on||selected?1:0;
            hover.BeginAnimation(UIElement.OpacityProperty,new DoubleAnimation(opacity,TimeSpan.FromMilliseconds(motion?145:0)));
        };
        b.MouseEnter+=(s,e)=>change(true,false);b.MouseLeave+=(s,e)=>change(false,false);
        b.PreviewMouseLeftButtonDown+=(s,e)=>change(true,true);
        b.PreviewMouseLeftButtonUp+=(s,e)=>change(b.IsMouseOver,false);
        b.GotKeyboardFocus+=(s,e)=>change(true,false);b.LostKeyboardFocus+=(s,e)=>change(false,false);
        b.Click+=(s,e)=>click();return b;
    }
}

class GlassWindow:Window {
    public readonly Grid Surface=new Grid(),Body=new Grid();
    Border tint,glare;
    readonly Grid glassLayer=new Grid();
    internal readonly Water water=new Water();
    internal bool Waves=true;
    RadialGradientBrush lens;
    double radius;
    protected IntPtr H;
    protected double Scale=1;
    int shade;
    bool animateTint;
    Color? lastTint;
    bool card;
    public bool Blur;
    protected bool Flexible;
    public GlassWindow(bool panel,int tone){
        card=panel;shade=tone; Title=panel?Art.L("Капля · Меню"):"Капля"; FontFamily=Ui;
        WindowStyle=WindowStyle.None;AllowsTransparency=true;Background=Brushes.Transparent;
        Topmost=true;ShowInTaskbar=false;ResizeMode=ResizeMode.NoResize;ShowActivated=panel;
        WindowStartupLocation=WindowStartupLocation.Manual;UseLayoutRounding=true;
        Content=Surface;
        Surface.Add(glassLayer);
        tint=glassLayer.Add(Round(0,B("A3152133")));
        glassLayer.Add(Round(0,Grad(90,card?"224FAFC8":"3AF8FFFF","08EBF6FF","00F8FFFF","09233549","20BBF0FF")));
        glassLayer.Add(Round(0,Glow(card?"3E44CFFE":"1644CFFE",.05,.85,.21,1.18)));
        glassLayer.Add(Round(0,Glow(card?"349C8CF6":"129C8CF6",.88,.12,.25,1.1)));
        glassLayer.Add(Round(0,null,Grad(87,"E6FFFFFF","4BFFFFFF","2AFFFFFF","59E4FAFF","ACFFFFFF"),1));
        var bevel=glassLayer.Add(Round(0,null,Grad(90,"59FFFFFF","07FFFFFF","00FFFFFF","00FFFFFF","318FBFFF"),1.5));
        bevel.Margin=new Thickness(1);
        var glint=glassLayer.Add(Round(0,null,Glow("F5FFFFFF",.22,0,.21,.42),1.6));
        var shine=glassLayer.Add(Round(0,null,Glow("ABFFFFFF",.79,1,.16,.44),1.5));
        lens=Glow("36E7FAFF",.5,.5,.16,1);glare=glassLayer.Add(Round(0,lens));glare.Opacity=0;
        // Popup text stays sharp while water refracts the glass behind it.
        water.Refract=glassLayer;
        Surface.Add(water);
        Surface.Add(Body);
        PreviewMouseMove+=(s,e)=>{if(water.IsEnabled)water.Stroke(e.GetPosition(Surface));};
        PreviewMouseLeftButtonDown+=(s,e)=>{if(water.IsEnabled)water.Splash(e.GetPosition(Surface));};
        MouseLeave+=(s,e)=>water.BreakStroke();
        Closed+=(s,e)=>water.ClearWater();
        MouseMove+=(s,e)=>{if(ActualWidth>0&&ActualHeight>0){var p=e.GetPosition(Surface);lens.Center=lens.GradientOrigin=new Point(p.X/ActualWidth,p.Y/ActualHeight);}};
        MouseEnter+=(s,e)=>glare.BeginAnimation(OpacityProperty,new DoubleAnimation(1,TimeSpan.FromMilliseconds(140)));
        MouseLeave+=(s,e)=>glare.BeginAnimation(OpacityProperty,new DoubleAnimation(0,TimeSpan.FromMilliseconds(310)));
        SourceInitialized+=(s,e)=>{H=new WindowInteropHelper(this).Handle;Native.Tool(H);Scale=PresentationSource.FromVisual(this).CompositionTarget.TransformToDevice.M11;};
        Loaded+=(s,e)=>RefreshGlass();SizeChanged+=(s,e)=>RefreshGlass();
        Surface.SizeChanged+=(s,e)=>RefreshPopupClip();
        TextOptions.SetTextFormattingMode(this,TextFormattingMode.Display);
    }
    public void Configure(double w,double h,double r,int tone,bool motion){
        Width=w;Height=h;radius=r;shade=tone;animateTint=motion;
        water.IsEnabled=Waves&&motion;
        // Preserve the dock's existing icon refraction; never distort popup text.
        water.Refract=Flexible?Body:glassLayer;
        water.Setup(w,h,r);
        foreach(var x in glassLayer.Children.OfType<Border>())x.CornerRadius=new CornerRadius(r-x.Margin.Left);
        lens.RadiusX=95/w;lens.RadiusY=95/h;glare.Visibility=motion?Visibility.Visible:Visibility.Collapsed;
        RefreshGlass();
    }
    public void SetGlassTone(int tone){shade=Math.Max(0,Math.Min(2,tone));RefreshGlass();}
    void RefreshPopupClip(){
        // Never replace the separate island shapes on the dock.
        if(Flexible||radius<=0)return;
        double w=Surface.ActualWidth>0?Surface.ActualWidth:Width;
        double h=Surface.ActualHeight>0?Surface.ActualHeight:Height;
        if(w<=0||h<=0||Double.IsNaN(w)||Double.IsNaN(h))return;
        double r=Math.Min(radius,Math.Min(w,h)/2);
        // Clip the whole WPF visual tree, including water, glints and content,
        // not merely the rounded tint Border.
        Surface.Clip=new RectangleGeometry(new Rect(0,0,w,h),r,r);
    }
    public void RefreshGlass(){
        RefreshPopupClip();
        if(H!=IntPtr.Zero&&IsLoaded){
            // A native rectangular ACCENT blur on per-pixel-alpha WPF popups
            // can paint behind the transparent rounded corners on Windows 11.
            // Keep the native rounded region and the translucent WPF renderer,
            // but disable that rectangular backdrop on these windows.
            // Ordinary DWM thumbnail destinations retain the existing path.
            if(!Flexible)Blur=Native.Glass(H,radius,Scale,!AllowsTransparency&&(card?shade!=2:shade==1)&&!SystemParameters.HighContrast);
            else if(Blur){Native.ClearGlass(H);Blur=false;}
        }
        Color target=Art.GlassTint(Flexible,shade,card);
        if(!lastTint.HasValue||lastTint.Value!=target){
            var previous=tint.Background as SolidColorBrush;
            if(lastTint.HasValue&&animateTint&&IsLoaded&&SystemParameters.ClientAreaAnimation&&previous!=null){
                var brush=new SolidColorBrush(previous.Color);
                tint.Background=brush;
                brush.BeginAnimation(SolidColorBrush.ColorProperty,new ColorAnimation(target,TimeSpan.FromMilliseconds(220)){
                    EasingFunction=new CubicEase{EasingMode=EasingMode.EaseInOut}
                });
            }else{
                tint.Background=new SolidColorBrush(target);
            }
            lastTint=target;
        }
    }
}
partial class Dock:GlassWindow {
    readonly Prefs pref;
    readonly DispatcherTimer tick=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(850)};
    readonly List<TaskItem> tasks=new List<TaskItem>();
    readonly List<Entry> catalog=new List<Entry>();
    readonly Dictionary<IntPtr,Button> taskButtons=new Dictionary<IntPtr,Button>();
    readonly Dictionary<IntPtr,Border> dots=new Dictionary<IntPtr,Border>();
    readonly Brush onDot=B("8BF7FF"),offDot=B("AFFFFFFF");
    readonly string system=Environment.SystemDirectory;
    readonly string explorer=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),"explorer.exe");
    GlassWindow panel;
    string page;
    TextBlock clock,day,remaining;
    IntPtr active;
    DateTime month=DateTime.Today,deadline;
    bool done,hidden,closing,dialog,indexed;
    Forms.Screen screen;
    Rect area;
    int spacing;

    readonly GlassSession effects=new GlassSession();
#if CHECK
    readonly SystemGlass glass=new SystemGlass();
#endif
    readonly ScaleTransform zoom=new ScaleTransform();

    double goal=1;
    const double Mini=.57;
    public double Factor {get{return zoom.ScaleX;}}
    bool moving;
    int transition;
    internal void SizeFor(bool big,bool instant=false,bool wait=false){
        double target=pref.AutoSize&&!big?Mini:1;
        if(!instant&&target==goal)return;
        goal=target;
        int id=++transition;
        double from=zoom.ScaleX;
        moving=!instant&&pref.Motion&&SystemParameters.ClientAreaAnimation&&Math.Abs(from-target)>.001;
        zoom.BeginAnimation(ScaleTransform.ScaleXProperty,null);
        zoom.BeginAnimation(ScaleTransform.ScaleYProperty,null);
        bool hold=wait&&moving;
        zoom.ScaleX=zoom.ScaleY=hold?from:target;
        if(!moving)return;
        var anim=new DoubleAnimation(from,target,TimeSpan.FromMilliseconds(big?245:285)){
            EasingFunction=new QuadraticEase{EasingMode=EasingMode.EaseInOut},FillBehavior=FillBehavior.Stop
        };
        if(hold){anim.BeginTime=TimeSpan.FromMilliseconds(230);anim.FillBehavior=FillBehavior.HoldEnd;}
        anim.Completed+=(s,e)=>{if(id==transition){moving=false;
            if(hold){zoom.ScaleX=zoom.ScaleY=target;}
        }};
        zoom.BeginAnimation(ScaleTransform.ScaleXProperty,anim);
        zoom.BeginAnimation(ScaleTransform.ScaleYProperty,anim);
    }
    void Later(){if(!closing&&pref.AutoSize&&panel==null&&!dialog&&!pinMenuOpen&&!pinDragActive&&appPreview==null&&!Surface.IsMouseOver)SizeFor(false,false,true);}
    void SetupAnimation(){
        Surface.RenderTransform=zoom;
        Surface.CacheMode=new BitmapCache(1.0){SnapsToDevicePixels=false};
        Surface.MouseEnter+=(s,e)=>{SizeFor(true);};
        Surface.MouseLeave+=(s,e)=>{if(panel==null&&!dialog&&!pinMenuOpen&&!pinDragActive&&appPreview==null)SizeFor(false,false,true);};

    }
#if CHECK
    internal SystemGlass TestGlass {get{return glass;}}
#endif
    void SetGlass(){Art.LightTheme=pref.LightTheme;
        Water.TargetFps=pref.FrameRate;
#if !CHECK
        try{effects.Apply(pref.Mask);}
        catch(Exception err){MessageBox.Show(Art.L("Не удалось изменить оформление Windows.\n")+err.Message,"Капля");}
#endif
    }
    readonly TaskbarSession session=new TaskbarSession();
    [DllImport("user32.dll")]static extern bool RegisterHotKey(IntPtr hwnd,int id,uint flags,uint vk);
    [DllImport("user32.dll")]static extern bool UnregisterHotKey(IntPtr hwnd,int id);
    bool shortcut=false;
    public void Reveal(){
        if(closing||dialog)return;
        if(hidden){hidden=false;Show();Position();}
        Open("home");
    }
    IntPtr Hotkey(IntPtr hwnd,int message,IntPtr w,IntPtr l,ref bool handled){
        if(message==0x312&&w.ToInt32()==18&&!closing&&!dialog){
            handled=true;
            Dispatcher.BeginInvoke(new Action(Reveal));
        }
        return IntPtr.Zero;
    }
    void SetReplacement(bool enabled){
#if !CHECK
        try{
            if(enabled)session.Begin();else session.Finish();
            pref.ReplaceBar=enabled;
        }catch(Exception err){
            pref.ReplaceBar=false;
            MessageBox.Show(Art.L("Не удалось переключить панель Windows.\n")+err.Message,"Капля");
        }
#endif
    }
    void StartGlass(){
#if !CHECK
        SetGlass();
        shortcut=RegisterHotKey(H,18,0x4003,0x20);
        if(shortcut)HwndSource.FromHwnd(H).AddHook(Hotkey);
        
#endif
    }
    void EndGlass(){
#if !CHECK
        if(shortcut)UnregisterHotKey(H,18);
        session.Finish();
        try{effects.Finish();}catch(InvalidOperationException){}
#endif
    }
    public Dock(Prefs options):base(false,options.Shade){
        pref=options;Art.SetLanguage(pref.Language);Art.LightTheme=options.LightTheme;SetupAnimation();SetupEdgeAutoHide();SetupGlassFolders();SetupNotificationIsland();SetupHardwareIsland();SetupDotIsland();SetupIslandDragging();SetupAppPreviews();SetupConnectivityIsland();
        SourceInitialized+=(s,e)=>{Build();};
        Loaded+=(s,e)=>{
            if(started)return;
            started=true;SizeFor(Surface.IsMouseOver,true);
            Dispatcher.BeginInvoke(DispatcherPriority.Background,new Action(()=>{
                if(closing)return;
                StartGlass();Refresh();tick.Start();Index();ReadBar();
#if !CHECK
                ResolveSavedPins();
#endif
            }));
        };
        tick.Tick+=(s,e)=>{
            if(effects.Failed){
                effects.Finish();
                MessageBox.Show(Art.L("Системное стекло остановлено. Для повторного запуска измени настройку стекла Windows."),"Капля");
            }
            if(session.Started&&!session.Running){
                SetReplacement(false);SetGlass();pref.Save();
                if(page=="settings")Open("settings",true);
            }
            if(!moving)Refresh();
        };
        MouseRightButtonUp+=(s,e)=>{if(!e.Handled)Open("settings");};
        PreviewKeyDown+=(s,e)=>{if(e.Key==Key.Escape)Dismiss();};
        AllowDrop=true;
        DragOver+=(s,e)=>{e.Effects=e.Data.GetDataPresent(DataFormats.FileDrop)?DragDropEffects.Copy:DragDropEffects.None;e.Handled=true;};
        Drop+=(s,e)=>{var files=e.Data.GetData(DataFormats.FileDrop) as string[];if(files!=null)Pin(files);};
        Closed+=(s,e)=>{closing=true;tick.Stop();Dismiss();EndGlass();Application.Current.Shutdown();};
        Width=420;Height=68;Left=SystemParameters.WorkArea.Left;Top=SystemParameters.WorkArea.Bottom-82;
    }
    // Retain pin order and object identity even if the user reorders during resolution.
    async void ResolveSavedPins(){
        var pending=pref.Pins.ToArray();
        if(pending.Length==0)return;
        var loaded=await System.Threading.Tasks.Task.Run(()=>pending.Select(p=>BarShortcuts.PinEntry(p.Path)).ToArray());
        if(closing)return;
        for(int i=0;i<pending.Length;i++){
            var pin=pending[i];var data=loaded[i];
            if(data==null||!pref.Pins.Contains(pin))continue;
            pin.Icon=data.Icon;pin.Key=data.Key;pin.Name=data.Name;
        }
        Build();refreshHome?.Invoke();
    }
    bool started;
    void MeasureScreen(){
        var all=Forms.Screen.AllScreens.OrderByDescending(x=>x.Primary).ThenBy(x=>x.Bounds.Left).ToArray();
        if(pref.Screen>=all.Length)pref.Screen=0;
        screen=all[pref.Screen>=all.Length?0:pref.Screen];
        var r=screen.WorkingArea;
        area=new Rect(r.Left/Scale,r.Top/Scale,r.Width/Scale,r.Height/Scale);


    }
    void Position(){
        Left=Math.Round(area.Left+(area.Width-Width)/2);
        Top=Math.Round(EdgePositionTop());
        if(panel!=null){
            double center;
            double left=extraCenters.TryGetValue(page??"",out center)?Left+center-panel.Width*.5:area.Left+(area.Width-panel.Width)/2;
            panel.Left=Math.Round(Math.Max(area.Left+4,Math.Min(area.Right-panel.Width-4,left)));
            panel.Top=Math.Round(pref.Top?Top+Height+10:Top-panel.Height-10);
        }
    }
    void Index(){
        System.Threading.Tasks.Task.Run(()=>{
            var found=new List<Entry>();
            foreach(var id in new[]{Environment.SpecialFolder.Programs,Environment.SpecialFolder.CommonPrograms}){
                var root=Environment.GetFolderPath(id);if(string.IsNullOrEmpty(root))continue;
                var dirs=new Stack<string>();dirs.Push(root);
                while(dirs.Count>0&&found.Count<3000){
                    var dir=dirs.Pop();
                    try{
                        foreach(var d in Directory.GetDirectories(dir))
                            if((File.GetAttributes(d)&FileAttributes.ReparsePoint)==0)dirs.Push(d);
                        CollectSteam(dir,found);
                        foreach(var p in Directory.GetFiles(dir,"*.lnk")){
                            var x=new Entry(p);var n=x.Name.ToLowerInvariant();
                            if(n.StartsWith("uninstall")||n.StartsWith("удалить"))continue;
                            found.Add(x);
                        }
                    }catch(UnauthorizedAccessException){}catch(IOException){}
                }
            }
            AddStoreApps(found);
            var sorted=found.GroupBy(x=>x.Name,StringComparer.OrdinalIgnoreCase).Select(g=>g.First()).OrderBy(x=>x.Name).ToList();
            if(!closing)Dispatcher.BeginInvoke(DispatcherPriority.Background,new Action(()=>{
                if(closing)return;
                indexed=true;catalog.AddRange(sorted);refreshHome?.Invoke();
                if((page=="home"||page=="search"||page=="library")&&searchUpdate!=null)searchUpdate();
            }));
        });
    }
    bool scanning;
    int screenCounter;
    async void Refresh(){
        if(closing||moving||scanning)return;
        var was=area;if(++screenCounter>=6){MeasureScreen();screenCounter=0;}
        if(was!=area){Position();Build();}
        var fg=Native.GetForegroundWindow();
        if(panel==null&&!dialog&&Native.Fullscreen(fg,screen)){
            UpdateTime();
            if(!hidden){hidden=true;Hide();}return;
        }
        if(hidden){hidden=false;Show();Position();RefreshGlass();SizeFor(false,true);}
        if(fg!=H&&panel==null)active=fg;
        var known=tasks.ToDictionary(t=>t.Handle,t=>Tuple.Create(t.Pid,t.Key));
        scanning=true;
        List<TaskItem> current;
        try{
            current=await System.Threading.Tasks.Task.Run(()=>{
                var result=Native.Windows();
                int newIdx = 0;
                foreach(var x in result){
                    Tuple<int,string> previous;
                    bool same=known.TryGetValue(x.Handle,out previous)&&previous.Item1==x.Pid;
                    if(Native.ExplorerFolderClass(x.ClassName))x.Key="explorer";
                    else x.Key=same?previous.Item2:BarShortcuts.ProcessKey(x.Pid);
                    if(!same){if(newIdx<40)x.Icon=Native.Icon(x.Handle);newIdx++;}
                }
                // Explorer's desktop, menus, copy dialogs, etc. must not create a folder-app tile.
                return result.Where(x=>!ExplorerKey(x.Key)||Native.ExplorerFolderClass(x.ClassName)).ToList();
            });
        }catch(Exception){return;}finally{scanning=false;}
        if(closing||moving)return;
        var live=new Dictionary<IntPtr,int>();foreach(var item in current)live[item.Handle]=item.Pid;
        bool changed=tasks.RemoveAll(x=>!live.ContainsKey(x.Handle)||live[x.Handle]!=x.Pid)>0,titleChanged=false;
        var previousTasks=tasks.ToDictionary(x=>x.Handle);
        foreach(var x in current){
            TaskItem old;
            if(previousTasks.TryGetValue(x.Handle,out old)){
                if(old.Title!=x.Title){old.Title=x.Title;titleChanged=true;}
                if(!String.Equals(old.Key,x.Key,StringComparison.OrdinalIgnoreCase)){old.Key=x.Key;changed=true;}
                old.ClassName=x.ClassName;continue;
            }
            tasks.Add(x);previousTasks[x.Handle]=x;changed=true;
        }
        if(changed)Build();
        if(titleChanged){
            foreach(var group in taskButtons.GroupBy(x=>x.Value)){
                var handles=new HashSet<IntPtr>(group.Select(x=>x.Key));
                var titles=tasks.Where(t=>handles.Contains(t.Handle)).Select(t=>t.Title).Where(t=>!String.IsNullOrWhiteSpace(t)).Distinct().ToArray();
                if(titles.Length>0)group.Key.ToolTip=String.Join("\n",titles);
            }
            UpdateAppPreviewTitles();
        }
        if((changed||titleChanged)&&panel!=null){if(page=="overflow"&&overflow!=null)DrawOverflow();else if(page=="windows"||page=="search")searchUpdate?.Invoke();}
        if(panel!=null&&!panel.IsActive&&!dialog&&!pinMenuOpen&&!IsMouseOver&&!panel.IsMouseOver)Dismiss();
        // One indicator can belong to several HWNDs. The whole group is active if any of them is foreground.
        UpdateIndicators();
        UpdateTime();
    }
    void UpdateIndicators(){
        var selected=dots.ContainsKey(active)?dots[active]:null;
        foreach(var dot in dots.Values){
            bool foreground=dot==selected;
            if(dot.Background==(foreground?onDot:offDot))continue;
            dot.Width=foreground?17:5;dot.Background=foreground?onDot:offDot;
        }
    }
    void UpdateTime(){
        var now=DateTime.Now;
        if(deadline!=default(DateTime)&&now>=deadline){deadline=default(DateTime);done=true;System.Media.SystemSounds.Asterisk.Play();}
        var s=deadline==default(DateTime)?null:(deadline-now).ToString(@"mm\:ss");
        if(clock!=null){clock.Text=now.ToString("HH:mm");day.Text=done?Art.L("Готово!"):s??now.ToString("ddd, d MMM",Art.UiCulture).Replace(".","");day.Foreground=TextB(s!=null||done?"89FFFF":"E4F5FF");}
        if(remaining!=null)remaining.Text=done?Art.L("Время вышло"):s??Art.L("Таймер");
    }
    static string AppStartingDirectory(string path){
        object shell=null,link=null;
        try{
            if(String.IsNullOrWhiteSpace(path)||!Path.IsPathRooted(path)||!File.Exists(path))return null;
            if(Path.GetExtension(path).Equals(".exe",StringComparison.OrdinalIgnoreCase))return Path.GetDirectoryName(path);
            if(!Path.GetExtension(path).Equals(".lnk",StringComparison.OrdinalIgnoreCase))return null;
            shell=Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
            link=shell.GetType().InvokeMember("CreateShortcut",BindingFlags.InvokeMethod,null,shell,new object[]{path});
            string dir=link.GetType().InvokeMember("WorkingDirectory",BindingFlags.GetProperty,null,link,null) as string;
            if(!String.IsNullOrWhiteSpace(dir)){dir=Environment.ExpandEnvironmentVariables(dir);if(Directory.Exists(dir))return dir;}
            string target=link.GetType().InvokeMember("TargetPath",BindingFlags.GetProperty,null,link,null) as string;
            if(!String.IsNullOrWhiteSpace(target)){
                target=Environment.ExpandEnvironmentVariables(target);
                if(Path.IsPathRooted(target)&&File.Exists(target)&&Path.GetExtension(target).Equals(".exe",StringComparison.OrdinalIgnoreCase))return Path.GetDirectoryName(target);
            }
        }catch{}finally{if(link!=null&&Marshal.IsComObject(link))Marshal.ReleaseComObject(link);if(shell!=null&&Marshal.IsComObject(shell))Marshal.ReleaseComObject(shell);}
        return null;
    }
    async void Run(string path,string args=""){
        Dismiss();
        try{
            var info=new ProcessStartInfo(path,args){UseShellExecute=true};
            string dir=await System.Threading.Tasks.Task.Run(()=>{
                var candidate=AppStartingDirectory(path);
                return !String.IsNullOrWhiteSpace(candidate)&&Directory.Exists(candidate)?candidate:null;
            });
            if(closing)return;
            if(dir!=null)info.WorkingDirectory=dir;
            Process.Start(info);
        }
        catch(Exception e){MessageBox.Show(Art.L("Не удалось открыть приложение.\n")+e.Message,"Капля");}
    }
    void Switch(TaskItem task){
        bool minimize=panel==null&&active==task.Handle&&!Native.IsIconic(task.Handle);
        Dismiss();
        if(!Native.IsWindow(task.Handle))return;
        if(minimize){Native.ShowWindowAsync(task.Handle,6);active=IntPtr.Zero;UpdateIndicators();return;}
        if(Native.IsIconic(task.Handle))Native.ShowWindowAsync(task.Handle,9);
        Native.SetForegroundWindow(task.Handle);active=task.Handle;UpdateIndicators();
    }
void ImportMenu(Button button, Entry pin){PinContextMenu(button,()=>pin);}    public void Build(){
        if(islandDragActive){islandRebuildPending=true;return;}if(pinDragActive){pinRebuildPending=true;return;}
        CloseConnectivityMenu();CloseAppPreview();MeasureScreen();Body.Children.Clear();taskButtons.Clear();dots.Clear();pinBadges.Clear();bellBadge=null;shieldBadge=null;islandCuts.Clear();extraCenters.Clear();visibleDockPins.Clear();
        var row=Body.Add(Row());row.HorizontalAlignment=HorizontalAlignment.Center;row.Background=Brushes.Transparent;

        bool showDot=pref.DotIsland&&area.Width>=740,showHardware=pref.HardwareIsland&&area.Width>=930;
        bool showMusic=pref.MusicVisualizer&&area.Width>=680;
        bool showNotices=pref.NotificationIsland&&area.Width>=480,showSecurity=pref.SecurityIsland&&area.Width>=530,showTray=area.Width>=590;
        bool showConnectivity=pref.ConnectivityIsland&&area.Width>=760;
        bool showNetwork=area.Width>=480;
        // Keep the expanded dock inside the selected work area, including a pin and the overflow button.
        double MinimumWidth(bool compact){
            int slot=compact?45:54;
            int slots=7+(showNotices?1:0)+(showSecurity?1:0)+(showTray?1:0)+(showNetwork?1:0);
            return slots*slot+26+(compact?84+20:95+26)+18+
                (showDot?(compact?113:133):0)+(showMusic?123:0)+(showHardware?(compact?233:281):0)+(showConnectivity?ConnectivityWidth(compact):0);
        }
        bool small=(pref.Compact&&!pref.AutoSize)||MinimumWidth(false)>area.Width;
        if(MinimumWidth(small)>area.Width)showHardware=false;
        if(MinimumWidth(small)>area.Width)showDot=false;
        if(MinimumWidth(small)>area.Width)showMusic=false;
        if(MinimumWidth(small)>area.Width)showTray=false;
        if(MinimumWidth(small)>area.Width)showSecurity=false;
        if(MinimumWidth(small)>area.Width)showNotices=false;
        if(MinimumWidth(small)>area.Width)showConnectivity=false;
        if(MinimumWidth(small)>area.Width)showNetwork=false;
        spacing=small?45:54;
        int h=small?44:52,size=small?24:29;
        var bubble=new LiquidLens(h-1);Body.Children.Insert(0,bubble);
        var dividers=new HashSet<FrameworkElement>();
        Action divider=()=>{var d=new Border{Height=h*.56,Width=1,Background=Grad(90,"10FFFFFF","86EDFAFF","10FFFFFF"),Margin=new Thickness(6,0,6,0)};row.Add(d);dividers.Add(d);};
        FrameworkElement assistantTile=showDot?DotTile(h,small):null,hardwareTile=showHardware?HardwareTile(h,small):null;
        FrameworkElement notice=showNotices?NotificationTile(h,small):null,security=showSecurity?SecurityTile(h,small):null,tray=showTray?TrayTile(h,small):null;
        FrameworkElement wifi=showConnectivity?WifiTile(h,small):null,bluetooth=showConnectivity?BluetoothTile(h,small):null,keyboard=showConnectivity?KeyboardLayoutTile(h,small):null;
        FrameworkElement network=showNetwork?NetworkIndicatorTile(h,small):null;
        int maxPins=1+Math.Max(0,(int)((area.Width-MinimumWidth(small))/spacing));
        Button Tile(UIElement icon,string hint,Action action){
            return row.Add(Btn(icon,hint,spacing,h,action,pref.Motion,true));
        }
        Tile(Logo(small?34:42),shortcut?Art.L("Пуск Капли · Ctrl+Alt+Пробел"):Art.L("Пуск Капли"),()=>Open("home"));
        var libraryTile=Tile(LibraryIcon(small?18:21),LibraryName,()=>Open("library"));
        Tile(Glyph("\uE713",small?18:21),Art.L("Настройки Капли"),()=>Open("settings"));
        Tile(Glyph("\uE721",small?18:21),Art.L("Поиск приложений"),()=>Open("search"));
        divider();
        var pins=SortDockPins(MenuPinnedEntries());
        var pinnedKeys=new HashSet<string>(pins.Select(DockPinKey),StringComparer.OrdinalIgnoreCase);
        var runningGroups=tasks.GroupBy(DockTaskKey,StringComparer.OrdinalIgnoreCase).ToDictionary(g=>g.Key,g=>g.ToList(),StringComparer.OrdinalIgnoreCase);
        var temporary=runningGroups.Where(g=>!pinnedKeys.Contains(g.Key))
            .OrderByDescending(g=>g.Key=="explorer").ThenByDescending(g=>g.Value.Any(t=>t.Handle==active)).ToList();
        int tempSlots=temporary.Count==0?0:Math.Min(temporary.Count,Math.Max(1,maxPins-pins.Count));
        int pinSlots=Math.Max(0,maxPins-tempSlots);
        var explorerPin=pins.FirstOrDefault(IsExplorerEntry);
        bool explorerRunning=explorerPin!=null&&runningGroups.ContainsKey("explorer");
        if(explorerRunning&&pinSlots==0){pinSlots=1;tempSlots=Math.Max(0,maxPins-pinSlots);}
        var shownPins=pins.Take(pinSlots).ToList();
        // If a crowded dock would hide the pinned Explorer, promote it while its folders are open.
        // This is a display-only exception: its saved pin order and ordinary drag indices stay intact.
        Entry promotedExplorer=null;
        if(explorerRunning&&shownPins.Count>0&&!shownPins.Any(IsExplorerEntry)){
            shownPins.RemoveAt(shownPins.Count-1);shownPins.Add(explorerPin);promotedExplorer=explorerPin;
        }
        visiblePins=0;visibleTasks=0;
        void AddApp(Entry entry,string key,List<TaskItem> windows,bool pinned,bool reorder=true){
            if(pinned){visibleDockPins.Add(entry.Path);visiblePins++;}
            var first=windows.FirstOrDefault(t=>t.Handle==active)??windows.FirstOrDefault();
            var g=new Grid{Height=h};
            ImageSource icon=entry.Icon??(first!=null?first.Icon:null);
            g.Children.Add(IsExplorerEntry(entry)?NativeFolder(size):key=="windows-settings"?(UIElement)Glyph("\uE713",size,"B9E6FF"):icon!=null?(UIElement)Pic(icon,size):Glyph("\uECAA",size));
            if(windows.Count>0){
                var dot=g.Add(Round(2,B("AFFFFFFF")));dot.VerticalAlignment=VerticalAlignment.Bottom;dot.Height=3;
                bool foreground=windows.Any(t=>t.Handle==active);dot.Width=foreground?17:5;dot.Background=foreground?onDot:offDot;
                foreach(var task in windows)dots[task.Handle]=dot;
            }
            if(pref.NotificationIsland)AddPinNoticeBadge(g,entry);
            Button button=null;
            button=Tile(g,entry.Name,()=>{
                var live=tasks.Where(t=>String.Equals(DockTaskKey(t),key,StringComparison.OrdinalIgnoreCase)&&ValidAppPreview(t)).ToList();
                if(live.Count>1){Dismiss();WirePreviewSelection(button,live,entry);return;}
                if(live.Count==1){Switch(live[0]);return;}
                if(pinned&&key=="windows-settings")Run("ms-settings:");
                else if(pinned&&Prefs.Allowed(entry.Path))Run(entry.Path);
            });
            if(windows.Count>0){
                button.ToolTip=String.Join("\n",windows.Select(t=>t.Title).Where(t=>!String.IsNullOrWhiteSpace(t)).Distinct());
                foreach(var task in windows)taskButtons[task.Handle]=button;
                visibleTasks+=windows.Count;WireAppPreview(button,windows,entry);
            }
            PinContextMenu(button,()=>pinned?entry:PinForWindow(tasks.FirstOrDefault(t=>String.Equals(DockTaskKey(t),key,StringComparison.OrdinalIgnoreCase))));
            if(pinned&&reorder)EnablePinDrag(button,entry);
        }
        foreach(var pin in shownPins){
            string key=DockPinKey(pin);List<TaskItem> windows;
            if(!runningGroups.TryGetValue(key,out windows))windows=new List<TaskItem>();
            AddApp(pin,key,windows,true,!ReferenceEquals(pin,promotedExplorer));
        }
        foreach(var group in temporary.Take(tempSlots)){
            var first=group.Value.FirstOrDefault(t=>t.Handle==active)??group.Value.First();
            Entry entry=RunningDockEntry(group.Key,first);
            AddApp(entry,group.Key,group.Value,false);
        }
        Tile(Glyph("\uE712",small?18:21),Art.L("Ещё · окна и ярлыки"),()=>Open("overflow"));
        divider();
        if(assistantTile!=null){row.Add(assistantTile);divider();}
        if(showMusic){
            var musicView=new MusicSpectrumView{Height=h};
            musicView.VolumeRequested=()=>OpenMusicVolume(musicView);
            musicView.SourceRequested=OpenPlayingMusic;
            row.Add(musicView);
            divider();
        }
        if(hardwareTile!=null){row.Add(hardwareTile);divider();}
        if(wifi!=null&&bluetooth!=null&&keyboard!=null){row.Add(wifi);row.Add(bluetooth);row.Add(keyboard);divider();}
        if(tray!=null)row.Add(tray);if(notice!=null)row.Add(notice);
        if(security!=null)row.Add(security);
        if(network!=null)row.Add(network);
        var time=new StackPanel{HorizontalAlignment=HorizontalAlignment.Center,Effect=Art.LightTheme?null:new System.Windows.Media.Effects.DropShadowEffect{Color=Colors.Black,Opacity=.97,ShadowDepth=1,BlurRadius=4,Direction=270}};
        clock=time.Add(Txt("",small?16:19,"FFFFFF",true));clock.HorizontalAlignment=HorizontalAlignment.Center;
        day=time.Add(Txt("",small?10:11,"E4F5FF",true));day.HorizontalAlignment=HorizontalAlignment.Center;
        row.Add(Btn(time,Art.L("Календарь и таймер"),small?84:95,h,()=>Open("calendar"),pref.Motion));
        Tile(Glyph("\uE9E9", 19), Art.L("Быстрые настройки"), () => Open("quick"));
        int height=h+(small?12:16);
        var groupIds=new List<string>{"leading","apps"};
        if(assistantTile!=null)groupIds.Add("dot");
        if(showMusic)groupIds.Add("music");
        if(hardwareTile!=null)groupIds.Add("hardware");
        if(wifi!=null&&bluetooth!=null&&keyboard!=null)groupIds.Add("connectivity");
        groupIds.Add("right");
        ArrangeDockIslands(row,dividers,groupIds.ToArray());
        row.Measure(new Size(double.PositiveInfinity,height));
        double cursor=small?10:13;
        foreach(FrameworkElement child in row.Children){
            double middle=cursor+child.DesiredSize.Width*.5;
            if(dividers.Contains(child))islandCuts.Add(middle);
            if(child==libraryTile)extraCenters["library"]=middle;
            if(child==assistantTile)extraCenters["dot"]=middle;
            if(child==hardwareTile)extraCenters["hardware"]=middle;
            if(child==notice)extraCenters["notifications"]=middle;
            if(child==tray)extraCenters["tray"]=middle;
            if(child==wifi)extraCenters["wifi"]=middle;
            if(child==bluetooth)extraCenters["bluetooth"]=middle;
            cursor+=child.DesiredSize.Width;
        }
        PaintNoticeBadges();
        foreach(var button in row.Children.OfType<Button>()){
            if(ReferenceEquals(button,wifi)||ReferenceEquals(button,bluetooth)||ReferenceEquals(button,keyboard)){
                // Local hover stays within these dense utility tiles; the large drifting
                // lens would overlap battery labels and neighboring icons.
                button.MouseEnter+=(s,e)=>bubble.Fade(pref.Motion);
            }else if(ReferenceEquals(button,hardwareTile)){
                // One liquid-glass highlight for all three telemetry labels, fitted inside the island.
                button.MouseEnter+=(s,e)=>{
                    if(button.ActualWidth<=0)return;
                    var pos=button.TranslatePoint(new Point(button.ActualWidth*.5,0),Body);
                    bubble.Flow(pos.X,Math.Max(h-1,button.ActualWidth-10),pref.Motion,true,true);
                };
                button.MouseLeave+=(s,e)=>bubble.Fade(pref.Motion);
            }else button.MouseEnter+=(s,e)=>{
                var pos=button.TranslatePoint(new Point(button.ActualWidth*.5,0),Body);
                bubble.Flow(pos.X,Math.Max(h-1,button.ActualWidth-1),pref.Motion);
            };
        }
        row.MouseLeave+=(s,e)=>bubble.Fade(pref.Motion);
        if(!Flexible&&H!=IntPtr.Zero&&IsLoaded)Native.ClearGlass(H);
        Flexible=true; // The dock manages its own clip in both layouts.
        Surface.RenderTransformOrigin=new Point(.5,pref.Top?0:1);
        Waves=pref.WaterOn;water.Brilliance=pref.Brilliance;
        Configure(row.DesiredSize.Width+(small?20:26),height,height*.5,pref.Shade,pref.Motion);
        ApplyIslandLayout();
        if(!started)SizeFor(false,true);
        else if(!pref.AutoSize)SizeFor(true,true);
        
        Position();UpdateTime();
    }
    static UIElement NativeFolder(double n){
        var g=new Grid{Width=n,Height=n};
        var c=new Canvas{Width=32,Height=32};
        g.Add(new Viewbox{Child=c});
        c.Add(new Shape{Data=Geometry.Parse("M1,7 Q1,4 4,4 H12 L16,8 H28 Q31,8 31,11 V25 Q31,28 28,28 H4 Q1,28 1,25Z"),Fill=Grad(90,"FFC242","ED7508")});
        c.Add(new Shape{Data=Geometry.Parse("M4,10 H28 V19 H4Z"),Fill=B("FFF4D3")});
        c.Add(new Shape{Data=Geometry.Parse("M1,14 H13 L17,11 H31 V25 Q31,28 28,28 H4 Q1,28 1,25Z"),Fill=Grad(90,"FFF698","FFCC40","FFAD1C")});
        c.Add(new Shape{Data=Geometry.Parse("M20,23 H27 V25 H20Z"),Fill=B("875732")});
        return g;
    }

    void SaveRebuild(){pref.Save();Build();}
    void Pin(IEnumerable<string> paths){
        bool addedAny=false;
        foreach(var p in paths){
            if(!Prefs.Allowed(p))continue;
            var added=BarShortcuts.PinEntry(p);
            if(added==null||PinIsVisible(added))continue;
            if(UnhideImportedPin(added)){addedAny=true;continue;}
            if(pref.Pins.Count>=10)continue;
            pref.Pins.Add(added);addedAny=true;
        }
        if(!addedAny){MessageBox.Show(Art.L("Выбери новый локальный файл .exe или .lnk. Можно закрепить до 10 приложений."),"Капля");return;}
        SaveRebuild();if(page=="home")Open("home",true);else if(page=="search")searchUpdate?.Invoke();
    }
    void Browse(){
        dialog=true;
        try{
            var pick=new Microsoft.Win32.OpenFileDialog{Title=Art.L("Закрепить на панели"),Filter=Art.L("Приложения и ярлыки|*.exe;*.lnk"),DereferenceLinks=false,Multiselect=true};
            if(pick.ShowDialog(panel)==true)Pin(pick.FileNames);
        }finally{dialog=false;}
    }
    Action searchUpdate,refreshHome;
    void Dismiss(){
        CloseAppPreview();
        if(panel!=null){var old=panel;panel=null;page=null;remaining=null;searchUpdate=refreshHome=null;content=overflow=null;old.Close();Later();}
    }
    const int W=372;
    StackPanel content;
    public void Open(string key,bool force=false){
        EdgeShowNow();
        if(!force&&panel!=null&&page==key){Dismiss();return;}
        Dismiss();page=key;SizeFor(true);
        var p=panel=new GlassWindow(true,pref.Shade);
        p.Owner=this;p.Waves=pref.WaterOn;p.water.Brilliance=pref.Brilliance;
        int wideColumns=key=="settings"?SettingsColumns():1;
        double dialogWidth=key=="settings"?wideColumns*384:key=="hardware"?Math.Min(520,Math.Max(W,area.Width-65)):W;
        double height=key=="library"?676:key=="wallpaper"?710:key=="calendar"?446:key=="settings"?(wideColumns==3?725:wideColumns==2?960:1040):key=="home"?744:key=="dot"?550:key=="hardware"?475:506;
        p.Configure(dialogWidth+40,Math.Min(height,area.Height-Height-48),28,pref.Shade,pref.Motion);
        Position();
        var sc=p.Body.Add(new ScrollViewer{VerticalScrollBarVisibility=ScrollBarVisibility.Hidden,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,Margin=new Thickness(20,17,20,17)});
        content=new StackPanel{Width=dialogWidth};sc.Content=content;
        var head=content.Add(new DockPanel{Height=38,Margin=new Thickness(0,0,0,12)});
        var close=head.Add(Btn(Glyph("\uE711",14),Art.L("Закрыть"),34,34,Dismiss,pref.Motion)); DockPanel.SetDock(close,System.Windows.Controls.Dock.Right);
        // Standalone panels have a close button, never an implicit route to Start.
        if(key=="home")head.Add(Logo(33)).Margin=new Thickness(0,0,8,0);
        head.Add(Txt(key=="library"?LibraryName:key=="calendar"?Art.L("Календарь"):key=="wallpaper"?Art.L("Фон рабочего стола"):key=="settings"?Art.L("Настройки"):key=="windows"?Art.L("Открытые окна"):key=="overflow"?Art.L("Ещё"):key=="search"?Art.L("Поиск"):key=="quick"?Art.L("Быстрые настройки"):key=="dot"?DotTitle:key=="hardware"?Art.L("Производительность"):key=="notifications"?Art.L("Уведомления"):key=="tray"?Art.L("Фоновые приложения"):key=="updates"?Art.L("Обновления"):key=="wifi"?(Art.English?"Wi-Fi networks":"Сети Wi-Fi"):key=="bluetooth"?"Bluetooth":Art.L("Пуск"),22,"FFFFFF",true));
        if(key=="settings")SettingsWide(wideColumns);
        else if(key=="library")LibraryPanel(sc);
        else if(key=="wallpaper")WallpaperSettings();
        else if(key=="calendar")CalendarView();
        else if(key=="overflow"){overflow=content.Add(new StackPanel{Width=W});ReadBar();DrawOverflow();}
        else if (key == "quick") Quick();
        else if(key=="dot") DotPanel();
        else if(key=="hardware") HardwarePanel();
        else if(key=="notifications") NotificationPanel();
        else if(key=="tray") TrayPanel();
        else if(key=="updates") UpdateSourcePanel();
        else if(key=="wifi") WifiPanel();
        else if(key=="bluetooth") BluetoothPanel();
        else Launcher(key=="windows");
        p.PreviewKeyDown+=(s,e)=>{if(e.Key==Key.Escape)Dismiss();};
        p.Deactivated+=(s,e)=>{if(p==panel&&!dialog&&!IsMouseOver)Dispatcher.BeginInvoke(new Action(()=>{if(panel==p&&!p.IsActive&&!dialog&&!pinMenuOpen)Dismiss();}));};
        p.Closed+=(s,e)=>{if(panel==p){panel=null;page=null;remaining=null;searchUpdate=refreshHome=null;content=overflow=null;Later();}};
        var revealScale=key=="settings"&&!force?PrepareWideReveal(p):null;
        p.Show();p.Activate();
        PlayWideReveal(revealScale);
    }
    Button Option(string name,string glyph,double width,Action action,bool selected=false,int height=40){
        var r=Row();r.HorizontalAlignment=HorizontalAlignment.Center;
        if(glyph!="")r.Add(Glyph(glyph,16,selected?"94FBFF":"E3F2FF")).Margin=new Thickness(0,0,7,0);
        r.Add(Txt(name,13,selected?"ACFFFF":"F5FAFF",true));
        return Btn(r,name,width,height,action,pref.Motion,false,selected);
    }
    static Version KaplyaVersion {get{return Assembly.GetExecutingAssembly().GetName().Version;}}

    static bool ReleaseHttps(string s){Uri u;return Uri.TryCreate(s,UriKind.Absolute,out u)&&u.Scheme==Uri.UriSchemeHttps&&String.IsNullOrEmpty(u.UserInfo);}
    static ReleaseOffer ReadReleaseOffer(string source){
        if(!ReleaseHttps(source))throw new InvalidOperationException(Art.L("Нужен HTTPS-адрес описания релиза."));
        string raw;
        // Limit TLS policy to this request. Keep Windows certificate and hostname checks.
        using(var handler=new System.Net.Http.HttpClientHandler{
            SslProtocols=System.Security.Authentication.SslProtocols.Tls12,
            AllowAutoRedirect=false,UseCookies=false
        })
        using(var client=new System.Net.Http.HttpClient(handler)){
            client.Timeout=TimeSpan.FromSeconds(10);
            client.MaxResponseContentBufferSize=32768;
            client.DefaultRequestHeaders.UserAgent.ParseAdd("Kaplya/"+KaplyaVersion.ToString(3));
            using(var response=client.GetAsync(source,System.Net.Http.HttpCompletionOption.ResponseContentRead).GetAwaiter().GetResult()){
                if(response.StatusCode!=System.Net.HttpStatusCode.OK)throw new InvalidOperationException(Art.L("Сервер не вернул описание релиза."));
                using(var stream=response.Content.ReadAsStreamAsync().GetAwaiter().GetResult())
                using(var reader=new StreamReader(stream,Encoding.UTF8))raw=reader.ReadToEnd();
                if(raw.Length>16384)throw new InvalidOperationException(Art.L("Описание релиза слишком большое."));
            }
        }
        return ParseRelease(source,raw);
    }
    // Diagnostic mode uses the shipped feed only. No profile, UI or installer side effects.
    internal static int ProbeReleaseFeed(){
        try{
            var source=new Prefs().UpdateFeed;
            var offer=ReadReleaseOffer(source);
            Console.WriteLine("Kaplya "+KaplyaVersion+" HTTP 200 "+source+" version="+offer.Version+" linkHost="+new Uri(offer.Url).Host);
            return 0;
        }catch(Exception e){
            Console.Error.WriteLine(e.GetBaseException().Message);
            return 1;
        }
    }
    void AddUpdateCard(StackPanel parent){
        parent.Children.Add(new Border{Height=1,Background=Art.B("30FFFFFF"),Margin=new Thickness(12,8,12,7)});
        var t=Art.Txt(Art.L("Капля ")+KaplyaVersion.ToString(3),16,"F6FCFF",true);t.Margin=new Thickness(10,2,7,3);parent.Children.Add(t);
        var state=Art.Txt(String.IsNullOrWhiteSpace(pref.UpdateFeed)?Art.L("Источник релизов ещё не настроен"):Art.L("Обновления проверяются по запросу"),12,"C9E1F1");state.TextWrapping=TextWrapping.Wrap;state.TextTrimming=TextTrimming.None;state.Margin=new Thickness(10,2,7,4);parent.Children.Add(state);
        var row=Art.Row();parent.Children.Add(row);
        ReleaseOffer offer=null;Button check=null,update=null;var owner=panel;
        check=Option(Art.L("Проверить"),"\uE72C",186,async ()=>{
            offer=null;update.IsEnabled=false;
            if(!ReleaseHttps(pref.UpdateFeed)){state.Text=Art.L("Укажи источник релизов ниже.");return;}
            string source=pref.UpdateFeed;check.IsEnabled=false;state.Text=Art.L("Проверяем…");
            try{
                var result=await System.Threading.Tasks.Task.Run(()=>ReadReleaseOffer(source));
                if(panel!=owner||source!=pref.UpdateFeed)return;
                if(result.Version.CompareTo(KaplyaVersion)>0){offer=result;state.Text=Art.L("Доступна версия ")+result.Version.ToString(3)+(result.Msi==null?U(" · открыть сайт"," · open website"):"");update.IsEnabled=true;}
                else state.Text=Art.L("Установлена актуальная версия.");
            }catch(Exception e){if(panel==owner)state.Text=Art.L("Не удалось проверить: ")+e.Message;}
            finally{check.IsEnabled=true;}
        },false,37);
        var progress=new ProgressBar{Minimum=0,Maximum=100,Height=6,Margin=new Thickness(10,3,10,5),Visibility=Visibility.Collapsed};
        update=Option(Art.L("Обновить"),"\uE896",186,async ()=>await ApplyOffer(offer,owner,state,progress,check,update),false,37);
        update.IsEnabled=false;
        row.Children.Add(check);row.Children.Add(update);
        parent.Children.Add(progress);
        parent.Children.Add(Option(Art.L("Источник обновлений"),"\uE713",372,()=>Open("updates"),false,36));
    }
    void UpdateSourcePanel(){
        var note=Art.Txt(Art.L("Укажи HTTPS-адрес манифеста. Встроенная установка доступна только из официального источника после подтверждения. Для других источников или старого формата откроется сайт."),13,"D6EFF8");
        note.TextWrapping=TextWrapping.Wrap;note.TextTrimming=TextTrimming.None;note.Margin=new Thickness(7,5,7,10);content.Children.Add(note);
        var input=new TextBox{Text=pref.UpdateFeed,MaxLength=600,TextWrapping=TextWrapping.Wrap,MinHeight=35,MaxHeight=76,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Margin=new Thickness(5,0,5,7),Padding=new Thickness(8,5,8,4),Foreground=Art.TextB("FFFFFF"),Background=Art.InputFill(),BorderBrush=Art.B("69DAF4FF"),CaretBrush=Art.TextB("FFFFFF"),FontFamily=Art.Ui,FontSize=13};
        content.Children.Add(input);
        var info=Art.Txt(Art.L("Поля update.txt: version, url. Для установки также нужны msi_url, sha256 и signature."),13,"C0DFF2");
        info.TextWrapping=TextWrapping.Wrap;info.TextTrimming=TextTrimming.None;info.Margin=new Thickness(8,6,8,9);content.Children.Add(info);
        var status=Art.Txt("",12,"FFBEC5",true);status.TextWrapping=TextWrapping.Wrap;content.Children.Add(status);
        content.Children.Add(Option(Art.L("Сохранить источник"),"\uE74E",372,()=>{
            string value=input.Text.Trim();
            if(value.Length!=0&&!ReleaseHttps(value)){status.Text=Art.L("Укажи корректную ссылку https://.");return;}
            pref.UpdateFeed=value;pref.Save();Open("settings",true);
        },true,42));
        content.Children.Add(Option(Art.L("Назад в настройки"),"\uE72B",372,()=>Open("settings"),false,40));
    }

    void Label(string text){content.Add(Txt(text,12,"BFD6E8",true)).Margin=new Thickness(5,9,0,4);}
    void Settings(){
        void Change(Action edit){edit();SetGlass();SaveRebuild();Open("settings",true);}
        Label(Art.L("Стекло панели «Капля»"));
        var tones=content.Add(Row());
        for(int i=0;i<3;i++){int k=i;tones.Add(Option(new[]{Art.L("Чистое"),Art.L("Дымчатое"),Art.L("Плотное")}[i],"",124,()=>Change(()=>pref.Shade=k),pref.Shade==k));}
        Label(Art.L("Вид островков"));
        content.Add(IslandLayoutSelector());
        Label(Art.L("Положение"));
        var sides=content.Add(Row());
        sides.Add(Option(Art.L("Сверху"),"\uE74A",127,()=>Change(()=>pref.Top=true),pref.Top));
        sides.Add(Option(Art.L("Снизу"),"\uE74B",118,()=>Change(()=>pref.Top=false),!pref.Top));
        int count=Forms.Screen.AllScreens.Length;
        var screenBtn=sides.Add(Option(Art.L("Экран ")+(pref.Screen+1),"\uE7F4",127,()=>Change(()=>pref.Screen=(pref.Screen+1)%count),false));
        if(count==1){screenBtn.IsEnabled=false;screenBtn.Opacity=.55;}else screenBtn.ToolTip=Art.L("Переместить на следующий экран");
        content.Add(Option(Art.L("Музыкальный островок"),"",372,()=>Change(()=>pref.MusicVisualizer=!pref.MusicVisualizer),pref.MusicVisualizer));
        content.Add(Option(Art.L("Автоскрытие над окнами"),"",372,()=>{pref.EdgeAutoHide=!pref.EdgeAutoHide;SaveRebuild();Open("settings",true);},pref.EdgeAutoHide));
        Label(Art.L("Размер"));
        var sizes=content.Add(Row());
        sizes.Add(Option(Art.L("При наведении"),"",146,()=>Change(()=>pref.AutoSize=true),pref.AutoSize));
        sizes.Add(Option(Art.L("Обычный"),"",107,()=>Change(()=>{pref.AutoSize=false;pref.Compact=false;}),!pref.AutoSize&&!pref.Compact));
        sizes.Add(Option(Art.L("Маленький"),"",119,()=>Change(()=>{pref.AutoSize=false;pref.Compact=true;}),!pref.AutoSize&&pref.Compact));
        var moves=content.Add(Row());moves.Margin=new Thickness(0,10,0,7);
        moves.Add(Option(Art.L("Блики и анимация"),pref.Motion?"\uE73E":"\uE739",191,()=>Change(()=>pref.Motion=!pref.Motion),pref.Motion));
        moves.Add(Option(Art.L("Закреплённые"),"\uE718",181,()=>Open("home")));
        Label(Art.L("Стекло Windows"));
        var levels=content.Add(Row());
        for(int j=0;j<3;j++){int k=j;levels.Add(Option(new[]{Art.L("Прозрачное"),Art.L("Среднее"),Art.L("Плотное")}[k],"",124,()=>Change(()=>pref.GlassLevel=k),pref.GlassLevel==k));}
        var sys=content.Add(Row());sys.Margin=new Thickness(0,7,0,0);
        void Toggle(Panel row,string name,bool on,Action action){row.Add(Option(name,on?"\uE73E":"\uE739",186,()=>Change(action),on));}
        Toggle(sys,Art.L("Панель задач"),pref.BarGlass,()=>pref.BarGlass=!pref.BarGlass);
        Toggle(sys,Art.L("Пуск и поиск"),pref.StartGlass,()=>pref.StartGlass=!pref.StartGlass);
        var windows=content.Add(Row());windows.Margin=new Thickness(0,4,0,4);
        Toggle(windows,Art.L("Проводник"),pref.WindowsGlass,()=>pref.WindowsGlass=!pref.WindowsGlass);
        Toggle(windows,Art.L("Окна Windows"),pref.AppsGlass,()=>pref.AppsGlass=!pref.AppsGlass);
        content.Add(Option(Art.L("Кисть и капли"),pref.Motion&&pref.WaterOn?"\uE73E":"\uE739",372,()=>Change(()=>{
            pref.WaterOn=!(pref.Motion&&pref.WaterOn);if(pref.WaterOn)pref.Motion=true;
        }),pref.WaterOn&&pref.Motion)).ToolTip=Art.L("Рябь при движении и круги от капли при нажатии");
        Label(Art.L("Яркость капли в Windows"));
        var glints=content.Add(Row());glints.Margin=new Thickness(0,0,0,3);
        for(int j=0;j<3;j++){
            int k=j;
            glints.Add(Option(new[]{Art.L("Мягкая"),Art.L("Заметная"),Art.L("Яркая")}[k],"",124,()=>Change(()=>pref.Brilliance=k),pref.Brilliance==k));
        }
        var optical=content.Add(Option(Art.L("Преломление в окнах Windows"),pref.Optics?"\uE73E":"\uE739",372,()=>Change(()=>{
            pref.Optics=!pref.Optics;
            if(pref.Optics){pref.Motion=true;pref.WaterOn=true;}
        }),pref.Optics&&pref.WaterOn&&pref.Motion));
        optical.Margin=new Thickness(0,4,0,0);
        optical.ToolTip=Art.L("Участок до 224 × 144 пикселей у курсора обрабатывается в памяти без сохранения");
        content.Add(Option(pref.ReplaceBar?Art.L("Вернуть панель задач Windows"):Art.L("Скрыть панель задач Windows"),"\uE7F4",372,()=>Change(()=>SetReplacement(!pref.ReplaceBar)),pref.ReplaceBar,42)).Margin=new Thickness(0,6,0,0);
        content.Add(new Border{Background=B("30FFFFFF"),Height=1,Margin=new Thickness(4,10,4,10)});
        var rr=content.Add(Row());
        rr.Add(Option(Art.L("Параметры Windows"),"\uE713",195,()=>Run("ms-settings:")));
        rr.Add(Option(Art.L("Выйти из Капли"),"\uE7E8",177,()=>{Dismiss();Close();}));
    }
    void CalendarView(){
        var monthRow=content.Add(new DockPanel{Height=35});
        var next=monthRow.Add(Btn(Glyph("\uE76C",14),Art.L("Следующий месяц"),36,34,()=>MoveMonth(1),pref.Motion)); DockPanel.SetDock(next,System.Windows.Controls.Dock.Right);
        var prev=monthRow.Add(Btn(Glyph("\uE76B",14),Art.L("Предыдущий месяц"),36,34,()=>MoveMonth(-1),pref.Motion)); DockPanel.SetDock(prev,System.Windows.Controls.Dock.Right);
        var today=monthRow.Add(Option(Art.L("Сегодня"),"",86,()=>{month=DateTime.Today;Open("calendar",true);},false,34));DockPanel.SetDock(today,System.Windows.Controls.Dock.Right);
        monthRow.Add(Txt(Art.UiCulture.TextInfo.ToTitleCase(month.ToString("MMMM yyyy",Art.UiCulture)),17,"FFFFFF",true)).Margin=new Thickness(6,0,0,0);
        var grid=content.Add(new UniformGrid{Columns=7,Rows=7,Height=226,Margin=new Thickness(0,4,0,5)});
        foreach(string tag in new[]{"ПН","ВТ","СР","ЧТ","ПТ","СБ","ВС"}){
            var t=grid.Add(Txt(Art.L(tag),11,"AFCEDF",true));t.HorizontalAlignment=HorizontalAlignment.Center;
        }
        var d=new DateTime(month.Year,month.Month,1);d=d.AddDays(-(((int)d.DayOfWeek+6)%7));
        for(int i=0;i<42;i++,d=d.AddDays(1)){
            bool now=d==DateTime.Today;
            var cell=grid.Add(Round(15,now?Grad(75,"C1FFFF","82DDFF"):Brushes.Transparent));cell.Margin=new Thickness(7,1,7,1);
            var number=Txt(d.Day.ToString(),14,now?"102341":d.Month!=month.Month?"72869B":i%7>=5?"92E4FB":"F9FBFF",now);
            number.HorizontalAlignment=HorizontalAlignment.Center;cell.Child=number;
        }
        remaining=content.Add(Txt(Art.L("Таймер"),15,"B5F5FF",true));remaining.Margin=new Thickness(5,6,0,4);
        var row=content.Add(Row());
        foreach(int mins in new[]{5,15,25}){
            int v=mins;row.Add(Option(mins+Art.L(" мин"),"",87,()=>{deadline=DateTime.Now.AddMinutes(v);done=false;UpdateTime();},true,38));
        }
        row.Add(Option(Art.L("Сброс"),"\uE777",111,()=>{deadline=default(DateTime);done=false;UpdateTime();},false,38));
        UpdateTime();
    }
    void MoveMonth(int by){month=month.AddMonths(by);Open("calendar",true);}
void StartTiles(StackPanel content) {

    MenuSectionHeader(content,Art.L("Закреплено"),"\uE718");
    var pins = content.Add(new UniformGrid { Columns = 4 });
    foreach (var e in MenuPinnedEntries())
        {
        var pinButton=Tile(e.Name,e.Icon,()=>Run(e.Path));
        PinContextMenu(pinButton,()=>e);
        pins.Children.Add(pinButton);
    }

    MenuSectionHeader(content,Art.L("Открытые окна"),"\uE7C4");
    var winGrid = content.Add(new UniformGrid { Columns = 4 });
    foreach (var t in tasks.Take(4)) winGrid.Children.Add(Tile(t.Title, t.Icon, () => Switch(t)));

    MenuSectionHeader(content,Art.L("Приложения"),"\uE8A9");
    var apps = content.Add(new UniformGrid { Columns = 4 });
    foreach (var e in catalog.Take(8))
        apps.Children.Add(Tile(e.Name,e.Icon,()=>Run(e.Path),e));

    content.Add(Option(Art.L("Быстрые настройки"), "\uE713", 372, () => Open("quick")));
}

Button Tile(string name, ImageSource icon, Action click,Entry appEntry=null) {
    var stack = new StackPanel();
    stack.Children.Add(appEntry!=null?SearchAppIcon(appEntry,27):icon == null ? (UIElement)Glyph("\uECAA", 25) : Pic(icon, 27));
    var title = Txt(name, 11);
    title.Width = 82;
    title.TextAlignment = TextAlignment.Center;
    title.Margin = new Thickness(0, 4, 0, 0);
    stack.Children.Add(title);
    return Btn(stack, name, 93, 65, click, pref.Motion);
}
void Quick()
{


    var grid1 = new UniformGrid();
    grid1.Columns = 2;
    grid1.Add(Option("Wi-Fi", "\uE701", 186, () => Run("ms-settings:network-wifi"), false, 62));
    grid1.Add(Option("Bluetooth", "\uE702", 186, () => Run("ms-settings:bluetooth"), false, 62));
    grid1.Add(Option(Art.L("Звук"), "\uE767", 186, () => Run("ms-settings:sound"), false, 62));
    grid1.Add(Option(Art.L("Экран"), "\uE7F4", 186, () => Run("ms-settings:display"), false, 62));
    content.Add(grid1);

        QuickGlassControls();

    var grid2 = new UniformGrid();
    grid2.Columns = 2;
    grid2.Add(Option(Art.L("Таймер"), "", 186, () => Open("calendar"), false, 62));
    grid2.Add(Option(Art.L("Уведомления"), "", 186, () => Run("ms-settings:notifications"), false, 62));
    grid2.Add(Option(Art.L("Приложения"), "", 186, () => Open("home"), false, 62));
    grid2.Add(Option(Art.L("Настройки"), "", 186, () => Open("settings"), false, 62));
    content.Add(grid2);

}
    readonly Dictionary<string,System.Threading.Tasks.Task<ImageSource>> searchIcons=new Dictionary<string,System.Threading.Tasks.Task<ImageSource>>(StringComparer.OrdinalIgnoreCase);
    readonly SemaphoreSlim searchIconGate=new SemaphoreSlim(2,2);
    async System.Threading.Tasks.Task<ImageSource> ReadSearchIcon(string path){
        await searchIconGate.WaitAsync();
        try{
            return await System.Threading.Tasks.Task.Run(()=>{
                try{
                    if(path.EndsWith(".ico",StringComparison.OrdinalIgnoreCase))return Native.FileIcon(path);
                    var entry=BarShortcuts.PinEntry(path);
                    if(entry!=null&&entry.Icon!=null)return entry.Icon;
                }catch{}
                return Native.FileIcon(path);
            });
        }catch{return null;}finally{searchIconGate.Release();}
    }
    UIElement SearchAppIcon(Entry entry,double size=24){
        if(entry.Icon!=null)return Pic(entry.Icon,size);
        var box=new Grid{Width=Math.Max(25,size),Height=Math.Max(25,size)};
        box.Children.Add(Glyph("\uECAA",17,"B2DFF9"));
        FillSearchIcon(entry,new WeakReference<Grid>(box),size);
        return box;
    }
    async void FillSearchIcon(Entry entry,WeakReference<Grid> target,double size){
        try{
            System.Threading.Tasks.Task<ImageSource> work;
            if(!searchIcons.TryGetValue(entry.Path,out work)){
                if(searchIcons.Count>700)searchIcons.Clear();
                work=ReadSearchIcon(entry.IconFile??entry.Path);searchIcons[entry.Path]=work;
            }
            var icon=await work;
            Grid box;if(icon!=null&&!closing&&target.TryGetTarget(out box)){entry.Icon=icon;box.Children.Clear();box.Children.Add(Pic(icon,size));}
        }catch{}
    }
    void Launcher(bool windows){
        var box=content.Add(Round(19,Art.InputFill(),B("48E3FFFF")));box.Height=43;
        var inside=new DockPanel{Margin=new Thickness(14,0,12,0)};box.Child=inside;
        inside.Add(Glyph("\uE721",17,"B5EDFF")).Margin=new Thickness(0,0,10,0);
        var field=inside.Add(new Grid());
        var hint=field.Add(Txt(windows?Art.L("Название окна"):Art.L("Найти приложение или окно"),14,"AEC6DB"));
        var input=field.Add(new TextBox{Background=Brushes.Transparent,Foreground=TextB("FFFFFF"),CaretBrush=TextB("BAFFFF"),BorderThickness=new Thickness(0),FontSize=15,VerticalContentAlignment=VerticalAlignment.Center});
        panel.ContentRendered+=(s,e)=>{if(input.IsVisible)Keyboard.Focus(input);};
        StackPanel homeTiles = null;
        if(!windows&&page!="search"){
            var actions=content.Add(Row());actions.Margin=new Thickness(0,9,0,7);
            actions.Add(Option(Art.L("Закрепить"),"\uE710",123,Browse,true));
            actions.Add(Option(Art.L("Окна"),"\uE7C4",98,()=>Open("windows")));
            actions.Add(Option(Art.L("Настройки"),"\uE713",151,()=>Open("settings")));
        }
            homeTiles = content.Add(new StackPanel { Width = 372 });if(page=="home"){
                refreshHome=()=>{homeTiles.Children.Clear();StartTiles(homeTiles);};
                refreshHome();
            }
        var scroller=new ScrollViewer{Height=windows||page=="search"?338:288,VerticalScrollBarVisibility=ScrollBarVisibility.Hidden,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,Margin=new Thickness(0,6,0,0)};
        var scrollerFrame=content.Add(GlassFolderScroll(scroller,panel,"82E8FF"));
        scrollerFrame.SetBinding(UIElement.VisibilityProperty,new System.Windows.Data.Binding("Visibility"){Source=scroller,Mode=System.Windows.Data.BindingMode.OneWay});
        var items=new StackPanel{Width=350};scroller.Content=items;
        Action first=null;
        void Section(string title){items.Add(Txt(title,12,"A9C8DB",true)).Margin=new Thickness(8,6,0,5);}
        void Item(string name,UIElement icon,Action use,Action extra=null,bool pinned=false){
            if(first==null)first=use;
            items.Add(MakeRow(name,icon,use,extra,pinned));
        }
        StackPanel MakeRow(string name,UIElement icon,Action use,Action extra,bool pinned){
            var row=Row();
            var line=Row();line.Margin=new Thickness(8,0,0,0);
            var iconSlot=line.Add(new Grid{Width=28,Height=28});iconSlot.Add(icon);
            var title=line.Add(Txt(name,14));title.Margin=new Thickness(11,0,3,0);title.MaxWidth=extra==null?293:248;
            row.Add(Btn(line,name,extra==null?350:308,41,use,pref.Motion));
            if(extra!=null)row.Add(Btn(Glyph(pinned?"\uE77A":"\uE718",15,pinned?"99EDFF":"C8DAEC"),pinned?Art.L("Открепить"):Art.L("Закрепить"),42,41,extra,pref.Motion));
            return row;
        }
        // Keep the full scroll extent and keyboard order. Materialize rows near the viewport.
        var placeholders=new List<Border>();
        int resultTop=0;
        Action<double> fill=offset=>{
            int start=Math.Max(0,(int)(offset/41)-resultTop-4);
            int end=Math.Min(placeholders.Count,(int)(offset/41)-resultTop+13);
            for(int i=start;i<end;i++){
                var slot=placeholders[i];
                if(slot.Child!=null)continue;
                var x=(Entry)slot.Tag;
                var pin=pref.Pins.FirstOrDefault(t=>t.Path==x.Path);
                slot.Child=MakeRow(x.Name,SearchAppIcon(x),()=>Run(x.Path),()=>{
                    if(pin==null)Pin(new[]{x.Path});
                    else {pref.Pins.Remove(pin);SaveRebuild();searchUpdate?.Invoke();}
                },pin!=null);
            }
        };
        scroller.ScrollChanged+=(sender,ev)=>{if(scroller.IsVisible)fill(scroller.VerticalOffset);};
        searchUpdate=()=>{
            placeholders.Clear();
            items.Children.Clear();first=null;scroller.ScrollToTop();
            var q=input.Text.Trim();hint.Visibility=q.Length==0?Visibility.Visible:Visibility.Hidden;
            scroller.Visibility = Visibility.Visible;if (homeTiles != null) homeTiles.Visibility = q.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            bool Match(string n)=>n.IndexOf(q,StringComparison.CurrentCultureIgnoreCase)>=0;
            if(!windows&&q.Length==0&&page!="search"){scroller.Visibility=Visibility.Collapsed;return;}
            if(windows||q.Length!=0){
                var matches=tasks.Where(t=>Match(t.Title)).ToList();
                if(matches.Count>0)Section(Art.L("Открытые окна"));
                foreach(var task in matches)Item(task.Title,task.Icon==null?(UIElement)Glyph("\uE7C4"):Pic(task.Icon,23),()=>Switch(task));
            }
            if(!windows){
                int total=0;resultTop=items.Children.Count;
                foreach(var x in catalog.Where(t=>Match(t.Name)).OrderByDescending(t=>t.Name.StartsWith(q,StringComparison.CurrentCultureIgnoreCase)).Take(80)){
                    if(total++==0)Section(Art.L("Приложения из меню «Пуск»"));
                    if(first==null)first=()=>Run(x.Path);
                    placeholders.Add(items.Add(new Border{Height=41,Tag=x}));
                }
                fill(0);
            }
            if(first==null)Section(!indexed&&!windows?Art.L("Ищу ярлыки…"):windows&&q==""?Art.L("Нет открытых окон"):Art.L("Ничего не найдено"));
        };
        input.TextChanged+=(s,e)=>searchUpdate?.Invoke();input.KeyDown+=(s,e)=>{if(e.Key==Key.Enter&&first!=null){e.Handled=true;first();}};
        searchUpdate();
    }
}
class PeakMeter : IDisposable
{
    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
    class MMDeviceEnumeratorComObject { }

    [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown),
     Guid("A95664D2-9614-4F35-A746-DE8DB63617E6")]
    interface IMMDeviceEnumerator
    {
        
        
        [PreserveSig] int EnumAudioEndpoints(int dataFlow, int stateMask, ref IntPtr devices);
        [PreserveSig] int GetDefaultAudioEndpoint(int dataFlow, int role, out IMMDevice endpoint);
    }

    [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown),
     Guid("D666063F-1587-4E43-81F1-B948E807363F")]
    interface IMMDevice
    {
        [PreserveSig] int Activate([MarshalAs(UnmanagedType.LPStruct)] Guid iid, int dwClsCtx,
                     IntPtr pActivationParams,
                     [MarshalAs(UnmanagedType.IUnknown)] out object ppInterface);
    }

    [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown),
     Guid("C02216F6-8C67-4B5B-9D00-D008E73E0064")]
    interface IAudioMeterInformation
    {
        [PreserveSig] int GetPeakValue(out float peak);
    }

    IAudioMeterInformation _meter;
    IMMDeviceEnumerator _enumerator;
    IMMDevice _device;
    bool _disposed;

    void EnsureInitialized()
    {
        if (_meter != null) return;
        try
        {
            _enumerator = Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("BCDE0395-E52F-467C-8E3D-C4579291692E"))) as IMMDeviceEnumerator;
            int hr = _enumerator.GetDefaultAudioEndpoint(0 /*eRender*/, 1 /*eMultimedia*/, out _device);
            if (hr != 0) throw new COMException("GetDefaultAudioEndpoint failed", hr);

            Guid iid = typeof(IAudioMeterInformation).GUID;
            object obj;
            hr = _device.Activate(iid, 1 /*CLSCTX_INPROC_SERVER*/, IntPtr.Zero, out obj);
            if (hr != 0) throw new COMException("Activate failed", hr);

            _meter = (IAudioMeterInformation)obj;
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    public float Read()
    {
        if (_disposed) return 0f;
        try
        {
            EnsureInitialized();
            float peak;
            int hr = _meter.GetPeakValue(out peak);
            if (hr != 0) { Dispose(); return 0f; }
            return peak;
        }
        catch
        {
            Dispose();
            return 0f;
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        if (_meter != null) { Marshal.ReleaseComObject(_meter); _meter = null; }
        if (_device != null) { Marshal.ReleaseComObject(_device); _device = null; }
        if (_enumerator != null) { Marshal.ReleaseComObject(_enumerator); _enumerator = null; }
    }
}
static class Program {
#if !CHECK
    [DllImport("user32.dll",CharSet=CharSet.Unicode)]
    static extern IntPtr FindWindow(string cls,string title);
    [STAThread] static void Main(string[] args){
        if(args.Length==1&&args[0]=="--check-default-feed"){Environment.ExitCode=Dock.ProbeReleaseFeed();return;}
        var pref=new Prefs();
        if(!args.Contains("--glass-session")&&!args.Contains("--taskbar-session")){
            if(!args.Contains("--startup")&&(args.Length==0||args.Contains("--toggle")||args.Contains("--show")))KaplyaShortcut.OnLaunch();
            pref.Read(true);pref.DefaultPrivacyForNewProfile();Art.SetLanguage(pref.Language);
        }
        if(args.Contains("--startup")&&!pref.LaunchAtLogin){KaplyaShortcut.OnLaunch();return;}
        if(GlassFolders.HandleCommand(args))return;
        if(args.Length==3&&args[0]=="--glass-session"){Environment.ExitCode=GlassSession.Run(args);return;}
        int parent;
        if(args.Length==2&&args[0]=="--taskbar-session"&&int.TryParse(args[1],out parent)){
            try{Environment.ExitCode=TaskbarSession.Watch(parent);}catch{Environment.ExitCode=6;}
            return;
        }
        bool created;
        using(var reveal=new EventWaitHandle(false,EventResetMode.AutoReset,@"Local\Kaplya-Show-822BB1E1"))
        using(var quit=new EventWaitHandle(false,EventResetMode.AutoReset,@"Local\Kaplya-ToggleExit-822BB1E1"))
        using(var only=new Mutex(true,@"Local\KaplyaDock-822BB1E1",out created)){
            if(!created){
                if(args.Contains("--restore"))TaskbarSession.RequestRestore();
                else if(args.Contains("--startup"))return;
                else if(args.Contains("--toggle"))quit.Set();
                else if(args.Contains("--show"))reveal.Set();
                else if(TaskbarSession.Pending){
                    if(MessageBox.Show(Art.L("Капля уже работает. Вернуть панель задач Windows?"),"Капля",MessageBoxButton.YesNo,MessageBoxImage.Question)==MessageBoxResult.Yes)
                        TaskbarSession.RequestRestore();
                }else MessageBox.Show(Art.L("Капля уже работает. Нажми шестерёнку на панели, чтобы изменить оформление."),"Капля");
                return;
            }
            pref.SecureOldUrls();
            // Explorer may still be creating its taskbar at sign-in. A second
            // startup request is harmless, while the shortcut can cancel startup.
            if(args.Contains("--startup")){
                for(int i=0;i<300&&FindWindow("Shell_TrayWnd",null)==IntPtr.Zero;i++)
                    if(quit.WaitOne(50))return;
            }
            if(TaskbarSession.Pending&&!TaskbarSession.Restore()){
                MessageBox.Show(Art.L("Не удалось восстановить панель задач. Дождись запуска Проводника и снова открой Каплю."),"Капля");
                return;
            }
            if(args.Contains("--restore"))return;
            ExplorerTipLease.RecoverStale();
            var app=new Application{ShutdownMode=ShutdownMode.OnMainWindowClose};
            var dock=new Dock(pref);
            if(args.Contains("--startup"))dock.ContentRendered+=(s,e)=>{
                var repair=new Thread(KaplyaShortcut.OnLaunch){IsBackground=true};
                repair.SetApartmentState(ApartmentState.STA);repair.Start();
            };
            var listener=ThreadPool.RegisterWaitForSingleObject(reveal,(o,timeout)=>{
                if(!app.Dispatcher.HasShutdownStarted)app.Dispatcher.BeginInvoke(new Action(dock.Reveal));
            },null,Timeout.Infinite,false);
            var closer=ThreadPool.RegisterWaitForSingleObject(quit,(o,timeout)=>{
                if(!app.Dispatcher.HasShutdownStarted)
                    app.Dispatcher.BeginInvoke(DispatcherPriority.Normal,new Action(()=>{
                        if(!app.Dispatcher.HasShutdownStarted)dock.Close();
                    }));
            },null,Timeout.Infinite,true);
            try{app.Run(dock);}finally{closer.Unregister(null);listener.Unregister(null);}
            dock.AfterShutdown();
            GC.KeepAlive(only);
        }
    }
#endif
}

































