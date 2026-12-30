using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;

internal static class WinRtOperation
{
    // .NET Framework needs the strong name when resolving this assembly from the GAC.
    const string Extensions = "System.WindowsRuntimeSystemExtensions, System.Runtime.WindowsRuntime, Version=4.0.0.0, Culture=neutral, PublicKeyToken=b77a5c561934e089";
    static readonly MethodInfo Converter = Type.GetType(Extensions, true)
        .GetMethods(BindingFlags.Public | BindingFlags.Static)
        .Single(method => {
            if (method.Name != "AsTask" || !method.IsGenericMethodDefinition ||
                method.GetGenericArguments().Length != 1) return false;
            var parameters = method.GetParameters();
            return parameters.Length == 1 && parameters[0].ParameterType.IsGenericType &&
                parameters[0].ParameterType.GetGenericTypeDefinition().Name == "IAsyncOperation`1";
        });

    internal static Task AsTask(object operation, Type resultType)
    {
        return (Task)Converter.MakeGenericMethod(resultType).Invoke(null, new[] { operation });
    }
}

// Best-effort discovery of Windows' current media session without an SDK
// package. Core Audio remains the fallback if this API is unavailable.
internal static class MediaSessionAssist
{
    const string Ns="Windows.Media.Control.";
    static Type RuntimeType(string name){
        foreach(string assembly in new[]{"Windows.Media.Control","Windows"}){
            try{var t=Type.GetType(Ns+name+", "+assembly+", ContentType=WindowsRuntime",false);if(t!=null)return t;}catch{}
        }
        return null;
    }
    static object Call(Type type,object instance,string name){return type.GetMethod(name,Type.EmptyTypes).Invoke(instance,null);}
    static bool Playing(Type sessionType,object session){
        if(session==null)return false;
        try{
            var info=Call(sessionType,session,"GetPlaybackInfo");
            if(info==null)return false;
            var infoType=RuntimeType("GlobalSystemMediaTransportControlsSessionPlaybackInfo");
            return String.Equals(Convert.ToString(infoType.GetProperty("PlaybackStatus").GetValue(info,null)),"Playing",StringComparison.OrdinalIgnoreCase);
        }catch{return true;}
    }
    // Keep only the most recently confirmed app ID in memory. A player can remove
    // its session when the last window closes. Track data must always be live.
    internal static volatile string LastSourceId;
    static string RememberSource(Type type,object session){
        var id=type.GetProperty("SourceAppUserModelId").GetValue(session,null) as string;
        if(!String.IsNullOrWhiteSpace(id))LastSourceId=id;
        return id;
    }
    public static string ActiveId(){
        try{
            var managerType=RuntimeType("GlobalSystemMediaTransportControlsSessionManager");
            var sessionType=RuntimeType("GlobalSystemMediaTransportControlsSession");
            if(managerType==null||sessionType==null)return null;
            var operation=Call(managerType,null,"RequestAsync");
            var manager=MediaAwait(operation,managerType);
            if(manager==null)return null;
            object current=Call(managerType,manager,"GetCurrentSession");
            object chosen=Playing(sessionType,current)?current:null;
            if(chosen==null){
                var sessions=Call(managerType,manager,"GetSessions") as IEnumerable;
                if(sessions!=null)foreach(object session in sessions)if(Playing(sessionType,session)){chosen=session;break;}
            }
            if(chosen==null)return null;
            return RememberSource(sessionType,chosen);
        }catch(Exception e){Debug.WriteLine("Kaplya media session: "+e.Message);return null;}
    }
    public sealed class TrackSnapshot {
        public string Title,Artist,SourceId,Album;
        public uint? TrackNumber;
        public TimeSpan? Duration,Position,Start,MinSeek,MaxSeek;
        public bool CanSeek{get{return Duration.HasValue&&Position.HasValue&&Start.HasValue&&MinSeek.HasValue&&MaxSeek.HasValue&&MaxSeek.Value>MinSeek.Value&&!String.IsNullOrWhiteSpace(SourceId)&&!String.IsNullOrWhiteSpace(Title);}}
        public bool SameTrack(TrackSnapshot other){
            return other!=null&&String.Equals(SourceId,other.SourceId,StringComparison.OrdinalIgnoreCase)&&String.Equals(Title,other.Title,StringComparison.Ordinal)&&String.Equals(Artist,other.Artist,StringComparison.Ordinal)&&String.Equals(Album,other.Album,StringComparison.Ordinal)&&TrackNumber==other.TrackNumber&&Start==other.Start&&Duration==other.Duration;
        }
    }
    static object MediaAwait(object op,Type resultType){
        if(op==null||resultType==null)return null;
        var t=WinRtOperation.AsTask(op,resultType);
        if(t==null||!t.Wait(1300))return null;
        return t.GetType().GetProperty("Result").GetValue(t,null);
    }
    static object MediaProp(Type t,object v,string name){
        if(t==null||v==null)return null;
        var p=t.GetProperty(name);return p==null?null:p.GetValue(v,null);
    }
    static string MediaStatus(Type st,object session){
        try{return Convert.ToString(MediaProp(RuntimeType("GlobalSystemMediaTransportControlsSessionPlaybackInfo"),Call(st,session,"GetPlaybackInfo"),"PlaybackStatus"));}catch{return "";}
    }
    // Seek only the same selected session/track that supplied the displayed timeline.
    static object SelectTrackSession(Type mt,Type st){
        var manager=MediaAwait(Call(mt,null,"RequestAsync"),mt);
        if(manager==null)return null;
        var current=Call(mt,manager,"GetCurrentSession");
        object chosen=current!=null&&MediaStatus(st,current)=="Playing"?current:null;
        if(chosen==null){
            var sessions=Call(mt,manager,"GetSessions") as IEnumerable;
            if(sessions!=null)foreach(object x in sessions)if(MediaStatus(st,x)=="Playing"){chosen=x;break;}
        }
        if(chosen==null&&current!=null&&MediaStatus(st,current)=="Paused")chosen=current;
        return chosen;
    }
    static TrackSnapshot Snapshot(Type st,object chosen){
        if(chosen==null)return null;
        var r=new TrackSnapshot{SourceId=RememberSource(st,chosen)};
        try{
            var pt=RuntimeType("GlobalSystemMediaTransportControlsSessionMediaProperties");
            var props=MediaAwait(Call(st,chosen,"TryGetMediaPropertiesAsync"),pt);
            r.Title=MediaProp(pt,props,"Title") as string;r.Artist=MediaProp(pt,props,"Artist") as string;
            r.Album=MediaProp(pt,props,"AlbumTitle") as string;
            var number=MediaProp(pt,props,"TrackNumber");
            if(number is uint)r.TrackNumber=(uint)number;
            else if(number is int&&(int)number>=0)r.TrackNumber=(uint)(int)number;
        }catch{}
        try{
            var tt=RuntimeType("GlobalSystemMediaTransportControlsSessionTimelineProperties");
            var timeline=Call(st,chosen,"GetTimelineProperties");
            var start=MediaProp(tt,timeline,"StartTime");var end=MediaProp(tt,timeline,"EndTime");var pos=MediaProp(tt,timeline,"Position");
            var stamp=MediaProp(tt,timeline,"LastUpdatedTime");
            if(start is TimeSpan&&end is TimeSpan){
                var lo=(TimeSpan)start;var hi=(TimeSpan)end;
                r.Start=lo;
                if(hi>lo&&hi-lo<TimeSpan.FromDays(30))r.Duration=hi-lo;
                var it=RuntimeType("GlobalSystemMediaTransportControlsSessionPlaybackInfo");
                var info=Call(st,chosen,"GetPlaybackInfo");
                var status=Convert.ToString(MediaProp(it,info,"PlaybackStatus"));
                if(pos is TimeSpan){
                    double seconds=((TimeSpan)pos-lo).TotalSeconds;
                    if(seconds>=0&&(r.Duration.HasValue||seconds>0)){
                        var rate=MediaProp(it,info,"PlaybackRate");
                        if(status=="Playing"&&rate is double&&stamp is DateTimeOffset&&r.Duration.HasValue){
                            double elapsed=(DateTimeOffset.UtcNow-(DateTimeOffset)stamp).TotalSeconds;
                            double speed=(double)rate;
                            if(elapsed>=0&&elapsed<86400&&speed>=0&&speed<=8)seconds+=elapsed*speed;
                        }
                        if(r.Duration.HasValue)seconds=Math.Min(seconds,r.Duration.Value.TotalSeconds);
                        if(seconds<TimeSpan.FromDays(30).TotalSeconds)r.Position=TimeSpan.FromSeconds(seconds);
                    }
                }
                var ct=RuntimeType("GlobalSystemMediaTransportControlsSessionPlaybackControls");
                var controls=MediaProp(it,info,"Controls");
                var supported=MediaProp(ct,controls,"IsPlaybackPositionEnabled");
                var min=MediaProp(tt,timeline,"MinSeekTime");var max=MediaProp(tt,timeline,"MaxSeekTime");
                if(r.Duration.HasValue&&supported is bool&&(bool)supported&&min is TimeSpan&&max is TimeSpan){
                    var first=(TimeSpan)min;var last=(TimeSpan)max;
                    if(first<lo)first=lo;if(last>hi)last=hi;
                    if(last>first){r.MinSeek=first-lo;r.MaxSeek=last-lo;}
                }
            }
        }catch{}
        return r;
    }
    public static TrackSnapshot ReadTrack(){
        try{
            var mt=RuntimeType("GlobalSystemMediaTransportControlsSessionManager");
            var st=RuntimeType("GlobalSystemMediaTransportControlsSession");
            if(mt==null||st==null)return null;
            return Snapshot(st,SelectTrackSession(mt,st));
        }catch(Exception e){Debug.WriteLine("Kaplya track info: "+e.Message);return null;}
    }
    // The WinRT method expects an absolute timeline position in 100-ns ticks.
    // Never seek an unsupported session, different source, track or changed timeline.
    public static bool TrySeek(TrackSnapshot expected,double seconds){
        if(expected==null||!expected.CanSeek||Double.IsNaN(seconds)||Double.IsInfinity(seconds))return false;
        try{
            var mt=RuntimeType("GlobalSystemMediaTransportControlsSessionManager");
            var st=RuntimeType("GlobalSystemMediaTransportControlsSession");
            if(mt==null||st==null)return false;
            var chosen=SelectTrackSession(mt,st);
            var actual=Snapshot(st,chosen);
            if(actual==null||!actual.CanSeek||!expected.SameTrack(actual))return false;
            seconds=Math.Max(actual.MinSeek.Value.TotalSeconds,Math.Min(actual.MaxSeek.Value.TotalSeconds,seconds));
            long ticks=checked(actual.Start.Value.Ticks+TimeSpan.FromSeconds(seconds).Ticks);
            // Re-clamp after TimeSpan conversion (older .NET rounds to milliseconds).
            ticks=Math.Max(checked(actual.Start.Value.Ticks+actual.MinSeek.Value.Ticks),Math.Min(checked(actual.Start.Value.Ticks+actual.MaxSeek.Value.Ticks),ticks));
            var method=st.GetMethod("TryChangePlaybackPositionAsync",new[]{typeof(long)});
            if(method==null)return false;
            var result=MediaAwait(method.Invoke(chosen,new object[]{ticks}),typeof(bool));
            return result is bool&&(bool)result;
        }catch(Exception e){Debug.WriteLine("Kaplya media seek: "+e.Message);return false;}
    }

    public static int TryAudioPid(){
        try{int pid=KaplyaPlaybackSource.FindPlayingPid();return KaplyaPlaybackSource.OwnProcess(pid)?0:pid;}catch{return 0;}
    }
    static string Norm(string text){
        if(String.IsNullOrEmpty(text))return "";
        if(text.EndsWith(".exe",StringComparison.OrdinalIgnoreCase))text=text.Substring(0,text.Length-4);
        string normalized=new string(text.Where(Char.IsLetterOrDigit).Select(Char.ToLowerInvariant).ToArray());
        // The registered session uses ru.yandex.desktop.music even with a localized process name.
        if(normalized=="ruyandexdesktopmusic"||normalized=="яндексмузыка")return "yandexmusic";
        return normalized;
    }
    public static bool Matches(string id,string key){
        if(String.IsNullOrWhiteSpace(id)||String.IsNullOrWhiteSpace(key))return false;
        if(String.Equals(id,key,StringComparison.OrdinalIgnoreCase))return true;
        string a=Norm(id),b=Norm(key);
        if(a.Length==0||b.Length==0)return false;
        if(a==b)return true;
        // Match known desktop application IDs without guessing arbitrary GUIDs.
        return b.Length>=5&&(a.StartsWith(b,StringComparison.Ordinal)||a.EndsWith(b,StringComparison.Ordinal));
    }
    public static bool KnownPlayer(int pid){
        try{
            using(var p=Process.GetProcessById(pid)){
                string n=Norm(p.ProcessName);if(KaplyaPlaybackSource.OwnProcess(pid))return false;
                return new[]{"yandexmusic","яндексмузыка","spotify","aimp","foobar","vlc","itunes","applemusic","winamp","musicbee","microsoftmedia","musicplayer","tidal","deezer"}.Any(x=>n.Contains(x));
            }
        }catch{return false;}
    }
}
partial class Dock
{
    TaskItem MatchMediaWindow(string id,List<TaskItem> windows)
    {
        if(String.IsNullOrWhiteSpace(id))return null;
        var existing=tasks.FirstOrDefault(t=>Native.IsWindow(t.Handle)&&MediaSessionAssist.Matches(id,t.Key));
        if(existing!=null)return existing;
        foreach(var window in windows){
            try{
                string key=BarShortcuts.ProcessKey(window.Pid);
                if(MediaSessionAssist.Matches(id,key))return window;
                using(var process=Process.GetProcessById(window.Pid)){
                    if(MediaSessionAssist.Matches(id,process.ProcessName))return window;
                }
            }catch{}
        }
        return null;
    }
}


