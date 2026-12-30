using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Windows;
using System.Windows.Controls;
using System.Diagnostics;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Runtime.InteropServices;
using System.Collections.Generic;
using System.Text;

partial class Dock {
    internal sealed class ReleaseOffer {
        internal Version Version;
        internal string Url,Msi,Hash,Source,Signature;
    }
    static string U(string ru,string en){return Art.English?en:ru;}
    internal static ReleaseOffer ParseRelease(string source,string raw){
        var fields=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
        foreach(var line in raw.Split(new[]{'\r','\n'},StringSplitOptions.RemoveEmptyEntries)){
            int sep=line.IndexOf('=');
            if(sep<=0)continue;
            string key=line.Substring(0,sep).Trim();
            if(fields.ContainsKey(key))throw new InvalidDataException(U("Повтор поля манифеста.","Duplicate field."));
            fields.Add(key,line.Substring(sep+1).Trim());
        }
        if(!fields.TryGetValue("version",out string value)||!Version.TryParse(value,out Version v)||
           !fields.TryGetValue("url",out string page)||!ReleaseHttps(page))
            throw new InvalidDataException(Art.L("Некорректное описание версии."));
        var offer=new ReleaseOffer{Source=source,Url=page,Version=new Version(v.Major,v.Minor,Math.Max(0,v.Build),Math.Max(0,v.Revision))};
        if(!fields.ContainsKey("msi_url")&&!fields.ContainsKey("sha256")){
            if(source==UpdatePackage.Feed&&page!=UpdatePackage.Repo+"tag/v"+offer.Version.ToString(3))
                throw new InvalidDataException("Invalid release link.");
            return offer;
        }
        if(!fields.TryGetValue("msi_url",out string download)||!fields.TryGetValue("sha256",out string hash)||
           !UpdatePackage.ValidHash(hash)||v.Build<0||v.Revision>0||v.Major>255||v.Minor>255||v.Build>65535||
           download!=UpdatePackage.Link(v)||page!=UpdatePackage.Repo+"tag/v"+v.ToString(3))
            throw new InvalidDataException(U("Недопустимый адрес или SHA-256 релиза.","Invalid release URL or SHA-256."));
        // A custom feed cannot authorize an installation, even if it supplies a hash.
        if(source==UpdatePackage.Feed){
            if(!fields.TryGetValue("signature",out string sig)){
                // Old, already superseded manifests are readable, never installable.
                if(offer.Version<=KaplyaVersion)return offer;
                throw new InvalidDataException(U("Нет подписи обновления.","Missing update signature."));
            }
            if(!UpdatePackage.Authentic(offer.Version,hash,sig))
                throw new InvalidDataException(U("Подпись обновления недействительна.","Invalid update signature."));
            offer.Msi=download;offer.Hash=hash;offer.Signature=sig;
        }
        return offer;
    }
    internal static bool AssetRedirect(Uri u){
        return u!=null&&u.IsAbsoluteUri&&u.Scheme=="https"&&u.IsDefaultPort&&u.UserInfo.Length==0&&
            u.Fragment.Length==0&&u.Host=="release-assets.githubusercontent.com"&&
            u.AbsolutePath.StartsWith("/github-production-release-asset/",StringComparison.Ordinal);
    }
    static async Task Fetch(ReleaseOffer offer,string path,IProgress<long> progress,CancellationToken cancel){
        if(offer.Source!=UpdatePackage.Feed||offer.Msi!=UpdatePackage.Link(offer.Version)||!UpdatePackage.Authentic(offer.Version,offer.Hash,offer.Signature))
            throw new InvalidDataException("Untrusted release.");
        using(var handler=new HttpClientHandler{UseCookies=false,AllowAutoRedirect=false,SslProtocols=System.Security.Authentication.SslProtocols.Tls12})
        using(var client=new HttpClient(handler))
        using(var timeout=CancellationTokenSource.CreateLinkedTokenSource(cancel)){
            timeout.CancelAfter(TimeSpan.FromMinutes(3));
            var token=timeout.Token;
            client.DefaultRequestHeaders.UserAgent.ParseAdd("Kaplya/"+KaplyaVersion.ToString(3));
            var uri=new Uri(offer.Msi);
            for(int hop=0;hop<=1;hop++){
                using(var response=await client.GetAsync(uri,HttpCompletionOption.ResponseHeadersRead,token).ConfigureAwait(false)){
                    if(hop==0&&((int)response.StatusCode==302||(int)response.StatusCode==307)&&AssetRedirect(response.Headers.Location)){
                        uri=response.Headers.Location;continue;
                    }
                    if(response.StatusCode!=HttpStatusCode.OK)throw new InvalidDataException("GitHub HTTP "+(int)response.StatusCode);
                    long length=response.Content.Headers.ContentLength??-1;
                    if(length>UpdatePackage.Limit||length==0)throw new InvalidDataException("MSI size");
                    using(var input=await response.Content.ReadAsStreamAsync().ConfigureAwait(false))
                    using(var stop=token.Register(()=>input.Dispose()))
                    using(var output=new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.None,65536,true)){
                        byte[] buffer=new byte[65536];int n;long total=0;
                        while((n=await input.ReadAsync(buffer,0,buffer.Length,token).ConfigureAwait(false))>0){
                            total+=n;if(total>UpdatePackage.Limit)throw new InvalidDataException("MSI size");
                            await output.WriteAsync(buffer,0,n,token).ConfigureAwait(false);
                            progress.Report(length>0?total*100/length:-total);
                        }
                        if(total==0||(length>0&&total!=length))throw new InvalidDataException("Incomplete MSI");
                    }
                    return;
                }
            }
        }
    }

    [ComImport,Guid("73DB1241-1E85-4581-8E4F-A81E1D0F8C57"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAttachmentExecute {
        void SetClientTitle([MarshalAs(UnmanagedType.LPWStr)]string title);
        void SetClientGuid(ref Guid guid);
        void SetLocalPath([MarshalAs(UnmanagedType.LPWStr)]string path);
        void SetFileName([MarshalAs(UnmanagedType.LPWStr)]string name);
        void SetSource([MarshalAs(UnmanagedType.LPWStr)]string url);
        void SetReferrer([MarshalAs(UnmanagedType.LPWStr)]string url);
        void CheckPolicy();
        void Prompt(IntPtr owner,int prompt,out int action);
        void Save();
    }
    static void CheckAttachment(string path,string source){
        var attachment=(IAttachmentExecute)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("4125DD96-E03A-4103-8F70-E0597D803B9C")));
        try{attachment.SetLocalPath(path);attachment.SetSource(source);attachment.Save();}
        finally{Marshal.FinalReleaseComObject(attachment);}
    }
    internal sealed class PendingUpdate:IDisposable {
        internal readonly ReleaseOffer Offer;
        internal readonly string Dir,FileName,Launcher;
        FileStream locked,worker;
        bool started;
        internal PendingUpdate(ReleaseOffer offer){
            Offer=offer;
            Dir=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"KaplyaDock","Updates",Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Dir);
            FileName=Path.Combine(Dir,UpdatePackage.Name(offer.Version));
            Launcher=Path.Combine(Dir,"KaplyaUpdate.exe");
        }
        internal async Task Download(IProgress<long> progress,CancellationToken cancel){
            await Fetch(Offer,FileName,progress,cancel).ConfigureAwait(false);
            cancel.ThrowIfCancellationRequested();
            // Attachment Services requires a COM apartment with STA semantics.
            Exception failure=null;
            var scan=new Thread(()=>{try{CheckAttachment(FileName,Offer.Msi);}catch(Exception e){failure=e;}});
            scan.SetApartmentState(ApartmentState.STA);
            scan.Start();scan.Join();
            if(failure!=null)throw failure;
            cancel.ThrowIfCancellationRequested();
            Validate();
        }
        internal void Validate(){
            locked=UpdatePackage.LockVerified(FileName,Offer.Version,Offer.Hash,Offer.Signature);
            using(var data=Assembly.GetExecutingAssembly().GetManifestResourceStream("Kaplya.UpdateLauncher.exe")){
                using(var output=new FileStream(Launcher,FileMode.CreateNew,FileAccess.Write,FileShare.None))data.CopyTo(output);
                worker=File.Open(Launcher,FileMode.Open,FileAccess.Read,FileShare.Read);
                data.Position=0;
                if(UpdatePackage.Digest(data)!=UpdatePackage.Digest(worker))throw new InvalidDataException("Launcher mismatch");
            }
        }
        internal void Launch(Version current){
            if(locked==null||worker==null||Offer.Version<=current||TaskbarSession.Pending)throw new InvalidOperationException(U("Не удалось подготовить обновление.","Update not ready."));
            using(var p=Process.Start(new ProcessStartInfo(Launcher){UseShellExecute=false,RedirectStandardInput=true,CreateNoWindow=true,WorkingDirectory=Dir})){
                using(var input=p.StandardInput)input.WriteLine(Process.GetCurrentProcess().Id+"|"+current+"|"+Offer.Version+"|"+Offer.Hash+"|"+(Art.English?"en":"ru")+"|"+Offer.Signature);
                started=true;
            }
        }
        public void Dispose(){
            if(locked!=null)locked.Dispose();
            if(worker!=null)worker.Dispose();
            if(!started){
                try{File.Delete(FileName);File.Delete(Launcher);Directory.Delete(Dir);}catch(IOException){}catch(UnauthorizedAccessException){}
            }
        }
    }
    PendingUpdate ready;
    bool updating;
    internal void AfterShutdown(){
        if(ready==null)return;
        using(ready)try{ready.Launch(KaplyaVersion);}
        catch(Exception e){System.Windows.Forms.MessageBox.Show(e.Message,"Kaplya");}
    }
    async Task ApplyOffer(ReleaseOffer offer,GlassWindow owner,TextBlock state,ProgressBar bar,Button check,Button update){
        if(updating||offer==null||offer.Source!=pref.UpdateFeed||offer.Version<=KaplyaVersion)return;
        if(offer.Msi==null){
            var address=new Uri(offer.Url);
            if(MessageBox.Show(owner,U("Нет подписанного пакета. Открыть сайт в браузере?\n","No signed package. Open the website in a browser?\n")+address.GetLeftPart(UriPartial.Authority),
                "Kaplya",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)==MessageBoxResult.Yes)Run(offer.Url);
            return;
        }
        dialog=true;updating=true;check.IsEnabled=update.IsEnabled=false;
        PendingUpdate pending=null;
        using(var cancel=new CancellationTokenSource()){
            EventHandler closed=(s,e)=>cancel.Cancel();
            owner.Closed+=closed;
            try{
                string version=offer.Version.ToString(3);
                string question=U("Скачать и установить Каплю "+version+" из GitHub Jmix19871/Kaplya?\n\nПосле проверки файла Капля закроется и вернёт панель задач Windows. Подтвердите установку в окне Windows.",
                    "Download and install Kaplya "+version+" from GitHub Jmix19871/Kaplya?\n\nAfter verification Kaplya will close and restore the Windows taskbar. Confirm installation in Windows.");
                if(MessageBox.Show(owner,question,"Kaplya",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
                cancel.Token.ThrowIfCancellationRequested();
                bar.Visibility=Visibility.Visible;bar.Value=0;bar.IsIndeterminate=true;
                state.Text=U("Загрузка MSI…","Downloading MSI…");
                var progress=new Progress<long>(n=>{
                    if(!updating||owner!=panel||cancel.IsCancellationRequested)return;
                    bar.IsIndeterminate=n<0;
                    if(n>=0)bar.Value=n;
                    state.Text=n==100?U("Проверка SHA-256 и версии MSI…","Verifying SHA-256 and MSI version…"):
                        U("Загрузка: ","Downloading: ")+(n<0?(-n/1024)+" KB":n+"%");
                });
                pending=new PendingUpdate(offer);
                await Task.Run(()=>pending.Download(progress,cancel.Token));
                if(cancel.IsCancellationRequested||owner!=panel||offer.Source!=pref.UpdateFeed||closing)return;
                ready=pending;pending=null;
                Close();
            }catch(Exception e){
                if(!cancel.IsCancellationRequested)state.Text=U("Обновление остановлено. ","Update stopped. ")+e.GetBaseException().Message;
            }finally{
                owner.Closed-=closed;
                if(pending!=null)pending.Dispose();
                bar.Visibility=Visibility.Collapsed;
                updating=dialog=false;check.IsEnabled=update.IsEnabled=true;
            }
        }
    }
}
