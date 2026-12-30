using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Globalization;
using System.Management;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;

internal sealed class KaplyaTelemetry {
    public double? cpu,watts,ct,ram,total,gpu,gt,vram,vtotal;
    public string gpuName,source;
    public DateTime at=DateTime.UtcNow;
    public double? RamPercent {get{return total.HasValue&&total.Value>0&&ram.HasValue?100*ram/total:null;}}
}
internal sealed class KaplyaProbe {
    [StructLayout(LayoutKind.Sequential)]struct FT{public uint Lo,Hi;public ulong Value{get{return ((ulong)Hi<<32)|Lo;}}}
    [StructLayout(LayoutKind.Sequential)]struct Mem{public uint Size,Load;public ulong Total,Available,TotalPage,AvailablePage,TotalVirtual,AvailableVirtual,Extended;}
    [DllImport("kernel32.dll")]static extern bool GetSystemTimes(out FT idle,out FT kernel,out FT user);
    [DllImport("kernel32.dll")]static extern bool GlobalMemoryStatusEx(ref Mem mem);
    ulong lastIdle,lastTotal;bool hasLast;DateTime gpuRetry=DateTime.MinValue;
    static double? Num(object value,double lo,double hi){
        if(value==null)return null;double x;
        string s=Convert.ToString(value,CultureInfo.InvariantCulture).Trim();
        if(!double.TryParse(s,NumberStyles.Float,CultureInfo.InvariantCulture,out x)&&!double.TryParse(s,NumberStyles.Float,CultureInfo.GetCultureInfo("ru-RU"),out x))return null;
        return Double.IsNaN(x)||Double.IsInfinity(x)||x<lo||x>hi?(double?)null:x;
    }
    public KaplyaTelemetry Base(){
        var r=new KaplyaTelemetry();
        FT i,k,u;if(GetSystemTimes(out i,out k,out u)){
            ulong idle=i.Value,total=k.Value+u.Value;
            if(hasLast&&total>lastTotal&&idle>=lastIdle)r.cpu=Math.Max(0,Math.Min(100,100*(1-(double)(idle-lastIdle)/(total-lastTotal))));
            lastIdle=idle;lastTotal=total;hasLast=true;
        }
        var m=new Mem{Size=(uint)Marshal.SizeOf(typeof(Mem))};
        if(GlobalMemoryStatusEx(ref m)&&m.Total>0&&m.Available<=m.Total){r.total=m.Total/1073741824.0;r.ram=(m.Total-m.Available)/1073741824.0;}
        if(DateTime.UtcNow<gpuRetry)return r;
        try{
            string f=new[]{Path.Combine(Environment.SystemDirectory,"nvidia-smi.exe"),Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),"NVIDIA Corporation","NVSMI","nvidia-smi.exe")}.FirstOrDefault(File.Exists);
            if(f==null){gpuRetry=DateTime.UtcNow.AddSeconds(15);return r;}
            var si=new ProcessStartInfo(f,"--query-gpu=name,utilization.gpu,temperature.gpu,memory.used,memory.total --format=csv,noheader,nounits"){UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,WindowStyle=ProcessWindowStyle.Hidden,WorkingDirectory=Path.GetDirectoryName(f)};
            using(var process=Process.Start(si)){
                if(process==null)return r;
                var output=process.StandardOutput.ReadToEndAsync();
                if(!process.WaitForExit(1400)){try{process.Kill();}catch{}gpuRetry=DateTime.UtcNow.AddSeconds(10);return r;}
                if(process.ExitCode!=0||!output.Wait(300)){gpuRetry=DateTime.UtcNow.AddSeconds(10);return r;}
                foreach(var line in output.Result.Split(new[]{'\r','\n'},StringSplitOptions.RemoveEmptyEntries)){
                    var a=line.Split(',');int n=a.Length;if(n<5)continue;
                    r.gpu=Num(a[n-4],0,100);r.gt=Num(a[n-3],-40,150);
                    if(!r.gpu.HasValue&&!r.gt.HasValue)continue;
                    r.gpuName=String.Join(",",a.Take(n-4)).Trim();r.vram=Num(a[n-2],0,1048576)/1024;r.vtotal=Num(a[n-1],1,1048576)/1024;break;
                }
            }
        }catch{gpuRetry=DateTime.UtcNow.AddSeconds(15);}
        return r;
    }
    static void ReadWmi(string ns,string query,Action<ManagementBaseObject> read){
        using(var searcher=new ManagementObjectSearcher(new ManagementScope(ns),new ObjectQuery(query),new EnumerationOptions{ReturnImmediately=true,Rewindable=false,Timeout=TimeSpan.FromMilliseconds(700)}))
        using(var rows=searcher.Get())foreach(ManagementBaseObject row in rows)using(row){try{read(row);}catch{}}
    }
    static void Export(KaplyaTelemetry r,string ns){
        double? t=null,w=null,gt=null,gpu=null;int rank=0;
        ReadWmi("root\\"+ns,"SELECT Name,SensorType,Identifier,Value FROM Sensor",row=>{
            var id=Convert.ToString(row["Identifier"]).ToLowerInvariant();var name=Convert.ToString(row["Name"]).ToLowerInvariant();var type=Convert.ToString(row["SensorType"]).ToLowerInvariant();
            bool cpu=id.StartsWith("/amdcpu/0/")||id.StartsWith("/intelcpu/0/")||id.StartsWith("/cpu/0/");
            bool g=id.StartsWith("/gpu-nvidia/0/")||id.StartsWith("/gpu-amd/0/")||id.StartsWith("/gpu-intel/0/")||id.StartsWith("/nvidiagpu/0/");
            if(cpu&&type=="power"&&(name=="cpu package"||name=="package"||name=="cpu package power"))w=Num(row["Value"],0,1500)??w;
            if(cpu&&type=="temperature"){
                int q=name.Contains("tctl/tdie")?4:name.Contains("cpu package")?3:name.Contains("tctl")?2:name=="cpu core max"?1:0;
                var a=Num(row["Value"],-40,160);if(q>rank&&a.HasValue){rank=q;t=a;}
            }
            if(g&&name=="gpu core"&&type=="temperature")gt=Num(row["Value"],-40,160)??gt;
            if(g&&name=="gpu core"&&type=="load")gpu=Num(row["Value"],0,100)??gpu;
        });
        r.ct=r.ct??t;r.watts=r.watts??w;r.gt=r.gt??gt;r.gpu=r.gpu??gpu;
        if(t.HasValue||w.HasValue||gt.HasValue||gpu.HasValue)r.source=r.source??ns;
    }
    static void Aida(KaplyaTelemetry r){
        var processes=Process.GetProcessesByName("aida64");
        try{if(processes.Length==0)return;}finally{foreach(var proc in processes)proc.Dispose();}
        var d=new Dictionary<string,object>(StringComparer.OrdinalIgnoreCase);
        var keys=new[]{"TCPUPKG","TCPUTCTL","TCPUDIO","TCPU","PCPUPKG","PCPU","TGPU1DIO","TGPU1","SGPU1UTI"};
        try{using(var key=Registry.CurrentUser.OpenSubKey(@"Software\FinalWire\AIDA64\SensorValues",false))if(key!=null)foreach(var k in keys){var v=key.GetValue(k);if(v!=null)d[k]=v;}}catch{}
        try{ReadWmi("root\\WMI","SELECT ID,Value FROM AIDA64_SensorValues",row=>{string id=Convert.ToString(row["ID"]);if(keys.Contains(id,StringComparer.OrdinalIgnoreCase))d[id]=row["Value"];});}catch{}
        Func<string,double,double,double?> get=(id,lo,hi)=>d.ContainsKey(id)?Num(d[id],lo,hi):null;
        var t=get("TCPUPKG",-40,160)??get("TCPUTCTL",-40,160)??get("TCPUDIO",-40,160)??get("TCPU",-40,160);var w=get("PCPUPKG",0,1500)??get("PCPU",0,1500);var gt=get("TGPU1DIO",-40,160)??get("TGPU1",-40,160);var gl=get("SGPU1UTI",0,100);
        r.ct=r.ct??t;r.watts=r.watts??w;r.gt=r.gt??gt;r.gpu=r.gpu??gl;
        if(t.HasValue||w.HasValue||gt.HasValue||gl.HasValue)r.source=r.source??"AIDA64";
    }
    public KaplyaTelemetry Sensors(){
        var r=new KaplyaTelemetry();try{Export(r,"LibreHardwareMonitor");}catch{}
        if(!r.watts.HasValue||!r.ct.HasValue)try{Export(r,"OpenHardwareMonitor");}catch{}
        if(!r.watts.HasValue||!r.ct.HasValue||!r.gt.HasValue||!r.gpu.HasValue)try{Aida(r);}catch{}
        return r;
    }
}
partial class Dock {
    readonly KaplyaProbe hwProbe=new KaplyaProbe();
    static string ReadHardwareCpuName(){
        try{
            using(var key=Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\CentralProcessor\0",false)){
                return Convert.ToString(key==null?null:key.GetValue("ProcessorNameString")).Trim();
            }
        }catch{return "";}
    }
    readonly string hwCpuName=ReadHardwareCpuName();
    readonly DispatcherTimer hwTimer=new DispatcherTimer{Interval=TimeSpan.FromSeconds(2)};
    readonly DispatcherTimer hwClick=new DispatcherTimer();
    void CancelHardwareClick(){hwClick.Stop();}
    KaplyaTelemetry hwBase=new KaplyaTelemetry(),hwSensors=new KaplyaTelemetry();
    bool hwBusy,hwSensorBusy,hwClosed;DateTime hwNextSensors=DateTime.MinValue;
    TextBlock[] hwLabels,hwDetails;Border[] hwBars;Canvas[] hwCharts;TextBlock hwHint;
    readonly Queue<double?>[] hwHistory={new Queue<double?>(),new Queue<double?>(),new Queue<double?>()};
    readonly string[] hwColors={"8EEBFF","C1A8FF","9AF6CE"};
    static string Hw(double? x,string suffix="",int digits=0){return x.HasValue?x.Value.ToString(digits==0?"0":"0.0",CultureInfo.GetCultureInfo("ru-RU"))+suffix:"—";}
    void SetupHardwareIsland(){
        hwTimer.Tick+=(s,e)=>RefreshHardware();
        hwClick.Interval=TimeSpan.FromMilliseconds(System.Windows.Forms.SystemInformation.DoubleClickTime+25);
        hwClick.Tick+=(s,e)=>{hwClick.Stop();if(!closing&&!hwClosed&&!pinDragActive&&!islandDragActive&&pref.HardwareIsland)Open("hardware");};
        Loaded+=(s,e)=>{hwTimer.Start();RefreshHardware();};
        Closed+=(s,e)=>{hwClosed=true;hwTimer.Stop();CancelHardwareClick();};
    }
    async void RefreshHardware(){
        if(hwClosed||!pref.HardwareIsland)return;
        if(!hwSensorBusy&&DateTime.UtcNow>=hwNextSensors)ReadHardwareSensors();
        if(hwBusy)return;hwBusy=true;
        try{
            var r=await Task.Run(()=>hwProbe.Base());if(hwClosed)return;hwBase=r;
            var vals=new[]{r.cpu,r.RamPercent,r.gpu??hwSensors.gpu};
            for(int j=0;j<3;j++){hwHistory[j].Enqueue(vals[j]);while(hwHistory[j].Count>30)hwHistory[j].Dequeue();}
            PaintHardware();
        }catch{}finally{hwBusy=false;}
    }
    async void ReadHardwareSensors(){
        hwSensorBusy=true;try{var r=await Task.Run(()=>hwProbe.Sensors());if(hwClosed)return;hwSensors=r;hwNextSensors=DateTime.UtcNow.AddSeconds(r.source==null?15:2);PaintHardware();}
        catch{hwNextSensors=DateTime.UtcNow.AddSeconds(15);}finally{hwSensorBusy=false;}
    }
    FrameworkElement HardwareTile(int h,bool small){
        double width=small?220:268,part=(width-32)/3;
        var row=Art.Row();row.HorizontalAlignment=HorizontalAlignment.Center;
        hwLabels=new TextBlock[3];hwBars=new Border[3];
        string[] names={"CPU","RAM","GPU"};
        for(int j=0;j<3;j++){
            var col=new StackPanel{Width=part,Margin=new Thickness(2,0,2,0),VerticalAlignment=VerticalAlignment.Center,ClipToBounds=true};
            col.Children.Add(Art.Txt(Art.L(names[j]),small?9:10,hwColors[j],true));
            var val=Art.Txt("—",small?9.5:11,"FFFFFF",true);val.MaxWidth=part-1;val.TextTrimming=TextTrimming.CharacterEllipsis;val.TextWrapping=TextWrapping.NoWrap;hwLabels[j]=val;col.Children.Add(val);
            var bar=new Grid{Width=part-8,Height=3,HorizontalAlignment=HorizontalAlignment.Left,Margin=new Thickness(0,3,0,0)};
            bar.Children.Add(new Border{Background=Art.B(Art.LightTheme&&!SystemParameters.HighContrast?"30305C78":"28FFFFFF"),CornerRadius=new CornerRadius(2)});
            hwBars[j]=new Border{Background=Art.TextB(hwColors[j]),CornerRadius=new CornerRadius(2),HorizontalAlignment=HorizontalAlignment.Left,Width=0};bar.Children.Add(hwBars[j]);col.Children.Add(bar);row.Children.Add(col);
        }
        bool suppressClick=false;
        var hint=Art.English?"Performance · double-click: Task Manager":"Производительность · двойное нажатие: Диспетчер задач";
        var b=Art.Btn(row,hint,width,h,()=>{
            if(suppressClick){suppressClick=false;return;}
            if(closing||pinDragActive||islandDragActive)return;
            CancelHardwareClick();hwClick.Start();
        },pref.Motion,false,false,true);
        b.PreviewMouseLeftButtonDown+=(sender,e)=>{
            suppressClick=e.ClickCount>=2;
            if(!suppressClick)return;
            CancelHardwareClick();e.Handled=true;
            if(e.ClickCount==2&&!closing&&!pinDragActive&&!islandDragActive)
                Run(Path.Combine(Environment.SystemDirectory,"Taskmgr.exe"));
        };
        b.PreviewKeyDown+=(sender,e)=>{if(e.Key==Key.Enter||e.Key==Key.Space)suppressClick=false;};
        b.Unloaded+=(sender,e)=>CancelHardwareClick();
        PaintHardware();return b;
    }
    void HardwarePanel(){
        hwDetails=new TextBlock[3];hwCharts=new Canvas[3];
        string[] names={"ПРОЦЕССОР","ОПЕРАТИВНАЯ ПАМЯТЬ","ВИДЕОКАРТА"};
        for(int j=0;j<3;j++){
            var card=new Border{Margin=new Thickness(0,3,0,5),Padding=new Thickness(13,8,13,8),CornerRadius=new CornerRadius(17),Background=Art.B("19FFFFFF"),BorderBrush=Art.B("38D7F6FF"),BorderThickness=new Thickness(1)};
            var grid=new Grid();grid.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(1,GridUnitType.Star)});grid.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(110)});
            var stack=new StackPanel();stack.Children.Add(Art.Txt(Art.L(names[j]),11,hwColors[j],true));
            var detail=Art.Txt("—",14,"F5FAFF",true);detail.TextWrapping=TextWrapping.Wrap;detail.TextTrimming=TextTrimming.None;detail.Margin=new Thickness(0,4,8,0);hwDetails[j]=detail;stack.Children.Add(detail);grid.Children.Add(stack);
            var chart=new Canvas{Height=42,Width=104,VerticalAlignment=VerticalAlignment.Center,ClipToBounds=true};hwCharts[j]=chart;Grid.SetColumn(chart,1);grid.Children.Add(chart);card.Child=grid;content.Children.Add(card);
        }
        hwHint=Art.Txt(Art.L("Датчики обновляются каждые 2 с"),12,"C5DCEC");hwHint.TextWrapping=TextWrapping.Wrap;hwHint.TextTrimming=TextTrimming.None;hwHint.Margin=new Thickness(5,6,5,4);content.Children.Add(hwHint);PaintHardware();RefreshHardware();
    }
    void PaintHardware(){
        if(hwClosed)return;
        var r=hwBase;var s=DateTime.UtcNow-hwSensors.at<TimeSpan.FromSeconds(20)?hwSensors:new KaplyaTelemetry();
        double? gpu=r.gpu??s.gpu,gt=r.gt??s.gt;
        var vals=new[]{r.cpu,r.RamPercent,gpu};
        if(hwLabels!=null){
            hwLabels[0].Text=(s.watts.HasValue?Hw(s.watts,Art.L("Вт")):Hw(r.cpu,"%"))+" · "+Hw(s.ct,"°");
            hwLabels[1].Text=Hw(r.ram,"",1)+"/"+Hw(r.total,Art.L("ГБ"));
            hwLabels[2].Text=Hw(gpu,"%")+" · "+Hw(gt,"°");
            for(int j=0;j<3;j++){var bar=hwBars[j].Parent as Grid;if(bar!=null)hwBars[j].Width=bar.Width*Math.Max(0,Math.Min(100,vals[j]??0))/100;hwBars[j].Opacity=vals[j].HasValue?1:0;}
        }
        if(page!="hardware"||panel==null||hwDetails==null)return;
        hwDetails[0].Text=(String.IsNullOrWhiteSpace(hwCpuName)?"":hwCpuName+"\n")+
            (Art.English?"Power: ":"Мощность: ")+(s.watts.HasValue?Hw(s.watts,Art.L(" Вт")):(Art.English?"unavailable":"нет данных"))+
            "\n"+(Art.English?"Temperature: ":"Температура: ")+(s.ct.HasValue?Hw(s.ct," °C"):(Art.English?"unavailable":"нет данных"))+
            Art.L("\nЗагрузка: ")+Hw(r.cpu,"%");
        hwDetails[1].Text=Hw(r.ram,"",1)+" / "+Hw(r.total,Art.L(" ГБ"))+Art.L("\nЗанято: ")+Hw(r.RamPercent,"%");
        hwDetails[2].Text=(String.IsNullOrWhiteSpace(r.gpuName)?"":r.gpuName+"\n")+Hw(gpu,"%")+"   "+Hw(gt," °C")+(r.vram.HasValue?"\nVRAM: "+Hw(r.vram,"",1)+" / "+Hw(r.vtotal,Art.L(" ГБ")):"");
        for(int j=0;j<3;j++){
            var canvas=hwCharts[j];canvas.Children.Clear();var a=hwHistory[j].ToArray();System.Windows.Shapes.Polyline line=null;
            for(int i=0;i<a.Length;i++){if(!a[i].HasValue){line=null;continue;}if(line==null){line=new System.Windows.Shapes.Polyline{Stroke=Art.TextB(hwColors[j]),StrokeThickness=1.8};canvas.Children.Add(line);}line.Points.Add(new Point((30-a.Length+i)*103/29.0,40-38*Math.Max(0,Math.Min(100,a[i].Value))/100));}
        }
        if(hwHint!=null)hwHint.Text=Art.L("Обновление каждые 2 с · локальные датчики")+(String.IsNullOrEmpty(s.source)?"":" · "+s.source)+
            ((!s.ct.HasValue||!s.watts.HasValue)?(Art.English?
                "\nWindows does not provide desktop CPU package temperature/power through ordinary performance counters. For these readings, run a supported sensor monitor and enable its local WMI export (LibreHardwareMonitor/OpenHardwareMonitor) or WMI/Registry export (AIDA64). No estimate is substituted.":
                "\nWindows не предоставляет температуру и мощность CPU через обычные счётчики производительности. Для этих показаний запустите монитор датчиков и включите локальный WMI (LibreHardwareMonitor/OpenHardwareMonitor) или WMI/Registry (AIDA64). Значения не подменяются оценками."):"");
    }
}



