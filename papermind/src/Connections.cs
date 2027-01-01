using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using JsonMap=System.Collections.Generic.Dictionary<string,object>;

namespace PaperMind{
 // Local credentials, conversations and cached translations are separate from the portable shelf.
 public static class LocalSecret {
   static readonly byte[] salt=Encoding.UTF8.GetBytes("PaperMind | personal | v3");
   public static bool Available(){
     try{
       byte[] test=Encoding.UTF8.GetBytes("PaperMind storage check");
       return test.SequenceEqual(ProtectedData.Unprotect(ProtectedData.Protect(test,salt,DataProtectionScope.CurrentUser),salt,DataProtectionScope.CurrentUser));
     }catch(CryptographicException){return false;}catch(UnauthorizedAccessException){return false;}
   }
   public static void Save(string file,string text){
     var bytes=ProtectedData.Protect(Encoding.UTF8.GetBytes(text),salt,DataProtectionScope.CurrentUser);
     Directory.CreateDirectory(Path.GetDirectoryName(file));var tmp=file+"."+Guid.NewGuid().ToString("N")+".new";
     try{File.WriteAllBytes(tmp,bytes);if(File.Exists(file))File.Replace(tmp,file,null);else File.Move(tmp,file);}
     finally{if(File.Exists(tmp))File.Delete(tmp);}
   }
   public static string Read(string file){
     return Encoding.UTF8.GetString(ProtectedData.Unprotect(File.ReadAllBytes(file),salt,DataProtectionScope.CurrentUser));
   }
   public static string Key(string data){return Pdf.Hash(Encoding.UTF8.GetBytes(data));}
 }
 public class PlanModel {
   public string Slug="",Title="";
   public override string ToString(){return Title==""?Slug:Title;}
 }
 public class PlanAccount {
   public string Client="",Subject="",Mail="",Access="",Refresh="",Id="",Scope="",Selected="";
   public long Until;
   public List<PlanModel> Models=new List<PlanModel>();
   [ScriptIgnore] public bool Allowed{get{return Access!=""&&(Scope??"").Split(' ').Contains(Plan.UseScope);}}
   [ScriptIgnore] public bool Ready{get{return Allowed&&Selected!=""&&Models.Any(m=>m.Slug==Selected);}}
   [ScriptIgnore] public string Label{get{return (Mail!=""?Mail:"ChatGPT")+"  ·  "+Client.Substring(Math.Max(0,Client.Length-6));}}
   [ScriptIgnore] public string Key{get{return LocalSecret.Key(Client+"\n"+Subject);}}
   public override string ToString(){return Label+(Access==""?"   已退出":Allowed?"":"   未授权额度");}
   public void Forget(){Access=Refresh=Id=Scope=Selected="";Until=0;Models.Clear();}
 }
 public class Vault {
   public string Host="urn:uuid:"+Guid.NewGuid().ToString("D"),Active="",YoudaoId="",YoudaoSecret="";
   public string DeepKey="",DeepModel=Plan.Flash;
   public bool Welcomed;
   public List<PlanAccount> Accounts=new List<PlanAccount>();
   [ScriptIgnore] public PlanAccount Current{get{return Accounts.FirstOrDefault(x=>x.Client==Active);}}
 }
 public class CloudFailure:Exception {
   public string Code;public int Status;
   public CloudFailure(string message,string code="",int status=0):base(message){Code=code;Status=status;}
 }
 public sealed partial class Plan:IDisposable {
   public const string Gpt="@chatgpt",Youdao="@youdao",Medicine="@medicine",UseScope="chatgpt.tokens.use.direct";
   public const string Usage="https://chatgpt.com/settings/usage";
   const string Issuer="https://auth.openai.com",Resource="https://api.openai.com/v1",Dynamic="dynamic_agent_client";
   readonly string file,cache;readonly HttpClient http;
   readonly SemaphoreSlim gate=new SemaphoreSlim(1,1);
   public Vault Data{get;private set;}
   public string LocalProblem="";
   public readonly bool SessionOnly;
   readonly string hostFile;
   readonly Dictionary<string,List<QuestionTurn>> volatileHistory=new Dictionary<string,List<QuestionTurn>>();
   public List<QuestionTurn> LocalHistory(string id){
      List<QuestionTurn> values;
      if(!volatileHistory.TryGetValue(id,out values))volatileHistory[id]=values=new List<QuestionTurn>();
      return values;
   }
   public string Home{get;private set;}
   public static bool Online(string name){return BatchEngine(name)||name==Youdao||name==Medicine;}
   public Plan(string root,HttpMessageHandler handler=null){
     Home=root;SessionOnly=!LocalSecret.Available();hostFile=Path.Combine(root,"host-v3.txt");
     file=Path.Combine(root,"account-v3.dat");cache=Path.Combine(root,"translations-v3");
     if(handler==null){bridge=new NetworkBridge();handler=bridge;}
     http=new HttpClient(handler);http.MaxResponseContentBufferSize=16*1024*1024;
     http.Timeout=TimeSpan.FromSeconds(120);
     Data=new Vault();
     if(File.Exists(hostFile)){
        try{string h=File.ReadAllText(hostFile);Guid guid;
          if(h.StartsWith("urn:uuid:")&&Guid.TryParseExact(h.Substring(9),"D",out guid))Data.Host=h;
          else LocalProblem="本机授权标识损坏，未覆盖原文件。";
        }catch{LocalProblem="本机授权标识不可读，请检查数据目录。";}
     }
     if(SessionOnly&&File.Exists(file)){LocalProblem="Windows 加密暂不可用。已保留原有凭据，本次未读取。请在原 Windows 用户下重试。";return;}
     if(File.Exists(file)){
       try{
         var read=Shelf.Json().Deserialize<Vault>(LocalSecret.Read(file));
         if(read==null||read.Accounts==null||!Regex.IsMatch(read.Host??"","^urn:uuid:[0-9a-f-]{36}$"))throw new InvalidDataException();
         Data=read;
       }catch{LocalProblem="无法读取本机的授权信息。请在原 Windows 用户下打开，或备份并移走 account-v3.dat 后重新登录。";}
     }
   }
   public void Persist(){
     if(LocalProblem!="")throw new CloudFailure(LocalProblem);
     if(SessionOnly){
       // Only an opaque installation ID can be persisted without a Windows profile.
       if(!File.Exists(hostFile)){
         Directory.CreateDirectory(Home);
         using(var f=new FileStream(hostFile,FileMode.CreateNew,FileAccess.Write)){
            var b=Encoding.ASCII.GetBytes(Data.Host);f.Write(b,0,b.Length);
         }
       }
       return;
     }
     LocalSecret.Save(file,Shelf.Json().Serialize(Data));
   }
   public void Dispose(){http.Dispose();volatileHistory.Clear();}
   public static string Info(Exception e){
     if(e is CloudFailure)return e.Message;
     string net=NetworkInfo(e);if(net!="")return net;
     if(e is OperationCanceledException)return "操作已取消或请求超时。";
     if(e is CryptographicException)return "Windows 无法保护或读取本地数据。请使用同一个 Windows 账号。";
     if(e is HttpRequestException||e is WebException||e is System.Net.Sockets.SocketException)return "无法连接服务，请检查网络和服务可用性。";
     if(e is UnauthorizedAccessException||e is IOException)return "数据读写中断，请检查网络和本机数据目录。";
     return "请求未完成，请检查连接状态或切换到离线翻译。";
   }
   static long Now(){return (long)(DateTime.UtcNow-new DateTime(1970,1,1,0,0,0,DateTimeKind.Utc)).TotalSeconds;}
   static string Val(JsonMap obj,string field){object v;return obj!=null&&obj.TryGetValue(field,out v)?Convert.ToString(v)??"":"";}
   static JsonMap Obj(JsonMap obj,string field){object v;return obj!=null&&obj.TryGetValue(field,out v)?v as JsonMap:null;}
   static object[] ListOf(JsonMap obj,string field){object v;return obj!=null&&obj.TryGetValue(field,out v)?v as object[]??new object[0]:new object[0];}
   static JsonMap Parse(string json){
     try{if(json!=null&&json.Length<=4194304){var j=Shelf.Json().DeserializeObject(json) as JsonMap;if(j!=null)return j;}}catch{}
     throw new CloudFailure("服务返回了无法识别的数据，操作已停止。");
   }
   static CloudFailure Problem(int status,JsonMap body,string requestId=""){
     var err=Obj(body,"error")??body;var code=Val(err,"code");if(code==""&&body!=null&&body.ContainsKey("error")&&body["error"] is string)code=Val(body,"error");
     string msg="服务未接受请求，请稍后重试。";
     if(status==407)msg="当前网络代理需要认证，请检查 Windows 代理配置。";
     if(status==401)msg="登录已过期或权限不足，请在账号设置中重新授权。";
     if(status==403)msg="当前账号、工作区或所在地区不允许此次调用，请检查服务权限。";
     if(status==503)msg="服务暂时不可用，请稍后手动重试。";
     if(status==429)msg="调用频率或可用额度已达到上限，请查看用量。";
     switch(code){
       case "subscription_sharing_usage_limit_exceeded":msg="会员额度或应用限额已用完。请点击「管理用量」查看详情。";break;
       case "subscription_sharing_user_not_eligible":msg="此账号或工作区未获准共享 ChatGPT 额度，可切回离线翻译。";break;
       case "subscription_sharing_usage_unavailable":msg="暂时无法核对可用额度，未切换到其他付费方式。";break;
       case "subscription_sharing_unsupported_capability":case "model_not_found":msg="该模型或功能不可用，请刷新模型列表并重新选择。";break;
       case "invalid_grant":case "token_revoked":case "invalid_token":case "subscription_sharing_invalid_user":msg="登录授权已失效，请重新登录。";break;
       case "chatpass_v2_scope_not_authorized":case "chatpass_v2_invalid_authorization_context":msg="未获得会员额度权限，请在账号设置中重新授权。";break;
       case "access_denied":msg="你已取消授权，未启用会员额度。";break;
     }
     string details=status>0?"  HTTP "+status:"";
     if(Regex.IsMatch(code,@"^[A-Za-z0-9_.-]{1,75}$"))details+="  "+code;
     if(Regex.IsMatch(requestId??"",@"^[a-zA-Z0-9_-]{5,80}$"))details+="  "+requestId;
     return new CloudFailure(msg+details,code,status);
   }
   static HttpRequestMessage Request(string url,string token="",HttpContent data=null){
     var req=new HttpRequestMessage(data==null?HttpMethod.Get:HttpMethod.Post,url);
     if(!string.IsNullOrEmpty(token))req.Headers.Authorization=new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer",token);
     if(data!=null)req.Content=data;
     req.Headers.UserAgent.ParseAdd("PaperMind/4.2.1");return req;
   }
   static string TraceId(HttpResponseMessage res){IEnumerable<string> a;return res.Headers.TryGetValues("x-request-id",out a)?a.FirstOrDefault()??"":"";}
   static async Task<CloudFailure> Rejection(HttpResponseMessage res){
     JsonMap data=null;
     try{var text=await res.Content.ReadAsStringAsync().ConfigureAwait(false);if(text.Length<65536)data=Parse(text);}catch{}
     return Problem((int)res.StatusCode,data,TraceId(res));
   }
   async Task<JsonMap> Json(HttpRequestMessage req,CancellationToken token){
     using(req)using(var res=await http.SendAsync(req,token).ConfigureAwait(false)){
       if(!res.IsSuccessStatusCode)throw await Rejection(res).ConfigureAwait(false);
       var text=await res.Content.ReadAsStringAsync().ConfigureAwait(false);
       return Parse(text);
     }
   }
   static string B64(byte[] b){return Convert.ToBase64String(b).TrimEnd('=').Replace('/','_').Replace('+','-');}
   static byte[] Bytes(string s){
     if(string.IsNullOrEmpty(s)||s.Length>65536||!Regex.IsMatch(s,"^[a-zA-Z0-9_-]+$"))throw new CloudFailure("登录凭据格式无效。");
     return Convert.FromBase64String(s.Replace('-','+').Replace('_','/')+new string('=',(4-s.Length%4)%4));
   }
   static string RandomId(){
     byte[] b=new byte[32];using(var rng=RandomNumberGenerator.Create())rng.GetBytes(b);return B64(b);
   }
   static string Challenge(string verifier){using(var sha=SHA256.Create())return B64(sha.ComputeHash(Encoding.ASCII.GetBytes(verifier)));}
 }
}
