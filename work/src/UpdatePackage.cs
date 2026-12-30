using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Globalization;
using System.Text.RegularExpressions;

// Shared by the dock and the non-elevated installer launcher.
internal static class UpdatePackage {
    internal const string Feed="https://raw.githubusercontent.com/Jmix19871/Kaplya/main/update.txt";
    internal const string Repo="https://github.com/Jmix19871/Kaplya/releases/";
    internal const int Limit=64*1024*1024;
    internal static string Name(Version v){return "Kaplya-Setup-"+v.ToString(3)+"-x64.msi";}
    internal static string Link(Version v){return Repo+"download/v"+v.ToString(3)+"/"+Name(v);}
    internal static bool ValidHash(string hash){return hash!=null&&Regex.IsMatch(hash,@"\A[0-9a-fA-F]{64}\z");}
    internal static string Digest(Stream stream){
        using(var sha=SHA256.Create())return BitConverter.ToString(sha.ComputeHash(stream)).Replace("-","");
    }
    [DllImport("msi.dll",CharSet=CharSet.Unicode)] static extern uint MsiOpenDatabaseW(string file,IntPtr mode,out uint db);
    [DllImport("msi.dll",CharSet=CharSet.Unicode)] static extern uint MsiDatabaseOpenViewW(uint db,string sql,out uint view);
    [DllImport("msi.dll")] static extern uint MsiViewExecute(uint view,uint args);
    [DllImport("msi.dll")] static extern uint MsiViewFetch(uint view,out uint record);
    [DllImport("msi.dll",CharSet=CharSet.Unicode)] static extern uint MsiRecordGetStringW(uint record,uint field,StringBuilder text,ref uint length);
    [DllImport("msi.dll")] static extern uint MsiCloseHandle(uint handle);
    static void Check(uint result){if(result!=0)throw new InvalidDataException("Invalid Windows Installer database ("+result+").");}
    static string Read(uint db,string sql){
        uint view=0,record=0;
        try{
            Check(MsiDatabaseOpenViewW(db,sql,out view));Check(MsiViewExecute(view,0));Check(MsiViewFetch(view,out record));
            var text=new StringBuilder(256);uint length=256;
            Check(MsiRecordGetStringW(record,1,text,ref length));return text.ToString();
        }finally{if(record!=0)MsiCloseHandle(record);if(view!=0)MsiCloseHandle(view);}
    }
    static string Property(uint db,string key){return Read(db,"SELECT `Value` FROM `Property` WHERE `Property`='"+key+"'");}
    // The signature binds the application, architecture, exact version and MSI digest.
    internal static bool Authentic(Version v,string hash,string signature){
        if(v==null||v.Build<0||v.Revision>0||!ValidHash(hash)||signature==null||signature.Length!=512)return false;
        try{
            var data=Encoding.ASCII.GetBytes("Kaplya/MSI/x64/v1\n"+v.ToString(3)+"\n"+hash.ToUpperInvariant());
            using(var stream=typeof(UpdatePackage).Assembly.GetManifestResourceStream("Kaplya.ReleaseKey")){
                if(stream==null)return false;
                using(var reader=new StreamReader(stream,Encoding.ASCII))
                using(var key=CngKey.Import(Convert.FromBase64String(reader.ReadToEnd().Trim()),CngKeyBlobFormat.GenericPublicBlob))
                using(var rsa=new RSACng(key)){
                    return rsa.KeySize==3072&&rsa.VerifyData(data,Convert.FromBase64String(signature),HashAlgorithmName.SHA256,RSASignaturePadding.Pss);
                }
            }
        }catch(FormatException){return false;}catch(CryptographicException){return false;}
    }
    internal static FileStream LockVerified(string path,Version v,string hash,string signature){
        if(!Authentic(v,hash,signature))throw new InvalidDataException("Invalid Kaplya release signature.");
        if(!ValidHash(hash)||v.Build<0||v.Revision!=0||v.Major>255||v.Minor>255||v.Build>65535||
           (File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0)throw new InvalidDataException("Invalid package.");
        var file=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read);
        try{
            if(file.Length==0||file.Length>Limit||!String.Equals(Digest(file),hash,StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("SHA-256 mismatch.");
            uint db=0;
            try{
                Check(MsiOpenDatabaseW(path,IntPtr.Zero,out db));
                var product="{040B589C-B13A-4805-9395-"+String.Format(CultureInfo.InvariantCulture,"{0:X4}{1:X4}{2:X4}",v.Major,v.Minor,v.Build)+"}";
                if(Property(db,"ProductVersion")!=v.ToString(3)||Read(db,"SELECT `Version` FROM `File` WHERE `File`='Kaplya.exe'")!=v.ToString()||
                   Property(db,"ProductName")!="Капля"||Property(db,"Manufacturer")!="Kaplya"||
                   Property(db,"ProductCode")!=product||Property(db,"UpgradeCode")!="{040B589C-B13A-4805-9395-5A041C686D30}")
                    throw new InvalidDataException("MSI identity or version mismatch.");
            }finally{if(db!=0)MsiCloseHandle(db);}
            return file;
        }catch{file.Dispose();throw;}
    }
}
