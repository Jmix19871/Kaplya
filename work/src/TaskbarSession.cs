using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;

// Only the small companion process changes taskbar state. It waits for an
// explicit release or the main process to exit, then restores Explorer.
sealed class TaskbarSession {
    const string StopName=@"Local\Kaplya-ReturnBar-34C92218";
    static readonly string marker=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "KaplyaDock","taskbar-"+Process.GetCurrentProcess().SessionId+".txt");
    [StructLayout(LayoutKind.Sequential)]struct BarData{
        public uint size;public IntPtr hwnd;public uint callback,edge;public int left,top,right,bottom;public IntPtr param;
    }
    [DllImport("shell32.dll")]static extern UIntPtr SHAppBarMessage(uint m,ref BarData b);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern IntPtr FindWindowEx(IntPtr parent,IntPtr last,string cls,string name);
    [DllImport("user32.dll")]static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")]static extern uint GetWindowThreadProcessId(IntPtr h,out int id);
    [DllImport("user32.dll")]static extern bool ShowWindowAsync(IntPtr h,int how);
    static IEnumerable<IntPtr> WindowsBars(){
        foreach(string name in new[]{"Shell_TrayWnd","Shell_SecondaryTrayWnd"}){
            var h=IntPtr.Zero;
            for(int i=0;i<32;i++){
                h=FindWindowEx(IntPtr.Zero,h,name,null);if(h==IntPtr.Zero)break;
                int pid;GetWindowThreadProcessId(h,out pid);
                bool shell=false;
                try{using(var p=Process.GetProcessById(pid))shell=p.ProcessName.Equals("explorer",StringComparison.OrdinalIgnoreCase);}
                catch(ArgumentException){}catch(InvalidOperationException){}catch(System.ComponentModel.Win32Exception){}
                if(shell)yield return h;
            }
        }
    }
    static int Mode(IntPtr h,int set=-1){
        var a=new BarData{size=(uint)Marshal.SizeOf(typeof(BarData)),hwnd=h,param=new IntPtr(set<0?0:set)};
        if(set>=0)SHAppBarMessage(10,ref a);
        return (int)(SHAppBarMessage(4,ref a).ToUInt64()&1);
    }
    public static bool Pending {get{return File.Exists(marker);}}
    public static bool Restore(){
        if(!Pending)return true;
        var mode=File.ReadAllText(marker).Trim();
        if(mode!="0"&&mode!="1")return false;
        int expected=mode=="1"?1:0;
        for(int i=0;i<12;i++){
            var bars=new List<IntPtr>(WindowsBars());
            if(bars.Count!=0){
                foreach(var h in bars)if(!IsWindowVisible(h))ShowWindowAsync(h,8);
                if(Mode(bars[0])!=expected)Mode(bars[0],expected);
                System.Threading.Thread.Sleep(90);
                if(bars.TrueForAll(h=>IsWindowVisible(h))&&Mode(bars[0])==expected){
                    File.Delete(marker);return true;
                }
            }
            Thread.Sleep(120);
        }
        return false;
    }
    public static bool RequestRestore(){
        EventWaitHandle ev;
        if(!EventWaitHandle.TryOpenExisting(StopName,out ev))return false;
        using(ev)return ev.Set();
    }
    public static int Watch(int pid){
        using(var self=Process.GetCurrentProcess())
        using(var parent=Process.GetProcessById(pid))
        using(var stop=EventWaitHandle.OpenExisting(StopName)){
            if(self.Id==pid||parent.HasExited||parent.SessionId!=self.SessionId||
                !String.Equals(parent.MainModule.FileName,self.MainModule.FileName,StringComparison.OrdinalIgnoreCase))return 2;
            if(stop.WaitOne(0)||!Restore())return 3;
            var bars=new List<IntPtr>(WindowsBars());
            if(bars.Count==0||!IsWindowVisible(bars[0]))return 4;
            int old=Mode(bars[0]);
            Directory.CreateDirectory(Path.GetDirectoryName(marker));
            File.WriteAllText(marker,old.ToString());
            try{
                if(parent.HasExited||stop.WaitOne(0))return 0;
                if(old==0)Mode(bars[0],1);
                int cycle=0;
                while(!parent.HasExited&&!stop.WaitOne(0)){
                    if(cycle++%12==0)bars=new List<IntPtr>(WindowsBars());
                    foreach(var h in bars)if(IsWindowVisible(h))ShowWindowAsync(h,0);
                    if(stop.WaitOne(85))break;
                }
            }finally{Restore();}
            return Pending?5:0;
        }
    }
    EventWaitHandle signal;
    Process worker;
    public bool Running {get{return worker!=null&&!worker.HasExited;}}
    public bool Started {get{return worker!=null;}}
    public void Begin(){
        if(Running)return;
        Finish();
        bool created;
        signal=new EventWaitHandle(false,EventResetMode.ManualReset,StopName,out created);
        if(!created){signal.Dispose();signal=null;throw new InvalidOperationException(Art.L("Предыдущая сессия ещё завершается."));}
        using(var self=Process.GetCurrentProcess()){
            try{worker=Process.Start(new ProcessStartInfo(self.MainModule.FileName,"--taskbar-session "+self.Id){
                UseShellExecute=false,CreateNoWindow=true,WorkingDirectory=Path.GetDirectoryName(self.MainModule.FileName)});}
            catch{signal.Dispose();signal=null;throw;}
        }
    }
    public void Finish(){
        if(signal!=null)signal.Set();
        if(worker!=null){
            bool ended=worker.WaitForExit(2700);
            worker.Dispose();worker=null;
            if(ended&&Pending)Restore();
        }
        if(signal!=null){signal.Dispose();signal=null;}
    }
}
