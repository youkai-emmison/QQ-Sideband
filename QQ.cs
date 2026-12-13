using System;
using System.Collections.Generic;
using Microsoft.Win32.SafeHandles;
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
    public string TailId, PreviousId;
    public int Unavailable;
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
    struct Stamp {
        public int Preview,Unread;
        public string TailId;
    }
    readonly Dictionary<string,Stamp> stamps = new Dictionary<string,Stamp>();
    readonly HashSet<IntPtr> ready = new HashSet<IntPtr>();
    public void Reset(){ stamps.Clear();ready.Clear(); }
    public List<Row> Update(List<Row> rows) {
        var result = new List<Row>();
        foreach(var group in rows.GroupBy(x=>x.Window)) {
            bool baseline=ready.Add(group.Key);
            foreach(var names in group.GroupBy(r=>r.Name)) {
                if(names.Count()!=1) { stamps.Remove(names.First().Key); continue; }
                var row=names.First();
                var now=new Stamp{Preview=(row.Time+"|"+row.Preview).GetHashCode(),
                    Unread=Number(row.Badge),TailId=row.Selected?row.TailId:null};
                bool known=stamps.TryGetValue(row.Key,out var last);
                // QQ sometimes updates the badge before its row has finished rendering.
                if(known && string.IsNullOrEmpty(row.Preview))continue;
                stamps[row.Key]=now;
                if(baseline || string.IsNullOrEmpty(row.Preview) || !row.FreshTime || row.Preview.StartsWith("[草稿]")) continue;
                bool changed=!known || now.Preview!=last.Preview;
                int added=known?now.Unread-last.Unread:0;
                // A count jump proves that more messages arrived, not what they said.
                row.Unavailable=added>1 && !row.Badge.Contains("+")?added-1:0;
                if(row.Selected) {
                    // A selected tray conversation can stay at zero unread. Only accept
                    // an identical preview if the old last bubble is now the penultimate one.
                    bool appended=row.InTray && last.Unread==0 && now.Unread==0 &&
                        last.TailId!=null && last.TailId==row.PreviousId &&
                        now.TailId!=null && now.TailId!=last.TailId;
                    if(known && ((row.Incoming && (changed || appended)) || added>0))result.Add(row);
                    continue;
                }
                if(!string.IsNullOrEmpty(row.Badge) && (changed || added>0)) result.Add(row);
                else if(row.Muted && known && changed && row.Preview.Contains("：")) result.Add(row);
            }
        }
        return result;
    }
    static int Number(string s) => !string.IsNullOrEmpty(s) && int.TryParse(Regex.Match(s,@"\d+").Value,out var n)? n:0;
}

internal static partial class QQ {
    delegate bool EnumProc(IntPtr window,IntPtr data);
    [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc proc,IntPtr data);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr window,out int pid);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int GetWindowText(IntPtr window,System.Text.StringBuilder text,int size);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern int GetWindowTextLength(IntPtr window);
    [DllImport("kernel32.dll")] static extern SafeProcessHandle OpenProcess(uint access,bool inherit,int pid);
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode)]
    static extern bool QueryFullProcessImageName(SafeProcessHandle process,uint flags,System.Text.StringBuilder path,ref int size);
    static bool IsQQ(int pid) {
        const uint QueryLimitedInformation=0x1000;
        using(var process=OpenProcess(QueryLimitedInformation,false,pid)) {
            if(process.IsInvalid)return false;
            var path=new System.Text.StringBuilder(1024);
            int size=path.Capacity;
            return QueryFullProcessImageName(process,0,path,ref size) &&
                string.Equals(System.IO.Path.GetFileName(path.ToString()),"QQ.exe",StringComparison.OrdinalIgnoreCase);
        }
    }
    public static List<IntPtr> Windows() {
        // Avoid building a managed snapshot of every process and thread on each poll.
        // Verify executable names for exact title matches only, never cache across polls.
        var found=new List<IntPtr>();
        var title=new System.Text.StringBuilder(4);
        var checkedIds=new Dictionary<int,bool>();
        EnumWindows((h,d)=>{
            if(GetWindowTextLength(h)!=2 || GetWindowText(h,title,4)!=2 || title[0]!='Q' || title[1]!='Q')return true;
            GetWindowThreadProcessId(h,out int pid);
            if(!checkedIds.TryGetValue(pid,out var matched))checkedIds[pid]=matched=IsQQ(pid);
            if(matched)found.Add(h);
            return true;
        },IntPtr.Zero);
        return found;
    }
    static bool Has(E el,string name) {
        string classes=el.Cached.ClassName;
        for(int start=0;start<classes.Length;) {
            int i=classes.IndexOf(name,start,StringComparison.Ordinal);
            if(i<0)return false;
            int end=i+name.Length;
            if((i==0 || classes[i-1]==' ') && (end==classes.Length || classes[end]==' '))return true;
            start=end;
        }
        return false;
    }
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
    public static List<Row> Read(IntPtr h,bool snapshot=false) {
        var root=E.FromHandle(h);
        E pane;
        var paneCache=new CacheRequest();
        paneCache.Add(E.ClassNameProperty);
        using(paneCache.Activate()) {
            pane=root.FindAll(TreeScope.Descendants,new PropertyCondition(E.ControlTypeProperty,ControlType.Pane))
                .Cast<E>().FirstOrDefault(x=>Has(x,"recent-contact-list"));
        }
        var rows=new List<Row>();
        if(pane==null) return rows;
        bool hidden=!IsWindowVisible(h) && !IsMinimized(h);
        // Polling needs cached properties only. Reacquire live controls for each reply.
        var listCache=Request(TreeScope.Subtree);
        if(snapshot) {
            listCache.AutomationElementMode=AutomationElementMode.None;
            listCache.Add(E.RuntimeIdProperty);
        }
        using(listCache.Activate()) {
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
                if(unread!=null && Children(content).Any(x=>ReferenceEquals(x,unread))) {
                    var badgeText=Children(unread).FirstOrDefault(x=>x.Cached.ControlType==ControlType.Text)?.Cached.Name;
                    if(parts.Count>3 && parts.Last()==badgeText)preview=string.Concat(parts.Skip(2).Take(parts.Count-3));
                }
                var id=snapshot?(int[])item.GetCachedPropertyValue(E.RuntimeIdProperty):item.GetRuntimeId();
                rows.Add(new Row{Window=h, InTray=hidden, Name=parts[0],Time=parts[1],Preview=preview,Badge=badge,
                    Id=string.Join(".",id),Element=snapshot?null:item,Selected=Has(item,"recent-contact-item--selected"),
                    Muted=nodes.Any(x=>Has(x,"no-disturb-icon"))});
            }
        }
        var selected=rows.FirstOrDefault(r=>r.Selected && r.FreshTime);
        if(selected!=null && snapshot) {
            // A pane being replaced during a reply must not discard other conversations.
            try { ReadTail(root,selected); }
            catch(ElementNotAvailableException) { }
            catch(COMException) { }
        }
        return rows;
    }
    static void ReadTail(E root,Row selected) {
        // Read just direction and the two trailing IDs, never the bubble text.
        var cache=new CacheRequest();
        cache.Add(E.ClassNameProperty);
        using(cache.Activate()){
            var groups=root.FindAll(TreeScope.Descendants,new PropertyCondition(E.ControlTypeProperty,ControlType.Group));
            E last=null,previous=null;
            for(int i=groups.Count-1;i>=0;i--) {
                var node=groups[i];
                if(!Has(node,"msg-content-container"))continue;
                if(last==null)last=node;
                else {previous=node;break;}
            }
            selected.Incoming=last!=null && Has(last,"container--others");
            if(selected.InTray && selected.Incoming && selected.Badge.Length==0) {
                selected.TailId=string.Join(".",last.GetRuntimeId());
                if(previous!=null)selected.PreviousId=string.Join(".",previous.GetRuntimeId());
            }
        }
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
