using System;

using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
namespace Sideband {
internal sealed partial class App {
    void CheckLatestArrival(Action<bool,string> verify) {
        void Poll(string text,string id,string previous,string body=null) {
            ProcessRows(new List<Row>{new Row{Name="peer",Time="刚刚",Preview=text,Badge="",
                Selected=true,Incoming=id!=null,TailId=id,PreviousId=previous,TailText=body}});
        }
        changes.Reset();
        Poll("test1",null,null);
        Poll("test2",null,null); // selected row refreshed while its title was unavailable
        Poll("test2","b","a","test2");
        verify(active!=null && active.Lines.Single().Text=="test2","deliver pending preview when header becomes available");
        lastScan=DateTime.UtcNow;
        verify(PollDue(lastScan.AddMilliseconds(250)),"single active chat polls on the next timer tick");
        scanning=true;
        verify(!PollDue(lastScan.AddSeconds(3)),"slow snapshot never overlaps another scan");
        scanning=false;
        Poll("test3","b","a","test2");
        verify(active.Lines.Count==1,"stale bubble cannot replay test2");
        Poll("test3","c","b","test3");StopMotion();window.UpdateLayout();
        verify(active.Lines.Count==2 && MessageAt(1).Line.Text=="test3",
            "display test3 on the first matching scan without test4");
        Poll("test3","c","b");
        Poll("test3","c","b");
        verify(active.Lines.Count==2,"stable final message stays unique");
        Poll("next","c","b","next");
        Poll("next","c","b","next");
        verify(active.Lines.Count==3 && active.Lines.Last().Text=="next",
            "reused bubble ID requires a matching changed body and preview");
        Clear();changes.Reset();lastScan=default(DateTime);
    }
    void CheckReplyOverlap(Action<bool,string> verify) {
        Row Peer(string preview,string id,string prev,string body=null) => new Row {
            Name="peer",Time="刚刚",Preview=preview,Badge="",Selected=true,InTray=true,
            Incoming=true,TailId=id,PreviousId=prev,TailText=body
        };
        void Poll(Row row) => ProcessRows(new List<Row>{row});
        changes.Reset();
        Poll(Peer("8","a","prior","8"));
        Poll(Peer("10","b","a","10"));StopMotion();
        input.Text="reply";
        var current=active;
        current.Busy=true;Select(current);
        Poll(Peer("11","b","a","10")); // preview updates before the bubble
        Poll(Peer("11","c","b","11"));
        var lateBadge=Peer("11","c","b");lateBadge.Badge="1条未读";
        Poll(lateBadge);
        Poll(Peer("11","c","b"));
        Poll(Peer("112","c","b"));
        Poll(Peer("[草稿]reply","c","b"));
        Poll(Peer("11","c","b"));
        Poll(Peer("reply","c","b")); // outgoing preview, old bubble
        Poll(Peer("11","c","b"));
        verify(current.Lines.Select(x=>x.Text).SequenceEqual(new[]{"10","11"}),
            "one incoming 11 while sending despite preview, draft and tail refreshes");
        verify(current.Busy && input.Text=="reply" && !current.CanSubmit,
            "incoming refresh cannot resubmit the busy draft");
        current.Complete("reply",Delivery.Accepted);Select(current);
        Poll(Peer("11","c","b"));StopMotion();window.UpdateLayout();
        verify(current.Lines.Count==3 && current.Lines.Count(x=>x.Mine)==1 &&
            feed.Children.Count==3 && input.Text=="","only one local reply and no repeated incoming row");
        input.Text="12";current.Busy=true;Select(current);
        var early=Peer("11","d","c");early.TailText="12";
        Poll(early);
        Poll(Peer("12","d","c"));
        verify(current.Lines.Count==4 && !current.Lines.Last().Mine && current.Lines.Last().Text=="12",
            "verified peer text can equal the draft and arrive before its preview");
        current.Complete("12",Delivery.Accepted);
        Clear();changes.Reset();
    }
    void CheckConcurrentChats(Action<bool,string> verify) {
        Row Writing()=>new Row{Name="writing",Time="刚刚",Preview="first",Selected=true,InTray=true,Badge=""};
        Row Background(int n)=>new Row{Name="background",Time="刚刚",Preview=n==0?"old":"1",
            InTray=true,Badge=n==0?"":n+"条未读"};
        changes.Reset();
        ProcessRows(new List<Row>{Writing(),Background(0)});
        Receive(Writing());StopMotion();
        input.Text="草稿";
        var writing=active;
        var start=DateTime.UtcNow;
        // Simulated 250 ms timer ticks. Replies overlap every other pair of arrivals.
        for(int tick=0;tick<160;tick++){
            var now=start.AddMilliseconds(tick*250);
            writing.Busy=tick%40<24;
            if(!PollDue(now))continue;
            lastScan=now;
            int n=1+tick/20;
            var pair=new List<Row>{Writing(),Background(n)};
            if(n%2==0)pair.Reverse();
            ProcessRows(pair);
        }
        writing.Busy=false;
        var other=sessions[Background(0).Key];
        verify(Text("Unread").Text=="8" && Get<Border>("Badge").Visibility==Visibility.Visible,
            "header displays the pending count");
        verify(active==writing && input.Text=="草稿" && other.Pending==8 && other.Unavailable==0 &&
            other.Lines.Count==8 && other.Lines.All(x=>x.Text=="1"),"8 identical background arrivals during overlapping replies");
        Cycle();StopMotion();window.UpdateLayout();
        verify(active==other && other.Pending==0 && feed.Children.Count==8 &&
            Get<ScrollViewer>("Scroll").ScrollableHeight>0 && Text("MessageCount").Text=="共 8 条",
            "switch shows all eight messages with paging and resets unread count");
        verify(Get<Border>("Badge").Visibility==Visibility.Collapsed,"switch clears the badge");
        Cycle();
        verify(active==writing && input.Text=="草稿","background traffic preserves the active draft");
        ProcessRows(new List<Row>{Writing(),Background(11)});
        verify(other.Lines.Count==9 && other.Unavailable==2 && other.Pending==3,
            "badge jump counts unseen messages without inventing copies");
        Cycle();
        verify(Text("MessageCount").Text.Contains("另 2 条"),"unavailable previews explained when switching chats");
        Clear();changes.Reset();lastScan=default(DateTime);
    }
    void CheckClose(Action<bool,string> verify) {
        Demo();
        StopMotion();
        var first=MessageAt(0).Body;
        var origin=new Point(window.Left,window.Top);
        Btn("Dismiss").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        verify(active==null && sessions.Count==0,"close immediately ends the session");
        verify(!signalTimer.IsEnabled && !signalWatch.IsRunning,"stop signal motion before closing");
        if(!SystemParameters.ClientAreaAnimation) {
            verify(!window.IsVisible && !motionWatch.IsRunning,"respect disabled animations");
            return;
        }
        verify(closingMotion && !surface.IsHitTestVisible && lights.Drawing.Children.Count>0,"close border flash");
        CloseFrame(150);
        var mask=(LinearGradientBrush)first.OpacityMask;
        verify(mask.GradientStops.Count>=4 && mask.GradientStops[0].Color.A>mask.GradientStops[2].Color.A,"fade bottom line first");
        CloseFrame(525);
        var scale=(ScaleTransform)surface.RenderTransform;
        verify(scale.ScaleY>0 && scale.ScaleY<1 && scale.CenterY==surface.ActualHeight/2 &&
            fragments.Count>0 && window.Left==origin.X && window.Top==origin.Y,"collapse into local center with fragments");
        CloseFrame(700);
        verify(surface.Opacity==0 && lights.Drawing.Children.Count>0,"filament after collapse");
        Receive(new Row{Name="next",Preview="new"});
        verify(!closingMotion && window.IsVisible && active.Row.Name=="next" && active.Lines.Count==1 &&
            surface.IsHitTestVisible && fragments.Count==0,"new arrivals interrupt closing cleanly");
        End(active,true);
        Clear();
        verify(!window.IsVisible && !closingMotion && !motionWatch.IsRunning && feed.Children.Count==0,
            "pause or lock clears the closing animation immediately");
        Demo();
        End(active,true);
        CloseFrame(855);
        StopMotion();
        verify(!window.IsVisible && !closingMotion && !motionWatch.IsRunning && surface.Opacity==1 &&
            lights.Drawing.Children.Count==0 && exitLabels.Count==0,"afterglow leaves no stale content");
    }
    void CheckBackdrop(Action<bool,string> verify) {
        var accent=Color("#60FAFF");
        verify(accent.IsFrozen && ReferenceEquals(accent,Color("#60FAFF")),"reuse frozen theme brushes");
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
        var baseAlpha=Pixels(dark,surface,200,151,1,1)[3];
        var clearAlpha=Pixels(clear,surface,200,151,1,1)[3];
        verify(baseAlpha>90 && baseAlpha<220 && Math.Abs(clearAlpha-baseAlpha*.1)<2,
            "floating backdrop responds to slider");
        void Fixed(FrameworkElement element,string name) {
            int w=(int)element.ActualWidth-16, h=(int)element.ActualHeight-12;
            var before=Pixels(dark,element,6,5,w,h);
            var after=Pixels(clear,element,6,5,w,h);
            // WPF can round alpha at antialiased glyph edges by one byte value.
            bool stable=before.Select((v,i)=>Math.Abs(v-after[i])<=(i%4==3?1:0)).All(ok=>ok);
            verify(stable && before[3]>100 && before[3]<250,name+" remains translucent independent of backdrop");
        }
        Fixed(MessageAt(0).Signal,"red MSG tile");
        Fixed(MessageAt(1).Signal,"green reply tile");
        Fixed(Get<Grid>("InputPlate"),"reply field");
        Fixed(Btn("Send"),"send button");
        verify(Text("Contact").Opacity==1 && header.Opacity==1 && identity.Opacity==1 &&
            footer.Opacity==1 && surface.Opacity==1,"foreground keeps its own opacity");
        ApplyTransparency(35);
    }
    void CheckFloating(Action<bool,string> verify) {
        var s=new Session{Row=new Row{Name=new string('星',50)}};
        s.Add(new string('好',90),false,"08:01");
        s.Add("马上到！",true,"08:02");
        sessions.Add(s.Row.Key,s);Select(s);StopMotion();window.UpdateLayout();
        var first=MessageAt(0);var second=MessageAt(1);
        verify(signalTimer.IsEnabled==SystemParameters.ClientAreaAnimation,"signal motion respects Windows animation setting");
        SignalFrame(3);
        verify(messageMotion.Spin.Angle==90 && replyMotion.Spin.Angle==-90 &&
            first.Signal.Children[0].RenderTransform.Value.IsIdentity &&
            second.Signal.Children[0].RenderTransform.Value.IsIdentity &&
            messageMotion.Spin.Transform(new Point(32,32))==new Point(32,32),
            "opposite rotations with stationary center glyphs");
        SignalFrame(6.2);
        double redStart=messageMotion.Sweep.Y;
        SignalFrame(6.8);
        double redEnd=messageMotion.Sweep.Y;
        verify(redStart<0 && redEnd>32 && redEnd<64 && replyMotion.Sweep.Y<=-25,
            "red scan descends independently");
        SignalFrame(9);
        verify(replyMotion.Sweep.Y>0 && messageMotion.Sweep.Y<=-25 &&
            first.Signal.Clip==Signals.Plate && second.Signal.Clip==Signals.Plate,
            "green scan staggered and both clipped to tile");
        SignalFrame(12);
        verify(messageMotion.Spin.Angle==0 && replyMotion.Spin.Angle==0 &&
            messageMotion.Sweep.Y<=-25 && replyMotion.Sweep.Y<=-25,"full turn and clear interval");
        SignalFrame(26.8);
        verify(Math.Abs(messageMotion.Sweep.Y-redEnd)<.001,"scan repeats after 20 seconds");
        verify(first.Signal.HorizontalAlignment==HorizontalAlignment.Left &&
            second.Signal.HorizontalAlignment==HorizontalAlignment.Right &&
            first.Body.TextAlignment==TextAlignment.Left && second.Body.TextAlignment==TextAlignment.Right &&
            first.Background==null && second.Background==null,"floating layout without message boxes");
        verify(first.Sender.ActualWidth<=345 && first.Body.ActualHeight>first.Body.LineHeight*4 &&
            first.Body.ActualWidth<=320 && first.Sender.Text==s.Row.Name && second.Sender.Text=="ME",
            "long names trim and messages wrap clear of signal tiles");
        verify(first.Stamp.Text=="08:01" && second.Stamp.Text=="08:02" &&
            Text("Contact").Visibility==Visibility.Visible,"individual timestamps and reply recipient");
        s.Add("第三条");Select(s);
        verify(MessageAt(2).Signal.Children[1].RenderTransform==messageMotion.Spin &&
            Math.Abs(messageMotion.Sweep.Y-redEnd)<.001,"follow-up joins motion without restarting it");
        verify(MessageAt(0)==first && MessageAt(1)==second,"reuse existing rows on new arrivals");
        for(int i=0;i<32;i++){s.Add("消息"+i);Select(s);}
        verify(feed.Children.Count==30 && MessageAt(0).Body.Text=="消息2" &&
            MessageAt(29).Body.Text=="消息31","keep newest 30 floating messages");
        End(s);
        verify(!signalTimer.IsEnabled && !signalWatch.IsRunning && messageMotion.Spin.Angle==0,
            "hidden window releases signal timer and resets phase");
    }
}
internal static class Tests {
    static void Assert(bool ok,string title) {
        if(!ok)throw new Exception(title);
        Console.WriteLine("PASS "+title);
    }
    static void CheckReplyEvidence() {
        // Test IDs model the QQ pane. A null body represents a peer message.
        bool Match(string anchor,string[] ids,string[] bodies,bool sameRow=true,bool preview=false) =>
            QQ.ReplyId(anchor,ids,sameRow,preview,i=>bodies[i]!=null,i=>{
                if(bodies[i]==null || ids[i]==anchor)throw new Exception("read unrelated message");
                return bodies[i];
            },"123")!=null;
        var appended=new[]{"before","sent"};
        var mine=new[]{null,"123"};
        Assert(Match("before",appended,mine),"new self bubble confirms before the list preview refreshes");
        Assert(Match("before",appended,mine,false),"same pane confirms after conversation row is rebuilt");
        Assert(Match("before",new[]{"before","sent","in1","in2"},new[]{null,"123",null,null}),
            "incoming messages after submit do not hide the reply");
        Assert(!Match("sent",appended,mine,true,true),"existing matching bubble cannot confirm a new send");
        Assert(!Match("before",new[]{"old","before","in"},new[]{"123",null,null},true,true),
            "incoming echo never confirms an older identical reply");
        Assert(Match("before",appended,new[]{"123","123"}),"a second identical reply needs a new bubble");
        Assert(!Match("before",appended,new[]{null,"different"},true,true),
            "preview cannot override conflicting bubble text");
        Assert(Match("before",appended,new[]{null,""},true,true) &&
            !Match("before",appended,new[]{null,""}),"empty body needs an independently changed preview");
        Assert(!Match("missing",appended,mine,false,true) && !Match("missing",appended,mine),
            "reject disconnected pane without independent evidence");
        Assert(Match("missing",appended,mine,true,true),"pane replacement needs stable row, body and preview");
        Assert(!Match(null,new string[0],new string[0],true,true),"no bubble cannot confirm submission");
    }
    static void CheckPreviewParts() {
        string Preview(string body,string label,string number) {
            var children=new Dictionary<string,string[]> {
                {"content",new[]{"contact","18:12",body,label}}, {label,new[]{"wrapper"}}, {"wrapper",new[]{number}}
            };
            var nodes=QQ.Descendants<string>("content",
                n=>children.TryGetValue(n,out var items)?items:Array.Empty<string>(),
                n=>children.ContainsKey(n) && QQ.IsUnreadLabel(n));
            return string.Concat(nodes.Skip(2));
        }
        Assert(Preview("11","2条未读消息","2")=="11","unread 2 never turns 11 into 112");
        Assert(Preview("112","2 条未读","2")=="112" && Preview("2","2条未读","2")=="2",
            "keep real numeric messages and suffixes");
        Assert(Preview("hello","99+ 条未读消息","99+")=="hello","exclude capped unread subtree");
    }
    static void CheckListDiscovery(){
        Assert(QQ.HasClass("layout\trecent-contact-item   active","recent-contact-item") &&
            !QQ.HasClass("recent-contact-item__content","recent-contact-item") &&
            !QQ.HasClass(null,"recent-contact-item"),"match full list class tokens only");
        var children=new Dictionary<int,int[]>{{0,new[]{1,2}}, {2,new[]{3,4}}, {3,new[]{5}}};
        var roots=QQ.ItemRoots(new[]{0,6},n=>children.TryGetValue(n,out var nested)?nested:new int[0],n=>n>=3);
        Assert(roots.SequenceEqual(new[]{3,4,6}),"wrapped and direct rows keep list order without counting nested duplicates");
        Assert(QQ.HasListTime("刚刚") && QQ.HasListTime("8:05") && QQ.HasListTime("23:59") &&
            !QQ.HasListTime("25:99") && !QQ.HasListTime("chat 08:30") && !QQ.HasListTime(null),
            "unlabelled content requires a standalone list timestamp");
        var scan=new QQ.ScanResult();
        Assert(scan.Status.StartsWith("Q01"),"window missing");
        scan.Window=true;
        Assert(scan.Status.StartsWith("Q02"),"window with no controls");
        scan.Document=true;
        Assert(scan.Status.StartsWith("Q03"),"document with no list");
        scan.List=true;
        Assert(scan.Status.StartsWith("Q04"),"list with no items");
        scan.Items=1;
        Assert(scan.Status.StartsWith("Q05"),"unreadable row fields");
        scan.Rows.Add(new Row{InTray=true,Name="private",Preview="secret"});
        Assert(scan.Status=="托盘监听 · 1 个会话","status counts before name filtering and contains no private text");
        scan=new QQ.ScanResult{Window=true,Denied=true};
        Assert(scan.Status.StartsWith("Q06"),"permission denied");
        scan.Denied=false;scan.Failed=true;
        Assert(scan.Status.StartsWith("Q07"),"stale UIA control");
    }
    public static int Run(bool offline=false){
        CheckListDiscovery();
        CheckPreviewParts();
        CheckReplyEvidence();
        Assert(QQ.ValidText("中文标点，OK 👍") && QQ.ValidText(new string('a',500)),"Unicode single-line reply");
        Assert(!QQ.ValidText(" ") && !QQ.ValidText("a\rb") && !QQ.ValidText("a\nb") &&
            !QQ.ValidText("a\u2028b") && !QQ.ValidText(new string('a',501)),"reject invalid replies");
        var c=new Changes();
        Row Test(string msg,string badge="1条未读")=>new Row{Name="test",Preview=msg,Badge=badge,Time=DateTime.Now.ToString("HH:mm")};
        int Count(params Row[] rs)=>c.Update(rs.ToList()).Count;
        Assert(Count(Test("old"))==0,"ignore existing");
        Assert(Count(Test("new"))==1,"show incoming");
        Assert(Count(Test("new"))==0,"deduplicate");
        Assert(Count(Test("new","2条未读"))+Count(Test("new","2条未读"))==1,"repeated message");
        Assert(Count(Test("read",""))==0,"ignore read");
        Assert(Count(Test("one"),Test("two"))==0,"duplicate names");
        c.Reset(); Count(Test("8",""));
        Assert(Count(Test("10"))==1 && Count(Test("10","2条未读"))==0 &&
            Count(Test("11","2条未读"))==1 && Count(Test("11","2条未读"))==0,
            "badge before preview does not repeat 10");
        c.Reset(); Count(Test("8",""));
        Assert(Count(Test("10"))==1 && Count(Test("11"))==1 &&
            Count(Test("11","2条未读"))==0 && Count(Test("11","2条未读"))==0,
            "preview before badge does not repeat 11");
        var s=new Session();s.Add("hello");s.Activity=DateTime.UtcNow.AddSeconds(-61);
        Assert(s.Expired,"60 s timeout");s.Draft="typing";
        Assert(!s.Expired,"keep draft");
        var selected=Test("I sent this","");
        selected.Selected=true;
        Assert(Count(selected)==0,"ignore own preview");
        selected.Incoming=true;selected.TailId="peer-reply";selected.TailText="received";
        Assert(Count(selected)==1,"receive follow-up");
        var next=Test("archived message");next.Time="昨天";
        Assert(Count(next)==0,"discard old message");
        c.Reset();
        Assert(Count(Test("reset"))==0,"baseline on resume");
        c.Reset();
        var tray=Test("same","");tray.Selected=tray.InTray=true;tray.Time="刚刚";
        Assert(Count(tray)==0,"ignore initial tray preview");
        tray.Badge="1条未读";
        Assert(Count(tray)==1 && Count(tray)==0,"selected tray chat with suspended message pane");
        tray.Badge="2条未读";tray.Preview="[草稿]unfinished";
        Assert(Count(tray)==0,"ignore tray drafts");
        c.Reset();
        Row Bubble(int id)=>new Row{Name="same",Preview="1",Badge="",Time="刚刚",InTray=true,
            Selected=true,Incoming=true,TailId="bubble"+id,PreviousId="bubble"+(id-1),TailText="1"};
        Assert(Count(Bubble(0))==0,"ignore initial selected message");
        int delivered=0;
        for(int i=1;i<=8;i++) {
            delivered+=Count(Bubble(i));
            delivered+=Count(Bubble(i));
        }
        Assert(delivered==8,"selected tray chat repeats with no unread badge");
        Assert(Count(Bubble(30))==0,"do not replay a rebuilt chat pane");
        var mine=Bubble(31);mine.Incoming=false;
        Assert(Count(mine)==0,"outgoing bubble never counts as a repeated arrival");
        c.Reset();
        Count(Test("1"));
        Assert(Count(Test("","2条未读"))==0 && Count(Test("1","2条未读"))==1,
            "temporary empty preview does not consume a new unread count");
        var reply=new Session{Draft="hello",Busy=true};
        Assert(!reply.CanSubmit,"no concurrent submit");
        reply.Complete("hello",Delivery.Failed("offline"));
        Assert(reply.CanSubmit && reply.Draft=="hello" && reply.Lines.Count==0,"keep draft after rejection");
        reply.Complete("hello",Delivery.Unconfirmed);
        Assert(!reply.CanSubmit && reply.Blocked && reply.Draft=="hello" && reply.Lines.Count==0,"block uncertain send");
        reply.Draft="different";
        Assert(reply.CanSubmit,"allow different text");
        reply.Draft=" hello ";
        Assert(!reply.CanSubmit,"editing and restoring text cannot bypass guard");
        reply.Draft="different";reply.Complete("different",Delivery.Accepted);
        Assert(reply.Draft=="" && reply.Lines.Count==1 && reply.Lines[0].Mine,"confirmed send clears draft once");
        var friend=new Row{Account=1111,Peer=2222,Name="same"};
        var group=new Row{Account=1111,Peer=2222,Name="same",Group=true};
        Assert(friend.Key!=group.Key && friend.Matches(new HashSet<string>{"2222"}) &&
            !friend.Matches(new HashSet<string>{"1111"}),"numeric routing separates groups and friends");
        group.Group=false;group.Account=3333;
        Assert(friend.Key!=group.Key,"separate local accounts");
        int reads=0;
        var delayed=QQ.VerifySubmission(()=>true,()=>{
            reads++;
            if(reads==1)throw new System.Windows.Automation.ElementNotAvailableException();
            if(reads==2)throw new InvalidOperationException();
            return reads==4;
        },()=>{});
        Assert(delayed==Delivery.Accepted && reads==4,"verify after editor replacement and delayed outgoing bubble");
        reads=0;
        Assert(QQ.VerifySubmission(()=>true,()=>{reads++;return false;},()=>{})==Delivery.Unconfirmed &&
            reads==15,"missing outgoing evidence stays unconfirmed");
        reads=0;
        Assert(QQ.VerifySubmission(()=>false,()=>{reads++;return true;},()=>{})==Delivery.Unconfirmed &&
            reads==0,"stop verification if window changes");
        bool sourceOk=true;
        Assert(QQ.VerifySubmission(()=>sourceOk,()=>{sourceOk=false;return true;},()=>{})==Delivery.Unconfirmed,
            "reject source change during verification");
        if(offline)return 0;
        var snapshots=QQ.Scan(null).Rows;
        Assert(snapshots.All(row=>row.Element==null && !string.IsNullOrEmpty(row.Id)),
            "polling keeps identity without live UI automation controls");
        Console.WriteLine("QQ readable rows = "+snapshots.Count);
        return 0;
    }
}
}
