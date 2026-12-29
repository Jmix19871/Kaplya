using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

partial class Dock {
    readonly DispatcherTimer dotClickTimer=new DispatcherTimer();
    readonly System.Collections.Generic.Dictionary<string,double> extraCenters=new System.Collections.Generic.Dictionary<string,double>();
    readonly System.Collections.Generic.List<double> islandCuts=new System.Collections.Generic.List<double>();
    readonly System.Collections.Generic.HashSet<string> visibleDockPins=new System.Collections.Generic.HashSet<string>(StringComparer.OrdinalIgnoreCase);
    string DotTitle {get{return String.IsNullOrWhiteSpace(pref.DotName)?"ChatGPT":pref.DotName;}}
    static string CleanDotName(string s){return new string((s??"").Trim().Where(c=>!Char.IsControl(c)).Take(28).ToArray());}
    static bool DotUrlAllowed(string url){
        Uri u;return Uri.TryCreate(url,UriKind.Absolute,out u)&&u.Scheme==Uri.UriSchemeHttps&&
            String.Equals(u.Host,"chatgpt.com",StringComparison.OrdinalIgnoreCase)&&String.IsNullOrEmpty(u.UserInfo)&&u.IsDefaultPort&&
            (u.AbsolutePath=="/dots"||u.AbsolutePath.StartsWith("/dots/",StringComparison.Ordinal));
    }
    void SetupDotIsland(){
        dotClickTimer.Interval=TimeSpan.FromMilliseconds(Math.Min(400,System.Windows.Forms.SystemInformation.DoubleClickTime));
        dotClickTimer.Tick+=(s,e)=>{dotClickTimer.Stop();if(!closing)Open("dot");};
        Closed+=(s,e)=>dotClickTimer.Stop();
    }
    bool IsGptProcess(int pid){
        try{using(var p=Process.GetProcessById(pid)){return p.ProcessName.IndexOf("ChatGPT",StringComparison.OrdinalIgnoreCase)>=0;}}
        catch{return false;}
    }
    bool GptRunning(){var p=Process.GetProcessesByName("ChatGPT");try{return p.Length>0||tasks.Any(t=>IsGptProcess(t.Pid));}finally{foreach(var x in p)x.Dispose();}}
    static bool DesktopGptName(string name){
        if(String.IsNullOrWhiteSpace(name))return false;
        var n=new string(name.Where(Char.IsLetterOrDigit).Select(Char.ToLowerInvariant).ToArray());
        return n=="chatgpt"||n=="chatgptdesktop"||n=="chatgptwork"||n=="openaiChatgpt".ToLowerInvariant();
    }
    static void ReleaseDotShell(object v){
        if(v!=null&&System.Runtime.InteropServices.Marshal.IsComObject(v))try{System.Runtime.InteropServices.Marshal.ReleaseComObject(v);}catch{}
    }
    static bool StartRegisteredGpt(){
        object shell=null,folder=null,items=null;
        try{
            shell=Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application"));
            var flags=System.Reflection.BindingFlags.InvokeMethod;
            folder=shell.GetType().InvokeMember("NameSpace",flags,null,shell,new object[]{"shell:AppsFolder"});
            if(folder==null)return false;
            items=folder.GetType().InvokeMember("Items",flags,null,folder,null);
            var list=items as System.Collections.IEnumerable;
            if(list==null)return false;
            foreach(object item in list){
                try{
                    var props=System.Reflection.BindingFlags.GetProperty;
                    string name=Convert.ToString(item.GetType().InvokeMember("Name",props,null,item,null));
                    string appId=Convert.ToString(item.GetType().InvokeMember("Path",props,null,item,null));
                    // Only match registered OpenAI/ChatGPT identities, not an arbitrary web shortcut.
                    if(!DesktopGptName(name)||String.IsNullOrWhiteSpace(appId))continue;
                    if(appId.IndexOf("chatgpt",StringComparison.OrdinalIgnoreCase)<0&&appId.IndexOf("openai",StringComparison.OrdinalIgnoreCase)<0)continue;
                    item.GetType().InvokeMember("InvokeVerb",flags,null,item,new object[]{"open"});return true;
                }catch{}finally{ReleaseDotShell(item);}
            }
        }catch{}finally{ReleaseDotShell(items);ReleaseDotShell(folder);ReleaseDotShell(shell);}
        return false;
    }
    bool TryActivateDesktopGpt(){
        try{
            var existing=Native.Windows().FirstOrDefault(t=>Native.IsWindow(t.Handle)&&IsGptProcess(t.Pid));
            if(existing!=null){
                if(Native.IsIconic(existing.Handle))Native.ShowWindowAsync(existing.Handle,9);
                Native.SetForegroundWindow(existing.Handle);active=existing.Handle;return true;
            }
            foreach(var proc in Process.GetProcessesByName("ChatGPT")){
                using(proc){try{
                    var hwnd=proc.MainWindowHandle;
                    if(hwnd!=IntPtr.Zero&&Native.IsWindow(hwnd)){
                        if(Native.IsIconic(hwnd))Native.ShowWindowAsync(hwnd,9);
                        Native.SetForegroundWindow(hwnd);return true;
                    }
                }catch{}}
            }
            if(StartRegisteredGpt())return true;
            foreach(var app in shortcuts.Concat(pref.Pins).Concat(catalog)){
                if(app==null||!DesktopGptName(app.Name)||!Prefs.Allowed(app.Path))continue;
                if(!DesktopGptName(app.Key)&&!BarShortcuts.PackageId(app.Key))continue;
                try{
                    var launch=new ProcessStartInfo(app.Path){UseShellExecute=true};
                    string dir=AppStartingDirectory(app.Path);if(!String.IsNullOrWhiteSpace(dir))launch.WorkingDirectory=dir;
                    Process.Start(launch);return true;
                }catch{}
            }
        }catch{}
        return false;
    }
    void ActivateChatGpt(){
        Dismiss();if(!TryActivateDesktopGpt())Run("https://chatgpt.com/");
    }
    void OpenDotConversation(){
        Dismiss();
        if(TryActivateDesktopGpt())return;
        Run(DotUrlAllowed(pref.DotUrl)?pref.DotUrl:"https://chatgpt.com/dots");
    }
    FrameworkElement DotTile(int h,bool small){
        double width=small?100:120;
        var row=Art.Row();row.HorizontalAlignment=HorizontalAlignment.Center;
        var orb=new Grid{Width=small?27:31,Height=small?27:31,Margin=new Thickness(2,0,5,0)};
        orb.Children.Add(new Border{CornerRadius=new CornerRadius(20),Background=Art.Grad(65,"70E2FFFF","5573ACF9","6E9796FF"),BorderBrush=Art.B("86E1F7FF"),BorderThickness=new Thickness(1)});
        var sparkle=Art.Glyph("\uE9F9",small?16:20,"DBFFFF");sparkle.VerticalAlignment=VerticalAlignment.Center;orb.Children.Add(sparkle);row.Children.Add(orb);
        var text=new StackPanel{Width=small?59:74,VerticalAlignment=VerticalAlignment.Center};text.Children.Add(Art.Txt(DotTitle,small?12:13,"FFFFFF",true));text.Children.Add(Art.Txt("ChatGPT",9,"BFD9EE"));row.Children.Add(text);
        return Art.Btn(row,Art.L("Персональный помощник · два клика — чат Dot"),width,h,()=>{
            if(dotClickTimer.IsEnabled){dotClickTimer.Stop();OpenDotConversation();}
            else dotClickTimer.Start();
        },pref.Motion,false);
    }
    void DotPanel(){
        Action<string,int> note=(t,n)=>{var label=Art.Txt(t,n,"D2E8F5");label.TextTrimming=TextTrimming.None;label.TextWrapping=TextWrapping.Wrap;label.Margin=new Thickness(6,4,6,7);content.Children.Add(label);};
        note(GptRunning()?Art.L("ChatGPT запущен"):Art.L("ChatGPT не обнаружен в фоне"),14);
        content.Children.Add(Option(Art.L("Перейти к чату ")+DotTitle,"\uE8BD",372,OpenDotConversation,true,46));
        content.Children.Add(Option(Art.L("Открыть приложение ChatGPT"),"\uE8A7",372,ActivateChatGpt,false,44));
        content.Children.Add(Option(Art.L("Скачать ChatGPT / Codex для Windows"),"\uE896",372,()=>Run("https://chatgpt.com/download/"),false,40));
        note(Art.L("Имя твоего персонального помощника"),13);
        var name=new TextBox{Text=pref.DotName,MaxLength=28,Height=34,Margin=new Thickness(5,0,5,8),Padding=new Thickness(9,5,9,4),Foreground=Art.TextB("FFFFFF"),Background=Art.B("2B7296BD"),BorderBrush=Art.B("69DAF4FF"),CaretBrush=Art.TextB("FFFFFF"),FontFamily=Art.Ui,FontSize=14};
        content.Children.Add(name);
        note(Art.L("Ссылка на чат Dot в ChatGPT (необязательно)"),12);
        var url=new TextBox{Text=pref.DotUrl,MaxLength=600,Height=34,Margin=new Thickness(5,0,5,6),Padding=new Thickness(9,5,9,4),Foreground=Art.TextB("FFFFFF"),Background=Art.B("2B7296BD"),BorderBrush=Art.B("69DAF4FF"),CaretBrush=Art.TextB("FFFFFF"),FontFamily=Art.Ui,FontSize=12};
        content.Children.Add(url);
        var msg=Art.Txt("",12,"FFBEC5",true);msg.TextWrapping=TextWrapping.Wrap;content.Children.Add(msg);
        content.Children.Add(Option(Art.L("Сохранить имя и ссылку"),"\uE74E",372,()=>{
            string link=url.Text.Trim();
            if(link.Length>0&&!DotUrlAllowed(link)){msg.Text=Art.L("Укажи штатную HTTPS-ссылку chatgpt.com/dots.");return;}
            pref.DotName=CleanDotName(name.Text);pref.DotUrl=link;pref.Save();Build();Open("dot",true);
        },false,42));
        note(Art.L("Хранится только указанное имя и ссылка. Общение происходит в официальном ChatGPT, с его авторизацией."),12);
    }
}




