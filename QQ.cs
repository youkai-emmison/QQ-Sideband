using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Automation;
using E = System.Windows.Automation.AutomationElement;

namespace Sideband {
internal class Row {
    public IntPtr Window;
    public string Name, Time, Preview, Badge, Id;
    public bool Selected, Muted, Incoming;
    public E Element;
    public string Key => Window.ToString() + "/" + Name;
    public bool FreshTime => Time == DateTime.Now.ToString("HH:mm") || Time == DateTime.Now.ToString("H:mm") ||
        Time == DateTime.Now.AddMinutes(-1).ToString("HH:mm") || Time == "刚刚";
}
internal sealed class Changes {
    // Never keep the previous message text. Old previews are only compared in this process.
    readonly Dictionary<string,Tuple<int,int>> stamps = new Dictionary<string,Tuple<int,int>>();
    readonly HashSet<IntPtr> ready = new HashSet<IntPtr>();
    public void Reset(){ stamps.Clear();ready.Clear(); }
    public List<Row> Update(List<Row> rows) {
        var result = new List<Row>();
        foreach(var group in rows.GroupBy(x=>x.Window)) {
            bool baseline=ready.Add(group.Key);
            foreach(var names in group.GroupBy(r=>r.Name)) {
                if(names.Count()!=1) { stamps.Remove(names.First().Key); continue; }
                var row=names.First();
                var now=Tuple.Create((row.Time+"|"+row.Preview).GetHashCode(), Number(row.Badge));
                bool known=stamps.TryGetValue(row.Key,out var last);
                stamps[row.Key]=now;
                if(baseline || row.Preview.Length==0 || !row.FreshTime || row.Preview.StartsWith("[草稿]")) continue;
                if(row.Selected) {
                    if(known && now.Item1!=last.Item1 && row.Incoming)result.Add(row);
                    continue;
                }
                if(row.Badge.Length!=0 && (!known || now.Item1!=last.Item1 || now.Item2>last.Item2)) result.Add(row);
                else if(row.Muted && known && now.Item1!=last.Item1 && row.Preview.Contains("：")) result.Add(row);
            }
        }
        return result;
    }
    static int Number(string s) => int.TryParse(Regex.Match(s,@"\d+").Value,out var n)? n:0;
}

internal static class QQ {
    delegate bool EnumProc(IntPtr window,IntPtr data);
    [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc proc,IntPtr data);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr window,out int pid);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int GetWindowText(IntPtr window,System.Text.StringBuilder text,int size);
    public static List<IntPtr> Windows() {
        var ids=new HashSet<int>();
        foreach(var p in Process.GetProcessesByName("QQ")) using(p) ids.Add(p.Id);
        var found=new List<IntPtr>();
        if(ids.Count==0)return found;
        var title=new System.Text.StringBuilder(128);
        EnumWindows((h,d)=>{
            GetWindowThreadProcessId(h,out int pid);
            if(ids.Contains(pid) && GetWindowText(h,title,128)==2 && title.ToString()=="QQ")found.Add(h);
            return true;
        },IntPtr.Zero);
        return found;
    }
    static bool Has(E el,string name) => el.Cached.ClassName.Split(' ').Contains(name);
    static CacheRequest Request(TreeScope scope) {
        var cache=new CacheRequest{TreeScope=scope};
        cache.Add(E.ClassNameProperty);
        cache.Add(E.ControlTypeProperty);
        cache.Add(E.NameProperty);
        return cache;
    }
    static IEnumerable<E> Children(E parent) {
        var children=parent.CachedChildren;
        if(children==null) yield break;
        foreach(E child in children) {
            yield return child;
            foreach(var sub in Children(child)) yield return sub;
        }
    }
    public static List<Row> Read(IntPtr h) {
        var root=E.FromHandle(h);
        E pane;
        using(Request(TreeScope.Element).Activate()) {
            pane=root.FindAll(TreeScope.Descendants,new PropertyCondition(E.ControlTypeProperty,ControlType.Pane))
                .Cast<E>().FirstOrDefault(x=>Has(x,"recent-contact-list"));
        }
        var rows=new List<Row>();
        if(pane==null) return rows;
        using(Request(TreeScope.Subtree).Activate()) {
            foreach(E item in pane.FindAll(TreeScope.Children,Condition.TrueCondition)) {
                if(!Has(item,"recent-contact-item")) continue;
                var nodes=Children(item).ToList();
                var content=nodes.FirstOrDefault(x=>Has(x,"item__content"));
                if(content==null)continue;
                var parts=Children(content).Where(x=>x.Cached.ControlType==ControlType.Text)
                    .Select(x=>x.Cached.Name.Trim()).Where(s=>s.Length!=0).ToList();
                if(parts.Count<2)continue;
                var unread=nodes.FirstOrDefault(x=>x.Cached.ControlType==ControlType.Group &&
                    Regex.IsMatch(x.Cached.Name,@"^\d+\+?\s*条未读(消息)?$"));
                var badge=unread?.Cached.Name??"";
                var preview=string.Concat(parts.Skip(2));
                if(unread!=null && Children(content).Any(x=>E.Equals(x,unread))) {
                    var badgeText=Children(unread).FirstOrDefault(x=>x.Cached.ControlType==ControlType.Text)?.Cached.Name;
                    if(parts.Count>3 && parts.Last()==badgeText)preview=string.Concat(parts.Skip(2).Take(parts.Count-3));
                }
                rows.Add(new Row{Window=h, Name=parts[0],Time=parts[1],Preview=preview,Badge=badge,
                    Id=string.Join(".",item.GetRuntimeId()),Element=item,Selected=Has(item,"recent-contact-item--selected"),
                    Muted=nodes.Any(x=>Has(x,"no-disturb-icon"))});
            }
        }
        var selected=rows.FirstOrDefault(r=>r.Selected && r.FreshTime);
        if(selected!=null) {
            // Check direction using CSS class names alone, without loading chat history.
            var cache=new CacheRequest();
            cache.Add(E.ClassNameProperty);
            using(cache.Activate()){
                var bubbles=root.FindAll(TreeScope.Descendants,new PropertyCondition(E.ControlTypeProperty,ControlType.Group))
                    .Cast<E>().Where(x=>Has(x,"msg-content-container"));
                var last=bubbles.LastOrDefault();
                selected.Incoming=last!=null && Has(last,"container--others");
            }
        }
        return rows;
    }
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
    [DllImport("user32.dll")] static extern bool ShowWindowAsync(IntPtr h,int cmd);
    [DllImport("user32.dll")] static extern short GetAsyncKeyState(int key);
    [DllImport("user32.dll")] static extern uint SendInput(uint count,Input[] data,int size);
    [StructLayout(LayoutKind.Sequential)] struct Input {public uint type; public Union data;}
    [StructLayout(LayoutKind.Explicit)] struct Union {
        [FieldOffset(0)]public Keyboard key;
        [FieldOffset(0)]public Mouse mouse;
    }
    [StructLayout(LayoutKind.Sequential)] struct Keyboard {public ushort vk,scan; public uint flags,time; public UIntPtr extra;}
    [StructLayout(LayoutKind.Sequential)] struct Mouse {public int x,y; public uint data,flags,time;public UIntPtr extra;}
    static Input Key(char c,uint flag) => new Input{type=1,data=new Union{key=new Keyboard{scan=c,flags=4|flag}}};
    static void Require(bool ok,string msg) { if(!ok) throw new InvalidOperationException(msg); }
    static void Front(IntPtr h) => Require(GetForegroundWindow()==h,"QQ 未在前台，已中止。");
    static Row Target(Row row) {
        var matches=Read(row.Window).Where(x=>x.Name==row.Name).ToList();
        Require(matches.Count==1 && matches[0].Id==row.Id,"会话已变化或重名，请在 QQ 中核对。");
        return matches[0];
    }
    static void Invoke(E el) => ((InvokePattern)el.GetCurrentPattern(InvokePattern.Pattern)).Invoke();
    static E[] Controls(Row row) {
        Front(row.Window);
        Require(Target(row).Selected,"QQ 当前会话不匹配。");
        var root=E.FromHandle(row.Window);
        using(Request(TreeScope.Element).Activate()){
            var nodes=root.FindAll(TreeScope.Descendants,new OrCondition(
                new PropertyCondition(E.ControlTypeProperty,ControlType.Button),
                new PropertyCondition(E.ControlTypeProperty,ControlType.Group))).Cast<E>().ToList();
            var header=nodes.SingleOrDefault(x=>Has(x,"chat-header__contact-name"));
            var editor=nodes.SingleOrDefault(x=>Has(x,"ExEditor-qq-msg-editor"));
            var send=nodes.SingleOrDefault(x=>Has(x,"send-msg"));
            Require(header?.Cached.Name==row.Name && editor!=null && send!=null,"无法核对 QQ 标题或输入框。");
            return new[]{editor,send};
        }
    }
    static string EditorText(E editor) {
        using(Request(TreeScope.Element).Activate()) {
            return string.Concat(editor.FindAll(TreeScope.Descendants,new PropertyCondition(E.ControlTypeProperty,ControlType.Text))
                .Cast<E>().Where(x=>!Has(x,"ProseMirror-trailingBreak")).Select(x=>x.Cached.Name));
        }
    }
    // Only called for a user's explicit Send. Never retry an attempted send.
    public static string Reply(Row row,string text) {
        bool invoked=false;
        try {
            Require(text.Length>0 && text.Length<=500 && !text.Any(char.IsControl),"仅支持 1 至 500 字单行文字。");
            Require(Windows().Contains(row.Window),"请打开原来的 QQ 主窗口。");
            var h=row.Window;
            if(!IsWindowVisible(h)||IsIconic(h)) { ShowWindowAsync(h,9); Thread.Sleep(240); }
            SetForegroundWindow(h); Thread.Sleep(180); Front(h);
            var target=Target(row);
            if(!target.Selected) { Front(h); Invoke(target.Element); Thread.Sleep(420); }
            var edit=Controls(row)[0];
            Require(Has(edit,"is-empty") && string.IsNullOrWhiteSpace(EditorText(edit)),"QQ 里已有草稿，请先处理。");
            edit.SetFocus(); Thread.Sleep(140);
            var pair=Controls(row);
            Require(E.Equals(edit,pair[0]) && Has(pair[0],"is-empty") && E.Equals(edit,E.FocusedElement),
                "无法确认输入焦点，请在 QQ 中回复。");
            var input=text.SelectMany(c=>new[]{Key(c,0),Key(c,2)}).ToArray();
            Front(h);
            Require(!new[]{16,17,18,91,92}.Any(key=>GetAsyncKeyState(key)<0),"请松开快捷键后重新发送。");
            Require(SendInput((uint)input.Length,input,Marshal.SizeOf(typeof(Input)))==input.Length,"输入未完成，请检查 QQ 草稿。");
            Thread.Sleep(300);
            pair=Controls(row);
            Require(E.Equals(edit,pair[0]) && EditorText(edit)==text && E.Equals(edit,E.FocusedElement),
                "内容校验未通过，请检查 QQ 草稿。");
            Front(h);
            invoked=true;
            Invoke(pair[1]); Thread.Sleep(350);
            Require(Has(Controls(row)[0],"is-empty"),"请在 QQ 中核对发送结果。");
            return null;
        } catch(Exception ex) {
            if(invoked) return "发送结果未知，请在 QQ 中核对，勿重复发送。";
            return ex.GetType()==typeof(InvalidOperationException) && ex.Message.Length<35 ?
                ex.Message : "未能发送，请在 QQ 中检查会话和草稿。";
        }
    }
}
}
