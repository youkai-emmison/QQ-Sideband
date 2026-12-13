using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Sideband {
internal sealed partial class App {
    const double CloseDuration=910;
    bool closingMotion;
    readonly List<Point> fragments=new List<Point>();
    readonly List<Tuple<TextBlock,int,int,int>> exitLabels=new List<Tuple<TextBlock,int,int,int>>();
    int exitLines;

    void StartClose() {
        StopMotion();
        closingMotion=true;
        UpdateSignals();
        window.UpdateLayout();
        surface.IsHitTestVisible=false;
        input.IsReadOnly=true;
        var scroll=Get<ScrollViewer>("Scroll");
        exitLines=0;
        // Count only the visible lines, including wrapped lines in partially scrolled bubbles.
        for(int i=feed.Children.Count-1;i>=0;i--) {
            var label=MessageAt(i).Body;
            double top=label.TranslatePoint(new Point(),scroll).Y, lh=label.LineHeight;
            int first=Math.Max(0,(int)Math.Floor(-top/lh));
            int end=Math.Min((int)Math.Round(label.ActualHeight/lh),(int)Math.Ceiling((scroll.ActualHeight-top)/lh));
            if(end<=first)continue;
            exitLabels.Add(Tuple.Create(label,first,end,exitLines));
            exitLines+=end-first;
        }
        SampleLights();
        CloseFrame(0);
        motionWatch.Restart();
        CompositionTarget.Rendering+=RenderMotion;
    }

    // Only bright point locations survive this frame. No image is written to disk.
    void SampleLights() {
        int w=(int)surface.ActualWidth,h=(int)surface.ActualHeight;
        if(w<=0||h<=0)return;
        var image=new RenderTargetBitmap(w,h,96,96,PixelFormats.Pbgra32);
        image.Render(surface);
        // Sample in short strips so a dismissal never creates a second panel-sized bitmap.
        const int strip=16;
        var pixels=new byte[4*w*strip];
        var random=new Random(71);
        for(int top=0;top<h;top+=strip) {
            int height=Math.Min(strip,h-top);
            image.CopyPixels(new Int32Rect(0,top,w,height),pixels,4*w,0);
            for(int y=1;y<height;y+=4)for(int x=1;x<w;x+=4){
                int k=(y*w+x)*4;
                if(Math.Max(pixels[k],pixels[k+2])>105 && random.Next(3)==0)
                    fragments.Add(new Point(x,top+y));
            }
        }
    }

    void FadeLines(double t) {
        double gap=Math.Min(85,195.0/Math.Max(1,exitLines-1));
        foreach(var entry in exitLabels) {
            var label=entry.Item1;
            var mask=new LinearGradientBrush{StartPoint=new Point(),EndPoint=new Point(0,1)};
            for(int i=entry.Item2;i<entry.Item3;i++) {
                int line=entry.Item4+entry.Item3-1-i;
                double fade=Ease(Step(t-line*gap,55,180));
                var shade=System.Windows.Media.Color.FromArgb((byte)(255*(1-fade)),255,255,255);
                double fraction=label.LineHeight/label.ActualHeight;
                mask.GradientStops.Add(new GradientStop(shade,i*fraction));
                mask.GradientStops.Add(new GradientStop(shade,(i+1)*fraction));
            }
            mask.Freeze();
            label.OpacityMask=mask;
        }
    }
    void CloseFrame(double t) {
        double w=surface.ActualWidth,h=surface.ActualHeight,mid=h/2;
        if(w<=0||h<=0)return;
        double fold=Ease(Step(t,385,675)),extent=mid*(1-fold);
        if(t<=410)FadeLines(t);
        footer.Opacity=composer.Opacity=Text("Notice").Opacity=1-Ease(Step(t,65,200));
        identity.Opacity=1-Ease(Step(t,230,385));
        BlendBackdrop();
        header.Opacity=1-Ease(Step(t,285,415));
        surface.Opacity=1-Ease(Step(t,420,662));
        using(var dc=lights.Drawing.Open()){
            if(t<125) {
                var frame=Get<System.Windows.Shapes.Path>("Backdrop").RenderedGeometry;
                dc.PushOpacity(1-Ease(Step(t,30,125)));
                dc.DrawGeometry(null,new Pen(Color("#5944EEFF"),9),frame);
                dc.DrawGeometry(null,new Pen(Ice,3),frame);
                dc.Pop();
            }
            if(t>=82 && t<411) {
                dc.PushTransform(new ScaleTransform(1,-1,0,mid));
                ScanLine(dc,w,h,Step(t,82,411));
                dc.Pop();
            }
            if(t>=385 && t<675) {
                surface.RenderTransform=new ScaleTransform(1,1-fold,0,mid);
                double jitter=Math.Sin(Math.Floor(t/19)*4.7)*2.3*Math.Sin(Math.PI*fold);
                dc.PushOpacity(Step(t,385,423));
                foreach(int sign in new[]{-1,1}) {
                    double y=mid+sign*(extent+jitter);
                    for(int j=3;j>0;j--) {
                        double trail=mid+sign*mid*(1-Ease(Step(t-12*j,385,675)));
                        dc.DrawRectangle(Color("#2141EEFF"),null,new Rect(3,trail-2,w-6,4));
                    }
                    dc.DrawRectangle(Color("#4540EBFF"),null,new Rect(1,y-4,w-2,8));
                    dc.DrawRectangle(Aqua,null,new Rect(2,y-1.3,w-4,2.6));
                    dc.DrawRectangle(Ice,null,new Rect(3,y-0.6,w-6,1.2));
                    for(int i=0;i<6;i++) {
                        double x=(i*73+Math.Floor(t/32)*31)%(w-30);
                        dc.DrawRectangle(i==0?Accent:Ice,null,new Rect(x,y+jitter*(i%3-1)*2,16+i*2,1.5));
                    }
                }
                for(int i=0;i<fragments.Count;i++){
                    var p=fragments[i];
                    double f=Ease(Step(t,390+i%9*7,665));
                    double y=mid+(p.Y-mid)*(1-f);
                    double x=p.X+Math.Sin(i*13+f*5)*8*(1-f);
                    dc.DrawRectangle(i%9==0?Accent:i%3==0?Ice:Aqua,null,
                        new Rect(Math.Round(x),Math.Round(y),1+i%4,1+i%2));
                }
                dc.Pop();
            }
            if(t>=675) {
                double decay=1-Ease(Step(t,772,CloseDuration));
                double flash=t<775?Math.Pow(Math.Sin((t-675)*Math.PI/50),2):0;
                dc.PushOpacity(decay*(0.18+0.82*flash));
                dc.DrawRectangle(Color("#253DF4FF"),null,new Rect(3,mid-6,w-6,12));
                dc.DrawRectangle(Color("#9A43EDFF"),null,new Rect(3,mid-2,w-6,4));
                dc.DrawRectangle(Ice,null,new Rect(3,mid-0.8,w-6,1.6));
                dc.Pop();
            }
        }
    }
}
}
