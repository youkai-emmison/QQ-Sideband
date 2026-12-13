using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Sideband {
internal sealed class ChatLine {
    public readonly string Text,Time;
    public readonly bool Mine;
    public ChatLine(string text,bool mine,string time) {
        Text=text; Mine=mine; Time=time??DateTime.Now.ToString("HH:mm");
    }
}

internal sealed partial class App {
    // Share two immutable vector drawings across every row, including at high DPI.
    static class Signals {
        internal static readonly DrawingImage Message=Build(false),Reply=Build(true);
        static DrawingImage Build(bool mine) {
            var g=new DrawingGroup();
            var hot=Color(mine?"#23FF69":"#FF422A");
            var edge=Color(mine?"#75FF93":"#FF6359");
            var plate=Geometry.Parse("M0 0H64V57L57 64H0Z");
            var arc=Geometry.Parse("M17 10 Q-4 30 15 50 M47 54 Q68 34 49 14");
            using(var dc=g.Open()) {
                var fill=new LinearGradientBrush{StartPoint=new Point(),EndPoint=new Point(0.95,1)};
                fill.GradientStops.Add(new GradientStop(((SolidColorBrush)Color(mine?"#0A8B49":"#B62620")).Color,0));
                fill.GradientStops.Add(new GradientStop(((SolidColorBrush)Color(mine?"#023925":"#460913")).Color,.6));
                fill.GradientStops.Add(new GradientStop(((SolidColorBrush)Color(mine?"#127439":"#9E151B")).Color,1));
                dc.PushClip(plate);
                dc.DrawGeometry(fill,null,plate);
                var scan=new Pen(Color("#33100418"),1);
                for(double y=2.5;y<64;y+=3)dc.DrawLine(scan,new Point(0,y),new Point(64,y));
                foreach(double width in new[]{10.0,7.0,4.2}) {
                    dc.PushOpacity(width>5?.17:1);
                    dc.DrawGeometry(null,new Pen(hot,width),arc);
                    dc.Pop();
                }
                dc.DrawGeometry(null,new Pen(edge,1.6),plate);
                dc.DrawGeometry(null,new Pen(edge,3),Geometry.Parse("M0 7V0H7 M57 0H64V7 M64 57L57 64H50 M0 57V64H7"));
                if(mine) {
                    dc.DrawGeometry(null,new Pen(Color("#F2FFF1"),2.3),
                        Geometry.Parse("M30 23L20 32 30 41 M20 32H36Q44 32 44 40V42"));
                } else {
                    var text=new FormattedText("MSG",CultureInfo.InvariantCulture,FlowDirection.LeftToRight,
                        new Typeface(new FontFamily("Agency FB, Arial Narrow, Arial"),FontStyles.Normal,
                        FontWeights.Bold,FontStretches.Normal),21,Color("#FFF2E9"),1);
                    var shape=text.BuildGeometry(new Point());
                    var bounds=shape.Bounds;
                    dc.PushTransform(new TranslateTransform(32-bounds.Width/2-bounds.Left,32-bounds.Height/2-bounds.Top));
                    dc.PushTransform(new ScaleTransform(32/bounds.Width,1,bounds.Left+bounds.Width/2,0));
                    dc.DrawGeometry(Color("#FFF2E9"),null,shape);
                    dc.Pop();dc.Pop();
                }
                dc.Pop();
            }
            var image=new DrawingImage(g);image.Freeze();return image;
        }
    }
    sealed class FloatingRow : Grid {
        public readonly ChatLine Line;
        public readonly TextBlock Body,Sender,Stamp;
        public readonly Image Signal;
        public FloatingRow(ChatLine line,string name,MouseButtonEventHandler drag) {
            Line=line;
            bool me=line.Mine;
            var side=me?HorizontalAlignment.Right:HorizontalAlignment.Left;
            Margin=new Thickness(0,0,0,20);
            RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});
            RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});
            var tag=new DockPanel{Height=31,LastChildFill=true,Background=Brushes.Transparent,Cursor=Cursors.SizeAll};
            tag.MouseLeftButtonDown+=drag;
            var ink=Color(me?"#FFB754":"#61FAF6");
            Sender=new TextBlock{Text=me?"我":name,ToolTip=me?null:name,Foreground=ink,
                FontFamily=new FontFamily("Bahnschrift, Microsoft YaHei UI"),FontSize=22,
                FontWeight=FontWeights.Medium,TextTrimming=TextTrimming.CharacterEllipsis,
                VerticalAlignment=VerticalAlignment.Center,TextAlignment=me?TextAlignment.Right:TextAlignment.Left};
            Stamp=new TextBlock{Text=line.Time,Foreground=Color("#B0CBD8"),FontFamily=new FontFamily("Consolas"),
                FontSize=12,Margin=new Thickness(10,1,10,0),VerticalAlignment=VerticalAlignment.Center};
            tag.HorizontalAlignment=side;
            DockPanel.SetDock(Stamp,me?Dock.Left:Dock.Right);
            tag.Children.Add(Stamp);tag.Children.Add(Sender);
            Children.Add(tag);
            Signal=new Image{Source=me?Signals.Reply:Signals.Message,Width=64,Height=64,
                HorizontalAlignment=side,VerticalAlignment=VerticalAlignment.Top,Cursor=Cursors.SizeAll};
            Signal.MouseLeftButtonDown+=drag;
            SetRow(Signal,1);Children.Add(Signal);
            Body=new TextBlock{Text=line.Text,TextWrapping=TextWrapping.Wrap,FontSize=19,LineHeight=29,
                LineStackingStrategy=LineStackingStrategy.BlockLineHeight,
                TextAlignment=me?TextAlignment.Right:TextAlignment.Left,
                Foreground=Color(me?"#FFC276":"#72FFFF"),Margin=new Thickness(me?0:78,0,me?78:0,0)};
            SetRow(Body,1);Children.Add(Body);
        }
    }
    void SyncFeed(Session session,bool switched) {
        if(switched)feed.Children.Clear();
        // At the 30-line limit only the oldest row needs to leave the visual tree.
        if(feed.Children.Count>0 && session.Lines.Count>0 &&
            ((FloatingRow)feed.Children[0]).Line!=session.Lines[0])feed.Children.RemoveAt(0);
        for(int i=feed.Children.Count;i<session.Lines.Count;i++)
            feed.Children.Add(new FloatingRow(session.Lines[i],session.Row.Name,DragPanel));
    }
    FloatingRow MessageAt(int index)=>(FloatingRow)feed.Children[index];
    void UpdateHint() {
        Get<StackPanel>("Hint").Visibility=Text("EnterHint").Visibility=
            input.Text.Length==0?Visibility.Visible:Visibility.Hidden;
    }
}
}
