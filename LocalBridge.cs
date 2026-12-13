using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.WebSockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using Json=System.Collections.Generic.Dictionary<string,object>;

namespace Sideband {
// Optional local OneBot v11 forward WebSocket. All callbacks share the WPF dispatcher.
internal sealed class LocalBridge : IDisposable {
    readonly int port;
    readonly long account;
    readonly string token;
    readonly Action<string> status;
    readonly Action<Row> received;
    readonly CancellationTokenSource stop=new CancellationTokenSource();
    readonly HashSet<string> seen=new HashSet<string>();
    readonly Queue<string> recent=new Queue<string>();
    readonly Dictionary<long,string> groups=new Dictionary<long,string>();
    Connection current;
    public LocalBridge(int port,long account,string token,Action<string> status,Action<Row> received) {
        this.port=port; this.account=account; this.token=token;
        this.status=status;this.received=received;
    }
    static string Get(Json obj,string key) => obj!=null && obj.TryGetValue(key,out var value)?
        Convert.ToString(value,System.Globalization.CultureInfo.InvariantCulture):"";
    static long Number(Json obj,string key)=>long.TryParse(Get(obj,key),out var n)?n:0;
    static Json Child(Json obj,string key)=>obj!=null && obj.TryGetValue(key,out var v)?v as Json:null;
    static bool Success(Json obj)=>Get(obj,"status")=="ok" && Get(obj,"retcode")=="0";
    sealed class Connection:IDisposable {
        readonly ClientWebSocket socket=new ClientWebSocket();
        readonly JavaScriptSerializer codec=new JavaScriptSerializer{MaxJsonLength=524288,RecursionLimit=32};
        readonly Dictionary<string,TaskCompletionSource<Json>> pending=new Dictionary<string,TaskCompletionSource<Json>>();
        readonly SemaphoreSlim writer=new SemaphoreSlim(1);
        public readonly Dictionary<long,Queue<Row>> WaitingForName=new Dictionary<long,Queue<Row>>();
        public bool Verified;
        public Task Connect(int port,string token,CancellationToken ct) {
            socket.Options.Proxy=new WebProxy();
            if(token.Length>0)socket.Options.SetRequestHeader("Authorization","Bearer "+token);
            return socket.ConnectAsync(new Uri($"ws://127.0.0.1:{port}/"),ct);
        }
        public async Task<Json> Call(string action,Json args,Action dispatched=null) {
            string id=Guid.NewGuid().ToString("N");
            var body=Encoding.UTF8.GetBytes(codec.Serialize(new {action,@params=args,echo=id}));
            var reply=new TaskCompletionSource<Json>(TaskCreationOptions.RunContinuationsAsynchronously);
            using(var timer=new CancellationTokenSource(4500))
            using(timer.Token.Register(()=>reply.TrySetCanceled())) {
                pending.Add(id,reply);
                try {
                    await writer.WaitAsync(timer.Token);
                    try {
                        if(socket.State!=WebSocketState.Open)throw new IOException();
                        dispatched?.Invoke();
                        await socket.SendAsync(new ArraySegment<byte>(body),WebSocketMessageType.Text,true,timer.Token);
                    } finally {writer.Release();}
                    return await reply.Task;
                } finally {pending.Remove(id);}
            }
        }
        public async Task Read(Action<Json> onEvent,CancellationToken ct) {
            var buf=new byte[8192];
            try {
                while(!ct.IsCancellationRequested) {
                    using(var memory=new MemoryStream()){
                        WebSocketReceiveResult part;
                        do {
                            part=await socket.ReceiveAsync(new ArraySegment<byte>(buf),ct);
                            if(part.MessageType!=WebSocketMessageType.Text||memory.Length+part.Count>524288)throw new IOException();
                            memory.Write(buf,0,part.Count);
                        }while(!part.EndOfMessage);
                        var obj=codec.DeserializeObject(Encoding.UTF8.GetString(memory.ToArray())) as Json;
                        if(obj==null)continue;
                        string id=Get(obj,"echo");
                        if(id.Length>0 && pending.TryGetValue(id,out var waiter))waiter.TrySetResult(obj);
                        else if(Verified && Get(obj,"post_type")=="message")onEvent(obj);
                    }
                }
            } catch(Exception){ /* connection supervisor reports failures */ }
            finally {Verified=false;foreach(var reply in pending.Values)reply.TrySetCanceled();}
        }
        public void Dispose(){Verified=false;socket.Dispose();}
    }

    public async Task Run(){
        while(!stop.IsCancellationRequested) {
            string failure="本机接口未连接 · 等待重连";
            using(var c=new Connection()) {
                current=c;
                try {
                    status("正在核对本机接口…");
                    using(var timeout=CancellationTokenSource.CreateLinkedTokenSource(stop.Token)){
                        timeout.CancelAfter(4000);
                        await c.Connect(port,token,timeout.Token);
                    }
                    var reading=c.Read(obj=>Accept(c,obj),stop.Token);
                    var login=await c.Call("get_login_info",new Json());
                    if(!Success(login)||Number(Child(login,"data"),"user_id")!=account){
                        failure="接口账号不匹配 · 已阻止收发";
                    } else if(!reading.IsCompleted && !stop.IsCancellationRequested) {
                        c.Verified=true;
                        status("本机接口已连接 · 托盘收发");
                        await reading;
                    }
                } catch(Exception){ /* never log credentials or chat content */ }
                finally {current=null;}
            }
            if(stop.IsCancellationRequested)break;
            status(failure);
            try{await Task.Delay(5000,stop.Token);}catch(OperationCanceledException){break;}
        }
    }
    static string Body(Json evt){
        if(!evt.TryGetValue("message",out var raw))return "";
        if(raw is string plain)return plain;
        if(!(raw is object[] array))return "";
        return string.Concat(array.OfType<Json>().Select(part=>{
            switch(Get(part,"type")){
                case "text":return Get(Child(part,"data"),"text");
                case "image":return "[图片]";
                case "face":return "[表情]";
                case "at":return "@"+Get(Child(part,"data"),"qq")+" ";
                case "reply":return "[回复] ";
                default:return "[消息]";
            }
        }));
    }
    async void Accept(Connection c,Json evt) {
        try {
            string kind=Get(evt,"message_type");
            bool group=kind=="group";
            long user=Number(evt,"user_id"),peer=group?Number(evt,"group_id"):user;
            string mid=Get(evt,"message_id");
            long age=DateTimeOffset.UtcNow.ToUnixTimeSeconds()-Number(evt,"time");
            if(stop.IsCancellationRequested||current!=c || Number(evt,"self_id")!=account ||
                (!group && kind!="private") || peer<=0 || user<=0 || user==account ||
                mid.Length==0 || age>90 || age< -60)return;
            string key=kind+"/"+peer+"/"+mid;
            if(!seen.Add(key))return;
            recent.Enqueue(key);
            if(recent.Count>2048)seen.Remove(recent.Dequeue());
            var sender=Child(evt,"sender");
            var name=Get(sender,group?"card":"remark");
            if(string.IsNullOrWhiteSpace(name))name=Get(sender,"nickname");
            if(string.IsNullOrWhiteSpace(name))name=user.ToString();
            string body=Body(evt);
            if(string.IsNullOrWhiteSpace(body))return;
            if(group)body=name+"："+body;
            var row=new Row{Account=account,Peer=peer,Group=group,Name=name,
                Preview=body.Length<=1800?body:body.Substring(0,1800)+"…"};
            if(group){
                // Keep a burst in order while the first event resolves its group name.
                if(c.WaitingForName.TryGetValue(peer,out var queue)){
                    if(queue.Count<128)queue.Enqueue(row);
                    return;
                }
                name=Get(evt,"group_name");
                if(name.Length==0 && !groups.TryGetValue(peer,out name)) {
                    c.WaitingForName[peer]=queue=new Queue<Row>();
                    queue.Enqueue(row);
                    try {
                        var info=await c.Call("get_group_info",new Json{{"group_id",peer}});
                        if(Success(info))name=Get(Child(info,"data"),"group_name");
                    }catch(Exception){}
                    c.WaitingForName.Remove(peer);
                }
                if(stop.IsCancellationRequested || current!=c || !c.Verified)return;
                if(string.IsNullOrEmpty(name))name="群 "+peer;
                else groups[peer]=name;
                if(queue!=null){
                    foreach(var item in queue){item.Name=name;received(item);}
                    return;
                }
                row.Name=name;
            }
            received(row);
        }catch(Exception){ /* skip malformed events */ }
    }
    public async Task<Delivery> Send(Row row,string text){
        var c=current;
        bool attempted=false;
        if(!QQ.ValidText(text)||row.Account!=account||row.Peer<=0||c==null||!c.Verified)
            return Delivery.Failed("接口未就绪，草稿已保留。");
        try {
            var login=await c.Call("get_login_info",new Json());
            if(current!=c||!c.Verified||!Success(login)||Number(Child(login,"data"),"user_id")!=account) {
                c.Dispose();
                return Delivery.Failed("未能确认发送账号，草稿已保留。");
            }
            string target=row.Group?"group_id":"user_id";
            var result=await c.Call(row.Group?"send_group_msg":"send_private_msg",
                new Json{{target,row.Peer},{"message",text},{"auto_escape",true}},()=>attempted=true);
            if(Success(result) && Get(Child(result,"data"),"message_id").Length>0)return Delivery.Accepted;
            if(Get(result,"status")=="failed")return Delivery.Failed("本机接口拒绝了消息，草稿已保留。");
            return Delivery.Unconfirmed;
        } catch(Exception){
            return attempted?Delivery.Unconfirmed:Delivery.Failed("本机接口无法连接，草稿已保留。");
        }
    }
    public void Dispose() {
        stop.Cancel();current?.Dispose();
    }
}
}
