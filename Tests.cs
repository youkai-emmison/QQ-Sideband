using System;

using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
namespace Sideband {
internal sealed partial class App {
    void CheckBackdrop(Action<bool,string> verify) {
        active.Add("测试回复",true);
        Select(active);
        window.UpdateLayout();
        RenderTargetBitmap Snapshot(int level) {
            ApplyTransparency(level);
            var bitmap=new RenderTargetBitmap((int)Math.Ceiling(window.ActualWidth),
                (int)Math.Ceiling(window.ActualHeight),96,96,PixelFormats.Pbgra32);
            bitmap.Render(window);
            return bitmap;
        }
        byte[] Pixels(RenderTargetBitmap image,FrameworkElement element,int x,int y,int w,int h) {
            var origin=element.TranslatePoint(new Point(x,y),window);
            var buffer=new byte[w*h*4];
            image.CopyPixels(new Int32Rect((int)origin.X,(int)origin.Y,w,h),buffer,w*4,0);
            return buffer;
        }
        var dark=Snapshot(0);
        var clear=Snapshot(MaxTransparency);
        verify(Pixels(dark,surface,10,80,1,1)[3]>230 && Pixels(clear,surface,10,80,1,1)[3]<30,
            "background pixels respond to slider");
        void Fixed(FrameworkElement element,string name) {
            int w=(int)element.ActualWidth-16, h=(int)element.ActualHeight-12;
            var before=Pixels(dark,element,6,5,w,h);
            var after=Pixels(clear,element,6,5,w,h);
            // WPF can round alpha at antialiased glyph edges by one byte value.
            bool stable=before.Select((v,i)=>Math.Abs(v-after[i])<=(i%4==3?1:0)).All(ok=>ok);
            verify(stable && before[3]==255,name+" pixels stay opaque");
        }
        Fixed(Get<Grid>("Avatar"),"avatar");
        Fixed((Border)feed.Children[0],"incoming bubble and text");
        Fixed((Border)feed.Children[1],"outgoing bubble and text");
        Fixed(Get<Grid>("InputPlate"),"reply field");
        Fixed(Btn("Send"),"send button");
        verify(Text("Contact").Opacity==1 && header.Opacity==1 && identity.Opacity==1 &&
            footer.Opacity==1 && surface.Opacity==1,"foreground keeps its own opacity");
        ApplyTransparency(35);
    }
}
internal static class Tests {
    static void Assert(bool ok,string title) {
        if(!ok)throw new Exception(title);
        Console.WriteLine("PASS "+title);
    }
    public static int Run(){
        Assert(QQ.ValidText("中文标点，OK 👍") && QQ.ValidText(new string('a',500)),"Unicode single-line reply");
        Assert(!QQ.ValidText(" ") && !QQ.ValidText("a\rb") && !QQ.ValidText("a\nb") &&
            !QQ.ValidText("a\u2028b") && !QQ.ValidText(new string('a',501)),"reject invalid replies");
        var c=new Changes();
        Row Test(string msg,string badge="1条未读")=>new Row{Name="test",Preview=msg,Badge=badge,Time=DateTime.Now.ToString("HH:mm")};
        int Count(params Row[] rs)=>c.Update(rs.ToList()).Count;
        Assert(Count(Test("old"))==0,"ignore existing");
        Assert(Count(Test("new"))==1,"show incoming");
        Assert(Count(Test("new"))==0,"deduplicate");
        Assert(Count(Test("new","2条未读"))==1,"repeated message");
        Assert(Count(Test("read",""))==0,"ignore read");
        Assert(Count(Test("one"),Test("two"))==0,"duplicate names");
        var s=new Session();s.Add("hello");s.Activity=DateTime.UtcNow.AddSeconds(-61);
        Assert(s.Expired,"60 s timeout");s.Draft="typing";
        Assert(!s.Expired,"keep draft");
        var selected=Test("I sent this","");
        selected.Selected=true;
        Assert(Count(selected)==0,"ignore own preview");
        selected.Incoming=true;selected.Preview="received";
        Assert(Count(selected)==1,"receive follow-up");
        var next=Test("archived message");next.Time="昨天";
        Assert(Count(next)==0,"discard old message");
        c.Reset();
        Assert(Count(Test("reset"))==0,"baseline on resume");
        var counts=QQ.Windows().Select(h=>QQ.Read(h).Count).ToList();
        Console.WriteLine("QQ readable rows = "+counts.Sum());
        return 0;
    }
}
}
