using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Sideband {
internal sealed partial class App {
    static string BridgeFile=>Path.Combine(Path.GetDirectoryName(Config),"local-v11.bin");
    LocalBridge bridge;
    bool useBridge;
    int localPort=3001;
    long localAccount;
    string localToken="";
    void LoadBridge(){
        if(!File.Exists(BridgeFile))return;
        var parts=Encoding.UTF8.GetString(ProtectedData.Unprotect(File.ReadAllBytes(BridgeFile),null,
            DataProtectionScope.CurrentUser)).Split('\n');
        if(parts.Length!=3 || !int.TryParse(parts[0],out localPort)||localPort<1||localPort>65535 ||
            !long.TryParse(parts[1],out localAccount)||localAccount<=0)throw new FormatException();
        localToken=parts[2];useBridge=true;
    }
    void ConnectBridge(){
        bridge?.Dispose();bridge=null;
        if(!useBridge||paused||stopped||locked)return;
        int generation=epoch;
        bridge=new LocalBridge(localPort,localAccount,localToken,
            message=>{if(epoch==generation){state=message;icon.Text="Sideband · "+state;}},
            row=>{if(epoch==generation&&!locked&&!paused&&!stopped&&row.Matches(names))Receive(row);});
        _=bridge.Run();
    }
    Func<bool> AddBridgeSettings(StackPanel panel) {
        var use=new CheckBox{Content="使用本机 OneBot v11 接口（可选）",IsChecked=useBridge,
            Foreground=Brushes.White,FontSize=14,Margin=new Thickness(0,0,0,10)};
        panel.Children.Add(use);
        var section=new StackPanel{Margin=new Thickness(0,0,0,14)};
        panel.Children.Add(section);
        section.Children.Add(new TextBlock{Text="需已有本机正向 WebSocket 服务。启用后独立收发，不操作 QQ 窗口。断线只重连，不补发。",TextWrapping=TextWrapping.Wrap,LineHeight=20});
        TextBox Field(string label,string value){
            section.Children.Add(new TextBlock{Text=label,Margin=new Thickness(0,8,0,4)});
            var edit=new TextBox{Text=value,Padding=new Thickness(6),Background=Color("#112B36"),Foreground=Brushes.White,CaretBrush=Brushes.Cyan,BorderBrush=Color("#3C7780")};
            section.Children.Add(edit);
            return edit;
        }
        var port=Field("127.0.0.1 端口",localPort.ToString());
        var account=Field("本人的 QQ 号（用于核对账号）",localAccount==0?"":localAccount.ToString());
        section.Children.Add(new TextBlock{Text="访问令牌（如有）",Margin=new Thickness(0,8,0,4)});
        var token=new PasswordBox{Password=localToken,Padding=new Thickness(6),Background=Color("#112B36"),Foreground=Brushes.White,BorderBrush=Color("#3C7780")};
        section.Children.Add(token);
        void Refresh()=>section.Visibility=use.IsChecked==true?Visibility.Visible:Visibility.Collapsed;
        use.Checked+=(a,b)=>Refresh();use.Unchecked+=(a,b)=>Refresh();Refresh();
        return ()=>{
            bool enable=use.IsChecked==true;
            if(!enable&&!useBridge)return true;
            int p=localPort;long id=localAccount;
            if(enable && (!int.TryParse(port.Text,out p)||p<1||p>65535||!long.TryParse(account.Text,out id)||id<=0 ||
                token.Password.Any(char.IsControl))){
                MessageBox.Show(options,"请检查端口、本人 QQ 号和令牌。");return false;
            }
            if(enable==useBridge&&p==localPort&&id==localAccount&&token.Password==localToken)return true;
            if(sessions.Values.Any(x=>!x.Demo&&x.Keep)){
                MessageBox.Show(options,"请先处理未发送的草稿，再更换收发方式。");return false;
            }
            if(enable){
                var data=Encoding.UTF8.GetBytes(p+"\n"+id+"\n"+token.Password);
                File.WriteAllBytes(BridgeFile,ProtectedData.Protect(data,null,DataProtectionScope.CurrentUser));
            }else File.Delete(BridgeFile);
            useBridge=enable;localPort=p;localAccount=id;localToken=enable?token.Password:"";
            foreach(var s in sessions.Values.Where(x=>!x.Demo).ToList())End(s);
            epoch++;changes.Reset();
            state=paused?"已暂停":"正在连接…";
            ConnectBridge();
            return true;
        };
    }
}
}
