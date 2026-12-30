using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

// Draws only a real-time spectrum; never emits, saves, or transmits audio.
internal sealed class MusicSpectrumView : FrameworkElement
{
    static readonly MusicSpectrumSource source = new MusicSpectrumSource();
    readonly DispatcherTimer timer;
    readonly DispatcherTimer singleClick;
    int spectrumClickCount;
    public Action VolumeRequested;
    public Action SourceRequested;
    readonly double[] displayed = new double[16];
    readonly Brush ink = new SolidColorBrush(Color.FromArgb(230,230,250,255));
    readonly Brush quiet = new SolidColorBrush(Color.FromArgb(100,205,237,255));
    bool attached;
    public MusicSpectrumView()
    {
        Width=110;
        Focusable=false;
        Cursor=Cursors.Hand;
        ToolTip=Art.L("Спектр звука • предыдущий / пауза / следующий");
        System.Windows.Controls.ToolTipService.SetIsEnabled(this,false);
        System.Windows.Automation.AutomationProperties.SetName(this,Art.L("Визуализатор. Один клик: громкость. Два: источник звука."));
        singleClick=new DispatcherTimer(DispatcherPriority.Input,Dispatcher);
        singleClick.Interval=TimeSpan.FromMilliseconds(System.Windows.Forms.SystemInformation.DoubleClickTime+35);
        singleClick.Tick+=(s,e)=>{singleClick.Stop();var action=VolumeRequested;if(action!=null)action();};
        timer=new DispatcherTimer(DispatcherPriority.Render,Dispatcher);
        timer.Interval=TimeSpan.FromMilliseconds(33);
        string lastStatus=null;
        timer.Tick+=(s,e)=> {
            bool changed=false;
            double[] bands=source.Bands;
            for(int i=0;i<displayed.Length;i++){
                double target=bands[i];
                if(displayed[i]==target)continue;
                changed=true;
                if(Math.Abs(target-displayed[i])<.000001){displayed[i]=target;continue;}
                displayed[i]+=(target-displayed[i])*(target>displayed[i]?.65:.17);
            }
            var status=source.Status;
            if(lastStatus!=status){
                lastStatus=status;
                ToolTip=Art.L("Спектр системного звука • предыдущий / пауза / следующий\n")+status;
            }
            if(changed)InvalidateVisual();
        };
        Loaded+=(s,e)=>{if(!attached){attached=true;source.Acquire();timer.Start();}};
        Unloaded+=(s,e)=>{if(attached){attached=false;timer.Stop();singleClick.Stop();source.Release();}};
        MouseLeftButtonDown+=(s,e)=>{
            spectrumClickCount=e.ClickCount;
            if(e.ClickCount>=2&&e.GetPosition(this).Y<ActualHeight*.51)singleClick.Stop();
            e.Handled=true;
        };
        MouseLeftButtonUp+=(s,e)=>{
            Point p=e.GetPosition(this);
            if(p.Y>=ActualHeight*.51){
                singleClick.Stop();
                byte key=p.X<ActualWidth/3? (byte)0xB1 : p.X<ActualWidth*2/3? (byte)0xB3 : (byte)0xB0;
                keybd_event(key,0,0,UIntPtr.Zero);
                keybd_event(key,0,2,UIntPtr.Zero);
            }else if(spectrumClickCount>=2){
                singleClick.Stop();
                var action=SourceRequested;if(action!=null)action();
            }else{
                singleClick.Stop();singleClick.Start();
            }
            e.Handled=true;
        };
    }
    [DllImport("user32.dll")]
    static extern void keybd_event(byte vk,byte scan,uint flags,UIntPtr extra);
    static void Triangle(DrawingContext dc, Brush brush, double x,double y,double r,bool right)
    {
        StreamGeometry g=new StreamGeometry();
        double d=right?1:-1;
        using(var c=g.Open()){
            c.BeginFigure(new Point(x-d*r*.7,y-r),true,true);
            c.LineTo(new Point(x+d*r*.8,y),true,false);
            c.LineTo(new Point(x-d*r*.7,y+r),true,false);
        }
        g.Freeze();
        dc.DrawGeometry(brush,null,g);
    }
    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        double w=ActualWidth,h=ActualHeight;
        if(w<=0||h<=0)return;
        dc.DrawRectangle(Brushes.Transparent,null,new Rect(0,0,w,h));
        double bandW=(w-20)/16.0, maxH=h*.38, top=h*.09;
        double sound=0;
        for(int i=0;i<16;i++){
            double v=Math.Max(0,Math.Min(1,displayed[i]));
            sound=Math.Max(sound,v);
            double bh=Math.Max(1.5,v*maxH);
            dc.DrawRoundedRectangle(v<.025?quiet:ink,null,new Rect(10+i*bandW,top+maxH-bh,Math.Max(1,bandW-2),bh),1.5,1.5);
        }
        double mid=h*.73,r=Math.Min(4.8,h*.12);
        double prev=w/6,next=w*5/6,center=w/2;
        Triangle(dc,ink,prev+.9,mid,r,false);
        dc.DrawRectangle(ink,null,new Rect(prev-r-2,mid-r,1.7,2*r));
        if(sound>.05){
            dc.DrawRoundedRectangle(ink,null,new Rect(center-3.6,mid-r,2.5,2*r),.7,.7);
            dc.DrawRoundedRectangle(ink,null,new Rect(center+1.1,mid-r,2.5,2*r),.7,.7);
        }else Triangle(dc,ink,center,mid,r,true);
        Triangle(dc,ink,next-.9,mid,r,true);
        dc.DrawRectangle(ink,null,new Rect(next+r+.3,mid-r,1.7,2*r));
    }
}

internal sealed class MusicSpectrumSource
{
    const int N=2048, Count=16;
    readonly object gate=new object();
    int users;
    Thread worker;
    volatile string status=Art.L("Ожидание аудио");
    public string Status {get{return status;}}
    double[] bands=new double[Count];
    readonly double[] ring=new double[N], re=new double[N], im=new double[N], window=new double[N];
    int position,filled;
    public MusicSpectrumSource(){for(int i=0;i<N;i++)window[i]=.5-.5*Math.Cos(2*Math.PI*i/(N-1));}
    public double[] Bands { get { return Volatile.Read(ref bands); } }
    public void Acquire(){
        lock(gate){users++;Monitor.Pulse(gate);if(worker==null){worker=new Thread(Worker){IsBackground=true,Name="Kaplya spectrum"};worker.SetApartmentState(ApartmentState.MTA);worker.Start();}}
    }
    public void Release(){lock(gate){if(users>0)users--;}}
    bool Active {get{lock(gate)return users>0;}}
    readonly double[] silence=new double[Count];
    int silentSamples;
    void Clear(){Volatile.Write(ref bands,silence);Array.Clear(ring,0,N);position=filled=silentSamples=0;}
    void Add(double v){
        if(Double.IsNaN(v)||Double.IsInfinity(v))v=0;
        silentSamples=v==0?Math.Min(N,silentSamples+1):0;
        ring[position]=v;position=(position+1)%N;if(filled<N)filled++;
    }
#if CHECK
    public static void CheckSilence(){
        var s=new MusicSpectrumSource();
        for(int pass=0;pass<4;pass++){
            for(int i=0;i<N;i++)s.Add(pass%2==0?0:Math.Sin(2*Math.PI*880*i/48000));
            s.Analyze(48000);
            if((pass%2==0)!=(s.Bands==s.silence)|| (pass%2!=0&&Array.TrueForAll(s.Bands,v=>v==0)))
                throw new Exception("Spectrum transition");
        }
        Console.WriteLine("Spectrum silence/signal transitions OK");
    }
#endif
    void Analyze(int rate)
    {
        if(filled<N)return;
        if(silentSamples==N){Volatile.Write(ref bands,silence);return;}
        for(int i=0;i<N;i++){re[i]=ring[(position+i)%N]*window[i];im[i]=0;}
        for(int i=1,j=0;i<N;i++){
            int bit=N>>1;for(; (j&bit)!=0;bit>>=1)j^=bit;j^=bit;
            if(i<j){double t=re[i];re[i]=re[j];re[j]=t;}
        }
        for(int len=2;len<=N;len<<=1){
            double angle=-2*Math.PI/len, cr=Math.Cos(angle),ci=Math.Sin(angle);
            for(int off=0;off<N;off+=len){
                double wr=1,wi=0;
                for(int j=0;j<len/2;j++){
                    int a=off+j,b=a+len/2;
                    double tr=wr*re[b]-wi*im[b],ti=wr*im[b]+wi*re[b];
                    re[b]=re[a]-tr;im[b]=im[a]-ti;re[a]+=tr;im[a]+=ti;
                    double next=wr*cr-wi*ci;wi=wr*ci+wi*cr;wr=next;
                }
            }
        }
        double[] result=new double[Count];
        double high=Math.Min(15000,rate*.47),low=45;
        for(int i=0;i<Count;i++){
            int a=Math.Max(1,(int)Math.Floor(low*Math.Pow(high/low,i/(double)Count)*N/rate));
            int b=Math.Min(N/2-1,Math.Max(a,(int)Math.Ceiling(low*Math.Pow(high/low,(i+1)/(double)Count)*N/rate)));
            double peak=0;
            for(int k=a;k<=b;k++) peak=Math.Max(peak,Math.Sqrt(re[k]*re[k]+im[k]*im[k])*4/N);
            double db=20*Math.Log10(Math.Max(peak,1e-8));
            result[i]=Math.Max(0,Math.Min(1,(db+60)/48));
        }
        Volatile.Write(ref bands,result);
    }
    void Worker()
    {
        while(true){
            lock(gate){while(users==0)Monitor.Wait(gate);}
            try{Capture();}catch(Exception ex){status=Art.L("Ошибка WASAPI: ")+ex.Message;Debug.WriteLine("Kaplya audio: "+ex.Message);}
            Clear();
            Thread.Sleep(350);
        }
    }
    static void Check(int hr){if(hr<0)Marshal.ThrowExceptionForHR(hr);}
    static void ReleaseCom(object o){if(o!=null&&Marshal.IsComObject(o))Marshal.ReleaseComObject(o);}
    void Capture()
    {
        IDeviceEnumerator en=null;
        IDevice dev=null;
        IClient client=null;
        ICapture cap=null;
        IntPtr format=IntPtr.Zero;
        bool started=false;
        try{
            en=(IDeviceEnumerator)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")));
            Check(en.GetDefaultAudioEndpoint(0,1,out dev));
            string deviceId;
            Check(dev.GetId(out deviceId));
            Guid cid=typeof(IClient).GUID;object obj;
            Check(dev.Activate(ref cid,23,IntPtr.Zero,out obj));client=(IClient)obj;
            Check(client.GetMixFormat(out format));
            int tag=(ushort)Marshal.ReadInt16(format,0), channels=(ushort)Marshal.ReadInt16(format,2);
            int rate=Marshal.ReadInt32(format,4), align=(ushort)Marshal.ReadInt16(format,12),bits=(ushort)Marshal.ReadInt16(format,14);
            if(tag==0xFFFE)tag=Marshal.ReadInt32(format,24);
            if(channels<1||channels>32||rate<8000||align<channels*((bits+7)/8)||!((tag==3&&bits==32)||(tag==1&&(bits==8||bits==16||bits==24||bits==32))))throw new NotSupportedException("Unsupported audio mix format");
            Check(client.Initialize(0,0x00020000,1000000,0,format,IntPtr.Zero));
            Guid capid=typeof(ICapture).GUID;
            Check(client.GetService(ref capid,out obj));cap=(ICapture)obj;
            Check(client.Start());started=true;status=Art.L("Захват стандартного устройства вывода включен");
            byte[] buffer=new byte[0];
            Stopwatch clock=Stopwatch.StartNew();
            long lastData=0,lastFft=-1000,lastDevice=0;
            Clear();
            while(Active){
                uint packet;
                Check(cap.GetNextPacketSize(out packet));
                while(packet>0&&Active){
                    IntPtr data;uint frames,flags;ulong devPos,qpc;
                    Check(cap.GetBuffer(out data,out frames,out flags,out devPos,out qpc));
                    try{
                        if(frames>1000000)throw new InvalidOperationException("Audio packet too large");
                        int length=checked((int)frames*align);
                        bool silent=(flags&2)!=0||data==IntPtr.Zero;
                        if(!silent){
                            if(buffer.Length<length)buffer=new byte[length];
                            Marshal.Copy(data,buffer,0,length);
                        }
                        for(int n=0;n<frames;n++){
                            if(silent){Add(0);continue;}
                            double sum=0;int used=Math.Min(channels,2),step=(bits+7)/8;
                            for(int c=0;c<used;c++){
                                int p=n*align+c*step;
                                if(tag==3)sum+=BitConverter.ToSingle(buffer,p);
                                else if(bits==8)sum+=(buffer[p]-128)/128.0;
                                else if(bits==16)sum+=BitConverter.ToInt16(buffer,p)/32768.0;
                                else if(bits==24){int v=buffer[p]|(buffer[p+1]<<8)|(buffer[p+2]<<16);if((v&0x800000)!=0)v|=unchecked((int)0xFF000000);sum+=v/8388608.0;}
                                else sum+=BitConverter.ToInt32(buffer,p)/2147483648.0;
                            }
                            Add(sum/used);
                        }
                        lastData=clock.ElapsedMilliseconds;
                    }finally{Check(cap.ReleaseBuffer(frames));}
                    Check(cap.GetNextPacketSize(out packet));
                }
                long now=clock.ElapsedMilliseconds;
                if(now-lastData>160){if(filled>0)Clear();}
                else if(now-lastFft>=30){Analyze(rate);lastFft=now;}
                if(now-lastDevice>2000){
                    lastDevice=now;IDevice current=null;
                    try{Check(en.GetDefaultAudioEndpoint(0,1,out current));string id;Check(current.GetId(out id));if(id!=deviceId)break;}
                    finally{ReleaseCom(current);}
                }
                Thread.Sleep(12);
            }
        }finally{
            if(started&&client!=null)client.Stop();
            if(format!=IntPtr.Zero)Marshal.FreeCoTaskMem(format);
            ReleaseCom(cap);ReleaseCom(client);ReleaseCom(dev);ReleaseCom(en);
        }
    }
    [ComImport,Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] class DeviceEnumerator{}
    [ComImport,Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IDeviceEnumerator{
        [PreserveSig]int EnumAudioEndpoints(int flow,uint mask,out IntPtr collection);
        [PreserveSig]int GetDefaultAudioEndpoint(int flow,int role,out IDevice device);
    }
    [ComImport,Guid("D666063F-1587-4E43-81F1-B948E807363F"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IDevice{
        [PreserveSig]int Activate(ref Guid iid,uint clsctx,IntPtr activation,[MarshalAs(UnmanagedType.IUnknown)]out object obj);
        [PreserveSig]int OpenPropertyStore(int access,out IntPtr props);
        [PreserveSig]int GetId([MarshalAs(UnmanagedType.LPWStr)]out string id);
    }
    [ComImport,Guid("1CB9AD4C-DBFA-4C32-B178-C2F568A703B2"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IClient{
        [PreserveSig]int Initialize(int share,uint flags,long duration,long period,IntPtr format,IntPtr session);
        [PreserveSig]int GetBufferSize(out uint frames);
        [PreserveSig]int GetStreamLatency(out long latency);
        [PreserveSig]int GetCurrentPadding(out uint frames);
        [PreserveSig]int IsFormatSupported(int share,IntPtr format,out IntPtr closest);
        [PreserveSig]int GetMixFormat(out IntPtr format);
        [PreserveSig]int GetDevicePeriod(out long def,out long min);
        [PreserveSig]int Start();
        [PreserveSig]int Stop();
        [PreserveSig]int Reset();
        [PreserveSig]int SetEventHandle(IntPtr handle);
        [PreserveSig]int GetService(ref Guid iid,[MarshalAs(UnmanagedType.IUnknown)]out object obj);
    }
    [ComImport,Guid("C8ADBD64-E71E-48A0-A4DE-185C395CD317"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface ICapture{
        [PreserveSig]int GetBuffer(out IntPtr data,out uint frames,out uint flags,out ulong position,out ulong qpc);
        [PreserveSig]int ReleaseBuffer(uint frames);
        [PreserveSig]int GetNextPacketSize(out uint frames);
    }
}


