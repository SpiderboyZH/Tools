using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web;
using JsonMap=System.Collections.Generic.Dictionary<string,object>;

namespace PaperMind{
 public sealed partial class Plan{
   const string Authorize=Issuer+"/api/accounts/authorize",TokenUrl=Issuer+"/api/accounts/oauth/token",Keys=Issuer+"/.well-known/jwks.json";
   const string RevokeUrl=Issuer+"/api/accounts/oauth/revoke";
   static string Query(Dictionary<string,string> fields){
     return string.Join("&",fields.Select(k=>Uri.EscapeDataString(k.Key)+"="+Uri.EscapeDataString(k.Value)));
   }
   public static bool LoginAddress(string raw){
     Uri uri;
     return Uri.TryCreate(raw,UriKind.Absolute,out uri)&&uri.GetLeftPart(UriPartial.Path)==Authorize&&uri.UserInfo==""&&uri.Fragment=="";
   }
   async Task<JsonMap> CheckId(string id,string client,string nonce,string previous,CancellationToken token){
     var parts=id.Split('.');
     if(parts.Length!=3)throw new CloudFailure("登录服务没有返回有效的身份信息。");
     var header=Parse(Encoding.UTF8.GetString(Bytes(parts[0])));
     var kid=Val(header,"kid");
     if(Val(header,"alg")!="RS256"||kid=="")throw new CloudFailure("不支持此身份凭证，登录未完成。");
     var jwks=signingKeys??await PublicKeys(token).ConfigureAwait(false);
     signingKeys=null;
     var pub=ListOf(jwks,"keys").OfType<JsonMap>().FirstOrDefault(x=>Val(x,"kid")==kid&&Val(x,"kty")=="RSA"&&(Val(x,"use")==""||Val(x,"use")=="sig")&&(Val(x,"alg")==""||Val(x,"alg")=="RS256"));
     if(pub==null)throw new CloudFailure("没有找到匹配的 OpenAI 签名公钥。");
     using(var rsa=RSA.Create()){
       rsa.ImportParameters(new RSAParameters{Modulus=Bytes(Val(pub,"n")),Exponent=Bytes(Val(pub,"e"))});
       if(!rsa.VerifyData(Encoding.ASCII.GetBytes(parts[0]+"."+parts[1]),Bytes(parts[2]),HashAlgorithmName.SHA256,RSASignaturePadding.Pkcs1))throw new CloudFailure("未通过 OpenAI 身份校验。");
     }
     var claims=Parse(Encoding.UTF8.GetString(Bytes(parts[1])));
     long exp,nbf,iat;string sub=Val(claims,"sub");
     bool aud=Val(claims,"aud")==client||ListOf(claims,"aud").OfType<string>().Contains(client);
     if(!aud||Val(claims,"iss")!=Issuer||!long.TryParse(Val(claims,"exp"),out exp)||exp<=Now()||sub==""||
         (previous!=""&&sub!=previous)||(nonce!=null&&Val(claims,"nonce")!=nonce)||
         (Val(claims,"azp")!=""&&Val(claims,"azp")!=client)||(ListOf(claims,"aud").Length>1&&Val(claims,"azp")!=client)||
         (long.TryParse(Val(claims,"nbf"),out nbf)&&nbf>Now()+60)||(long.TryParse(Val(claims,"iat"),out iat)&&iat>Now()+60))
          throw new CloudFailure("身份、有效期或账号与本次登录不匹配，未替换已有连接。");
     return claims;
   }
   // A loopback-only listener avoids a URL reservation or administrator rights.
   static async Task<Dictionary<string,string>> Callback(TcpListener server,string state,CancellationToken token){
     string host="127.0.0.1:"+((IPEndPoint)server.LocalEndpoint).Port;
     using(token.Register(()=>server.Stop())){
       while(true){
         token.ThrowIfCancellationRequested();TcpClient peer;
         try{peer=await server.AcceptTcpClientAsync().ConfigureAwait(false);}
         catch{token.ThrowIfCancellationRequested();throw;}
         using(peer)using(var deadline=CancellationTokenSource.CreateLinkedTokenSource(token))
         using(deadline.Token.Register(()=>peer.Close())){
           deadline.CancelAfter(5000);
           try{
             var wire=peer.GetStream();byte[] data=new byte[24576];int size=0;string s="";
             while(size<data.Length&&!s.Contains("\r\n\r\n")){
               int n=await wire.ReadAsync(data,size,data.Length-size,deadline.Token).ConfigureAwait(false);if(n<1)break;
               size+=n;s=Encoding.ASCII.GetString(data,0,size);
             }
             var first=Regex.Match(s,@"^GET /auth/callback\?([^ \r\n]+) HTTP/1\.[01]\r\n");
             bool match=first.Success&&s.Contains("\r\n\r\n")&&s.Split(new[]{"\r\n"},StringSplitOptions.None).Any(h=>h.Equals("Host: "+host,StringComparison.OrdinalIgnoreCase));
             var args=HttpUtility.ParseQueryString(first.Groups[1].Value,Encoding.UTF8);
             match=match&&args["state"]==state&&(args["iss"]==null||args["iss"]==Issuer);
             string result=match?(args["error"]==null?"网页已将授权结果交给 PaperMind。请返回软件查看账号验证和模型列表，当前页面可以关闭。":"登录已取消，可以关闭此页面。"):"本次回调无效，请回到原登录页面。";
             byte[] body=Encoding.UTF8.GetBytes(result);
             byte[] head=Encoding.ASCII.GetBytes("HTTP/1.1 "+(match?"200 OK":"400 Bad Request")+"\r\nContent-Type: text/plain; charset=utf-8\r\nReferrer-Policy: no-referrer\r\nCache-Control: no-store\r\nContent-Security-Policy: default-src 'none'\r\nConnection: close\r\nContent-Length: "+body.Length+"\r\n\r\n");
             try{await wire.WriteAsync(head,0,head.Length).ConfigureAwait(false);await wire.WriteAsync(body,0,body.Length).ConfigureAwait(false);}catch(IOException){}
             if(match)return new Dictionary<string,string>{{"client",args["client_id"]??""},{"code",args["code"]??""},{"error",args["error"]??""}};
           }catch(IOException){}catch(ObjectDisposedException){}catch(OperationCanceledException){token.ThrowIfCancellationRequested();}
         }
       }
     }
   }
   static void Tokens(PlanAccount a,JsonMap data,bool refresh){
     var access=Val(data,"access_token");var renew=Val(data,"refresh_token");var id=Val(data,"id_token");int life;
     if(access==""||Regex.IsMatch(access,@"\s")||(!string.IsNullOrEmpty(Val(data,"token_type"))&&!Val(data,"token_type").Equals("Bearer",StringComparison.OrdinalIgnoreCase)))
       throw new CloudFailure("OpenAI 未返回有效的授权凭证，请重试。");
     if(!int.TryParse(Val(data,"expires_in"),out life)||life<1)life=3600;
     a.Access=access;a.Until=Now()+life;
     if(renew!=""||!refresh)a.Refresh=renew;
     if(id!="")a.Id=id;
     if(!refresh||data.ContainsKey("scope"))a.Scope=Val(data,"scope");
   }
   public async Task<PlanAccount> Login(PlanAccount previous,Action<string> browser,CancellationToken cancel,IProgress<string> progress=null,int port=-1){
     await gate.WaitAsync(cancel).ConfigureAwait(false);
     try{
       Persist();
       if(progress!=null)progress.Report("1 / 4    正在检查 OpenAI 授权服务…");
       signingKeys=await Prepare(port<0?LocalPort:port,cancel).ConfigureAwait(false);
       cancel.ThrowIfCancellationRequested();
       if(progress!=null)progress.Report("2 / 4    请在官方网页授权。保持此窗口打开，授权后自动继续。");
       using(var deadline=CancellationTokenSource.CreateLinkedTokenSource(cancel)){
         deadline.CancelAfter(TimeSpan.FromMinutes(4));var token=deadline.Token;
         var state=RandomId();var nonce=RandomId();var verifier=RandomId();
         var local=new TcpListener(IPAddress.Loopback,0);local.ExclusiveAddressUse=true;
         local.Start(3);
         var callback="http://127.0.0.1:"+((IPEndPoint)local.LocalEndpoint).Port+"/auth/callback";
         var fields=new Dictionary<string,string>{{"client_id",previous==null?Dynamic:previous.Client},{"ext_agent_host_id",Data.Host},{"response_type","code"},{"redirect_uri",callback},
           {"scope","openid profile email offline_access resource.invoke "+UseScope},{"resource",Resource},{"state",state},{"nonce",nonce},{"code_challenge_method","S256"},{"code_challenge",Challenge(verifier)}};
         if(previous==null)fields["agent_name_hint"]="PaperMind";
         else{
           if(previous.Mail!="")fields["login_hint"]=previous.Mail;
           if(previous.Id!=""&&previous.Id.Length<5000)fields["id_token_hint"]=previous.Id;
           if(previous.Access!=""&&!previous.Allowed)fields["prompt"]="consent";
         }
         Dictionary<string,string> response;
         try{
           browser(Authorize+"?"+Query(fields));
           try{response=await Callback(local,state,token).ConfigureAwait(false);}
           catch(OperationCanceledException){cancel.ThrowIfCancellationRequested();throw new CloudFailure("等待网页回调超时。请重新登录，在 4 分钟内完成授权，并保持此窗口打开。");}
         }finally{local.Stop();}
         if(response["error"]!="")throw Problem(0,new JsonMap{{"error",response["error"]}});
         string client=response["client"];
         if(previous!=null&&client=="")client=previous.Client;
         if(!Regex.IsMatch(client,"^[a-zA-Z0-9._-]{3,250}$")||client==Dynamic||response["code"]==""||response["code"].Contains(",")||
            (previous!=null&&client!=previous.Client))throw new CloudFailure("本次回调的客户端或授权码无效。");
         var body=new Dictionary<string,string>{{"grant_type","authorization_code"},{"client_id",client},{"code",response["code"]},{"code_verifier",verifier},{"redirect_uri",callback},{"resource",Resource}};
         if(progress!=null)progress.Report("3 / 4    已收到浏览器回调，正在换取登录凭据…");
         JsonMap grant;
         try{grant=await Json(Request(TokenUrl,"",new FormUrlEncodedContent(body)),token).ConfigureAwait(false);}
         catch(Exception failure){
           cancel.ThrowIfCancellationRequested();
           var e=failure as CloudFailure;
           if(previous==null&&(e==null||e.Status==0||e.Code=="invalid_grant")&&!Data.Accounts.Any(it=>it.Client==client)){
             Data.Accounts.Add(new PlanAccount{Client=client});Persist();
           }
           string previousMode=ModeName;string hint=RetryHint(failure);
           throw StepError("已收到回调，换取登录凭据失败（auth.openai.com · "+previousMode+"）。"+hint+"请重新登录",failure);
         }
         if(progress!=null)progress.Report("4 / 4    正在核对账号身份和授权范围…");
         var old=Data.Accounts.FirstOrDefault(x=>x.Client==client);
         JsonMap claims;
         try{claims=await CheckId(Val(grant,"id_token"),client,nonce,old==null?"":old.Subject,token).ConfigureAwait(false);}
         catch(Exception error){cancel.ThrowIfCancellationRequested();throw StepError("已收到凭据，身份校验未通过",error);}
         var candidate=new PlanAccount{Client=client,Mail=Val(claims,"email"),Subject=Val(claims,"sub"),Selected=old==null?"":old.Selected};
         Tokens(candidate,grant,false);
         token.ThrowIfCancellationRequested();
         if(old!=null)Data.Accounts.Remove(old);Data.Accounts.Add(candidate);Data.Active=client;Persist();
         return candidate;
       }
     }finally{signingKeys=null;gate.Release();}
   }
   async Task Refresh(PlanAccount a,CancellationToken token){
     if(a==null||a.Access=="")throw new CloudFailure("请先登录 ChatGPT。");
     if(!a.Allowed)throw new CloudFailure("已登录，但尚未授权此应用使用套餐额度。");
     if(a.Until>Now()+90)return;
     if(a.Refresh=="")throw new CloudFailure("本次登录已到期，请重新登录。");
     try{
       var p=new Dictionary<string,string>{{"grant_type","refresh_token"},{"client_id",a.Client},{"refresh_token",a.Refresh},{"resource",Resource}};
       var g=await Json(Request(TokenUrl,"",new FormUrlEncodedContent(p)),token).ConfigureAwait(false);
       if(Val(g,"id_token")!="")await CheckId(Val(g,"id_token"),a.Client,null,a.Subject,token).ConfigureAwait(false);
       Tokens(a,g,true);Persist();
       if(!a.Allowed)throw new CloudFailure("续期后未获得套餐使用权限，请重新授权。");
     }catch(CloudFailure e){
       if(e.Code=="invalid_grant"||e.Code=="token_revoked"||e.Code=="refresh_token_reused"||e.Code=="refresh_token_expired"){a.Forget();Persist();}
       throw;
     }
   }
   public async Task Models(PlanAccount a,CancellationToken token,int port=-1){
     await gate.WaitAsync(token).ConfigureAwait(false);
     try{
       if(a==null||!Data.Accounts.Contains(a))throw new CloudFailure("请先选择一个已登录账号。");
       if(port>=0)SetPort(port);
       try{await Refresh(a,token).ConfigureAwait(false);}
       catch(Exception ex){token.ThrowIfCancellationRequested();throw StepError("登录续期未完成",ex);}
       JsonMap info;
       try{info=await Json(Request(Resource+"/models",a.Access),token).ConfigureAwait(false);}
       catch(Exception ex){token.ThrowIfCancellationRequested();throw StepError("账号已授权，读取模型失败（api.openai.com）。"+RetryHint(ex)+"请点「刷新模型」",ex);}
       var items=ListOf(info,"models").OfType<JsonMap>().Where(x=>Val(x,"visibility")=="list"&&Val(x,"slug")!="")
         .Select(x=>new PlanModel{Slug=Val(x,"slug"),Title=Val(x,"display_name")}).ToList();
       if(items.Count==0)throw new CloudFailure("账号没有返回可用模型。请检查会员授权和工作区设置。");
       a.Models=items;if(!items.Any(x=>x.Slug==a.Selected))a.Selected=items[0].Slug;Data.Active=a.Client;Persist();
     }finally{gate.Release();}
   }
   public async Task<bool> Logout(PlanAccount a,CancellationToken token){
     await gate.WaitAsync(token).ConfigureAwait(false);
     try{
       bool success=false;
       if(a.Refresh!="")for(int i=0;i<2;i++){
         try{
           if(i>0)await Task.Delay(550,token).ConfigureAwait(false);
           var p=new Dictionary<string,string>{{"token",a.Refresh},{"token_type_hint","refresh_token"},{"client_id",a.Client}};
           using(var req=Request(RevokeUrl,"",new FormUrlEncodedContent(p)))using(var r=await http.SendAsync(req,token).ConfigureAwait(false)){
             success=r.StatusCode==HttpStatusCode.OK;if((int)r.StatusCode<500)break;
           }
         }catch(OperationCanceledException){break;}catch(HttpRequestException){}
       }
       a.Forget();if(Data.Active==a.Client)Data.Active="";Persist();return success;
     }finally{gate.Release();}
   }
 }
}
