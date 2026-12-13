using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Forms=System.Windows.Forms;
using System.Reflection;
using Microsoft.Win32;

namespace Sideband {
internal sealed class Delivery {
    public readonly string Error;
    Delivery(string error){Error=error;}
    public static readonly Delivery Accepted=new Delivery("");
    public static readonly Delivery Unconfirmed=new Delivery("发送结果未知，已保留草稿并锁定本轮相同内容。请先核对 QQ。");
    public static Delivery Failed(string cause)=>new Delivery(cause);
}
internal sealed class Session {
    public Row Row;
    public bool Demo, Busy;
    public int Pending, Unavailable;
    public string Draft="", Error="";
    readonly HashSet<string> uncertain=new HashSet<string>();
    static string Fingerprint(string text) {
        using(var sha=System.Security.Cryptography.SHA256.Create())
            return Convert.ToBase64String(sha.ComputeHash(System.Text.Encoding.UTF8.GetBytes(text.Trim())));
    }
    public bool CanSubmit=>!Busy && !string.IsNullOrWhiteSpace(Draft) && !Blocked;
    public bool Blocked=>uncertain.Count!=0 && uncertain.Contains(Fingerprint(Draft));
    public void Complete(string text,Delivery outcome) {
        Busy=false;
        Error=outcome.Error;
        if(outcome==Delivery.Accepted){Add(text,true);Draft="";}
        if(outcome==Delivery.Unconfirmed)uncertain.Add(Fingerprint(text));
        Touch();
    }
    public DateTime Activity=DateTime.UtcNow;
    public readonly List<Tuple<string,bool>> Lines=new List<Tuple<string,bool>>();
    public void Add(string text,bool mine=false) {
        Lines.Add(Tuple.Create(text,mine));
        if(Lines.Count>30) Lines.RemoveAt(0);
        Touch();
    }
    public void Touch() {Activity=DateTime.UtcNow;}
    public double Left => 60-(DateTime.UtcNow-Activity).TotalSeconds;
    public bool Keep => Busy||Draft.Length>0;
    public bool Expired => !Keep && Left<=0;
}

internal sealed partial class App {
    const string DemoKey="0/弥生";
    static readonly string Config=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"QQ-Sideband","include.txt");
    static readonly string TransparencyFile=Path.Combine(Path.GetDirectoryName(Config),"transparency.txt");
    const int MaxTransparency=90;
    int savedTransparency;
    Brush backdropFill;
    readonly Dictionary<string,Session> sessions=new Dictionary<string,Session>();
    readonly Changes changes=new Changes();
    HashSet<string> names=new HashSet<string>();
    Forms.NotifyIcon icon;
    Window window,options;
    TextBox input;
    Session active;
    TextBlock stateLabel;
    bool rendering,scanning,stopped,locked;
    string state="正在查找 QQ 主窗口…";
    DateTime lastScan;
    T Get<T>(string key) where T:class => (T)window.FindName(key);
    Button Btn(string name) => Get<Button>(name);
    TextBlock Text(string name) => Get<TextBlock>(name);
    static class Palette {
        internal static readonly Dictionary<string,Brush> Brushes=new Dictionary<string,Brush>();
    }
    static Brush Color(string hex) {
        // All colors are fixed theme constants, used repeatedly during animation.
        if(!Palette.Brushes.TryGetValue(hex,out var brush)) {
            brush=(Brush)new BrushConverter().ConvertFromString(hex);
            brush.Freeze();
            Palette.Brushes.Add(hex,brush);
        }
        return brush;
    }
    [STAThread] static int Main(string[] args) {
        if(args.Contains("--check")) {try {return Tests.Run();} catch(Exception ex){Console.WriteLine(ex.GetType().FullName+" "+ex.Message);return 1;}}
        bool preview=args.Contains("--render")||args.Contains("--test-ui");
        using(var mutex=new Mutex(true,@"Local\QQ-Sideband-"+(preview?"preview":"tray"),out bool first)){
            if(!first) {
                if(!preview && EventWaitHandle.TryOpenExisting(@"Local\QQ-Sideband-Show",out var signal))
                    using(signal)signal.Set();
                return 0;
            }
            // A small, mostly hidden translucent panel does not need a persistent GPU context.
            RenderOptions.ProcessRenderMode=System.Windows.Interop.RenderMode.SoftwareOnly;
            var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
            var hud=new App();
            hud.Init();
            if(args.Contains("--test-ui")) {hud.CheckUI();return 0;}
            if(preview) {hud.Render();return 0;}
            using(var wake=new EventWaitHandle(false,EventResetMode.AutoReset,@"Local\QQ-Sideband-Show")){
                hud.Start(wake);
                app.Run();
            }
        }
        return 0;
    }
    void Init() {
        using(var stream=Assembly.GetExecutingAssembly().GetManifestResourceStream("Panel.xaml"))
            window=(Window)XamlReader.Load(stream);
        input=Get<TextBox>("Input");
        var backdrop=Get<System.Windows.Shapes.Path>("Backdrop");
        backdropFill=backdrop.Fill.Clone();
        backdrop.Fill=backdropFill;
        InitMotion();
        Btn("Dismiss").Click+=(s,e)=>End(active,true);
        Btn("Settings").Click+=(s,e)=>Options();
        Btn("Next").Click+=(s,e)=>Cycle();
        var scroll=Get<ScrollViewer>("Scroll");
        scroll.ScrollChanged+=(s,e)=>UpdateScrollNav();
        Btn("Earlier").Click+=(s,e)=>scroll.PageUp();
        Btn("Later").Click+=(s,e)=>scroll.PageDown();
        Btn("Send").Click+=async(s,e)=>{input.Focus();await Send();};
        bool composing=false;
        TextCompositionManager.AddPreviewTextInputStartHandler(input,(s,e)=>composing=true);
        input.AddHandler(TextCompositionManager.PreviewTextInputEvent,
            new TextCompositionEventHandler((s,e)=>composing=false),true);
        input.LostKeyboardFocus+=(s,e)=>composing=false;
        input.PreviewKeyDown+=async(s,e)=>{
            if(!SendKey(e.Key,Keyboard.Modifiers,composing))return;
            e.Handled=true;
            if(!e.IsRepeat)await Send();
        };
        window.PreviewKeyDown+=(s,e)=>{
            active?.Touch();
            if(composing || e.Key==Key.ImeProcessed)return;
            if(e.Key==Key.Escape && active!=null&&!active.Busy){e.Handled=true;End(active,true);}
        };
        window.PreviewMouseDown+=(s,e)=>active?.Touch();
        window.PreviewMouseWheel+=(s,e)=>active?.Touch();
        window.Closing+=(s,e)=>{if(!stopped){e.Cancel=true;End(active,true);}};
        input.TextChanged+=(s,e)=>{
            if(rendering||active==null)return;
            active.Draft=input.Text;
            active.Touch();
            Text("Hint").Visibility=input.Text.Length==0?Visibility.Visible:Visibility.Hidden;
            Btn("Send").IsEnabled=active.CanSubmit;
            if(!active.Busy) {
                active.Error=active.Blocked?Delivery.Unconfirmed.Error:"";
                Text("Notice").Text=active.Error;
                Text("Notice").Visibility=active.Error==""?Visibility.Collapsed:Visibility.Visible;
            }
            Countdown();
        };
        window.SizeChanged+=(s,e)=>Position();
        Get<Grid>("Header").MouseLeftButtonDown+=DragPanel;
        Get<Grid>("Identity").MouseLeftButtonDown+=DragPanel;
    }
    void Start(EventWaitHandle wake) {
        anchor=ReadPosition(PositionFile);
        SystemEvents.DisplaySettingsChanged+=(s,e)=>window.Dispatcher.BeginInvoke(new Action(Position));
        savedTransparency=ReadTransparency(TransparencyFile);
        ApplyTransparency(savedTransparency);
        try {if(File.Exists(Config)) names=Parse(File.ReadAllText(Config));LoadBridge();}
        catch { MessageBox.Show("无法读取侧边栏配置，请检查本机设置和文件权限。");Application.Current.Shutdown();return; }
        var menu=new Forms.ContextMenuStrip();
        var status=menu.Items.Add(state);status.Enabled=false;
        menu.Opening+=(s,e)=>status.Text=state;
        menu.Items.Add("预览侧边窗",null,(s,e)=>Demo());
        menu.Items.Add("侧边栏设置",null,(s,e)=>Options());
        var pause=menu.Items.Add("暂停监听") as Forms.ToolStripMenuItem;
        pause.CheckOnClick=true;
        pause.CheckedChanged+=(s,e)=>{
            paused=pause.Checked;epoch++;
            state=paused?"已暂停":"正在连接…";
            if(paused)Clear();
            changes.Reset();
            ConnectBridge();
        };
        menu.Items.Add("退出",null,(s,e)=>{
            if(sessions.Values.Any(x=>x.Busy))return;
            stopped=true;epoch++;bridge?.Dispose();icon.Visible=false;icon.Dispose();Application.Current.Shutdown();
        });
        icon=new Forms.NotifyIcon{Icon=System.Drawing.Icon.ExtractAssociatedIcon(Assembly.GetExecutingAssembly().Location),
            Text="QQ Sideband",Visible=true,ContextMenuStrip=menu};
        icon.DoubleClick+=(s,e)=>Options();
        SystemEvents.SessionSwitch+=(s,e)=>window.Dispatcher.BeginInvoke(new Action(()=>{
            if(e.Reason==SessionSwitchReason.SessionLock){locked=true;epoch++;Clear();changes.Reset();ConnectBridge();}
            if(e.Reason==SessionSwitchReason.SessionUnlock){locked=false;epoch++;ConnectBridge();}
        }));
        var tick=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(250)};
        tick.Tick+=(s,e)=>{
            if(locked)return;
            if(wake.WaitOne(0))Options();
            if(sessions.Count!=0) {
                foreach(var session in sessions.Values.Where(x=>x.Expired).ToList())End(session,true);
                Countdown();
            }
            if(stateLabel!=null && stateLabel.Text!=state)stateLabel.Text=state;
            if(PollDue(DateTime.UtcNow))Scan();
        };
        tick.Start();
        window.Dispatcher.BeginInvoke(new Action(ConnectBridge));
        Demo();
    }
    bool paused;
    int epoch;
    // Sending is serialized separately. A slow reply must not suspend other conversations.
    bool PollDue(DateTime now) => !locked && !stopped && !useBridge && !paused && !scanning &&
        (now-lastScan).TotalMilliseconds >= (sessions.Count>1 || active?.Busy==true ? 450 : 900);
    async void Scan() {
        scanning=true;
        lastScan=DateTime.UtcNow;
        int token=epoch;
        bool minimized=false;
        try {
            var rows=await Task.Run(()=>{
                var all=new List<Row>();
                foreach(var handle in QQ.Windows()) {
                    minimized|=QQ.IsMinimized(handle);
                    try {all.AddRange(QQ.Read(handle,snapshot:true));}
                    catch(System.Windows.Automation.ElementNotAvailableException) { }
                }
                return all;
            });
            if(token!=epoch||stopped)return;
            state=minimized && !rows.Any(r=>r.InTray) ? "QQ 已最小化，请恢复后点 × 收到托盘" :
                rows.Count>0 ? (rows.Any(r=>r.InTray)?"托盘监听":"窗口监听")+$" · {rows.Count} 个会话" :
                "未读到列表，请展开 QQ 消息页";
            string tooltip="Sideband · "+state;
            if(icon.Text!=tooltip)icon.Text=tooltip;
            ProcessRows(rows);
        } catch {state="QQ 界面暂不可用，正在重试";}
        finally { scanning=false; }
    }
    void ProcessRows(List<Row> rows) {
        foreach(var row in changes.Update(rows).AsEnumerable().Reverse()) {
            if(!row.Matches(names))continue;
            // The list can show our own new text before the outgoing bubble appears.
            if(row.Selected && string.IsNullOrEmpty(row.Badge) &&
                sessions.TryGetValue(row.Key,out var target) && target.Busy &&
                target.Draft.Trim()==row.Preview)continue;
            Receive(row);
        }
    }
    void Demo() {
        if(locked)return;
        if(sessions.TryGetValue(DemoKey,out var existing)) {
            existing.Touch();Select(existing);
            if(!existing.Keep && SystemParameters.ClientAreaAnimation)StartMotion(true);
            return;
        }
        Receive(new Row{Name="弥生",Preview="我到天台了。\n你那边能看到今晚的流星雨吗？"},true);
    }
    void Receive(Row row,bool demo=false) {
        if(closingMotion)StopMotion();
        if(!demo && active?.Demo==true && !active.Keep) End(active);
        if(!sessions.TryGetValue(row.Key,out var s))sessions[row.Key]=s=new Session{Demo=demo};
        row.Element=null;
        s.Row=row;
        s.Unavailable+=row.Unavailable;
        s.Add(row.Preview);
        if(active==null||s==active||demo||(!active.Keep&&!input.IsKeyboardFocused&&!window.IsMouseOver)) Select(s,true);
        else {s.Pending+=1+row.Unavailable;Tabs();}
    }
    void Cycle(){
        var list=sessions.Values.ToList();
        if(list.Count>1)Select(list[(list.IndexOf(active)+1)%list.Count]);
    }
    void End(Session s,bool animate=false) {
        if(s==null||s.Busy)return;
        sessions.Remove(s.Row.Key);
        s.Lines.Clear();s.Draft="";s.Row.Preview="";
        if(s!=active){Tabs();return;}
        active=null;
        if(sessions.Count>0)Select(sessions.Values.First());
        else if(animate && window.IsVisible && SystemParameters.ClientAreaAnimation)StartClose();
        else {window.Hide();ResetPanel();}
    }
    void Clear(){sessions.Clear();active=null;window.Hide();ResetPanel();}
    void ResetPanel() {
        StopMotion();
        input.Clear();Get<StackPanel>("Feed").Children.Clear();
        Text("Contact").Text="";Text("Contact").ToolTip=null;Text("Notice").Text="";
    }
    void Tabs() {
        var b=Btn("Next");
        b.Visibility=sessions.Count>1?Visibility.Visible:Visibility.Collapsed;
        int pending=sessions.Values.Sum(x=>x.Pending);
        b.Content=pending>0?$"{sessions.Count} 会话 · {pending} 未读  ›":sessions.Count+" 个会话  ›";
        b.Foreground=Color(pending>0?"#60FAFF":"#8BB5C1");
    }
    void UpdateScrollNav() {
        var scroll=Get<ScrollViewer>("Scroll");
        bool overflow=scroll.ScrollableHeight>0.5;
        int missing=active?.Unavailable??0;
        var nav=Get<Grid>("ScrollNav");
        nav.Visibility=active!=null && (overflow || missing>0)?Visibility.Visible:Visibility.Collapsed;
        if(nav.Visibility!=Visibility.Visible)return;
        Btn("Earlier").IsEnabled=scroll.VerticalOffset>0.5;
        Btn("Later").IsEnabled=scroll.VerticalOffset<scroll.ScrollableHeight-0.5;
        Text("MessageCount").Text=missing==0?$"共 {active.Lines.Count} 条":
            $"已显示 {active.Lines.Count} 条 · 另 {missing} 条请看 QQ";
    }
    void Select(Session s,bool incoming=false) {
        if(locked||s==null)return;
        bool opening=!window.IsVisible;
        bool animate=SystemParameters.ClientAreaAnimation && (opening||incoming);
        bool continuing=openingMotion && incoming && active==s;
        if(!continuing)StopMotion();
        bool switched=active!=s;
        active=s;s.Pending=0;
        rendering=true;
        Text("Contact").Text=s.Row.Name;Text("Contact").ToolTip=s.Row.Name;
        Text("Caption").Text=s.Demo?"QQ  模拟消息":"QQ  新消息";
        Text("Channel").Text=s.Demo?"SIDEBAND   /   DEMO":s.Row.Peer>0?
            (s.Row.Group?"GROUP   /   ":"QQ   /   ")+s.Row.Peer : s.Row.InTray?"SIDEBAND   /   TRAY":"SIDEBAND   /   QQ";
        Text("Clock").Text=DateTime.Now.ToString("HH:mm");
        Text("Foot").Text=s.Demo?"本地演示 · Enter 模拟发送":"Enter 发送 · QQ 后台回复";
        Text("Notice").Text=s.Error;
        Text("Notice").Visibility=s.Error==""?Visibility.Collapsed:Visibility.Visible;
        Text("SendLabel").Text=s.Busy?"核对中":"发送";
        Btn("Dismiss").IsEnabled=Btn("Next").IsEnabled=!s.Busy;
        input.IsReadOnly=s.Busy;
        if(input.Text!=s.Draft){input.Text=s.Draft;input.CaretIndex=input.Text.Length;}
        Text("Hint").Visibility=s.Draft.Length==0?Visibility.Visible:Visibility.Hidden;
        Btn("Send").IsEnabled=s.CanSubmit;
        Tabs();Countdown();
        var scroll=Get<ScrollViewer>("Scroll");
        bool reviewing=!switched && incoming && scroll.VerticalOffset<scroll.ScrollableHeight-1;
        var feed=Get<StackPanel>("Feed");feed.Children.Clear();
        foreach(var line in s.Lines) {
            bool me=line.Item2;
            var accent=Color(me?"#FF6778":"#57F2FF");
            var txt=new TextBlock{Text=line.Item1,TextWrapping=TextWrapping.Wrap,FontSize=16,
                LineHeight=25,LineStackingStrategy=LineStackingStrategy.BlockLineHeight,Foreground=Color(me?"#FFB1B8":"#93FAFF")};
            feed.Children.Add(new Border{Child=txt,BorderThickness=new Thickness(me?0:2,0,me?2:0,0),
                BorderBrush=accent,Padding=new Thickness(12,7,12,8),Background=Color(me?"#291C29":"#0D222E"),
                Margin=new Thickness(me?34:0,0,me?0:16,7),HorizontalAlignment=me?HorizontalAlignment.Right:HorizontalAlignment.Left});
        }
        if(!reviewing)scroll.ScrollToEnd();
        UpdateScrollNav();
        rendering=false;
        if(opening) {
            if(animate)Get<Grid>("Surface").Opacity=0;
            Position();window.Show();
        } else if(switched)Keyboard.ClearFocus();
        if(animate) {
            window.UpdateLayout();
            if(continuing)MotionFrame(motionWatch.Elapsed.TotalMilliseconds);
            else StartMotion(opening||s.Demo);
        }
    }
    void Countdown(){
        if(active==null)return;
        double n=active.Keep?60:Math.Max(0,Math.Min(60,active.Left));
        Get<Border>("Progress").Width=380*n/60;
        Text("Counter").Text=active.Keep?"暂停清空":Math.Ceiling(n)+" 秒后清空";
    }
    static bool SendKey(Key key,ModifierKeys modifiers,bool composing) =>
        !composing && key==Key.Enter && (modifiers==ModifierKeys.None || modifiers==ModifierKeys.Control);
    async Task Send() {
        var s=active;
        if(s==null||!s.CanSubmit||sessions.Values.Any(x=>x.Busy))return;
        string text=s.Draft.Trim();
        if(!QQ.ValidText(text)){s.Error="仅支持 1 至 500 字单行文字。";Select(s);return;}
        s.Error="";s.Busy=true;Select(s);
        var recipient=s.Row;
        var sidebar=new System.Windows.Interop.WindowInteropHelper(window).Handle;
        Delivery result;
        try {
            if(s.Demo)result=Delivery.Accepted;
            else if(recipient.Peer>0)result=bridge==null?Delivery.Failed("本机接口未连接。"):await bridge.Send(recipient,text);
            else result=await Task.Run(()=>QQ.Reply(recipient,text,sidebar));
        } catch {result=Delivery.Unconfirmed;}
        if(!sessions.ContainsValue(s))return;
        s.Complete(text,result);if(s==active)Select(s);
    }
    static HashSet<string> Parse(string text) => new HashSet<string>(text.Split('\n').Select(x=>x.Trim()).Where(x=>x!=""),StringComparer.Ordinal);
    static int ReadTransparency(string path) {
        try {
            if(File.Exists(path) && int.TryParse(File.ReadAllText(path),out int n) &&
                n>=0 && n<=MaxTransparency) return n;
        } catch(IOException) { }
          catch(UnauthorizedAccessException) { }
        return 0;
    }
    void ApplyTransparency(int value) {
        // Keep the outline, controls and animated overlay independent of the backdrop.
        backdropFill.Opacity=1.0-value/100.0;
    }
    Slider AddTransparency(StackPanel panel) {
        var heading=new Grid();
        heading.Children.Add(new TextBlock{Text="背景透明度",FontSize=16,FontWeight=FontWeights.Bold});
        var percent=new TextBlock{Text=savedTransparency+"%",Foreground=Color("#60FAFF"),
            FontFamily=new FontFamily("Consolas"),FontSize=18,HorizontalAlignment=HorizontalAlignment.Right};
        heading.Children.Add(percent);
        panel.Children.Add(heading);
        var slider=new Slider{Minimum=0,Maximum=MaxTransparency,Value=savedTransparency,TickFrequency=1,
            SmallChange=1,LargeChange=10,IsSnapToTickEnabled=true,IsMoveToPointEnabled=true,
            Margin=new Thickness(0,10,0,4),Height=24,VerticalAlignment=VerticalAlignment.Center};
        System.Windows.Automation.AutomationProperties.SetName(slider,"背景透明度");
        slider.ValueChanged+=(s,e)=>{
            int level=(int)Math.Round(e.NewValue);
            percent.Text=level+"%";
            ApplyTransparency(level);
            if(active==null)Demo();
            if(active?.Demo==true)active.Touch();
        };
        panel.Children.Add(slider);
        var ends=new Grid{Margin=new Thickness(0,0,0,18)};
        ends.Children.Add(new TextBlock{Text="0% · 原始效果",Foreground=Color("#A2C2CE")});
        ends.Children.Add(new TextBlock{Text=MaxTransparency+"% · 更透明",HorizontalAlignment=HorizontalAlignment.Right,Foreground=Color("#A2C2CE")});
        panel.Children.Add(ends);
        return slider;
    }
    void Options(){
        if(options!=null){options.Activate();return;}
        var panel=new StackPanel{Margin=new Thickness(24)};
        options=new Window{Title="Sideband   /   侧边栏设置",Width=424,SizeToContent=SizeToContent.Height,ResizeMode=ResizeMode.NoResize,
            WindowStartupLocation=WindowStartupLocation.CenterScreen,Background=Color("#0B1621"),Foreground=Color("#D0F7FD"),
            Topmost=true,FontFamily=new FontFamily("Microsoft YaHei UI"),MaxHeight=SystemParameters.WorkArea.Height-12,
            Content=new ScrollViewer{Content=panel,VerticalScrollBarVisibility=ScrollBarVisibility.Auto}};
        stateLabel=new TextBlock{Text=state,FontSize=17,Foreground=Color("#60FAFF")};
        panel.Children.Add(stateLabel);
        panel.Children.Add(new TextBlock{Text="原版 QQ 请停在消息页，点 × 收到托盘。显示“托盘监听”表示可读取列表。最小化可能暂停更新。",TextWrapping=TextWrapping.Wrap,LineHeight=21,Margin=new Thickness(0,10,0,18)});
        var saveBridge=AddBridgeSettings(panel);
        var slider=AddTransparency(panel);
        var placement=new DockPanel{Margin=new Thickness(0,0,0,18)};
        var reset=new Button{Content="恢复默认位置",Padding=new Thickness(10,6,10,6),
            Background=Color("#173842"),Foreground=Color("#60FAFF"),BorderThickness=new Thickness(0),Cursor=Cursors.Hand};
        reset.Click+=(a,b)=>{RememberPosition(null);if(active==null)Demo();};
        DockPanel.SetDock(reset,Dock.Right);
        placement.Children.Add(reset);
        placement.Children.Add(new TextBlock{Text="拖动标题或头像，松开自动保存",VerticalAlignment=VerticalAlignment.Center});
        panel.Children.Add(placement);
        panel.Children.Add(new TextBlock{Text="显示哪些会话",FontSize=16,FontWeight=FontWeights.Bold});
        panel.Children.Add(new TextBlock{Text="留空接收全部。每行填一个会话名。本机接口模式也可填 QQ 号或群号。",TextWrapping=TextWrapping.Wrap,LineHeight=21,Margin=new Thickness(0,8,0,10)});
        var box=new TextBox{Text=string.Join(Environment.NewLine,names),AcceptsReturn=true,Height=145,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,
            Padding=new Thickness(10),Background=Color("#112B36"),Foreground=Brushes.White,CaretBrush=Brushes.Cyan,FontSize=14,BorderBrush=Color("#3C7780")};
        panel.Children.Add(box);
        panel.Children.Add(new TextBlock{Text="设置仅保存在本机。侧边窗关闭或闲置 60 秒会清空本轮消息，有草稿时暂停计时。",TextWrapping=TextWrapping.Wrap,LineHeight=21,Margin=new Thickness(0,10,0,16)});
        var buttons=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right};
        var demo=new Button{Content="模拟来信",Width=98,Height=35,Background=Color("#173842"),Foreground=Brushes.White,BorderThickness=new Thickness(0)};
        demo.Click+=(a,b)=>Demo();
        var save=new Button{Content="保存设置",Width=98,Height=35,Margin=new Thickness(10,0,0,0),Background=Color("#60FAFF"),BorderThickness=new Thickness(0)};
        save.Click+=(a,b)=>{
            try {
                var next=Parse(box.Text);
                Directory.CreateDirectory(Path.GetDirectoryName(Config));
                if(!saveBridge())return;
                int level=(int)Math.Round(slider.Value);
                if(!names.SetEquals(next))File.WriteAllLines(Config,next);
                if(level!=savedTransparency)File.WriteAllText(TransparencyFile,level.ToString());
                savedTransparency=level;
                names=next;
                foreach(var s in sessions.Values.Where(x=>!x.Demo&&!x.Row.Matches(names)).ToList())End(s);
                options.Close();
            }catch{MessageBox.Show("无法保存设置，请检查文件权限。");}
        };
        buttons.Children.Add(demo);buttons.Children.Add(save);panel.Children.Add(buttons);
        options.Closed+=(a,b)=>{ApplyTransparency(savedTransparency);options=null;stateLabel=null;};options.Show();options.Activate();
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
        Verify(active.Lines.Count==2 && active.Lines.Last().Item2 && input.Text=="","local button reply");
        input.Text="本地回车测试";
        var enter=new KeyEventArgs(Keyboard.PrimaryDevice,PresentationSource.FromVisual(input),Environment.TickCount,Key.Enter)
            {RoutedEvent=Keyboard.PreviewKeyDownEvent};
        input.RaiseEvent(enter);
        Verify(enter.Handled && active.Lines.Count==3 && active.Lines.Last().Item1=="本地回车测试" &&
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
        var label=(TextBlock)((Border)feed.Children[0]).Child;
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
        Demo();
        StopMotion();
        active.Add("看得到，等我两分钟。",true);
        active.Add("好，我在霓虹灯牌旁边等你。");
        active.Draft="马上到！";Select(active);
        Text("Clock").Text="22:07";
        window.UpdateLayout();
        var bmp=new RenderTargetBitmap((int)window.ActualWidth*2,(int)Math.Ceiling(window.ActualHeight)*2,192,192,PixelFormats.Pbgra32);
        bmp.Render(window);
        var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(bmp));
        using(var file=File.Create("preview.png"))encoder.Save(file);
        window.Hide();
    }
}
}
