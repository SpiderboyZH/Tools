using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using JsonMap=System.Collections.Generic.Dictionary<string,object>;

namespace PaperMind{
 public sealed partial class Plan{
   // One budget for all uncached Youdao translation calls on this app instance.
   // Wait outside the model/cache gate so ChatGPT Q&A stays available.
   readonly SemaphoreSlim youdaoQueue=new SemaphoreSlim(1,1);
   readonly System.Diagnostics.Stopwatch youdaoClock=System.Diagnostics.Stopwatch.StartNew();
   long youdaoNext;
   int youdaoSpacing=1100;
   string youdaoLimit="";
   async Task WaitForYoudao(CancellationToken token,Action<string> status){
     int last=-1;
     while(true){
       token.ThrowIfCancellationRequested();
       long left=youdaoNext-youdaoClock.ElapsedMilliseconds;
       if(left<=0)return;
       int seconds=(int)((left+999)/1000);
       if(youdaoLimit!=""&&status!=null&&seconds!=last){
         last=seconds;status("有道限流 "+youdaoLimit+" · "+seconds+" 秒后继续");
       }
       await Task.Delay((int)Math.Min(left,1000),token).ConfigureAwait(false);
     }
   }
   async Task<string> ScheduledYoudao(string text,string provider,string profile,string id,bool spanish,CancellationToken token,Action<string> status){
     await youdaoQueue.WaitAsync(token).ConfigureAwait(false);
     try{
       for(int attempt=0;;attempt++){
         // Cache hits cost no calls and have no cooldown.
         await gate.WaitAsync(token).ConfigureAwait(false);
         try{
           VerifyAccount(provider,profile);
           string old=Cached(id);if(!string.IsNullOrWhiteSpace(old))return old;
         }finally{gate.Release();}
         await WaitForYoudao(token,status).ConfigureAwait(false);
         await gate.WaitAsync(token).ConfigureAwait(false);
         try{
           token.ThrowIfCancellationRequested();VerifyAccount(provider,profile);
           if(youdaoLimit!=""&&status!=null)status("有道继续翻译");
           youdaoLimit="";youdaoNext=youdaoClock.ElapsedMilliseconds+Math.Max(RuleMinimumMs,youdaoSpacing);
           try{
             // Build a new signed form only after waiting. No form is replayed.
             string answer=await YoudaoCall(text,provider==Medicine,token,spanish).ConfigureAwait(false);
             token.ThrowIfCancellationRequested();VerifyAccount(provider,profile);
             youdaoSpacing=Math.Max(1100,youdaoSpacing-100);
             Remember(id,answer);return answer;
           }catch(CloudFailure ex){
             // Only a definite frequency rejection can trigger another POST.
             // A dropped connection, HTTP error, bad key or quota failure stops here.
             if(ex.Code!="youdao_411"&&ex.Code!="youdao_412")throw;
             token.ThrowIfCancellationRequested();
             youdaoLimit=ex.Code.Substring(7);
             youdaoSpacing=Math.Min(4000,youdaoSpacing+600);
             int delay=attempt>=3?30:(ex.Code=="youdao_412"?6:3)<<attempt;
             youdaoNext=youdaoClock.ElapsedMilliseconds+delay*1000L;
             if(attempt>=3)throw new CloudFailure("有道仍在限流（"+youdaoLimit+"）。已暂停，请稍后继续，或切换到离线翻译。",ex.Code);
           }
         }finally{gate.Release();}
       }
     }finally{youdaoQueue.Release();}
   }
   const string YoudaoEndpoint="https://openapi.youdao.com/api";
   internal const string YoudaoRouteKey="PaperMind.Youdao.Route";
   public const int YoudaoWindows=0,YoudaoCompatible=-1,YoudaoDirect=-2;
   // Positive values are explicitly selected localhost HTTP proxy ports. Not persisted.
   public int YoudaoRoute{get;private set;}
   internal static bool IsYoudaoUrl(Uri uri){
     return uri.IsAbsoluteUri&&uri.Scheme=="https"&&uri.Host=="openapi.youdao.com"&&uri.Port==443&&
       uri.UserInfo==""&&uri.PathAndQuery=="/api"&&uri.Fragment=="";
   }
   internal static void ValidateYoudaoRoute(int id){
     if(id<YoudaoDirect||id>65535)throw new CloudFailure("有道连接方式或本机代理端口无效。");
   }
   public static string YoudaoRouteName(int route){
     return route==YoudaoWindows?"Windows 自动代理":route==YoudaoCompatible?"系统兼容连接":route==YoudaoDirect?"仅有道直连":"有道本机 HTTP 代理";
   }
   public void SaveYoudao(string id,string secret,int route){
     ValidateYoudaoRoute(route);
     id=(id??"").Trim();secret=(secret??"").Trim();
     string oldId=Data.YoudaoId,oldSecret=Data.YoudaoSecret;
     if(id==oldId&&secret=="")secret=oldSecret;
     if(id==""||secret=="")throw new CloudFailure(id!=oldId&&oldSecret!=""?"应用 ID 已改变，请输入与新 ID 对应的应用密钥。":"请填写有道智云的应用 ID 和应用密钥。");
     if(id!=oldId||secret!=oldSecret)StoreYoudao(id,secret);
     YoudaoRoute=route;
   }
   public void ForgetYoudao(){
     StoreYoudao("","");YoudaoRoute=YoudaoWindows;
   }
   void StoreYoudao(string id,string secret){
     string oldId=Data.YoudaoId,oldSecret=Data.YoudaoSecret;
     try{Data.YoudaoId=id;Data.YoudaoSecret=secret;Persist();}
     catch{Data.YoudaoId=oldId;Data.YoudaoSecret=oldSecret;throw;}
   }
   static HttpRequestMessage YoudaoRequest(int route,HttpContent content=null){
     ValidateYoudaoRoute(route);
     var req=Request(YoudaoEndpoint,"",content);
     req.Properties[YoudaoRouteKey]=route;
     req.Headers.ExpectContinue=false;
     return req;
   }
   static CloudFailure YoudaoApiError(string code){
     string help;
     switch(code){
       case "101":case "113":help="请求参数或译文内容缺失。";break;
       case "102":help="所选服务不支持这组语言。";break;
       case "103":help="文字过长，请缩短选区再试。";break;
       case "108":help="应用 ID 无效。请从有道智云应用详情复制应用 ID，不要填写用户 UID。";break;
       case "110":help="请检查该应用是否已绑定文本翻译服务。";break;
       case "111":help="请检查有道智云开发者账号状态。";break;
       case "202":help="签名校验失败。请核对应用 ID 和应用密钥是否属于同一应用。";break;
       case "203":help="当前出口 IP 未获授权，请检查有道智云应用的 IP 限制。";break;
       case "205":help="应用的接入方式不匹配，请使用文本翻译 API 应用。";break;
       case "206":help="请求时间无效，请同步 Windows 日期、时间和时区。";break;
       case "207":help="有道拒绝了重复请求，请稍后手动重试。";break;
       case "310":help="该应用未开通领域翻译，请先使用通用翻译或在有道智云开通医学领域。";break;
       case "401":help="有道智云提示账户欠费，请检查余额和用量。";break;
       case "411":case "412":help="有道调用过于频繁，请稍后重试。";break;
       default:help="未取得译文，请检查有道智云服务状态。";break;
     }
     bool safe=Regex.IsMatch(code??"",@"\A[0-9]{1,8}\z");
     return new CloudFailure("有道"+(safe?"错误 "+code:"")+" · "+help,safe?"youdao_"+code:"youdao_reply");
   }
   static CloudFailure YoudaoHttp(int status){
     var help=status==407?"代理需要身份验证，请检查代理设置。":status==403?"服务或网关拒绝访问。":
       status==429?"调用频率过高，请稍后重试。":status>=300&&status<400?"服务被重定向，请检查网络登录状态。":
       status>=500?"服务或网络网关暂时不可用。":"请检查连接方式和有道服务状态。";
     return new CloudFailure("有道 HTTP "+status+" · "+help,"youdao_http",status);
   }
   static CloudFailure YoudaoConnectionError(Exception e,int route){
     var reason=e is OperationCanceledException?"连接超时。":Info(e);
     return new CloudFailure("有道连接失败（"+YoudaoRouteName(route)+"） · "+reason+
       "\n请打开「有道设置」检测连接，或改用其他连接方式。","youdao_network");
   }
   async Task<JsonMap> YoudaoResponse(int route,HttpContent payload,CancellationToken token){
     using(var timeout=CancellationTokenSource.CreateLinkedTokenSource(token)){
       timeout.CancelAfter(payload==null?9500:35000);
       try{
         using(var req=YoudaoRequest(route,payload))
         using(var response=await http.SendAsync(req,timeout.Token).ConfigureAwait(false)){
           int status=(int)response.StatusCode;
           var text=response.Content==null?"":await response.Content.ReadAsStringAsync().ConfigureAwait(false);
           JsonMap body=null;
           if(text.Length>0&&text.Length<=4194304)try{body=Parse(text);}catch(CloudFailure){}
           string code=Val(body,"errorCode");
           if(payload==null&&status==400&&(code=="101"||code=="108"||code=="113"))return body;
           if(!response.IsSuccessStatusCode){
             if(payload!=null&&Regex.IsMatch(code,@"\A[1-9][0-9]{1,7}\z")&&status==400)throw YoudaoApiError(code);
             throw YoudaoHttp(status);
           }
           if(!Regex.IsMatch(code,@"\A[0-9]{1,8}\z"))
             throw new CloudFailure("有道未返回预期的接口数据，请检查代理或网络登录页面。","youdao_reply");
           return body;
         }
       }catch(Exception ex){
         token.ThrowIfCancellationRequested();
         var failure=ex as CloudFailure;
         if(failure!=null&&failure.Code.StartsWith("youdao_",StringComparison.Ordinal))throw;
         throw YoudaoConnectionError(ex,route);
       }
     }
   }
   // Anonymous GET to the translation endpoint: no query, credentials, document or quota-bearing POST.
   public async Task<string> CheckYoudao(int route,CancellationToken token){
     ValidateYoudaoRoute(route);token.ThrowIfCancellationRequested();
     await YoudaoResponse(route,null,token).ConfigureAwait(false);
     token.ThrowIfCancellationRequested();
     return "有道接口可达（"+YoudaoRouteName(route)+"）。只检查网络，未验证密钥或额度。";
   }
   async Task<string> ReadYoudaoTranslation(Dictionary<string,string> form,CancellationToken token){
     var data=await YoudaoResponse(YoudaoRoute,new FormUrlEncodedContent(form),token).ConfigureAwait(false);
     string code=Val(data,"errorCode");
     if(code!="0")throw YoudaoApiError(code);
     var result=string.Join("\n",ListOf(data,"translation").OfType<string>()).Trim();
     if(result=="")throw new CloudFailure("有道返回了空译文，请缩短选区后重试。","youdao_empty");
     return result;
   }
 }
}
