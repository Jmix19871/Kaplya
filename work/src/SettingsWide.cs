using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using Forms=System.Windows.Forms;

partial class Dock
{
    // Use three compact columns on normal desktop monitors, wrapping safely
    // when the dock is placed on a smaller or high-DPI monitor.
    int SettingsColumns(){
        return area.Width>=1220?3:area.Width>=830?2:1;
    }
    StackPanel IslandLayoutSelector(){
        var row=Art.Row();
        void SelectLayout(bool unified){
            if(islandDragActive||pref.UnifiedIslands==unified)return;
            pref.UnifiedIslands=unified;
            ApplyIslandLayout();
            pref.Save();
            RenderChoices();
        }
        void RenderChoices(){
            row.Children.Clear();
            row.Children.Add(Option(Art.L("Раздельные"),"",186,()=>SelectLayout(false),!pref.UnifiedIslands));
            row.Children.Add(Option(Art.L("Один общий"),"",186,()=>SelectLayout(true),pref.UnifiedIslands));
        }
        RenderChoices();
        return row;
    }
    void SettingsWide(int columns)
    {
        void Change(Action edit){edit();SetGlass();SaveRebuild();Open("settings",true);}
        void PanelShade(int k){
            pref.Shade=k;SetGlassTone(k);
            if(panel!=null)panel.SetGlassTone(k);
            pref.Save();Open("settings",true);
        }
        void SystemDensity(int k){
            pref.GlassLevel=k;pref.Shade=k;SetGlassTone(k);
            if(panel!=null)panel.SetGlassTone(k);
            SetGlass();pref.Save();Open("settings",true);
        }
        var grid=new UniformGrid{Columns=columns,Rows=(3+columns-1)/columns,VerticalAlignment=VerticalAlignment.Top};
        content.Children.Add(grid);
        StackPanel Card(string title,string symbol){
            var frame=new Border{
                Margin=new Thickness(4),CornerRadius=new CornerRadius(19),
                Background=Art.B(Art.LightTheme?"35FFFFFF":"17FFFFFF"),BorderBrush=Art.B(Art.LightTheme?"658EB6CC":"35D7F6FF"),BorderThickness=new Thickness(1)
            };
            var stack=new StackPanel{Width=372,Margin=new Thickness(1,7,1,8),VerticalAlignment=VerticalAlignment.Top};
            frame.Child=stack;grid.Children.Add(frame);
            var head=Art.Row();head.Margin=new Thickness(11,2,10,7);
            var icon=Art.Glyph(symbol,18,"ACF6FF");icon.Margin=new Thickness(0,0,9,0);head.Children.Add(icon);
            head.Children.Add(Art.Txt(title,16,"F6FCFF",true));stack.Children.Add(head);
            return stack;
        }
        void Caption(StackPanel stack,string label){
            var t=Art.Txt(label,13,"C6DFEE",true);t.Margin=new Thickness(9,7,4,3);stack.Children.Add(t);
        }
        StackPanel Line(StackPanel stack){
            var r=Art.Row();r.Margin=new Thickness(0,1,0,1);stack.Children.Add(r);return r;
        }
        void Toggle(Panel row,string name,bool on,Action edit,double width=372){
            row.Children.Add(Option(name,on?"\uE73E":"\uE739",width,()=>Change(edit),on));
        }

        // 1. The dock itself: visual design, position and island behavior.
        var a=Card(Art.L("Панель Капли"),"\uE713");
        Caption(a,Art.L("Тема Капли"));
        var theme=Line(a);
        theme.Children.Add(Option(Art.L("Тёмная"),"\uE708",186,()=>Change(()=>pref.LightTheme=false),!pref.LightTheme));
        theme.Children.Add(Option(Art.L("Светлая"),"\uE706",186,()=>Change(()=>pref.LightTheme=true),pref.LightTheme));
        a.Children.Add(Option(Art.L("Фон рабочего стола"),"\uE91B",372,()=>Open("wallpaper"),false,44));
        Caption(a,Art.L("Язык"));
        var languages=Line(a);
        languages.Children.Add(Option("Русский","",186,()=>{pref.Language="ru";Art.SetLanguage(pref.Language);SaveRebuild();Open("settings",true);},pref.Language=="ru"));
        languages.Children.Add(Option("English","",186,()=>{pref.Language="en";Art.SetLanguage(pref.Language);SaveRebuild();Open("settings",true);},pref.Language=="en"));
        Caption(a,Art.L("Вид островков"));
        a.Children.Add(IslandLayoutSelector());
        Caption(a,Art.L("Стекло панели"));
        var tones=Line(a);
        for(int i=0;i<3;i++){int k=i;tones.Children.Add(Option(new[]{Art.L("Чистое"),Art.L("Дымчатое"),Art.L("Плотное")}[i],"",124,()=>PanelShade(k),pref.Shade==k));}
        Caption(a,Art.L("Расположение"));
        var sides=Line(a);
        sides.Children.Add(Option(Art.L("Сверху"),"\uE74A",127,()=>Change(()=>pref.Top=true),pref.Top));
        sides.Children.Add(Option(Art.L("Снизу"),"\uE74B",118,()=>Change(()=>pref.Top=false),!pref.Top));
        int screens=Forms.Screen.AllScreens.Length;
        var sb=Option(Art.L("Экран ")+(pref.Screen+1),"\uE7F4",127,()=>Change(()=>pref.Screen=(pref.Screen+1)%screens));
        if(screens==1){sb.IsEnabled=false;sb.Opacity=.55;}
        sides.Children.Add(sb);
        Caption(a,Art.L("Размер"));
        var sizes=Line(a);
        sizes.Children.Add(Option(Art.L("При наведении"),"",146,()=>Change(()=>pref.AutoSize=true),pref.AutoSize));
        sizes.Children.Add(Option(Art.L("Обычный"),"",107,()=>Change(()=>{pref.AutoSize=false;pref.Compact=false;}),!pref.AutoSize&&!pref.Compact));
        sizes.Children.Add(Option(Art.L("Маленький"),"",119,()=>Change(()=>{pref.AutoSize=false;pref.Compact=true;}),!pref.AutoSize&&pref.Compact));
        Toggle(a,Art.L("Блики и анимация"),pref.Motion,()=>pref.Motion=!pref.Motion);
        Caption(a,Art.L("Частота жидкой анимации"));
        var rates=Line(a);
        foreach(int hz in new[]{60,120,180}){
            int rate=hz;rates.Children.Add(Option(rate+" FPS","",124,()=>Change(()=>pref.FrameRate=rate),pref.FrameRate==rate));
        }
        Caption(a,Art.L("Островки"));
        Toggle(a,Art.L("Музыкальный островок"),pref.MusicVisualizer,()=>pref.MusicVisualizer=!pref.MusicVisualizer);
        Toggle(a,Art.L("Автоскрытие над окнами"),pref.EdgeAutoHide,()=>pref.EdgeAutoHide=!pref.EdgeAutoHide);
        Toggle(a,Art.L("Островок ChatGPT"),pref.DotIsland,()=>pref.DotIsland=!pref.DotIsland);
        Toggle(a,Art.L("Датчики производительности"),pref.HardwareIsland,()=>pref.HardwareIsland=!pref.HardwareIsland);
        Toggle(a,Art.L("Уведомления и метки ярлыков"),pref.NotificationIsland,()=>pref.NotificationIsland=!pref.NotificationIsland);
        Toggle(a,Art.L("Безопасность Windows"),pref.SecurityIsland,()=>pref.SecurityIsland=!pref.SecurityIsland);
        Toggle(a,Art.English?"Wi-Fi and Bluetooth":"Wi-Fi и Bluetooth",pref.ConnectivityIsland,()=>pref.ConnectivityIsland=!pref.ConnectivityIsland);

        a.Children.Add(Option(Art.English?"Privacy and local processing":"Конфиденциальность","\uE72E",372,()=>MessageBox.Show(Art.English?
            "The dock uses local window titles and icons. The music island analyzes speaker output. Badges use notification counts with Windows permission. Refraction samples pixels near the pointer in memory. Turn off these features here. Enter Wi-Fi passwords only in Windows.":
            "Панель использует названия и значки открытых окон. Музыкальный островок анализирует звук на выходе. Метки используют счётчики уведомлений с разрешения Windows. Преломление обрабатывает в памяти область экрана под курсором. Эти функции можно отключить здесь. Вводите пароли Wi-Fi только в Windows.","Kaplya"),false,44));

        // 2. Existing Windows glass settings; no system behavior is rewritten.
        var b=Card(Art.L("Жидкое стекло Windows"),"\uE81E");
        Caption(b,Art.L("Прозрачность Windows и панели"));
        var levels=Line(b);
        for(int i=0;i<3;i++){int k=i;levels.Children.Add(Option(new[]{Art.L("Прозрачное"),Art.L("Среднее"),Art.L("Плотное")}[i],"",124,()=>SystemDensity(k),pref.GlassLevel==k));}
        Caption(b,Art.L("Области стекла"));
        var sys=Line(b);
        Toggle(sys,Art.L("Панель задач"),pref.BarGlass,()=>pref.BarGlass=!pref.BarGlass,186);
        Toggle(sys,Art.L("Пуск и поиск"),pref.StartGlass,()=>pref.StartGlass=!pref.StartGlass,186);
        var windows=Line(b);
        Toggle(windows,Art.L("Проводник"),pref.WindowsGlass,()=>pref.WindowsGlass=!pref.WindowsGlass,186);
        Toggle(windows,Art.L("Окна Windows"),pref.AppsGlass,()=>pref.AppsGlass=!pref.AppsGlass,186);
        Toggle(b,Art.L("Кисть и капли"),pref.Motion&&pref.WaterOn,()=>{pref.WaterOn=!(pref.Motion&&pref.WaterOn);if(pref.WaterOn)pref.Motion=true;});
        bool desktopActive=pref.DesktopWaves&&pref.Motion&&pref.WaterOn;
        Toggle(b,Art.L("Капли на рабочем столе"),desktopActive,()=>{
            pref.DesktopWaves=!desktopActive;
            if(pref.DesktopWaves){pref.Motion=true;pref.WaterOn=true;}
        });
        Caption(b,Art.L("Яркость капли в Windows"));
        var glints=Line(b);
        for(int i=0;i<3;i++){int k=i;glints.Children.Add(Option(new[]{Art.L("Мягкая"),Art.L("Заметная"),Art.L("Яркая")}[i],"",124,()=>Change(()=>pref.Brilliance=k),pref.Brilliance==k));}
        bool opticsActive=pref.Optics&&pref.Motion&&pref.WaterOn;
        Toggle(b,Art.L("Преломление в окнах Windows"),opticsActive,()=>{
            pref.Optics=!opticsActive;
            if(pref.Optics){pref.Motion=true;pref.WaterOn=true;}
        });

        // 3. Frequently used actions, grouped away from visual options.
        var c=Card(Art.L("Управление"),"\uE8AA");
        Caption(c,Art.L("Панель и приложения"));
        Toggle(c,Art.L("Автозагрузка при входе в Windows"),pref.LaunchAtLogin,()=>pref.LaunchAtLogin=!pref.LaunchAtLogin);
        Toggle(c,Art.L("Папки Капли на рабочем столе"),pref.GlassFolders,()=>pref.GlassFolders=!pref.GlassFolders);
        Toggle(c,Art.L("Скрывать подсказки Windows"),pref.HideExplorerTips,()=>pref.HideExplorerTips=!pref.HideExplorerTips);
        c.Children.Add(Option(pref.ReplaceBar?Art.L("Вернуть панель задач Windows"):Art.L("Скрыть панель задач Windows"),"\uE7F4",372,()=>Change(()=>SetReplacement(!pref.ReplaceBar)),pref.ReplaceBar,44));
        c.Children.Add(Option(Art.L("Закреплённые приложения"),"\uE718",372,()=>Open("home"),false,44));
        c.Children.Add(Option(Art.L("Параметры Windows"),"\uE713",372,()=>Run("ms-settings:"),false,44));
        var rule=new Border{Background=Art.B("30FFFFFF"),Height=1,Margin=new Thickness(12,10,12,10)};c.Children.Add(rule);
        Caption(c,Art.L("Как пользоваться"));
        var hint=Art.Txt(Art.L("ПКМ по ярлыку — закрепить или убрать. Перетаскивание ярлыка меняет его позицию. Чтобы переместить целый островок, удерживай ЛКМ 0,5 с и перетащи; для группы ярлыков удерживай кнопку «…». Порядок сохраняется; сброс — кнопка ниже. Один клик по спектру — громкость; два — играющее приложение. Двойной клик по колокольчику — уведомления Windows."),13,"D1E6F3");
        hint.Width=340;hint.TextWrapping=TextWrapping.Wrap;hint.TextTrimming=TextTrimming.None;hint.Margin=new Thickness(10,4,10,10);
        c.Children.Add(hint);
        var hardwareHint=Art.Txt(Art.English?"Double-click the CPU / RAM / GPU island to open Windows Task Manager.":"Дважды нажми на островок CPU / RAM / GPU, чтобы открыть Диспетчер задач Windows.",13,"D1E6F3");
        hardwareHint.Width=340;hardwareHint.TextWrapping=TextWrapping.Wrap;hardwareHint.TextTrimming=TextTrimming.None;hardwareHint.Margin=new Thickness(10,0,10,10);
        c.Children.Add(hardwareHint);
        c.Children.Add(Option(Art.L("Сбросить порядок островков"),"",372,()=>Change(()=>pref.IslandOrder.Clear()),false,40));
        AddUpdateCard(c);
        c.Children.Add(Option(Art.L("Выйти из Капли"),"\uE7E8",372,()=>{Dismiss();Close();},false,44));
    }

    ScaleTransform PrepareWideReveal(GlassWindow p)
    {
        if(!pref.Motion||!SystemParameters.ClientAreaAnimation)return null;
        var scale=new ScaleTransform(.14,.93);
        // The panel grows sideways from the gear's end, while its liquid
        // renderer creates a short ripple in the expanding glass.
        p.Surface.RenderTransformOrigin=new Point(0,pref.Top?0:1);
        p.Surface.RenderTransform=scale;
        p.ContentRendered+=(s,e)=>{
            if(p.water.IsEnabled&&p.Width>0&&p.Height>0)
                p.water.Splash(new Point(Math.Min(74,p.Width*.15),p.Height*.5));
        };
        return scale;
    }
    void PlayWideReveal(ScaleTransform scale)
    {
        if(scale==null)return;
        Art.Anim(scale,ScaleTransform.ScaleXProperty,1,320,pref.Motion);
        Art.Anim(scale,ScaleTransform.ScaleYProperty,1,240,pref.Motion);
    }
}







static class KaplyaWallpapers {
    internal static readonly string[] Names={"Сосредоточенность","Спокойствие","Энергия","Вдохновение","Гармония","Полночь"};
    internal static readonly string[] Moods={"Focus","Calm","Energy","Dream","Balance","Midnight"};
    static readonly ImageSource[] previews=new ImageSource[6];
    static System.IO.Stream Original(int i){
        string key="Kaplya.Wall.0"+(i+1)+"_"+Moods[i]+"_4K.jpg";
        return typeof(KaplyaWallpapers).Assembly.GetManifestResourceStream(key)??throw new System.IO.FileNotFoundException(key);
    }
    internal static ImageSource Preview(int i){
        if(previews[i]!=null)return previews[i];
        using(var source=Original(i)){
            var im=new System.Windows.Media.Imaging.BitmapImage();
            im.BeginInit();im.CacheOption=System.Windows.Media.Imaging.BitmapCacheOption.OnLoad;
            im.DecodePixelWidth=480;im.StreamSource=source;im.EndInit();im.Freeze();
            return previews[i]=im;
        }
    }
    static string DirectoryPath(){
#if CHECK
        string dir=System.IO.Path.GetFullPath("ui-profile/Wallpapers");
#else
        string dir=System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"KaplyaDock","Wallpapers");
#endif
        System.IO.Directory.CreateDirectory(dir);return dir;
    }
    [System.Runtime.InteropServices.DllImport("user32.dll",EntryPoint="SystemParametersInfoW",CharSet=System.Runtime.InteropServices.CharSet.Unicode,SetLastError=true)]
    static extern bool SetWallpaper(uint action,uint param,string file,uint flags);
    [System.Runtime.InteropServices.DllImport("user32.dll",EntryPoint="SystemParametersInfoW",CharSet=System.Runtime.InteropServices.CharSet.Unicode,SetLastError=true)]
    static extern bool GetWallpaper(uint action,uint param,System.Text.StringBuilder path,uint flags);
    static string CurrentPicture(){
        var path=new System.Text.StringBuilder(32768);
        return GetWallpaper(0x73,(uint)path.Capacity,path,0)?path.ToString():null;
    }
    static void SaveJpeg(System.Windows.Media.Imaging.BitmapSource bitmap,string path){
        var enc=new System.Windows.Media.Imaging.JpegBitmapEncoder{QualityLevel=95};
        enc.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bitmap));
        using(var stream=System.IO.File.Create(path))enc.Save(stream);
    }
    static System.Windows.Media.Imaging.BitmapImage LoadImage(string file){
        var im=new System.Windows.Media.Imaging.BitmapImage();
        im.BeginInit();im.CacheOption=System.Windows.Media.Imaging.BitmapCacheOption.OnLoad;
        im.DecodePixelWidth=3840;im.UriSource=new Uri(file,UriKind.Absolute);im.EndInit();im.Freeze();return im;
    }
    static string PreviousPath{get{return System.IO.Path.Combine(DirectoryPath(),"previous.jpg");}}
    static void SavePrevious(){
        try{
            string current=CurrentPicture();
            if(String.IsNullOrWhiteSpace(current)||!System.IO.File.Exists(current)||String.Equals(current,PreviousPath,StringComparison.OrdinalIgnoreCase))return;
            if(new System.IO.FileInfo(current).Length>80L*1024*1024)return;
            var image=LoadImage(current);string tmp=System.IO.Path.Combine(DirectoryPath(),"previous-temp.jpg");
            SaveJpeg(image,tmp);
            if(System.IO.File.Exists(PreviousPath))System.IO.File.Replace(tmp,PreviousPath,null);
            else System.IO.File.Move(tmp,PreviousPath);
        }catch{}
    }
    static void Apply(string path,bool backup){
        if(backup)SavePrevious();
        if(!SetWallpaper(20,0,path,3))throw new System.ComponentModel.Win32Exception(System.Runtime.InteropServices.Marshal.GetLastWin32Error());
    }
    internal static void Select(int index,int width,int height){
        double aspect=(double)Math.Max(1,width)/Math.Max(1,height);
        var path=System.IO.Path.Combine(DirectoryPath(),"mood-"+Moods[index]+"-"+width+"x"+height+".jpg");
        using(var source=Original(index)){
            var frame=System.Windows.Media.Imaging.BitmapFrame.Create(source,System.Windows.Media.Imaging.BitmapCreateOptions.None,System.Windows.Media.Imaging.BitmapCacheOption.OnLoad);
            int w=frame.PixelWidth,h=frame.PixelHeight;
            int cw=Math.Max(1,Math.Min(w,(int)Math.Round(h*aspect))),ch=Math.Max(1,Math.Min(h,(int)Math.Round(w/aspect)));
            string tmp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
            try{
                if(cw==w&&ch==h){
                    source.Position=0;
                    using(var dest=System.IO.File.Open(tmp,System.IO.FileMode.CreateNew))source.CopyTo(dest);
                }else SaveJpeg(new System.Windows.Media.Imaging.CroppedBitmap(frame,new Int32Rect((w-cw)/2,(h-ch)/2,cw,ch)),tmp);
                if(System.IO.File.Exists(path))System.IO.File.Replace(tmp,path,null);
                else System.IO.File.Move(tmp,path);
            }finally{if(System.IO.File.Exists(tmp))System.IO.File.Delete(tmp);}
        }
        Apply(path,true);
    }
#if CHECK
    internal static void CheckWallpaper(string image){
        string original=CurrentPicture();
        if(string.IsNullOrWhiteSpace(original)||!System.IO.File.Exists(original))
            throw new InvalidOperationException("Original background unavailable");
        try{
            Select(1,1600,900);
            string preset=CurrentPicture();
            if(!System.IO.File.Exists(preset)||preset==original)throw new Exception("Preset");
            ChooseFile(image);
            string custom=CurrentPicture();
            if(custom==preset||!System.IO.File.Exists(custom))throw new Exception("Custom wallpaper");
            Undo();
            if(!String.Equals(CurrentPicture(),PreviousPath,StringComparison.OrdinalIgnoreCase))throw new Exception("Undo wallpaper");
            Console.WriteLine("Wallpaper select, choose, undo OK");
        }finally{
            Apply(original,false);
            Console.WriteLine("Original path restored="+String.Equals(CurrentPicture(),original,StringComparison.OrdinalIgnoreCase));
        }
    }
#endif
    internal static void ChooseFile(string file){
        if(new System.IO.FileInfo(file).Length>80L*1024*1024)throw new InvalidOperationException(Art.L("Изображение превышает 80 МБ."));
        var im=LoadImage(file);
        var path=System.IO.Path.Combine(DirectoryPath(),"custom-"+Guid.NewGuid().ToString("N")+".jpg");
        SaveJpeg(im,path);Apply(path,true);
    }
    internal static bool UndoAvailable{get{return System.IO.File.Exists(PreviousPath);}}
    internal static void Undo(){
        if(!UndoAvailable)throw new InvalidOperationException(Art.L("Предыдущий фон пока не сохранён."));
        Apply(PreviousPath,false);
    }
}
partial class Dock {
    void WallpaperSettings(){
        var heading=Art.Txt(Art.L("Выбери настроение рабочего стола"),13,"D1E6F3");heading.Margin=new Thickness(6,2,6,8);
        content.Children.Add(heading);
        var status=Art.Txt(Art.L("Фон меняется только после выбора."),11,"C6DFEE");status.Margin=new Thickness(6,5,6,5);status.TextWrapping=TextWrapping.Wrap;status.TextTrimming=TextTrimming.None;
        Action<Action,string> apply=(action,label)=>{
            try{action();status.Text=label;}catch(Exception e){status.Text=Art.L("Не удалось изменить фон: ")+e.Message;}
        };
        var grid=new UniformGrid{Columns=2,VerticalAlignment=VerticalAlignment.Top};
        content.Children.Add(grid);
        for(int i=0;i<KaplyaWallpapers.Names.Length;i++){
            int k=i;
            var box=new StackPanel{Width=174,Margin=new Thickness(3)};
            var border=new Border{Width=164,Height=92,CornerRadius=new CornerRadius(12),ClipToBounds=true,
                Background=new ImageBrush(KaplyaWallpapers.Preview(k)){Stretch=Stretch.UniformToFill},BorderBrush=Art.B("70D8F8FF"),BorderThickness=new Thickness(1)};
            box.Children.Add(border);
            var name=Art.Txt(Art.L(KaplyaWallpapers.Names[k]),13,"FFFFFF",true);name.Margin=new Thickness(7,3,3,0);box.Children.Add(name);
            var mood=Art.Txt((Art.English?"Mood collection":"Коллекция настроений")+"  ·  4K",10,"C6DFEE");mood.Margin=new Thickness(7,0,3,2);box.Children.Add(mood);
            var button=Art.Btn(box,Art.L(KaplyaWallpapers.Names[k]),184,134,()=>apply(()=>{
                var bounds=Forms.Screen.PrimaryScreen.Bounds;KaplyaWallpapers.Select(k,bounds.Width,bounds.Height);
            },Art.L("Установлен фон «")+Art.L(KaplyaWallpapers.Names[k])+"»."),pref.Motion);
            grid.Children.Add(button);
        }
        content.Children.Add(Option(Art.L("Выбрать своё изображение"),"\uE91B",372,()=>{
            dialog=true;
            try{
                var picker=new Microsoft.Win32.OpenFileDialog{Title=Art.L("Фон рабочего стола"),Filter=Art.L("Изображения|*.jpg;*.jpeg;*.png;*.bmp"),Multiselect=false,CheckFileExists=true};
                if(picker.ShowDialog(panel)==true)apply(()=>KaplyaWallpapers.ChooseFile(picker.FileName),Art.L("Установлен собственный фон."));
            }finally{dialog=false;}
        },false,44));
        content.Children.Add(Option(Art.L("Вернуть предыдущий фон"),"\uE777",372,()=>apply(KaplyaWallpapers.Undo,Art.L("Предыдущий фон восстановлен.")),false,40));
        content.Children.Add(status);
        content.Children.Add(Option(Art.L("Настройки фона Windows"),"\uE713",372,()=>Run("ms-settings:personalization-background"),false,38));
        content.Children.Add(Option(Art.L("Назад к настройкам"),"\uE72B",372,()=>Open("settings",true),false,40));
    }
}



