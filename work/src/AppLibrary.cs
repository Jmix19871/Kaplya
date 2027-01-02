using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Input;
using static Art;

partial class Dock {
    static string LibraryName=>Art.English?"App library":"Библиотека приложений";
    static UIElement LibraryIcon(int size){
        var grid=new UniformGrid{Rows=2,Columns=2,Width=size,Height=size,HorizontalAlignment=HorizontalAlignment.Center};
        for(int i=0;i<4;i++){
            var cell=Round(i==3?9:2.2,i==3?TextB("9CEFFE"):Brushes.Transparent,TextB(i==3?"9CEFFE":"FFFFFF"),1.25);
            cell.Margin=new Thickness(1.1);grid.Children.Add(cell);
        }
        return grid;
    }
    static void CollectSteam(string dir,List<Entry> found){
        foreach(string file in Directory.GetFiles(dir,"*.url")){
            try{
                if(new FileInfo(file).Length>16384||found.Count>=3000)continue;
                var lines=File.ReadAllLines(file);
                string icon=lines.FirstOrDefault(x=>x.StartsWith("IconFile=",StringComparison.OrdinalIgnoreCase))?.Substring(9);
                if(icon==null||!System.Text.RegularExpressions.Regex.IsMatch(icon,@"\A[A-Za-z]:\\[^:]*\\steam\\games\\[a-f0-9]{40}\.ico\z",System.Text.RegularExpressions.RegexOptions.IgnoreCase)
                    ||icon.Contains("..")||new DriveInfo(icon.Substring(0,1)).DriveType!=DriveType.Fixed||!File.Exists(icon))icon=file;
                foreach(string line in lines){
                    if(!System.Text.RegularExpressions.Regex.IsMatch(line,@"\AURL=steam://rungameid/[0-9]{1,20}/?\z",System.Text.RegularExpressions.RegexOptions.IgnoreCase))continue;
                    found.Add(new Entry(file){IconFile=icon,Path=line.Substring(4),Key="steam-game"});break;
                }
            }catch(IOException){}catch(UnauthorizedAccessException){}
        }
    }
    static void AddStoreApps(List<Entry> found){
        object shell=null,folder=null,items=null;
        try{
            shell=Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application"));
            folder=shell.GetType().InvokeMember("NameSpace",BindingFlags.InvokeMethod,null,shell,new object[]{"shell:AppsFolder"});
            items=folder.GetType().InvokeMember("Items",BindingFlags.InvokeMethod,null,folder,null);
            foreach(object item in (System.Collections.IEnumerable)items){
                try{
                    if(found.Count>=4096)break;
                    string id=Convert.ToString(item.GetType().InvokeMember("Path",BindingFlags.GetProperty,null,item,null));
                    if(!BarShortcuts.PackageId(id))continue;
                    string name=Convert.ToString(item.GetType().InvokeMember("Name",BindingFlags.GetProperty,null,item,null));
                    if(!String.IsNullOrWhiteSpace(name))found.Add(new Entry(@"shell:AppsFolder\"+id){Name=name,Key=id});
                }catch{}finally{ReleaseDotShell(item);}
            }
        }catch{}finally{ReleaseDotShell(items);ReleaseDotShell(folder);ReleaseDotShell(shell);}
    }
    static readonly string[] libraryRu={"Игры","Общение","Интернет","Медиа","Работа","Разработка","Утилиты","Система","Другие"};
    static readonly string[] libraryEn={"Games","Social","Internet","Media","Productivity","Development","Utilities","System","Other"};
    static readonly string[] libraryTint={"AA88FF","4AC6F6","4AD8CE","FF8699","FFBF60","818EFF","6DD9AC","91B9E4","C4B4D1"};
    static readonly string[] libraryRules={
        "game bar|game center|purple|vortex|dlss|gta |steam|epic games|rockstar|ubisoft|xbox|battle.net|gog galaxy|playnite|war games|world of |minecraft|solitaire|игры|пасьянс|riot games|fortnite|grand theft|battlefield|counter-strike|geforce now",
        "discord|telegram|whatsapp|skype|teams|zoom|viber|почта|outlook|slack|чат|chatgpt|copilot|messenger|связь с телефоном",
        "браузер|browser|chrome|firefox|edge|opera|vivaldi|brave|torrent|happ|vpn|интернет|onedrive|dropbox|cloudflare|новости|яндекс диск",
        "музык|music|видео|video|фото|photo|player|плеер|paint|камера|camera|spotify|vlc|obs studio|capcut|blender|audacity|soundpad|bandicam|adobe|клип|clipchamp|запись звука|диктофон|кино|davinci|bandifix|audio console|звукозапись|comfy",
        "office|excel|word|onenote|powerpoint|notion|блокнот|notepad|календарь|calendar|todo|to do|pdf|заметки|документ|таблиц|презентац|записки|aippt|power automate|claude|lm studio",
        "visual studio|git |github|python|java |codex|rust|docker|unreal|unity|android studio|jetbrains|node.js|powershell|терминал|terminal|msys2|windbg|for vs |debuggable|developer|разработ",
        "калькулятор|calculator|ножницы|snipping|часы|clock|7-zip|winrar|aida64|gpu-z|cpu-z|nvidia|amd |msi afterburner|утилит|архив|архиватор|powertoys|капля|kaplya|wallpaper|драйвер|rivatuner|furmark|msi center|breezip|overlay host|погода",
        "настройки|центр отзывов|поддержка|начало работы|действие щелчком|task manager|command prompt|control panel|administrative tools|livecaptions|magnify|narrator|on-screen keyboard|voiceaccess|remote desktop|character map|windows|параметры|панель управления|диспетчер|проводник|explorer|служебн|командная строка|безопасность|система|системн|принтер|восстановлен|settings|store|магазин|специальные возможности"
    };
    static readonly string[][] categoryTerms=libraryRules.Select(rule=>rule.Split((char)124)).ToArray();
    static int LibraryGroup(Entry e){
        if(e.Key=="steam-game")return 0;
        string n=e.Name.ToLowerInvariant();
        for(int i=0;i<libraryRules.Length;i++)if(categoryTerms[i].Any(x=>n.Contains(x)))return i;
        string parent=e.Path.Substring(0,Math.Max(0,e.Path.LastIndexOf((char)92))).ToLowerInvariant();
        if(parent.EndsWith(@"\games")||parent.EndsWith(@"\игры"))return 0;
        if(n=="run"||parent.Contains(@"\administrative tools")||parent.Contains(@"\windows "))return 7;
        return 8;
    }
    void LibraryPanel(ScrollViewer outer){
        var owner=panel;
        var names=Art.English?libraryEn:libraryRu;
        var box=content.Add(Round(20,Art.InputFill(),B("48E3FFFF")));box.Height=42;
        var line=new DockPanel{Margin=new Thickness(14,0,12,0)};box.Child=line;
        line.Add(Glyph("\uE721",16,"B5EDFF")).Margin=new Thickness(0,0,10,0);
        var field=line.Add(new Grid());
        var hint=field.Add(Txt(Art.English?"Search all apps":"Поиск по всем приложениям",14,"AEC6DB"));
        var input=field.Add(new TextBox{Background=Brushes.Transparent,Foreground=TextB("FFFFFF"),CaretBrush=TextB("BAFFFF"),BorderThickness=new Thickness(0),FontSize=15,VerticalContentAlignment=VerticalAlignment.Center});
        var nav=content.Add(Row());nav.Margin=new Thickness(0,10,0,7);
        var list=content.Add(new StackPanel());
        int selected=-1;
        Entry first=null;
        Action draw=null;
        void SelectGroup(int id){selected=id;input.Clear();draw();}
        draw=()=>{
            if(panel!=owner)return;
            
            if(outer!=null)outer.ScrollToTop();
            list.Children.Clear();nav.Children.Clear();first=null;
            string q=input.Text.Trim();
            hint.Visibility=input.Text.Length==0?Visibility.Visible:Visibility.Collapsed;
            var entries=catalog.Concat(pref.Pins).Where(e=>!String.IsNullOrWhiteSpace(e.Name))
                .GroupBy(e=>e.Name,StringComparer.CurrentCultureIgnoreCase).Select(g=>g.First())
                .OrderBy(e=>e.Name,StringComparer.CurrentCultureIgnoreCase).ToList();
            var groups=entries.ToLookup(LibraryGroup);
            bool overview=q.Length==0&&selected==-1;
            nav.Add(Option(Art.English?"Categories":"Категории","\uE80A",177,()=>SelectGroup(-1),overview));
            nav.Add(Option((Art.English?"All":"Все")+"  ·  "+entries.Count,"\uE8FD",195,()=>SelectGroup(-2),selected==-2&&q.Length==0));
            if(overview){
                var cards=list.Add(new UniformGrid{Columns=2});
                for(int i=0;i<names.Length;i++){
                    int k=i;var apps=groups[k].OrderBy(e=>e.Key=="steam-game"?1:0).ToList();if(apps.Count==0)continue;
                    var card=Round(17,Grad(45,"39"+libraryTint[k],"12"+libraryTint[k]),B("47"+libraryTint[k]));
                    card.Margin=new Thickness(4);card.Padding=new Thickness(11,7,11,7);
                    var inner=new StackPanel();card.Child=inner;
                    var title=inner.Add(new DockPanel());
                    var count=title.Add(Txt(apps.Count.ToString(),12,"CCE1EF"));DockPanel.SetDock(count,System.Windows.Controls.Dock.Right);
                    title.Add(Txt(names[k],14,"FFFFFF",true));
                    var icons=inner.Add(Row());icons.Margin=new Thickness(0,9,0,0);
                    foreach(var app in apps.Take(4)){
                        icons.Add(new Border{Width=37,Height=28,Child=SearchAppIcon(app,24)});
                    }
                    cards.Add(Btn(card,names[k],186,88,()=>SelectGroup(k),pref.Motion));
                }
                if(!indexed)list.Add(Txt(Art.English?"Loading…":"Загрузка…",13));
                return;
            }
            var matches=q.Length!=0?entries.Where(e=>e.Name.IndexOf(q,StringComparison.CurrentCultureIgnoreCase)>=0).ToList():
                selected>=0?groups[selected].ToList():entries;
            first=matches.FirstOrDefault();
            var heading=list.Add(Txt((q.Length!=0?(Art.English?"Results":"Результаты"):selected<0?Art.L("Все приложения"):names[selected])+"  ·  "+matches.Count,14,"D8F3FF",true));
            heading.Margin=new Thickness(10,6,0,6);
            if(first==null)list.Add(Txt(Art.L("Ничего не найдено"),13));
            int offset=0;
            void More(){
                foreach(var app in matches.Skip(offset).Take(30)){
                    var row=new DockPanel{Margin=new Thickness(10,0,10,0)};
                    row.Add(new Border{Child=SearchAppIcon(app,25),Margin=new Thickness(0,0,12,0)});
                    row.Add(Txt(app.Name,13));
                    var b=list.Add(Btn(row,app.Name,W,42,()=>Run(app.Path),pref.Motion));
                    if(app.Key!="steam-game")PinContextMenu(b,()=>app);
                }
                offset+=30;
                if(offset<matches.Count){
                    Button more=null;
                    more=list.Add(Option(Art.English?"Show more":"Показать ещё","\uE70D",W,()=>{list.Children.Remove(more);More();}));
                }
            }
            More();
        };
        searchUpdate=draw;
        input.TextChanged+=(s,e)=>draw();
        input.KeyDown+=(s,e)=>{if(e.Key==Key.Enter&&first!=null){e.Handled=true;Run(first.Path);}};
        owner.ContentRendered+=(s,e)=>{if(input.IsVisible)Keyboard.Focus(input);};
        draw();
    }
}
