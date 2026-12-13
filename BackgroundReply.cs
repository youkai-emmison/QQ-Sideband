using System;
using System.Linq;
using System.Threading;
using System.Runtime.InteropServices;
using System.Windows.Automation;
using E=System.Windows.Automation.AutomationElement;

namespace Sideband {
internal static partial class QQ {
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern bool LockSetForegroundWindow(uint mode);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll",EntryPoint="IsIconic")] internal static extern bool IsMinimized(IntPtr h);
    [DllImport("user32.dll")] static extern bool ScreenToClient(IntPtr h,ref Point p);
    [DllImport("user32.dll")] static extern bool GetClientRect(IntPtr h,out Rect rect);
    [DllImport("user32.dll",EntryPoint="SendMessageTimeoutW")]
    static extern IntPtr Dispatch(IntPtr h,uint message,IntPtr wParam,IntPtr lParam,uint flags,uint timeout,out IntPtr result);
    [StructLayout(LayoutKind.Sequential)] struct Point { public int X,Y; }
    [StructLayout(LayoutKind.Sequential)] struct Rect { public int Left,Top,Right,Bottom; }
    const uint Activate=6, SetFocusMessage=7, KillFocusMessage=8, NonClientActivate=0x86,
        KeyDown=0x100, KeyUp=0x101, Character=0x102, Move=0x200, LeftDown=0x201, LeftUp=0x202;
    const int Packet=0xE7;

    // Address the QQ client only. Do not move the cursor, change the system focus,
    // restore a window or use the clipboard.
    sealed class Client : IDisposable {
        readonly IntPtr handle,owner;
        readonly int pid;
        readonly bool visible;
        bool active;
        public Client(IntPtr h,IntPtr sidebar) {
            handle=h;
            owner=sidebar;
            GetWindowThreadProcessId(h,out pid);
            visible=IsWindowVisible(h);
            Require(pid!=0 && (Windows().Contains(h) || Windows(alternate:true).Contains(h)),"原来的 QQ 窗口已关闭。");
            // A minimized Chromium client can restore itself on WM_ACTIVATE.
            Require(!IsMinimized(h),"QQ 已最小化，请恢复后点 × 收到托盘。");
        }
        public bool SameSource {
            get {
                GetWindowThreadProcessId(handle,out int current);
                return current==pid && visible==IsWindowVisible(handle) && !IsMinimized(handle);
            }
        }
        public void Check() {
            Require(owner!=IntPtr.Zero && GetForegroundWindow()==owner,"侧边栏失去焦点，已停止。");
            Require(SameSource && GetForegroundWindow()!=handle,"QQ 窗口状态变化，已停止。");
        }
        // Reserve foreground focus only during short, window-directed input bursts.
        void Guard(Action action) {
            Check();
            Require(LockSetForegroundWindow(1),"无法保留侧边栏焦点，已停止。");
            try {action();} finally {LockSetForegroundWindow(2);}
        }
        void Message(uint type,int key=0,int data=0) {
            Check();
            // SMTO_ABORTIFHUNG | SMTO_ERRORONEXIT
            Require(Dispatch(handle,type,(IntPtr)key,(IntPtr)data,0x22,600,out _)!=IntPtr.Zero,
                "QQ 没有响应，请检查草稿。");
        }
        public void Begin() {
            Guard(()=>{
                active=true;
                // After closing to tray QQ can keep its internal focus on the title-bar
                // close button. WM_SETFOCUS alone does not reactivate the web editor.
                // Notify the non-minimized client while the sidebar owns the foreground.
                Message(NonClientActivate,1);
                Message(Activate,1);
                Message(SetFocusMessage);
            });
            if(!visible)Thread.Sleep(120);
            Check();
        }
        public void EndInput() {
            if(!active)return;
            active=false;
            foreach(uint msg in new[]{KillFocusMessage,Activate,NonClientActivate}) {
                if(!SameSource || GetForegroundWindow()==handle)break;
                Dispatch(handle,msg,IntPtr.Zero,IntPtr.Zero,0x22,250,out _);
            }
        }
        public void Dispose() => EndInput();
        // A hidden renderer can accept text but ignore window-relative clicks.
        // Invoke the exact validated control. Never fall back after issuing Invoke.
        public void ActivateControl(E item,string expected,Action commit=null) {
            var info=item.Current;
            Require(info.ProcessId==pid && info.IsEnabled && Has(item,expected),
                "后台控件已变化，已停止。");
            if(visible || !item.TryGetCurrentPattern(InvokePattern.Pattern,out var action)) {
                Click(item,commit);
                return;
            }
            Guard(()=>{
                commit?.Invoke();
                ((InvokePattern)action).Invoke();
            });
            Check();
        }
        public void Click(E item,Action commit=null) {
            var info=item.Current;
            var r=info.BoundingRectangle;
            Require(info.ProcessId==pid && info.IsEnabled && !r.IsEmpty && r.Width>2 && r.Height>2,
                "后台控件不可用，请检查 QQ 会话。");
            var p=new Point{X=(int)(r.X+r.Width/2),Y=(int)(r.Y+r.Height/2)};
            Require(ScreenToClient(handle,ref p) && GetClientRect(handle,out var area) &&
                    p.X>=0 && p.Y>=0 && p.X<area.Right && p.Y<area.Bottom && p.X<=32767 && p.Y<=32767,
                    "QQ 未提供可用的后台控件位置。");
            int at=p.X | (p.Y<<16);
            Guard(()=>{
                Message(Move,0,at);
                Check();
                commit?.Invoke();
                Message(LeftDown,1,at);
                Message(LeftUp,0,at);
            });
        }
        public void Type(string text) {
            foreach(char c in text) {
                Message(KeyDown,Packet,1);
                Message(Character,c,1);
                Message(KeyUp,Packet,unchecked((int)0xc0000001));
            }
        }
    }

    // Keep only the tail ID across the submit. Do not collect chat history.
    static E[] Bubbles(IntPtr window) {
        var cache=new CacheRequest();
        cache.Add(E.ClassNameProperty);
        cache.Add(E.RuntimeIdProperty);
        using(cache.Activate()){
            return E.FromHandle(window).FindAll(TreeScope.Descendants,
                new PropertyCondition(E.ControlTypeProperty,ControlType.Group)).Cast<E>()
                .Where(x=>Has(x,"msg-content-container")).ToArray();
        }
    }
    static string BubbleId(E bubble) => string.Join(".",(int[])bubble.GetCachedPropertyValue(E.RuntimeIdProperty));

    // Only a new self bubble can acknowledge the draft. If the conversation list
    // item was rebuilt we also require continuity of the actual message pane.
    internal static string ReplyId(string tail,string[] ids,bool sameRow,bool previewChangedToDraft,
                                   Func<int,bool> mine,Func<int,string> body,string text) {
        if(ids.Length==0)return null;
        int anchor=tail==null?-1:Array.LastIndexOf(ids,tail);
        int last=ids.Length-1;
        if(anchor<0) {
            // Empty or completely rebuilt pane: require independent evidence.
            return sameRow && previewChangedToDraft && mine(last) && body(last)==text ? ids[last] : null;
        }
        for(int i=last;i>anchor;i--) {
            if(!mine(i))continue;
            var value=body(i);
            if(value==text || (string.IsNullOrEmpty(value) && i==last && previewChangedToDraft))return ids[i];
        }
        return null;
    }

    internal static bool ValidText(string text) => !string.IsNullOrWhiteSpace(text) && text.Length<=500 &&
        !text.Any(c=>char.IsControl(c)||c=='\u2028'||c=='\u2029');

    // After submission focus may move and QQ may replace the editor. Only read
    // freshly resolved controls. No keystrokes, clicks or resubmission here.
    static string SubmissionId(Row row,string text,string tail,string oldPreview) {
        var updated=Read(row.Window).SingleOrDefault(x=>x.Name==row.Name);
        if(updated==null || !updated.Selected)return null;
        var bubbles=Bubbles(row.Window);
        var id=ReplyId(tail,bubbles.Select(BubbleId).ToArray(),updated.Id==row.Id,
            oldPreview!=text && updated.Preview==text,
            i=>Has(bubbles[i],"container--self"),i=>EditorText(bubbles[i]),text);
        if(id==null)return null;
        // Recheck the exact current row, title and editor. QQ may already have
        // removed or replaced the send button when it cleared the field.
        var editor=Controls(updated,requireSend:false)[0];
        return Has(editor,"is-empty") && string.IsNullOrWhiteSpace(EditorText(editor)) ? id : null;
    }
    internal static Delivery VerifySubmission(Func<bool> sameSource,Func<bool> matches,
                                               Action wait) {
        for(int i=0;i<15;i++) {
            wait();
            if(!sameSource())break;
            try {
                if(matches() && sameSource())return Delivery.Accepted;
            } catch(ElementNotAvailableException) { }
              catch(COMException) { }
              catch(InvalidOperationException) { }
        }
        return Delivery.Unconfirmed;
    }
    public static Delivery Reply(Row row,string text,IntPtr sidebar) {
        bool attempted=false;
        try {
            Require(ValidText(text),"仅支持 1 至 500 字单行文字。");
            using(var client=new Client(row.Window,sidebar)) {
                client.Check();
                client.Begin();
                var target=Target(row);
                if(!target.Selected) {
                    client.ActivateControl(target.Element,"recent-contact-item");
                    bool selected=false;
                    for(int i=0;i<10;i++) {
                        Thread.Sleep(120);
                        client.Check();
                        if(Target(row).Selected){selected=true;break;}
                    }
                    Require(selected,"QQ 没有响应会话切换，草稿已保留。");
                    Thread.Sleep(100);
                }
                var controls=Controls(row);
                var edit=controls[0];
                Require(Has(edit,"is-empty") && string.IsNullOrWhiteSpace(EditorText(edit)),
                    "QQ 里已有草稿，已保留。");
                if(!edit.Current.HasKeyboardFocus) {
                    client.Click(edit);
                    // The hidden renderer can publish its focus change a few frames late.
                    for(int i=0;i<10;i++) {
                        Thread.Sleep(80);
                        client.Check();
                        if(edit.Current.HasKeyboardFocus)break;
                    }
                }
                var pair=Controls(row);
                Require(E.Equals(edit,pair[0]) && E.Equals(controls[1],pair[1]),
                    "QQ 输入框或发送按钮已变化，未输入。");
                Require(Has(pair[0],"is-empty") && string.IsNullOrWhiteSpace(EditorText(edit)),
                    "QQ 输入框已有内容，未覆盖草稿。");
                Require(edit.Current.HasKeyboardFocus,"QQ 输入框未获得焦点，未输入。");
                client.Check();
                client.Type(text);
                for(int i=0;i<10;i++){
                    Thread.Sleep(85);
                    if(EditorText(edit)==text && controls[1].Current.IsEnabled)break;
                }
                var latest=Bubbles(row.Window).LastOrDefault();
                var tail=latest==null?null:BubbleId(latest);
                var oldPreview=Target(row).Preview;
                pair=Controls(row);
                Require(E.Equals(edit,pair[0]) && E.Equals(pair[1],controls[1]) && edit.Current.HasKeyboardFocus &&
                        !Has(pair[0],"is-empty") && EditorText(edit)==text && pair[1].Current.IsEnabled,
                        "未能核对文字，已停止。请检查 QQ 里的草稿。");
                // Only one submit is permitted, even if the response is slow or ambiguous.
                try {client.ActivateControl(pair[1],"send-msg",()=>attempted=true);}
                catch(Exception) when(attempted) { /* The action may already have reached QQ. */ }
                // Restore tray focus before reading. The hidden renderer can defer
                // its accessibility updates until internal activation has ended.
                client.EndInput();
                int poll=0;
                string matchedId=null;
                var result=VerifySubmission(()=>client.SameSource,
                    ()=>(matchedId=SubmissionId(row,text,tail,oldPreview))!=null,
                    ()=>Thread.Sleep(poll++<5?120:420));
                return result==Delivery.Accepted ? Delivery.Confirmed(matchedId) : result;
            }
        } catch(Exception ex) {
            if(attempted)return Delivery.Unconfirmed;
            return Delivery.Failed(ex.GetType()==typeof(InvalidOperationException) && ex.Message.Length<35?
                ex.Message:"后台回复未完成，请检查会话和草稿。");
        }
    }
}
}
