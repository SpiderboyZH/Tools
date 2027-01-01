using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Net.Http;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using JsonMap=System.Collections.Generic.Dictionary<string,object>;

namespace PaperMind {
 public sealed partial class Plan {
   public const string DeepSeek="@deepseek",Flash="deepseek-flash",Pro="deepseek-v4-pro";
   const string DeepEndpoint="https://api.deepseek.com/";
   public static bool BatchEngine(string name){return name==Gpt||name==DeepSeek;}
   public static string ServiceName(string name){
      if(name==Gpt)return "ChatGPT";
      if(name==DeepSeek)return "DeepSeek";
      if(name==Medicine)return "有道医学";
      if(name==Youdao)return "有道通用";
      return name==""?"离线":"Ollama";
   }
   public static string TransferNotice(string name){
      if(name==Gpt)return "未缓存的文字将分批发给 OpenAI，使用 ChatGPT 授权额度。";
      if(name==DeepSeek)return "未缓存的文字将分批发给 DeepSeek，使用你的 API Key，按量计费。";
      return "未缓存的文字将发给有道智云，可能按量计费。";
   }
   // Provider-specific validation never sends a key to the ChatGPT endpoint, including on failure.
   static void CheckDeepKey(string key){
      if(!Regex.IsMatch(key??"",@"\A[A-Za-z0-9._~-]{8,512}\z"))throw new CloudFailure("请填写有效的 DeepSeek API Key，不要包含引号、空格或 Bearer 前缀。");
   }
   static CloudFailure DeepError(int status){
      string help="请求未完成，请检查服务状态。";
      if(status==401||status==403)help="密钥无效或没有访问权限，请在「AI 翻译」中更新密钥。";
      if(status==402)help="API 余额不足，请检查 DeepSeek 开放平台的用量和余额。";
      if(status==429)help="请求受到限制，请稍后再试，或在「AI 翻译」中关闭并行加速。";
      if(status==400||status==404||status==422)help="模型或请求不可用，请重新选择模型，或缩小翻译范围。";
      if(status>=500)help="服务暂时繁忙，请稍后手动继续。";
      return new CloudFailure("DeepSeek "+help+"  HTTP "+status,"deepseek_"+status,status);
   }
   async Task<JsonMap> DeepCall(string key,object payload,CancellationToken stop){
      CheckDeepKey(key);
      using(var limit=CancellationTokenSource.CreateLinkedTokenSource(stop)){
         limit.CancelAfter(TimeSpan.FromSeconds(payload==null?18:110));
         try{
            var content=payload==null?null:new StringContent(Shelf.Json().Serialize(payload),Encoding.UTF8,"application/json");
            using(var req=Request(DeepEndpoint+(payload==null?"models":"chat/completions"),key,content))
            using(var res=await http.SendAsync(req,limit.Token).ConfigureAwait(false)){
               if(!res.IsSuccessStatusCode)throw DeepError((int)res.StatusCode);
               var text=await res.Content.ReadAsStringAsync().ConfigureAwait(false);
               stop.ThrowIfCancellationRequested();
               return Parse(text);
            }
         }catch(CloudFailure){throw;}
          catch(OperationCanceledException){stop.ThrowIfCancellationRequested();throw new CloudFailure("DeepSeek 请求超时，可稍后继续翻译。");}
          catch(Exception){stop.ThrowIfCancellationRequested();throw new CloudFailure("无法连接 DeepSeek，请检查网络或系统代理。");}
      }
   }
   public async Task CheckDeepSeek(string key,string model,CancellationToken token){
      if(model!=Flash&&model!=Pro)throw new CloudFailure("请先选择 DeepSeek 模型。");
      var listing=await DeepCall(key,null,token).ConfigureAwait(false);
      if(!ListOf(listing,"data").OfType<JsonMap>().Any(x=>Val(x,"id")==model))
         throw new CloudFailure("该密钥的可用模型中没有 "+model+"，请检查模型权限或更换模型。");
   }
   public void SaveDeepSeek(string key,string model){
      if(model!=Flash&&model!=Pro)throw new CloudFailure("无法识别此模型。");
      if(key!="")CheckDeepKey(key);
      var old=Data.DeepKey;var before=Data.DeepModel;
      Data.DeepKey=key;Data.DeepModel=model;
      try{Persist();}catch{Data.DeepKey=old;Data.DeepModel=before;throw;}
   }
   async Task<string> DeepTranslate(string key,string model,string instruction,string source,bool json,CancellationToken token){
      if(model!=Flash&&model!=Pro)throw new CloudFailure("请在「AI 翻译」中更新 DeepSeek 模型。");
      var payload=new {model=model,stream=false,thinking=new {type="disabled"},
         response_format=new {type=json?"json_object":"text"},
         messages=new[]{new {role="system",content=instruction},new {role="user",content=source}}};
      var answer=await DeepCall(key,payload,token).ConfigureAwait(false);
      var first=ListOf(answer,"choices").OfType<JsonMap>().FirstOrDefault();
      string result=Val(Obj(first,"message"),"content").Trim();
      if(Val(first,"finish_reason")!="stop"||result=="")throw new CloudFailure("DeepSeek 未返回完整译文，已停止以免漏译。请稍后继续或缩小翻译范围。");
      return result;
   }
 }
}
