using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

// Visual feedback is local to the existing dock, with no extra windows or
// mouse hooks. Real shortcut order is saved only when a valid drop completes.
internal sealed class PinDragGhost:FrameworkElement
{
    readonly ImageSource image;
    readonly Brush glass=Art.Grad(70,"C441526D","8341ADDA","BE6C62B9");
    readonly Brush shimmer=Art.Grad(90,"6DFFFFFF","16C9F7FF","448CF2FF");
    readonly Pen rim=new Pen(Art.Grad(75,"F4FFFFFF","609FF8FF","B8DBEAFF"),1.1);
    readonly Pen slotRim=new Pen(Art.B("9FC0F5FF"),1.2);
    readonly Brush slotFill=Art.B("30C0EFFF");
    Point cursor;
    Rect slot;
    double ghostWidth,ghostHeight;
    bool visible;
    public PinDragGhost(ImageSource icon,double w,double h){
        image=icon;ghostWidth=Math.Max(28,w-5);ghostHeight=Math.Max(28,h-5);
        IsHitTestVisible=false;Focusable=false;Panel.SetZIndex(this,400);
    }
    public void Update(Point p,Rect target,bool show){cursor=p;slot=target;visible=show;InvalidateVisual();}
    protected override void OnRender(DrawingContext dc){
        base.OnRender(dc);
        if(!visible||ActualWidth<=0||ActualHeight<=0)return;
        if(slot.Width>5&&slot.Height>5){
            var glow=new Rect(slot.X+3,slot.Y+3,slot.Width-6,slot.Height-6);
            dc.DrawRoundedRectangle(slotFill,slotRim,glow,glow.Height/2,glow.Height/2);
        }
        double w=Math.Min(ghostWidth,ActualWidth),h=Math.Min(ghostHeight,ActualHeight);
        double x=Math.Max(0,Math.Min(ActualWidth-w,cursor.X-w/2));
        double y=Math.Max(0,Math.Min(ActualHeight-h,cursor.Y-h/2-5));
        var body=new Rect(x,y,w,h);
        dc.DrawRoundedRectangle(Art.B("4080C8FF"),null,new Rect(x-2,y-1,w+4,h+3),h/2+2,h/2+2);
        dc.DrawRoundedRectangle(glass,rim,body,h/2,h/2);
        dc.DrawRoundedRectangle(shimmer,null,new Rect(x+2,y+2,w-4,h*.43),h*.2,h*.2);
        if(image!=null){
            double max=Math.Min(w,h)*.84;
            double aspect=image.Height>0?image.Width/image.Height:1;
            double iw=aspect>=1?max:max*aspect,ih=aspect>=1?max/aspect:max;
            dc.DrawImage(image,new Rect(x+(w-iw)/2,y+(h-ih)/2,iw,ih));
        }
    }
}

partial class Dock
{
    const string PinDragFormat="Kaplya.Pin.Reorder.4.4";
    bool pinDragActive,pinRebuildPending,pinOrderChanged,pinDragHandlersReady;
    string pinDraggingPath;
    List<string> shownPinOrder=new List<string>();

    sealed class DragTile
    {
        public Entry Pin;
        public Button Button;
        public Rect Base;
        public Transform Original;
        public TranslateTransform Slide;
        public double Shift;
    }
    readonly List<DragTile> pinTiles=new List<DragTile>();
    PinDragGhost pinGhost;
    int dragFrom=-1,dragDestination=-1;

    List<Entry> SortDockPins(List<Entry> entries)
    {
        pinTiles.Clear();
        var ranks=new Dictionary<string,int>(StringComparer.OrdinalIgnoreCase);
        for(int i=0;i<pref.PinOrder.Count;i++){
            string path=pref.PinOrder[i];
            if(!String.IsNullOrEmpty(path)&&!ranks.ContainsKey(path))ranks.Add(path,i);
        }
        var ordered=entries.OrderBy(e=>ranks.ContainsKey(e.Path)?ranks[e.Path]:Int32.MaxValue).ToList();
        shownPinOrder=ordered.Select(e=>e.Path).ToList();
        return ordered;
    }
    bool PinDragMatches(IDataObject data)
    {
        return pinDragActive&&!String.IsNullOrEmpty(pinDraggingPath)&&data.GetDataPresent(PinDragFormat,false)
            &&String.Equals(data.GetData(PinDragFormat,false) as string,pinDraggingPath,StringComparison.OrdinalIgnoreCase);
    }
    ImageSource CapturePin(Button button,Entry pin){
        try{
            double w=button.ActualWidth,h=button.ActualHeight;
            if(w>1&&h>1){
                var image=new RenderTargetBitmap((int)Math.Ceiling(w*1.5),(int)Math.Ceiling(h*1.5),144,144,PixelFormats.Pbgra32);
                image.Render(button);image.Freeze();return image;
            }
        }catch{}
        return pin.Icon;
    }
    void BeginPinVisual(Button button,Entry pin){
        dragFrom=pinTiles.FindIndex(t=>t.Button==button);dragDestination=-1;
        if(dragFrom<0||pinTiles.Count>shownPinOrder.Count)return;
        var snapshot=CapturePin(button,pin);
        foreach(var t in pinTiles){
            Point p=t.Button.TranslatePoint(new Point(0,0),Body);
            t.Base=new Rect(p.X,p.Y,t.Button.ActualWidth,t.Button.ActualHeight);
            t.Original=t.Button.RenderTransform;
            t.Slide=new TranslateTransform();
            var group=new TransformGroup();
            if(t.Original!=null)group.Children.Add(t.Original);
            group.Children.Add(t.Slide);
            t.Button.RenderTransform=group;t.Shift=0;
        }
        pinGhost=new PinDragGhost(snapshot,button.ActualWidth,button.ActualHeight);
        Body.Children.Add(pinGhost);
        button.Opacity=.15;
    }
    void ShiftTile(DragTile t,double x){
        if(t.Slide==null||Math.Abs(t.Shift-x)<.01)return;
        t.Shift=x;
        Art.Anim(t.Slide,TranslateTransform.XProperty,x,155,pref.Motion);
    }
    int PreviewPinPosition(Point p){
        if(dragFrom<0||pinGhost==null||pinTiles.Count==0)return -1;
        // The slot positions are frozen at drag start, so the hit target
        // does not oscillate when the other buttons animate.
        var first=pinTiles[0].Base;var last=pinTiles[pinTiles.Count-1].Base;
        bool inside=p.X>=first.Left-9&&p.X<=last.Right+9&&p.Y>=-3&&p.Y<=Body.ActualHeight+3;
        int dest=-1;
        if(inside){
            int raw=0;
            while(raw<pinTiles.Count&&p.X>=pinTiles[raw].Base.Left+pinTiles[raw].Base.Width/2)raw++;
            dest=Math.Max(0,Math.Min(pinTiles.Count-1,raw>dragFrom?raw-1:raw));
        }
        if(dest!=dragDestination){
            dragDestination=dest;
            double w=pinTiles[dragFrom].Base.Width;
            for(int i=0;i<pinTiles.Count;i++){
                double offset=0;
                if(dest>=0&&dest>dragFrom&&i>dragFrom&&i<=dest)offset=-w;
                else if(dest>=0&&dest<dragFrom&&i>=dest&&i<dragFrom)offset=w;
                ShiftTile(pinTiles[i],offset);
            }
        }
        pinGhost.Update(p,dest>=0?pinTiles[dest].Base:Rect.Empty,inside);
        return dest;
    }
    void CommitPinOrder(int destination){
        if(destination<0||dragFrom<0||destination==dragFrom)return;
        var order=new List<string>(shownPinOrder);
        if(dragFrom>=order.Count||destination>=order.Count)return;
        string moved=order[dragFrom];order.RemoveAt(dragFrom);order.Insert(destination,moved);
        if(order.SequenceEqual(shownPinOrder,StringComparer.OrdinalIgnoreCase))return;
        pref.PinOrder.Clear();pref.PinOrder.AddRange(order);pref.Save();pinOrderChanged=true;
    }
    void EndPinVisual(){
        if(pinGhost!=null){Body.Children.Remove(pinGhost);pinGhost=null;}
        foreach(var t in pinTiles){
            if(t.Slide!=null){t.Slide.BeginAnimation(TranslateTransform.XProperty,null);t.Button.RenderTransform=t.Original??Transform.Identity;t.Slide=null;}
            t.Button.Opacity=1;t.Shift=0;
        }
        dragFrom=dragDestination=-1;
    }
    void EnsurePinDragHandlers(){
        if(pinDragHandlersReady)return;
        pinDragHandlersReady=true;Body.AllowDrop=true;
        Body.PreviewDragOver+=(s,e)=>{
            if(!PinDragMatches(e.Data))return;
            int dest=PreviewPinPosition(e.GetPosition(Body));
            e.Effects=dest>=0?DragDropEffects.Move:DragDropEffects.None;e.Handled=true;
        };
        Body.PreviewDrop+=(s,e)=>{
            if(!PinDragMatches(e.Data))return;
            int dest=PreviewPinPosition(e.GetPosition(Body));
            e.Handled=true;e.Effects=dest>=0?DragDropEffects.Move:DragDropEffects.None;
            CommitPinOrder(dest);
        };
    }
    void EnablePinDrag(Button button,Entry pin){
        EnsurePinDragHandlers();pinTiles.Add(new DragTile{Button=button,Pin=pin});
        bool armed=false;Point origin=new Point();var hold=new Stopwatch();
        button.AllowDrop=true;
        button.PreviewMouseLeftButtonDown+=(s,e)=>{armed=true;origin=e.GetPosition(button);hold.Restart();};
        button.PreviewMouseLeftButtonUp+=(s,e)=>{armed=false;hold.Stop();};
        button.GiveFeedback+=(s,e)=>{
            if(!pinDragActive||pinGhost==null)return;
            try{
                var p=System.Windows.Forms.Cursor.Position;
                PreviewPinPosition(Body.PointFromScreen(new Point(p.X,p.Y)));
            }catch{}
        };
        button.PreviewMouseMove+=(s,e)=>{
            if(!armed||pinDragActive)return;
            if(e.LeftButton!=MouseButtonState.Pressed){armed=false;return;}
            Point now=e.GetPosition(button);
            if(hold.ElapsedMilliseconds<90||
                (Math.Abs(now.X-origin.X)<SystemParameters.MinimumHorizontalDragDistance+2&&
                 Math.Abs(now.Y-origin.Y)<SystemParameters.MinimumVerticalDragDistance+2))return;
            armed=false;hold.Stop();e.Handled=true;
            pinDragActive=true;pinOrderChanged=false;pinDraggingPath=pin.Path;
            try{
                BeginPinVisual(button,pin);
                if(button.IsMouseCaptured)button.ReleaseMouseCapture();
                DragDrop.DoDragDrop(button,new DataObject(PinDragFormat,pin.Path),DragDropEffects.Move);
            }catch(Exception err){Debug.WriteLine("Kaplya drag: "+err.Message);}
            finally{
                EndPinVisual();pinDragActive=false;pinDraggingPath=null;
                bool rebuild=pinOrderChanged||pinRebuildPending;
                pinOrderChanged=pinRebuildPending=false;
                if(rebuild&&!closing)Build();
                Later();
            }
        };
    }
}

