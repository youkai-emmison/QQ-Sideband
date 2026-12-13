using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Sideband {
internal static class TestRunner {
    [STAThread] static int Main(string[] args) {
        try {
            if(args.Contains("--check"))return Tests.Run(args.Contains("--offline"));
            if(!args.Contains("--test-ui") && !args.Contains("--render")){
                Console.Error.WriteLine("Test.exe --check [--offline] | --test-ui | --render");
                return 2;
            }
            using(var mutex=new Mutex(true,@"Local\QQ-Sideband-preview",out bool first)){
                if(!first)return 1;
                App.RunPreview(args.Contains("--test-ui"));
                return 0;
            }
        } catch(Exception ex) {
            Console.Error.WriteLine("FAIL "+ex.GetType().Name+" "+ex.Message);
            return 1;
        }
    }
}

internal sealed partial class App {
    internal static void RunPreview(bool check) {
        RenderOptions.ProcessRenderMode=System.Windows.Interop.RenderMode.SoftwareOnly;
        var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
        var hud=new App();
        hud.Init();
        if(check)hud.CheckUI();
        else hud.Render();
    }
    void CheckUI(){
        void Verify(bool condition,string label){
            if(!condition)throw new Exception(label);
            Console.WriteLine("PASS "+label);
        }
        Demo();
        Verify(window.IsVisible && active.Demo && active.Lines.Count==1,"new session");
        Verify(SendKey(Key.Enter,ModifierKeys.None,false) && SendKey(Key.Enter,ModifierKeys.Control,false),"Enter and Ctrl+Enter");
        Verify(!SendKey(Key.Enter,ModifierKeys.None,true) && !SendKey(Key.ImeProcessed,ModifierKeys.None,false)
            && !SendKey(Key.Enter,ModifierKeys.Shift,false),"protect IME and other modifiers");
        input.Text="draft";
        Receive(new Row{Name="second",Preview="hello"});
        Verify(active.Demo && sessions.Count==2 && active.Draft=="draft","preserve draft on incoming");
        Cycle();
        Verify(input.Text=="" && active.Row.Name=="second","separate inputs");
        End(active);
        Verify(input.Text=="draft" && active.Demo,"restore draft");
        Btn("Send").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Verify(active.Lines.Count==2 && active.Lines.Last().Mine && input.Text=="","local button reply");
        input.Text="本地回车测试";
        var enter=new KeyEventArgs(Keyboard.PrimaryDevice,PresentationSource.FromVisual(input),Environment.TickCount,Key.Enter)
            {RoutedEvent=Keyboard.PreviewKeyDownEvent};
        input.RaiseEvent(enter);
        Verify(enter.Handled && active.Lines.Count==3 && active.Lines.Last().Text=="本地回车测试" &&
            input.Text=="","local Enter reply");
        Btn("Send").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Verify(active.Lines.Count==3,"ignore duplicate submit after draft is cleared");
        End(active);
        Verify(active==null && !window.IsVisible && sessions.Count==0,"close");
        Demo();
        Verify(active.Lines.Count==1 && input.Text=="","fresh exchange");
        Verify(Parse("A\n B \nA").SetEquals(new[]{"A","B"}) && Parse("").Count==0,"filters");
        End(active);
        CheckConcurrentChats(Verify);
        CheckReplyOverlap(Verify);
        CheckLatestArrival(Verify);
        CheckFloating(Verify);
        var slider=AddTransparency(new StackPanel());
        var root=Get<Grid>("Root");
        Verify(backdropFill.Opacity==1 && slider.Value==0,"original style by default");
        slider.Value=35;
        Verify(active.Demo && window.IsVisible && backdropFill.Opacity==0.65 && root.Opacity==1,"live preview on backdrop only");
        StopMotion();
        CheckBackdrop(Verify);
        input.Text="keep this";
        slider.Value=90;
        Verify(Math.Abs(backdropFill.Opacity-0.1)<0.001 && input.Text=="keep this","preserve draft while adjusting");
        End(active);
        Demo();
        Verify(Math.Abs(backdropFill.Opacity-0.1)<0.001,"opacity survives next entrance");
        slider.Value=0;
        Verify(backdropFill.Opacity==1,"reset transparency");
        End(active);
        Demo();
        ApplyTransparency(15);
        var start=new Point(window.Left,window.Top);
        StartMotion(true);
        MotionFrame(100);
        Verify(surface.Opacity==0 && lights.Drawing.Children.Count>0,"lock signal before showing content");
        MotionFrame(288);
        Verify(surface.Clip.Bounds.Height>0 && surface.Clip.Bounds.Height<surface.ActualHeight,"open from local center");
        var label=MessageAt(0).Body;
        MotionFrame(685);
        var gradient=(LinearGradientBrush)label.OpacityMask;
        Verify(gradient.GradientStops.Count>=4 && gradient.GradientStops[0].Color.A>gradient.GradientStops[2].Color.A,"line-by-line reveal");
        Verify(window.Left==start.X && window.Top==start.Y && backdropFill.Opacity==0.85 && root.Opacity==1,"preserve location and transparency");
        StopMotion();
        Verify(surface.Clip==null && surface.Opacity==1 && label.OpacityMask==null && lights.Drawing.Children.Count==0,"clean interruption");
        StartMotion(false);
        MotionFrame(110);
        Verify(surface.Clip==null && lights.Drawing.Children.Count==0 && label.OpacityMask!=null,"follow-up without lock signal");
        End(active);
        Verify(!motionWatch.IsRunning && !openingMotion,"stop rendering on close");
        CheckClose(Verify);
        string temp=Path.GetTempFileName();
        try {
            File.WriteAllText(temp,"37");
            Verify(ReadTransparency(temp)==37,"read saved transparency");
            File.WriteAllText(temp,"101");
            Verify(ReadTransparency(temp)==0,"ignore invalid transparency");
            var custom=new Point(-420,152);
            WritePosition(temp,custom);
            Verify(ReadPosition(temp)==custom,"save and reload position on left monitor");
            WritePosition(temp,null);
            Verify(ReadPosition(temp)==null,"reset position");
            var bounds=new Rect(-1200,0,1200,800);
            Verify(Fit(custom,bounds,408,300)==custom,"preserve placement");
            Verify(Fit(new Point(-200,730),bounds,408,300)==new Point(-408,500),"keep growing panel on screen");
            Verify(Fit(new Point(-3500,-90),bounds,408,300)==new Point(-1200,0),"recover offscreen placement");
        } finally {File.Delete(temp);}
    }
    void Render() {
        var sample=new Session{Row=new Row{Name="NANA"}};
        sample.Add("我到天台了。\n你那边能看到流星雨吗？",false,"22:41");
        sample.Add("看得到，等我两分钟。",true,"22:42");
        sample.Add("好，我在霓虹灯牌旁边等你。",false,"22:42");
        sessions.Add(sample.Row.Key,sample);
        sessions.Add("preview",new Session{Pending=3});
        Select(sample);StopMotion();
        sample.Activity=DateTime.UtcNow.AddSeconds(-15);Countdown();
        window.Background=Color("#09192A");
        window.UpdateLayout();
        var bmp=new RenderTargetBitmap((int)window.ActualWidth*2,(int)Math.Ceiling(window.ActualHeight)*2,192,192,PixelFormats.Pbgra32);
        bmp.Render(window);
        var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(bmp));
        using(var file=File.Create("preview.png"))encoder.Save(file);
        window.Hide();
    }
}
}
