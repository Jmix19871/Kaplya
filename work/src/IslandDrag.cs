using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

partial class Dock {
    static readonly string[] DefaultIslandIds={"leading","apps","dot","music","hardware","connectivity","right"};
    sealed class IslandGroup {
        public string Id;
        public List<FrameworkElement> Items=new List<FrameworkElement>();
        public double Left,Right;
        public double Width{get{return Right-Left;}}
    }
    sealed class IslandShift {
        public FrameworkElement Element;public Transform Original;public TranslateTransform Shift;public double Opacity,Goal;
    }
    readonly DispatcherTimer islandHold=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(450)};
    List<IslandGroup> currentIslands=new List<IslandGroup>();
    StackPanel islandDragRow;
    int armedIsland=-1,dragIsland=-1,dropIsland=-1;
    Point islandDown;
    bool islandDragActive,islandRebuildPending;
    double islandGrab,islandBodyX,islandBodyY;
    int renderedSlot;
    TranslateTransform ghostMotion;
    Canvas islandOverlay;Border islandGhost,islandSlot;
    Geometry restoreIslandClip;
    readonly Dictionary<System.Windows.Shapes.Path,Visibility> hiddenIslandRims=new Dictionary<System.Windows.Shapes.Path,Visibility>();
    readonly Dictionary<FrameworkElement,IslandShift> islandShift=new Dictionary<FrameworkElement,IslandShift>();
    List<string> EffectiveIslandOrder(){
        return pref.IslandOrder.Where(id=>DefaultIslandIds.Contains(id)).Concat(DefaultIslandIds).Distinct().ToList();
    }
    void SetupIslandDragging(){
        islandHold.Tick+=(s,e)=>{islandHold.Stop();TryStartIslandDrag();};
        PreviewKeyDown+=(s,e)=>{if(e.Key==Key.Escape&&islandDragActive){e.Handled=true;FinishIslandDrag(false);}};
        Closed+=(s,e)=>{closing=true;islandHold.Stop();if(islandDragActive)FinishIslandDrag(false);};
    }
    void ArrangeDockIslands(StackPanel row,HashSet<FrameworkElement> dividers,string[] ids){
        islandHold.Stop();armedIsland=-1;
        var groups=new List<IslandGroup>{new IslandGroup()};
        var separators=new List<FrameworkElement>();
        foreach(FrameworkElement child in row.Children){
            if(dividers.Contains(child)){separators.Add(child);groups.Add(new IslandGroup());}
            else groups[groups.Count-1].Items.Add(child);
        }
        if(groups.Count!=ids.Length||groups.Any(g=>g.Items.Count==0))return;
        for(int i=0;i<groups.Count;i++)groups[i].Id=ids[i];
        var saved=EffectiveIslandOrder();
        currentIslands=groups.OrderBy(g=>saved.IndexOf(g.Id)).ToList();
        row.Children.Clear();
        for(int i=0;i<currentIslands.Count;i++){
            foreach(var child in currentIslands[i].Items)row.Children.Add(child);
            if(i<separators.Count)row.Children.Add(separators[i]);
        }
        islandDragRow=row;
        row.AddHandler(UIElement.PreviewMouseLeftButtonDownEvent,new MouseButtonEventHandler((s,e)=>ArmIsland(row,e)),true);
        row.PreviewMouseMove+=(s,e)=>{
            if(islandDragActive){if(e.LeftButton!=MouseButtonState.Pressed){FinishIslandDrag(false);return;}MoveIsland(e.GetPosition(row));e.Handled=true;return;}
            if(armedIsland>=0){
                if(e.LeftButton!=MouseButtonState.Pressed){islandHold.Stop();armedIsland=-1;}
                else if((e.GetPosition(row)-islandDown).Length>8){
                    islandHold.Stop();
                    // A connectivity button can be dragged immediately beyond the threshold;
                    // a stationary long press still uses the ordinary island hold gesture.
                    if(armedIsland<currentIslands.Count&&currentIslands[armedIsland].Id=="connectivity"){
                        TryStartIslandDrag(true);if(islandDragActive)e.Handled=true;
                    }else armedIsland=-1;
                }
            }
        };
        row.PreviewMouseLeftButtonUp+=(s,e)=>{
            islandHold.Stop();armedIsland=-1;
            if(islandDragActive){e.Handled=true;FinishIslandDrag(true);}
        };
        row.LostMouseCapture+=(s,e)=>{if(islandDragActive&&ReferenceEquals(e.OriginalSource,row)&&!row.IsMouseCaptured)FinishIslandDrag(false);};
        row.Unloaded+=(s,e)=>{if(ReferenceEquals(islandDragRow,row)&&!islandDragActive){islandHold.Stop();armedIsland=-1;}};
    }
    bool MeasureIslandBounds(){
        if(islandDragRow==null||currentIslands.Count<2)return false;
        try{
            foreach(var g in currentIslands){
                var first=g.Items[0];var last=g.Items[g.Items.Count-1];
                g.Left=first.TranslatePoint(new Point(0,0),islandDragRow).X;
                g.Right=last.TranslatePoint(new Point(last.ActualWidth,0),islandDragRow).X;
                if(g.Width<=1)return false;
            }
            return true;
        }catch{return false;}
    }
    void ArmIsland(StackPanel row,MouseButtonEventArgs e){
        if(closing||pinDragActive||pinMenuOpen||islandDragActive||e.ClickCount>1||!MeasureIslandBounds())return;
        var p=e.GetPosition(row);int i=currentIslands.FindIndex(g=>p.X>=g.Left-4&&p.X<=g.Right+4);
        if(i<0)return;
        // Individual app shortcuts retain their short drag gesture. To move the
        // whole apps island, hold its blank margin or the … button instead.
        DependencyObject source=e.OriginalSource as DependencyObject;
        while(source!=null&&source!=row){
            if(source is Button button&&pinTiles.Any(t=>ReferenceEquals(t.Button,button)))return;
            try{source=VisualTreeHelper.GetParent(source);}catch{break;}
        }
        islandDown=p;armedIsland=i;islandHold.Start();
    }
    void TryStartIslandDrag(bool fromMovement=false){
        if(armedIsland<0||closing||pinDragActive||pinMenuOpen||Mouse.LeftButton!=MouseButtonState.Pressed||!MeasureIslandBounds()){armedIsland=-1;return;}
        var row=islandDragRow;var p=Mouse.GetPosition(row);
        if(!fromMovement&&(p-islandDown).Length>10){armedIsland=-1;return;}
        int chosen=armedIsland;armedIsland=-1;
        CancelConnectivityClicks();
        CancelHardwareClick();
        try{
            Dismiss();SizeFor(true,true);
            var g=currentIslands[chosen];
            double h=row.ActualHeight,w=row.ActualWidth;
            if(h<=0||w<=0)return;
            int iw=(int)Math.Ceiling(w),ih=(int)Math.Ceiling(h);
            var image=new RenderTargetBitmap(iw,ih,96,96,PixelFormats.Pbgra32);
            image.Render(row);image.Freeze();
            int left=Math.Max(0,(int)Math.Floor(g.Left)),right=Math.Min(iw,(int)Math.Ceiling(g.Right));
            if(right<=left)return;
            var crop=new CroppedBitmap(image,new Int32Rect(left,0,right-left,ih));crop.Freeze();
            var at=row.TranslatePoint(new Point(0,0),Body);islandBodyX=at.X;islandBodyY=at.Y;
            islandGrab=Math.Max(0,Math.Min(g.Width,islandDown.X-g.Left));
            dragIsland=dropIsland=chosen;islandDragActive=true;pinMenuOpen=true;
            restoreIslandClip=Surface.Clip;
            if(!Mouse.Capture(row,CaptureMode.Element)){FinishIslandDrag(false);return;}
            Surface.Clip=null;
            hiddenIslandRims.Clear();
            foreach(var rim in Surface.Children.OfType<System.Windows.Shapes.Path>()){hiddenIslandRims[rim]=rim.Visibility;rim.Visibility=Visibility.Hidden;}
            foreach(var lens in Body.Children.OfType<LiquidLens>())lens.Fade(pref.Motion);
            islandOverlay=new Canvas{IsHitTestVisible=false,HorizontalAlignment=HorizontalAlignment.Stretch,VerticalAlignment=VerticalAlignment.Stretch};
            islandSlot=new Border{Width=g.Width+5,Height=h-2,CornerRadius=new CornerRadius(h*.5),Background=Art.B("1BACEFFF"),BorderBrush=Art.Grad(45,"9CD9FFFF","438CCFFF","96CCF2FF"),BorderThickness=new Thickness(1.5)};
            islandGhost=new Border{Width=g.Width+8,Height=h+4,CornerRadius=new CornerRadius((h+4)*.5),Background=Art.Grad(70,"BC275988","B030447B","D878A6C8"),BorderBrush=Art.Grad(90,"F0FFFFFF","5FC8E8FF","C7ADE2FF"),BorderThickness=new Thickness(1.5),Effect=new System.Windows.Media.Effects.DropShadowEffect{BlurRadius=9,ShadowDepth=3,Color=Colors.Black,Opacity=.6},Child=new Image{Source=crop,Stretch=Stretch.Fill},Padding=new Thickness(3,1,3,1)};
            renderedSlot=-1;
            islandGhost.RenderTransform=ghostMotion=new TranslateTransform(0,Math.Max(0,islandBodyY-5));
            islandOverlay.Children.Add(islandSlot);islandOverlay.Children.Add(islandGhost);Body.Children.Add(islandOverlay);
            foreach(var group in currentIslands)foreach(var el in group.Items){
                var slide=new TranslateTransform();var original=el.RenderTransform;var tr=new TransformGroup();
                if(original!=null&&!ReferenceEquals(original,Transform.Identity))tr.Children.Add(original);
                tr.Children.Add(slide);el.RenderTransform=tr;
                islandShift[el]=new IslandShift{Element=el,Original=original,Shift=slide,Opacity=el.Opacity};
                if(group==g)el.Opacity=.18;
            }
            MoveIsland(p);
        }catch(Exception err){System.Diagnostics.Debug.WriteLine("Kaplya island drag: "+err.Message);if(islandDragActive)FinishIslandDrag(false);}
    }
    void MoveIsland(Point p){
        if(!islandDragActive||islandGhost==null||dragIsland<0)return;
        var dragged=currentIslands[dragIsland];
        double left=Math.Max(currentIslands[0].Left,Math.Min(currentIslands[currentIslands.Count-1].Right-dragged.Width,p.X-islandGrab));
        double center=left+dragged.Width*.5;
        ghostMotion.X=islandBodyX+left-4;
        int dest=0;
        for(int i=0;i<currentIslands.Count;i++){
            var item=currentIslands[i];
            if(i!=dragIsland&&center>(item.Left+item.Right)*.5)dest++;
        }
        if(renderedSlot==dest)return;
        renderedSlot=dest;
        double step=dragged.Width+13;
        for(int pos=0;pos<currentIslands.Count;pos++){
            double offset=dest>dragIsland&&pos>dragIsland&&pos<=dest?-step:dest<dragIsland&&pos>=dest&&pos<dragIsland?step:0;
            foreach(var el in currentIslands[pos].Items){IslandShift shift;if(islandShift.TryGetValue(el,out shift)&&Math.Abs(shift.Goal-offset)>.1){shift.Goal=offset;Art.Anim(shift.Shift,TranslateTransform.XProperty,offset,170,pref.Motion);}}
        }
        double slot=dest>dragIsland?currentIslands[dest].Right-dragged.Width:currentIslands[dest].Left;
        Canvas.SetLeft(islandSlot,islandBodyX+slot-2);Canvas.SetTop(islandSlot,islandBodyY);

        dropIsland=dest;
    }
    void FinishIslandDrag(bool commit){
        if(!islandDragActive)return;
        islandDragActive=false;islandHold.Stop();armedIsland=-1;
        int from=dragIsland,to=dropIsland;
        dragIsland=dropIsland=-1;
        if(islandDragRow!=null&&islandDragRow.IsMouseCaptured)islandDragRow.ReleaseMouseCapture();
        if(islandOverlay!=null){Body.Children.Remove(islandOverlay);islandOverlay=null;}
        islandGhost=islandSlot=null;
        foreach(var state in islandShift.Values){state.Shift.BeginAnimation(TranslateTransform.XProperty,null);state.Element.RenderTransform=state.Original??Transform.Identity;state.Element.Opacity=state.Opacity;}islandShift.Clear();
        foreach(var rim in hiddenIslandRims)rim.Key.Visibility=rim.Value;hiddenIslandRims.Clear();
        Surface.Clip=restoreIslandClip;restoreIslandClip=null;pinMenuOpen=false;
        bool changed=commit&&from>=0&&to>=0&&from!=to&&from<currentIslands.Count&&to<currentIslands.Count;
        if(changed){
            var visible=currentIslands.Select(g=>g.Id).ToList();var order=new List<string>(visible);
            var id=order[from];order.RemoveAt(from);order.Insert(to,id);
            var all=EffectiveIslandOrder();int j=0;
            for(int i=0;i<all.Count;i++)if(visible.Contains(all[i]))all[i]=order[j++];
            pref.IslandOrder.Clear();pref.IslandOrder.AddRange(all);pref.Save();
        }
        bool rebuild=changed||islandRebuildPending;islandRebuildPending=false;
        if(!closing){if(rebuild)Build();Later();}
    }
}

