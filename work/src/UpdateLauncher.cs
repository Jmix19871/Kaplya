using System;
using System.IO;
using System.Diagnostics;
using System.Windows.Forms;

// Runs as the user, outside the installed directory. Only Windows Installer
// requests elevation. The package stays read-locked for the whole transaction.
static class UpdateLauncher {
    [STAThread] static int Main(){
        if(!Console.IsInputRedirected)return 2;
        bool en=false;
        try{
            var fields=(Console.ReadLine()??"").Split('|');
            if(fields.Length!=6)return 2;
            en=fields[4]=="en";
            int pid=Int32.Parse(fields[0]);
            var current=Version.Parse(fields[1]);var target=Version.Parse(fields[2]);
            if(current!=typeof(UpdateLauncher).Assembly.GetName().Version||target<=current)return 2;
            string dir=AppDomain.CurrentDomain.BaseDirectory;
            string msi=Path.Combine(dir,UpdatePackage.Name(target));
            using(var package=UpdatePackage.LockVerified(msi,target,fields[3],fields[5])){
                Process parent=null;
                try{parent=Process.GetProcessById(pid);}catch(ArgumentException){}
                if(parent!=null)using(parent){if(!parent.WaitForExit(20000))throw new TimeoutException();}
                var marker=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "KaplyaDock","taskbar-"+Process.GetCurrentProcess().SessionId+".txt");
                if(File.Exists(marker))throw new InvalidOperationException(en?"Taskbar restoration pending.":"Панель задач ещё не восстановлена.");
                string sys=Environment.SystemDirectory;
                var start=new ProcessStartInfo(Path.Combine(sys,"msiexec.exe"),"/i \""+msi+"\" /qb /norestart"){
                    UseShellExecute=true,Verb="runas",WorkingDirectory=sys
                };
                using(var process=Process.Start(start)){
                    process.WaitForExit();
                    int code=process.ExitCode;
                    if(code==1602)return code;
                    if(code!=0&&code!=3010&&code!=1641)throw new InvalidOperationException("Windows Installer: "+code);
                    if(code!=0)MessageBox.Show(en?"Restart Windows to complete the update.":"Для завершения обновления перезагрузите Windows.","Kaplya");
                }
            }
            return 0;
        }catch(System.ComponentModel.Win32Exception e)when(e.NativeErrorCode==1223){return 1223;}
        catch(Exception e){
            MessageBox.Show((en?"Update failed. ":"Не удалось установить обновление. ")+e.Message,"Kaplya",MessageBoxButtons.OK,MessageBoxIcon.Error);
            return 1;
        }
    }
}
