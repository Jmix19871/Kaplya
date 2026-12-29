$ErrorActionPreference = 'Stop'
if (-not ('WaterShader' -as [type])) {
    Add-Type -TypeDefinition @'
using System;
using System.Text;
using System.Runtime.InteropServices;
public static class WaterShader {
    [ComImport, Guid("8BA5FB08-5195-40e2-AC58-0D989C3A0102"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface Blob {
        [PreserveSig] IntPtr GetBufferPointer();
        [PreserveSig] UIntPtr GetBufferSize();
    }
    [DllImport("d3dcompiler_47.dll", ExactSpelling=true, CharSet=CharSet.Ansi)]
    static extern int D3DCompile(byte[] src,UIntPtr sz,string file,IntPtr defs,IntPtr inc,
        string main,string profile,uint flags,uint flags2,out Blob code,out Blob errors);
    public static byte[] Compile(string text){
        var src=Encoding.ASCII.GetBytes(text);
        Blob code,err;
        int hr=D3DCompile(src,(UIntPtr)src.Length,"Refract.hlsl",IntPtr.Zero,IntPtr.Zero,"main","ps_2_0",0,0,out code,out err);
        if(hr<0)throw new Exception(err==null?hr.ToString():Marshal.PtrToStringAnsi(err.GetBufferPointer()));
        var bytes=new byte[code.GetBufferSize().ToUInt32()];
        Marshal.Copy(code.GetBufferPointer(),bytes,0,bytes.Length);return bytes;
    }
}
'@
}
$shader=[WaterShader]::Compile((Get-Content -Raw -LiteralPath "$PSScriptRoot\Refract.hlsl"))
[IO.File]::WriteAllBytes("$PSScriptRoot\Refract.ps",$shader)
