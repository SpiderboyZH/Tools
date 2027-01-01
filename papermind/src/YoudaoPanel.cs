using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Automation;
using System.Threading;

namespace PaperMind{
 public partial class Reader{
   static bool IsYoudao(string provider){return provider==Plan.Youdao||provider==Plan.Medicine;}
   Border YoudaoPanel(bool scrollToPanel){
     var hub=Connection;var data=hub.Data;var you=Stack();
     var form=Stack();
     Add(form,T("请填写有道智云「应用详情」中的应用 ID，用户 UID 不适用。",12.5,gray),6,6);
     var app=Input(data.YoudaoId,13);app.Tag="YoudaoId";AutomationProperties.SetName(app,"有道应用 ID");
     Add(form,Hint(app,"应用 ID"),0,6);
     var key=new PasswordBox{Height=33,Padding=new Thickness(7),FontSize=13,Tag="YoudaoSecret"};
     AutomationProperties.SetName(key,"有道应用密钥");
     var keyLabel=T("",12.5,teal,true);keyLabel.Tag="YoudaoKeyState";
     bool replacing=false;
     Func<bool> canReuse=()=>!string.IsNullOrEmpty(data.YoudaoSecret)&&app.Text.Trim()==data.YoudaoId;
     var edit=Btn("更换密钥",()=>{},"link","",5,12.5);
     var keep=Btn("沿用原密钥",()=>{},"link","",5,12.5);
     var remove=Btn("清除密钥",()=>{},"small","",5,12.5);
     Action refresh=()=>{
       bool saved=canReuse();
       keyLabel.Text=saved&&!replacing?(hub.SessionOnly?"✓ 已设置密钥 · 仅本次有效":"✓ 密钥已加密保存 · 将自动沿用"):
         saved?"请输入新密钥，点击使用后生效":string.IsNullOrEmpty(data.YoudaoSecret)?"应用密钥":"应用 ID 已更改，请输入对应的新密钥";
       keyLabel.Foreground=B(saved&&!replacing?teal:gray);
       Reveal(edit,saved&&!replacing);Reveal(keep,saved&&replacing);Reveal(remove,saved&&!replacing);
       Reveal(key,!saved||replacing);
     };
     edit.Click+=delegate{replacing=true;refresh();key.Focus();};
     keep.Click+=delegate{key.Clear();replacing=false;refresh();};
     app.TextChanged+=delegate{refresh();};
     var keyRow=Pair(keyLabel,Group(edit,keep,M(remove,4)));
     Add(form,keyRow,0,5);Add(form,key,0,5);refresh();
     var choices=new ComboBox{ItemsSource=new[]{"Windows 自动代理","系统兼容连接","仅有道直连（不用代理）","本机 HTTP 代理"},Height=33,Tag="YoudaoRoute",
       VerticalContentAlignment=VerticalAlignment.Center,SelectedIndex=hub.YoudaoRoute==Plan.YoudaoWindows?0:hub.YoudaoRoute==Plan.YoudaoCompatible?1:hub.YoudaoRoute==Plan.YoudaoDirect?2:3};
     AutomationProperties.SetName(choices,"有道连接方式");
     var address=Input(hub.YoudaoRoute>0?hub.YoudaoRoute.ToString():"",13);address.MaxLength=5;
     AutomationProperties.SetName(address,"有道本机 HTTP 代理端口");
     var addressBox=Pair(T("127.0.0.1  端口",12.5,gray),Hint(address,"仅填写已知的 HTTP 端口"));
     address.Width=190;
     Add(form,T("有道连接方式  ·  本次启动有效，与 GPT 独立",12.5,gray),6,5);
     var check=Btn("检测有道连接",()=>{},"outline","",10,12.5);
     Add(form,Pair(choices,M(check,6)));Add(form,addressBox,5,0);Add(you,form);
     var report=T("",12.5,muted);report.Tag="YoudaoProbeStatus";
     Action<string,bool> show=(s,warning)=>{report.Text=s;report.Foreground=B(warning?amber:teal);report.BringIntoView();};
     Action reset=()=>{
       Reveal(addressBox,choices.SelectedIndex==3);
       report.Text="检测只访问有道接口，不发送密钥或论文。";report.Foreground=B(muted);
     };
     choices.SelectionChanged+=delegate{reset();};address.TextChanged+=delegate{reset();};reset();
     Func<int> readRoute=()=>{
       if(choices.SelectedIndex==0)return Plan.YoudaoWindows;
       if(choices.SelectedIndex==1)return Plan.YoudaoCompatible;
       if(choices.SelectedIndex==2)return Plan.YoudaoDirect;
       int port=Plan.PortValue(address.Text);
       if(port==0)throw new CloudFailure("请填写已知的本机 HTTP 代理端口，或选择 Windows 自动代理。");
       return port;
     };
     var stop=Btn("取消检测",()=>{if(connecting!=null)connecting.Cancel();},"link","",6,12.5);Reveal(stop,false);
     Add(you,Pair(report,stop),7,5);
     var actions=Stack();
     check.Click+=async delegate{
       if(connecting!=null)return;
       var cts=new CancellationTokenSource();connecting=cts;var token=cts.Token;
       try{
         int route=readRoute();
         form.IsEnabled=false;actions.IsEnabled=false;Reveal(stop,true);
         show("正在检测有道连接…",false);
         string result="";CloudFailure first=null;
         try{result=await hub.CheckYoudao(route,token);}
         catch(CloudFailure err){
           if(route!=Plan.YoudaoWindows||token.IsCancellationRequested||
              (err.Code!="youdao_network"&&err.Code!="youdao_reply"))throw;
           first=err;
         }
         if(first!=null){
           // Only anonymous GET can fall back. Direct/loopback connections require explicit selection.
           token.ThrowIfCancellationRequested();
           if(!closed)show("Windows 自动代理未连通，正在检测系统兼容连接…",false);
           try{result=await hub.CheckYoudao(Plan.YoudaoCompatible,token);}
           catch(CloudFailure second){
             throw new CloudFailure(first.Message.Split('\n')[0]+"\n"+second.Message.Split('\n')[0]+"\n请检查网络，或手动选择有道可用的连接方式。","youdao_probe");
           }
           token.ThrowIfCancellationRequested();
           if(!closed)choices.SelectedIndex=1;
           result+=" 已选兼容连接，点击下方按钮启用。";
         }
         if(!closed&&!token.IsCancellationRequested)show(result,false);
       }catch(Exception ex){
         if(closed)return;
         var msg=token.IsCancellationRequested?"已取消检测，设置未改变。":Plan.Info(ex);
         if(!token.IsCancellationRequested&&choices.SelectedIndex==0)msg=msg.Replace("请打开「有道设置」检测连接，或改用其他连接方式。","可选「系统兼容连接」再检测。");
         show(msg,true);
       }finally{
         if(connecting==cts)connecting=null;cts.Dispose();
         form.IsEnabled=true;actions.IsEnabled=true;Reveal(stop,false);
       }
     };
     Action<bool> use=medicine=>{
       if(connecting!=null)return;
       try{
         if(replacing&&string.IsNullOrWhiteSpace(key.Password)){show("填写新密钥或点「沿用原密钥」。",true);return;}
         hub.SaveYoudao(app.Text,canReuse()&&!replacing?"":key.Password,readRoute());
       }catch(Exception e){show(Plan.Info(e),true);return;}
       key.Clear();ClosePopup();ApplyEngine(medicine?Plan.Medicine:Plan.Youdao);
     };
     remove.Click+=delegate{
       if(MessageBox.Show(this,"清除本机的有道应用 ID 和密钥？下次使用需要重新填写。","清除有道凭据",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
       try{hub.ForgetYoudao();if(IsYoudao(Engine.Model))ApplyEngine("");Accounts("已清除有道凭据。",true);}
       catch(Exception e){show(Plan.Info(e),true);}
     };
     Add(actions,T((hub.SessionOnly?"凭据仅在本次运行有效。":"点击使用会保存凭据并启用翻译。")+"双语阅读会提交当前页文字，可能计费。医学模式需单独开通。",12,gray),0,7);
     Add(actions,Group(Btn("使用通用翻译",()=>use(false),"main","",11,13),M(Btn("使用医学翻译",()=>use(true),"outline","",11,13),8)));
     Add(you,actions);
     var expand=new Expander{Header="有道智云    ·    通用与医学翻译",Content=you,Foreground=B(ink),FontSize=13.5,IsExpanded=scrollToPanel||IsYoudao(Engine.Model)};
     var card=Box(expand,white,12,8,line);
     if(scrollToPanel)card.Loaded+=delegate{card.BringIntoView();};
     return card;
   }
 }
}
