using System;
using System.Diagnostics;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace Sideband {
internal sealed partial class App {
    // One clock for the entire panel. New and recycled rows join the current phase.
    readonly SignalMotion messageMotion=new SignalMotion(false);
    readonly SignalMotion replyMotion=new SignalMotion(true);
    readonly Stopwatch signalWatch=new Stopwatch();
    readonly DispatcherTimer signalTimer=new DispatcherTimer(DispatcherPriority.Background){
        Interval=TimeSpan.FromMilliseconds(40)
    };
    void InitSignals() {
        signalTimer.Tick+=(s,e)=>SignalFrame(signalWatch.Elapsed.TotalSeconds);
        SystemParameters.StaticPropertyChanged+=(s,e)=>{
            if(e.PropertyName==nameof(SystemParameters.ClientAreaAnimation))
                window.Dispatcher.BeginInvoke(new Action(UpdateSignals));
        };
    }
    void UpdateSignals() {
        if(window.IsVisible && !closingMotion && SystemParameters.ClientAreaAnimation) {
            if(signalTimer.IsEnabled)return;
            signalWatch.Restart();
            SignalFrame(0);
            signalTimer.Start();
        } else {
            signalTimer.Stop();
            signalWatch.Reset();
            if(!closingMotion)SignalFrame(0);
        }
    }
    void SignalFrame(double seconds) {
        messageMotion.Frame(seconds);
        replyMotion.Frame(seconds);
    }
    sealed class SignalMotion {
        const double TurnSeconds=12,ScanInterval=20,ScanSeconds=1.12,StripHeight=25;
        readonly bool mine;
        readonly DrawingImage ring,strip;
        public readonly RotateTransform Spin=new RotateTransform(0,32,32);
        public readonly TranslateTransform Sweep=new TranslateTransform(0,-StripHeight);
        public SignalMotion(bool mine) {
            this.mine=mine;
            ring=Draw(64,dc=>{
                var arcs=Geometry.Parse("M17 11 A25.81 25.81 0 0 0 15 51 M47 53 A25.81 25.81 0 0 0 49 13");
                var hot=Color(mine?"#23FF69":"#FF422A");
                foreach(double width in new[]{10.0,7.0,4.2}) {
                    dc.PushOpacity(width>5?.17:1);
                    dc.DrawGeometry(null,new Pen(hot,width),arcs);
                    dc.Pop();
                }
            });
            strip=Draw(StripHeight,dc=>{
                var glow=new LinearGradientBrush(Colors.Transparent,
                    mine?System.Windows.Media.Color.FromArgb(104,43,255,105):
                         System.Windows.Media.Color.FromArgb(104,255,67,34),90);
                dc.DrawRectangle(glow,null,new Rect(0,0,64,StripHeight));
                var random=new Random(mine?67:31);
                const string glyphs="01X7#%/>:+=?@4F8";
                var face=new Typeface(new FontFamily("Consolas"),FontStyles.Normal,FontWeights.Bold,FontStretches.Normal);
                var ink=Color(mine?"#DBFFDB":"#FFE5CD");
                for(int y=0;y<3;y++)for(int x=0;x<12;x++){
                    if(random.Next(5)==0)continue;
                    string ch=glyphs[random.Next(glyphs.Length)].ToString();
                    var glyph=new FormattedText(ch,CultureInfo.InvariantCulture,FlowDirection.LeftToRight,face,9,ink,1);
                    dc.PushOpacity((.24+.31*y)*(.55+.45*random.NextDouble()));
                    dc.DrawGeometry(ink,null,glyph.BuildGeometry(new Point(x*5.5,y*7.5-1)));
                    dc.Pop();
                }
                dc.DrawRectangle(ink,null,new Rect(0,23.5,64,1));
                dc.DrawRectangle(ink,null,new Rect(6,20,12,1));
                dc.DrawRectangle(ink,null,new Rect(43,12,8,1));
            });
        }
        static DrawingImage Draw(double height,Action<DrawingContext> draw) {
            var group=new DrawingGroup();
            using(var dc=group.Open()) {
                var bounds=new Rect(0,0,64,height);
                dc.PushClip(new RectangleGeometry(bounds));
                // Preserve the full view box even where the arcs leave empty space.
                dc.DrawRectangle(Brushes.Transparent,null,bounds);
                draw(dc);
                dc.Pop();
            }
            var image=new DrawingImage(group);
            image.Freeze();
            return image;
        }
        public void Attach(Grid tile) {
            tile.Children.Add(new Image{Source=ring,RenderTransform=Spin,IsHitTestVisible=false});
            tile.Children.Add(new Image{Source=strip,Height=StripHeight,VerticalAlignment=VerticalAlignment.Top,
                RenderTransform=Sweep,IsHitTestVisible=false,Stretch=Stretch.Fill});
        }
        public void Frame(double seconds) {
            Spin.Angle=(mine?-360:360)*(seconds%TurnSeconds)/TurnSeconds;
            double t=seconds%ScanInterval-(mine?8.5:6);
            double y=t>=0 && t<ScanSeconds ? -StripHeight+(64+StripHeight)*t/ScanSeconds : -StripHeight;
            if(Sweep.Y!=y)Sweep.Y=y;
        }
    }
}
}
