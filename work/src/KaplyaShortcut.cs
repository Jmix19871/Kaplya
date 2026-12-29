using System;
using System.IO;
using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Principal;

internal static class KaplyaShortcut {
    static readonly string Exe = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Kaplya", "Kaplya.exe");
    const string Title = "Запустить или закрыть Каплю (Alt+K)";
    [DllImport("shell32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
    static extern void SHChangeNotify(uint id,uint flags,string path,IntPtr other);
    [DllImport("user32.dll")] static extern bool RegisterHotKey(IntPtr hwnd,int id,uint mod,uint key);
    [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr hwnd,int id);
    static bool Free() {
        if (!RegisterHotKey(IntPtr.Zero,0x4B71,1,75)) return false;
        UnregisterHotKey(IntPtr.Zero,0x4B71);
        return true;
    }
    static string Read(object obj,string prop) {
        return (string)obj.GetType().InvokeMember(prop,BindingFlags.GetProperty,null,obj,null);
    }
    static void Write(object obj,string prop,string value) {
        obj.GetType().InvokeMember(prop,BindingFlags.SetProperty,null,obj,new object[]{value});
    }
    static void Save(object link) {
        link.GetType().InvokeMember("Save",BindingFlags.InvokeMethod,null,link,null);
    }
    internal static void OnLaunch() {
        if (String.Equals(Assembly.GetExecutingAssembly().Location,Exe,StringComparison.OrdinalIgnoreCase)) Sync(false);
    }
    internal static void AfterSetup(string common) {
        if (String.Equals(common,Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms),"Капля.lnk"),StringComparison.OrdinalIgnoreCase))
            Sync(!File.Exists(common) && !File.Exists(Exe));
    }
    static void Sync(bool remove) {
        object shell=null,link=null;
        try {
            using(var identity=WindowsIdentity.GetCurrent())
                if (identity.IsSystem || !Environment.UserInteractive) return;
            string folder=Environment.GetFolderPath(Environment.SpecialFolder.Programs);
            if (!Directory.Exists(folder) || (!remove && !File.Exists(Exe))) return;
            string path=Path.Combine(folder,"Капля.lnk");
            bool exists=File.Exists(path);
            if (!exists && remove) return;
            if (exists && (File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0) return;
            shell=Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
            link=shell.GetType().InvokeMember("CreateShortcut",BindingFlags.InvokeMethod,null,shell,new object[]{path});
            if (exists) {
                if (!String.Equals(Read(link,"TargetPath"),Exe,StringComparison.OrdinalIgnoreCase)) return;
                if (remove) {
                    if (Read(link,"Arguments")=="--toggle" && Read(link,"Description").StartsWith(Title,StringComparison.Ordinal)) {
                        File.Delete(path);
                        SHChangeNotify(4,0x2005,path,IntPtr.Zero);
                    }
                    return;
                }
            }
            string description=Title+" · "+FileVersionInfo.GetVersionInfo(Exe).FileVersion;
            if (exists && Read(link,"Arguments")=="--toggle" && Read(link,"Description")==description &&
                String.Equals(Read(link,"Hotkey"),"Alt+K",StringComparison.OrdinalIgnoreCase) && !Free()) return;
            Write(link,"TargetPath",Exe);
            Write(link,"WorkingDirectory",Path.GetDirectoryName(Exe));
            Write(link,"Description",description);
            Write(link,"IconLocation",Exe+",0");
            Write(link,"Arguments","--toggle");
            Write(link,"Hotkey","Alt+K");
            Save(link);
            SHChangeNotify(exists?0x2000u:2u,0x2005,path,IntPtr.Zero);
        } catch(Exception e) { Trace.WriteLine(e.Message); }
        finally {
            if(link!=null) Marshal.FinalReleaseComObject(link);
            if(shell!=null) Marshal.FinalReleaseComObject(shell);
        }
    }
}
