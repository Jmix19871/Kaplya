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
    internal static readonly string[] Names={"Аврора","Рассвет","Хвойный","Обсидиан","Аметист","Океан"};
    internal static readonly string[] Moods={"Спокойствие","Тепло","Сосредоточенность","Ночь","Мечты","Свежесть"};
    static LinearGradientBrush Shade(params string[] colors){
        var b=new LinearGradientBrush{StartPoint=new Point(0,0),EndPoint=new Point(1,1)};
        for(int i=0;i<colors.Length;i++)b.GradientStops.Add(new GradientStop(Art.C(colors[i]),(double)i/(colors.Length-1)));
        return b;
    }
    static RadialGradientBrush Glow(string color){
        return new RadialGradientBrush(Art.C(color),Art.C("00"+color.Substring(color.Length-6)));
    }
    internal static DrawingImage Preview(int index){
        var drawing=new DrawingGroup{ClipGeometry=new RectangleGeometry(new Rect(0,0,1600,900))};
        using(var dc=drawing.Open()){
            switch(index){
case 0:
  dc.DrawRectangle(Shade("07142D","12285C","331C61"),null,new Rect(0,0,1600,900));
  dc.DrawEllipse(Glow("A73683F9"),null,new Point(1090,110),680,500);
  dc.DrawEllipse(Glow("684C49F1"),null,new Point(1460,570),560,400);
  dc.DrawEllipse(Glow("3B12ABBE"),null,new Point(230,670),380,350);

  dc.DrawGeometry(Shade("066EAAC4","A23CDAF1","90657AFB","3098B7FF"),null,Geometry.Parse("M-80 650 C260 460 300 130 730 190 C1050 240 1240 520 1680 100 L1680 300 C1250 620 1090 340 740 315 C380 285 290 650 -80 770 Z"));
  dc.DrawGeometry(Shade("256460DC","965A7BFB","5D52DEEB","102DEFFA"),null,Geometry.Parse("M-70 720 C400 600 370 320 805 375 C1130 415 1290 555 1680 290 L1680 420 C1190 740 1060 535 805 485 C410 410 390 750 -70 835 Z"));
  dc.DrawGeometry(Shade("1607142D","B008173D","CE11173C"),null,Geometry.Parse("M-80 780 C300 750 510 500 880 535 C1165 565 1430 680 1680 505 L1680 930 L-80 930 Z"));
  dc.DrawGeometry(null,new Pen(Art.B("A0A2F2FF"),2),Geometry.Parse("M-70 650 C260 460 300 130 730 190 C1050 240 1240 520 1680 100"));
  dc.DrawGeometry(null,new Pen(Art.B("555EEBFF"),2),Geometry.Parse("M-70 720 C400 600 370 320 805 375 C1130 415 1290 555 1680 290"));
  break;
case 1:
  dc.DrawRectangle(Shade("472B50","E7A5A0","F8D5A5"),null,new Rect(0,0,1600,900));
  dc.DrawEllipse(Glow("C6FFF1C6"),null,new Point(1210,190),520,470);
  dc.DrawEllipse(Glow("49DF668E"),null,new Point(100,360),430,290);
  dc.DrawEllipse(Shade("FFF4D0","F7C08B"),null,new Point(1210,225),102,102);
  dc.DrawGeometry(Shade("C777758F","F1BA9D","94617B"),null,Geometry.Parse("M-100 580 Q340 190 780 515 Q1190 790 1700 360 V950 H-100 Z"));
  dc.DrawGeometry(Shade("EBAE90","B47184","795A78"),null,Geometry.Parse("M-100 660 Q440 400 925 635 Q1300 810 1700 590 V950 H-100 Z"));
  dc.DrawGeometry(Shade("C98684","774768","4B3759"),null,Geometry.Parse("M-100 815 Q350 565 740 765 Q1250 930 1700 660 V950 H-100 Z"));
  dc.DrawGeometry(null,new Pen(Art.B("66FFF7D9"),2),Geometry.Parse("M-100 580 Q340 190 780 515 Q1190 790 1700 360"));
  dc.DrawGeometry(null,new Pen(Art.B("51FFE7C7"),2),Geometry.Parse("M-100 660 Q440 400 925 635 Q1300 810 1700 590"));
  break;
case 2:
  dc.DrawRectangle(Shade("071D20","16473D","346E59"),null,new Rect(0,0,1600,900));
  dc.DrawEllipse(Glow("686BE0AA"),null,new Point(1135,130),640,470);
  dc.DrawEllipse(Glow("4B368F7F"),null,new Point(110,735),680,520);
  dc.DrawEllipse(Shade("C5D5DBC3","767CC9A1"),null,new Point(1170,230),83,83);
  dc.DrawGeometry(Shade("375C75","578E75","1D4140"),null,Geometry.Parse("M-70 530 C250 245 590 270 815 510 C1075 760 1360 410 1670 375 V940 H-70 Z"));
  dc.DrawGeometry(Shade("225046","3D7867","113C38"),null,Geometry.Parse("M-70 665 C350 365 615 510 880 665 C1170 810 1425 565 1670 585 V940 H-70 Z"));
  dc.DrawGeometry(Shade("10312F","22534B","071F25"),null,Geometry.Parse("M-70 825 C270 615 650 660 875 790 C1190 955 1510 665 1670 720 V940 H-70 Z"));
  dc.DrawGeometry(null,new Pen(Art.B("657CC9A1"),2),Geometry.Parse("M-70 530 C250 245 590 270 815 510 C1075 760 1360 410 1670 375"));
  dc.DrawGeometry(null,new Pen(Art.B("386FCAAC"),2),Geometry.Parse("M-70 665 C350 365 615 510 880 665 C1170 810 1425 565 1670 585"));
  break;
case 3:
  dc.DrawRectangle(Shade("080A0F","171C26","282C39"),null,new Rect(0,0,1600,900));
  dc.DrawEllipse(Glow("69535D79"),null,new Point(1050,460),640,550);
  dc.DrawEllipse(Glow("45646D9A"),null,new Point(1350,90),350,280);
  dc.DrawEllipse(Shade("AA242A3A","AA07090D"),null,new Point(1080,490),390,390);
  dc.DrawEllipse(Shade("DF141820","EC0C0F16"),null,new Point(1080,490),345,345);
  dc.DrawEllipse(Shade("172EAFEA","00151C28"),null,new Point(1080,490),285,285);
  dc.DrawGeometry(Shade("06191D2C","40566887","3E8D9BB5","072C3244"),null,Geometry.Parse("M-100 820 C610 250 880 110 1710 420 L1710 500 C1100 240 570 490 -100 900Z"));
  dc.DrawGeometry(Shade("171B2433","49606C7F","07171E2D"),null,Geometry.Parse("M-130 915 C520 550 1140 370 1700 635 L1700 740 C1140 520 600 650 -130 980 Z"));
  dc.DrawGeometry(null,new Pen(Art.B("608F9DB1"),2),Geometry.Parse("M-100 820 C610 250 880 110 1710 420"));
  dc.DrawGeometry(null,new Pen(Art.B("406A778D"),1.5),Geometry.Parse("M-130 915 C520 550 1140 370 1700 635"));
  break;
case 4:
  dc.DrawRectangle(Shade("311746","6442A0","B694D3"),null,new Rect(0,0,1600,900));
  dc.DrawEllipse(Glow("B2E8C3FF"),null,new Point(1240,240),570,520);
  dc.DrawEllipse(Glow("743E65F3"),null,new Point(200,690),600,430);
  dc.DrawEllipse(Shade("C9C0A2F5","74AE87D4","304F48AA"),null,new Point(1170,340),245,245);
  dc.DrawEllipse(Shade("86E7DDFF","28F6E9FF","3C704BC8"),null,new Point(1170,340),218,218);
  dc.DrawGeometry(Shade("38E6EBFF","90F2C8FF","82A9A1FF","18483EAD"),null,Geometry.Parse("M-100 710 C420 440 630 65 970 210 C1240 325 1280 650 1700 330 L1700 440 C1290 795 1210 485 960 350 C620 180 450 590 -100 850Z"));
  dc.DrawGeometry(Shade("189385F4","A5CFB3FF","704E64DC"),null,Geometry.Parse("M-100 810 C390 700 560 340 930 460 C1235 565 1410 730 1700 540 L1700 710 C1320 900 1200 730 930 625 C570 490 420 890 -100 940 Z"));
  dc.DrawGeometry(null,new Pen(Art.B("83FFF0FF"),2),Geometry.Parse("M-100 710 C420 440 630 65 970 210 C1240 325 1280 650 1700 330"));
  dc.DrawGeometry(null,new Pen(Art.B("61EFE2FF"),2),Geometry.Parse("M-100 810 C390 700 560 340 930 460 C1235 565 1410 730 1700 540"));
  break;
case 5:
  dc.DrawRectangle(Shade("08354E","167F91","A9DECC"),null,new Rect(0,0,1600,900));
  dc.DrawEllipse(Glow("BBD8FFF3"),null,new Point(1300,110),690,560);
  dc.DrawEllipse(Glow("6556ABEE"),null,new Point(100,740),550,430);

  dc.DrawGeometry(Shade("93D9D3","3D9CA4","267889"),null,Geometry.Parse("M-100 510 C350 260 680 635 1030 390 C1320 190 1510 280 1700 410 L1700 950 H-100 Z"));
  dc.DrawGeometry(Shade("70C9C6","2C8D9D","145570"),null,Geometry.Parse("M-100 680 C300 440 650 735 1060 510 C1380 340 1500 430 1700 540 L1700 950 H-100 Z"));
  dc.DrawGeometry(Shade("348C99","155773","0A354F"),null,Geometry.Parse("M-100 820 C330 660 665 910 1070 660 C1390 480 1550 625 1700 690 L1700 950 H-100 Z"));
  dc.DrawGeometry(null,new Pen(Art.B("96E6FFF3"),2),Geometry.Parse("M-100 510 C350 260 680 635 1030 390 C1320 190 1510 280 1700 410"));
  dc.DrawGeometry(null,new Pen(Art.B("71DAFFF5"),1.5),Geometry.Parse("M-100 680 C300 440 650 735 1060 510 C1380 340 1500 430 1700 540"));
  dc.DrawGeometry(null,new Pen(Art.B("3FD5FFF7"),1.5),Geometry.Parse("M-100 820 C330 660 665 910 1070 660 C1390 480 1550 625 1700 690"));
  break;
            }
        }
        drawing.Freeze();var image=new DrawingImage(drawing);image.Freeze();return image;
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
        double scale=Math.Min(1,Math.Min(3840.0/Math.Max(1,width),2160.0/Math.Max(1,height)));
        width=Math.Max(1,(int)(width*scale));height=Math.Max(1,(int)(height*scale));
        var path=System.IO.Path.Combine(DirectoryPath(),"kaplya-"+index+"-"+width+"x"+height+".jpg");
        if(!System.IO.File.Exists(path)){
            var visual=new DrawingVisual();
            using(var dc=visual.RenderOpen())dc.DrawImage(Preview(index),new Rect(0,0,width,height));
            var bitmap=new System.Windows.Media.Imaging.RenderTargetBitmap(width,height,96,96,PixelFormats.Pbgra32);
            bitmap.Render(visual);SaveJpeg(bitmap,path);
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
            var mood=Art.Txt(Art.L(KaplyaWallpapers.Moods[k]),10,"C6DFEE");mood.Margin=new Thickness(7,0,3,2);box.Children.Add(mood);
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



