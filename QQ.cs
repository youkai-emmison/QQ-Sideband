using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;

using System.Windows.Automation;
using E = System.Windows.Automation.AutomationElement;

namespace Sideband {
internal class Row {
    public IntPtr Window;
    public string Name, Time, Preview, Badge, Id;
    public bool Selected, Muted, Incoming, InTray;
    public long Account,Peer;
    public bool Group;
    public E Element;
    public string Key => Peer>0 ? $"bot/{Account}/{(Group?"g":"p")}/{Peer}" : Window.ToString() + "/" + Name;
    public bool Matches(HashSet<string> names) => names.Count==0 || names.Contains(Name) ||
        (Peer>0 && names.Contains(Peer.ToString()));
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
                    // Tray sessions can receive unread badges while their message pane is suspended.
                    if(known && ((now.Item1!=last.Item1 && row.Incoming) ||
                        (row.InTray && now.Item2>last.Item2)))result.Add(row);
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

internal static partial class QQ {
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
        bool hidden=!IsWindowVisible(h) && !IsMinimized(h);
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
                rows.Add(new Row{Window=h, InTray=hidden, Name=parts[0],Time=parts[1],Preview=preview,Badge=badge,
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
    static void Require(bool ok,string msg) { if(!ok) throw new InvalidOperationException(msg); }
    static Row Target(Row row) {
        var matches=Read(row.Window).Where(x=>x.Name==row.Name).ToList();
        Require(matches.Count==1 && matches[0].Id==row.Id,"会话已变化或重名，请在 QQ 中核对。");
        return matches[0];
    }
    static E[] Controls(Row row) {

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
}
}
