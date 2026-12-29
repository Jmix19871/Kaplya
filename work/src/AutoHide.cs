using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Threading;
using Forms=System.Windows.Forms;

// This feature moves only Kaplya's own window; it never changes other windows
// or the Windows taskbar. The fullscreen detection in Dock.Refresh stays intact.
partial class Dock
{
    readonly DispatcherTimer edgeTimer = new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(30)};
    double edgeFraction; // 0 = normal dock position; 1 = fully beyond selected edge
    bool edgeLastExternalBusy;
    long edgeHoldUntil;
    readonly Stopwatch edgeClock=Stopwatch.StartNew();
    static readonly int edgeSelfPid=Process.GetCurrentProcess().Id;

    [DllImport("user32.dll",CharSet=CharSet.Unicode,EntryPoint="GetClassNameW")]
    static extern int EdgeClassName(IntPtr hwnd,StringBuilder text,int size);
    [DllImport("user32.dll",EntryPoint="GetWindowThreadProcessId")]
    static extern uint EdgeWindowPid(IntPtr hwnd,out int pid);
    [DllImport("user32.dll",EntryPoint="GetShellWindow")]
    static extern IntPtr EdgeShellWindow();

    void SetupEdgeAutoHide()
    {
        edgeTimer.Tick+=(s,e)=>{
            try{EdgeTick();}
            catch(Exception err){
                Debug.WriteLine("Kaplya auto-hide: "+err);
                edgeTimer.Stop();
                if(!closing&&!hidden)EdgeShowNow();
            }
        };
        Loaded+=(s,e)=>{if(!closing)edgeTimer.Start();};
        Closed+=(s,e)=>edgeTimer.Stop();
    }

    // Reuse existing DPI-scaled normal position. Slide past the actual monitor
    // boundary, not just its work area (the Windows taskbar may be visible).
    double EdgePositionTop()
    {
        double normal=pref.Top?area.Top+12:area.Bottom-Height-12;
        if(screen==null||edgeFraction<=0)return normal;
        var b=screen.Bounds;
        double scale=Scale>0?Scale:1;
        double outside=pref.Top?b.Top/scale-Height-1:b.Bottom/scale+1;
        return normal+(outside-normal)*edgeFraction;
    }

    bool EdgeForegroundBusy()
    {
        IntPtr fg=Native.GetForegroundWindow();
        if(fg==IntPtr.Zero||fg==EdgeShellWindow()){
            edgeLastExternalBusy=false;
            return false;
        }
        int pid;
        EdgeWindowPid(fg,out pid);
        if(fg==H||pid==edgeSelfPid)return edgeLastExternalBusy;
        var name=new StringBuilder(128);
        EdgeClassName(fg,name,name.Capacity);
        string cls=name.ToString();
        if(cls=="Progman"||cls=="WorkerW"||cls=="SHELLDLL_DefView"){
            edgeLastExternalBusy=false;
            return false;
        }
        if(cls=="Shell_TrayWnd"||cls=="Shell_SecondaryTrayWnd")return edgeLastExternalBusy;
        if(!Native.IsWindow(fg)||Native.IsIconic(fg)){
            edgeLastExternalBusy=false;
            return false;
        }
        // Do not hide a dock on the desktop of a different monitor.
        edgeLastExternalBusy=screen!=null && Forms.Screen.FromHandle(fg).DeviceName==screen.DeviceName;
        return edgeLastExternalBusy;
    }

    void EdgeShowNow()
    {
        edgeHoldUntil=edgeClock.ElapsedMilliseconds+950;
        edgeFraction=0;
        if(!closing&&!hidden&&!IsVisible)Show();
        if(screen!=null&&!closing)Position();
    }

    void EdgeTick()
    {
        if(!started||closing||hidden||screen==null||area.Width<1||Scale<=0)return;
        if(!pref.EdgeAutoHide&&edgeFraction==0&&IsVisible)return;
        bool busy=EdgeForegroundBusy();
        var b=screen.Bounds;
        var p=Forms.Cursor.Position;
        double center=b.Left+b.Width/2.0;
        double range=Math.Min(b.Width/2.0,Width*Scale/2+14);
        bool overX=p.X>=b.Left&&p.X<b.Right&&Math.Abs(p.X-center)<=range;
        double distance=pref.Top?p.Y-b.Top:b.Bottom-1-p.Y;
        double gap=pref.Top?Math.Max(0,area.Top*Scale-b.Top):Math.Max(0,b.Bottom-area.Bottom*Scale);
        bool atEdge=overX&&distance>=0&&distance<=3;
        bool near=overX&&distance>=0&&distance<=gap+Height*Scale+25;
        long now=edgeClock.ElapsedMilliseconds;

        bool forceVisible=!pref.EdgeAutoHide||!busy||panel!=null||dialog||pinMenuOpen||pinDragActive;
        if(forceVisible){
            // Leave a short grace period when switching from desktop to an app.
            edgeHoldUntil=now+650;
        }else if(atEdge || (edgeFraction<.98&&IsMouseOver) ||
                 (near && edgeHoldUntil>now && edgeFraction<.98)){
            edgeHoldUntil=now+750;
        }
        double target=forceVisible||edgeHoldUntil>now?0:1;

        // A fully hidden window must be shown before it slides back. ShowActivated
        // is already false on GlassWindow's dock, so normal typing is not stolen.
        if(target==0&&!IsVisible){
            Show();
            Position();
        }
        double next=target;
        if(pref.Motion&&SystemParameters.ClientAreaAnimation){
            next=edgeFraction+(target-edgeFraction)*.27;
            if(Math.Abs(next-target)<.015)next=target;
        }
        if(Math.Abs(next-edgeFraction)>.0001){
            edgeFraction=next;
            Position();
        }
        if(target==1&&edgeFraction>=1&&IsVisible){
            // No off-screen window is left on an adjacent vertical monitor.
            Hide();
        }
    }
}


