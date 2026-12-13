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
    public string TailId, PreviousId, BeforeReplyId, TailText;
    public bool HasBubble => Selected && TailId!=null;
    public string Message => HasBubble ? TailText : Preview;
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
        public bool PreviewAhead,BadgeAhead,Mine;
        public string TailId,AfterId;
    }
    readonly Dictionary<string,Stamp> stamps = new Dictionary<string,Stamp>();
    readonly HashSet<IntPtr> ready = new HashSet<IntPtr>();
    // Keep a bounded, in-memory record. A late UIA snapshot may arrive after
    // the draft has been cleared, even after a newer incoming bubble.
    readonly Queue<(string Key,string Id)> sent = new Queue<(string,string)>();
    public void NoteSent(string key,string id) {
        if(string.IsNullOrEmpty(id) || sent.Contains((key,id)))return;
        sent.Enqueue((key,id));
        if(sent.Count>64)sent.Dequeue();
    }
    public Dictionary<string,(string Id,int Preview)> CurrentTails() => stamps.Where(x=>x.Value.TailId!=null)
        .ToDictionary(x=>x.Key,x=>(x.Value.TailId,x.Value.Preview));
    public void Reset(){ stamps.Clear();ready.Clear();sent.Clear(); }
    bool UpdateBubble(Row row,bool known,Stamp last,bool baseline) {
        var key=row.Key;
        bool same=known && row.TailId==last.TailId;
        if(!row.Incoming || sent.Contains((key,row.TailId))) {
            // An outgoing bubble is an anchor, never an incoming notification.
            // A delayed send confirmation must not rewind a newer peer anchor.
            if(last.AfterId==row.TailId)return false;
            stamps[key]=new Stamp{TailId=row.TailId,Mine=true,Preview=row.Preview?.GetHashCode()??0,
                Unread=Number(row.Badge)};
            return false;
        }
        // The list may still contain our reply. Never substitute it for an
        // unreadable peer body or advance past a partially rendered bubble.
        if(string.IsNullOrWhiteSpace(row.TailText))return false;
        int hash=row.TailText.GetHashCode();
        bool changed=!known || hash!=last.Preview;
        if(same && (last.Mine || !changed || row.TailText!=row.Preview))return false;
        bool appended=!same && (last.Mine ||
            (last.TailId!=null && row.PreviousId==last.TailId) ||
            (last.TailId!=null && row.BeforeReplyId==last.TailId) ||
            (row.PreviousId!=null && sent.Contains((key,row.PreviousId)) && last.AfterId!=row.PreviousId));
        int unread=Number(row.Badge);
        stamps[key]=new Stamp{TailId=row.TailId,AfterId=row.PreviousId,Preview=hash,Unread=unread};
        if(baseline || !known || !row.FreshTime || !(changed || appended))return false;
        if(unread>last.Unread+1 && !row.Badge.Contains("+"))row.Unavailable=unread-last.Unread-1;
        return true;
    }
    public List<Row> Update(List<Row> rows) {
        var result = new List<Row>();
        foreach(var group in rows.GroupBy(x=>x.Window)) {
            bool baseline=ready.Add(group.Key);
            foreach(var names in group.GroupBy(r=>r.Name)) {
                if(names.Count()!=1) { stamps.Remove(names.First().Key); continue; }
                var row=names.First();
                bool known=stamps.TryGetValue(row.Key,out var last);
                if(row.HasBubble) {
                    if(UpdateBubble(row,known,last,baseline))result.Add(row);
                    continue;
                }
                // A known pane being replaced is not a new list-only message.
                if(known && row.Selected && (last.TailId!=null || string.IsNullOrEmpty(row.Badge) ||
                    sent.Any(x=>x.Key==row.Key)))continue;
                // QQ refreshes the list, draft and chat pane independently. Do not
                // replace a delivered message's identity with a transient preview.
                bool draft=string.IsNullOrEmpty(row.Preview) || row.Preview.StartsWith("[草稿]");
                if(known && draft) {
                    if(Number(row.Badge)>last.Unread) {
                        last.BadgeAhead=true;
                        stamps[row.Key]=last;
                    }
                    continue;
                }
                var now=new Stamp{Preview=row.Preview?.GetHashCode()??0,
                    Unread=Number(row.Badge)};
                bool changed=!known || now.Preview!=last.Preview;
                int added=known?now.Unread-last.Unread:0;
                bool counted=now.Unread>0 && !row.Badge.Contains("+") && !row.Muted;
                if(known && row.FreshTime) {
                    // A changed preview can be delivered immediately. Pair the
                    // next increment with it if QQ paints the badge one scan later.
                    now.PreviewAhead=added==0 && changed && counted && !row.Selected;
                    if(counted && added==1 && !changed && last.PreviewAhead) {
                        stamps[row.Key]=now;
                        continue;
                    }
                    // In the opposite order wait one scan before treating the
                    // old preview as a genuine repeat of the same message.
                    if(counted && (last.Unread>0 || last.Mine) && added==1 && !changed && !last.BadgeAhead) {
                        last.BadgeAhead=true;
                        stamps[row.Key]=last;
                        continue;
                    }
                }
                stamps[row.Key]=now;
                if(baseline || draft || !row.FreshTime) continue;
                // A count jump proves that more messages arrived, not what they said.
                row.Unavailable=added>1 && !row.Badge.Contains("+")?added-1:0;
                if(row.Selected) {
                    if(known && added>0)result.Add(row);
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
    static readonly Regex UnreadLabel=new Regex(@"^\d+\+?\s*条未读(消息)?$");
    internal static bool IsUnreadLabel(string name) => UnreadLabel.IsMatch(name??"");
    static bool IsBadge(E item) => item.Cached.ControlType==ControlType.Group &&
        IsUnreadLabel(item.Cached.Name);
    static IEnumerable<E> CachedChildren(E node) => node.CachedChildren?.Cast<E>()??Enumerable.Empty<E>();
    internal static IEnumerable<T> Descendants<T>(T parent,Func<T,IEnumerable<T>> children,Func<T,bool> skip=null) {
        foreach(var child in children(parent)) {
            if(skip!=null && skip(child))continue;
            yield return child;
            foreach(var sub in Descendants(child,children,skip)) yield return sub;
        }
    }
    public static List<Row> Read(IntPtr h,bool snapshot=false,Dictionary<string,(string Id,int Preview)> tails=null) {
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
                var nodes=Descendants(item,CachedChildren).ToList();
                var content=nodes.FirstOrDefault(x=>Has(x,"item__content"));
                if(content==null)continue;
                // Exclude the entire badge subtree, even when its number equals
                // a real message or appears between two text fragments.
                var parts=Descendants(content,CachedChildren,IsBadge).Where(x=>x.Cached.ControlType==ControlType.Text)
                    .Select(x=>x.Cached.Name.Trim()).Where(s=>s.Length!=0).ToList();
                if(parts.Count<2)continue;
                var unread=nodes.FirstOrDefault(IsBadge);
                var badge=unread?.Cached.Name??"";
                var preview=string.Concat(parts.Skip(2));
                var id=snapshot?(int[])item.GetCachedPropertyValue(E.RuntimeIdProperty):item.GetRuntimeId();
                rows.Add(new Row{Window=h, InTray=hidden, Name=parts[0],Time=parts[1],Preview=preview,Badge=badge,
                    Id=string.Join(".",id),Element=snapshot?null:item,Selected=Has(item,"recent-contact-item--selected"),
                    Muted=nodes.Any(x=>Has(x,"no-disturb-icon"))});
            }
        }
        var selected=rows.FirstOrDefault(r=>r.Selected && r.FreshTime);
        if(selected!=null && snapshot) {
            // A pane being replaced during a reply must not discard other conversations.
            try { ReadTail(root,selected,tails); }
            catch(ElementNotAvailableException) { }
            catch(COMException) { }
        }
        return rows;
    }
    // QQ NT exposes the same header as a button or a group depending on the
    // layout. Always use the same query and uniqueness check for reads and replies.
    static E[] ChatNodes(E root) => root.FindAll(TreeScope.Descendants,new OrCondition(
        new PropertyCondition(E.ControlTypeProperty,ControlType.Button),
        new PropertyCondition(E.ControlTypeProperty,ControlType.Group))).Cast<E>().ToArray();
    static E ChatHeader(E[] nodes) {
        var headers=nodes.Where(x=>Has(x,"chat-header__contact-name")).Take(2).ToArray();
        return headers.Length==1?headers[0]:null;
    }
    static void ReadTail(E root,Row selected,Dictionary<string,(string Id,int Preview)> tails) {
        // Only use a pane that belongs to the current conversation. Its title
        // may temporarily lag the selected list row while sending a reply.
        var cache=new CacheRequest();
        cache.Add(E.ClassNameProperty);
        using(cache.Activate()){
            var nodes=ChatNodes(root);
            var header=ChatHeader(nodes);
            if(header==null || header.Current.Name!=selected.Name)return;
            E last=null,previous=null,beforeReply=null;
            for(int i=nodes.Length-1;i>=0;i--) {
                var node=nodes[i];
                if(!Has(node,"msg-content-container"))continue;
                if(last==null)last=node;
                else if(previous==null) {
                    previous=node;
                    if(!Has(node,"container--self"))break;
                } else {beforeReply=node;break;}
            }
            if(last==null)return;
            bool peer=Has(last,"container--others");
            if(peer==Has(last,"container--self"))return;
            var id=string.Join(".",last.GetRuntimeId());
            var previousId=previous==null?null:string.Join(".",previous.GetRuntimeId());
            string body=null;
            if(peer && tails!=null && (!tails.TryGetValue(selected.Key,out var prior) ||
                id!=prior.Id || selected.Preview.GetHashCode()!=prior.Preview)) {
                // Get direction, identity and all text fragments in one cached
                // subtree, including when a send and a reply both fit in one poll.
                var request=Request(TreeScope.Subtree);
                request.Add(E.RuntimeIdProperty);
                request.AutomationElementMode=AutomationElementMode.None;
                var bubble=last.GetUpdatedCache(request);
                if(BubbleId(bubble)!=id || !Has(bubble,"msg-content-container") ||
                    !Has(bubble,"container--others") || Has(bubble,"container--self") ||
                    header.Current.Name!=selected.Name)return;
                var parts=Descendants(bubble,CachedChildren).ToList();
                body=string.Concat(parts.Where(x=>x.Cached.ControlType==ControlType.Text &&
                    !Has(x,"ProseMirror-trailingBreak")).Select(x=>x.Cached.Name)).Trim();
                if(body.Length==0 && parts.Any(x=>x.Cached.ControlType==ControlType.Image))body="[图片]";
            }
            selected.Incoming=peer;
            selected.TailId=id;
            selected.PreviousId=previousId;
            if(beforeReply!=null)selected.BeforeReplyId=string.Join(".",beforeReply.GetRuntimeId());
            selected.TailText=body;
        }
    }
    static void Require(bool ok,string msg) { if(!ok) throw new InvalidOperationException(msg); }
    static Row Target(Row row) {
        var matches=Read(row.Window).Where(x=>x.Name==row.Name).ToList();
        Require(matches.Count==1 && matches[0].Id==row.Id,"会话已变化或重名，请在 QQ 中核对。");
        return matches[0];
    }
    static E[] Controls(Row row,bool requireSend=true) {

        Require(Target(row).Selected,"QQ 当前会话不匹配。");
        var root=E.FromHandle(row.Window);
        using(Request(TreeScope.Element).Activate()){
            var nodes=ChatNodes(root);
            var header=ChatHeader(nodes);
            var editor=nodes.SingleOrDefault(x=>Has(x,"ExEditor-qq-msg-editor"));
            var send=requireSend?nodes.SingleOrDefault(x=>Has(x,"send-msg")):null;
            Require(header?.Cached.Name==row.Name && editor!=null && (!requireSend || send!=null),"无法核对 QQ 标题或输入框。");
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
