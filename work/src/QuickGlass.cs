using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;

// Three real settings levels, presented as a moving liquid-glass droplet.
// Preview updates immediately. The setting is committed only on release.
internal sealed class GlassStepSlider:FrameworkElement
{
    static readonly DependencyProperty PositionProperty=DependencyProperty.Register(
        "Position",typeof(double),typeof(GlassStepSlider),new FrameworkPropertyMetadata(0d,FrameworkPropertyMetadataOptions.AffectsRender));
    static readonly DependencyProperty GripProperty=DependencyProperty.Register(
        "Grip",typeof(double),typeof(GlassStepSlider),new FrameworkPropertyMetadata(1d,FrameworkPropertyMetadataOptions.AffectsRender));
    readonly bool motion;
    int value;
    bool dragging,dirty;
    public event Action<int> PreviewValue;
    public event Action CommitValue;
    readonly Brush rail=Art.Grad(90,"594E7195","2884A4C0","458BC6E1");
    readonly Brush active=Art.Grad(0,"67E6FFFF","A882E2FF","C6B9B9FF");
    readonly Pen railRim=new Pen(Art.B("6CD5F6FF"),1);
    readonly Brush drop=Art.Grad(70,"F1FFFF","74F4FF","4597FF","8B74ED");
    readonly Pen dropRim=new Pen(Art.B("C8FFFFFF"),1);
    static readonly Geometry droplet=Geometry.Parse("M12,1 C10,6 2,13 2,20 A10,10 0 1 0 22,20 C22,13 14,6 12,1 Z");
    static readonly Geometry shine=Geometry.Parse("M5,18 C5,13 10,8 12,4 C11,10 8,15 5,18 Z");
    public GlassStepSlider(int current,bool animate){
        Width=350;Height=40;Focusable=true;Cursor=Cursors.Hand;
        value=Math.Max(0,Math.Min(2,current));motion=animate&&SystemParameters.ClientAreaAnimation;
        SetValue(PositionProperty,(double)value);
    }
    void Animate(DependencyProperty property,double target,int ms){
        double from=(double)GetValue(property);
        BeginAnimation(property,null);SetValue(property,target);
        if(motion&&Math.Abs(from-target)>.001){
            BeginAnimation(property,new DoubleAnimation(from,target,TimeSpan.FromMilliseconds(ms)){
                EasingFunction=new CubicEase{EasingMode=EasingMode.EaseOut},FillBehavior=FillBehavior.Stop
            });
        }
    }
    void Level(int next){
        next=Math.Max(0,Math.Min(2,next));if(next==value)return;
        value=next;dirty=true;Animate(PositionProperty,next,200);
        var handler=PreviewValue;if(handler!=null)handler(next);
    }
    void SetPoint(Point p){
        double x=Math.Max(0,Math.Min(1,(p.X-17)/Math.Max(1,ActualWidth-34)));
        Level((int)Math.Round(x*2,MidpointRounding.AwayFromZero));
    }
    void Commit(){
        if(!dirty)return;dirty=false;
        var handler=CommitValue;if(handler!=null)handler();
    }
    protected override void OnMouseEnter(MouseEventArgs e){base.OnMouseEnter(e);if(!dragging)Animate(GripProperty,1.09,130);}
    protected override void OnMouseLeave(MouseEventArgs e){base.OnMouseLeave(e);if(!dragging)Animate(GripProperty,1,150);}
    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e){
        Focus();dragging=true;CaptureMouse();Animate(GripProperty,.94,100);
        SetPoint(e.GetPosition(this));e.Handled=true;
    }
    protected override void OnMouseMove(MouseEventArgs e){
        if(dragging&&IsMouseCaptured&&e.LeftButton==MouseButtonState.Pressed){SetPoint(e.GetPosition(this));e.Handled=true;}
    }
    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e){
        if(dragging){SetPoint(e.GetPosition(this));dragging=false;ReleaseMouseCapture();Animate(GripProperty,IsMouseOver?1.09:1,140);Commit();}
        e.Handled=true;
    }
    protected override void OnLostMouseCapture(MouseEventArgs e){
        base.OnLostMouseCapture(e);
        if(dragging){dragging=false;Animate(GripProperty,1,140);Commit();}
    }
    protected override void OnKeyDown(KeyEventArgs e){
        if(e.Key==Key.Left||e.Key==Key.Down){Level(value-1);Commit();e.Handled=true;}
        else if(e.Key==Key.Right||e.Key==Key.Up){Level(value+1);Commit();e.Handled=true;}
        else base.OnKeyDown(e);
    }
    protected override void OnRender(DrawingContext dc){
        base.OnRender(dc);
        if(ActualWidth<40||ActualHeight<20)return;
        double left=17,w=ActualWidth-34,y=ActualHeight*.56;
        double fraction=Math.Max(0,Math.Min(1,(double)GetValue(PositionProperty)/2));
        double x=left+w*fraction,scale=(double)GetValue(GripProperty);
        dc.DrawRectangle(Brushes.Transparent,null,new Rect(0,0,ActualWidth,ActualHeight));
        dc.DrawRoundedRectangle(rail,railRim,new Rect(left,y-5,w,10),5,5);
        if(fraction>0)dc.DrawRoundedRectangle(active,null,new Rect(left,y-4,w*fraction,8),4,4);
        for(int i=0;i<3;i++){
            double tick=left+w*i/2;
            dc.DrawEllipse(Art.B(i<=value?"C9E9FFFF":"609FB9D0"),null,new Point(tick,y),2.2,2.2);
        }
        dc.DrawEllipse(Art.Glow("6195EDFF",.5,.5,.5,.5),null,new Point(x,y),22,18);
        dc.PushTransform(new TranslateTransform(x-12,y-18));
        dc.PushTransform(new ScaleTransform(scale,scale,12,18));
        dc.DrawGeometry(drop,dropRim,droplet);
        dc.DrawGeometry(Art.B("B9FFFFFF"),null,shine);
        dc.Pop();dc.Pop();
    }
}

partial class Dock
{
    void MenuSectionHeader(StackPanel parent,string title,string glyph)
    {
        var header=new Border{
            Height=28,CornerRadius=new CornerRadius(14),Margin=new Thickness(0,6,0,5),
            BorderThickness=new Thickness(1),BorderBrush=Art.Grad(75,"B5E0F8FF","4E8AC0EA","9BA4C6FF"),
            Background=Art.Grad(90,"3BADD9FF","1A6F9BE0","263D4B9E")
        };
        var row=Art.Row();row.Margin=new Thickness(10,0,8,0);
        var icon=Art.Glyph(glyph,14,"B5F5FF");icon.Margin=new Thickness(0,0,8,0);row.Children.Add(icon);
        row.Children.Add(Art.Txt(title,13,"F1FAFF",true));header.Child=row;parent.Children.Add(header);
    }

    void PreviewQuickDensity(int level)
    {
        pref.GlassLevel=level;
        // Use the same three opacity presets for the dock and the quick panel,
        // so this quick control is actually visible while it is being moved.
        pref.Shade=level;
        SetGlassTone(level);
        if(panel!=null)panel.SetGlassTone(level);
    }
    void PreviewQuickBrightness(int level)
    {
        pref.Brilliance=level;
        water.Brilliance=level;
        if(panel!=null){
            panel.water.Brilliance=level;
            if(panel.water.IsEnabled)
                panel.water.Splash(new Point(panel.Width*.5,panel.Height*.58));
        }
    }
    void QuickGlassControls()
    {
        void Level(string name,string[] labels,int initial,Action<int> preview){
            var group=new StackPanel{Margin=new Thickness(8,5,8,4)};
            var line=new DockPanel{Margin=new Thickness(2,0,2,0)};
            var state=Art.Txt(labels[Math.Max(0,Math.Min(2,initial))],12,"AAF4FF",true);
            DockPanel.SetDock(state,System.Windows.Controls.Dock.Right);line.Children.Add(state);
            line.Children.Add(Art.Txt(name,13,"E1F4FF",true));
            group.Children.Add(line);
            var slider=new GlassStepSlider(initial,pref.Motion);
            System.Windows.Automation.AutomationProperties.SetName(slider,name);
            slider.PreviewValue+=v=>{state.Text=labels[v];preview(v);};
            slider.CommitValue+=()=>{pref.Save();SetGlass();};
            group.Children.Add(slider);content.Children.Add(group);
        }
        Level(Art.L("Плотность стекла"),new[]{Art.L("Прозрачное"),Art.L("Среднее"),Art.L("Плотное")},pref.GlassLevel,PreviewQuickDensity);
        Level(Art.L("Яркость капли"),new[]{Art.L("Мягкая"),Art.L("Заметная"),Art.L("Яркая")},pref.Brilliance,PreviewQuickBrightness);
    }
}

