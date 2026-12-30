using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Net.NetworkInformation;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

// Read local Windows state; explicit credentials are passed only to Windows WLAN service, never persisted by Kaplya.
internal static class KaplyaConnectivity {
    internal sealed class WifiNetwork {
        public Guid Interface;
        public string Name,Profile,Hex;
        public uint Auth,Cipher;public int BssType;
        public bool Connected,Secure,Connectable;
        public int Signal;
    }
    internal sealed class WifiState {
        public bool Available,Connected,Restricted,NoAdapter,ServiceUnavailable,Failed;
        public bool NetworksRead;
        public string NetworkName;
        public int? Signal;
        public List<WifiNetwork> Networks=new List<WifiNetwork>();
    }
    internal sealed class BtDevice {
        public string Name,Address,Id,Category;
        public bool Connected,Paired;
        public int? Battery;
        public uint Class;
    }
    internal sealed class BtState {
        public bool Available,Restricted;
        public List<BtDevice> Devices=new List<BtDevice>();
        public List<BtDevice> PointingDevices=new List<BtDevice>();
        public bool PointingRead;
        public string AudioOutput;
        public int? AudioBattery;
    }

    [StructLayout(LayoutKind.Sequential)]struct Ssid {
        public uint Length;
        [MarshalAs(UnmanagedType.ByValArray,SizeConst=32)]public byte[] Bytes;
        public string Hex {get{return Bytes==null||Length==0?null:BitConverter.ToString(Bytes,0,(int)Math.Min(32u,Length)).Replace("-","");}}
        public string Name {
            get {
                if(Bytes==null||Length==0)return null;
                int n=(int)Math.Min(32u,Length);
                return Safe(Encoding.UTF8.GetString(Bytes,0,n));
            }
        }
    }
    [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]struct WlanInterface {
        public Guid Guid;
        [MarshalAs(UnmanagedType.ByValTStr,SizeConst=256)]public string Description;
        public int State;
    }
    [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]struct AvailableNetwork {
        [MarshalAs(UnmanagedType.ByValTStr,SizeConst=256)]public string Profile;
        public Ssid Ssid;
        public int BssType;public uint Bssids;
        [MarshalAs(UnmanagedType.Bool)]public bool Connectable;
        public uint NotConnectableReason,PhyCount;
        [MarshalAs(UnmanagedType.ByValArray,SizeConst=8)]public uint[] Phys;
        [MarshalAs(UnmanagedType.Bool)]public bool MorePhys;
        public uint Signal;
        [MarshalAs(UnmanagedType.Bool)]public bool Secure;
        public uint Auth,Cipher,Flags,Reserved;
    }
    // Prefix of WLAN_CONNECTION_ATTRIBUTES through signal quality. Only these fields are read.
    [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]struct ConnectedPrefix {
        public int State,Mode;
        [MarshalAs(UnmanagedType.ByValTStr,SizeConst=256)]public string Profile;
        public Ssid Ssid;
        public int BssType;
        [MarshalAs(UnmanagedType.ByValArray,SizeConst=6)]public byte[] Bssid;
        public uint PhyType,PhyIndex,Signal;
    }
    [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]struct ConnectParameters {
        public int Mode;
        [MarshalAs(UnmanagedType.LPWStr)]public string Profile;
        public IntPtr Ssid,Bssids;
        public int BssType;
        public uint Flags;
    }
    [DllImport("wlanapi.dll")]static extern uint WlanOpenHandle(uint version,IntPtr reserved,out uint negotiated,out IntPtr handle);
    [DllImport("wlanapi.dll")]static extern uint WlanCloseHandle(IntPtr handle,IntPtr reserved);
    [DllImport("wlanapi.dll")]static extern uint WlanEnumInterfaces(IntPtr handle,IntPtr reserved,out IntPtr list);
    [DllImport("wlanapi.dll")]static extern uint WlanGetAvailableNetworkList(IntPtr handle,ref Guid id,uint flags,IntPtr reserved,out IntPtr list);
    [DllImport("wlanapi.dll")]static extern uint WlanQueryInterface(IntPtr handle,ref Guid id,int opcode,IntPtr reserved,out uint size,out IntPtr data,out int valueType);
    [DllImport("wlanapi.dll")]static extern uint WlanConnect(IntPtr handle,ref Guid id,ref ConnectParameters parameters,IntPtr reserved);
    [DllImport("wlanapi.dll",CharSet=CharSet.Unicode)]static extern uint WlanSetProfile(IntPtr handle,ref Guid id,uint flags,string xml,string security,[MarshalAs(UnmanagedType.Bool)]bool overwrite,IntPtr reserved,out uint reason);
    [DllImport("wlanapi.dll")]static extern void WlanFreeMemory(IntPtr data);
    static string Safe(string name){return new string((name??"").Where(c=>!Char.IsControl(c)).Take(128).ToArray()).Trim();}
    static void WifiError(WifiState state,uint result){
        if(result==5)state.Restricted=true;
        else if(result==1062||result==1060||result==1058||result==1722)state.ServiceUnavailable=true;
        else if(result!=0)state.Failed=true;
    }
    // Read the foreground thread's HKL, never keyboard events or typed characters.
    [DllImport("user32.dll")]static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")]static extern uint GetWindowThreadProcessId(IntPtr window,out uint process);
    [DllImport("user32.dll")]static extern IntPtr GetKeyboardLayout(uint thread);
    [DllImport("user32.dll")]static extern int GetKeyboardLayoutList(int count,[Out]IntPtr[] layouts);
    [DllImport("user32.dll")]static extern bool IsWindow(IntPtr window);
    [DllImport("user32.dll",SetLastError=true)]static extern bool PostMessage(IntPtr window,uint msg,IntPtr wp,IntPtr lp);
    [StructLayout(LayoutKind.Sequential)]struct GuiThreadInfo {
        public uint Size,Flags;public IntPtr Active,Focus,Capture,MenuOwner,MoveSize,Caret;
        public int Left,Top,Right,Bottom;
    }
    [DllImport("user32.dll")]static extern bool GetGUIThreadInfo(uint thread,ref GuiThreadInfo info);
    internal sealed class InputTarget {public IntPtr Root,Focus;public uint Thread,Process;}
    internal sealed class InputLayout {public IntPtr Handle;public string Code,Name;}
    internal static InputTarget ForegroundInput(){
        try{
            IntPtr root=GetForegroundWindow();uint pid; if(root==IntPtr.Zero)return null;
            uint thread=GetWindowThreadProcessId(root,out pid);if(thread==0)return null;
            var info=new GuiThreadInfo{Size=(uint)Marshal.SizeOf(typeof(GuiThreadInfo))};
            IntPtr focus=root;
            if(GetGUIThreadInfo(thread,ref info)&&info.Focus!=IntPtr.Zero){uint focusPid;uint focusThread=GetWindowThreadProcessId(info.Focus,out focusPid);if(focusThread==thread&&focusPid==pid)focus=info.Focus;}
            return new InputTarget{Root=root,Focus=focus,Thread=thread,Process=pid};
        }catch{return null;}
    }
    static bool ValidTarget(InputTarget target){
        if(target==null||!IsWindow(target.Root)||!IsWindow(target.Focus))return false;
        uint rootPid,focusPid;
        return GetWindowThreadProcessId(target.Root,out rootPid)==target.Thread&&rootPid==target.Process&&GetWindowThreadProcessId(target.Focus,out focusPid)==target.Thread&&focusPid==target.Process;
    }
    static CultureInfo CultureFor(IntPtr hkl){
        int lang=(int)(hkl.ToInt64()&0xffff);
        if(lang==0||lang==0x1000||lang==0x1400||lang==0x0c00||lang==0x0800||lang==0x0400)return null;
        try{return CultureInfo.GetCultureInfo(lang);}catch{return null;}
    }
    static string LayoutCode(IntPtr hkl){
        var culture=CultureFor(hkl);if(culture==null)return "—";
        string code=culture.TwoLetterISOLanguageName;
        return String.IsNullOrEmpty(code)||code=="iv"?"—":code.ToUpperInvariant();
    }
    internal static IntPtr ActiveLayout(InputTarget target){try{return ValidTarget(target)?GetKeyboardLayout(target.Thread):IntPtr.Zero;}catch{return IntPtr.Zero;}}
    internal static string KeyboardLayout(InputTarget target=null){return LayoutCode(ActiveLayout(target??ForegroundInput()));}
    internal static List<InputLayout> InstalledLayouts(){
        var list=new List<InputLayout>();
        try{
            int count=Math.Min(64,GetKeyboardLayoutList(0,null));if(count<=0)return list;
            var values=new IntPtr[count];int read=Math.Min(count,GetKeyboardLayoutList(count,values));
            foreach(var hkl in values.Take(read).Where(x=>x!=IntPtr.Zero).Distinct()){
                var culture=CultureFor(hkl);
                list.Add(new InputLayout{Handle=hkl,Code=LayoutCode(hkl),Name=culture==null?"0x"+(hkl.ToInt64()&0xffffffffL).ToString("X8"):culture.NativeName});
            }
            // Distinguish multiple layouts in one language without pretending to know their names.
            foreach(var group in list.GroupBy(l=>l.Name).Where(g=>g.Count()>1))foreach(var l in group)l.Name+=" · "+((l.Handle.ToInt64()>>16)&0xffffL).ToString("X4");
        }catch{}
        return list;
    }
    [StructLayout(LayoutKind.Explicit,Size=40)]struct LayoutInput {
        [FieldOffset(0)]public uint Type;
        [FieldOffset(8)]public ushort Key;
        [FieldOffset(12)]public uint Flags;
    }
    [DllImport("user32.dll",SetLastError=true)]static extern uint SendInput(uint count,[In]LayoutInput[] inputs,int size);
    [DllImport("user32.dll")]static extern short GetAsyncKeyState(int key);
    internal static bool NativeLayoutStep(InputTarget target){
        try{
            // The user explicitly selected a language. Use the same Windows shortcut
            // as its taskbar switcher, only when the intended external window is active.
            var fg=ForegroundInput();
            if(!ValidTarget(target)||fg==null||fg.Root!=target.Root||fg.Process!=target.Process)return false;
            if(new[]{0x10,0x11,0x12,0x5B,0x5C,0x20}.Any(k=>(GetAsyncKeyState(k)&0x8000)!=0))return false;
            var input=new[]{new LayoutInput{Type=1,Key=0x5B},new LayoutInput{Type=1,Key=0x20},
                new LayoutInput{Type=1,Key=0x20,Flags=2},new LayoutInput{Type=1,Key=0x5B,Flags=2}};
            return SendInput((uint)input.Length,input,Marshal.SizeOf(typeof(LayoutInput)))==(uint)input.Length;
        }catch{return false;}
    }
    internal static WifiState Wifi(bool listAvailable){
        var state=new WifiState();IntPtr handle=IntPtr.Zero,items=IntPtr.Zero;bool enumerated=false;
        try{
            uint version;
            uint rc=WlanOpenHandle(2,IntPtr.Zero,out version,out handle);
            if(rc!=0){WifiError(state,rc);throw new InvalidOperationException();}
            rc=WlanEnumInterfaces(handle,IntPtr.Zero,out items);
            if(rc!=0||items==IntPtr.Zero){WifiError(state,rc==0?1u:rc);throw new InvalidOperationException();}
            enumerated=true;
            int num=Math.Min(32,Math.Max(0,Marshal.ReadInt32(items)));int stride=Marshal.SizeOf(typeof(WlanInterface));state.Available=num>0;
            for(int i=0;i<num;i++){
                var iface=(WlanInterface)Marshal.PtrToStructure(IntPtr.Add(items,8+i*stride),typeof(WlanInterface));
                var id=iface.Guid;
                if(iface.State==1)state.Connected=true;
                if(iface.State==1&&listAvailable){
                    IntPtr data=IntPtr.Zero;uint len;int valueType;
                    try{
                        uint result=WlanQueryInterface(handle,ref id,7,IntPtr.Zero,out len,out data,out valueType); // current_connection
                        WifiError(state,result);
                        if(result==0&&data!=IntPtr.Zero&&len>=Marshal.SizeOf(typeof(ConnectedPrefix))){
                            var c=(ConnectedPrefix)Marshal.PtrToStructure(data,typeof(ConnectedPrefix));
                            if(String.IsNullOrWhiteSpace(state.NetworkName))state.NetworkName=c.Ssid.Name;
                            if(c.Signal<=100)state.Signal=(int)c.Signal;
                        }
                    }finally{if(data!=IntPtr.Zero)WlanFreeMemory(data);}
                }
                if(!listAvailable)continue;
                IntPtr networks=IntPtr.Zero;
                try{
                    uint result=WlanGetAvailableNetworkList(handle,ref id,0,IntPtr.Zero,out networks);
                    WifiError(state,result);
                    if(result!=0||networks==IntPtr.Zero)continue;
                    state.NetworksRead=true;
                    int count=Math.Min(256,Math.Max(0,Marshal.ReadInt32(networks)));int nstride=Marshal.SizeOf(typeof(AvailableNetwork));
                    for(int j=0;j<count;j++){
                        var native=(AvailableNetwork)Marshal.PtrToStructure(IntPtr.Add(networks,8+j*nstride),typeof(AvailableNetwork));
                        string ssid=native.Ssid.Name;if(String.IsNullOrWhiteSpace(ssid))continue;
                        var network=new WifiNetwork{Interface=id,Name=ssid,Hex=native.Ssid.Hex,Profile=native.Profile,Auth=native.Auth,Cipher=native.Cipher,BssType=native.BssType,Connected=(native.Flags&1)!=0,Secure=native.Secure,Connectable=native.Connectable,Signal=(int)Math.Min(100u,native.Signal)};
                        state.Networks.Add(network);
                        if(network.Connected){state.Connected=true;if(String.IsNullOrWhiteSpace(state.NetworkName)){state.NetworkName=ssid;state.Signal=network.Signal;}}
                    }
                }finally{if(networks!=IntPtr.Zero)WlanFreeMemory(networks);}
            }
        }catch(Exception e){Debug.WriteLine("Kaplya WLAN: "+e.GetType().Name);if(!state.Restricted&&!state.ServiceUnavailable)state.Failed=true;}
        finally{if(items!=IntPtr.Zero)WlanFreeMemory(items);if(handle!=IntPtr.Zero)WlanCloseHandle(handle,IntPtr.Zero);}
        if(!state.Available)try{
            var adapters=NetworkInterface.GetAllNetworkInterfaces().Where(n=>n.NetworkInterfaceType==NetworkInterfaceType.Wireless80211).ToArray();
            state.Available=adapters.Length>0;
            // "No adapter available" means both sources expose none; cannot infer physical presence.
            state.NoAdapter=enumerated&&!state.Available;
            if(!state.Available&&!state.Restricted&&state.ServiceUnavailable)state.NoAdapter=true;
        }catch{if(enumerated&&!state.Available)state.NoAdapter=true;}
        state.Networks=state.Networks.OrderByDescending(n=>n.Connected).ThenByDescending(n=>n.Signal).ThenBy(n=>n.Name,StringComparer.CurrentCultureIgnoreCase)
            .GroupBy(n=>n.Hex+"\0"+n.Profile+"\0"+n.Auth+"\0"+n.Cipher+"\0"+n.BssType,StringComparer.Ordinal).Select(g=>g.First()).ToList();
        return state;
    }
    // Exact advertised combinations only: infrastructure open, WPA2-PSK/CCMP, WPA3-SAE/CCMP.
    internal static bool NewWifiSupported(WifiNetwork n){
        return n!=null&&n.BssType==1&&!String.IsNullOrEmpty(n.Hex)&&n.Hex.Length<=64&&n.Hex.Length%2==0&&n.Hex.All(Uri.IsHexDigit)&&
            ((!n.Secure&&n.Auth==1&&n.Cipher==0)||(n.Secure&&(n.Auth==7||n.Auth==9)&&n.Cipher==4));
    }
    internal static string WifiSecurity(WifiNetwork n){return !n.Secure?"Open":n.Auth==7&&n.Cipher==4?"WPA2-Personal":n.Auth==9&&n.Cipher==4?"WPA3-Personal":"Protected";}
    internal sealed class WifiConnectResult {public uint Code,Reason;public string Profile;public bool Created,InvalidKey;}
    internal static WifiConnectResult Connect(WifiNetwork network,System.Security.SecureString secret){
        var result=new WifiConnectResult{Code=87};
        if(network==null||!network.Connectable)return result;
        IntPtr handle=IntPtr.Zero,plain=IntPtr.Zero;
        try {
            uint negotiated;uint rc=WlanOpenHandle(2,IntPtr.Zero,out negotiated,out handle);if(rc!=0){result.Code=rc;return result;}
            var id=network.Interface;string profile=network.Profile;
            if(String.IsNullOrWhiteSpace(profile)){
                if(!NewWifiSupported(network))return result;
                string authentication=network.Auth==7?"WPA2PSK":network.Auth==9?"WPA3SAE":"open";
                string cipher=network.Secure?"AES":"none";
                // Name is deterministic and safe ASCII. SSID bytes, not its lossy display label, identify network.
                profile="Kaplya-"+network.Hex+"-"+authentication;
                string shared="";
                if(network.Secure){
                    if(secret==null)return result;
                    plain=Marshal.SecureStringToGlobalAllocUnicode(secret);
                    string password=Marshal.PtrToStringUni(plain);
                    bool raw=network.Auth==7&&password.Length==64&&password.All(Uri.IsHexDigit);
                    if(!raw&&(password.Length<8||password.Length>63||password.Any(c=>c<32||c>126))){result.InvalidKey=true;return result;}
                    shared="<sharedKey><keyType>"+(raw?"networkKey":"passPhrase")+"</keyType><protected>false</protected><keyMaterial>"+System.Security.SecurityElement.Escape(password)+"</keyMaterial></sharedKey>";
                    password=null;
                }
                string xml="<WLANProfile xmlns=\"http://www.microsoft.com/networking/WLAN/profile/v1\"><name>"+profile+"</name><SSIDConfig><SSID><hex>"+network.Hex+"</hex></SSID></SSIDConfig><connectionType>ESS</connectionType><connectionMode>manual</connectionMode><MSM><security><authEncryption><authentication>"+authentication+"</authentication><encryption>"+cipher+"</encryption><useOneX>false</useOneX></authEncryption>"+shared+"</security></MSM></WLANProfile>";
                // WLAN_PROFILE_USER=2, false overwrite. Windows encrypts credentials in its profile store.
                result.Code=WlanSetProfile(handle,ref id,2,xml,null,false,IntPtr.Zero,out result.Reason);
                xml=null;shared=null;
                if(result.Code!=0)return result;
                result.Created=true;
            }
            result.Profile=profile;
            var p=new ConnectParameters{Mode=0,Profile=profile,BssType=network.BssType};
            result.Code=WlanConnect(handle,ref id,ref p,IntPtr.Zero);
            return result;
        }catch{return result;}finally{if(plain!=IntPtr.Zero)Marshal.ZeroFreeGlobalAllocUnicode(plain);if(handle!=IntPtr.Zero)WlanCloseHandle(handle,IntPtr.Zero);}
    }
    internal static bool IsWifiConnected(WifiNetwork network,string profile){
        IntPtr handle=IntPtr.Zero,data=IntPtr.Zero;
        try{
            uint version,len;int kind;if(WlanOpenHandle(2,IntPtr.Zero,out version,out handle)!=0)return false;
            var id=network.Interface;if(WlanQueryInterface(handle,ref id,7,IntPtr.Zero,out len,out data,out kind)!=0||data==IntPtr.Zero||len<Marshal.SizeOf(typeof(ConnectedPrefix)))return false;
            var current=(ConnectedPrefix)Marshal.PtrToStructure(data,typeof(ConnectedPrefix));
            return current.State==1&&String.Equals(current.Ssid.Hex,network.Hex,StringComparison.Ordinal)&&String.Equals(current.Profile,profile,StringComparison.Ordinal);
        }catch{return false;}finally{if(data!=IntPtr.Zero)WlanFreeMemory(data);if(handle!=IntPtr.Zero)WlanCloseHandle(handle,IntPtr.Zero);}
    }
    // Classic Bluetooth read-only cache, never an inquiry/pairing scan.
    [StructLayout(LayoutKind.Sequential)]struct BtSearch {
        public uint Size;
        [MarshalAs(UnmanagedType.Bool)]public bool Authenticated,Remembered,Unknown,Connected,Inquiry;
        public byte Timeout;
        public IntPtr Radio;
    }
    [StructLayout(LayoutKind.Sequential)]struct SystemTime {public ushort Year,Month,DayOfWeek,Day,Hour,Minute,Second,Milliseconds;}
    [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]struct BtInfo {
        public uint Size;public ulong Address;public uint Class;
        [MarshalAs(UnmanagedType.Bool)]public bool Connected,Remembered,Authenticated;
        public SystemTime LastSeen,LastUsed;
        [MarshalAs(UnmanagedType.ByValTStr,SizeConst=248)]public string Name;
    }
    [DllImport("bthprops.cpl",SetLastError=true)]static extern IntPtr BluetoothFindFirstDevice(ref BtSearch search,ref BtInfo info);
    [DllImport("bthprops.cpl",SetLastError=true)]static extern bool BluetoothFindNextDevice(IntPtr find,ref BtInfo info);
    [DllImport("bthprops.cpl",SetLastError=true)]static extern bool BluetoothFindDeviceClose(IntPtr find);
    static void ReadClassic(BtState state){
        IntPtr find=IntPtr.Zero;
        try{
            var search=new BtSearch{Size=(uint)Marshal.SizeOf(typeof(BtSearch)),Authenticated=true,Remembered=true,Connected=true};
            var info=new BtInfo{Size=(uint)Marshal.SizeOf(typeof(BtInfo))};
            find=BluetoothFindFirstDevice(ref search,ref info);
            if(find==IntPtr.Zero){if(Marshal.GetLastWin32Error()==259)state.Available=true;return;}
            state.Available=true;int count=0;
            do{
                string name=Safe(info.Name);
                if(!String.IsNullOrWhiteSpace(name))state.Devices.Add(new BtDevice{Name=name,Address=info.Address.ToString("X12"),Class=info.Class,Connected=info.Connected,Paired=info.Remembered||info.Authenticated});
                info.Size=(uint)Marshal.SizeOf(typeof(BtInfo));
            }while(++count<128&&BluetoothFindNextDevice(find,ref info));
        }catch{}finally{if(find!=IntPtr.Zero)BluetoothFindDeviceClose(find);}
    }
    static Type Rt(string full){
        int p=full.LastIndexOf('.');string ns=full.Substring(0,p);
        foreach(string assembly in new[]{ns,"Windows"})try{var t=Type.GetType(full+", "+assembly+", ContentType=WindowsRuntime",false);if(t!=null)return t;}catch{}
        return null;
    }
    static object Prop(Type type,object obj,string name){var p=type==null?null:type.GetProperty(name);return p==null||obj==null?null:p.GetValue(obj,null);}
    // Windows' own connectivity classification (NCSI), not reachability of a guessed host.
    // Level: -1 unavailable/unknown, 0 disconnected, 1 local only, 2 limited, 3 internet.
    internal sealed class NetworkStatus {
        public int Level=-1;
        // 6 Ethernet; 71 IEEE 802.11; zero means Windows did not expose an interface type.
        public uint InterfaceType;
    }
    static NetworkStatus ConnectionStatus(Type profileType,object profile){
        if(profile==null||profileType==null)return new NetworkStatus();
        var method=profileType.GetMethod("GetNetworkConnectivityLevel",Type.EmptyTypes);
        if(method==null)return new NetworkStatus();
        object value=method.Invoke(profile,null);if(value==null)return new NetworkStatus();
        int level=Convert.ToInt32(value);
        if(level<0||level>3)return new NetworkStatus();
        var state=new NetworkStatus{Level=level};
        if(level>0)try{
            var adapter=Prop(profileType,profile,"NetworkAdapter");
            var adapterType=Rt("Windows.Networking.Connectivity.NetworkAdapter");
            var kind=Prop(adapterType,adapter,"IanaInterfaceType");
            if(kind!=null)state.InterfaceType=Convert.ToUInt32(kind);
            if(state.InterfaceType==0&&Equals(Prop(profileType,profile,"IsWlanConnectionProfile"),true))state.InterfaceType=71;
        }catch{}
        return state;
    }
    internal static NetworkStatus ReadNetworkStatus(){
        try{
            var info=Rt("Windows.Networking.Connectivity.NetworkInformation");
            var profileType=Rt("Windows.Networking.Connectivity.ConnectionProfile");
            if(info!=null&&profileType!=null){
                var preferredMethod=info.GetMethod("GetInternetConnectionProfile",Type.EmptyTypes);
                if(preferredMethod!=null){
                    var preferred=preferredMethod.Invoke(null,null);
                    if(preferred!=null){
                        var state=ConnectionStatus(profileType,preferred);
                        if(state.Level>0)return state;
                    }
                }
                var allMethod=info.GetMethod("GetConnectionProfiles",Type.EmptyTypes);
                var profiles=allMethod==null?null:allMethod.Invoke(null,null) as IEnumerable;
                if(profiles!=null){
                    var best=new NetworkStatus{Level=0};bool unknown=false;
                    foreach(var profile in profiles)try{
                        var state=ConnectionStatus(profileType,profile);
                        if(state.Level<0){unknown=true;continue;}
                        if(state.Level>best.Level)best=state;
                    }catch{unknown=true;}
                    if(best.Level==3||(!unknown&&best.Level>=0))return best;
                }
            }
        }catch(Exception e){Debug.WriteLine("Kaplya network profile: "+e.GetType().Name);}
        // Unpackaged desktop applications can also read INetworkListManager.
        // Its aggregate result does not identify the active adapter, so do not guess Ethernet/Wi-Fi.
        object manager=null;
        try{
            var type=Type.GetTypeFromCLSID(new Guid("DCB00C01-570F-4A9B-8D69-199FDBA5723B"));
            manager=Activator.CreateInstance(type);
            if(Equals(type.InvokeMember("IsConnectedToInternet",BindingFlags.GetProperty,null,manager,null),true))
                return new NetworkStatus{Level=3};
            var local=type.InvokeMember("IsConnected",BindingFlags.GetProperty,null,manager,null);
            if(local is bool)return new NetworkStatus{Level=(bool)local?1:0};
        }catch(Exception e){Debug.WriteLine("Kaplya network manager: "+e.GetType().Name);}
        finally{try{if(manager!=null&&Marshal.IsComObject(manager))Marshal.ReleaseComObject(manager);}catch{}}
        return new NetworkStatus();
    }
    static object Bag(object bag,string key){
        if(bag==null)return null;
        try{var dict=bag as IReadOnlyDictionary<string,object>;object v;if(dict!=null&&dict.TryGetValue(key,out v))return v;}catch{}
        try{var dict=bag as IDictionary<string,object>;object v;if(dict!=null&&dict.TryGetValue(key,out v))return v;}catch{}
        return null;
    }
    static int? Battery(object value){
        // Microsoft defines System.Devices.BatteryLife as a byte percent, values >100 unknown.
        try{if(value==null||value is Boolean||value is string)return null;int n=Convert.ToInt32(value);return n>=0&&n<=100?(int?)n:null;}catch{return null;}
    }
    static string Address(object value){
        var s=Convert.ToString(value);if(String.IsNullOrWhiteSpace(s))return null;
        var a=new string(s.Where(Uri.IsHexDigit).Select(Char.ToUpperInvariant).ToArray());return a.Length==12?a:null;
    }
    static void Merge(BtState state,BtDevice incoming){
        // Do not merge unrelated devices just because their display names match.
        var old=state.Devices.FirstOrDefault(d=>(!String.IsNullOrEmpty(incoming.Address)&&d.Address==incoming.Address)||(!String.IsNullOrEmpty(incoming.Id)&&d.Id==incoming.Id));
        if(old==null){state.Devices.Add(incoming);return;}
        old.Connected=old.Connected||incoming.Connected;old.Paired=old.Paired||incoming.Paired;
        if(!String.IsNullOrEmpty(incoming.Name))old.Name=incoming.Name;
        if(old.Battery==null)old.Battery=incoming.Battery;
        if(old.Id==null)old.Id=incoming.Id;
        if(old.Class==0)old.Class=incoming.Class;
        if(String.IsNullOrEmpty(old.Category))old.Category=incoming.Category;
    }
    static object Await(object op,Type result,int timeout){
        if(op==null||result==null)return null;var task=WinRtOperation.AsTask(op,result);
        if(task==null||!task.Wait(timeout))return null;return task.GetType().GetProperty("Result").GetValue(task,null);
    }
    static void ReadBluetoothWinRt(BtState state,bool includePaired){
        var deviceInfo=Rt("Windows.Devices.Enumeration.DeviceInformation");var collection=Rt("Windows.Devices.Enumeration.DeviceInformationCollection");
        var kind=Rt("Windows.Devices.Enumeration.DeviceInformationKind");var status=Rt("Windows.Devices.Bluetooth.BluetoothConnectionStatus");
        if(deviceInfo==null||collection==null||kind==null||status==null){state.Restricted=true;return;}
        var find=deviceInfo.GetMethod("FindAllAsync",new[]{typeof(string),typeof(IEnumerable<string>),kind});
        if(find==null){state.Restricted=true;return;}
        var endpoint=Enum.Parse(kind,"AssociationEndpoint");
        var props=new[]{"System.Devices.Aep.DeviceAddress","System.Devices.Aep.IsConnected","System.Devices.Aep.IsPaired","System.Devices.BatteryLife","System.Devices.Aep.Category"};
        foreach(string deviceName in new[]{"BluetoothDevice","BluetoothLEDevice"}){
            var device=Rt("Windows.Devices.Bluetooth."+deviceName);if(device==null)continue;
            foreach(bool paired in includePaired?new[]{false,true}:new[]{false}){
                try{
                    var selector=paired?device.GetMethod("GetDeviceSelectorFromPairingState",new[]{typeof(bool)}):device.GetMethod("GetDeviceSelectorFromConnectionStatus",new[]{status});
                    if(selector==null)continue;
                    string aqs=selector.Invoke(null,new[]{paired?(object)true:Enum.Parse(status,"Connected")}) as string;
                    if(String.IsNullOrWhiteSpace(aqs))continue;
                    var devices=Await(find.Invoke(null,new object[]{aqs,props,endpoint}),collection,1600) as IEnumerable;
                    if(devices==null){state.Restricted=true;continue;}state.Available=true;
                    foreach(object entry in devices){
                        try{
                            var name=Safe(Convert.ToString(Prop(deviceInfo,entry,"Name")));if(String.IsNullOrWhiteSpace(name))continue;
                            var bag=Prop(deviceInfo,entry,"Properties");var connected=Bag(bag,"System.Devices.Aep.IsConnected");var isPaired=Bag(bag,"System.Devices.Aep.IsPaired");
                            string category=null;try{var values=Bag(bag,"System.Devices.Aep.Category") as IEnumerable<string>;if(values!=null)category=String.Join(" ",values);}catch{}
                            Merge(state,new BtDevice{Name=name,Address=Address(Bag(bag,"System.Devices.Aep.DeviceAddress")),Id=Prop(deviceInfo,entry,"Id") as string,
                                Connected=connected is bool?(bool)connected:!paired,Paired=isPaired is bool?(bool)isPaired:paired,Battery=Battery(Bag(bag,"System.Devices.BatteryLife")),Category=category});
                        }catch{}
                    }
                }catch(Exception e){Debug.WriteLine("Kaplya Bluetooth: "+e.GetType().Name);state.Restricted=true;}
            }
        }
    }
    internal static int DevicePriority(BtDevice d){
        uint major=d.Class&0x1F00;string n=((d.Name??"")+" "+(d.Category??"")).ToLowerInvariant();
        if(major==0x400||n.Contains("headphone")||n.Contains("headset")||n.Contains("airpod")||n.Contains("наушник")||n.Contains("earbud"))return 0;
        if(d.Category=="windows-pointing"||(major==0x500&&(d.Class&0x80)!=0)||n.Contains("mouse")||n.Contains("мышь")||n.Contains("mx master"))return 1;
        return 2;
    }
    // Actual Windows default render endpoint; it may be USB, wired, HDMI or Bluetooth.
    // No transport or battery is claimed without device-specific evidence.
    [ComImport,Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface AudioEnumerator {
        [PreserveSig]int EnumAudioEndpoints(int flow,uint state,out IntPtr collection);
        [PreserveSig]int GetDefaultAudioEndpoint(int flow,int role,out AudioDevice device);
    }
    [ComImport,Guid("D666063F-1587-4E43-81F1-B948E807363F"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface AudioDevice {
        [PreserveSig]int Activate(ref Guid iid,uint clsctx,IntPtr activation,out IntPtr result);
        [PreserveSig]int OpenPropertyStore(uint access,out AudioPropertyStore store);
    }
    [ComImport,Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface AudioPropertyStore {
        [PreserveSig]int GetCount(out uint count);
        [PreserveSig]int GetAt(uint index,out AudioPropertyKey key);
        [PreserveSig]int GetValue(ref AudioPropertyKey key,out AudioPropertyValue value);
    }
    [StructLayout(LayoutKind.Sequential)]struct AudioPropertyKey {public Guid Format;public uint Id;}
    [StructLayout(LayoutKind.Explicit,Size=24)]struct AudioPropertyValue {
        [FieldOffset(0)]public ushort Type;
        [FieldOffset(8)]public IntPtr Pointer;
        [FieldOffset(8)]public byte Byte;
    }
    [DllImport("ole32.dll")]static extern int PropVariantClear(ref AudioPropertyValue value);
    static void ReleaseAudio(object value){try{if(value!=null&&Marshal.IsComObject(value))Marshal.ReleaseComObject(value);}catch{}}
    static string DefaultAudioOutput(out int? battery){
        battery=null;
        AudioEnumerator en=null;AudioDevice device=null;AudioPropertyStore store=null;
        AudioPropertyValue value=new AudioPropertyValue(),charge=new AudioPropertyValue();
        try{
            en=(AudioEnumerator)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")));
            if(en.GetDefaultAudioEndpoint(0,1,out device)<0||device==null)return null;
            if(device.OpenPropertyStore(0,out store)<0||store==null)return null;
            var key=new AudioPropertyKey{Format=new Guid("A45C254E-DF1C-4EFD-8020-67D146A850E0"),Id=14}; // PKEY_Device_FriendlyName
            if(store.GetValue(ref key,out value)<0||value.Type!=31||value.Pointer==IntPtr.Zero)return null;
            string name=Safe(Marshal.PtrToStringUni(value.Pointer));
            // Standard, identity-bound battery property on the exact default render endpoint.
            // VT_UI1 is the documented byte; reject unavailable/status sentinel values.
            try{
                var batteryKey=new AudioPropertyKey{Format=new Guid("49CD1F76-5626-4B17-A4E8-18B4AA1A2213"),Id=10};
                if(store.GetValue(ref batteryKey,out charge)>=0&&charge.Type==17&&charge.Byte<=100)battery=charge.Byte;
            }catch{}
            return name;
        }catch{return null;}
        finally{try{PropVariantClear(ref value);}catch{}try{PropVariantClear(ref charge);}catch{}ReleaseAudio(store);ReleaseAudio(device);ReleaseAudio(en);}
    }
    // Enumerate only present mouse-class devices, and require a started PnP devnode.
    // No broad inventory, driver calls, device writes or guessed transport.
    [StructLayout(LayoutKind.Sequential)]struct MouseDevInfo {public uint Size;public Guid ClassGuid;public uint DevInst;public IntPtr Reserved;}
    [DllImport("setupapi.dll",CharSet=CharSet.Unicode,SetLastError=true)]static extern IntPtr SetupDiGetClassDevs(ref Guid cls,string enumerator,IntPtr parent,uint flags);
    [DllImport("setupapi.dll",SetLastError=true)]static extern bool SetupDiEnumDeviceInfo(IntPtr info,uint index,ref MouseDevInfo device);
    [DllImport("setupapi.dll")]static extern bool SetupDiDestroyDeviceInfoList(IntPtr info);
    [DllImport("cfgmgr32.dll")]static extern uint CM_Get_DevNode_Status(out uint status,out uint problem,uint devInst,uint flags);
    [DllImport("cfgmgr32.dll")]static extern uint CM_Get_Parent(out uint parent,uint devInst,uint flags);
    [DllImport("cfgmgr32.dll",CharSet=CharSet.Unicode)]static extern uint CM_Get_Device_ID(uint devInst,StringBuilder id,uint length,uint flags);
    [DllImport("cfgmgr32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]static extern uint CM_Get_DevNode_PropertyW(uint devInst,ref AudioPropertyKey key,out uint type,[Out]byte[] bytes,ref uint size,uint flags);
    static string MouseId(uint node){
        try{var b=new StringBuilder(512);return CM_Get_Device_ID(node,b,(uint)b.Capacity,0)==0?b.ToString():null;}catch{return null;}
    }
    static byte[] MouseProperty(uint node,Guid fmt,uint pid,uint expectedType){
        try{
            var key=new AudioPropertyKey{Format=fmt,Id=pid};uint type,size=2048;var bytes=new byte[size];
            if(CM_Get_DevNode_PropertyW(node,ref key,out type,bytes,ref size,0)!=0||type!=expectedType||size>bytes.Length)return null;
            return bytes.Take((int)size).ToArray();
        }catch{return null;}
    }
    static string MouseText(uint node,uint pid){
        var bytes=MouseProperty(node,new Guid("A45C254E-DF1C-4EFD-8020-67D146A850E0"),pid,0x12);
        return bytes==null?null:Safe(Encoding.Unicode.GetString(bytes).TrimEnd('\0'));
    }
    static string MouseName(uint node){
        string name=MouseText(node,14);return String.IsNullOrWhiteSpace(name)?MouseText(node,2):name;
    }
    static bool GenericMouseName(string name){
        if(String.IsNullOrWhiteSpace(name))return true;
        string n=name.ToLowerInvariant();
        return n.Contains("hid-compliant")||n.Contains("hid-совмест")||n.Contains("hid-устройств")||n.Contains("usb input device")||n.Contains("usb-устройство ввода")||n.Contains("usb composite device")||n.Contains("составное usb")||n=="mouse"||n=="мышь";
    }
    static bool IsUsbHubName(string name){string n=(name??"").ToLowerInvariant();return n.Contains("usb hub")||n.Contains("usb-концентратор")||n.Contains("usb концентратор")||n.Contains("root hub")||n.Contains("корневой usb");}
    static bool IsVirtualMouse(string id,string name){
        string n=((id??"")+" "+(name??"")).ToLowerInvariant();
        return n.StartsWith("root\\")||n.StartsWith("swd\\")||n.Contains("rdp_mou")||n.Contains("virtual")||n.Contains("виртуаль")||n.Contains("touchpad")||n.Contains("тачпад")||n.Contains("synaptics")||n.Contains("precision touch")||n.Contains("trackpoint");
    }
    static void ReadPointingDevices(BtState state){
        IntPtr set=IntPtr.Zero;
        try{
            var cls=new Guid("4D36E96F-E325-11CE-BFC1-08002BE10318"); // Mouse device setup class
            set=SetupDiGetClassDevs(ref cls,null,IntPtr.Zero,2); // DIGCF_PRESENT
            if(set==IntPtr.Zero||set==new IntPtr(-1))return;
            for(uint i=0;i<64;i++){
                var info=new MouseDevInfo{Size=(uint)Marshal.SizeOf(typeof(MouseDevInfo))};
                if(!SetupDiEnumDeviceInfo(set,i,ref info)){if(Marshal.GetLastWin32Error()==259)state.PointingRead=true;break;}
                uint status,problem;
                if(CM_Get_DevNode_Status(out status,out problem,info.DevInst,0)!=0||(status&8)==0||problem!=0)continue;
                string id=MouseId(info.DevInst),name=MouseName(info.DevInst);
                if(String.IsNullOrEmpty(id)||IsVirtualMouse(id,name))continue;
                // Prefer a real device/receiver friendly name over generic HID mouse interface.
                // Stop at bus/root controllers, inspect at most three related device ancestors.
                uint node=info.DevInst;
                for(int depth=0;depth<3&&GenericMouseName(name);depth++){
                    uint parent;if(CM_Get_Parent(out parent,node,0)!=0)break;
                    string parentId=MouseId(parent)??"";
                    if(!(parentId.StartsWith("USB\\VID_",StringComparison.OrdinalIgnoreCase)||parentId.StartsWith("HID\\",StringComparison.OrdinalIgnoreCase)||parentId.StartsWith("BTHENUM\\",StringComparison.OrdinalIgnoreCase)||parentId.StartsWith("BTHLEDEVICE\\",StringComparison.OrdinalIgnoreCase)))break;
                    string parentName=MouseName(parent);if(IsVirtualMouse(parentId,parentName)){name=null;break;}
                    if(IsUsbHubName(parentName))break;
                    if(!GenericMouseName(parentName)){name=parentName;break;}node=parent;
                }
                if(IsUsbHubName(name))name="HID mouse";
                if(String.IsNullOrWhiteSpace(name)||IsVirtualMouse(id,name))continue;
                // Exact mouse devnode only. Receiver/ancestor charge might describe a different peripheral.
                var charge=MouseProperty(info.DevInst,new Guid("49CD1F76-5626-4B17-A4E8-18B4AA1A2213"),10,3);
                int? battery=charge!=null&&charge.Length==1&&charge[0]<=100?(int?)charge[0]:null;
                state.PointingDevices.Add(new BtDevice{Name=name,Id=id,Category="windows-pointing",Connected=true,Battery=battery});
            }
            // Grouping by actual devnode id only; multiple mice of same model are not conflated.
            state.PointingDevices=state.PointingDevices.GroupBy(d=>d.Id,StringComparer.OrdinalIgnoreCase).Select(g=>g.First()).OrderBy(d=>GenericMouseName(d.Name)).ThenByDescending(d=>d.Battery.HasValue).ToList();
        }catch(Exception e){Debug.WriteLine("Kaplya pointing devices: "+e.GetType().Name);}
        finally{if(set!=IntPtr.Zero&&set!=new IntPtr(-1))SetupDiDestroyDeviceInfoList(set);}
    }
    internal static BtState Bluetooth(bool includePaired){
        var result=new BtState();result.AudioOutput=DefaultAudioOutput(out result.AudioBattery);ReadClassic(result);ReadPointingDevices(result);try{ReadBluetoothWinRt(result,includePaired);}catch{result.Restricted=true;}
        result.Devices=result.Devices.Where(d=>d.Connected||(includePaired&&d.Paired)).OrderByDescending(d=>d.Connected).ThenBy(DevicePriority).ThenBy(d=>d.Name,StringComparer.CurrentCultureIgnoreCase).ToList();
        // Stale paired batteries are not shown: only active endpoint readings qualify.
        foreach(var d in result.Devices)if(!d.Connected)d.Battery=null;
        return result;
    }
}

partial class Dock {
    // Own timers/labels; no interference with taskbar drag or media controls.
    readonly DispatcherTimer wifiClick=new DispatcherTimer(),btClick=new DispatcherTimer(),keyboardClick=new DispatcherTimer(),connectivityPoll=new DispatcherTimer{Interval=TimeSpan.FromSeconds(10)},keyboardPoll=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(300)};
    KaplyaConnectivity.WifiState wifiState=new KaplyaConnectivity.WifiState();
    KaplyaConnectivity.BtState btState=new KaplyaConnectivity.BtState();
    bool connectivityClosed,wifiBusy,btBusy,connectBusy,wifiRequestList,btRequestList;
    TextBlock wifiIcon,wifiIndicator,btFirstName,btFirstBattery,btSecondName,btSecondBattery,keyboardLabel;
    StackPanel wifiList,btList;GlassWindow wifiPanelOwner,btPanelOwner,connectivityMenu;
    string wifiNotice;
    PasswordBox wifiPasswordBox;
    KaplyaConnectivity.WifiNetwork wifiSelected;
    Button keyboardSource;
    readonly uint ownInputPid=(uint)Process.GetCurrentProcess().Id;
    KaplyaConnectivity.InputTarget lastExternalInput,keyboardTarget;
    bool inputPickerOpen;
    DateTime wifiAt=DateTime.MinValue,btAt=DateTime.MinValue,btListAt=DateTime.MinValue;
    static string Conn(string ru,string en){return Art.English?en:ru;}
    static string Charge(int? value){return value.HasValue?value.Value.ToString()+"%":"";}
    // Independent of the Bluetooth/Wi-Fi tools preference: network status belongs to the right tray.
    readonly DispatcherTimer networkPoll=new DispatcherTimer{Interval=TimeSpan.FromSeconds(3)};
    KaplyaConnectivity.NetworkStatus networkState=new KaplyaConnectivity.NetworkStatus();
    DateTime networkAt=DateTime.MinValue;
    bool networkBusy;
    Button networkButton;
    TextBlock networkIcon;
    static string NetworkGlyph(KaplyaConnectivity.NetworkStatus state){
        if(state.Level<0)return "\uE897"; // unknown, not offline
        if(state.Level<3)return "\uE774"; // Windows-style globe for offline/limited
        if(state.InterfaceType==6)return "\uE839"; // monitor + Ethernet plug
        if(state.InterfaceType==71)return "\uE701"; // Wi-Fi
        return "\uE703"; // connected, transport unspecified
    }
    static string NetworkHint(KaplyaConnectivity.NetworkStatus state){
        var transport=state.InterfaceType==6?"Ethernet":state.InterfaceType==71?"Wi-Fi":Conn("Сеть","Network");
        switch(state.Level){
            case 3:return transport+" · "+Conn("Есть доступ к Интернету","Internet access");
            case 2:return transport+" · "+Conn("Ограниченный доступ к Интернету","Limited Internet access");
            case 1:return transport+" · "+Conn("Без доступа к Интернету","No Internet access");
            case 0:return Conn("Нет подключения к сети","Not connected");
            default:return Conn("Состояние сети недоступно","Network status unknown");
        }
    }
    void PaintNetworkStatus(){
        if(networkButton==null||networkIcon==null)return;
        var state=networkState;
        if(networkAt==DateTime.MinValue||DateTime.UtcNow-networkAt>TimeSpan.FromSeconds(12))state=new KaplyaConnectivity.NetworkStatus();
        networkIcon.Text=NetworkGlyph(state);
        networkIcon.Foreground=Art.TextB(state.Level==3?"F8FCFF":state.Level==2||state.Level==1?"FFC58B":"B8CCD7");
        string hint=NetworkHint(state);
        if(!Equals(networkButton.ToolTip,hint)){networkButton.ToolTip=hint;System.Windows.Automation.AutomationProperties.SetName(networkButton,hint);}
    }
    async void SampleNetworkStatus(){
        if(closing||connectivityClosed||networkButton==null||!networkButton.IsLoaded)return;
        PaintNetworkStatus();if(networkBusy)return;
        networkBusy=true;
        try{
            var value=await Task.Run(()=>KaplyaConnectivity.ReadNetworkStatus());
            if(!closing&&!connectivityClosed){networkState=value;networkAt=DateTime.UtcNow;PaintNetworkStatus();}
        }catch{
            if(!closing&&!connectivityClosed){networkState=new KaplyaConnectivity.NetworkStatus();networkAt=DateTime.UtcNow;PaintNetworkStatus();}
        }finally{networkBusy=false;}
    }
    FrameworkElement NetworkIndicatorTile(int h,bool small){
        var icon=Art.Glyph("\uE897",small?18:21,"B8CCD7");
        var b=ConnectivityButton(icon,Conn("Состояние сети","Network status"),small?45:54,h,()=>{
            if(closing||pinDragActive||islandDragActive)return;
            ConnSettings("ms-settings:network-status");
        });
        networkButton=b;networkIcon=icon;PaintNetworkStatus();
        b.Loaded+=(s,e)=>{if(ReferenceEquals(networkButton,b)&&!closing){networkPoll.Start();SampleNetworkStatus();}};
        b.Unloaded+=(s,e)=>{if(ReferenceEquals(networkButton,b)){networkPoll.Stop();networkButton=null;networkIcon=null;}};
        return b;
    }
    void SetupConnectivityIsland(){
        double delay=System.Windows.Forms.SystemInformation.DoubleClickTime+25;
        wifiClick.Interval=btClick.Interval=keyboardClick.Interval=TimeSpan.FromMilliseconds(delay);
        wifiClick.Tick+=(s,e)=>{wifiClick.Stop();if(!closing&&!pinDragActive&&!islandDragActive)Open("wifi");};
        btClick.Tick+=(s,e)=>{btClick.Stop();if(!closing&&!pinDragActive&&!islandDragActive)Open("bluetooth");};
        keyboardClick.Tick+=(s,e)=>{keyboardClick.Stop();if(!closing&&!pinDragActive&&!islandDragActive&&keyboardSource!=null&&keyboardSource.IsLoaded)OpenKeyboardPicker(keyboardSource);};
        connectivityPoll.Tick+=(s,e)=>SampleConnectivity();
        networkPoll.Tick+=(s,e)=>SampleNetworkStatus();
        keyboardPoll.Tick+=(s,e)=>PaintKeyboardLayout();
        Loaded+=(s,e)=>{if(!closing){connectivityPoll.Start();keyboardPoll.Start();SampleConnectivity();PaintKeyboardLayout();}};
        Closed+=(s,e)=>{connectivityClosed=true;CancelConnectivityClicks();connectivityPoll.Stop();keyboardPoll.Stop();networkPoll.Stop();CloseConnectivityMenu();};
    }
    void SampleConnectivity(){
        if(connectivityClosed||closing||(!pref.ConnectivityIsland&&page!="wifi"&&page!="bluetooth"))return;
        ReadWifi(page=="wifi"&&panel!=null);ReadBluetooth(page=="bluetooth"&&panel!=null);
    }
    async void ReadWifi(bool list){
        if(connectivityClosed)return;
        if(wifiBusy){if(list)wifiRequestList=true;return;}
        wifiBusy=true;
        try{
            var value=await Task.Run(()=>KaplyaConnectivity.Wifi(list));if(connectivityClosed)return;
            wifiState=value;wifiAt=DateTime.UtcNow;PaintConnectivity();if(list)DrawWifiPanel();
        }catch{if(!connectivityClosed){wifiState=new KaplyaConnectivity.WifiState{Failed=true};wifiAt=DateTime.UtcNow;PaintConnectivity();DrawWifiPanel();}}
        finally{wifiBusy=false;if(wifiRequestList&&!connectivityClosed){wifiRequestList=false;if(page=="wifi"&&panel!=null)ReadWifi(true);}}
    }
    async void ReadBluetooth(bool list){
        if(connectivityClosed)return;
        if(btBusy){if(list)btRequestList=true;DrawBluetoothPanel();return;}
        btBusy=true;DrawBluetoothPanel();
        try{
            var value=await Task.Run(()=>KaplyaConnectivity.Bluetooth(list));if(connectivityClosed)return;
            bool previous=ConnectivityHasBattery();btState=value;btAt=DateTime.UtcNow;if(list)btListAt=btAt;RefreshConnectivityWidth(previous);
        }catch{if(!connectivityClosed){bool previous=ConnectivityHasBattery();btState=new KaplyaConnectivity.BtState{Restricted=true};btAt=DateTime.UtcNow;if(list)btListAt=btAt;RefreshConnectivityWidth(previous);}}
        finally{
            btBusy=false;
            if(!connectivityClosed){
                bool again=btRequestList&&page=="bluetooth"&&panel!=null;btRequestList=false;
                if(again)ReadBluetooth(true);else DrawBluetoothPanel();
            }
        }
    }
    void CancelConnectivityClicks(){wifiClick.Stop();btClick.Stop();keyboardClick.Stop();}
    void CaptureKeyboardTarget(){
        var current=KaplyaConnectivity.ForegroundInput();
        if(current!=null&&current.Process!=ownInputPid)lastExternalInput=current;
        keyboardTarget=lastExternalInput??current;
    }
    void PaintKeyboardLayout(){
        if(connectivityClosed||closing||!pref.ConnectivityIsland||keyboardLabel==null||!keyboardLabel.IsLoaded)return;
        var current=KaplyaConnectivity.ForegroundInput();
        if(current!=null&&current.Process!=ownInputPid)lastExternalInput=current;
        var target=current!=null&&current.Process==ownInputPid?lastExternalInput??current:current;
        string layout=KaplyaConnectivity.KeyboardLayout(target);
        if(keyboardLabel.Text!=layout)keyboardLabel.Text=layout;
    }
    Button ConnectivityButton(UIElement item,string hint,double width,int height,Action click){
        var btn=Art.Btn(item,hint,width,height,click,pref.Motion,false);
        // Keep layout and icon edges within their fixed slot on hover and press.
        var outer=btn.Content as Grid;if(outer!=null){
            outer.ClipToBounds=true;
            foreach(var border in outer.Children.OfType<Border>())if(ReferenceEquals(border.Child,item))border.RenderTransform=Transform.Identity;
        }
        return btn;
    }
    FrameworkElement KeyboardLayoutTile(int h,bool small){
        keyboardLabel=Art.Txt(KaplyaConnectivity.KeyboardLayout(),small?13:15,"D8F3FF",true);
        keyboardLabel.HorizontalAlignment=HorizontalAlignment.Center;keyboardLabel.VerticalAlignment=VerticalAlignment.Center;
        var b=ConnectivityButton(keyboardLabel,Conn("Раскладка клавиатуры","Keyboard layout"),small?45:54,h,()=>{if(!islandDragActive&&!pinDragActive){CancelConnectivityClicks();keyboardClick.Start();}});
        keyboardSource=b;
        b.PreviewMouseLeftButtonDown+=(sender,e)=>{
            if(e.ClickCount>=2){CancelConnectivityClicks();e.Handled=true;ConnSettings("ms-settings:regionlanguage");}
            else CaptureKeyboardTarget();
        };
        b.MouseEnter+=(sender,e)=>{if(!inputPickerOpen)CaptureKeyboardTarget();};
        b.Unloaded+=(sender,e)=>keyboardClick.Stop();
        return b;
    }
    async void ChooseKeyboardLayout(KaplyaConnectivity.InputTarget target,IntPtr layout){
        CloseConnectivityMenu();
        if(target==null||layout==IntPtr.Zero||!Native.IsWindow(target.Root))return;
        await Task.Delay(80);if(closing)return;
        var fg=KaplyaConnectivity.ForegroundInput();
        // Closing the picker can focus Kaplya. Return focus to the prior app only,
        // never change a different window opened by the user meanwhile.
        if(fg!=null&&fg.Process==ownInputPid){Native.SetForegroundWindow(target.Root);await Task.Delay(140);}
        fg=KaplyaConnectivity.ForegroundInput();
        if(fg==null||fg.Root!=target.Root||fg.Process!=target.Process)return;
        target=fg;
        var installed=KaplyaConnectivity.InstalledLayouts();
        if(!installed.Any(x=>x.Handle==layout))return;
        int steps=Math.Min(8,installed.Count);
        for(int i=0;i<=steps;i++){
            if(closing)return;
            fg=KaplyaConnectivity.ForegroundInput();
            if(fg==null||fg.Root!=target.Root||fg.Process!=target.Process)return;
            target=fg;
            if(KaplyaConnectivity.ActiveLayout(target)==layout){lastExternalInput=target;PaintKeyboardLayout();return;}
            if(i==steps||!KaplyaConnectivity.NativeLayoutStep(target))break;
            // Windows applies its native language selection after releasing Win.
            await Task.Delay(450);
        }
        PaintKeyboardLayout();
        // No guessed label. The actual input method remains visible.
        var text=Conn("Windows не подтвердила переключение раскладки. Попробуйте Win + Пробел в нужном приложении.","Windows did not confirm the layout switch. Try Win + Space in the intended app.");
        MessageBox.Show(text,"Kaplya",MessageBoxButton.OK,MessageBoxImage.Information);
    }
    void OpenKeyboardPicker(Button source){
        if(closing||islandDragActive||pinDragActive)return;
        var target=keyboardTarget;var layouts=KaplyaConnectivity.InstalledLayouts();var activeLayout=KaplyaConnectivity.ActiveLayout(target);
        CloseConnectivityMenu();Dismiss();CloseAppPreview();
        var menu=new GlassWindow(true,pref.Shade){Owner=this,ShowActivated=true,Waves=pref.WaterOn};
        double w=244,h=46+Math.Max(1,Math.Min(layouts.Count,6))*36;
        menu.Title=Conn("Раскладки клавиатуры","Keyboard layouts");menu.Configure(w,h,18,pref.Shade,pref.Motion);
        var items=new StackPanel{Margin=new Thickness(9,8,9,8)};menu.Body.Children.Add(items);
        var scroll=new ScrollViewer{MaxHeight=216,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled};var rows=new StackPanel();scroll.Content=rows;items.Children.Add(scroll);
        foreach(var l in layouts){
            var selected=l.Handle==activeLayout;var row=new Grid{Width=w-30};row.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(46)});row.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(1,GridUnitType.Star)});row.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(22)});
            row.Children.Add(Art.Txt(l.Code,13,"A8F0FF",true));var label=Art.Txt(l.Name,12,"F6FCFF",true);label.TextTrimming=TextTrimming.CharacterEllipsis;Grid.SetColumn(label,1);row.Children.Add(label);
            if(selected){var check=Art.Glyph("\uE73E",14,"A8F0FF");Grid.SetColumn(check,2);row.Children.Add(check);}
            var item=Art.Btn(row,l.Name,w-22,36,()=>ChooseKeyboardLayout(target,l.Handle),pref.Motion,false,selected);rows.Children.Add(item);
        }
        if(layouts.Count==0)rows.Children.Add(ConnHint(Conn("Раскладки недоступны","Layouts unavailable")));
        items.Children.Add(Art.Btn(Art.Txt(Conn("Язык и регион","Language & region"),12,"A8EFFF",true),Conn("Параметры языка","Language settings"),w-18,30,()=>ConnSettings("ms-settings:regionlanguage"),pref.Motion));
        var a=source.PointToScreen(new Point(0,0));var b=source.PointToScreen(new Point(source.ActualWidth,source.ActualHeight));
        var bounds=System.Windows.Forms.Screen.FromPoint(new System.Drawing.Point((int)a.X,(int)a.Y)).WorkingArea;double scale=Scale>0?Scale:1;
        menu.Left=Math.Max(bounds.Left/scale+6,Math.Min(bounds.Right/scale-w-6,(a.X+b.X)/(2*scale)-w/2));
        menu.Top=Math.Max(bounds.Top/scale+6,Math.Min(bounds.Bottom/scale-h-6,pref.Top?b.Y/scale+8:a.Y/scale-h-8));
        menu.PreviewKeyDown+=(sender,e)=>{if(e.Key==Key.Escape)CloseConnectivityMenu();};
        menu.Deactivated+=(sender,e)=>{if(ReferenceEquals(menu,connectivityMenu))CloseConnectivityMenu();};
        menu.Closed+=(sender,e)=>{inputPickerOpen=false;if(ReferenceEquals(menu,connectivityMenu)){connectivityMenu=null;pinMenuOpen=false;}if(!closing)Later();};
        connectivityMenu=menu;inputPickerOpen=true;pinMenuOpen=true;EdgeShowNow();SizeFor(true,true);
        try{menu.Show();menu.Activate();}catch{CloseConnectivityMenu();}
    }
    void ConnSettings(string uri){CloseConnectivityMenu();CancelConnectivityClicks();Run(uri);}
    void WireConnectivityControl(Button btn,DispatcherTimer timer,string pageKey,string settingsUri){
        btn.PreviewMouseLeftButtonDown+=(s,e)=>{
            if(e.ClickCount>=2){CancelConnectivityClicks();e.Handled=true;ConnSettings(settingsUri);}
        };
        btn.PreviewMouseRightButtonUp+=(s,e)=>{e.Handled=true;CancelConnectivityClicks();OpenConnectivityMenu(btn,pageKey,settingsUri);};
        btn.Unloaded+=(s,e)=>timer.Stop();
    }
    FrameworkElement WifiTile(int h,bool small){
        var holder=new StackPanel{HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center};
        wifiIcon=Art.Glyph("\uE701",small?17:20,"D8F3FF");holder.Children.Add(wifiIcon);
        wifiIndicator=Art.Txt("",9,"CBEAF9",true);wifiIndicator.Visibility=Visibility.Collapsed;wifiIndicator.HorizontalAlignment=HorizontalAlignment.Center;holder.Children.Add(wifiIndicator);
        var b=ConnectivityButton(holder,Conn("Сети Wi-Fi","Wi-Fi networks"),small?45:54,h,()=>{CancelConnectivityClicks();wifiClick.Start();});
        WireConnectivityControl(b,wifiClick,"wifi","ms-settings:network-wifi");PaintConnectivity();return b;
    }
    FrameworkElement BluetoothTile(int h,bool small){
        double width=BluetoothWidth(small);var row=Art.Row();row.HorizontalAlignment=HorizontalAlignment.Center;row.Width=width-12;row.ClipToBounds=true;
        var glyph=Art.Glyph("\uE702",small?15:16,"9FECFF");glyph.Margin=new Thickness(0,0,5,0);row.Children.Add(glyph);
        var col=new StackPanel{Width=width-38,VerticalAlignment=VerticalAlignment.Center};
        Func<bool,Grid> make=first=>{
            var line=new Grid{Margin=new Thickness(0,first?0:1,0,0)};line.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(1,GridUnitType.Star)});line.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(1,GridUnitType.Auto)});
            var name=Art.Txt("",small?9:10,"EDF8FF",true);name.Margin=new Thickness(0,0,3,0);name.TextTrimming=TextTrimming.CharacterEllipsis;line.Children.Add(name);
            var charge=Art.Txt("",small?9:10,"A8ECFF",true);charge.Visibility=Visibility.Collapsed;charge.Margin=new Thickness(3,0,0,0);charge.HorizontalAlignment=HorizontalAlignment.Right;Grid.SetColumn(charge,1);line.Children.Add(charge);
            if(first){btFirstName=name;btFirstBattery=charge;}else{btSecondName=name;btSecondBattery=charge;}return line;
        };
        col.Children.Add(make(true));col.Children.Add(make(false));row.Children.Add(col);
        var b=ConnectivityButton(row,Conn("Bluetooth, аудиовыход и заряд","Bluetooth, audio output and battery"),width,h,()=>{CancelConnectivityClicks();btClick.Start();});
        WireConnectivityControl(b,btClick,"bluetooth","ms-settings:bluetooth");PaintConnectivity();return b;
    }
    static string CompactDeviceName(KaplyaConnectivity.BtDevice device){
        int kind=KaplyaConnectivity.DevicePriority(device);
        if(device.Category=="audio-output"||kind==0)return Conn("Звук","Audio");
        if(kind==1)return Conn("Мышь","Mouse");
        return Conn("Устр.","Device");
    }
    KaplyaConnectivity.BtDevice[] ConnectivityTileDevices(){
        var all=btState.Devices.Where(d=>d.Connected).OrderBy(KaplyaConnectivity.DevicePriority).ToList();
        var preferred=new List<KaplyaConnectivity.BtDevice>();
        var audio=all.FirstOrDefault(d=>KaplyaConnectivity.DevicePriority(d)==0);
        // Keep a detected default output visible when not represented by Bluetooth metadata.
        // Match only the full friendly name, not model substrings.
        if(!String.IsNullOrWhiteSpace(btState.AudioOutput)&&!all.Any(d=>String.Equals(d.Name,btState.AudioOutput,StringComparison.CurrentCultureIgnoreCase)))
            preferred.Add(new KaplyaConnectivity.BtDevice{Name=btState.AudioOutput,Category="audio-output",Connected=true,Battery=btState.AudioBattery});
        else if(audio!=null)preferred.Add(audio);
        var pointer=all.FirstOrDefault(d=>KaplyaConnectivity.DevicePriority(d)==1)??btState.PointingDevices.FirstOrDefault();if(pointer!=null)preferred.Add(pointer);
        return preferred.Concat(all.Where(d=>!preferred.Contains(d))).Take(2).ToArray();
    }
    bool ConnectivityHasBattery(){return ConnectivityTileDevices().Any(d=>d.Battery.HasValue);}
    double BluetoothWidth(bool small){return ConnectivityHasBattery()?(small?124:148):(small?82:94);}
    double ConnectivityWidth(bool small){return BluetoothWidth(small)+2*(small?45:54)+13;}
    void RefreshConnectivityWidth(bool previous){
        // Rebuild only on transitions between zero and one-or-more visible battery readings.
        // Regular level changes update text without shifting the rest of the taskbar.
        if(previous!=ConnectivityHasBattery()&&pref.ConnectivityIsland&&started&&!closing){Build();}
        else PaintConnectivity();
    }
    void PaintCharge(TextBlock label,int? value){
        label.Text=Charge(value);label.Visibility=value.HasValue?Visibility.Visible:Visibility.Collapsed;
    }
    void PaintConnectivity(){
        if(wifiIcon!=null){
            wifiIcon.Foreground=Art.TextB(wifiState.Connected?"86F4FF":"B8CCD7");
            wifiIndicator.Text=wifiState.Signal.HasValue?wifiState.Signal.Value.ToString()+"%":"";
            wifiIndicator.Visibility=wifiState.Signal.HasValue?Visibility.Visible:Visibility.Collapsed;
        }
        if(btFirstName==null)return;
        var connected=ConnectivityTileDevices();
        if(connected.Length==0){
            btFirstName.Text="Bluetooth";btSecondName.Text="";
            PaintCharge(btFirstBattery,null);PaintCharge(btSecondBattery,null);
        }else{
            btFirstName.Text=CompactDeviceName(connected[0]);PaintCharge(btFirstBattery,connected[0].Battery);
            btSecondName.Text=connected.Length>1?CompactDeviceName(connected[1]):"";
            PaintCharge(btSecondBattery,connected.Length>1?connected[1].Battery:null);
        }
        btSecondName.Visibility=String.IsNullOrEmpty(btSecondName.Text)?Visibility.Collapsed:Visibility.Visible;
    }
    void CloseConnectivityMenu(){var old=connectivityMenu;connectivityMenu=null;if(old!=null){pinMenuOpen=false;try{old.Close();}catch{}}}
    void OpenConnectivityMenu(Button source,string pageKey,string uri){
        if(closing||islandDragActive||pinDragActive)return;
        CloseConnectivityMenu();Dismiss();CloseAppPreview();
        if(currentPinWindow!=null){var old=currentPinWindow;currentPinWindow=null;old.Close();}
        var menu=new GlassWindow(true,pref.Shade){Owner=this,ShowActivated=true,Waves=pref.WaterOn};
        bool wifi=pageKey=="wifi";double w=258,h=wifi?145:108;menu.Title=wifi?"Wi-Fi":"Bluetooth";menu.Configure(w,h,18,pref.Shade,pref.Motion);
        var items=new StackPanel{Margin=new Thickness(9,8,9,8)};menu.Body.Children.Add(items);
        Action<string,string,Action> add=(title,icon,action)=>{
            var row=Art.Row();row.Children.Add(Art.Glyph(icon,16,"A8F0FF"));var label=Art.Txt(title,12,"F6FCFF",true);label.Margin=new Thickness(8,0,0,0);row.Children.Add(label);
            items.Children.Add(Art.Btn(row,title,w-18,38,()=>{CloseConnectivityMenu();action();},pref.Motion));
        };
        add(wifi?Conn("Показать сети","Show networks"):Conn("Показать устройства","Show devices"),wifi?"\uE701":"\uE702",()=>Open(pageKey));
        add(wifi?Conn("Параметры Wi-Fi","Wi-Fi settings"):Conn("Параметры Bluetooth","Bluetooth settings"),"\uE713",()=>ConnSettings(uri));
        if(wifi)add(Conn("Сеть и Интернет","Network & internet"),"\uE774",()=>ConnSettings("ms-settings:network-status"));
        var a=source.PointToScreen(new Point(0,0));var b=source.PointToScreen(new Point(source.ActualWidth,source.ActualHeight));
        var bounds=System.Windows.Forms.Screen.FromPoint(new System.Drawing.Point((int)a.X,(int)a.Y)).WorkingArea;double scale=Scale>0?Scale:1;
        menu.Left=Math.Max(bounds.Left/scale+6,Math.Min(bounds.Right/scale-w-6,(a.X+b.X)/(2*scale)-w/2));
        menu.Top=Math.Max(bounds.Top/scale+6,Math.Min(bounds.Bottom/scale-h-6,pref.Top?b.Y/scale+8:a.Y/scale-h-8));
        menu.PreviewKeyDown+=(s,e)=>{if(e.Key==Key.Escape)CloseConnectivityMenu();};
        menu.Deactivated+=(s,e)=>{if(ReferenceEquals(menu,connectivityMenu))CloseConnectivityMenu();};
        menu.Closed+=(s,e)=>{if(ReferenceEquals(menu,connectivityMenu)){connectivityMenu=null;pinMenuOpen=false;}if(!closing)Later();};
        connectivityMenu=menu;pinMenuOpen=true;EdgeShowNow();SizeFor(true,true);
        try{menu.Show();menu.Activate();}catch{CloseConnectivityMenu();}
    }
    TextBlock ConnHint(string text){var t=Art.Txt(text,12,"CBE5F5");t.TextWrapping=TextWrapping.Wrap;t.TextTrimming=TextTrimming.None;t.Margin=new Thickness(6,5,6,7);return t;}
    void ClearWifiEditor(){if(wifiPasswordBox!=null)wifiPasswordBox.Clear();wifiPasswordBox=null;wifiSelected=null;}
    void WifiPanel(){
        ClearWifiEditor();wifiNotice=null;
        var actions=Art.Row();actions.Children.Add(Option(Conn("Обновить","Refresh"),"\uE72C",118,()=>ReadWifi(true)));actions.Children.Add(Option(Conn("Параметры Wi-Fi","Wi-Fi settings"),"\uE713",242,()=>ConnSettings("ms-settings:network-wifi")));content.Children.Add(actions);
        wifiList=new StackPanel();wifiPanelOwner=panel;content.Children.Add(wifiList);
        var owner=panel;owner.Closed+=(sender,e)=>{if(wifiPanelOwner==owner)ClearWifiEditor();};
        DrawWifiPanel();ReadWifi(true);
    }
    void DrawWifiPanel(){
        if(wifiList==null||page!="wifi"||panel==null||panel!=wifiPanelOwner)return;
        if(wifiPasswordBox!=null)return; // Background scans must not erase a password being entered.
        wifiList.Children.Clear();
        string title;
        if(wifiAt==DateTime.MinValue)title=Conn("Проверяем адаптер Wi-Fi…","Checking Wi-Fi adapter…");
        else if(wifiState.Connected)title=String.IsNullOrWhiteSpace(wifiState.NetworkName)?Conn("Wi-Fi подключён (SSID недоступен)","Wi-Fi connected (SSID unavailable)"):wifiState.NetworkName+" · "+Conn("Подключено","Connected");
        else if(wifiState.NoAdapter)title=Conn("Нет доступного адаптера Wi-Fi","No Wi-Fi adapter available");
        else if(wifiState.ServiceUnavailable)title=Conn("Служба WLAN недоступна","WLAN service unavailable");
        else if(wifiState.Restricted)title=Conn("Доступ к Wi-Fi ограничен","Wi-Fi access restricted");
        else if(wifiState.Failed)title=Conn("Не удалось получить статус Wi-Fi","Could not read Wi-Fi status");
        else title=wifiState.Available?Conn("Нет подключения Wi-Fi","Wi-Fi not connected"):Conn("Адаптер Wi-Fi не найден или недоступен","Wi-Fi adapter unavailable or not found");
        wifiList.Children.Add(ConnHint(title));
        if(!String.IsNullOrEmpty(wifiNotice))wifiList.Children.Add(ConnHint(wifiNotice));
        if(wifiState.Networks.Count==0){
            string hint;
            if(wifiAt==DateTime.MinValue)hint=Conn("Получаем доступные сети…","Reading available networks…");
            else if(wifiState.NoAdapter)hint=Conn("Windows не обнаружила доступный адаптер Wi-Fi. Возможно, используется Ethernet или адаптер отключён.","Windows found no available Wi-Fi adapter. Ethernet may be in use, or the adapter may be disabled.");
            else if(wifiState.ServiceUnavailable)hint=Conn("Служба автонастройки WLAN недоступна. Проверьте параметры сети Windows.","WLAN AutoConfig is unavailable. Check Windows network settings.");
            else if(wifiState.Restricted)hint=Conn("Windows отказала в доступе к Wi-Fi. Проверьте разрешения в параметрах Windows.","Windows denied Wi-Fi access. Check permissions in Windows Settings.");
            else if(wifiState.Failed&&!wifiState.NetworksRead)hint=Conn("Не удалось запросить список сетей. Попробуйте обновить или открыть параметры Windows.","Could not query networks. Refresh or open Windows Settings.");
            else hint=Conn("Доступные сети не получены. Обновите список или откройте параметры Wi-Fi.","No networks returned. Refresh or open Wi-Fi settings.");
            wifiList.Children.Add(ConnHint(hint));
        }
        foreach(var n in wifiState.Networks.Take(32)){
            var card=new Border{CornerRadius=new CornerRadius(14),Background=Art.B("16FFFFFF"),BorderBrush=Art.B("32D7F6FF"),BorderThickness=new Thickness(1),Margin=new Thickness(0,2,0,3),Padding=new Thickness(5,2,5,2)};
            var row=new Grid{Width=338};row.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(1,GridUnitType.Star)});row.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(122)});
            var col=new StackPanel{Margin=new Thickness(5,2,5,2),VerticalAlignment=VerticalAlignment.Center};var name=Art.Txt(n.Name,13,"F6FCFF",true);name.TextTrimming=TextTrimming.CharacterEllipsis;col.Children.Add(name);
            var security=KaplyaConnectivity.WifiSecurity(n);
            col.Children.Add(Art.Txt((security=="Open"?Conn("Открытая сеть","Open network"):security=="Protected"?Conn("Защищена","Secured"):security)+" · "+n.Signal+"%",11,"CEEAF9"));row.Children.Add(col);
            var caption=n.Connected?Conn("Подключено","Connected"):!n.Connectable?Conn("Недоступна","Unavailable"):Conn("Подключить","Connect");
            var action=new Border{CornerRadius=new CornerRadius(11),Background=Art.B("20FFFFFF"),Margin=new Thickness(3),Padding=new Thickness(4),VerticalAlignment=VerticalAlignment.Center};
            var label=Art.Txt(caption,12,"A8EFFF",true);label.HorizontalAlignment=HorizontalAlignment.Center;label.TextAlignment=TextAlignment.Center;action.Child=label;Grid.SetColumn(action,1);row.Children.Add(action);
            var btn=Art.Btn(row,caption,342,47,()=>SelectWifi(n),pref.Motion,false,n.Connected);btn.IsEnabled=!connectBusy&&!n.Connected&&n.Connectable;card.Child=btn;wifiList.Children.Add(card);
        }
        wifiList.Children.Add(ConnHint(Conn("Пароли сохраняет только Windows. Корпоративные и другие специальные сети открываются в системном меню.","Only Windows stores passwords. Enterprise and other special networks use the system menu.")));
    }
    void SelectWifi(KaplyaConnectivity.WifiNetwork n){
        if(connectBusy||n==null||n.Connected||!n.Connectable)return;
        if(!String.IsNullOrWhiteSpace(n.Profile)){ConnectWifi(n,null);return;}
        if(!KaplyaConnectivity.NewWifiSupported(n)){
            wifiNotice=Conn("Выберите сеть в системном меню Wi-Fi.","Choose the network in Windows Wi-Fi.");
            DrawWifiPanel();Run("ms-availablenetworks:");return;
        }
        if(!n.Secure){ConnectWifi(n,null);return;}
        // Explicit selection opens an inline masked editor; scan completion cannot replace it.
        ClearWifiEditor();wifiSelected=n;wifiList.Children.Clear();
        var card=new Border{CornerRadius=new CornerRadius(16),Background=Art.B("24FFFFFF"),BorderBrush=Art.B("48D7F6FF"),BorderThickness=new Thickness(1),Padding=new Thickness(10)};
        var col=new StackPanel();col.Children.Add(ConnHint(n.Name+" · "+KaplyaConnectivity.WifiSecurity(n)));
        col.Children.Add(ConnHint(Conn("Пароль сети (Windows сохранит его в защищённом профиле)","Network password (Windows stores it in a protected profile)")));
        var password=new PasswordBox{FontSize=15,MaxLength=64,Margin=new Thickness(4,4,4,8),Padding=new Thickness(9,7,9,7),Background=Art.InputFill(),Foreground=Art.TextB("F6FCFF"),BorderBrush=Art.B("60C4EFFF"),BorderThickness=new Thickness(1)};
        wifiPasswordBox=password;col.Children.Add(password);
        var actions=Art.Row();
        Action confirm=()=>{
            if(wifiPasswordBox!=password||wifiSelected!=n||connectBusy)return;
            var secret=password.SecurePassword;
            if(secret.Length<8){secret.Dispose();password.Focus();return;}
            ClearWifiEditor();ConnectWifi(n,secret);
        };
        var ok=Art.Txt(Conn("Подключить","Connect"),12,"A8EFFF",true);ok.HorizontalAlignment=HorizontalAlignment.Center;
        actions.Children.Add(Art.Btn(ok,Conn("Подключить","Connect"),174,37,confirm,pref.Motion));
        var cancel=Art.Txt(Conn("Назад","Back"),12,"F6FCFF",true);cancel.HorizontalAlignment=HorizontalAlignment.Center;
        actions.Children.Add(Art.Btn(cancel,Conn("Назад","Back"),128,37,()=>{ClearWifiEditor();DrawWifiPanel();},pref.Motion));
        col.Children.Add(actions);card.Child=col;wifiList.Children.Add(card);
        password.PreviewKeyDown+=(sender,e)=>{if(e.Key==Key.Enter){e.Handled=true;confirm();}else if(e.Key==Key.Escape){e.Handled=true;ClearWifiEditor();DrawWifiPanel();}};
        password.Focus();
    }
    async void ConnectWifi(KaplyaConnectivity.WifiNetwork n,System.Security.SecureString secret){
        if(connectBusy||n==null||n.Connected||!n.Connectable){if(secret!=null)secret.Dispose();return;}
        connectBusy=true;wifiNotice=Conn("Подключаемся к сети…","Connecting to network…");DrawWifiPanel();
        try{
            KaplyaConnectivity.WifiConnectResult result;
            try{result=await Task.Run(()=>KaplyaConnectivity.Connect(n,secret));}
            finally{if(secret!=null)secret.Dispose();secret=null;}
            if(connectivityClosed)return;
            if(result.InvalidKey)wifiNotice=Conn("Проверьте пароль: 8–63 печатных ASCII-символа (или 64 шестнадцатеричных для WPA2).","Check password: 8–63 printable ASCII characters (or 64 hexadecimal digits for WPA2).");
            else if(result.Code!=0)wifiNotice=Conn("Windows отклонила подключение. Проверьте сеть и пароль в параметрах Wi-Fi.","Windows rejected the request. Check network and password in Wi-Fi settings.")+" ("+result.Code+")";
            else{
                bool connected=false;
                for(int i=0;i<20&&!connectivityClosed;i++){
                    await Task.Delay(1000);
                    if(await Task.Run(()=>KaplyaConnectivity.IsWifiConnected(n,result.Profile))){connected=true;break;}
                }
                wifiNotice=connected?Conn("Подключено: ","Connected: ")+n.Name:Conn("Подключение не подтверждено. Проверьте пароль или состояние сети в Windows.","Connection not confirmed. Check password or network status in Windows.");
            }
        }catch{wifiNotice=Conn("Подключение не удалось. Откройте параметры Wi-Fi.","Could not connect. Open Wi-Fi settings.");}
        finally{if(secret!=null)secret.Dispose();connectBusy=false;if(!connectivityClosed){DrawWifiPanel();ReadWifi(true);}}
    }
    void BluetoothPanel(){
        var actions=Art.Row();actions.Children.Add(Option(Conn("Обновить","Refresh"),"\uE72C",118,()=>ReadBluetooth(true)));actions.Children.Add(Option(Conn("Управление устройствами","Manage devices"),"\uE713",242,()=>ConnSettings("ms-settings:bluetooth")));content.Children.Add(actions);
        btList=new StackPanel();btPanelOwner=panel;content.Children.Add(btList);DrawBluetoothPanel();ReadBluetooth(true);
    }
    void DrawBluetoothPanel(){
        if(btList==null||page!="bluetooth"||panel==null||panel!=btPanelOwner)return;
        btList.Children.Clear();
        btList.Children.Add(ConnHint(btBusy?Conn("Обновляем устройства…","Refreshing devices…"):btListAt==DateTime.MinValue?Conn("Список ещё не проверен","Device list not checked yet"):Conn("Обновлено: ","Updated: ")+btListAt.ToLocalTime().ToString("HH:mm:ss")));
        if(!String.IsNullOrWhiteSpace(btState.AudioOutput)){
            var audioCard=new Border{CornerRadius=new CornerRadius(14),Background=Art.B("16FFFFFF"),BorderBrush=Art.B("32D7F6FF"),BorderThickness=new Thickness(1),Margin=new Thickness(0,2,0,3),Padding=new Thickness(10,6,10,6)};
            var audioRow=new Grid();audioRow.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(1,GridUnitType.Star)});if(btState.AudioBattery.HasValue)audioRow.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(73)});
            var audioCol=new StackPanel();audioCol.Children.Add(Art.Txt(btState.AudioOutput,13,"F6FCFF",true));
            audioCol.Children.Add(Art.Txt(Conn("Аудиовыход Windows (по умолчанию)","Windows default audio output"),11,"CBEAF9"));
            audioRow.Children.Add(audioCol);if(btState.AudioBattery.HasValue){var value=Art.Txt(Charge(btState.AudioBattery),16,"A3F2FF",true);value.HorizontalAlignment=HorizontalAlignment.Right;Grid.SetColumn(value,1);audioRow.Children.Add(value);}audioCard.Child=audioRow;btList.Children.Add(audioCard);
        }
        if(btState.Devices.Count==0)btList.Children.Add(ConnHint(btAt==DateTime.MinValue?Conn("Получаем список устройств…","Reading devices…"):btState.Restricted?Conn("Список Bluetooth недоступен Windows. Откройте параметры Bluetooth.","Windows Bluetooth list unavailable. Open Bluetooth settings."):Conn("Нет доступных подключённых или сопряжённых устройств Bluetooth.","No connected or paired Bluetooth devices returned.")));
        foreach(var d in btState.Devices.Take(32)){
            var card=new Border{CornerRadius=new CornerRadius(14),Background=Art.B("16FFFFFF"),BorderBrush=Art.B("32D7F6FF"),BorderThickness=new Thickness(1),Margin=new Thickness(0,2,0,3),Padding=new Thickness(10,6,10,6)};
            var row=new Grid();row.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(1,GridUnitType.Star)});row.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(73)});
            var col=new StackPanel();col.Children.Add(Art.Txt(d.Name,13,"F6FCFF",true));col.Children.Add(Art.Txt(d.Connected?Conn("Подключено","Connected"):Conn("Сопряжено, не подключено","Paired, not connected"),11,"CBEAF9"));row.Children.Add(col);
            if(d.Connected&&d.Battery.HasValue){var value=Art.Txt(Charge(d.Battery),16,"A3F2FF",true);value.HorizontalAlignment=HorizontalAlignment.Right;Grid.SetColumn(value,1);row.Children.Add(value);}else row.ColumnDefinitions[1].Width=new GridLength(0);card.Child=row;btList.Children.Add(card);
        }
        foreach(var d in btState.PointingDevices.Take(12)){
            var card=new Border{CornerRadius=new CornerRadius(14),Background=Art.B("16FFFFFF"),BorderBrush=Art.B("32D7F6FF"),BorderThickness=new Thickness(1),Margin=new Thickness(0,2,0,3),Padding=new Thickness(10,6,10,6)};
            var row=new Grid();row.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(1,GridUnitType.Star)});row.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(73)});
            var col=new StackPanel();var name=Art.Txt(d.Name,13,"F6FCFF",true);name.TextTrimming=TextTrimming.CharacterEllipsis;col.Children.Add(name);col.Children.Add(Art.Txt(Conn("Устройство ввода Windows","Windows pointing device"),11,"CBEAF9"));row.Children.Add(col);
            if(d.Battery.HasValue){var value=Art.Txt(Charge(d.Battery),16,"A3F2FF",true);value.HorizontalAlignment=HorizontalAlignment.Right;Grid.SetColumn(value,1);row.Children.Add(value);}else row.ColumnDefinitions[1].Width=new GridLength(0);card.Child=row;btList.Children.Add(card);
        }
        btList.Children.Add(ConnHint(Conn("Заряд отображается только для устройств, которые передают его Windows. Сопряжение выполняется в Windows.","Battery is shown only when the device reports it to Windows. Pairing stays in Windows.")));
    }
}
