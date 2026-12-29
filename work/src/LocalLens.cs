using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Runtime.InteropServices;
using System.Diagnostics;
using D=System.Drawing;
using I=System.Drawing.Imaging;

// One short-lived patch in RAM, physically bounded independently of monitor DPI.
// No desktop-sized bitmap. No pixel data leaves this class.
sealed class LocalLens : Image {
    const int W=224,H=144,N=W*H;
    readonly int[] output=new int[N],incoming=new int[N],sample=new int[N];
    readonly WriteableBitmap image=new WriteableBitmap(W,H,96,96,PixelFormats.Pbgra32,null);
    readonly Stopwatch clock=Stopwatch.StartNew();
    long acquired=-1000,activeAt;
    double dpi,offsetX,offsetY;
    int left,top;
    D.Rectangle bounds;
    bool ready;
    // Only one patch may be in flight. The renderer never waits for GDI.
    volatile int stage; // 0 idle, 1 reading, 2 ready for the compositor
    volatile int generation;
    int pendingLeft,pendingTop;
    D.Rectangle pendingBounds,allowed;
    long requestedAt;
    public void Constrain(Native.RectI window){
        allowed=D.Rectangle.Intersect(allowed,D.Rectangle.FromLTRB(window.l,window.t,window.r,window.b));
        if(ready&&!Inside(left,top,bounds))Reset();
    }
    bool Inside(int l,int t,D.Rectangle local){
        local.Offset(l,t);
        return allowed.Contains(local);
    }
    double baseLeft,baseTop,baseScale;
    readonly object sync=new object();
    public LocalLens(){
        IsHitTestVisible=false;Source=image;
        Stretch=Stretch.Fill;
        SnapsToDevicePixels=true;UseLayoutRounding=false;
        HorizontalAlignment=HorizontalAlignment.Left;VerticalAlignment=VerticalAlignment.Top;
        Unloaded+=(s,e)=>Reset();
    }
    static float Smooth(float a){return a<=0?0:a>=1?1:a*a*(3-2*a);}
    public void Reset(){
        lock(sync){
            generation++;
            if(stage==2){Array.Clear(incoming,0,N);stage=0;}
        }
        if(!ready)return;
        ready=false;
        Array.Clear(output,0,N);Array.Clear(sample,0,N);
        image.WritePixels(new Int32Rect(0,0,W,H),output,W*4,0);
    }
    public void Follow(int x,int y,Native.RectI window,double originX,double originY,double scale){
        long now=clock.ElapsedMilliseconds;
        activeAt=now;
        int l=x-W/2,t=y-H/2;
        var monitor=System.Windows.Forms.Screen.FromPoint(new D.Point(x,y)).Bounds;
        var region=D.Rectangle.Intersect(monitor,D.Rectangle.FromLTRB(window.l,window.t,window.r,window.b));
        var patch=D.Rectangle.Intersect(region,new D.Rectangle(l,t,W,H));
        if(patch.Width<12||patch.Height<12){Reset();return;}
        baseLeft=originX;baseTop=originY;baseScale=scale;
        allowed=region;
        if(ready&&!Inside(left,top,bounds))Reset();
        if(ready)Position(originX,originY,scale);
        if(stage!=0||ready&&now-acquired<72&&Math.Abs(l-left)<28&&Math.Abs(t-top)<16)return;
        int request=generation;
        stage=1;
        System.Threading.ThreadPool.QueueUserWorkItem(_=>{
            bool ok=false;
            try{
                if(generation==request&&clock.ElapsedMilliseconds-now<50)ok=Read(patch,l,t);
            }catch(System.ComponentModel.Win32Exception){}
            catch(ExternalException){}catch(ArgumentException){}catch(InvalidOperationException){}
            finally{
                lock(sync){
                    if(ok&&generation==request&&clock.ElapsedMilliseconds-now<95){
                        requestedAt=now;pendingLeft=l;pendingTop=t;
                        pendingBounds=new D.Rectangle(patch.Left-l,patch.Top-t,patch.Width,patch.Height);
                        stage=2;
                    }else{Array.Clear(incoming,0,N);stage=0;}
                }
            }
        });
    }
    void Consume(){
        if(stage!=2)return;
        int l=pendingLeft,t=pendingTop;
        long now=clock.ElapsedMilliseconds;
        try{
            var local=pendingBounds;
            if(!Inside(l,t,local)||now-requestedAt>=95)return;
            // Do not feed the previously drawn lens through the next wave.
            if(ready&&now-acquired<260){
                int dx=l-left,dy=t-top;
                for(int j=local.Top;j<local.Bottom;j++)for(int i=local.Left;i<local.Right;i++){
                    int ox=i+dx,oy=j+dy;
                    if(!bounds.Contains(ox,oy))continue;
                    int k=oy*W+ox;
                    // Reuse the clean centre even for the gaps between crests.
                    float sx=(ox-W/2f)/(W*.47f),sy=(oy-H/2f)/(H*.47f);
                    if(sx*sx+sy*sy<1||(output[k]&unchecked((int)0xff000000))!=0){
                        // A changed selection, new glyph or scroll invalidates the old source.
                        int before=sample[k],after=incoming[j*W+i];
                        if(Math.Abs((before&255)-(after&255))<32&&
                           Math.Abs(((before>>8)&255)-((after>>8)&255))<32&&
                           Math.Abs(((before>>16)&255)-((after>>16)&255))<32)
                            incoming[j*W+i]=before;
                    }
                }
            }
            Array.Copy(incoming,sample,N);
            left=l;top=t;bounds=local;ready=true;acquired=now;
            Position(baseLeft,baseTop,baseScale);
        }finally{Array.Clear(incoming,0,N);stage=0;}
    }
    void Position(double x,double y,double scale){
        dpi=scale;
        Width=W/dpi;Height=H/dpi;
        offsetX=left/dpi-x;offsetY=top/dpi-y;
        Canvas.SetLeft(this,offsetX);Canvas.SetTop(this,offsetY);
    }
    [DllImport("user32.dll")]static extern IntPtr GetDC(IntPtr window);
    [DllImport("user32.dll")]static extern int ReleaseDC(IntPtr window,IntPtr dc);
    [DllImport("gdi32.dll")]static extern bool BitBlt(IntPtr to,int x,int y,int w,int h,IntPtr from,int a,int b,uint flags);
    [DllImport("gdi32.dll")]static extern bool GdiFlush();
    bool Read(D.Rectangle r,int l,int t){
        using(var patch=new D.Bitmap(r.Width,r.Height,I.PixelFormat.Format32bppRgb)){
            using(var g=D.Graphics.FromImage(patch)){
                try{
                    // SRCCOPY | CAPTUREBLT includes the native layered taskbar.
                    var screen=GetDC(IntPtr.Zero);
                    if(screen==IntPtr.Zero)return false;
                    try{
                        var to=g.GetHdc();
                        try{
                            if(!BitBlt(to,0,0,r.Width,r.Height,screen,r.Left,r.Top,0x40CC0020)||!GdiFlush())return false;
                        }finally{g.ReleaseHdc(to);}
                    }finally{ReleaseDC(IntPtr.Zero,screen);}
                    var data=patch.LockBits(new D.Rectangle(0,0,r.Width,r.Height),I.ImageLockMode.ReadOnly,I.PixelFormat.Format32bppRgb);
                    int any=0;
                    try{
                        for(int j=0;j<r.Height;j++){
                            int at=(r.Top-t+j)*W+r.Left-l;
                            Marshal.Copy(IntPtr.Add(data.Scan0,j*data.Stride),incoming,at,r.Width);
                            for(int p=at;p<at+r.Width;p+=4)any|=incoming[p];
                        }
                    }finally{patch.UnlockBits(data);}
                    return (any&0xffffff)!=0;
                }finally{g.Clear(D.Color.Black);}
            }
        }
    }
    static int Lerp(int a,int b,int f){
        unchecked{
            int ia=256-f;
            return ((((a&0xff00ff)*ia+(b&0xff00ff)*f)>>8)&0xff00ff)|
                   ((((a&0xff00)*ia+(b&0xff00)*f)>>8)&0xff00);
        }
    }
    int Bent(float x,float y){
        int i=(int)x,j=(int)y,n=i+W*j;
        int fx=(int)(256*(x-i)),fy=(int)(256*(y-j));
        return Lerp(Lerp(sample[n],sample[n+1],fx),Lerp(sample[n+W],sample[n+W+1],fx),fy);
    }
    public void Render(float[] z,int cols,int rows){
        Consume();
        if(!ready)return;
        long now=clock.ElapsedMilliseconds;
        long age=Math.Max(now-activeAt,now-acquired);
        if(age>=190){Reset();return;}

        float fade=Smooth((190-age)/100f);
        float step=(float)(.5/dpi);
        float baseX=(float)offsetX*.5f-.5f+.5f*step;
        float baseY=(float)offsetY*.5f-.5f+.5f*step;
        const float bend=.68f;
        Array.Clear(output,0,N);
        for(int j=bounds.Top+1;j<bounds.Bottom-1;j++){
            float gy=baseY+j*step;
            int v=(int)gy;if(v<1||v>=rows-2)continue;
            float fy=gy-v,ry=(j-H/2f)/(H/2f);
            float edgeY=Smooth(Math.Min(j-bounds.Top,bounds.Bottom-1-j)/10f)*fade;
            for(int i=bounds.Left+1;i<bounds.Right-1;i++){
                float rx=(i-W/2f)/(W/2f);
                float m=Smooth((.87f-ry*ry-rx*rx)*1.30f)*edgeY*Smooth(Math.Min(i-bounds.Left,bounds.Right-1-i)/10f);
                if(m<.004f)continue;
                float gx=baseX+i*step;
                int u=(int)gx;if(u<1||u>=cols-2)continue;
                float fx=gx-u;
                int k=u+v*cols,q=k+cols;
                float a=(1-fx)*(1-fy),b=fx*(1-fy),c=(1-fx)*fy,d=fx*fy;
                float dx=a*(z[k+1]-z[k-1])+b*(z[k+2]-z[k])+c*(z[q+1]-z[q-1])+d*(z[q+2]-z[q]);
                float dy=a*(z[q]-z[k-cols])+b*(z[q+1]-z[k-cols+1])+c*(z[q+cols]-z[k])+d*(z[q+cols+1]-z[k+1]);
                int alpha=(int)(103*m*Smooth((Math.Abs(dx)+Math.Abs(dy)) * 2.7f));
                if(alpha<3)continue;
                float sx=i+bend*dx/(.85f+Math.Abs(dx)),sy=j+bend*dy/(.85f+Math.Abs(dy));
                if(sx<bounds.Left||sy<bounds.Top||sx>=bounds.Right-1||sy>=bounds.Bottom-1)continue;
                int rgb=Bent(sx,sy);
                // Preserve type and icon contours. Limit the contribution of a shifted
                // edge to 13 brightness levels in any individual colour channel.
                int orig=sample[i+j*W];
                int delta=Math.Max(Math.Abs((orig&255)-(rgb&255)),Math.Max(Math.Abs(((orig>>8)&255)-((rgb>>8)&255)),Math.Abs(((orig>>16)&255)-((rgb>>16)&255))));
                if(delta==0)continue;
                alpha=Math.Min(alpha,13*255/delta);
                output[i+j*W]=(alpha<<24)|Lerp(0,rgb,alpha);
            }
        }
        image.WritePixels(new Int32Rect(0,0,W,H),output,W*4,0);
    }
#if CHECK
    public void TestRejectedPatch(bool stale){
        allowed=new D.Rectangle(0,0,W,H);
        pendingBounds=allowed;pendingLeft=stale?0:1;pendingTop=0;
        incoming[0]=0x123456;requestedAt=clock.ElapsedMilliseconds-(stale?150:0);
        stage=2;Consume();
        if(!Clean)throw new InvalidOperationException("Obsolete sample survived");
    }
    public void AwaitTestSample(){System.Threading.SpinWait.SpinUntil(()=>stage!=1,300);}
    public int PeakDelta {
        get{
            int peak=0;
            for(int i=0;i<N;i++){
                int a=(int)((uint)output[i]>>24);
                int orig=Lerp(0,sample[i],a);
                for(int j=0;j<24;j+=8)peak=Math.Max(peak,Math.Abs(((orig>>j)&255)-((output[i]>>j)&255)));
            }
            return peak;
        }
    }
    public int VisiblePixels {get{return Array.FindAll(output,k=>k!=0).Length;}}
    public bool Clean {get{return stage==0&&!ready&&Array.TrueForAll(sample,k=>k==0)&&Array.TrueForAll(incoming,k=>k==0)&&VisiblePixels==0;}}
    public void GridTest(){
        left=0;top=0;Position(0,0,1);
        for(int j=0;j<H;j++)for(int i=0;i<W;i++)sample[i+j*W]=(i%14<3||j%14<3)?0x99ddff:0x0a2840;
        bounds=new D.Rectangle(0,0,W,H);acquired=activeAt=clock.ElapsedMilliseconds;ready=true;
    }
    public int Changed {get{
        int n=0;for(int i=0;i<N;i++)if(output[i]!=0&&Lerp(0,sample[i],(int)((uint)output[i]>>24))!=(output[i]&0xffffff))n++;
        return n;
    }}
#endif
}
