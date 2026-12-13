using System;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Sideband {
internal sealed partial class App {
    // All coordinates are local to the saved panel. The effect has no desktop window of its own.
    sealed class LightLayer : FrameworkElement {
        public readonly DrawingGroup Drawing=new DrawingGroup();
        protected override void OnRender(DrawingContext dc){dc.DrawDrawing(Drawing);}
    }
    readonly Stopwatch motionWatch=new Stopwatch();
    readonly LightLayer lights=new LightLayer{IsHitTestVisible=false,ClipToBounds=true};
    Grid surface,header,identity,composer,footer;
    StackPanel feed;
    bool openingMotion;
    const double OpenDuration=1190, FollowDuration=480;
    static readonly Brush Ice=Color("#E5FFFF"), Aqua=Color("#55F8FF"), Accent=Color("#FF6173");
    static double Step(double t,double from,double to) => Math.Max(0,Math.Min(1,(t-from)/(to-from)));
    static double Ease(double f) => f*f*(3-2*f);

    void InitMotion() {
        surface=Get<Grid>("Surface");
        header=Get<Grid>("Header");identity=Get<Grid>("Identity");
        composer=Get<Grid>("Composer");footer=Get<Grid>("Footer");
        feed=Get<StackPanel>("Feed");
        Get<Grid>("Root").Children.Add(lights);
        window.PreviewMouseDown+=(s,e)=>StopMotion();
        window.PreviewKeyDown+=(s,e)=>StopMotion();
        InitSignals();
        window.IsVisibleChanged+=(s,e)=>{
            if(!window.IsVisible)StopMotion();
            UpdateSignals();
        };
    }
    void StartMotion(bool opening) {
        StopMotion();
        openingMotion=opening;
        MotionFrame(0);
        motionWatch.Restart();
        CompositionTarget.Rendering+=RenderMotion;
    }
    void RenderMotion(object sender,EventArgs args) {
        double t=motionWatch.Elapsed.TotalMilliseconds;
        if(closingMotion) {
            if(!window.IsVisible||t>=CloseDuration)StopMotion();
            else CloseFrame(t);
            return;
        }
        if(!window.IsVisible||t>=(openingMotion?OpenDuration:FollowDuration))StopMotion();
        else MotionFrame(t);
    }
    void StopMotion() {
        if(!motionWatch.IsRunning && !openingMotion && !closingMotion)return;
        CompositionTarget.Rendering-=RenderMotion;
        motionWatch.Reset();
        openingMotion=false;
        surface.Clip=null;
        surface.Opacity=header.Opacity=identity.Opacity=composer.Opacity=footer.Opacity=1;
        BlendBackdrop();
        foreach(FloatingRow row in feed.Children) {
            var label=row.Body;
            label.OpacityMask=null;
            label.RenderTransform=Transform.Identity;
        }
        lights.Drawing.Children.Clear();
        if(closingMotion) {
            closingMotion=false;
            surface.RenderTransform=Transform.Identity;
            surface.IsHitTestVisible=true;
            Text("Notice").Opacity=1;
            input.IsReadOnly=false;
            fragments.Clear();
            exitLabels.Clear();
            if(window.IsVisible)window.Hide();
            ResetPanel();
        }
    }

    void MotionFrame(double t) {
        if(openingMotion) {
            double w=surface.ActualWidth,h=surface.ActualHeight;
            if(w<=0||h<=0)return;
            double open=Step(t,180,600);
            surface.Opacity=Ease(Step(t,178,320));
            header.Opacity=Ease(Step(t,465,645));
            identity.Opacity=Ease(Step(t,510,705));
            composer.Opacity=Ease(Step(t,735,935));
            footer.Opacity=Ease(Step(t,800,1000));
            BlendBackdrop();
            using(var dc=lights.Drawing.Open()){
                if(t<180) {
                    surface.Clip=Geometry.Empty;
                    LockLine(dc,w,h,t);
                } else {
                    double extent=(h/2+2)*(1-Math.Pow(1-open,2.35));
                    var aperture=Edges(w,h,extent,open);
                    surface.Clip=open<1?aperture:null;
                    if(open<1) {
                        dc.PushOpacity(1-Step(open,0.65,1));
                        dc.DrawGeometry(null,new Pen(Color("#2742FAFF"),9),aperture);
                        dc.DrawGeometry(null,new Pen(Aqua,1.8),aperture);
                        dc.DrawGeometry(null,new Pen(Ice,0.7),aperture);
                        foreach(int sign in new[]{-1,1}){
                            double y=h/2+sign*extent;
                            dc.DrawRectangle(Accent,null,new Rect(4,y-2,17,4));
                            dc.DrawRectangle(Accent,null,new Rect(w-21,y-2,17,4));
                        }
                        dc.Pop();
                    }
                    dc.PushClip(aperture);
                    dc.PushOpacity(1-Step(t,775,1135));
                    var stripes=new Pen(Color("#223DEEFF"),0.8);
                    for(double y=t/30%4;y<h;y+=4)
                        dc.DrawLine(stripes,new Point(0,y),new Point(w,y));
                    if(t>480)ScanLine(dc,w,h,Step(t,480,1020));
                    dc.Pop();dc.Pop();
                }
            }
        }
        if(feed.Children.Count==0)return;
        var text=MessageAt(feed.Children.Count-1).Body;
        Reveal(text,openingMotion?t-600:t,openingMotion?470:425);
    }

    // Opposing toothed edges advance from the middle, then flatten as they meet the frame.
    static StreamGeometry Edges(double width,double height,double extent,double progress) {
        var shape=new StreamGeometry();
        double tooth=Math.Min(3.5,extent*0.45)*(1-Ease(Step(progress,0.42,0.92)));
        int teeth=Math.Max(1,(int)(width/12));
        double pitch=width/teeth;
        using(var path=shape.Open()){
            path.BeginFigure(new Point(0,height/2-extent),true,true);
            foreach(int direction in new[]{1,-1}){
                double y=height/2-direction*extent;
                if(direction<0)path.LineTo(new Point(width,y),true,false);
                for(int i=0;i<teeth;i++){
                    double x=direction>0?pitch*i:width-pitch*i;
                    double z=y+direction*tooth;
                    path.LineTo(new Point(x+direction*pitch*0.26,y),true,false);
                    path.LineTo(new Point(x+direction*pitch*0.41,z),true,false);
                    path.LineTo(new Point(x+direction*pitch*0.66,z),true,false);
                    path.LineTo(new Point(x+direction*pitch*0.81,y),true,false);
                    path.LineTo(new Point(x+direction*pitch,y),true,false);
                }
            }
        }
        shape.Freeze();
        return shape;
    }
    static void LockLine(DrawingContext dc,double w,double h,double t) {
        double phase=Step(t,0,175);
        double half=(w/2-6)*(0.20+0.80*(1-Math.Pow(1-phase,3)));
        double x=w/2-half,y=Math.Round(h/2);
        // Keep the brief signal pulses on the narrow filament.
        double pulse=0.45+0.55*Math.Pow(Math.Cos(t*Math.PI/58),2);
        dc.PushOpacity(pulse);
        dc.DrawRectangle(Color("#164DF9FF"),null,new Rect(x,y-6,2*half,12));
        dc.DrawRectangle(Color("#5550F9FF"),null,new Rect(x,y-2,2*half,4));
        dc.DrawRectangle(Ice,null,new Rect(x,y-0.8,2*half,1.6));
        dc.DrawRectangle(Aqua,null,new Rect(w/2-12,y-1.5,24,3));
        foreach(int side in new[]{-1,1}){
            double edge=w/2+side*half;
            dc.DrawRectangle(Accent,null,new Rect(edge-1,y-7,2,14));
            for(int i=0;i<3;i++)
                dc.DrawRectangle(Aqua,null,new Rect(edge-side*(9+i*6)-1,y-3,1,6));
        }
        dc.Pop();
    }
    static void ScanLine(DrawingContext dc,double width,double height,double phase) {
        double y=(height+58)*phase;
        var tail=new LinearGradientBrush(System.Windows.Media.Color.FromArgb(0,22,231,255),
            System.Windows.Media.Color.FromArgb(72,62,251,255),90);
        dc.DrawRectangle(tail,null,new Rect(0,y-52,width,52));
        dc.DrawRectangle(Color("#9953F5FF"),null,new Rect(0,y-1.5,width,3));
        dc.DrawRectangle(Ice,null,new Rect(0,y-0.5,width,1));
        dc.DrawRectangle(Aqua,null,new Rect(0,y-3,9,6));
        dc.DrawRectangle(Aqua,null,new Rect(width-9,y-3,9,6));
    }

    static void Reveal(TextBlock text,double time,double duration) {
        if(time>=duration){
            text.OpacityMask=null;text.RenderTransform=Transform.Identity;
            return;
        }
        // Fade each laid-out line separately. A single message can wrap without explicit newlines.
        int lines=Math.Max(1,(int)Math.Round(text.ActualHeight/text.LineHeight));
        double gap=Math.Min(96,(duration-180)/Math.Max(1,Math.Min(8,lines)-1));
        var mask=new LinearGradientBrush{StartPoint=new Point(0,0),EndPoint=new Point(0,1)};
        int first=Math.Max(0,lines-8);
        for(int i=first;i<lines;i++){
            double alpha=Ease(Step(time-(i-first)*gap,0,180));
            var shade=System.Windows.Media.Color.FromArgb((byte)(255*alpha),255,255,255);
            mask.GradientStops.Add(new GradientStop(shade,(double)i/lines));
            mask.GradientStops.Add(new GradientStop(shade,(double)(i+1)/lines));
        }
        mask.Freeze();
        text.OpacityMask=mask;
        text.RenderTransform=new TranslateTransform(0,6*(1-Ease(Step(time,0,230))));
    }
}
}
