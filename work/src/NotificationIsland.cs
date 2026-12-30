using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using System.Diagnostics;
static class KaplyaNotifications {
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode)]static extern int GetCurrentPackageFullName(ref uint length,IntPtr name);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern IntPtr FindWindow(string cls,string name);
    [DllImport("wscapi.dll")]static extern int WscGetSecurityProviderHealth(uint providers,out int health);
    internal static int SecurityHealth(){try{int health;return WscGetSecurityProviderHealth(5,out health)==0?health:-1;}catch{return -1;}}
    internal static bool HasIdentity(){try{uint n=0;return GetCurrentPackageFullName(ref n,IntPtr.Zero)==122&&n>0;}catch{return false;}}
    internal sealed class State{
        internal string Code;
        internal Dictionary<string,int> Apps=new Dictionary<string,int>(StringComparer.CurrentCultureIgnoreCase);
        internal int Count{get{return Apps.Values.Sum();}}
        internal int Security=-1;
        internal State(string code){Code=code;}
    }
    // In a normal EXE no private notification database is read. Only explicit
    // accessible numeric labels exposed by the native taskbar can be used.
    static State TaskbarBadges(){
        var state=new State("unpackaged");state.Security=SecurityHealth();
        try{
            var h=FindWindow("Shell_TrayWnd",null);if(h==IntPtr.Zero)return state;
            var root=AutomationElement.FromHandle(h);if(root==null)return state;
            var elements=root.FindAll(TreeScope.Descendants,new PropertyCondition(AutomationElement.ClassNameProperty,"Taskbar.TaskListButtonAutomationPeer"));
            string[] names={"Telegram","Discord","WhatsApp","Signal","Slack","Microsoft Teams","Viber","Messenger","ВКонтакте","VK"};
            foreach(AutomationElement el in elements){
                string label=el.Current.Name??"";
                string name=names.FirstOrDefault(n=>label.IndexOf(n,StringComparison.OrdinalIgnoreCase)>=0);
                if(name==null)continue;
                Match m=Regex.Match(label,@"(?<!\d)(\d{1,3})\+?\s*(?:unread|new messages?|notifications?|непрочитанн\w*|нов(?:ых|ое|ые) сообщени\w*|уведомлени\w*)",RegexOptions.IgnoreCase);
                if(!m.Success)continue;
                int count;if(!Int32.TryParse(m.Groups[1].Value,out count))continue;
                int existing;state.Apps.TryGetValue(name,out existing);state.Apps[name]=Math.Max(count,existing);
            }
            if(state.Apps.Count>0)state.Code="badges";
        }catch{}
        return state;
    }
    static Type Listener(){return Type.GetType("Windows.UI.Notifications.Management.UserNotificationListener, Windows, ContentType=WindowsRuntime",false);}
    static string Access(Type t,object instance){return Convert.ToString(t.GetMethod("GetAccessStatus",Type.EmptyTypes).Invoke(instance,null));}
    static async Task<object> Await(object op,Type result,int timeout){
        var task=WinRtOperation.AsTask(op,result);
        if(task==null)throw new NotSupportedException();
        if(timeout>0&&await Task.WhenAny(task,Task.Delay(timeout))!=task)throw new TimeoutException();
        await task;return task.GetType().GetProperty("Result").GetValue(task,null);
    }
    internal static async Task<State> Read(bool request){
        if(!HasIdentity())return await Task.Run(()=>TaskbarBadges());
        try{
            var t=Listener();if(t==null)return await Task.Run(()=>TaskbarBadges());
            object instance=t.GetProperty("Current",BindingFlags.Public|BindingFlags.Static).GetValue(null,null);
            string access=Access(t,instance);
            if(request&&access!="Allowed"){
                var method=t.GetMethod("RequestAccessAsync",Type.EmptyTypes);
                await Await(method.Invoke(instance,null),method.ReturnType.GetGenericArguments()[0],0);
                access=Access(t,instance);
            }
            if(access!="Allowed"){var x=await Task.Run(()=>TaskbarBadges());if(x.Code!="badges")x.Code=access=="Denied"?"denied":"permission";return x;}
            var get=t.GetMethods().First(m=>m.Name=="GetNotificationsAsync"&&m.GetParameters().Length==1);
            object kind=Enum.Parse(get.GetParameters()[0].ParameterType,"Toast");
            var values=await Await(get.Invoke(instance,new[]{kind}),get.ReturnType.GetGenericArguments()[0],4500) as IEnumerable;
            if(Access(t,instance)!="Allowed"||values==null)return await Task.Run(()=>TaskbarBadges());
            var state=new State("allowed");state.Security=SecurityHealth();
            var nt=Type.GetType("Windows.UI.Notifications.UserNotification, Windows, ContentType=WindowsRuntime",false);
            if(nt==null)return await Task.Run(()=>TaskbarBadges());
            foreach(object n in values){
                string name=Art.L("Другое приложение");
                try{var p=nt.GetProperty("AppInfo");object app=p.GetValue(n,null);var q=p.PropertyType.GetProperty("DisplayInfo");object di=q.GetValue(app,null);var label=q.PropertyType.GetProperty("DisplayName").GetValue(di,null) as string;if(!String.IsNullOrWhiteSpace(label))name=label;}catch{}
                int count;state.Apps.TryGetValue(name,out count);state.Apps[name]=count+1;
            }
            return state;
        }catch{return await Task.Run(()=>TaskbarBadges());}
    }
}
partial class Dock {
    readonly DispatcherTimer noticesTimer=new DispatcherTimer{Interval=TimeSpan.FromSeconds(5)};
    readonly DispatcherTimer noticeClick=new DispatcherTimer();
    KaplyaNotifications.State notices=new KaplyaNotifications.State("checking");
    bool noticesBusy;Border bellBadge,shieldBadge;TextBlock bellNumber,shieldNumber;
    StackPanel noticeBody;string noticeSignature="";
    readonly List<Tuple<Entry,Border,TextBlock>> pinBadges=new List<Tuple<Entry,Border,TextBlock>>();
    [DllImport("user32.dll",EntryPoint="keybd_event")]static extern void NoticeKey(byte key,byte scan,uint flags,UIntPtr extra);
    void SetupNotificationIsland(){
        noticeClick.Interval=TimeSpan.FromMilliseconds(System.Windows.Forms.SystemInformation.DoubleClickTime+20);
        noticeClick.Tick+=(s,e)=>{noticeClick.Stop();if(!closing)Open("notifications");};
        Closed+=(s,e)=>noticeClick.Stop();
        noticesTimer.Tick+=(s,e)=>RefreshNotices(false);
        Loaded+=(s,e)=>{noticesTimer.Start();RefreshNotices(false);};Closed+=(s,e)=>noticesTimer.Stop();
    }
    static Border NoticeBadge(out TextBlock t){
        t=Art.Txt("",10,"FFFFFF",true);t.TextAlignment=TextAlignment.Center;
        // A badge has its own dark pink surface, independent of the theme.
        t.Foreground=Art.B("FFFFFF");
        return new Border{Child=t,MinWidth=16,Height=16,CornerRadius=new CornerRadius(8),Padding=new Thickness(3,0,3,0),HorizontalAlignment=HorizontalAlignment.Right,VerticalAlignment=VerticalAlignment.Top,Margin=new Thickness(0,1,1,0),Background=Art.Grad(55,"B72757","A8153D"),IsHitTestVisible=false,Visibility=Visibility.Collapsed};
    }
    FrameworkElement NotificationTile(int h,bool small){
        var g=new Grid{Width=spacing,Height=h};g.Children.Add(Art.Glyph("\uEA8F",small?19:23));
        bellBadge=NoticeBadge(out bellNumber);g.Children.Add(bellBadge);PaintNoticeBadges();
        return Art.Btn(g,Art.L("Уведомления Windows · двойной клик: центр Windows"),spacing,h,()=>{
            if(noticeClick.IsEnabled){noticeClick.Stop();OpenNativeNotices();}
            else noticeClick.Start();
        },pref.Motion);
    }
    sealed class TrayProc {public int Pid;public string Exe,Name,AppId;public long StartTicks;}
    sealed class TrayApp {public Entry Entry;public string Target,Package;public ImageSource Icon;public bool Minimized;public List<TrayProc> Processes=new List<TrayProc>();public List<TrayGame> Games=new List<TrayGame>();}
    FrameworkElement TrayTile(int h,bool small){
        return Art.Btn(Art.Glyph("\uE70E",small?16:19),Art.L("Фоновые приложения Капли"),spacing,h,()=>Open("tray"),pref.Motion,false);
    }
    static string TrayNorm(string v){return new string((v??"").Where(Char.IsLetterOrDigit).Select(Char.ToLowerInvariant).ToArray());}
    static bool TraySame(string a,string b){return !String.IsNullOrEmpty(a)&&String.Equals(a,b,StringComparison.OrdinalIgnoreCase);}
    static string TrayPath(string path){
        try{if(String.IsNullOrWhiteSpace(path)||path.Length<4||path[1]!=':'||path[2]!='\\')return null;return System.IO.Path.GetFullPath(path);}catch{return null;}
    }
    static string TrayTarget(Entry entry,object shell){
        if(entry==null||!Prefs.Allowed(entry.Path)||BarShortcuts.IsPackagedEntry(entry.Path))return null;
        string path=entry.Path;object link=null;
        try{
            if(System.IO.Path.GetExtension(path).Equals(".lnk",StringComparison.OrdinalIgnoreCase)){
                if(shell==null)return null;
                link=shell.GetType().InvokeMember("CreateShortcut",BindingFlags.InvokeMethod,null,shell,new object[]{path});
                path=link.GetType().InvokeMember("TargetPath",BindingFlags.GetProperty,null,link,null) as string;
            }
            path=TrayPath(path);
            return path!=null&&path.EndsWith(".exe",StringComparison.OrdinalIgnoreCase)&&System.IO.File.Exists(path)?path:null;
        }catch{return null;}finally{if(link!=null&&Marshal.IsComObject(link))Marshal.ReleaseComObject(link);}
    }
    static List<TrayProc> TrayRunning(bool packages){
        int sessionId,self;using(var mine=Process.GetCurrentProcess()){sessionId=mine.SessionId;self=mine.Id;}
        string os=Environment.GetFolderPath(Environment.SpecialFolder.Windows).TrimEnd('\\')+"\\";
        var result=new List<TrayProc>();
        foreach(var p in Process.GetProcesses())using(p){
            try{
                if(p.Id==self||p.SessionId!=sessionId)continue;
                string exe=TrayPath(p.MainModule.FileName);if(exe==null||exe.StartsWith(os,StringComparison.OrdinalIgnoreCase))continue;
                result.Add(new TrayProc{Pid=p.Id,Exe=exe,Name=p.ProcessName,AppId=packages?BarShortcuts.ProcessKey(p.Id):"",StartTicks=p.StartTime.ToUniversalTime().Ticks});
            }catch{}
        }
        return result;
    }
    static bool TrayMatches(TrayProc proc,Entry entry,string target,string package){
        if(!String.IsNullOrEmpty(package))return TraySame(package,proc.AppId);
        if(TraySame(target,proc.Exe))return true;
        if(String.IsNullOrEmpty(target))return false;
        var dir=System.IO.Path.GetDirectoryName(target);
        if(String.IsNullOrEmpty(dir)||dir.Length<12)return false;
        string name=TrayNorm(entry.Name),process=TrayNorm(proc.Name);
        return name.Length>=4&&name==process&&proc.Exe.StartsWith(dir.TrimEnd('\\')+"\\",StringComparison.OrdinalIgnoreCase);
    }
    static List<TrayApp> ReadKaplyaTray(Entry[] entries){
        var running=TrayRunning(entries.Any(e=>BarShortcuts.IsPackagedEntry(e.Path)));
        var windows=Native.Windows();var assigned=new HashSet<int>();var list=new List<TrayApp>();object shell=null;
        try{
            try{shell=Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));}catch{}
            foreach(var entry in entries){
                if(list.Count>=40)break;
                try{
                    string package=BarShortcuts.IsPackagedEntry(entry.Path)?entry.Path.Substring(@"shell:AppsFolder\".Length):null;
                    string target=package==null?TrayTarget(entry,shell):null;if(package==null&&target==null)continue;
                    var matched=running.Where(p=>TrayMatches(p,entry,target,package)).ToList();
                    if(matched.Count==0||matched.Any(p=>assigned.Contains(p.Pid)))continue;
                    foreach(var p in matched)assigned.Add(p.Pid);
                    var ids=new HashSet<int>(matched.Select(p=>p.Pid));
                    var appWindows=windows.Where(w=>ids.Contains(w.Pid)).ToList();
                    if(appWindows.Any(w=>!Native.IsIconic(w.Handle)))continue;
                    ImageSource icon=entry.Icon;
                    if(icon==null||!icon.IsFrozen)icon=Native.FileIcon(matched[0].Exe);
                    var app=new TrayApp{Entry=entry,Target=target,Package=package,Icon=icon,Minimized=appWindows.Count>0,Processes=matched};
                    if(TrayExeName(TrayExe(app))=="steam")app.Games=TraySteamGames(TrayExe(app));
                    list.Add(app);
                }catch{}
            }
        }finally{if(shell!=null&&Marshal.IsComObject(shell))Marshal.ReleaseComObject(shell);}
        return list.OrderBy(a=>a.Entry.Name,StringComparer.CurrentCultureIgnoreCase).ToList();
    }
    async void ActivateKaplyaTray(TrayApp app){
        var owner=panel;
        try{
            var window=await Task.Run(()=>{
                var running=TrayRunning(!String.IsNullOrEmpty(app.Package));
                var ids=new HashSet<int>(running.Where(p=>TrayMatches(p,app.Entry,app.Target,app.Package)).Select(p=>p.Pid));
                return Native.Windows().FirstOrDefault(w=>ids.Contains(w.Pid));
            });
            if(closing||panel!=owner||page!="tray")return;
            if(window!=null&&Native.IsWindow(window.Handle)){Switch(window);return;}
            bool valid=await Task.Run(()=>{
                object shell=null;
                try{
                    if(!Prefs.Allowed(app.Entry.Path))return false;
                    if(app.Package!=null)return BarShortcuts.IsPackagedEntry(app.Entry.Path)&&TraySame(app.Package,app.Entry.Path.Substring(@"shell:AppsFolder\".Length));
                    if(System.IO.Path.GetExtension(app.Entry.Path).Equals(".lnk",StringComparison.OrdinalIgnoreCase))shell=Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
                    return TraySame(app.Target,TrayTarget(app.Entry,shell));
                }catch{return false;}finally{if(shell!=null&&Marshal.IsComObject(shell))Marshal.ReleaseComObject(shell);}
            });
            if(closing||panel!=owner||page!="tray")return;
            if(valid)Run(app.Entry.Path);else MessageBox.Show(Art.L("Ярлык изменился или недоступен. Обнови список."),"Капля");
        }catch{if(!closing&&page=="tray")MessageBox.Show(Art.L("Не удалось открыть приложение. Обнови список."),"Капля");}
    }
    async void TrayPanel(){
        var holder=new StackPanel();content.Children.Add(holder);var owner=panel;
        var info=Art.Txt(Art.L("Поиск фоновых приложений…"),14,"D8F5FF");info.Margin=new Thickness(6,5,6,8);holder.Children.Add(info);
        var entries=pref.Pins.Concat(shortcuts).Concat(catalog).Where(x=>x!=null&&!String.IsNullOrWhiteSpace(x.Path)).GroupBy(x=>x.Path,StringComparer.OrdinalIgnoreCase).Select(g=>g.First()).Take(600).Select(e=>new Entry(e.Path){Name=e.Name,Key=e.Key,Icon=e.Icon}).ToArray();
        List<TrayApp> apps;
        try{apps=await Task.Run(()=>ReadKaplyaTray(entries));}catch{apps=new List<TrayApp>();}
        if(closing||panel!=owner||page!="tray")return;
        holder.Children.Clear();
        Action<string> heading=text=>{var t=Art.Txt(text,12,"C8EAFB",true);t.Margin=new Thickness(7,7,0,3);holder.Children.Add(t);};
        foreach(bool minimized in new[]{false,true}){
            var group=apps.Where(a=>a.Minimized==minimized).ToArray();if(group.Length==0)continue;
            heading(minimized?Art.L("Свёрнутые окна"):Art.L("Работают в фоне"));
            var grid=new System.Windows.Controls.Primitives.UniformGrid{Columns=4};holder.Children.Add(grid);
            foreach(var app in group){
                var stack=new StackPanel{HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center};
                stack.Children.Add(app.Icon!=null?(UIElement)Art.Pic(app.Icon,32):Art.Glyph("\uECAA",29));
                var name=Art.Txt(app.Entry.Name,11,"F5FAFF",true);name.Width=80;name.TextAlignment=TextAlignment.Center;name.Margin=new Thickness(0,5,0,0);stack.Children.Add(name);
                var tile=Art.Btn(stack,app.Entry.Name,90,72,()=>ActivateKaplyaTray(app),pref.Motion,true);
                TrayContextMenu(tile,app);grid.Children.Add(tile);
            }
        }
        if(apps.Count==0)heading(Art.L("Нет совпадающих фоновых приложений."));
        holder.Children.Add(Art.Btn(Art.Txt(Art.L("Обновить список"),13,"ACFFFF",true),Art.L("Перечитать приложения"),372,40,()=>Open("tray",true),pref.Motion));
        var hint=Art.Txt(TrayL("ЛКМ — открыть. ПКМ — действия приложения. Набор команд зависит от программы.","Left click to open. Right click for app actions. Available commands depend on the app."),12,"C8EAFB");hint.TextWrapping=TextWrapping.Wrap;hint.TextTrimming=TextTrimming.None;hint.Margin=new Thickness(8,5,8,8);holder.Children.Add(hint);
    }

    // App-aware menu, separate from the shell notification-area implementation.
    // Only operate on the process identity observed in this tray snapshot.
    sealed class TrayGame {
        public uint Id;public string Name;public long LastPlayed;
    }
    sealed class TrayAction {
        public string Label,Icon,Kind,Value;public bool Danger;
        public TrayAction(string label,string icon,string kind,string value="",bool danger=false){
            Label=label;Icon=icon;Kind=kind;Value=value;Danger=danger;
        }
    }
    static string TrayL(string ru,string en){return Art.English?en:ru;}
    static string TrayExeName(string path){
        try{return System.IO.Path.GetFileNameWithoutExtension(path??"").ToLowerInvariant();}catch{return "";}
    }
    static string TrayExe(TrayApp app){
        if(app==null)return null;
        return app.Processes.Where(p=>TraySame(p.Exe,app.Target)).Select(p=>p.Exe).FirstOrDefault()??
               app.Processes.Select(p=>p.Exe).FirstOrDefault();
    }
    static bool TrayIsBrowser(string name){
        return new[]{"msedge","chrome","brave","firefox","opera","browser","vivaldi"}.Contains(name);
    }
    static bool TrayIsMedia(string name){
        return new[]{"spotify","yandexmusic","yandex music","music","vlc","discord","discordcanary","discordptb","obs64","obs32","obs","foobar2000","audacity","aimp","teams","ms-teams"}.Contains(name);
    }
    static bool TrayCanManage(TrayApp app){
        var exe=TrayExeName(TrayExe(app));
        // Never stop Windows, security products, Kaplya's own shell/session helpers,
        // service hosts, runtimes, or an unidentified launcher.
        if(String.IsNullOrEmpty(exe))return false;
        if(new[]{"kaplya","check","explorer","svchost","services","lsass","csrss","winlogon","wininit","dwm","runtimebroker","applicationframehost","securityhealthservice","securityhealthsystray","msmpeng","msascuil","nissrv","taskhostw","system","smss","spoolsv"}.Contains(exe))return false;
        if(exe.Contains("defender")||exe.Contains("antivirus")||exe.Contains("securityhealth")||exe.Contains("avast")||exe.Contains("kaspersky")||exe.Contains("malwarebytes")||exe.Contains("bitdefender")||exe.Contains("eset"))return false;
        return true;
    }
    static bool TrayCanForce(TrayApp app){
        // Forced termination is confined to known interactive clients, only after
        // a separate explicit confirmation. No services or synchronization clients.
        return TrayCanManage(app)&&new[]{"telegram","discord","discordcanary","discordptb","msedge","chrome","brave","firefox","opera","vivaldi","spotify","yandexmusic","yandex music","lm studio","lmstudio","epicgameslauncher","battle.net","battlenet","whatsapp","signal","slack","viber","vlc","teams","ms-teams"}.Contains(TrayExeName(TrayExe(app)));
    }
    static string TrayVdfValue(string data,string key){
        var match=Regex.Match(data,"(?im)^\\s*\""+Regex.Escape(key)+"\"\\s+\"(?<value>(?:\\\\.|[^\"\\\\])*)\"");
        return match.Success?match.Groups["value"].Value.Replace("\\\\","\\").Replace("\\\"","\""):null;
    }
    static List<TrayGame> TraySteamGames(string exe){
        var found=new List<TrayGame>();
        var budget=Stopwatch.StartNew();int scanned=0;
        try{
            if(TrayExeName(exe)!="steam"||!System.IO.File.Exists(exe))return found;
            var root=System.IO.Path.GetDirectoryName(exe);
            var locations=new HashSet<string>(StringComparer.OrdinalIgnoreCase){root};
            var library=System.IO.Path.Combine(root,"steamapps","libraryfolders.vdf");
            if(System.IO.File.Exists(library)&&new System.IO.FileInfo(library).Length<=4*1024*1024){
                var data=System.IO.File.ReadAllText(library);
                foreach(Match m in Regex.Matches(data,"(?im)^\\s*\"path\"\\s+\"(?<value>(?:\\\\.|[^\"\\\\])*)\"").Cast<Match>().Take(40)){
                    string path=TrayPath(m.Groups["value"].Value.Replace("\\\\","\\"));
                    if(path!=null&&new System.IO.DriveInfo(System.IO.Path.GetPathRoot(path)).DriveType==System.IO.DriveType.Fixed)locations.Add(path);
                }
            }
            foreach(string loc in locations){
                if(budget.ElapsedMilliseconds>1800||scanned>=1200)break;
                try{
                    string dir=System.IO.Path.Combine(loc,"steamapps");
                    if(!System.IO.Directory.Exists(dir))continue;
                    foreach(string file in System.IO.Directory.EnumerateFiles(dir,"appmanifest_*.acf")){
                        if(budget.ElapsedMilliseconds>1800||scanned++>=1200)break;
                        try{
                            if(new System.IO.FileInfo(file).Length>256*1024)continue;
                            string text=System.IO.File.ReadAllText(file);uint id;long last=0;
                            if(!UInt32.TryParse(TrayVdfValue(text,"appid"),out id)||id==0||
                                !String.Equals(System.IO.Path.GetFileName(file),"appmanifest_"+id+".acf",StringComparison.OrdinalIgnoreCase))continue;
                            string name=TrayVdfValue(text,"name");
                            if(String.IsNullOrWhiteSpace(name))continue;
                            Int64.TryParse(TrayVdfValue(text,"LastPlayed"),out last);
                            name=new string(name.Where(ch=>!Char.IsControl(ch)).Take(65).ToArray()).Trim();
                            if(name.Length>0)found.Add(new TrayGame{Id=id,Name=name,LastPlayed=last});
                        }catch{}
                    }
                }catch{}
            }
        }catch{}
        return found.GroupBy(g=>g.Id).Select(g=>g.OrderByDescending(x=>x.LastPlayed).First()).OrderByDescending(g=>g.LastPlayed).Take(1200).ToList();
    }
    static List<TrayAction> TrayActions(TrayApp app){
        string name=app.Entry.Name,exe=TrayExeName(TrayExe(app));
        var list=new List<TrayAction>();
        Action<string,string,string,string,string> add=(ru,en,icon,kind,value)=>list.Add(new TrayAction(TrayL(ru,en),icon,kind,value));
        add("Открыть "+name,"Open "+name,"\uE8A7","open","");
        if(exe=="steam"){
            foreach(var game in app.Games.Where(g=>g.LastPlayed>0&&g.Id!=250820&&g.Id!=228980).Take(5)){
                list.Add(new TrayAction(game.Name,"\uE7FC","args","steam://run/"+game.Id));
            }
            add("Магазин","Store","\uE719","args","steam://store");
            add("Библиотека","Library","\uE8F1","args","steam://open/games/details");
            add("Сообщество","Community","\uE902","args","steam://url/CommunityHome");
            add("Друзья","Friends","\uE716","args","steam://open/friends");
            add("Загрузки","Downloads","\uE896","args","steam://open/downloads");
            add("Настройки Steam","Steam settings","\uE713","args","steam://open/settings");
            add("Big Picture","Big Picture","\uE7F4","args","steam://open/bigpicture");
            if(app.Games.Any(g=>g.Id==250820))add("SteamVR","SteamVR","\uE7F4","args","steam://run/250820");
        }else if(exe=="telegram"){
            add("Настройки Telegram","Telegram settings","\uE713","uri","tg://settings");
            add("Уведомления Telegram","Telegram notifications","\uEA8F","uri","tg://settings/notifications");
        }else if(TrayIsBrowser(exe)){
            add("Новое окно","New window","\uE8A7","args",exe=="firefox"?"-new-window about:blank":"--new-window about:blank");
            add(exe=="msedge"?"Окно InPrivate":"Приватное окно",exe=="msedge"?"InPrivate window":"Private window","\uE72E","args",exe=="firefox"?"-private-window":exe=="msedge"?"--inprivate":exe=="opera"?"--private":"--incognito");
        }else if(exe=="onedrive"){
            string folder=Environment.GetEnvironmentVariable("OneDrive");
            if(!String.IsNullOrWhiteSpace(folder)&&System.IO.Directory.Exists(folder))add("Папка OneDrive","OneDrive folder","\uE8B7","folder",folder);
        }
        if(TrayIsMedia(exe))add("Микшер громкости","Volume mixer","\uE767","uri","ms-settings:apps-volume");
        if(exe!="steam"&&exe!="onedrive"&&exe!="telegram")add("Настройки уведомлений Windows","Windows notification settings","\uEA8F","uri","ms-settings:notifications");
        add("Системный трей Windows","Windows system tray","\uE70E","native","");
        string path=TrayExe(app);
        if(!String.IsNullOrEmpty(path)&&String.IsNullOrEmpty(app.Package))add("Расположение файла","Open file location","\uE8B7","folder",System.IO.Path.GetDirectoryName(path));
        if(TrayCanManage(app))list.Add(new TrayAction(TrayL(exe=="steam"?"Выйти из Steam":"Закрыть "+name,exe=="steam"?"Exit Steam":"Close "+name),"\uE711","close","",true));
        return list;
    }
    static bool TraySnapshotMatches(TrayApp app,TrayProc proc){
        return app.Processes.Any(old=>old.Pid==proc.Pid&&old.StartTicks>0&&old.StartTicks==proc.StartTicks&&TraySame(old.Exe,proc.Exe)&&
            (String.IsNullOrEmpty(app.Package)||TraySame(old.AppId,proc.AppId)));
    }
    static List<TrayProc> TrayCurrent(TrayApp app){
        return TrayRunning(!String.IsNullOrEmpty(app.Package)).Where(p=>TraySnapshotMatches(app,p)).ToList();
    }
    static bool TrayExact(Process p,TrayProc snap){
        try{
            using(var mine=Process.GetCurrentProcess()){
                return p.Id!=mine.Id&&p.SessionId==mine.SessionId&&p.StartTime.ToUniversalTime().Ticks==snap.StartTicks&&TraySame(TrayPath(p.MainModule.FileName),snap.Exe);
            }
        }catch{return false;}
    }
    static bool TrayStartExact(TrayApp app,string args){
        string exe=TrayExe(app);
        if(!TrayCurrent(app).Any(p=>TraySame(p.Exe,exe)))return false;
        try{
            var info=new ProcessStartInfo(exe,args){UseShellExecute=true,WorkingDirectory=System.IO.Path.GetDirectoryName(exe)};
            using(var p=Process.Start(info)){}
            return true;
        }catch{return false;}
    }
    // Ask apps with a main window to close normally. Tray-only clients may
    // ignore WM_CLOSE; only known clients can be force-closed with consent.
    [DllImport("user32.dll",EntryPoint="GetWindowThreadProcessId")]static extern uint TrayWindowPid(IntPtr hwnd,out int pid);
    static void TrayRequestClose(TrayApp app,List<TrayProc> current){
        foreach(var snap in current){
            try{
                using(var p=Process.GetProcessById(snap.Pid)){
                    if(!TrayExact(p,snap))continue;
                    var windows=Native.Windows().Where(w=>w.Pid==p.Id).ToList();
                    if(windows.Count==0)p.CloseMainWindow();
                    else foreach(var window in windows){
                        int pid;
                        if(TrayWindowPid(window.Handle,out pid)!=0&&pid==snap.Pid&&TrayExact(p,snap)&&Native.IsWindow(window.Handle))AppPreviewPost(window.Handle,0x10,IntPtr.Zero,IntPtr.Zero);
                    }
                }
            }catch{}
        }
    }
    static int TrayForceClose(List<TrayProc> current){
        int count=0;
        foreach(var snap in current){
            try{
                using(var p=Process.GetProcessById(snap.Pid)){
                    if(!TrayExact(p,snap))continue;
                    p.Kill();count++;
                }
            }catch{}
        }
        return count;
    }
    void TrayTell(string ru,string en){
        MessageBox.Show(TrayL(ru,en),"Капля",MessageBoxButton.OK,MessageBoxImage.Information);
    }
    bool TrayConfirm(string ru,string en){
        dialog=true;
        try{return MessageBox.Show(TrayL(ru,en),"Капля",MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No)==MessageBoxResult.Yes;}
        finally{dialog=false;}
    }
    void TrayRefresh(GlassWindow owner){
        if(!closing&&panel==owner&&page=="tray")Open("tray",true);
    }
    bool trayCloseBusy;
    async void TrayCloseApp(TrayApp app,GlassWindow owner){
        if(closing||trayCloseBusy||!TrayCanManage(app))return;
        if(!TrayConfirm("Закрыть "+app.Entry.Name+"? Несохранённые данные или текущие задачи могут прерваться.","Close "+app.Entry.Name+"? Unsaved work or active tasks may be interrupted."))return;
        trayCloseBusy=true;
        try{
            var current=await Task.Run(()=>TrayCurrent(app));
            if(current.Count==0){TrayRefresh(owner);return;}
            string exe=TrayExeName(TrayExe(app));
            bool special=exe=="steam"||exe=="onedrive";
            if(special){
                bool sent=await Task.Run(()=>TrayStartExact(app,exe=="steam"?"-shutdown":"/shutdown"));
                if(!sent){TrayTell("Команда завершения недоступна. Закрой приложение через его родное меню.","Exit command unavailable. Use the application's own menu.");return;}
            }else await Task.Run(()=>TrayRequestClose(app,current));
            await Task.Delay(special?2400:1300);
            var remaining=await Task.Run(()=>TrayCurrent(app));
            if(remaining.Count>0&&!closing){
                if(special){
                    TrayTell("Команда выхода отправлена. Если приложение выполняет задачу, дождись её завершения и обнови список.","Exit requested. If the application is busy, wait and refresh the list.");
                }else if(TrayCanForce(app)){
                    if(TrayConfirm("Приложение осталось в фоне. Принудительно завершить только его процессы? Несохранённые данные могут быть потеряны.","The application is still running. Force close only its processes? Unsaved data may be lost.")){
                        await Task.Run(()=>TrayForceClose(remaining.Where(p=>TraySame(p.Exe,TrayExe(app))).ToList()));
                        await Task.Delay(350);
                        var still=await Task.Run(()=>TrayCurrent(app));
                        if(still.Count>0)TrayTell("Некоторые процессы не удалось завершить. Системные и другие приложения не тронуты.","Some processes could not be closed. System and other applications were left alone.");
                    }
                }else TrayTell("Приложение не завершилось штатно. Воспользуйся его родным меню выхода; принудительное завершение отключено для этого приложения.","The app did not exit normally. Use its own Exit menu; force close is disabled for this app.");
            }
        }catch{if(!closing)TrayTell("Не удалось закрыть приложение.","Could not close the application.");}
        finally{trayCloseBusy=false;TrayRefresh(owner);}
    }
    async void TrayExecute(TrayApp app,TrayAction action,GlassWindow owner){
        if(closing||panel!=owner||page!="tray")return;
        if(action.Kind=="open"){ActivateKaplyaTray(app);return;}
        if(action.Kind=="close"){TrayCloseApp(app,owner);return;}
        if(action.Kind=="native"){
            Dismiss();await Dispatcher.InvokeAsync(new Action(()=>{try{NoticeKey(0x5B,0,0,UIntPtr.Zero);NoticeKey(0x42,0,0,UIntPtr.Zero);}finally{NoticeKey(0x42,0,2,UIntPtr.Zero);NoticeKey(0x5B,0,2,UIntPtr.Zero);}}),DispatcherPriority.Background);return;
        }
        try{
            if(action.Kind=="args"){
                if(!await Task.Run(()=>TrayStartExact(app,action.Value))){
                    if(!closing)TrayTell("Приложение изменилось или команда недоступна. Обнови список.","The application changed or the command is unavailable. Refresh the list.");return;
                }
                if(panel==owner)Dismiss();
            }else if(action.Kind=="folder"){
                if(!await Task.Run(()=>System.IO.Directory.Exists(action.Value))){TrayTell("Папка недоступна.","Folder unavailable.");return;}
                if(panel==owner)Run(action.Value);
            }else if(action.Kind=="uri"){
                if(panel==owner)Run(action.Value);
            }
        }catch{if(!closing)TrayTell("Не удалось выполнить действие.","Could not perform the action.");}
    }
    void TrayContextMenu(Button button,TrayApp app){
        Action show=()=>{
            var owner=panel;if(owner==null||page!="tray"||closing)return;
            if(currentPinWindow!=null){var old=currentPinWindow;currentPinWindow=null;old.Close();pinMenuOpen=false;}
            GlassWindow popup=null;
            try{
                var actions=TrayActions(app);
                Point pos=button.PointToScreen(new Point(button.ActualWidth,0));
                var work=System.Windows.Forms.Screen.FromPoint(new System.Drawing.Point((int)pos.X,(int)pos.Y)).WorkingArea;
                var source=PresentationSource.FromVisual(button);
                double scale=source!=null&&source.CompositionTarget!=null?source.CompositionTarget.TransformToDevice.M11:1;
                double w=Math.Min(300,Math.Max(180,work.Width/scale-16));
                double h=Math.Min(56+actions.Count*38+8,Math.Max(110,work.Height/scale-16));
                popup=new GlassWindow(true,pref.Shade){Owner=owner,ShowActivated=true,Waves=pref.WaterOn};
                var menu=popup;menu.Title=app.Entry.Name;menu.water.Brilliance=pref.Brilliance;
                menu.Configure(w,h,21,pref.Shade,pref.Motion);
                var layout=new StackPanel{Margin=new Thickness(9,8,9,8)};
                var title=Art.Row();title.Margin=new Thickness(9,2,8,6);
                if(app.Icon!=null){var pic=Art.Pic(app.Icon,24);pic.Margin=new Thickness(0,0,9,0);title.Children.Add(pic);}
                var titleText=Art.Txt(app.Entry.Name,15,"F7FCFF",true);titleText.MaxWidth=w-62;title.Children.Add(titleText);
                layout.Children.Add(title);
                var scroll=new ScrollViewer{VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,MaxHeight=h-54};
                var rows=new StackPanel();scroll.Content=rows;layout.Children.Add(scroll);
                foreach(var action in actions){
                    var row=Art.Row();row.Margin=new Thickness(9,0,4,0);
                    var glyph=Art.Glyph(action.Icon,16,action.Danger?"FFB6C5":"DDF8FF");glyph.Margin=new Thickness(0,0,10,0);row.Children.Add(glyph);
                    var label=Art.Txt(action.Label,13,action.Danger?"FFB6C5":"F7FCFF",true);label.MaxWidth=w-73;row.Children.Add(label);
                    var entry=Art.Btn(row,action.Label,w-35,36,()=>{
                        if(menu.IsVisible)menu.Close();
                        if(panel==owner&&!closing)owner.Activate();
                        TrayExecute(app,action,owner);
                    },pref.Motion,false);
                    rows.Children.Add(entry);
                }
                menu.Body.Children.Add(layout);
                double left=pos.X/scale+6,top=pos.Y/scale;
                if(left+w>work.Right/scale-6)left=button.PointToScreen(new Point(0,0)).X/scale-w-6;
                menu.Left=Math.Max(work.Left/scale+6,Math.Min(work.Right/scale-w-6,left));
                menu.Top=Math.Max(work.Top/scale+6,Math.Min(work.Bottom/scale-h-6,top));
                menu.PreviewKeyDown+=(s,e)=>{if(e.Key==System.Windows.Input.Key.Escape){e.Handled=true;menu.Close();if(panel==owner)owner.Activate();}};
                menu.Deactivated+=(s,e)=>menu.Dispatcher.BeginInvoke(new Action(()=>{if(currentPinWindow==menu&&!menu.IsActive)menu.Close();}));
                menu.Closed+=(s,e)=>{if(currentPinWindow==menu){currentPinWindow=null;pinMenuOpen=false;Later();}};
                currentPinWindow=menu;pinMenuOpen=true;menu.Show();menu.Activate();
            }catch(Exception err){
                if(currentPinWindow==popup){currentPinWindow=null;pinMenuOpen=false;}
                if(popup!=null&&popup.IsVisible)popup.Close();
                Debug.WriteLine("Kaplya tray menu: "+err.Message);
            }
        };
        button.PreviewMouseRightButtonUp+=(s,e)=>{e.Handled=true;show();};
        button.PreviewKeyDown+=(s,e)=>{
            if(e.Key==System.Windows.Input.Key.Apps||
               (e.Key==System.Windows.Input.Key.F10&&(System.Windows.Input.Keyboard.Modifiers&System.Windows.Input.ModifierKeys.Shift)!=0)){
                e.Handled=true;show();
            }
        };
    }

#if CHECK
    internal static void CheckTrayActions(){
        var steam=new TrayApp{Entry=new Entry("C:\\Steam\\steam.exe"){Name="Steam"},Target="C:\\Steam\\steam.exe"};
        steam.Processes.Add(new TrayProc{Pid=11,Exe=steam.Target,StartTicks=99});
        steam.Games.Add(new TrayGame{Id=42,Name="Sample game",LastPlayed=123});
        steam.Games.Add(new TrayGame{Id=250820,Name="SteamVR",LastPlayed=0});
        var list=TrayActions(steam);
        foreach(string value in new[]{"steam://run/42","steam://store","steam://open/games/details","steam://open/friends","steam://open/bigpicture","steam://run/250820"})
            if(!list.Any(a=>a.Value==value))throw new Exception("Missing Steam menu action "+value);
        if(!list.Any(a=>a.Kind=="close")||TrayCanForce(steam))throw new Exception("Steam exit safeguards");
        if(!TraySnapshotMatches(steam,new TrayProc{Pid=11,Exe=steam.Target,StartTicks=99})||
            TraySnapshotMatches(steam,new TrayProc{Pid=11,Exe=steam.Target,StartTicks=100}))throw new Exception("PID reuse safeguards");
        var tg=new TrayApp{Entry=new Entry("C:\\Telegram\\Telegram.exe"){Name="Telegram"},Target="C:\\Telegram\\Telegram.exe"};
        tg.Processes.Add(new TrayProc{Pid=12,Exe=tg.Target,StartTicks=99});
        if(!TrayActions(tg).Any(a=>a.Value=="tg://settings/notifications")||!TrayCanForce(tg))throw new Exception("Telegram actions");
        var shell=new TrayApp{Entry=new Entry("C:\\Windows\\explorer.exe"){Name="Explorer"},Target="C:\\Windows\\explorer.exe"};
        shell.Processes.Add(new TrayProc{Pid=13,Exe=shell.Target,StartTicks=98});
        if(TrayActions(shell).Any(a=>a.Kind=="close")||TrayCanForce(shell))throw new Exception("System process isolation");
        if(TrayVdfValue("\"appid\" \"42\"\n\"name\" \"Sample game\"","name")!="Sample game")throw new Exception("Steam manifest parser");
        Console.WriteLine("TRAY MENU TEST: PASS");
    }
#endif

    FrameworkElement SecurityTile(int h,bool small){
        var g=new Grid{Width=spacing,Height=h};g.Children.Add(Art.Glyph("\uEA18",small?19:23,"DDF7FF"));
        shieldBadge=NoticeBadge(out shieldNumber);g.Children.Add(shieldBadge);PaintNoticeBadges();
        return Art.Btn(g,Art.L("Безопасность Windows"),spacing,h,()=>{
            Dismiss();
            try{Process.Start(new ProcessStartInfo("windowsdefender:"){UseShellExecute=true});}
            catch{Run("ms-settings:windowsdefender");}
        },pref.Motion);
    }
    static string NKey(string s){return String.IsNullOrWhiteSpace(s)?"":new string(s.Where(Char.IsLetterOrDigit).Select(Char.ToLowerInvariant).ToArray());}
    static bool SameNoticeApp(string a,string b){a=NKey(a);b=NKey(b);return a.Length>2&&b.Length>2&&(a==b||(a.Length>=5&&b.StartsWith(a,StringComparison.Ordinal))||(b.Length>=5&&a.StartsWith(b,StringComparison.Ordinal)));}
    void AddPinNoticeBadge(Grid g,Entry pin){
        TextBlock t;var b=NoticeBadge(out t);g.Children.Add(b);pinBadges.Add(Tuple.Create(pin,b,t));
        PaintPinBadge(pin,b,t);
    }
    void PaintPinBadge(Entry pin,Border badge,TextBlock label){
        int count=notices.Apps.Where(n=>SameNoticeApp(n.Key,pin.Name)||SameNoticeApp(n.Key,pin.Key)).Sum(n=>n.Value);
        badge.Visibility=count>0?Visibility.Visible:Visibility.Collapsed;label.Text=count>99?"99+":count.ToString();
    }
    void PaintNoticeBadges(){
        bool available=notices.Code=="allowed"||notices.Code=="badges";
        if(bellBadge!=null){bellBadge.Visibility=!available||notices.Count==0?Visibility.Collapsed:Visibility.Visible;bellBadge.Background=available?Art.Grad(55,"FC7798","D8446E"):Art.Grad(55,"536B90","677FAD");bellNumber.Text=available?(notices.Count>99?"99+":notices.Count.ToString()):"";}
        foreach(var p in pinBadges)PaintPinBadge(p.Item1,p.Item2,p.Item3);
        if(shieldBadge!=null){
            int num=notices.Apps.Where(n=>SameNoticeApp(n.Key,"Windows Security")||SameNoticeApp(n.Key,"Безопасность Windows")).Sum(n=>n.Value);
            bool attention=notices.Security==2||notices.Security==3;
            shieldBadge.Visibility=num>0||attention?Visibility.Visible:Visibility.Collapsed;
            shieldBadge.Background=num>0?Art.Grad(55,"FC7798","D8446E"):Art.Grad(55,"FFC05A","E9A13B");
            shieldNumber.Text=num>0?(num>99?"99+":num.ToString()):"!";
        }
    }
    async void RefreshNotices(bool request){
        if(noticesBusy||closing)return;
        if(!pref.NotificationIsland){
            notices=new KaplyaNotifications.State("disabled");
            if(pref.SecurityIsland)notices.Security=KaplyaNotifications.SecurityHealth();
            PaintNoticeBadges();
            return;
        }
        noticesBusy=true;
        try{var n=await KaplyaNotifications.Read(request);if(closing||!pref.NotificationIsland)return;bool pulse=n.Count>notices.Count;notices=n;PaintNoticeBadges();
            if(pulse&&!pref.QuietNotifications&&pref.Motion&&bellBadge!=null)bellBadge.BeginAnimation(UIElement.OpacityProperty,new System.Windows.Media.Animation.DoubleAnimation(.45,1,TimeSpan.FromMilliseconds(300)){AutoReverse=true,RepeatBehavior=new System.Windows.Media.Animation.RepeatBehavior(2)});
            if(page=="notifications"&&panel!=null)DrawNoticePanel(false);
        }catch{}finally{noticesBusy=false;}
    }
    void OpenNativeNotices(){
        Dismiss();Dispatcher.BeginInvoke(new Action(()=>{try{NoticeKey(0x5B,0,0,UIntPtr.Zero);NoticeKey(0x4E,0,0,UIntPtr.Zero);}finally{NoticeKey(0x4E,0,2,UIntPtr.Zero);NoticeKey(0x5B,0,2,UIntPtr.Zero);}}),DispatcherPriority.Background);
    }
    void NotificationPanel(){noticeBody=new StackPanel();content.Children.Add(noticeBody);DrawNoticePanel(true);RefreshNotices(false);}
    void DrawNoticePanel(bool force){
        if(noticeBody==null)return;
        string sig=notices.Code+"|"+pref.QuietNotifications+"|"+String.Join("|",notices.Apps.OrderBy(x=>x.Key).Select(x=>x.Key+":"+x.Value));
        if(!force&&sig==noticeSignature)return;noticeSignature=sig;noticeBody.Children.Clear();
        Action<string,int> label=(s,n)=>{var text=Art.Txt(s,n,"D9F3FF");text.TextWrapping=TextWrapping.Wrap;text.TextTrimming=TextTrimming.None;text.Margin=new Thickness(8,4,8,8);noticeBody.Children.Add(text);};
        label(notices.Code=="allowed"?notices.Count+Art.L(" активных уведомлений Windows"):notices.Code=="badges"?Art.L("Непрочитанные в приложениях (не центр Windows): ")+notices.Count:Art.L("Общий счётчик не доступен в этой EXE-сборке."),15);
        foreach(var a in notices.Apps.OrderByDescending(x=>x.Value)){
            var row=Art.Row();row.Margin=new Thickness(8,5,8,5);row.Children.Add(Art.Txt(a.Key,14,"F6FCFF",true));row.Children.Add(Art.Txt("  "+a.Value,16,"ABF4FF",true));noticeBody.Children.Add(row);
        }
        if(KaplyaNotifications.HasIdentity()&&notices.Code!="allowed")noticeBody.Children.Add(Option(Art.L("Разрешить доступ"),"",372,()=>RefreshNotices(true)));
        noticeBody.Children.Add(Option(Art.L("Центр уведомлений Windows"),"\uEA8F",372,OpenNativeNotices));
        noticeBody.Children.Add(Option(pref.QuietNotifications?Art.L("Подсветка Капли: выкл."):Art.L("Подсветка Капли: вкл."),"\uE706",372,()=>{pref.QuietNotifications=!pref.QuietNotifications;pref.Save();DrawNoticePanel(true);},!pref.QuietNotifications));
        noticeBody.Children.Add(Option(Art.L("Настройки баннеров Windows"),"\uE713",372,()=>Run("ms-settings:notifications")));
        label(Art.L("Баннеры и «Не беспокоить» регулирует Windows. Цифры видны только там, где ОС или приложение предоставляет данные. Капля не читает текст сообщений."),12);
    }
}




