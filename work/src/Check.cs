using System;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using System.Windows.Controls;
using System.Linq;
using System.Collections.Generic;
static class Check {
    [System.Runtime.InteropServices.DllImport("user32.dll",CharSet=System.Runtime.InteropServices.CharSet.Unicode)]
    static extern IntPtr FindWindow(string cls,string title);
    static byte[] Png(FrameworkElement visual,int w,int h){
        var im=new RenderTargetBitmap(w,h,96,96,PixelFormats.Pbgra32);im.Render(visual);
        var enc=new PngBitmapEncoder();enc.Frames.Add(BitmapFrame.Create(im));
        using(var stream=new MemoryStream()){enc.Save(stream);return stream.ToArray();}
    }
    static void Icon(){
        var sizes=new[]{16,24,32,48,64,128,256};var list=new List<byte[]>();
        foreach(int n in sizes){var logo=Art.Logo(n);logo.Measure(new Size(n,n));logo.Arrange(new Rect(0,0,n,n));list.Add(Png(logo,n,n));}
        using(var w=new BinaryWriter(File.Create("src/Kaplya.ico"))){
            w.Write((short)0);w.Write((short)1);w.Write((short)list.Count);int offset=6+16*list.Count;
            for(int i=0;i<list.Count;i++){
                w.Write((byte)sizes[i]);w.Write((byte)sizes[i]);w.Write((short)0);w.Write((short)1);w.Write((short)32);
                w.Write(list[i].Length);w.Write(offset);offset+=list[i].Length;
            }
            foreach(var png in list)w.Write(png);
        }
    }
    internal static IEnumerable<T> Desc<T>(DependencyObject p) where T:DependencyObject {
        for(int i=0;i<VisualTreeHelper.GetChildrenCount(p);i++){
            var child=VisualTreeHelper.GetChild(p,i);
            if(child is T)yield return (T)child;
            foreach(var c in Desc<T>(child))yield return c;
        }
    }
    sealed class Counter:IProgress<long>{
        public int Count;
        public void Report(long n){Count++;Console.WriteLine("download "+n);}
    }
    static void TestRelease(string manifest,string package){
        string full=File.ReadAllText(manifest);
        var offer=Dock.ParseRelease(UpdatePackage.Feed,full);
        var v=typeof(Check).Assembly.GetName().Version;
        if(offer.Version!=v||offer.Msi!=UpdatePackage.Link(v)||offer.Signature==null)throw new Exception("Invalid release");
        var hash=offer.Hash;
        var legacy="version="+v.ToString(3)+"\nurl="+offer.Url;
        if(Dock.ParseRelease(UpdatePackage.Feed,legacy).Msi!=null||Dock.ParseRelease("https://example.org/",full).Msi!=null)throw new Exception("Untrusted installer");
        var next=new Version(v.Major,v.Minor,v.Build+1,0);
        if(UpdatePackage.Authentic(next,hash,offer.Signature))throw new Exception("Wrong version accepted");
        foreach(var bad in new[]{full.Replace("signature=","missing=").Replace(v.ToString(3),next.ToString(3)),
            full.Replace("signature=","signature=0"),full.Replace(hash,new string('A',64)),
            full+"\nversion=4.7.20",full.Replace("github.com/","github.com.example.org/"),
            full.Replace("/Kaplya/releases/download","/Other/releases/download"),full.Replace("https://","http://"),
            full.Replace("x64.msi","x64.msi?redirect=evil"),full.Replace(hash,"abc")}){
            try{Dock.ParseRelease(UpdatePackage.Feed,bad);throw new Exception("Bad manifest accepted");}catch(InvalidDataException){}
        }
        foreach(string host in new[]{"evil.com","release-assets.githubusercontent.com.invalid","release-assets.githubusercontent.com:9443","test@release-assets.githubusercontent.com"})
            if(Dock.AssetRedirect(new Uri("https://"+host+"/github-production-release-asset/a")))throw new Exception("Bad redirect");
        using(var update=new Dock.PendingUpdate(offer)){
            File.Copy(package,update.FileName);update.Validate();
            if(System.Reflection.AssemblyName.GetAssemblyName(update.Launcher).Version!=v)throw new Exception("Launcher version");
        }
        using(var rejected=new Dock.PendingUpdate(offer)){
            File.Copy(package,rejected.FileName);
            File.AppendAllText(rejected.FileName,"changed");
            try{rejected.Validate();throw new Exception("Corrupt file accepted");}catch(InvalidDataException){}
        }
        Console.WriteLine("Offline package, signature, launcher, redirects and negative tests PASS");
    }
    static double InkLuminance(Color c){
        Func<byte,double> linear=b=>{double x=b/255.0;return x<=.04045?x/12.92:Math.Pow((x+.055)/1.055,2.4);};
        return .2126*linear(c.R)+.7152*linear(c.G)+.0722*linear(c.B);
    }
    static Color Over(Color fg,Color bg){
        double a=fg.A/255.0;
        return Color.FromRgb((byte)Math.Round(fg.R*a+bg.R*(1-a)),(byte)Math.Round(fg.G*a+bg.G*(1-a)),(byte)Math.Round(fg.B*a+bg.B*(1-a)));
    }
    static void CheckLightGlass(){
        if(SystemParameters.HighContrast){Console.WriteLine("Glass palette test skipped: OS high contrast");return;}
        bool saved=Art.LightTheme;
        try{
            string[] inks={"FFFFFF","C6DFEE","D1E6F3","ACFFFF","8EEBFF","C1A8FF","9AF6CE","FFB6C5","B8CCD7","E6FAFF"};
            foreach(bool light in new[]{true,false}){
                Art.LightTheme=light;double min=Double.PositiveInfinity;
                foreach(bool dock in new[]{false,true})
                    foreach(int tone in new[]{0,1,2})
                        foreach(Color backdrop in new[]{Colors.Black,Colors.White,Colors.Red,Colors.Blue,Colors.Lime})
                            foreach(string ink in inks){
                                Color fg=Art.TextB(ink).Color;
                                Color bg=Over(Art.GlassTint(dock,tone),backdrop);
                                double a=InkLuminance(bg),b=InkLuminance(fg);
                                double ratio=(Math.Max(a,b)+.05)/(Math.Min(a,b)+.05);
                                if(fg.A!=255||ratio<4.5)throw new Exception("Glass contrast "+light+" "+ink+" "+ratio);
                                min=Math.Min(min,ratio);
                            }
                Console.WriteLine((light?"LIGHT":"DARK")+" GLASS PALETTE PASS: min base contrast "+min.ToString("F2"));
            }
        }finally{Art.LightTheme=saved;}
    }
    [STAThread]static void Main(string[] args){
        if(args.Contains("light-glass-test")){CheckLightGlass();return;}
        if(args.Length==2&&args[0]=="--taskbar-session"){Environment.ExitCode=TaskbarSession.Watch(int.Parse(args[1]));return;}
        if(args.Length==3&&args[0]=="--glass-session"){Environment.ExitCode=GlassSession.Run(args);return;}
        if(args.Length==3&&args[0]=="msi-test"){
            try{using(UpdatePackage.LockVerified(args[1],typeof(Check).Assembly.GetName().Version,args[2],File.ReadAllText(args[1]+".sig").Trim()))Console.WriteLine("Local MSI OK");}
            catch(Exception e){Console.Error.WriteLine(e);Environment.ExitCode=4;}return;
        }
        if(args.Length==3&&args[0]=="update-test"){
            try{TestRelease(args[1],args[2]);}catch(Exception e){Console.Error.WriteLine(e);Environment.ExitCode=4;}return;
        }
        if(args.Contains("spectrum-test")){MusicSpectrumSource.CheckSilence();return;}
        if(args.Contains("feed-test")){
            string feed=new Prefs().UpdateFeed;
            if(!Uri.TryCreate(feed,UriKind.Absolute,out var address)||address.Scheme!="https"||address.UserInfo.Length!=0)
                throw new Exception("Missing embedded HTTPS feed");
            string dir=Directory.CreateDirectory(Path.GetFullPath("feed-test-"+Guid.NewGuid().ToString("N"))).FullName;
            string file=Path.Combine(dir,"preferences.txt");
            var fresh=new Prefs();fresh.UseTestFile(file);fresh.DefaultPrivacyForNewProfile();
            if(fresh.MusicVisualizer||fresh.NotificationIsland||fresh.Optics)throw new Exception("Privacy defaults");
            foreach(string custom in new string[]{null,"https://example.org/updates.txt",""}){
                File.WriteAllText(file,"no-autostart\n"+(custom==null?"":"update-feed="+custom+"\n"));
                File.AppendAllText(file,"dot-url=https://example.org/?secret=demo\n");
                File.Copy(file,file+".bak",true);
                var before=new Prefs();before.UseTestFile(file);before.Read();before.SecureOldUrls();
                foreach(string path in new[]{file,file+".bak"})if(File.ReadAllText(path).Contains("example.org"))throw new Exception("URL migration");
                if(before.UpdateFeed!=(custom??feed)||before.LaunchAtLogin)throw new Exception("Feed migration");
                before.Save();
                var after=new Prefs();after.UseTestFile(file);after.Read();
                if(after.DotUrl!="https://example.org/?secret=demo"||after.UpdateFeed!=before.UpdateFeed||after.LaunchAtLogin)throw new Exception("Feed persistence");
            }
            Console.WriteLine("Default, custom and disabled feed preferences OK");return;
        }
        if(args.Contains("running-apps-test")){
            if(!Native.ExplorerFolderClass("CabinetWClass")||!Native.ExplorerFolderClass("ExploreWClass")||Native.ExplorerFolderClass("Progman")||Native.ExplorerFolderClass("Shell_TrayWnd"))throw new Exception("Explorer window class filter");
            var method=typeof(Dock).GetMethod("DockTaskKey",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Static);
            if(method==null)throw new Exception("DockTaskKey");
            var one=new TaskItem{ClassName="CabinetWClass",Key="Windows.Explorer",Pid=1};
            var two=new TaskItem{ClassName="CabinetWClass",Key="explorer",Pid=2};
            if((string)method.Invoke(null,new object[]{one})!="explorer"||(string)method.Invoke(null,new object[]{two})!="explorer")throw new Exception("Explorer canonical grouping");
            if(KaplyaConnectivity.DevicePriority(new KaplyaConnectivity.BtDevice{Name="Headphones",Class=0x400})!=0||KaplyaConnectivity.DevicePriority(new KaplyaConnectivity.BtDevice{Name="Mouse",Class=0x500})!=1)throw new Exception("Bluetooth priority");
            var profile=Path.GetFullPath("connectivity-test-"+Guid.NewGuid().ToString("N")+"/preferences.txt");
            var p=new Prefs{ConnectivityIsland=false,UpdateFeed="https://example.com/update.txt"};p.UseTestFile(profile);p.Save();
            var q=new Prefs();q.UseTestFile(profile);q.Read();
            if(q.ConnectivityIsland||q.UpdateFeed!=p.UpdateFeed)throw new Exception("Connectivity preferences");
            Console.WriteLine("RUNNING APPS AND CONNECTIVITY TEST: PASS");return;
        }
        if(args.Contains("tray-menu-test")){
            Dock.CheckTrayActions();
            bool wasLight=Art.LightTheme;
            try{
                foreach(bool light in new[]{false,true}){
                    Art.LightTheme=light;
                    var popup=new GlassWindow(true,0){Waves=false};
                    popup.Configure(280,200,28,0,false);
                    var clip=popup.Surface.Clip;
                    if(clip==null||clip.FillContains(new Point(1,1))||clip.FillContains(new Point(279,1))||
                        clip.FillContains(new Point(1,199))||clip.FillContains(new Point(279,199))||
                        !clip.FillContains(new Point(140,100)))throw new Exception("Glass popup corner clip");
                    popup.Close();
                }
            }finally{Art.LightTheme=wasLight;}
            Console.WriteLine("POPUP CORNERS TEST: PASS");
            return;
        }
        if(args.Contains("wallpaper-test")){KaplyaWallpapers.CheckWallpaper(Path.GetFullPath("glints.png"));return;}
        if(args.Contains("sample-windows")){
            var sample=new Application();
            var timeout=new DispatcherTimer{Interval=TimeSpan.FromSeconds(35)};
            timeout.Tick+=(s,e)=>sample.Shutdown();
            timeout.Start();
            for(int sampleId=0;sampleId<2;sampleId++)new Window{Title="Kaplya test "+sampleId,Top=260,Left=300+sampleId*400,Width=300,Height=190,
                Content=new TextBlock{Text="Kaplya "+sampleId,FontSize=46}}.Show();
            sample.Run();return;
        }
        if (args.Contains("inspectbar")) { BarShortcuts.Inspect(); return; }
        if (args.Contains("shortcuts"))
        {
            var list = BarShortcuts.Read();
            var extra = BarShortcuts.Missing(new Entry[0], list, new TaskItem[0]);
        
            Console.WriteLine(list.Count);
            Console.WriteLine(extra.Count);
            Console.WriteLine(extra.Count(x => x.Icon != null));
            Console.WriteLine(list.Count(x => BarShortcuts.PackageId(x.Key)));
        
            if (extra.Count == 0 ||
                extra.Select(x => x.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count() != extra.Count)
                throw new Exception();
        
            return;
        }
        if(args.Contains("preferences")){
            var file=Path.GetFullPath(Path.Combine("test-profile-"+Guid.NewGuid().ToString("N"),"preferences.txt"));
            var settings=new Prefs{Top=true,Screen=1,Compact=true,Optics=true};
            settings.UseTestFile(file);settings.Save();settings.Save();
            var next=new Prefs();next.UseTestFile(file);next.Read();
            if(!next.LaunchAtLogin||!next.Top||next.Screen!=1||!next.Optics||next.Mask!=(191|2048)||next.ReplaceBar)throw new Exception("Round trip failed");
            foreach(int level in new[]{0,2,1}){
                settings.Brilliance=level;settings.Save();
                var check=new Prefs();check.UseTestFile(file);check.Read();
                if(check.Brilliance!=level||check.Mask!=(191|2048)+(level==0?256:level==2?512:0))throw new Exception("Ripple setting");
            }
            foreach(int fps in new[]{60,120,180})
            foreach(bool tips in new[]{true,false})
            foreach(string language in new[]{"ru","en"}){
                settings.FrameRate=fps;
                settings.HideExplorerTips=tips;
                settings.Language=language;
                settings.LightTheme=!tips;
                settings.IslandOrder=new List<string>{"music","leading","right","apps","hardware","dot"};
                settings.Save();
                var copy=new Prefs();copy.UseTestFile(file);copy.Read();
                int expectedMask=191|(tips?2048:0)|(fps==180?8192:fps==120?4096:0);
                if(copy.Mask!=expectedMask||copy.FrameRate!=fps||copy.Language!=language||
                   copy.LightTheme==tips||!copy.IslandOrder.SequenceEqual(settings.IslandOrder))
                    throw new Exception("Settings persistence "+fps+" "+tips+" "+language);
            }
            File.WriteAllBytes(file,new byte[68]);
            var saved=new Prefs();saved.UseTestFile(file);saved.Read();
            if(!saved.Top||saved.Screen!=1||!saved.Compact||saved.Optics||saved.ReplaceBar)throw new Exception("Recovery failed");
            Console.WriteLine("Preferences round trip, backup and zero-fill recovery OK");
            return;
        }
        if(args.Contains("surfaces")){
            int count=0;
            void expect(string c,string p,int kind,int mat=0,bool dialog=false){
                if(SystemGlass.Classify(c,p,mat,dialog)!=kind)throw new Exception("Unexpected surface "+c+" "+p);
                count++;
            }
            expect("Shell_TrayWnd","explorer",2);
            expect("Shell_SecondaryTrayWnd","explorer",2);
            expect("CabinetWClass","explorer",1,4);
            expect("Windows.UI.Core.CoreWindow","startmenuexperiencehost",4);
            expect("Windows.UI.Core.CoreWindow","searchhost",4);
            expect("TopLevelWindowForOverflowXamlIsland","explorer",32);
            expect("Xaml_WindowedPopupClass","explorer",32);
            expect("Xaml_WindowedPopupClass","other",0,3);
            expect("Xaml_WindowedPopupClass","searchhost",4);
            expect("#32768","explorer",32);
            expect("#32768","other",0);
            expect("#32770","other",0);
            expect("#32770","notepad",8);
            expect("#32770","other",8,0,true);
            expect("#32770","credentialuibroker",0,0,true);
            expect("WorkerW","explorer",0,2);
            expect("XamlExplorerHostIslandWindow","explorer",0,3);
            expect("AppWindow","other",16,3);
            expect("Game","other",0);
            expect("ApplicationFrameWindow","applicationframehost",8);
            foreach(string player in new[]{"Microsoft.Media.Player","Video.UI","VideoUI","wmplayer","vlc","mpv","mpc-hc64","PotPlayerMini64"}){
                if(!SystemGlass.VideoPlayer(player))throw new Exception("Player frame: "+player);
                expect("WinUIDesktopWin32WindowClass",player,0,3);
                expect("#32770",player,0,4,true);
            }
            if(!SystemGlass.Bounded(234,114,2560,1080)||!SystemGlass.Bounded(294,125,2560,1080)||
                SystemGlass.Bounded(2560,1032,2560,1080)||SystemGlass.Bounded(4000,100,2560,1080))throw new Exception("Popup boundary");
            var lens=new LocalLens();lens.TestRejectedPatch(true);lens.TestRejectedPatch(false);
            Console.WriteLine(count+" surface checks, popup boundaries and stale frame rejection OK");
            return;
        }
        if(args.Contains("splash")){
            var drop=new Water();drop.Setup(190,116,14);
            var grid=new Grid{Width=190,Height=116,Background=Art.Grad(30,"FF0C283C","FF294963","FF13243D")};
            grid.Children.Add(drop);grid.Measure(new Size(190,116));grid.Arrange(new Rect(0,0,190,116));
            drop.Splash(new Point(95,58));
            int radius=0;
            foreach(int ms in new[]{35,130,250,410,610}){
                drop.TestSplash(ms/1000.0);
                int r=0;for(int x=48;x<95;x++)if(drop.PixelAlpha(x,29)>2)r=2*x-95;
                Console.WriteLine("splash "+ms+" radius="+r+" lit="+drop.Lit);
                if(ms<400&&r<=radius||ms>600&&drop.Lit!=0)throw new Exception("Ring did not expand or fade");
                radius=r;
                File.WriteAllBytes("drop-"+ms+".png",Png(grid,190,116));
            }
            drop.ClearWater();return;
        }
        if(args.Contains("cadence")){
            Water.TargetFps=args.Contains("180")?180:args.Contains("120")?120:60;
            var rt=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
            var lens=new LocalLens();var water=new Water{External=lens};water.Setup(464,304,0);
            var bar=FindWindow("Shell_TrayWnd",null);
            if(!SystemGlass.Shown(bar)||!Native.GetWindowRect(bar,out var r))throw new Exception("No tray");
            int cx=(r.l+r.r)/2,cy=(r.t+r.b)/2;
            var host=new Window{Title="Капля · Кадры",Topmost=true,ShowActivated=false,ShowInTaskbar=false,WindowStyle=WindowStyle.None,
                AllowsTransparency=true,Background=Brushes.Transparent,IsHitTestVisible=false,Left=cx-232,Top=cy-152,Width=464,Height=304};
            var group=new Grid();var canvas=new Canvas();canvas.Children.Add(lens);group.Children.Add(canvas);group.Children.Add(water);host.Content=group;
            water.Feather(new Rect(r.l-host.Left,r.t-host.Top,r.r-r.l,r.b-r.t));
            var times=new List<double>();var sw=System.Diagnostics.Stopwatch.StartNew();
            bool impact=false;int refracted=0;
            int revision=0,displayed=0;var displayTimes=new List<double>();
            CompositionTarget.Rendering+=(o,e)=>{
                if(revision==displayed)return;
                displayed=revision;
                if(sw.ElapsedMilliseconds>500&&sw.ElapsedMilliseconds<4000)displayTimes.Add(sw.Elapsed.TotalMilliseconds);
            };
            water.SamplePointer=()=>{
                double elapsed=sw.Elapsed.TotalMilliseconds;
                if(elapsed>4100)return;
                int offset=(int)(57*Math.Sin(elapsed*.007));
                lens.Follow(cx+offset,cy,r,host.Left,host.Top,1);
                water.Stroke(new Point(232+offset,152));
                if(!impact&&elapsed>1400){water.Splash(new Point(232+offset,152));impact=true;}
            };
            water.Presented=()=>{revision++;if(sw.ElapsedMilliseconds>500&&sw.ElapsedMilliseconds<4000)times.Add(sw.Elapsed.TotalMilliseconds);if(lens.VisiblePixels>0)refracted++;};
            var exit=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(5000)};
            exit.Tick+=(s,e)=>{
                exit.Stop();bool clean=lens.Clean&&!water.Live;
                if(times.Count<5){Environment.ExitCode=2;}else{
                    double rate=(times.Count-1)*1000/(times.Last()-times.First());
                    var gaps=times.Zip(times.Skip(1),(a,b)=>b-a).OrderBy(n=>n).ToArray();
                    Console.WriteLine("Lens painted="+times.Count+" hz="+rate.ToString("0.00")+" p95="+gaps[(int)(gaps.Length*.95)].ToString("0.0")+" ms idle="+clean+" splash="+impact+" refracted="+refracted);
                    if(displayTimes.Count>1){
                        var refresh=(displayTimes.Count-1)*1000/(displayTimes.Last()-displayTimes.First());
                        Console.WriteLine("WPF distinct submitted frames "+displayTimes.Count+" hz="+refresh.ToString("0.00"));
                    }
                    if(Math.Abs(rate-Water.TargetFps)>Water.TargetFps/30.0||!clean||!impact||refracted<100)Environment.ExitCode=3;
                }
                host.Close();rt.Shutdown(Environment.ExitCode);
            };
            host.Show();water.Stroke(new Point(230,152));exit.Start();rt.Run();return;
        }
        if(args.Contains("optics")){
            var lens=new LocalLens();lens.GridTest();
            var waves=new Water{External=lens};waves.Setup(224,144,0);
            waves.Feather(new Rect(0,0,224,144));
            for(int step=0;step<=24;step++){
                waves.Stroke(new Point(55+5*step,72+18*Math.Sin(step*.25)));
                waves.Advance(1);
            }
            lens.GridTest();waves.Advance(1);
            Console.WriteLine("Drawn "+lens.VisiblePixels+" bent grid lines "+lens.Changed+" peak change="+lens.PeakDelta);
            if(lens.PeakDelta>14)throw new Exception("High contrast contour");
            if(lens.Changed<25)throw new Exception("No optical displacement");
            var grid=new Canvas{Width=224,Height=144,Background=Art.B("0A2840")};
            for(int j=0;j<224;j+=14){
                var line=new Border{Width=3,Height=144,Background=Art.B("99DDFF")};
                Canvas.SetLeft(line,j);grid.Children.Add(line);
                if(j<144){
                    var row=new Border{Width=224,Height=3,Background=Art.B("99DDFF")};
                    Canvas.SetTop(row,j);grid.Children.Add(row);
                }
            }
            grid.Children.Add(lens);grid.Children.Add(waves);
            grid.Measure(new Size(224,144));grid.Arrange(new Rect(0,0,224,144));
            File.WriteAllBytes("grid-optics.png",Png(grid,224,144));
            waves.ClearWater();
            Console.WriteLine("Buffers cleared "+lens.Clean);
            if(!lens.Clean)throw new Exception("Patch retained");
            return;
        }
        if(args.Contains("tray-lens")){
            var bar=FindWindow("Shell_TrayWnd",null);
            if(!SystemGlass.Shown(bar)||!Native.GetWindowRect(bar,out var r))throw new Exception("No visible tray");
            int x=(r.l+r.r)/2,y=(r.t+r.b)/2;
            var lens=new LocalLens();var waves=new Water{External=lens};
            waves.Setup(224,144,0);
            waves.Feather(new Rect(0,72-(r.b-r.t)/2,224,r.b-r.t));
            int successful=0;
            var sw=System.Diagnostics.Stopwatch.StartNew();
            for(int step=0;step<12;step++){
                lens.Follow(x+step*3,y,r,x-112,y-72,1);lens.AwaitTestSample();
                waves.Stroke(new Point(112+step*3,72+5*Math.Cos(step*.55)));
                waves.Advance(2);
                if(lens.Changed>0)successful++;
                System.Threading.Thread.Sleep(14);
            }
            Console.WriteLine("Native bar height="+(r.b-r.t)+" bent="+successful+"/12 elapsed="+sw.ElapsedMilliseconds);
            waves.ClearWater();if(successful<5||!lens.Clean)Environment.ExitCode=2;
            return;
        }
        if(args.Contains("lens-live")){
            var appLens=new Application{ShutdownMode=ShutdownMode.OnMainWindowClose};
            var testSurface=new Window{Title="Капля · Тест линзы",Width=420,Height=260,Topmost=true,WindowStartupLocation=WindowStartupLocation.CenterScreen,Background=Art.Grad(45,"FF163A49","FF398E9F","FF534E7E")};
            var view=new TextBlock{Text="≈    Капля    ≈",FontSize=44,HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center,Foreground=Brushes.White};
            testSurface.Content=view;
            var lens=new LocalLens();
            var waves=new Water{External=lens};waves.Setup(224,144,0);waves.Feather(new Rect(0,0,224,144));
            var liveTimer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(550)};
            liveTimer.Tick+=(s,e)=>{
                liveTimer.Stop();
                var pt=testSurface.PointToScreen(new Point(210,124));
                int x=(int)pt.X,y=(int)pt.Y;
                var r=new Native.RectI{l=x-112,t=y-72,r=x+112,b=y+72};
                lens.Follow(x,y,r,r.l,r.t,1);lens.AwaitTestSample();
                waves.Stroke(new Point(74,70));waves.Stroke(new Point(122,74));
                waves.Advance(2);
                Console.WriteLine("Live lens active="+(lens.VisiblePixels>0)+" distorted="+(lens.Changed>0));
                if(lens.Changed==0)Environment.ExitCode=1;
                waves.ClearWater();if(!lens.Clean)Environment.ExitCode=2;
                testSurface.Close();
            };
            liveTimer.Start();appLens.Run(testSurface);return;
        }
        if(args.Contains("external")){
            var g=new SystemGlass();
            var a=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
            var overlay=new WakeWindow();
            int sequence=0;
            var timerSample=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(25)};
            string prior="";
            var sw=System.Diagnostics.Stopwatch.StartNew();
            timerSample.Tick+=(s,e)=>{
                if(sw.ElapsedMilliseconds>(args.Contains("wait")?33000:3200)){timerSample.Stop();a.Shutdown();return;}
                int i=sequence++%120;
                if(i%15==0)g.Update();
                int x=i<40?150:i<80?946:1120;
                int y=i<40?285:i<80?1056:502;
                string sample=overlay.TestPoint(g,x+(i%40)*3,y);
                string row=sample+" "+g.Report();
                if(row!=prior){Console.WriteLine(sw.ElapsedMilliseconds+" "+row);prior=row;}
            };
            try{g.Enable();timerSample.Start();a.Run();}finally{g.Disable();}
            return;
        }
        if(args.Contains("native")){
            var g=new SystemGlass();
            try{
                g.Enable();string last="";
                for(int k=0;k<(args.Contains("wait")?125:8);k++){
                    g.Update();string row=g.Report();
                    if(row!=last||k==0){Console.WriteLine(DateTime.Now.ToLongTimeString()+" "+row);last=row;}
                    System.Threading.Thread.Sleep(260);
                }
            }finally{g.Disable();Console.WriteLine("Restored");}
            return;
        }
        if(args.Contains("watchdog")){
            var session=new GlassSession();
            session.Apply(63);System.Threading.Thread.Sleep(2500);
            Console.WriteLine("Companion launched");Environment.Exit(0);
        }
        if(args.Contains("glint")){
            var preview=new StackPanel{Width=600,Background=Art.B("14202E")};
            int prev=0;
            for(int level=0;level<3;level++){
                var row=new StackPanel{Orientation=Orientation.Horizontal};
                preview.Children.Add(row);
                int sum=0,peak=0;
                for(int type=0;type<2;type++){
                    var layer=new Grid{Width=300,Height=108,Background=Art.B(type==0?"1C2533":"F1F4F7")};
                    var brush=new Water{Brilliance=level};brush.Setup(300,108,0);
                    var bar=type==0?new Rect(0,30,300,48):new Rect(0,0,300,108);
                    brush.Feather(bar);
                    layer.Children.Add(new Border{Height=bar.Height,Background=Art.B(type==0?"343C49":"F1F4F7")});
                    layer.Children.Add(new TextBlock{Text=type==0?"⌕       ◫       ✉       ⌘       ☼       ◷":"Документы      Изображения      Видео",FontSize=type==0?18:14,
                        HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center,
                        Foreground=Art.B(type==0?"FFFFFF":"202C38"),FontFamily=new FontFamily("Segoe UI")});
                    row.Children.Add(layer);layer.Children.Add(brush);
                    for(int j=0;j<22;j++){
                        brush.Stroke(new Point(34+6*j,54-4*Math.Sin(j*.3)));brush.Advance(2);
                    }
                    for(int x=0;x<150;x++)for(int y=0;y<54;y++){
                        int a=brush.PixelAlpha(x,y);
                        if((y*2<bar.Top||y*2>=bar.Bottom)&&a!=0)throw new Exception("Spill");
                        sum+=a;peak=Math.Max(peak,a);
                    }
                }
                Console.WriteLine("Level "+level+" peak="+peak+" total="+sum);
                // Soft rolloff in Water.Shade yields peaks around 48, 82 and 116 for this stroke.
                if(sum<=prev||Math.Abs(peak-new[]{48,82,116}[level])>4)throw new Exception("Missing highlight");
                prev=sum;
            }
            preview.Measure(new Size(600,324));preview.Arrange(new Rect(0,0,600,324));
            File.WriteAllBytes("glints.png",Png(preview,600,324));return;
        }
        if(args.Contains("feather")){
            var brush=new Water();brush.Setup(464,304,0);
            var strip=new Rect(-100,128,700,48);
            brush.Feather(strip);
            int maxEdge=0,maxCore=0,first=232,last=0;
            for(int j=0;j<15;j++){
                int tip=j<7?24+65*j:454-32*(j-7);
                for(int x=1;x<=tip;x+=4)brush.Stroke(new Point(x,130+j*3));
                brush.Advance(1);
                for(int x=0;x<232;x++)for(int y=0;y<152;y++){
                    int a=brush.PixelAlpha(x,y);
                    if(x<5||x>=227||y<=64||y>=87)maxEdge=Math.Max(maxEdge,a);
                    if(x>=80&&x<=150)maxCore=Math.Max(maxCore,a);
                    if(a>0){first=Math.Min(first,x);last=Math.Max(last,x);}
                }
            }
            Console.WriteLine("Edge alpha="+maxEdge+" peak="+maxCore+" extent="+first+".."+last);
            if(maxEdge!=0||maxCore<10||first>=90||last<=145)throw new Exception("Feather falloff");
            var panel=new Grid{Width=560,Height=304,Background=Art.Grad(60,"FF0C1C16","FF102129","FF211D18")};
            panel.Children.Add(new Border{Height=48,VerticalAlignment=VerticalAlignment.Center,Background=Art.B("86262B2B")});
            panel.Children.Add(brush);
            panel.Measure(new Size(560,304));panel.Arrange(new Rect(0,0,560,304));
            File.WriteAllBytes("feather.png",Png(panel,560,304));
            brush.ClearWater();return;
        }
        if(args.Contains("water")){
            var water=new Water();water.Setup(600,198,28);
            var grid=new Grid{Width=600,Height=198,Background=Art.Grad(24,"FF033544","FF244C69","FF412D5D")};
            grid.Children.Add(water);grid.Measure(new Size(600,198));grid.Arrange(new Rect(0,0,600,198));
            for(int step=0;step<40;step++){
                water.Stroke(new Point(64+step*12,98+36*Math.Sin(step*.21)));
                water.Advance(1);
            }
            int n=water.Lit;
            File.WriteAllBytes("wave.png",Png(grid,600,198));
            water.Shift(12,4);water.Advance(12);
            int after=water.Lit;File.WriteAllBytes("ripple.png",Png(grid,600,198));
            var sw=System.Diagnostics.Stopwatch.StartNew();water.Advance(110);sw.Stop();
            Console.WriteLine("Wake "+n+" after "+after+" faded "+water.Lit+" solver ms="+sw.Elapsed.TotalMilliseconds);
            if(n<300||after<100||water.Lit>n*.2)throw new Exception("bad wave");
            water.ClearWater();
            if(water.Live||water.Lit!=0)throw new Exception("clear");
            if(new Prefs().ReplaceBar)throw new Exception("Default must preserve native bar");
            return;
        }
        if(args.Contains("menu-session")){
            var run=new Application{ShutdownMode=ShutdownMode.OnMainWindowClose};
            var session=new TaskbarSession();
            var test=new Dock(new Prefs{Top=true});
            var timerMenu=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(1500)};
            int phase=0;
            timerMenu.Tick+=(s,e)=>{
                if(phase++==0){test.Open("home");Console.WriteLine("Menu open");return;}
                var open=test.OwnedWindows.OfType<GlassWindow>().Any(w=>w.IsVisible);
                Console.WriteLine("Menu visible="+open+" guard="+session.Running);
                if(phase==3){timerMenu.Stop();test.Close();}
            };
            try{session.Begin();timerMenu.Start();run.Run(test);}
            finally{session.Finish();}
            return;
        }
        if(args.Contains("session")){
            var session=new TaskbarSession();
            try{
                session.Begin();System.Threading.Thread.Sleep(2000);
                Console.WriteLine("Guard ready="+session.Running+" marker="+TaskbarSession.Pending);
                if(!session.Running||!TaskbarSession.Pending)Environment.ExitCode=1;
                if(args.Contains("abrupt"))Environment.Exit(Environment.ExitCode);
            }finally{session.Finish();}
            Console.WriteLine("Restored="+!TaskbarSession.Pending);return;
        }
        if(args.Contains("brush")){
            var appTest=new Application{ShutdownMode=ShutdownMode.OnMainWindowClose};
            var dock=new Dock(new Prefs{Top=true,AutoSize=false,Screen=1,EdgeAutoHide=false,GlassFolders=false});
            var t=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(500)};
            var elapsed=new System.Diagnostics.Stopwatch();
            int samples=0;bool saved=false,waiting=false;
            var completed=new List<double>();dock.water.Presented=()=>completed.Add(elapsed.Elapsed.TotalMilliseconds);
            EventHandler frame=null;
            frame=(s,e)=>{
                double pos=elapsed.Elapsed.TotalMilliseconds/2900.0;
                if(pos>=1){
                    CompositionTarget.Rendering-=frame;
                    if(completed.Count>2)Console.WriteLine("Dock painted="+completed.Count+" hz="+((completed.Count-1)*1000/(completed.Last()-completed.First())).ToString("0.00"));
                    Console.WriteLine("visible="+dock.IsVisible+" water="+dock.water.IsVisible+" enabled="+dock.water.IsEnabled+" motion="+SystemParameters.ClientAreaAnimation+" contrast="+SystemParameters.HighContrast+" active="+dock.water.Live);
                    Console.WriteLine("frames="+samples+" shader="+(dock.Body.Effect is Refraction)+" tier="+(RenderCapability.Tier>>16)+" lit="+dock.water.Lit);
                    if(!saved||dock.water.Lit<10||((RenderCapability.Tier>>16)>=2&&!(dock.Body.Effect is Refraction)))Environment.ExitCode=2;
                    t.Interval=TimeSpan.FromMilliseconds(1400);waiting=true;t.Start();return;
                }
                dock.water.Stroke(new Point(35+(dock.Width-70)*pos,34+12*Math.Sin(14*pos)));
                samples++;
                if(pos>.53&&!saved){
                    saved=true;
                    File.WriteAllBytes("brush.png",Png(dock.Surface,(int)dock.Width,(int)dock.Height));
                }
            };
            t.Tick+=(s,e)=>{
                t.Stop();
                if(waiting){
                    Console.WriteLine("idle="+!dock.water.Live+" cleared="+(dock.Body.Effect==null));
                    if(dock.water.Live||dock.Body.Effect!=null)Environment.ExitCode=3;
                    dock.Close();return;
                }
                Console.WriteLine("Starting visible="+dock.IsVisible+" water="+dock.water.IsVisible+" enabled="+dock.water.IsEnabled+" pos="+dock.Left+","+dock.Top);
                elapsed.Start();CompositionTarget.Rendering+=frame;
            };
            t.Start();appTest.Run(dock);return;
        }
        if(args.Contains("bench")){
            var perf=new Application{ShutdownMode=ShutdownMode.OnMainWindowClose};
            var dock=new Dock(new Prefs{Top=false});
            if(args.Contains("glass"))dock.Loaded+=(s,e)=>{dock.TestGlass.Enable();Console.WriteLine("Enabled="+dock.TestGlass.Active+" folders="+dock.TestGlass.Faded);};
            var timerFrame=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(1150)};
            var watch=new System.Diagnostics.Stopwatch();
            var times=new List<double>();double last=-1;int step=0;
            CompositionTarget.Rendering+=(s,e)=>{
                if(watch.IsRunning&&Math.Abs(dock.Factor-last)>.000001){times.Add(watch.Elapsed.TotalMilliseconds);last=dock.Factor;}
            };
            timerFrame.Tick+=(s,e)=>{
                if(step>0){
                    Console.WriteLine("phase="+step+" samples="+times.Count+" elapsed="+(times.Count==0?0:times.Last()-times.First()).ToString("0")+" ms scale="+dock.Factor+" tier="+(RenderCapability.Tier>>16));
                    Console.WriteLine(string.Join(" ",times.Select(t=>t.ToString("0"))));
                }
                if(step==6){timerFrame.Stop();Console.WriteLine("Folder count="+dock.TestGlass.Count+" translucent="+dock.TestGlass.Faded);dock.TestGlass.Disable();dock.Close();return;}
                times.Clear();watch.Restart();
                if(args.Contains("direct"))dock.SizeFor(step%2==0);else dock.Surface.RaiseEvent(new System.Windows.Input.MouseEventArgs(System.Windows.Input.Mouse.PrimaryDevice,0){RoutedEvent=step%2==0?UIElement.MouseEnterEvent:UIElement.MouseLeaveEvent});
                step++;timerFrame.Interval=TimeSpan.FromMilliseconds(args.Contains("direct")?600:960);
            };
            timerFrame.Start();perf.Run(dock);return;
        }
        if(args.Contains("icon")){
            Directory.CreateDirectory("src");
            Icon();return;
        }
        var app=new Application{ShutdownMode=ShutdownMode.OnMainWindowClose};
        var prefs=new Prefs{EdgeAutoHide=false,GlassFolders=false};
        prefs.UseTestFile(Path.GetFullPath("ui-profile/preferences.txt"));
        if(args.Contains("en"))prefs.Language="en";
        if(args.Contains("light"))prefs.LightTheme=true;
        var d=new Dock(prefs);
        if(args.Contains("switch-test")||args.Contains("search-scroll")||args.Contains("apps")||args.Contains("drag")||args.Contains("player-test")){
            d.Loaded+=async (sender,e)=>{
                try{
                    if(args.Contains("switch-test"))await d.CheckWindowSwitch();
                    else if(args.Contains("search-scroll"))await d.CheckSearchScroll();
                    else if(args.Contains("drag"))await d.CheckDrag();
                    else if(args.Contains("player-test"))await d.CheckPlayer();
                    else await d.CheckApps();
                }
                catch(Exception error){Console.Error.WriteLine(error);Environment.ExitCode=3;}
                finally{d.Close();}
            };
            app.Run(d);return;
        }
        if(args.Contains("preview")){
            d.Loaded+=async (sender,e)=>{
                try{await d.CheckPreview();}
                catch(Exception error){Console.Error.WriteLine(error);Environment.ExitCode=3;}
                finally{d.Close();}
            };
            app.Run(d);return;
        }
        if(args.Contains("integration")){
            d.Loaded+=async (sender,e)=>{
                try{await d.CheckIntegration();}
                catch(Exception error){Console.Error.WriteLine(error);Environment.ExitCode=3;}
                finally{d.Close();}
            };
            app.Run(d);return;
        }
        if(args.Contains("island-layout-test")){
            d.Loaded+=async (sender,events)=>{
                try{
                    await System.Threading.Tasks.Task.Delay(700);
                    prefs.IslandOrder=new List<string>{"music","leading","apps","right"};
                    d.Build();d.Open("settings",true);
                    var menu=d.OwnedWindows.OfType<GlassWindow>().First();
                    void Verify(bool single){
                        d.UpdateLayout();
                        if(single ? !(d.Surface.Clip is RectangleGeometry) :
                            !(d.Surface.Clip is GeometryGroup group && group.Children.Count>=2))
                            throw new Exception("Glass contour mismatch");
                        if(prefs.UnifiedIslands!=single)throw new Exception("Layout flag");
                    }
                    void Pick(bool single){
                        menu.UpdateLayout();
                        var label=Art.L(single?"Один общий":"Раздельные");
                        var button=Desc<Button>(menu).Single(b=>System.Windows.Automation.AutomationProperties.GetName(b)==label);
                        var width=d.Width;
                        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                        Verify(single);
                        if(d.Width!=width)throw new Exception("Dock resized");
                        var saved=new Prefs();saved.UseTestFile(Path.GetFullPath("ui-profile/preferences.txt"));saved.Read();
                        if(saved.UnifiedIslands!=single||!prefs.IslandOrder.SequenceEqual(saved.IslandOrder))
                            throw new Exception("Layout persistence");
                        if(args.Contains("layout-preview")){
                            menu.UpdateLayout();
                            var mode=single?"unified":"separate";
                            File.WriteAllBytes(mode+".png",Png(d.Surface,(int)d.Width,(int)d.Height));
                            if(single)File.WriteAllBytes("layout-settings.png",Png(menu.Surface,416,336));
                        }
                        Console.WriteLine(label+" OK");
                    }
                    Verify(false);Pick(true);
                    foreach(var compact in new[]{true,false}){
                        prefs.AutoSize=false;prefs.Compact=compact;d.Build();Verify(true);
                    }
                    prefs.AutoSize=true;d.Build();Verify(true);
                    Pick(false);Pick(true);Pick(false);
                }catch(Exception e){Console.Error.WriteLine(e);Environment.ExitCode=3;}
                finally{d.Close();}
            };
            app.Run(d);return;
        }
        if(args.Contains("controls")){
            d.Loaded+=async (sender,events)=>{
                try{
                    await System.Threading.Tasks.Task.Delay(1600);
                    var displays=System.Windows.Forms.Screen.AllScreens.OrderByDescending(s=>s.Primary).ThenBy(s=>s.Bounds.Left).ToArray();
                    for(int index=0;index<displays.Length;index++){
                        prefs.Screen=index;
                        foreach(bool top in new[]{true,false})
                        foreach(bool compact in new[]{true,false}){
                            prefs.Top=top;prefs.AutoSize=false;prefs.Compact=compact;
                            d.Build();d.UpdateLayout();
                            await System.Threading.Tasks.Task.Delay(100);
                            var bounds=displays[index].WorkingArea;
                            Native.RectI rect;
                            if(!Native.GetWindowRect(new System.Windows.Interop.WindowInteropHelper(d).Handle,out rect)||
                                rect.l<bounds.Left||rect.r>bounds.Right||rect.t<bounds.Top||rect.b>bounds.Bottom)
                                throw new Exception("Dock crosses display "+index+" "+rect.l+" - "+rect.r);
                            Console.WriteLine("Display "+index+" top="+top+" compact="+compact+" width="+(rect.r-rect.l));
                        }
                    }
                    prefs.Screen=0;d.Build();
                    d.Open("settings",true);
                    void Click(string label,Func<Prefs,bool> expected){
                        var menu=d.OwnedWindows.OfType<GlassWindow>().First();
                        menu.UpdateLayout();
                        var button=Desc<Button>(menu).Last(b=>System.Windows.Automation.AutomationProperties.GetName(b)==Art.L(label));
                        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                        var saved=new Prefs();
                        saved.UseTestFile(Path.GetFullPath("ui-profile/preferences.txt"));
                        saved.Read();
                        if(!expected(prefs)||!expected(saved))throw new Exception("Control: "+label);
                        Console.WriteLine("OK "+label);
                    }
                    Click("Автозагрузка при входе в Windows",p=>!p.LaunchAtLogin);
                    Click("English",p=>p.Language=="en"&&!p.LaunchAtLogin);
                    Click("Автозагрузка при входе в Windows",p=>p.LaunchAtLogin);
                    Click("Светлая",p=>p.LightTheme);
                    Click("Русский",p=>p.Language=="ru");
                    Click("Тёмная",p=>!p.LightTheme);
                    Click("Сверху",p=>p.Top);
                    Click("Снизу",p=>!p.Top);
                    Click("Маленький",p=>!p.AutoSize&&p.Compact);
                    Click("Обычный",p=>!p.AutoSize&&!p.Compact);
                    Click("При наведении",p=>p.AutoSize);
                    foreach(var rate in new[]{120,180,60})Click(rate+" FPS",p=>p.FrameRate==rate&&Water.TargetFps==rate);
                    for(int k=0;k<3;k++){
                        Click(new[]{"Прозрачное","Среднее","Плотное"}[k],p=>p.GlassLevel==k);
                        Click(new[]{"Мягкая","Заметная","Яркая"}[k],p=>p.Brilliance==k);
                    }
                    Click("Панель задач",p=>!p.BarGlass);
                    Click("Пуск и поиск",p=>!p.StartGlass);
                    Click("Проводник",p=>!p.WindowsGlass);
                    Click("Окна Windows",p=>!p.AppsGlass);
                    Click("Скрывать подсказки Windows",p=>!p.HideExplorerTips);
                    Click("Музыкальный островок",p=>!p.MusicVisualizer);
                    Click("Островок ChatGPT",p=>!p.DotIsland);
                    Click("Датчики производительности",p=>!p.HardwareIsland);
                    Click("Уведомления и метки ярлыков",p=>!p.NotificationIsland);
                    Click("Безопасность Windows",p=>!p.SecurityIsland);
                    Click("Преломление в окнах Windows",p=>p.Optics);
                    Click("Блики и анимация",p=>!p.Motion);
                    Click("Преломление в окнах Windows",p=>p.Motion&&p.Optics&&p.WaterOn);
                    Click("Капли на рабочем столе",p=>p.DesktopWaves);
                    Click("Кисть и капли",p=>!p.WaterOn);
                    Click("Капли на рабочем столе",p=>p.DesktopWaves&&p.Motion&&p.WaterOn);
                    d.Open("quick",true);
                    var quick=d.OwnedWindows.OfType<GlassWindow>().First();
                    quick.UpdateLayout();
                    var sliders=Desc<GlassStepSlider>(quick).ToList();
                    if(sliders.Count!=2)throw new Exception("Missing sliders");
                    foreach(var slider in sliders){
                        var key=new System.Windows.Input.KeyEventArgs(System.Windows.Input.Keyboard.PrimaryDevice,
                            PresentationSource.FromVisual(slider),0,System.Windows.Input.Key.Left);
                        key.RoutedEvent=System.Windows.Input.Keyboard.KeyDownEvent;
                        slider.RaiseEvent(key);
                    }
                    if(prefs.GlassLevel!=1||prefs.Brilliance!=1)throw new Exception("Sliders");
                    Console.WriteLine("OK sliders");
                }catch(Exception error){Console.Error.WriteLine(error);Environment.ExitCode=3;}
                finally{d.Close();}
            };
            app.Run(d);return;
        }
        if(args.Contains("library-test")){
            d.Loaded+=async (sender,e)=>{
                try{
                    await System.Threading.Tasks.Task.Delay(2700);
                    string Name(Button b)=>System.Windows.Automation.AutomationProperties.GetName(b);
                    void Click(Button b)=>b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    var icon=Desc<Button>(d).First(b=>Name(b)==(Art.English?"App library":"Библиотека приложений"));
                    Click(icon);
                    await System.Threading.Tasks.Task.Delay(1300);
                    var p=d.OwnedWindows.OfType<GlassWindow>().First();
                    void Capture(string n){p.UpdateLayout();File.WriteAllBytes(n+".png",Png(p.Surface,(int)p.Width,(int)p.Height));}
                    Capture("library");
                    var buttons=Desc<Button>(p).ToList();
                    Console.WriteLine(String.Join(" / ",buttons.Select(Name)));
                    Click(buttons.First(b=>Name(b)==(Art.English?"Games":"Игры")||Name(b)==(Art.English?"Utilities":"Утилиты")));
                    await System.Threading.Tasks.Task.Delay(1100);
                    Capture("category");
                    var input=Desc<TextBox>(p).First();
                    input.Text="zz___no_app___zz";
                    p.UpdateLayout();
                    if(!Desc<TextBlock>(p).Any(t=>t.Text==Art.L("Ничего не найдено")))throw new Exception("Empty search");
                    input.Text="steam";p.UpdateLayout();
                    Console.WriteLine("Steam filter "+Desc<Button>(p).Count());
                    d.Open("wallpaper",true);
                    await System.Threading.Tasks.Task.Delay(500);
                    p=d.OwnedWindows.OfType<GlassWindow>().First();
                    Capture("wall");
                    for(int i=0;i<6;i++)if(KaplyaWallpapers.Preview(i).Width<1)throw new Exception("wallpaper");
                    Console.WriteLine("Library, filter, wallpapers OK");
                }catch(Exception ex){Console.Error.WriteLine(ex);Environment.ExitCode=3;}
                finally{d.Close();}
            };
            app.Run(d);return;
        }
        bool pages=args.Contains("pages");
        var steps=pages?new[]{"settings","calendar","home","overflow","search","quick","dot","hardware","notifications","tray","updates","library","wallpaper"}:new[]{"bar","settings","calendar","home","windows","search","compact","top","lens","mini","expanded","folded"};
        int i=0;
        var timer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(815)};
        timer.Tick+=(s,e)=>{
            try{
                if(i>=steps.Length){timer.Stop();d.Close();return;}
                string key=steps[i++];GlassWindow panel=d;
                if(pages){
                    d.Open(key,true);
                    panel=d.OwnedWindows.OfType<GlassWindow>().First();
                    panel.UpdateLayout();
                    if(!panel.IsVisible||panel.ActualWidth<=0||!Desc<Button>(panel).Any())throw new Exception("Empty "+key);
                    Console.WriteLine(key+" "+panel.ActualWidth+"x"+panel.ActualHeight);
                    if(key=="settings"||key=="quick"||key=="calendar"||key=="wallpaper"||key=="library")
                        File.WriteAllBytes(prefs.Language+"-"+key+".png",Png(panel.Surface,(int)panel.Width,(int)panel.Height));
                    if(Art.English && new[]{"settings","quick","calendar","updates","wallpaper"}.Contains(key)){
                        foreach(var t in Desc<TextBlock>(panel).Where(t=>t.Text!="Русский"&&System.Text.RegularExpressions.Regex.IsMatch(t.Text,"[а-яА-ЯёЁ]")))
                            Console.WriteLine("Check translation: "+t.Text);
                    }
                    return;
                }
                if(i>=2&&i<=6){if (key == "windows") key = "overflow"; d.Open(key,true);panel=d.OwnedWindows.OfType<GlassWindow>().First();}
                if(i==7){foreach(Window w in d.OwnedWindows.Cast<Window>().ToList())w.Close();prefs.AutoSize=false;prefs.Compact=true;d.Build();}
                if(i==8){prefs.Top=true;d.Build();}
                panel.UpdateLayout();
                if(key=="search"){
                    var field=Desc<TextBox>(panel).First();
                    field.Text="zzzzzzzzzzzzzzzzzzzzzzzzzzzz";
                    panel.UpdateLayout();
                    if(!Desc<TextBlock>(panel).Any(t=>t.Text=="Ничего не найдено"))throw new Exception("Search failed");
                    field.Text="";
                }
                if(key=="calendar"){
                    var button=Desc<Button>(panel).First(b=>b.ToolTip.ToString()=="5 мин");
                    button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));panel.UpdateLayout();
                    if(!Desc<TextBlock>(panel).Any(t=>t.Text.StartsWith("04:")||t.Text=="05:00"))throw new Exception("Timer failed");
                    Desc<Button>(panel).First(b=>b.ToolTip.ToString()=="Сброс").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));panel.UpdateLayout();
                }
                if(key=="lens"){
                    var b = Desc<Button>(d.Body).First(x => System.Windows.Automation.AutomationProperties.GetName(x) == "File Explorer" || System.Windows.Automation.AutomationProperties.GetName(x) == "Проводник");
                    Desc<LiquidLens>(d.Body).First().Flow(b.TranslatePoint(new Point(b.ActualWidth/2,0),d.Body).X,b.ActualWidth,false);
                    panel.UpdateLayout();
                }
                if(key=="lens"){prefs.AutoSize=true;prefs.Top=false;d.Build();d.Surface.RaiseEvent(new System.Windows.Input.MouseEventArgs(System.Windows.Input.Mouse.PrimaryDevice,0){RoutedEvent=UIElement.MouseLeaveEvent});}
                if(key=="mini"||key=="folded"){
                    if(Math.Abs(d.Factor-.57)>.05)throw new Exception("Shrink failed "+d.Factor);
                    if(key=="mini")d.Surface.RaiseEvent(new System.Windows.Input.MouseEventArgs(System.Windows.Input.Mouse.PrimaryDevice,0){RoutedEvent=UIElement.MouseEnterEvent});
                }
                if(key=="expanded"){
                    if(d.Factor!=1)throw new Exception("Expand failed");
                    d.Surface.RaiseEvent(new System.Windows.Input.MouseEventArgs(System.Windows.Input.Mouse.PrimaryDevice,0){RoutedEvent=UIElement.MouseLeaveEvent});
                }
                Console.WriteLine(key+" scale "+d.Factor+" "+panel.Width+"x"+panel.Height+" blur "+panel.Blur+" visible "+panel.IsVisible+" pos "+panel.Left+","+panel.Top);
                if(key!="windows"&&key!="overflow"&&key!="home"&&key!="search")File.WriteAllBytes(key+".png",Png(panel.Surface,(int)panel.Width,(int)panel.Height));
            }catch(Exception err){Console.Error.WriteLine(err);Environment.Exit(3);}
        };
        app.DispatcherUnhandledException+=(s,e)=>{Console.Error.WriteLine(e.Exception);Environment.Exit(2);};
        timer.Start();app.Run(d);
    }
}



partial class Dock {
    internal async System.Threading.Tasks.Task CheckIntegration(){
        Prefs Saved(){
            var copy=new Prefs();
            copy.UseTestFile(Path.GetFullPath("ui-profile/preferences.txt"));
            copy.Read();
            return copy;
        }
        pref.Top=true;
        pref.AutoSize=false;
        Build();
        for(int i=0;i<50&&!loadedBar;i++)await System.Threading.Tasks.Task.Delay(100);
        await System.Threading.Tasks.Task.Delay(900);
        UpdateLayout();
        if(pinTiles.Count<2)throw new Exception("Missing pins");
        var first=pinTiles[0];
        BeginPinVisual(first.Button,first.Pin);
        CommitPinOrder(1);
        EndPinVisual();
        Build();UpdateLayout();
        if(Saved().PinOrder[1]!=first.Pin.Path||pinTiles[1].Pin.Path!=first.Pin.Path)throw new Exception("Pin order");
        var imported=shortcuts.First(p=>visibleDockPins.Contains(p.Path));
        ToggleKaplyaPin(imported);
        if(!Saved().HiddenImports.Contains(imported.Path)||visibleDockPins.Contains(imported.Path))throw new Exception("Unpin");
        ToggleKaplyaPin(imported);
        if(Saved().HiddenImports.Contains(imported.Path)||!visibleDockPins.Contains(imported.Path))throw new Exception("Repin");
        Console.WriteLine("Pin order, unpin, repin OK");
        UpdateLayout();
        if(!MeasureIslandBounds())throw new Exception("Island layout");
        var moved=currentIslands[0].Id;
        restoreIslandClip=Surface.Clip;
        dragIsland=0;dropIsland=1;islandDragActive=true;
        FinishIslandDrag(true);
        UpdateLayout();
        if(Saved().IslandOrder[1]!=moved||currentIslands[1].Id!=moved)throw new Exception("Island order");
        Console.WriteLine("Island order OK");
        var dot=Check.Desc<Button>(Body).First(b=>System.Windows.Automation.AutomationProperties.GetName(b)==Art.L("Персональный помощник · два клика — чат Dot"));
        dot.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await System.Threading.Tasks.Task.Delay(850);
        if(page!="dot"||panel==null)throw new Exception("Dot single click");
        Dismiss();
        Console.WriteLine("Dot menu OK");
        Open("hardware");
        await System.Threading.Tasks.Task.Delay(1900);
        if(!hwBase.ram.HasValue||hwBase.ram>hwBase.total||hwBase.ram<=0)throw new Exception("RAM data");
        Console.WriteLine("Telemetry RAM="+hwBase.ram+" CPU="+hwBase.cpu+" GPU="+hwBase.gpu+" power="+hwSensors.watts+" temp="+hwSensors.ct);
        if(!hwSensors.watts.HasValue&&!hwDetails[0].Text.Contains("—"))throw new Exception("Missing sensor placeholder");
        if(Art.English&&hwHint.Text.Contains("датчик"))throw new Exception("Sensor language");
        Dismiss();
        var notificationState=await KaplyaNotifications.Read(false);
        Console.WriteLine("Notifications "+notificationState.Code+" identity "+KaplyaNotifications.HasIdentity());
        var snapshot=await System.Threading.Tasks.Task.Run(()=>MediaSessionAssist.ReadTrack());
        var pid=await System.Threading.Tasks.Task.Run(()=>MediaSessionAssist.TryAudioPid());
        if(pid!=0&&KaplyaPlaybackSource.OwnProcess(pid))throw new Exception("Loopback selected");
        Console.WriteLine("Audio process "+pid+" track present="+(snapshot!=null));
        var view=Check.Desc<MusicSpectrumView>(Body).First();
        OpenMusicVolume(view);
        await System.Threading.Tasks.Task.Delay(1700);
        if(musicAuxWindow==null)throw new Exception("Volume popup");
        var labels=Check.Desc<TextBlock>(musicAuxWindow).Select(t=>t.Text).ToList();
        if(snapshot!=null&&!String.IsNullOrEmpty(snapshot.Title)&&!labels.Contains(snapshot.Title))
            throw new Exception("Track label differs");
        if(!labels.Any(x=>x.EndsWith("%")))throw new Exception("Volume label");
        Console.WriteLine("Volume and metadata OK");
        CloseMusicAux();
    }
}
partial class Dock {
    internal async System.Threading.Tasks.Task CheckPreview(){
        var original=System.Windows.Forms.Cursor.Position;
        var process=System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(
            System.Reflection.Assembly.GetExecutingAssembly().Location,"sample-windows"){UseShellExecute=false,CreateNoWindow=true});
        void Move(FrameworkElement item){
            var pos=item.PointToScreen(new Point(item.ActualWidth/2,item.ActualHeight/2));
            System.Windows.Forms.Cursor.Position=new System.Drawing.Point((int)pos.X,(int)pos.Y);
        }
        void ClickPreview(TaskItem target,bool close=false){
            TextBlock title;
            if(appPreview==null||target.Pid!=process.Id||!appPreviewTitles.TryGetValue(target.Handle,out title))throw new Exception("Invalid preview target");
            var header=title.Parent as StackPanel;
            var card=header==null?null:header.Parent as StackPanel;
            if(card==null)throw new Exception("Preview card missing");
            if(close){Check.Desc<Button>(card).Single().RaiseEvent(new RoutedEventArgs(Button.ClickEvent));return;}
            Move(title);
            card.RaiseEvent(new System.Windows.Input.MouseButtonEventArgs(
                System.Windows.Input.Mouse.PrimaryDevice,0,System.Windows.Input.MouseButton.Left){
                    RoutedEvent=UIElement.PreviewMouseLeftButtonUpEvent});
        }
        try{
            pref.Top=true;pref.AutoSize=false;pref.Motion=true;
            await System.Threading.Tasks.Task.Delay(2500);
            var targets=tasks.Where(t=>t.Pid==process.Id).ToList();
            if(targets.Count!=2)throw new Exception("Sample window count "+targets.Count);
            var task=targets[0];
            var entry=new Entry(process.MainModule.FileName){Key=task.Key};
            pref.Pins.Add(entry);
            pref.PinOrder.Insert(0,entry.Path);
            Build();UpdateLayout();
            if(!taskButtons.ContainsKey(task.Handle)||!taskButtons.ContainsKey(targets[1].Handle)||!ReferenceEquals(taskButtons[task.Handle],taskButtons[targets[1].Handle]))throw new Exception("Running windows not grouped");
            Move(taskButtons[task.Handle]);
            await System.Threading.Tasks.Task.Delay(900);
            if(appPreview==null)throw new Exception("No preview. Pointer over button="+taskButtons[task.Handle].IsMouseOver+" blocked="+AppPreviewBlocked());
            if(!appPreviewTitles.ContainsKey(task.Handle)||!appPreviewTitles.ContainsKey(targets[1].Handle))throw new Exception("Both window previews missing");
            var hint=Check.Desc<TextBlock>(appPreview).First(x=>x.Text==Art.L("Миниатюра недоступна"));
            Console.WriteLine("DWM active="+!hint.IsVisible);
            Move(appPreview);
            await System.Threading.Tasks.Task.Delay(700);
            if(appPreview==null)throw new Exception("Preview lost on transfer");
            System.Windows.Forms.Cursor.Position=new System.Drawing.Point(300,500);
            await System.Threading.Tasks.Task.Delay(850);
            if(appPreview!=null)throw new Exception("Preview remained on leave");
            Native.ShowWindowAsync(task.Handle,6);
            await System.Threading.Tasks.Task.Delay(450);
            if(!Native.IsIconic(task.Handle))throw new Exception("Not minimized");
            Move(taskButtons[task.Handle]);
            await System.Threading.Tasks.Task.Delay(950);
            ClickPreview(task);
            await System.Threading.Tasks.Task.Delay(650);
            if(Native.IsIconic(task.Handle))throw new Exception("Preview restore");
            System.Windows.Forms.Cursor.Position=new System.Drawing.Point(300,500);
            await System.Threading.Tasks.Task.Delay(300);
            Move(taskButtons[task.Handle]);
            await System.Threading.Tasks.Task.Delay(850);
            if(appPreview==null)throw new Exception("Close preview missing");
            ClickPreview(task,true);
            await System.Threading.Tasks.Task.Delay(1200);
            if(Native.IsWindow(task.Handle)||!Native.IsWindow(targets[1].Handle))throw new Exception("WM_CLOSE isolation");
            Console.WriteLine("Preview hover, leave, minimized restore, targeted close OK");
            pref.EdgeAutoHide=true;
            Native.SetForegroundWindow(targets[1].Handle);
            foreach(bool top in new[]{true,false}){
                pref.Top=top;
                System.Windows.Forms.Cursor.Position=new System.Drawing.Point(320,480);
                Build();EdgeShowNow();
                await System.Threading.Tasks.Task.Delay(2400);
                if(IsVisible)throw new Exception("Hide failed top="+top+" cursor="+System.Windows.Forms.Cursor.Position+" busy="+edgeLastExternalBusy+" active test window="+(Native.GetForegroundWindow()==targets[1].Handle));
                var b=screen.Bounds;
                System.Windows.Forms.Cursor.Position=new System.Drawing.Point(b.Left+b.Width/2,top?b.Top:b.Bottom-1);
                await System.Threading.Tasks.Task.Delay(750);
                if(!IsVisible||edgeFraction>0)throw new Exception("Reveal failed top="+top);
                Console.WriteLine("Auto hide and edge reveal top="+top);
            }
        }finally{
            System.Windows.Forms.Cursor.Position=original;
            foreach(var target in Native.Windows().Where(x=>x.Pid==process.Id))
                AppPreviewPost(target.Handle,16,IntPtr.Zero,IntPtr.Zero);
            process.Dispose();
        }
    }
}
partial class Dock {
    internal async System.Threading.Tasks.Task CheckApps(){
        pref.Top=true;
        pref.AutoSize=false;
        Build();
        await System.Threading.Tasks.Task.Delay(1800);
        Open("search");
        var item=catalog.First(x=>x.Name=="Капля");
        var query=Check.Desc<TextBox>(panel).First();
        query.Text=item.Name;
        await System.Threading.Tasks.Task.Delay(1200);
        var result=Check.Desc<Button>(panel).First(b=>System.Windows.Automation.AutomationProperties.GetName(b)==item.Name);
        if(!Check.Desc<Image>(result).Any(im=>im.Source!=null))throw new Exception("Missing shortcut icon");
        Console.WriteLine("Start menu search and icon OK");
        Dismiss();
        UpdateLayout();
        var dot=Check.Desc<Button>(Body).First(b=>System.Windows.Automation.AutomationProperties.GetName(b)==Art.L("Персональный помощник · два клика — чат Dot"));
        Activate();
        await System.Threading.Tasks.Task.Delay(200);
        dot.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        dot.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await System.Threading.Tasks.Task.Delay(900);
        var fg=Native.GetForegroundWindow();
        int fgPid;
        AppPreviewPid(fg,out fgPid);
        Console.WriteLine("Dot foreground="+System.Diagnostics.Process.GetProcessById(fgPid).ProcessName+" active="+IsGptProcess(fgPid)+" dock="+IsActive+" menu="+page);
        var media=await System.Threading.Tasks.Task.Run(()=>MediaSessionAssist.ActiveId());
        var target=MatchMediaWindow(media,Native.Windows());
        if(target==null){Console.WriteLine("No matching visible media window");return;}
        if(!MediaSessionAssist.KnownPlayer(target.Pid))throw new Exception("Unrecognized player");
        bool minimized=Native.IsIconic(target.Handle);
        try{
            Native.ShowWindowAsync(target.Handle,6);
            await System.Threading.Tasks.Task.Delay(700);
            if(!Native.IsIconic(target.Handle))throw new Exception("Minimize player");
            Activate();
            await System.Threading.Tasks.Task.Delay(200);
            OpenPlayingMusic();
            await System.Threading.Tasks.Task.Delay(2300);
            if(Native.IsIconic(target.Handle))throw new Exception("Player still minimized");
            Console.WriteLine("Restored active player="+(Native.GetForegroundWindow()==target.Handle));
        }finally{
            if(minimized)Native.ShowWindowAsync(target.Handle,6);
            else if(Native.IsIconic(target.Handle))Native.ShowWindowAsync(target.Handle,9);
        }
    }
}

partial class Dock {
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    static extern IntPtr WindowFromPoint(System.Drawing.Point position);
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    static extern void mouse_event(uint flags,uint x,uint y,uint data,UIntPtr extra);

    internal async System.Threading.Tasks.Task CheckWindowSwitch(){
        var target=new Window{Width=240,Height=130,Title="Kaplya switch test"};
        target.Show();
        try{
            var hwnd=new System.Windows.Interop.WindowInteropHelper(target).Handle;
            var task=new TaskItem{Handle=hwnd};
            active=hwnd;Switch(task);
            await System.Threading.Tasks.Task.Delay(400);
            if(!Native.IsIconic(hwnd))throw new Exception("Minimize failed");
            Switch(task);
            await System.Threading.Tasks.Task.Delay(400);
            if(Native.IsIconic(hwnd)||Native.GetForegroundWindow()!=hwnd)throw new Exception("Restore failed");
            Console.WriteLine("Minimize and restore OK");
        }finally{target.Close();}
    }
    internal async System.Threading.Tasks.Task CheckSearchScroll(){
        await System.Threading.Tasks.Task.Delay(1600);
        catalog.Clear();
        for(int i=0;i<100;i++)catalog.Add(new Entry("row"+i+".exe"){Name="row"+i,Icon=Native.FileIcon(typeof(Check).Assembly.Location)});
        Open("search");
        var query=Check.Desc<TextBox>(panel).First();
        var scroll=Check.Desc<ScrollViewer>(panel).First(x=>x.Height==338);
        Func<string,bool> shown=name=>Check.Desc<Button>(panel).Any(b=>System.Windows.Automation.AutomationProperties.GetName(b)==name);
        await System.Threading.Tasks.Task.Delay(180);
        if(!shown("row0")||shown("row79"))throw new Exception("Initial search range");
        scroll.ScrollToEnd();
        await System.Threading.Tasks.Task.Delay(250);
        if(!shown("row79")||shown("row80"))throw new Exception("Last search range");
        query.Text="row31";
        await System.Threading.Tasks.Task.Delay(200);
        if(!shown("row31")||shown("row79")||scroll.VerticalOffset>0)throw new Exception("Stale search results");
        Console.WriteLine("search-scroll OK");
        Dismiss();
    }
    internal async System.Threading.Tasks.Task CheckDrag(){
        pref.Top=true;pref.AutoSize=false;
        Build();
        await System.Threading.Tasks.Task.Delay(2300);
        var initial=System.Windows.Forms.Cursor.Position;
        System.Drawing.Point Center(FrameworkElement element){
            var pt=element.PointToScreen(new Point(element.ActualWidth*.5,element.ActualHeight*.5));
            return new System.Drawing.Point((int)pt.X,(int)pt.Y);
        }
        async System.Threading.Tasks.Task Drag(FrameworkElement source,FrameworkElement destination,int hold){
            var a=Center(source);var b=Center(destination);
            if(hold>450)b.X+=(int)(destination.ActualWidth*.25);
            System.Windows.Forms.Cursor.Position=a;
            await System.Threading.Tasks.Task.Delay(130);
            if(WindowFromPoint(a)!=H||WindowFromPoint(b)!=H||System.Windows.Forms.Cursor.Position!=a)
                throw new Exception("Dock not exposed. Cursor on source="+(System.Windows.Forms.Cursor.Position==a)+" source visible="+(WindowFromPoint(a)==H)+" destination visible="+(WindowFromPoint(b)==H));
            await System.Threading.Tasks.Task.Run(()=>{
                mouse_event(2,0,0,0,UIntPtr.Zero);
                try{
                    System.Threading.Thread.Sleep(hold);
                    for(int i=1;i<=16;i++){
                        System.Windows.Forms.Cursor.Position=new System.Drawing.Point(a.X+(b.X-a.X)*i/16,a.Y+(b.Y-a.Y)*i/16);
                        System.Threading.Thread.Sleep(22);
                    }
                }finally{mouse_event(4,0,0,0,UIntPtr.Zero);}
            });
            await System.Threading.Tasks.Task.Delay(650);
            if(appPreview!=null)throw new Exception("Preview during drag");
        }
        try{
            var path=pinTiles[0].Pin.Path;
            await Drag(pinTiles[0].Button,pinTiles[1].Button,180);
            Console.WriteLine("Mouse shortcut reorder="+(pinTiles[1].Pin.Path==path));
            var dot=currentIslands.First(g=>g.Id=="dot");
            var music=currentIslands.First(g=>g.Id=="music");
            await Drag(dot.Items.First(),music.Items.First(),640);
            Console.WriteLine("Mouse island reorder="+(currentIslands.FindIndex(g=>g.Id=="dot")>currentIslands.FindIndex(g=>g.Id=="music")));
        }finally{System.Windows.Forms.Cursor.Position=initial;}
    }
    [System.Runtime.InteropServices.DllImport("user32.dll")]static extern bool IsZoomed(IntPtr hwnd);
    internal async System.Threading.Tasks.Task CheckPlayer(){
        await System.Threading.Tasks.Task.Delay(1800);
        var media=await System.Threading.Tasks.Task.Run(()=>MediaSessionAssist.ActiveId());
        if(String.IsNullOrEmpty(media)){
            // Reproduce the ID previously confirmed through GSMTC before the player terminated.
            media="ru.yandex.desktop.music";
            MediaSessionAssist.LastSourceId=media;
        }
        if(media!="ru.yandex.desktop.music")throw new Exception("Other player active");
        var target=MatchMediaWindow(media,Native.Windows());
        if(target==null||!MediaSessionAssist.KnownPlayer(target.Pid))throw new Exception("Player not visible");
        var exe=MusicProcessPath(target.Pid);
        if(!RecognizedMusic(System.IO.Path.GetFileNameWithoutExtension(exe)))throw new Exception("Unrecognized player");
        bool minimized=Native.IsIconic(target.Handle);
        bool maximized=IsZoomed(target.Handle);
        try{
            Native.ShowWindowAsync(target.Handle,3);
            await System.Threading.Tasks.Task.Delay(900);
            Console.WriteLine("Maximized="+IsZoomed(target.Handle));
            Native.ShowWindowAsync(target.Handle,9);
            await System.Threading.Tasks.Task.Delay(800);
            if(!ValidAppPreview(target))throw new Exception("Player changed");
            AppPreviewPost(target.Handle,16,IntPtr.Zero,IntPtr.Zero);
            await System.Threading.Tasks.Task.Delay(2200);
            var active=await System.Threading.Tasks.Task.Run(()=>MediaSessionAssist.ActiveId());
            Console.WriteLine("Playing in background="+(active==media)+" visible="+(MatchMediaWindow(media,Native.Windows())!=null));
            Activate();
            OpenPlayingMusic();
            await System.Threading.Tasks.Task.Delay(4200);
            var restored=MatchMediaWindow(media,Native.Windows());
            Console.WriteLine("Player reopened="+(restored!=null));
            if(restored!=null&&minimized)Native.ShowWindowAsync(restored.Handle,6);
            else if(restored!=null&&maximized)Native.ShowWindowAsync(restored.Handle,3);
        }finally{
            if(MatchMediaWindow(media,Native.Windows())==null)Run(exe);
        }
    }
}
