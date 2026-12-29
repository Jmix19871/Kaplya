using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

using System.Windows.Media.Effects;

sealed class Refraction:ShaderEffect {
    static readonly DependencyProperty InputProperty=RegisterPixelShaderSamplerProperty("Input",typeof(Refraction),0,SamplingMode.Bilinear);
    static readonly DependencyProperty MapProperty=RegisterPixelShaderSamplerProperty("Map",typeof(Refraction),1,SamplingMode.Bilinear);
    static readonly DependencyProperty SizeProperty=DependencyProperty.Register("Strength",typeof(Point),typeof(Refraction),
        new UIPropertyMetadata(new Point(0,0),PixelShaderConstantCallback(0)));
    public Brush Input{get{return (Brush)GetValue(InputProperty);}set{SetValue(InputProperty,value);}}
    public Brush Map{get{return (Brush)GetValue(MapProperty);}set{SetValue(MapProperty,value);}}
    public Point Strength{get{return (Point)GetValue(SizeProperty);}set{SetValue(SizeProperty,value);}}
    static PixelShader shared;
    public Refraction(WriteableBitmap field,double x,double y){
        if(shared==null){
            var compiled=new PixelShader();
            using(var s=typeof(Refraction).Assembly.GetManifestResourceStream("Refract.ps"))compiled.SetStreamSource(s);
            compiled.Freeze();shared=compiled;
        }
        PixelShader=shared;
        Map=new ImageBrush(field){Stretch=Stretch.Fill};
        Strength=new Point(.68/x,.68/y);
        UpdateShaderValue(InputProperty);UpdateShaderValue(MapProperty);UpdateShaderValue(SizeProperty);
    }
}

// Two time slices of the damped 2D wave equation. Units are two DIPs.
// The brush depresses the centre and leaves a shallow raised lip on both sides.
sealed class Water : Image {
    int w,h;
    float[] z,old,swap;
    int[] pixels;
    byte[] feather;
    Rect hostBounds=Rect.Empty;
    static double Smooth(double v){
        if(v<=0)return 0;
        if(v>=1)return 1;
        return v*v*(3-2*v);
    }
    // The moving canvas has no visible straight sides. Also feather against the
    // actual surface, e.g. the narrow strip between the tray and desktop.
    public void Feather(Rect host){
        Rect b=Rect.Intersect(host,new Rect(-44,-44,Width+88,Height+88));
        if(feather!=null&&hostBounds==b)return;
        hostBounds=b;
        if(feather==null)feather=new byte[w*h];
        double soft=Math.Min(36,Math.Max(6,Math.Min(b.Width,b.Height)*.29));
        for(int j=0;j<h;j++){
            double y=(j+.5)*Height/h,dy=y*2/Height-1;
            double ey=Smooth((Math.Min(y-b.Top,b.Bottom-y)-2)/soft);
            for(int i=0;i<w;i++){
                double x=(i+.5)*Width/w,dx=x*2/Width-1;
                double envelope=Smooth((.92-dx*dx-dy*dy)/.69);
                double ex=Smooth((Math.Min(x-b.Left,b.Right-x)-2)/soft);
                feather[j*w+i]=(byte)(255*ex*ey*envelope+.5);
            }
        }
    }
    WriteableBitmap bitmap,field;
    int[] normals;
    Refraction lens;
    public FrameworkElement Refract;
    public LocalLens External;
    Point last;
    Vector drag;
    double lastStroke=-100;
    public int Brilliance=1;
    double Gain{get{return Brilliance==0?.58:Brilliance==2?1.42:1;}}
    bool linked,running;
    readonly Stopwatch time=Stopwatch.StartNew();
    double touched=-100,sim;
    int generation;
    // One clock only while a wave is live. Absolute deadlines prevent drift
    // and the UI queue never contains two outstanding frames for one surface.
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode)]
    static extern IntPtr CreateWaitableTimerExW(IntPtr security,string name,uint flags,uint access);
    [DllImport("kernel32.dll")]
    static extern bool SetWaitableTimer(IntPtr handle,ref long due,int period,IntPtr fn,IntPtr arg,bool resume);
    [DllImport("kernel32.dll")]static extern uint WaitForSingleObject(IntPtr handle,uint ms);
    [DllImport("kernel32.dll")]static extern bool CloseHandle(IntPtr handle);
    void Clock(int token,Dispatcher dispatcher){
        IntPtr timer=CreateWaitableTimerExW(IntPtr.Zero,null,2,0x100002);
        int queued=0;
        Action render=()=>{
            Interlocked.Exchange(ref queued,0);
            if(generation==token&&running)Frame();
        };
        try{
            double deadline=time.Elapsed.TotalSeconds;
            while(Volatile.Read(ref generation)==token&&!dispatcher.HasShutdownStarted){
                double delay=deadline-time.Elapsed.TotalSeconds;
                if(delay>0){
                    long relative=-Math.Max(1,(long)(delay*10000000));
                    if(timer!=IntPtr.Zero&&SetWaitableTimer(timer,ref relative,0,IntPtr.Zero,IntPtr.Zero,false))
                        WaitForSingleObject(timer,45);
                    else Thread.Sleep(Math.Max(1,(int)Math.Round(delay*1000)));
                }
                if(Volatile.Read(ref generation)!=token||dispatcher.HasShutdownStarted)return;
                if(Interlocked.Exchange(ref queued,1)==0)
                    dispatcher.BeginInvoke(DispatcherPriority.Render,render);
                deadline+=Interval;
                double now=time.Elapsed.TotalSeconds;
                if(deadline<now)deadline=now+Interval;
            }
        }finally{if(timer!=IntPtr.Zero)CloseHandle(timer);}
    }
    public Action SamplePointer;
    public static volatile int TargetFps=60;
    static double Interval {get{return 1.0/(TargetFps>=180?180:TargetFps>=120?120:60);}}
    const double Duration=.56;
    struct Ripple {public Point Centre;public double Birth;public bool Visible;}
    readonly Ripple[] rings=new Ripple[3];
    int ringIndex;
    double lastSplash=-100;
    void Start(double now){
        if(running)return;
        running=true;sim=now;
        int token=Interlocked.Increment(ref generation);
        var dispatcher=Dispatcher;
        ThreadPool.QueueUserWorkItem(_=>Clock(token,dispatcher));
    }
    public void Splash(Point centre){
        if(bitmap==null||!IsEnabled||SystemParameters.HighContrast||!SystemParameters.ClientAreaAnimation)return;
        double now=time.Elapsed.TotalSeconds;
        touched=now;
        rings[ringIndex++%rings.Length]=new Ripple{Centre=centre,Birth=now,Visible=true};
        lastSplash=now;
        Dab(centre.X*.5,centre.Y*.5,.78,4.1);
        Start(now);
    }
    void Ripples(double now){
        for(int n=0;n<rings.Length;n++){
            if(!rings[n].Visible)continue;
            double t=(now-rings[n].Birth)/Duration;
            if(t>=1){rings[n].Visible=false;continue;}
            double cx=rings[n].Centre.X*.5,cy=rings[n].Centre.Y*.5;
            double radius=1+22*(1-(1-t)*(1-t));
            double energy=Smooth(1-t)*(.78+.22*Smooth(t*11));
            int size=(int)radius+6;
            for(int y=Math.Max(1,(int)cy-size);y<=Math.Min(h-2,(int)cy+size);y++)
            for(int x=Math.Max(1,(int)cx-size);x<=Math.Min(w-2,(int)cx+size);x++){
                double dx=x-cx,dy=y-cy,d=Math.Sqrt(dx*dx+dy*dy);
                double u=d-radius,v=d-radius*.70;
                double crest=Smooth(1-Math.Abs(u)/1.65)+.54*Smooth(t*7)*Smooth(1-Math.Abs(v)/1.25);
                double shade=.52*Smooth(1-Math.Abs(u+1.65)/1.45);
                double centre=Smooth(1-d/3.7)*Smooth(1-t*5);
                double light=(crest*(.87-.24*(dx+dy)/(d+1))-shade+.66*centre)*energy;
                int index=y*w+x;
                int alpha=(int)(Math.Abs(light)*99*(feather==null?1:1.21*Gain*feather[index]/255.0));
                if(alpha<=0)continue;
                int oldAlpha=(int)((uint)pixels[index]>>24);
                if(alpha<oldAlpha)continue;
                int color=light>0?(alpha*7/10<<16)|(alpha*24/25<<8)|alpha:(alpha/6<<8)|alpha/3;
                pixels[index]=(alpha<<24)|color;
            }
        }
    }
    public bool Live {get{return running;}}
    public Water(){
        IsHitTestVisible=false;Stretch=Stretch.Fill;
        RenderOptions.SetBitmapScalingMode(this,BitmapScalingMode.Linear);
        Unloaded+=(s,e)=>ClearWater();
    }
    public void Setup(double width,double height,double corner){
        int nx=Math.Max(5,(int)Math.Ceiling(width/2)),ny=Math.Max(5,(int)Math.Ceiling(height/2));
        Width=width;Height=height;
        Clip=new RectangleGeometry(new Rect(0,0,width,height),corner,corner);
        if(w==nx&&h==ny)return;
        ClearWater(); w=nx;h=ny;feather=null;
        z=new float[w*h];old=new float[w*h];swap=new float[w*h];pixels=new int[w*h];
        Source=bitmap=new WriteableBitmap(w,h,96,96,PixelFormats.Pbgra32,null);
        lens=null;field=null;normals=null;
        if(Refract!=null&&(RenderCapability.Tier>>16)>=2){
            try{
                field=new WriteableBitmap(w,h,96,96,PixelFormats.Bgra32,null);
                normals=System.Linq.Enumerable.ToArray(System.Linq.Enumerable.Repeat(unchecked((int)0xFF808080),w*h));
                lens=new Refraction(field,width,height);
            }catch{field=null;normals=null;lens=null;}
        }
    }
    public void Shift(int x,int y){
        if(!running||(x==0&&y==0))return;
        if(Math.Abs(x)>=w||Math.Abs(y)>=h){ClearWater();return;}
        foreach(var buffer in new[]{z,old}){
            Array.Clear(swap,0,swap.Length);
            int n=w-Math.Abs(x);
            for(int j=Math.Max(0,-y);j<h-Math.Max(y,0);j++)
                Array.Copy(buffer,(j+y)*w+Math.Max(x,0),swap,j*w+Math.Max(-x,0),n);
            Array.Copy(swap,buffer,buffer.Length);
        }
        last-=new Vector(x*2,y*2);
        for(int i=0;i<rings.Length;i++)if(rings[i].Visible)rings[i].Centre-=new Vector(x*2,y*2);
    }
    public void BreakStroke(){linked=false;}
    public void Stroke(Point p){
        if(bitmap==null||!IsEnabled||SystemParameters.HighContrast||!SystemParameters.ClientAreaAnimation)return;
        double now=time.Elapsed.TotalSeconds;
        double d=(p-last).Length;
        if(linked&&d<.8)return;
        if(!running||now-touched>.11||d>230)linked=false;
        if(!linked)d=0;
        int steps=Math.Max(1,(int)Math.Ceiling(d/3.4));
        double speed=Math.Min(1,d/(Math.Max(.008,now-touched)*1050));
        drag=linked&&d>0?drag*.53+(p-last)*(.47*speed/d):new Vector();
        lastStroke=now;
        double force=linked?(.45+.25*speed)*Math.Min(1,d/(steps*3.4)):.68;
        for(int k=1;k<=steps;k++){
            Point c=linked?last+(p-last)*((double)k/steps):p;
            Dab(c.X*.5,c.Y*.5,force,4.9+speed*1.6);
        }
        last=p;linked=true;touched=now;
        Start(now);
    }
    void Dab(double x,double y,double pressure,double radius){
        double scale=1/(radius*radius);int m=(int)(radius*2)+1;
        int top=Math.Max(1,(int)y-m),bottom=Math.Min(h-2,(int)y+m);
        int left=Math.Max(1,(int)x-m),right=Math.Min(w-2,(int)x+m);
        for(int j=top;j<=bottom;j++)for(int i=left;i<=right;i++){
            double r=((i-x)*(i-x)+(j-y)*(j-y))*scale;
            if(r>=4)continue;
            float f=(float)(pressure*(r-1)*Math.Exp(-r*1.38));
            int a=j*w+i;
            z[a]+=f;old[a]+=f*.70f;
        }
    }
    void Step(){
        for(int j=1;j<h-1;j++){
            int end=(j+1)*w-1;
            for(int i=j*w+1;i<end;i++){
                float c=z[i],lap=z[i-1]+z[i+1]+z[i-w]+z[i+w]-4*c;
                old[i]=(c+.94f*(c-old[i])+.265f*lap)*.998f;
            }
        }
        var t=old;old=z;z=t;
    }
    // Specular arcs and an inner shadow around a clear core. The brush tip
    // stretches along the motion, then settles back into a round drop.
    void Meniscus(double now,double fade){
        if(feather==null||!linked||fade<=0||now-lastStroke>.50)return;
        double settle=Smooth(1-(now-lastStroke)/.17);
        double strength=Gain*fade*(1-.63*Smooth(1-(now-lastSplash)/.15));
        double velocity=drag.Length;
        double nx=velocity>.001?drag.X/velocity:1,ny=velocity>.001?drag.Y/velocity:0;
        double f=velocity*settle;
        double radius=Math.Min(20,Math.Max(11,hostBounds.Height*.346));
        double cx=last.X-5*f*nx,cy=last.Y-5*f*ny;
        double a=radius*(1+.39*f),b=radius*(1-.12*f);
        int size=(int)(a*.7)+3;
        for(int y=Math.Max(1,(int)(cy*.5)-size);y<=Math.Min(h-2,(int)(cy*.5)+size);y++){
            for(int x=Math.Max(1,(int)(cx*.5)-size);x<=Math.Min(w-2,(int)(cx*.5)+size);x++){
                int i=y*w+x;
                if(feather[i]==0)continue;
                double dx=2*x+1-cx,dy=2*y+1-cy;
                double u=(dx*nx+dy*ny)/a,v=(dy*nx-dx*ny)/b;
                double r=Math.Sqrt(u*u+v*v);
                if(r>1.34||r<.40)continue;
                double facing=-(.56*dx+.83*dy)/Math.Max(1,Math.Sqrt(dx*dx+dy*dy));
                double lobe=Smooth((facing+.12)/1.08),opposite=Smooth((-facing-.06)/.92);
                double rim=Smooth(1-Math.Abs(r-.974)/.13);
                double refl=Smooth(1-Math.Abs(r-.76)/.21);
                double shade=Smooth(1-Math.Abs(r-1.125)/.20);
                double spec=rim*(.14+.86*lobe+.23*opposite)+refl*(.05+.48*opposite);
                double light=spec*146-shade*(18+62*opposite)-refl*lobe*54;
                int alpha=Math.Min(183,(int)(Math.Abs(light)*strength*feather[i]/255));
                if(alpha<3||alpha<=(int)((uint)pixels[i]>>24))continue;
                int color=light>0?(alpha*4/5<<16)|(alpha*24/25<<8)|alpha:(alpha/8<<8)|alpha/4;
                pixels[i]=(alpha<<24)|color;
            }
        }
    }
    // Shade the surface normal and curvature with a cool rim and warm white glints.
    void Paint(double fade=1,double now=-1){
        if(External!=null)External.Render(z,w,h);
        double glint=(External==null?134:122)*Gain;
        for(int j=1;j<h-1;j++){
            int end=(j+1)*w-1;
            double py=(j*2-last.Y)/71;
            for(int i=j*w+1;i<end;i++){
                float x=z[i+1]-z[i-1],y=z[i+w]-z[i-w];
                if(normals!=null){
                    int r=Math.Min(255,Math.Max(0,(int)(128+x*113)));
                    int g=Math.Min(255,Math.Max(0,(int)(128+y*113)));
                    normals[i]=unchecked((int)0xff000000)|(r<<16)|(g<<8);
                }
                float edge=z[i-1]+z[i+1]+z[i-w]+z[i+w]-4*z[i];
                float light=(x*.62f+y*.83f)*.84f+edge*1.32f;
                int a=(int)(Math.Abs(light)*144+Math.Abs(z[i])*9);
                if(feather!=null){
                    // A soft highlight rolls off instead of clipping into a flat white streak.
                    // Confine the wake to a soft, moving ellipse around the tip.
                    double px=((i-j*w)*2-last.X)/104;
                    double radial=Smooth((1-px*px-py*py)*1.18);
                    a=(int)(glint*a/(148.0+a)*feather[i]/255.0*radial*fade);
                }
                else a=(int)(a*fade*.72);
                if(a<2){pixels[i]=0;continue;}
                if(light<0){
                    a=Math.Min(70,a*2/3);
                    pixels[i]=(a<<24)|((a/24)<<16)|((a/4)<<8)|(a/2);
                }else{
                    a=Math.Min(145,a);
                    int r=a*(100+a)/255;
                    pixels[i]=(a<<24)|(r<<16)|((a*231/255)<<8)|a;
                }
            }
        }
        if(now<0)now=time.Elapsed.TotalSeconds;
        // No artificial circle at the cursor; leave Paint and Ripples intact.
        Ripples(now);
        bitmap.WritePixels(new Int32Rect(0,0,w,h),pixels,w*4,0);
        if(lens!=null){
            field.WritePixels(new Int32Rect(0,0,w,h),normals,w*4,0);
            if(Refract.Effect!=lens)Refract.Effect=lens;
        }
    }
    void Frame(){
        if(SamplePointer!=null)SamplePointer();
        double now=time.Elapsed.TotalSeconds;
        if(!running)return;
        double life=feather!=null?.50:.80;
        if((now-touched>life&&now-lastSplash>Duration)||!IsEnabled||!IsVisible){ClearWater();return;}
        sim=Math.Max(sim,now-.067);
        while(now-sim>=1.0/120){Step();sim+=1.0/120;}
        Paint(Smooth((life-(now-touched))/(life*.72)),now);
#if CHECK
        if(Presented!=null)Presented();
#endif
    }
    public void ClearWater(){
        linked=false;
        if(External!=null)External.Reset();
        Array.Clear(rings,0,rings.Length);lastSplash=touched=-100;
        if(!running)return;
        running=false;Interlocked.Increment(ref generation);
        if(lens!=null&&Refract.Effect==lens)Refract.Effect=null;
        Array.Clear(z,0,z.Length);Array.Clear(old,0,old.Length);Array.Clear(pixels,0,pixels.Length);
        bitmap.WritePixels(new Int32Rect(0,0,w,h),pixels,w*4,0);
    }
#if CHECK
    public Action Presented;
    public void TestSplash(double age){Paint(0,lastSplash+age);}
    public void Advance(int steps){for(int i=0;i<steps;i++)Step();Paint();}
    public int PixelAlpha(int x,int y){return (int)((uint)pixels[y*w+x]>>24);}
    public int Lit {get{int n=0;foreach(var px in pixels)if(px!=0)n++;return n;}}
#endif
}


