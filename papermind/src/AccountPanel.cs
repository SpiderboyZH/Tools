using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace PaperMind{
 public partial class Reader{
   public Plan Connection{get;private set;}
   CancellationTokenSource connecting;
   bool externalAuto;
   void ManageUsage(){Process.Start(new ProcessStartInfo(Plan.Usage){UseShellExecute=true});}
   static void LoginInBrowser(string address){
     if(!Plan.LoginAddress(address))throw new CloudFailure("无法打开授权页。");
     Process.Start(new ProcessStartInfo(address){UseShellExecute=true});
   }
   public void ApplyEngine(string id){
     if(Plan.Online(id)){
       if(id==Plan.Gpt&&(Connection.Data.Current==null||!Connection.Data.Current.Ready))
         throw new CloudFailure("请先登录并获取可用模型。");
       if(id==Plan.DeepSeek&&Connection.Identity(id)=="")throw new CloudFailure("请先设置 DeepSeek API Key。");
       if(!Plan.BatchEngine(id)&&(Connection.Data.YoudaoId==""||Connection.Data.YoudaoSecret==""))throw new CloudFailure("请先设置有道翻译。");
     }
     string last=Engine.Model;lastConnection="";connectionWarning=false;
     DismissLookup();StopPage();Engine=new Language(Engine.Book,translator,id,Connection);
     if(last!=id||Engine.Online)externalAuto=false;
     SyncTranslationMode();
     if(Dual)RenderDual();
     if(P!=null&&Tab==2)Panels();
     Notice("当前翻译引擎为 "+Engine.Provider+"。"+(Engine.Online?"选中后按 Ctrl+T 发送文字。":""));
   }
   void PauseOnline(){
     CancelAI();ClearDraft();DismissLookup();
     if(Engine.Online){StopPage();Engine=new Language(Engine.Book,translator,"",Connection);externalAuto=false;SyncTranslationMode();if(Dual)RenderDual();}
     if(P!=null&&Tab==2)Panels();
   }
   string lastConnection="";bool connectionWarning;
   public void Accounts(string statusMessage="",bool showYoudao=false){
     if(statusMessage=="")statusMessage=lastConnection;
     if(busy||connecting!=null||exportJob!=null){Notice("有任务正在处理，请稍后重试。");return;}
     var hub=Connection;var data=hub.Data;var current=data.Current;
     var mainBox=M(Stack(),22,16);
     var status=T(statusMessage,12.8,connectionWarning?amber:teal);if(hub.LocalProblem!=""){status.Text=hub.LocalProblem;status.Foreground=B(amber);}
     Add(mainBox,Pair(T("翻译与账号",18,ink,true),Badge("正在使用   "+Shelf.Clip(Engine.Provider,32),teal,mint)),0,6);
     Add(mainBox,T("登录只连接账号。启用在线翻译后，划译会发送所选文字，双语阅读与导出会发送相应页面的文字。退出软件后恢复离线翻译。",13,gray),0,10);
     if(hub.SessionOnly)Add(mainBox,T("当前 Windows 会话无法加密保存。凭据、缓存和问答只在本次运行期间保留，重要回答请存为笔记。",12.5,amber),0,5);
     var loading=Stack();var cover=Box(loading,pale,13,8);cover.Visibility=Visibility.Collapsed;
     var working=T("",13,accent,true);Add(loading,working,0,7);
     var abort=Btn("取消等待",()=>{if(connecting!=null)connecting.Cancel();},"outline","",8,12.5);Add(loading,abort);
     Add(mainBox,cover,0,7);
     Action statusSize=()=>{status.Visibility=string.IsNullOrEmpty(status.Text)?Visibility.Collapsed:Visibility.Visible;};
     statusSize();Add(mainBox,status,0,7);
     Action<string> invalid=message=>{status.Text=message;status.Foreground=B(amber);statusSize();status.BringIntoView();};
     var controls=Stack();Add(mainBox,controls);
     var area=Stack();var active=current!=null&&current.Allowed;
     var probe=Btn("检测连接",()=>{},"outline","",9,12.5);
     Add(area,Pair(T("ChatGPT 会员",15,ink,true),Group(probe,Btn("管理用量",ManageUsage,"link","",7,12.5))),0,5);
     Add(area,T(active?"已授权   "+current.Label:"通过 OpenAI 官方网页授权。无需 API Key，符合条件的请求使用套餐额度或你明确允许的点数。",13,active?teal:gray),0,9);
     var picker=new ComboBox{Height=33,FontSize=13,VerticalContentAlignment=VerticalAlignment.Center};
     foreach(var v in data.Accounts)picker.Items.Add(v);
     picker.Items.Add("添加其他 ChatGPT 账号");picker.SelectedIndex=current!=null?data.Accounts.IndexOf(current):0;
     if(data.Accounts.Count>0)Add(area,picker,2,8);
     var login=Btn("Continue with ChatGPT",()=>{},"outline","",13,13);
     var retrieve=Btn("刷新模型",()=>{},"link","",7,12.5);
     var logout=Btn("退出登录",()=>{},"small","",6,12.5);
     var choose=Btn("切换账号",()=>{},"link","",6,12.5);
     Add(area,Group(login,M(retrieve,6),M(choose,3),logout),0,8);
     Func<PlanAccount> selected=()=>picker.SelectedItem as PlanAccount;
     var enabled=Stack();Add(area,enabled);
     var models=new ComboBox{Height=33,VerticalContentAlignment=VerticalAlignment.Center,FontSize=13};
     if(current!=null&&current.Ready){
        foreach(var m in current.Models)models.Items.Add(m);
        models.SelectedItem=current.Models.First(m=>m.Slug==current.Selected);
        Add(enabled,T("可用模型",12.5,gray),0,4);Add(enabled,models,0,8);
        var apply=Btn("使用 ChatGPT 翻译",()=>{},"main","",12,13);
        var askOnly=Btn("仅用于问答",()=>{},"outline","",11,13);
        Add(enabled,Group(apply,M(askOnly,8)),0,5);
        Add(enabled,T("重复译文优先使用缓存。自动划译需在阅读页另行勾选。请勿提交可识别个人身份的资料。",12.5,muted));
        Action<bool> use=translate=>{
          var modelChoice=models.SelectedItem as PlanModel;if(modelChoice==null)return;
          CancelAI();current.Selected=modelChoice.Slug;hub.Persist();ClosePopup();
          if(translate)ApplyEngine(Plan.Gpt);else if(Engine.Model==Plan.Gpt)ApplyEngine("");
          if(!translate&&P!=null){useLocal=false;if(Mode!=0)HomeOpen(P);ShowTab(2);Notice("已打开本篇问答。仅在点击发送时向 ChatGPT 提交内容。");}
        };
        apply.Click+=delegate{try{use(true);}catch(Exception ex){invalid(Plan.Info(ex));}};
        askOnly.Click+=delegate{try{use(false);}catch(Exception ex){invalid(Plan.Info(ex));}};
     }
     Action select=()=>{
       var a=selected();bool signed=a!=null&&a.Access!="";
       retrieve.Visibility=signed&&a.Allowed&&a==current?Visibility.Visible:Visibility.Collapsed;
       choose.Visibility=signed&&a.Allowed&&a!=current?Visibility.Visible:Visibility.Collapsed;
       logout.Visibility=signed?Visibility.Visible:Visibility.Collapsed;
       enabled.Visibility=a==current&&active?Visibility.Visible:Visibility.Collapsed;
     };
     picker.SelectionChanged+=delegate{select();};select();
     var network=Stack();var portBox=Input(hub.LocalPort==0?"":hub.LocalPort.ToString(),13);portBox.MaxLength=5;
     Add(network,T("默认跟随 Windows 网络配置。若你的浏览器使用已知的本机 HTTP 代理，可填写它的端口，点「检测连接」应用。留空恢复自动，仅本次启动有效。",12.5,gray),6,6);
     Add(network,Pair(T("127.0.0.1  本机端口",12.5,gray),Hint(portBox,"留空自动")),0,6);portBox.Width=126;
     Add(network,T("仅访问 OpenAI 官方服务。检测不发送账号、授权码或论文，不消耗模型额度。",12,muted),0,3);
     Add(area,new Expander{Header="连接设置    ·    "+hub.ModeName,Content=network,Foreground=B(gray),FontSize=12.5,IsExpanded=hub.LocalPort>0||connectionWarning},6,0);
     Add(controls,Box(area,"#F7F8FE",14,9,line),0,10);
     var simple=Stack();
     Add(simple,Pair(T("内置离线翻译",14,ink,true),Btn("切换离线",()=>{ClosePopup();ApplyEngine("");},"outline","",10,13)),0,4);
     Add(simple,T("在本机英译中，无需账号。登录 ChatGPT 后也能继续使用。",12.5,gray));
     Add(controls,Box(simple,white,12,8,line),0,9);
     Add(controls,YoudaoPanel(showYoudao),0,9);
     Add(controls,Pair(Single("DeepSeek  ·  "+(string.IsNullOrEmpty(data.DeepKey)?"未设置":data.DeepModel),13,ink),Btn("配置 DeepSeek",DeepSettings,"link","",5,13)),0,8);
     var wipe=Btn("清空翻译缓存",()=>{},"small","",6,12.5);
     Add(controls,Pair(Btn("术语与本机模型",()=>TranslationSettings(),"link","",4,13),wipe));
     if(!hub.SessionOnly)Add(controls,T("授权凭据、译文缓存和逐篇问答由当前 Windows 用户加密保存，均不进入文献库备份。",12,muted),10,1);
     Action<int> run=async operation=>{
       if(connecting!=null)return;
       int port=hub.LocalPort;
       if(operation!=3&&operation!=2)try{port=Plan.PortValue(portBox.Text);}catch(CloudFailure err){invalid(err.Message);return;}
       var target=selected();var cts=new CancellationTokenSource();connecting=cts;var ct=cts.Token;
       if(operation==3||(operation!=4&&Engine.Model==Plan.Gpt))PauseOnline();
       else if(operation!=4){CancelAI();ClearDraft();}
       controls.IsEnabled=false;cover.Visibility=Visibility.Visible;status.Text="";statusSize();cover.BringIntoView();
       working.Text=operation==4?"正在检测 OpenAI 授权服务和模型接口…":operation==0?"正在检查官方授权服务…":operation==2?"正在退出所选账号…":operation==3?"正在清空翻译缓存…":"正在读取账号可用的模型…";
       string feedback="";bool welcome=false;bool warn=false;
       try{
         if(operation==4){
           feedback=await hub.CheckNetwork(port,ct);warn=feedback.Contains("HTTP ");
         }else if(operation==2){
           cts.CancelAfter(18000);bool revoked=await hub.Logout(target,ct);
           feedback=revoked?"已退出，当前账号的登录凭据已清除。":"本机凭据已清除。远端撤销未确认，可在 ChatGPT 设置里断开连接。";warn=!revoked;
         }else if(operation==3){if(Dual){PauseBook();StopPage();ForgetReadingQueue();}await hub.ClearCache();if(Dual){AttachReadingQueue();UpdateBookProgress();}feedback="已清空译文缓存。笔记和逐篇问答不受影响。";}
         else{
           if(operation==0){
             var progress=new Progress<string>(note=>{if(connecting==cts)working.Text=note;});
             target=await hub.Login(target,address=>Dispatcher.Invoke(new Action(()=>{ct.ThrowIfCancellationRequested();LoginInBrowser(address);})),ct,progress,port);
           }
           if(target!=null&&target.Allowed){
             working.Text="已验证账号，正在获取模型列表…";await hub.Models(target,ct,port);
             if(!data.Welcomed){data.Welcomed=true;hub.Persist();welcome=true;}
             feedback="账号已连接。选择模型后，可启用翻译或仅用于问答。";
           }else{warn=true;feedback="账号已登录，未授权使用套餐额度。可再次点登录进行授权。";}
         }
       }catch(Exception ex){feedback=Plan.Info(ex);warn=true;}
       finally{
         if(connecting==cts)connecting=null;cts.Dispose();
         if(!closed&&shade!=null&&mainBox.IsVisible){
           if(P!=null&&Tab==2)Panels();
           connectionWarning=warn;lastConnection=feedback;
           if(operation==4){
             controls.IsEnabled=true;cover.Visibility=Visibility.Collapsed;
             status.Text=feedback;status.Foreground=B(warn?amber:teal);statusSize();status.BringIntoView();
           }else Accounts(feedback);
           if(welcome)MessageBox.Show(this,"你已授权 PaperMind 使用 ChatGPT 套餐。符合条件的翻译与问答会占用可用额度。可以在「管理用量」中查看或调整限制。","ChatGPT 已连接",MessageBoxButton.OK,MessageBoxImage.Information);
           Notice(feedback,warn);
         }
       }
     };
     probe.Click+=delegate{run(4);};login.Click+=delegate{run(0);};retrieve.Click+=delegate{run(1);};choose.Click+=delegate{run(1);};logout.Click+=delegate{run(2);};wipe.Click+=delegate{run(3);};
     Popup("服务设置",mainBox,575,()=>{if(connecting!=null)connecting.Cancel();});
   }
 }
}
