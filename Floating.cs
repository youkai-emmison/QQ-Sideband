using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Sideband {
internal sealed class ChatLine {
    public readonly string Text,Time,PreviousId;
    public readonly bool Mine;
    public ChatLine(string text,bool mine,string time,string previousId=null) {
        PreviousId=previousId;
        Text=text; Mine=mine; Time=time??DateTime.Now.ToString("HH:mm");
    }
}

internal sealed partial class App {
    // The plate and center glyph never move. Only the separate overlay layers animate.
    static class Signals {
        internal static readonly Geometry Plate=MakePlate();
        internal static readonly DrawingImage Message=Build(false),Reply=Build(true);
        static Geometry MakePlate() {
            var plate=Geometry.Parse("M0 0H64V57L57 64H0Z");
            plate.Freeze();
            return plate;
        }
        static DrawingImage Build(bool mine) {
            var g=new DrawingGroup();
            var edge=Color(mine?"#75FF93":"#FF6359");
            using(var dc=g.Open()) {
                var fill=new LinearGradientBrush{StartPoint=new Point(),EndPoint=new Point(0.95,1),Opacity=.56};
                fill.GradientStops.Add(new GradientStop(((SolidColorBrush)Color(mine?"#0A8B49":"#B62620")).Color,0));
                fill.GradientStops.Add(new GradientStop(((SolidColorBrush)Color(mine?"#023925":"#460913")).Color,.6));
                fill.GradientStops.Add(new GradientStop(((SolidColorBrush)Color(mine?"#127439":"#9E151B")).Color,1));
                dc.PushClip(Plate);
                dc.DrawGeometry(fill,null,Plate);
                var scan=new Pen(Color("#33100418"),1);
                for(double y=2.5;y<64;y+=3)dc.DrawLine(scan,new Point(0,y),new Point(64,y));
                dc.DrawGeometry(null,new Pen(edge,1.6),Plate);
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
        public readonly Grid Signal;
        public FloatingRow(ChatLine line,string name,MouseButtonEventHandler drag,SignalMotion motion) {
            Line=line;
            bool me=line.Mine;
            var side=me?HorizontalAlignment.Right:HorizontalAlignment.Left;
            Margin=new Thickness(0,0,0,20);
            RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});
            RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});
            var tag=new DockPanel{Height=31,LastChildFill=true,Background=Brushes.Transparent,Cursor=Cursors.SizeAll};
            tag.MouseLeftButtonDown+=drag;
            var ink=Color(me?"#FFB754":"#61FAF6");
            Sender=new TextBlock{Text=me?"ME":name,ToolTip=me?null:name,Foreground=ink,
                FontFamily=new FontFamily("Bahnschrift, Microsoft YaHei UI"),FontSize=22,
                FontWeight=FontWeights.Medium,TextTrimming=TextTrimming.CharacterEllipsis,
                VerticalAlignment=VerticalAlignment.Center,TextAlignment=me?TextAlignment.Right:TextAlignment.Left};
            Stamp=new TextBlock{Text=line.Time,Foreground=Color("#B0CBD8"),FontFamily=new FontFamily("Consolas"),
                FontSize=12,Margin=new Thickness(10,1,10,0),VerticalAlignment=VerticalAlignment.Center};
            tag.HorizontalAlignment=side;
            DockPanel.SetDock(Stamp,me?Dock.Left:Dock.Right);
            tag.Children.Add(Stamp);tag.Children.Add(Sender);
            Children.Add(tag);
            Signal=new Grid{Width=64,Height=64,Clip=Signals.Plate,
                HorizontalAlignment=side,VerticalAlignment=VerticalAlignment.Top,Cursor=Cursors.SizeAll};
            Signal.Children.Add(new Image{Source=me?Signals.Reply:Signals.Message});
            motion.Attach(Signal);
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
        surface.LayoutUpdated-=FeedArranged;
        surface.LayoutUpdated+=FeedArranged;
        if(switched)feed.Children.Clear();
        // At the 30-line limit only the oldest row needs to leave the visual tree.
        if(feed.Children.Count>0 && session.Lines.Count>0 &&
            ((FloatingRow)feed.Children[0]).Line!=session.Lines[0])feed.Children.RemoveAt(0);
        // A delayed acknowledgement may insert a row ahead of a quick reply.
        for(int i=0;i<feed.Children.Count;i++) {
            if(i<session.Lines.Count && ((FloatingRow)feed.Children[i]).Line==session.Lines[i])continue;
            feed.Children.RemoveRange(i,feed.Children.Count-i);
            break;
        }
        for(int i=feed.Children.Count;i<session.Lines.Count;i++)
            feed.Children.Add(new FloatingRow(session.Lines[i],session.Row.Name,DragPanel,
                session.Lines[i].Mine?replyMotion:messageMotion));
    }
    void FeedArranged(object sender,EventArgs e) {
        surface.LayoutUpdated-=FeedArranged;
        ClipBackdrop();
    }
    Geometry backdropClip;
    DrawingBrush backdropTransition;
    readonly SolidColorBrush tileCover=new SolidColorBrush(Colors.Black);
    readonly SolidColorBrush composerCover=new SolidColorBrush(Colors.Black);

    // Build the cutouts once per layout, following the actual bevelled outlines.
    // During a transition only the two mask opacities change.
    void ClipBackdrop() {
        if(!window.IsVisible || closingMotion || surface.ActualWidth<=0 || surface.ActualHeight<=0)return;
        Rect Bounds(FrameworkElement item)=>new Rect(item.TranslatePoint(new Point(),surface),item.RenderSize);
        Geometry Place(Geometry outline,Rect bounds) {
            var shape=outline.Clone();
            shape.Transform=new TranslateTransform(bounds.X,bounds.Y);
            return shape;
        }
        var controls=new GeometryGroup();
        controls.Children.Add(new RectangleGeometry(Bounds(Get<Grid>("InputPlate"))));
        var send=Get<System.Windows.Shapes.Path>("SendPlate");
        controls.Children.Add(Place(send.Data,Bounds(send)));
        var tiles=new GeometryGroup();
        var viewport=Bounds(Get<ScrollViewer>("Scroll"));
        foreach(FloatingRow row in feed.Children) {
            var bounds=Bounds(row.Signal);
            if(!bounds.IntersectsWith(viewport))continue;
            var tile=Place(Signals.Plate,bounds);
            if(!viewport.Contains(bounds))
                tile=Geometry.Combine(tile,new RectangleGeometry(viewport),GeometryCombineMode.Intersect,null);
            tiles.Children.Add(tile);
        }
        var clip=new GeometryGroup{FillRule=FillRule.EvenOdd};
        clip.Children.Add(new RectangleGeometry(new Rect(surface.RenderSize)));
        clip.Children.Add(controls);
        clip.Children.Add(tiles);
        clip.Freeze();
        backdropClip=clip;
        var mask=new DrawingGroup();
        mask.Children.Add(new GeometryDrawing(Brushes.Black,null,clip));
        mask.Children.Add(new GeometryDrawing(tileCover,null,tiles));
        mask.Children.Add(new GeometryDrawing(composerCover,null,controls));
        backdropTransition=new DrawingBrush(mask);
        BlendBackdrop();
    }
    void BlendBackdrop() {
        if(backdropClip==null)return;
        var layer=Get<Grid>("BackdropLayer");
        double tiles=identity.Opacity,controls=composer.Opacity;
        // Keep the gradient continuous while the controls are hidden. At rest
        // use only the static clip, preserving independent control transparency.
        bool visible=tiles==1 && controls==1;
        layer.Clip=visible?backdropClip:null;
        if(visible || (tiles==0 && controls==0)) {
            layer.OpacityMask=null;
            return;
        }
        tileCover.Opacity=1-tiles*tiles;
        composerCover.Opacity=1-controls*controls;
        layer.OpacityMask=backdropTransition;
    }
    FloatingRow MessageAt(int index)=>(FloatingRow)feed.Children[index];
    void UpdateHint() {
        bool empty=input.Text.Length==0;
        Get<Border>("IdleMark").Visibility=empty&&!input.IsKeyboardFocused?Visibility.Visible:Visibility.Hidden;
        Text("EnterHint").Visibility=empty?Visibility.Visible:Visibility.Hidden;
    }
}
}
