using System;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using System.Linq;
using System.IO;
using JsonMap=System.Collections.Generic.Dictionary<string,object>;

namespace PaperMind{
 // Never retry an authorization-code exchange, refresh or inference POST.
 sealed class NetworkBridge:HttpMessageHandler{
   readonly HttpMessageInvoker native=new HttpMessageInvoker(new WindowsWire());
   readonly HttpMessageInvoker legacy=SystemClient(0);
   readonly HttpMessageInvoker direct=SystemClient(0,false);
   HttpMessageInvoker local;
   public bool WindowsFirst=true;
   public int Port{get;private set;}
   public string Label{get{return Port!=0?"本机 HTTP 代理":WindowsFirst?"Windows 自动代理":"Windows 兼容连接";}}
   static HttpMessageInvoker SystemClient(int port,bool proxy=true){
     var h=new HttpClientHandler{AllowAutoRedirect=false,UseCookies=false,UseDefaultCredentials=false,UseProxy=proxy,AutomaticDecompression=DecompressionMethods.GZip|DecompressionMethods.Deflate};
     if(port!=0)h.Proxy=new WebProxy(new Uri("http://127.0.0.1:"+port+"/"),false);
     return new HttpMessageInvoker(h);
   }
   public string NextConnection(Exception error){
     if(Port!=0)return "";
     var failure=error as CloudFailure;
     if((failure!=null&&failure.Code.StartsWith("winhttp_"))||error is HttpRequestException||error is WebException||error is IOException||error is OperationCanceledException){
       WindowsFirst=!WindowsFirst;
       return "下次手动重试会优先使用"+Label+"。";
     }
     return "";
   }
   public void Choose(int port){
     if(port==Port)return;
     if(local!=null){local.Dispose();local=null;}
     if(port!=0)local=SystemClient(port);
     Port=port;WindowsFirst=true;
   }
   protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage req,CancellationToken token){
     var url=req.RequestUri;
     if(url.Scheme!="https"||url.Port!=443||url.UserInfo!="")throw new CloudFailure("服务地址必须使用受信任的 HTTPS 连接。");
     req.Headers.ExpectContinue=false;
     if(url.Host=="api.deepseek.com"&&(url.AbsolutePath=="/models"||url.AbsolutePath=="/chat/completions"))return legacy.SendAsync(req,token);
     if(url.Host=="openapi.youdao.com"){
       if(!Plan.IsYoudaoUrl(url)||req.Headers.Authorization!=null||req.Headers.ProxyAuthorization!=null||
           (req.Method!=HttpMethod.Get&&req.Method!=HttpMethod.Post))
         throw new CloudFailure("有道请求地址或身份信息无效。");
       object setting;
       if(!req.Properties.TryGetValue(Plan.YoudaoRouteKey,out setting)||!(setting is int))throw new CloudFailure("未选择有道连接方式。");
       int routeId=(int)setting;
       Plan.ValidateYoudaoRoute(routeId);
       if(routeId==Plan.YoudaoWindows)return native.SendAsync(req,token);
       if(routeId==Plan.YoudaoCompatible)return legacy.SendAsync(req,token);
       if(routeId==Plan.YoudaoDirect)return direct.SendAsync(req,token);
       return ThroughYoudaoProxy(routeId,req,token);
     }
     if(url.Host!="auth.openai.com"&&url.Host!="api.openai.com")throw new CloudFailure("未知的连接地址。");
     var route=local??(WindowsFirst?native:legacy);
     return route.SendAsync(req,token);
   }
   // A one-off user-selected loopback proxy is scoped to Youdao. Never inherit the GPT proxy.
   static async Task<HttpResponseMessage> ThroughYoudaoProxy(int port,HttpRequestMessage request,CancellationToken token){
     using(var client=SystemClient(port)){
       var response=await client.SendAsync(request,token).ConfigureAwait(false);
       try {
         if(response.Content!=null)await response.Content.LoadIntoBufferAsync(4194304).ConfigureAwait(false);
         token.ThrowIfCancellationRequested();
         return response;
       }catch{response.Dispose();throw;}
     }
   }
   protected override void Dispose(bool disposing){
     if(disposing){native.Dispose();legacy.Dispose();direct.Dispose();if(local!=null)local.Dispose();}base.Dispose(disposing);
   }
 }
 public sealed partial class Plan{
   readonly NetworkBridge bridge;
   JsonMap signingKeys;
   public int LocalPort{get{return bridge==null?0:bridge.Port;}}
   public string ModeName{get{return bridge==null?"测试连接":bridge.Label;}}
   public static int PortValue(string raw){
     raw=(raw??"").Trim();int port=0;
     if(raw=="")return 0;
     if(!raw.All(c=>c>='0'&&c<='9')||!int.TryParse(raw,out port)||port<1||port>65535)
        throw new CloudFailure("只填写本机 HTTP 代理端口（1–65535）。不使用时请留空。");
     return port;
   }
   void SetPort(int port){
     if(port<0||port>65535)throw new CloudFailure("代理端口无效。");
     if(bridge!=null)bridge.Choose(port);
   }
   string RetryHint(Exception error){return bridge==null?"":bridge.NextConnection(error);}
   static CloudFailure StepError(string stage,Exception e){
      var f=e as CloudFailure;
      return new CloudFailure(stage+" · "+Info(e),f==null?"":f.Code,f==null?0:f.Status);
   }
   static string NetworkInfo(Exception e){
      for(var v=e;v!=null;v=v.InnerException){
        var w=v as WebException;
        if(w!=null)switch(w.Status){
          case WebExceptionStatus.NameResolutionFailure:return "域名解析失败，请检查 DNS。";
          case WebExceptionStatus.ProxyNameResolutionFailure:return "系统代理地址无法解析。";
          case WebExceptionStatus.TrustFailure:case WebExceptionStatus.SecureChannelFailure:return "TLS 安全连接或证书校验失败，请检查系统时间和证书。";
          case WebExceptionStatus.Timeout:return "网络连接超时。";
          case WebExceptionStatus.ConnectFailure:return "无法连接服务或当前代理。";
          case WebExceptionStatus.ConnectionClosed:case WebExceptionStatus.ReceiveFailure:case WebExceptionStatus.SendFailure:return "网络连接被中断，请检查代理或当前网络。";
        }
        var sock=v as SocketException;
        if(sock!=null){
          if(sock.SocketErrorCode==SocketError.HostNotFound)return "无法解析服务域名。";
          if(sock.SocketErrorCode==SocketError.ConnectionRefused)return "目标拒绝连接，请核对本机代理是否可用。";
          if(sock.SocketErrorCode==SocketError.TimedOut)return "网络连接超时。";
          return "网络连接中断（Winsock "+sock.ErrorCode+"）。";
        }
        if(v is System.Security.Authentication.AuthenticationException)return "TLS 证书或协议验证失败，请检查 Windows 的时间和网络证书。";
      }
      return "";
   }
   async Task<JsonMap> PublicKeys(CancellationToken token){
     using(var limit=CancellationTokenSource.CreateLinkedTokenSource(token)){
       limit.CancelAfter(12000);
       var set=await Json(Request(Keys),limit.Token).ConfigureAwait(false);
       if(!ListOf(set,"keys").OfType<JsonMap>().Any(k=>Val(k,"kty")=="RSA"&&Val(k,"kid")!=""&&Val(k,"n")!=""&&Val(k,"e")!=""))throw new CloudFailure("公钥列表不完整，未继续登录。");
       return set;
     }
   }
   async Task<JsonMap> Prepare(int port,CancellationToken token){
      SetPort(port);signingKeys=null;string first="";
      int tries=bridge!=null&&port==0?2:1;
      for(int i=0;i<tries;i++){
        token.ThrowIfCancellationRequested();
        try{return await PublicKeys(token).ConfigureAwait(false);}
        catch(Exception e){
          token.ThrowIfCancellationRequested();
          string part=ModeName+" · "+Info(e);
          if(i+1==tries)throw new CloudFailure("授权服务 auth.openai.com 未连通，未打开浏览器。\n"+first+part+"\n请检查桌面应用的网络。如果浏览器使用本机 HTTP 代理，可在「连接设置」填写同一端口。");
          first=part+"\n";bridge.WindowsFirst=!bridge.WindowsFirst;
        }
      }
      throw new CloudFailure("未能连接 OpenAI 授权服务。");
   }
   // Both probes are anonymous. No cookies, bearer, email, document, or prompt is sent.
   public async Task<string> CheckNetwork(int port,CancellationToken token){
      await gate.WaitAsync(token).ConfigureAwait(false);
      try{
        await Prepare(port,token).ConfigureAwait(false);
        using(var timeout=CancellationTokenSource.CreateLinkedTokenSource(token)){
           timeout.CancelAfter(13000);
           string start="授权服务可达（"+ModeName+"）。";
           try{
              using(var req=Request(Resource+"/models"))
              using(var res=await http.SendAsync(req,HttpCompletionOption.ResponseHeadersRead,timeout.Token).ConfigureAwait(false)){
                 var status=(int)res.StatusCode;
                 if(status==401||status==200)return start+"模型接口可达。检测没有登录账号或使用额度。";
                 if(status==403)return start+"模型接口返回 HTTP 403，请检查网络和服务权限。";
                 if(status==407)return start+"模型接口的代理要求身份验证（HTTP 407）。";
                 return start+"模型接口返回 HTTP "+status+"。检测未验证会员权限。";
              }
           }catch(Exception e){token.ThrowIfCancellationRequested();throw StepError(start+"模型接口 api.openai.com 未连通",e);}
        }
      }finally{gate.Release();}
   }
 }
}
