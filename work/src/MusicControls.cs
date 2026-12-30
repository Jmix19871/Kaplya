using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

// Control the same default multimedia output used by the spectrum.
// No audio files, microphone, network, or keyboard shortcuts are required.
internal sealed class KaplyaAudioDevice:IDisposable
{
    IEnum enumerator;
    IDevice device;
    public KaplyaAudioDevice(){
        try{
            enumerator=(IEnum)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")));
            Check(enumerator.GetDefaultAudioEndpoint(0,1,out device));
        }catch{Dispose();throw;}
    }
    public object Activate(Guid iid){
        object value;
        Check(device.Activate(ref iid,23,IntPtr.Zero,out value));
        return value;
    }
    public static void Check(int hr){if(hr<0)Marshal.ThrowExceptionForHR(hr);}
    public static void Release(object o){if(o!=null&&Marshal.IsComObject(o))Marshal.ReleaseComObject(o);}
    public void Dispose(){Release(device);device=null;Release(enumerator);enumerator=null;}
    [ComImport,Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]class Enumerator{}
    [ComImport,Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IEnum{
        [PreserveSig]int EnumAudioEndpoints(int flow,uint state,out IntPtr collection);
        [PreserveSig]int GetDefaultAudioEndpoint(int flow,int role,out IDevice endpoint);
    }
    [ComImport,Guid("D666063F-1587-4E43-81F1-B948E807363F"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IDevice{
        [PreserveSig]int Activate(ref Guid iid,uint clsctx,IntPtr activation,[MarshalAs(UnmanagedType.IUnknown)]out object obj);
    }
}

internal sealed class KaplyaVolume:IDisposable
{
    KaplyaAudioDevice dev;
    IVolume volume;
    public KaplyaVolume(){
        try{dev=new KaplyaAudioDevice();volume=(IVolume)dev.Activate(typeof(IVolume).GUID);}
        catch{Dispose();throw;}
    }
    public double Read(){float value;KaplyaAudioDevice.Check(volume.GetMasterVolumeLevelScalar(out value));return value;}
    public void Set(double v){Guid context=Guid.Empty;KaplyaAudioDevice.Check(volume.SetMasterVolumeLevelScalar((float)Math.Max(0,Math.Min(1,v)),ref context));}
    public void Dispose(){KaplyaAudioDevice.Release(volume);volume=null;if(dev!=null)dev.Dispose();dev=null;}
    [ComImport,Guid("5CDF2C82-841E-4546-9722-0CF74078229A"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IVolume{
        [PreserveSig]int RegisterControlChangeNotify(IntPtr callback);
        [PreserveSig]int UnregisterControlChangeNotify(IntPtr callback);
        [PreserveSig]int GetChannelCount(out uint count);
        [PreserveSig]int SetMasterVolumeLevel(float value,ref Guid context);
        [PreserveSig]int SetMasterVolumeLevelScalar(float value,ref Guid context);
        [PreserveSig]int GetMasterVolumeLevel(out float value);
        [PreserveSig]int GetMasterVolumeLevelScalar(out float value);
    }
}

internal sealed class KaplyaVolumeTrack:FrameworkElement
{
    double value;
    public event Action<double> Changed;
    public bool Dragging{get{return IsMouseCaptured;}}
    readonly Brush track=Art.B(Art.LightTheme&&!SystemParameters.HighContrast?"7552758B":"55E8F8FF"),
        fill=Art.LightTheme&&!SystemParameters.HighContrast?Art.Grad(0,"2076A6","6948BD"):Art.Grad(0,"91D8FF","D8FCFF"),
        thumb=Art.TextB("FFFFFF");
    public KaplyaVolumeTrack(){
        Width=174;Height=36;Focusable=true;Cursor=Cursors.Hand;
        System.Windows.Automation.AutomationProperties.SetName(this,Art.L("Громкость Windows"));
    }
    public void Update(double v){value=Math.Max(0,Math.Min(1,v));InvalidateVisual();}
    void Set(double v){
        Update(v);
        var changed=Changed;
        if(changed!=null)changed(value);
    }
    void PointSet(Point p){Set((p.X-7)/Math.Max(1,ActualWidth-14));}
    protected override void OnRender(DrawingContext dc){
        base.OnRender(dc);
        double y=ActualHeight/2,w=Math.Max(1,ActualWidth-14),x=7;
        dc.DrawRectangle(Brushes.Transparent,null,new Rect(0,0,ActualWidth,ActualHeight));
        dc.DrawRoundedRectangle(track,null,new Rect(x,y-3.5,w,7),3.5,3.5);
        if(value>0)dc.DrawRoundedRectangle(fill,null,new Rect(x,y-3.5,w*value,7),3.5,3.5);
        dc.DrawEllipse(thumb,null,new Point(x+w*value,y),6,6);
    }
    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e){Focus();CaptureMouse();PointSet(e.GetPosition(this));e.Handled=true;}
    protected override void OnMouseMove(MouseEventArgs e){if(IsMouseCaptured&&e.LeftButton==MouseButtonState.Pressed){PointSet(e.GetPosition(this));e.Handled=true;}}
    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e){if(IsMouseCaptured){PointSet(e.GetPosition(this));ReleaseMouseCapture();}e.Handled=true;}
    protected override void OnKeyDown(KeyEventArgs e){
        if(e.Key==Key.Left||e.Key==Key.Down){Set(value-.05);e.Handled=true;}
        else if(e.Key==Key.Right||e.Key==Key.Up){Set(value+.05);e.Handled=true;}
    }
}

// Progress and position use separate state. Preview the mouse position only
// while dragging; a single actual WinRT seek is sent on release (or keyboard).
internal sealed class KaplyaSeekTrack:FrameworkElement
{
    double value,preview,minimum,maximum;
    // Keep keyboard focus while awaiting WinRT. Disabling a focused WPF
    // control can move focus to another slider in the popup.
    internal bool Pending { get; set; }
    bool dragging;
    public event Action Started;
    public event Action<double> Previewed,Committed;
    public event Action Cancelled;
    public bool Dragging{get{return dragging;}}
    readonly Brush track=Art.B(Art.LightTheme?"5A52758B":"55E8F8FF"),fill=Art.Grad(0,Art.LightTheme?"2076A6":"8DE9FF",Art.LightTheme?"6948BD":"BBA7FF"),thumb=Art.B("FFFFFF");
    public KaplyaSeekTrack(double width){
        Width=width;Height=23;Focusable=true;IsEnabled=false;Cursor=Cursors.Hand;
        System.Windows.Automation.AutomationProperties.SetName(this,Art.English?"Track position":"Позиция воспроизведения");
        ToolTipService.SetShowOnDisabled(this,true);
        IsEnabledChanged+=(s,e)=>InvalidateVisual();
    }
    static double Unit(double n){return Math.Max(0,Math.Min(1,n));}
    public void Update(double ratio,double min,double max){
        value=Unit(ratio);minimum=Unit(min);maximum=Math.Max(minimum,Unit(max));InvalidateVisual();
    }
    double Clamp(double n){return Math.Max(minimum,Math.Min(maximum,n));}
    void SetPreview(Point p){
        preview=Clamp((p.X-7)/Math.Max(1,ActualWidth-14));
        InvalidateVisual();var changed=Previewed;if(changed!=null)changed(preview);
    }
    public void Cancel(){
        if(!dragging)return;
        dragging=false;if(IsMouseCaptured)ReleaseMouseCapture();InvalidateVisual();
        var notice=Cancelled;if(notice!=null)notice();
    }
    protected override void OnRender(DrawingContext dc){
        base.OnRender(dc);
        double y=ActualHeight/2,w=Math.Max(1,ActualWidth-14),x=7,ratio=dragging?preview:value;
        dc.DrawRectangle(Brushes.Transparent,null,new Rect(0,0,ActualWidth,ActualHeight));
        dc.DrawRoundedRectangle(track,null,new Rect(x,y-2.5,w,5),2.5,2.5);
        if(ratio>0)dc.DrawRoundedRectangle(fill,null,new Rect(x,y-2.5,w*ratio,5),2.5,2.5);
        if(IsEnabled){
            dc.DrawEllipse(Art.B(Art.LightTheme?"83345175":"80283C59"),null,new Point(x+w*ratio,y),7.5,7.5);
            dc.DrawEllipse(thumb,null,new Point(x+w*ratio,y),5.5,5.5);
        }
    }
    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e){
        if(Pending||!IsEnabled||dragging)return;
        Focus();if(!CaptureMouse())return;dragging=true;
        var started=Started;if(started!=null)started();
        SetPreview(e.GetPosition(this));e.Handled=true;
    }
    protected override void OnMouseMove(MouseEventArgs e){
        if(dragging&&IsMouseCaptured&&e.LeftButton==MouseButtonState.Pressed){SetPreview(e.GetPosition(this));e.Handled=true;}
    }
    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e){
        if(!dragging)return;
        SetPreview(e.GetPosition(this));double target=preview;
        dragging=false;if(IsMouseCaptured)ReleaseMouseCapture();InvalidateVisual();e.Handled=true;
        var commit=Committed;if(commit!=null)commit(target);
    }
    protected override void OnLostMouseCapture(MouseEventArgs e){base.OnLostMouseCapture(e);Cancel();}
    protected override void OnKeyDown(KeyEventArgs e){
        if(Pending||!IsEnabled||dragging)return;
        double target=value;
        if(e.Key==Key.Left||e.Key==Key.Down)target-=.025;
        else if(e.Key==Key.Right||e.Key==Key.Up)target+=.025;
        else if(e.Key==Key.Home)target=minimum;
        else if(e.Key==Key.End)target=maximum;
        else return;
        var started=Started;if(started!=null)started();
        e.Handled=true;var commit=Committed;if(commit!=null)commit(Clamp(target));
    }
}

internal static class KaplyaPlaybackSource
{
    sealed class Candidate{
        public int Pid;
        public object Control;
        public IMeter Meter;
        public double Peak;
    }
    // Get the active, loudest non-system playback session over a few samples.
    // This is best-effort if multiple different apps produce audio at once.
    public static bool OwnProcess(int pid){
        if(pid<=0)return true;
        try{
            using(var self=Process.GetCurrentProcess())if(self.Id==pid)return true;
            using(var p=Process.GetProcessById(pid)){
                if(String.Equals(p.ProcessName,"Kaplya",StringComparison.OrdinalIgnoreCase))return true;
                string exe=null;try{exe=p.MainModule.FileName;}catch{}
                if(!String.IsNullOrEmpty(exe)&&String.Equals(System.IO.Path.GetFileName(exe),"Kaplya.exe",StringComparison.OrdinalIgnoreCase))return true;
            }
        }catch{return true;}
        return false;
    }

    public static int FindPlayingPid(){
        using(var dev=new KaplyaAudioDevice()){
            IManager manager=null;ISessionEnum sessions=null;
            var candidates=new List<Candidate>();
            try{
                manager=(IManager)dev.Activate(typeof(IManager).GUID);
                KaplyaAudioDevice.Check(manager.GetSessionEnumerator(out sessions));
                int count;KaplyaAudioDevice.Check(sessions.GetCount(out count));
                for(int i=0;i<Math.Min(count,128);i++){
                    object obj=null;
                    try{
                        if(sessions.GetSession(i,out obj)<0||obj==null)continue;
                        var control=obj as ISession2;
                        int state;uint pid;
                        if(control==null||control.GetState(out state)<0||state!=1||control.IsSystemSoundsSession()==0||control.GetProcessId(out pid)<0||pid==0||OwnProcess((int)pid))continue;
                        candidates.Add(new Candidate{Pid=(int)pid,Control=obj,Meter=obj as IMeter});
                        obj=null;
                    }catch{}finally{KaplyaAudioDevice.Release(obj);}
                }
                for(int n=0;n<4;n++){
                    foreach(var c in candidates){
                        try{
                            float peak;
                            if(c.Meter!=null&&c.Meter.GetPeakValue(out peak)>=0&&!Single.IsNaN(peak))
                                c.Peak=Math.Max(c.Peak,peak);
                        }catch{}
                    }
                    if(n<3)Thread.Sleep(45);
                }
                var knownAudible=candidates.Where(c=>c.Peak>.0002&&MediaSessionAssist.KnownPlayer(c.Pid)).OrderByDescending(c=>c.Peak).FirstOrDefault();
                if(knownAudible!=null)return knownAudible.Pid;
                var best=candidates.OrderByDescending(c=>c.Peak).FirstOrDefault();
                if(best!=null&&best.Peak>.001)return best.Pid;
                var media=candidates.Where(c=>MediaSessionAssist.KnownPlayer(c.Pid)).Select(c=>c.Pid).Distinct().ToArray();
                if(media.Length==1)return media[0];
                return candidates.Select(c=>c.Pid).Distinct().Count()==1?candidates[0].Pid:0;
            }finally{
                foreach(var c in candidates)KaplyaAudioDevice.Release(c.Control);
                KaplyaAudioDevice.Release(sessions);KaplyaAudioDevice.Release(manager);
            }
        }
    }
    public static int[] RelatedProcesses(int pid){
        if(OwnProcess(pid))return new int[0];
        var list=new List<int>{pid};
        try{
            string name;
            using(var p=Process.GetProcessById(pid))name=p.ProcessName;
            foreach(var p in Process.GetProcessesByName(name)){
                try{if(p.Id!=pid&&p.MainWindowHandle!=IntPtr.Zero)list.Add(p.Id);}catch{}finally{p.Dispose();}
            }
        }catch{}
        return list.Distinct().ToArray();
    }
    [ComImport,Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IManager{
        [PreserveSig]int GetAudioSessionControl(IntPtr guid,uint flags,out IntPtr control);
        [PreserveSig]int GetSimpleAudioVolume(IntPtr guid,uint flags,out IntPtr volume);
        [PreserveSig]int GetSessionEnumerator(out ISessionEnum sessions);
    }
    [ComImport,Guid("E2F5BB11-0570-40CA-ACDD-3AA01277DEE8"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface ISessionEnum{
        [PreserveSig]int GetCount(out int count);
        [PreserveSig]int GetSession(int index,[MarshalAs(UnmanagedType.IUnknown)]out object session);
    }
    [ComImport,Guid("BFB7FF88-7239-4FC9-8FA2-07C950BE9C6D"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface ISession2{
        [PreserveSig]int GetState(out int state);
        [PreserveSig]int GetDisplayName(out IntPtr name);
        [PreserveSig]int SetDisplayName(IntPtr name,IntPtr context);
        [PreserveSig]int GetIconPath(out IntPtr path);
        [PreserveSig]int SetIconPath(IntPtr path,IntPtr context);
        [PreserveSig]int GetGroupingParam(out Guid group);
        [PreserveSig]int SetGroupingParam(ref Guid group,IntPtr context);
        [PreserveSig]int RegisterAudioSessionNotification(IntPtr notification);
        [PreserveSig]int UnregisterAudioSessionNotification(IntPtr notification);
        [PreserveSig]int GetSessionIdentifier(out IntPtr id);
        [PreserveSig]int GetSessionInstanceIdentifier(out IntPtr id);
        [PreserveSig]int GetProcessId(out uint pid);
        [PreserveSig]int IsSystemSoundsSession();
    }
    [ComImport,Guid("C02216F6-8C67-4B5B-9D00-D008E73E0064"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMeter{[PreserveSig]int GetPeakValue(out float peak);}
}

partial class Dock
{
    bool openingMusicApp;
    GlassWindow musicAuxWindow;
    void CloseMusicAux(){
        if(musicAuxWindow!=null){var old=musicAuxWindow;musicAuxWindow=null;pinMenuOpen=false;old.Close();}
    }
    void OpenMusicVolume(MusicSpectrumView view){
        if(closing)return;
        CloseMusicAux();
        KaplyaVolume volume=null;
        GlassWindow popup=null;
        DispatcherTimer poll=null,infoPoll=null;
        try{
            volume=new KaplyaVolume();
            double initial=volume.Read();
            double w=352,h=178;
            popup=new GlassWindow(false,pref.Shade){Owner=this,ShowActivated=true,Waves=pref.WaterOn};
            var menu=popup;
            menu.Title=Art.L("Капля · Сейчас играет");
            menu.Configure(w,h,25,pref.Shade,pref.Motion);
            var row=Art.Row();row.HorizontalAlignment=HorizontalAlignment.Center;
            var icon=Art.Glyph("\uE767",20,"E2FAFF");icon.Margin=new Thickness(0,0,9,0);
            row.Children.Add(icon);
            var track=new KaplyaVolumeTrack();track.Update(initial);row.Children.Add(track);
            var percent=Art.Txt(Math.Round(initial*100)+"%",14,"FFFFFF",true);percent.Width=42;
            percent.Margin=new Thickness(9,0,0,0);row.Children.Add(percent);
            var layout=new StackPanel{Width=w-32,VerticalAlignment=VerticalAlignment.Center};
            var trackTitle=Art.Txt(Art.L("Сейчас играет"),17,"F6FCFF",true);trackTitle.TextTrimming=TextTrimming.CharacterEllipsis;
            var trackArtist=Art.Txt("—",12,"D2E8F7");trackArtist.TextTrimming=TextTrimming.CharacterEllipsis;trackArtist.Margin=new Thickness(0,3,0,8);
            layout.Children.Add(trackTitle);layout.Children.Add(trackArtist);
            var seekTrack=new KaplyaSeekTrack(w-32);layout.Children.Add(seekTrack);
            var timestamps=new Grid{Margin=new Thickness(0,4,0,7)};
            var nowText=Art.Txt("—",11,"D2E8F7");nowText.HorizontalAlignment=HorizontalAlignment.Left;timestamps.Children.Add(nowText);
            var totalText=Art.Txt("—",11,"D2E8F7");totalText.HorizontalAlignment=HorizontalAlignment.Right;timestamps.Children.Add(totalText);layout.Children.Add(timestamps);
            layout.Children.Add(row);menu.Body.Children.Add(layout);
            bool infoBusy=false,infoClosed=false,seekBusy=false;
            int timelineRevision=0;
            MediaSessionAssist.TrackSnapshot latest=null,dragSnapshot=null;
            Func<TimeSpan?,string> timeText=t=>{
                if(!t.HasValue)return "—";
                var v=t.Value;
                return v.TotalHours>=1?((int)v.TotalHours)+":"+v.Minutes.ToString("00")+":"+v.Seconds.ToString("00"):((int)v.TotalMinutes)+":"+v.Seconds.ToString("00");
            };
            Func<MediaSessionAssist.TrackSnapshot,double> ratioOf=snapshot=>snapshot!=null&&snapshot.Duration.HasValue&&snapshot.Duration.Value.TotalSeconds>0&&snapshot.Position.HasValue?snapshot.Position.Value.TotalSeconds/snapshot.Duration.Value.TotalSeconds:0;
            Action<MediaSessionAssist.TrackSnapshot> showPosition=snapshot=>{
                bool enabled=snapshot!=null&&snapshot.CanSeek;
                double min=enabled?snapshot.MinSeek.Value.TotalSeconds/snapshot.Duration.Value.TotalSeconds:0;
                double max=enabled?snapshot.MaxSeek.Value.TotalSeconds/snapshot.Duration.Value.TotalSeconds:1;
                seekTrack.Update(ratioOf(snapshot),min,max);
                if(!seekTrack.Dragging){
                    seekTrack.IsEnabled=enabled;
                    seekTrack.ToolTip=enabled?(Art.English?"Seek in track":"Перемотка трека"):(Art.English?"Seeking is unavailable for this player or track":"Перемотка недоступна для этого плеера или трека");
                    nowText.Text=timeText(snapshot==null?(TimeSpan?)null:snapshot.Position);
                }
                totalText.Text=timeText(snapshot==null?(TimeSpan?)null:snapshot.Duration);
            };
            Action refreshInfo=async ()=>{
                if(infoBusy||infoClosed||seekBusy)return;infoBusy=true;
                int revision=timelineRevision;
                try{
                    var snapshot=await System.Threading.Tasks.Task.Run(()=>MediaSessionAssist.ReadTrack());
                    if(infoClosed||revision!=timelineRevision||seekBusy)return;
                    latest=snapshot;
                    if(seekTrack.Dragging&&(dragSnapshot==null||snapshot==null||!snapshot.CanSeek||!dragSnapshot.SameTrack(snapshot)||dragSnapshot.MinSeek!=snapshot.MinSeek||dragSnapshot.MaxSeek!=snapshot.MaxSeek))seekTrack.Cancel();
                    trackTitle.Text=snapshot==null||String.IsNullOrWhiteSpace(snapshot.Title)?Art.L("Название недоступно"):snapshot.Title;
                    trackArtist.Text=snapshot==null||String.IsNullOrWhiteSpace(snapshot.Artist)?Art.L("Исполнитель недоступен"):snapshot.Artist;
                    showPosition(snapshot);
                }catch{if(!infoClosed&&revision==timelineRevision){latest=null;seekTrack.Cancel();showPosition(null);}}
                finally{infoBusy=false;}
            };
            seekTrack.Started+=()=>dragSnapshot=latest;
            seekTrack.Previewed+=fraction=>{
                if(dragSnapshot!=null&&dragSnapshot.Duration.HasValue)nowText.Text=timeText(TimeSpan.FromSeconds(fraction*dragSnapshot.Duration.Value.TotalSeconds));
            };
            seekTrack.Cancelled+=()=>{dragSnapshot=null;if(!infoClosed)showPosition(latest);};
            seekTrack.Committed+=async fraction=>{
                var expected=dragSnapshot;dragSnapshot=null;
                if(infoClosed||seekBusy||expected==null||!expected.CanSeek||latest==null||!expected.SameTrack(latest)){if(!infoClosed)showPosition(latest);return;}
                seekTrack.Pending=seekBusy=true;++timelineRevision;
                // Restore the last real position while the player handles the request.
                showPosition(latest);
                bool accepted=false;
                try{
                    double seconds=fraction*expected.Duration.Value.TotalSeconds;
                    accepted=await System.Threading.Tasks.Task.Run(()=>MediaSessionAssist.TrySeek(expected,seconds));
                }catch{}finally{seekTrack.Pending=seekBusy=false;}
                if(infoClosed)return;
                showPosition(latest);
                refreshInfo();
                if(!accepted)seekTrack.ToolTip=Art.English?"The player did not accept the seek request":"Плеер не подтвердил перемотку";
            };
            infoPoll=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(1200)};
            infoPoll.Tick+=(s,e)=>refreshInfo();
            menu.Closed+=(s,e)=>{infoClosed=true;++timelineRevision;seekTrack.Cancel();infoPoll.Stop();};
            var endpoint=volume;
            track.Changed+=v=>{
                try{endpoint.Set(v);percent.Text=Math.Round(v*100)+"%";}
                catch(Exception e){Debug.WriteLine(e.Message);percent.Text="—";track.IsEnabled=false;}
            };
            poll=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(400)};
            poll.Tick+=(s,e)=>{if(!track.Dragging){try{double v=endpoint.Read();track.Update(v);percent.Text=Math.Round(v*100)+"%";}catch{track.IsEnabled=false;percent.Text="—";}}};

            Point a=view.PointToScreen(new Point(0,0)),b=view.PointToScreen(new Point(view.ActualWidth,view.ActualHeight));
            var work=System.Windows.Forms.Screen.FromPoint(new System.Drawing.Point((int)a.X,(int)a.Y)).WorkingArea;
            double scale=Scale>0?Scale:1;
            menu.Left=Math.Max(work.Left/scale+6,Math.Min(work.Right/scale-w-6,(a.X+b.X)/(2*scale)-w/2));
            menu.Top=Math.Max(work.Top/scale+6,Math.Min(work.Bottom/scale-h-6,pref.Top?b.Y/scale+8:a.Y/scale-h-8));

            var zoom=new ScaleTransform(pref.Motion?.36:1,pref.Motion?.36:1);
            menu.Surface.RenderTransformOrigin=new Point(.5,pref.Top?0:1);
            menu.Surface.RenderTransform=zoom;
            menu.PreviewKeyDown+=(s,e)=>{if(e.Key==Key.Escape){e.Handled=true;menu.Close();}};
            menu.Deactivated+=(s,e)=>{if(musicAuxWindow==menu)menu.Dispatcher.BeginInvoke(new Action(()=>{
                if(musicAuxWindow==menu&&!menu.IsActive)menu.Close();
            }));};
            var timer=poll;
            menu.Closed+=(s,e)=>{
                timer.Stop();endpoint.Dispose();
                if(musicAuxWindow==menu){musicAuxWindow=null;pinMenuOpen=false;Later();}
            };
            musicAuxWindow=menu;pinMenuOpen=true;
            Dismiss();
            menu.Show();menu.Activate();
            Art.Anim(zoom,ScaleTransform.ScaleXProperty,1,220,pref.Motion);
            Art.Anim(zoom,ScaleTransform.ScaleYProperty,1,220,pref.Motion);
            poll.Start();infoPoll.Start();refreshInfo();
        }catch(Exception err){
            if(poll!=null)poll.Stop();if(infoPoll!=null)infoPoll.Stop();
            if(musicAuxWindow==popup){musicAuxWindow=null;pinMenuOpen=false;}
            if(popup!=null&&popup.IsVisible)popup.Close();
            if(volume!=null)volume.Dispose();
            MessageBox.Show(Art.L("Не удалось открыть громкость. ")+err.Message,"Капля");
        }
    }
    // A player may keep its media session alive after hiding its main window.
    // Activate the registered app or exact known player executable; never guess a URL
    // or force a process to exit, so the current track can continue uninterrupted.
    [DllImport("user32.dll",EntryPoint="EnumWindows")]static extern bool MediaEnumWindows(MediaWindowCallback callback,IntPtr state);
    delegate bool MediaWindowCallback(IntPtr hwnd,IntPtr state);
    [DllImport("user32.dll",EntryPoint="GetWindowThreadProcessId")]static extern uint MediaWindowPid(IntPtr hwnd,out int pid);
    [DllImport("user32.dll",EntryPoint="GetWindow")]static extern IntPtr MediaOwner(IntPtr hwnd,uint kind);
    [DllImport("user32.dll",EntryPoint="IsWindowVisible")]static extern bool MediaVisible(IntPtr hwnd);
    [DllImport("user32.dll",EntryPoint="GetWindowTextLengthW")]static extern int MediaTitleLength(IntPtr hwnd);
    [DllImport("user32.dll",EntryPoint="GetWindowLongW")]static extern int MediaWindowStyle(IntPtr hwnd,int index);
    static string MusicProcessPath(int pid){
        try{using(var p=Process.GetProcessById(pid))return p.MainModule.FileName;}catch{return null;}
    }
    static string MusicNameKey(string s){
        if(String.IsNullOrWhiteSpace(s))return "";
        if(s.EndsWith(".exe",StringComparison.OrdinalIgnoreCase))s=s.Substring(0,s.Length-4);
        return new string(s.Where(Char.IsLetterOrDigit).Select(Char.ToLowerInvariant).ToArray());
    }
    static bool RecognizedMusic(string value){
        string n=MusicNameKey(value);
        return new[]{"yandexmusic","яндексмузыка","spotify","aimp","foobar2000","vlc","itunes","applemusic","winamp","musicbee","microsoftmedia","tidal","deezer"}.Any(x=>n==x||n.StartsWith(x,StringComparison.Ordinal));
    }
    IntPtr HiddenMediaWindow(string mediaId,int pid,string exe){
        if(pid<=0||String.IsNullOrEmpty(exe))return IntPtr.Zero;
        string name=System.IO.Path.GetFileNameWithoutExtension(exe);
        if(!RecognizedMusic(name)&&!MediaSessionAssist.Matches(mediaId,BarShortcuts.ProcessKey(pid)))return IntPtr.Zero;
        var ids=new HashSet<int>{pid};
        foreach(var process in Process.GetProcessesByName(name)){
            try{if(String.Equals(MusicProcessPath(process.Id),exe,StringComparison.OrdinalIgnoreCase))ids.Add(process.Id);}
            catch{}finally{process.Dispose();}
        }
        IntPtr result=IntPtr.Zero;
        MediaEnumWindows((hwnd,state)=>{
            int ownerPid;MediaWindowPid(hwnd,out ownerPid);
            if(!ids.Contains(ownerPid)||MediaVisible(hwnd)||MediaOwner(hwnd,4)!=IntPtr.Zero||MediaTitleLength(hwnd)<1||(MediaWindowStyle(hwnd,-20)&0x80)!=0)return true;
            result=hwnd;return false;
        },IntPtr.Zero);
        return result;
    }
    static object MediaShellCall(object obj,string method,object[] args){
        return obj.GetType().InvokeMember(method,System.Reflection.BindingFlags.InvokeMethod,null,obj,args);
    }
    static object MediaShellProperty(object obj,string prop){
        return obj.GetType().InvokeMember(prop,System.Reflection.BindingFlags.GetProperty,null,obj,null);
    }
    static void ReleaseMediaShell(object obj){if(obj!=null&&Marshal.IsComObject(obj))try{Marshal.ReleaseComObject(obj);}catch{}}
    // Ask Explorer for an actually registered Start-menu app. The registered ID can
    // belong to an ordinary desktop/Electron app, not just a Store package.
    static bool ActivateRegisteredMedia(string mediaId,string key,string exe){
        object shell=null,folder=null,items=null,chosen=null;
        try{
            shell=Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application"));
            folder=MediaShellCall(shell,"NameSpace",new object[]{"shell:AppsFolder"});
            if(folder==null)return false;
            items=MediaShellCall(folder,"Items",new object[0]);
            var entries=items as System.Collections.IEnumerable;
            if(entries==null)return false;
            string name=String.IsNullOrEmpty(exe)?"":System.IO.Path.GetFileNameWithoutExtension(exe);
            int best=0;bool ambiguous=false;
            foreach(object item in entries){
                bool keep=false;
                try{
                    string path=Convert.ToString(MediaShellProperty(item,"Path"));
                    string label=Convert.ToString(MediaShellProperty(item,"Name"));
                    if(String.IsNullOrWhiteSpace(path))continue;
                    string id=path.Substring(path.LastIndexOf('\\')+1);
                    int score=0;
                    if(!String.IsNullOrWhiteSpace(mediaId)&&(String.Equals(id,mediaId,StringComparison.OrdinalIgnoreCase)||String.Equals(path,mediaId,StringComparison.OrdinalIgnoreCase)))score=3;
                    else if(!String.IsNullOrWhiteSpace(key)&&String.Equals(id,key,StringComparison.OrdinalIgnoreCase))score=2;
                    else if(RecognizedMusic(name)&&MusicNameKey(label)==MusicNameKey(name))score=1;
                    if(score>best){
                        ReleaseMediaShell(chosen);chosen=item;keep=true;best=score;ambiguous=false;
                    }else if(score!=0&&score==best)ambiguous=true;
                }catch{}finally{if(!keep)ReleaseMediaShell(item);}
            }
            if(chosen==null||ambiguous)return false;
            MediaShellCall(chosen,"InvokeVerb",new object[]{"open"});
            return true;
        }catch{return false;}
        finally{ReleaseMediaShell(chosen);ReleaseMediaShell(items);ReleaseMediaShell(folder);ReleaseMediaShell(shell);}
    }
    bool ReopenBackgroundMedia(string mediaId,int pid){
        string key=pid>0?BarShortcuts.ProcessKey(pid):"";
        string exe=pid>0?MusicProcessPath(pid):null;
        string name=String.IsNullOrEmpty(exe)?"":System.IO.Path.GetFileNameWithoutExtension(exe);
        // Hidden player windows are intentionally not force-restored.
        if(ActivateRegisteredMedia(mediaId,key,exe))return true;
        Func<string,bool> launch=path=>{
            try{
                if(!Prefs.Allowed(path))return false;
                var info=new ProcessStartInfo(path){UseShellExecute=true};
                string dir=AppStartingDirectory(path);
                if(!String.IsNullOrWhiteSpace(dir)&&System.IO.Directory.Exists(dir))info.WorkingDirectory=dir;
                Process.Start(info);return true;
            }catch{return false;}
        };
        if(BarShortcuts.PackageId(mediaId)&&launch("shell:AppsFolder\\"+mediaId))return true;
        if(BarShortcuts.PackageId(key)&&launch("shell:AppsFolder\\"+key))return true;
        var entries=shortcuts.Concat(pref.Pins).Concat(catalog).Where(e=>e!=null&&!String.IsNullOrEmpty(e.Path)).ToArray();
        foreach(var entry in entries){
            bool match=MediaSessionAssist.Matches(mediaId,entry.Key)||MediaSessionAssist.Matches(key,entry.Key)
                ||(!String.IsNullOrEmpty(name)&&MediaSessionAssist.Matches(name,entry.Name))
                ||(RecognizedMusic(name)&&MusicNameKey(name)==MusicNameKey(entry.Name));
            if(match&&launch(entry.Path))return true;
        }
        if(pid>0&&(MediaSessionAssist.KnownPlayer(pid)||RecognizedMusic(name))&&!String.IsNullOrEmpty(exe)&&launch(exe))return true;
        return false;
    }

    async void OpenPlayingMusic()
    {
        if(closing||openingMusicApp)return;
        openingMusicApp=true;
        try{
            CloseMusicAux();Dismiss();
            var result=await System.Threading.Tasks.Task.Run(()=>Tuple.Create(MediaSessionAssist.ActiveId(),MediaSessionAssist.TryAudioPid()));
            string mediaId=result.Item1;
            int pid=result.Item2;
            if(closing)return;
            
            if(pid<=0&&String.IsNullOrEmpty(mediaId))mediaId=MediaSessionAssist.LastSourceId;
            var pids=KaplyaPlaybackSource.RelatedProcesses(pid);
            var windows=Native.Windows();
            var match=MatchMediaWindow(mediaId,windows)??pids.Select(id=>windows.FirstOrDefault(t=>t.Pid==id)).FirstOrDefault(t=>t!=null);
            if(pid<=0&&match==null){
                if(!String.IsNullOrEmpty(mediaId)&&ReopenBackgroundMedia(mediaId,0))return;
                MessageBox.Show(Art.L("Сейчас не удалось определить приложение, которое воспроизводит звук."),"Капля");return;}
            if(match==null){
                string key=BarShortcuts.ProcessKey(pid);
                match=tasks.FirstOrDefault(t=>!String.IsNullOrEmpty(key)&&String.Equals(t.Key,key,StringComparison.OrdinalIgnoreCase));
            }
            IntPtr hwnd=match==null?IntPtr.Zero:match.Handle;
            if(hwnd==IntPtr.Zero){
                foreach(int id in pids){try{using(var process=Process.GetProcessById(id)){hwnd=process.MainWindowHandle;}if(hwnd!=IntPtr.Zero)break;}catch{}}
            }
            if(hwnd==IntPtr.Zero||!Native.IsWindow(hwnd)){
                if(ReopenBackgroundMedia(mediaId,pid))return;
                MessageBox.Show(Art.L("Не удалось открыть проигрыватель из фона.\nМедиасессия: ")+(mediaId??Art.L("(нет)"))+Art.L("\nПроцесс: ")+BarShortcuts.ProcessKey(pid)+" (PID "+pid+")","Капля");return;
            }
            if(Native.IsIconic(hwnd))Native.ShowWindowAsync(hwnd,9);
            Native.SetForegroundWindow(hwnd);active=hwnd;
        }catch(Exception err){MessageBox.Show(Art.L("Не удалось определить источник звука. ")+err.Message,"Капля");}
        finally{openingMusicApp=false;}
    }
}







