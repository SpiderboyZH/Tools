using System;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Collections.Generic;
using JsonMap=System.Collections.Generic.Dictionary<string,object>;

namespace PaperMind {
 public sealed partial class Plan {
   public volatile bool Accelerated=true;
   const string BatchPrompt="Input is a JSON array of separate passages. Translate each item independently. Return only a JSON object {\"results\":[{\"id\":1,\"text\":\"...\"}]} with the same exact IDs and item count, no Markdown.";

   // Remove cached/duplicate rows before partitioning. Never split a single paragraph.
   static List<string[]> GroupRequests(IEnumerable<string> texts,int maxRows){
      var groups=new List<string[]>();var batch=new List<string>();int chars=0;
      foreach(string text in texts){
         if(batch.Count!=0&&(batch.Count>=maxRows||chars+text.Length>4800)){
            groups.Add(batch.ToArray());batch.Clear();chars=0;
         }
         batch.Add(text);chars+=text.Length;
      }
      if(batch.Count>0)groups.Add(batch.ToArray());
      return groups;
   }
   async Task<string[]> SendGroup(string[] group,string provider,string model,string credential,CancellationToken token){
      bool one=group.Length==1;
      string prompt=Instructions+(one?"Return only the translated passage.":BatchPrompt);
      string source=one?group[0]:Shelf.Json().Serialize(group.Select((text,i)=>new {id=i+1,text=text}).ToArray());
      var raw=provider==Gpt?await ChatResponse(prompt,One(source),model,credential,token).ConfigureAwait(false):
                await DeepTranslate(credential,model,prompt,source,!one,token).ConfigureAwait(false);
      token.ThrowIfCancellationRequested();
      if(one)return new[]{raw};
      raw=Regex.Replace(raw.Trim(),@"^"+new string((char)96,3)+@"(?:json)?\s*|\s*"+new string((char)96,3)+"$","",RegexOptions.IgnoreCase);
      var items=ListOf(Parse(raw),"results");
      string error="无法核对本组译文的段落编号，已停止以避免错配。可关闭并行加速后重试。";
      if(items.Length!=group.Length)throw new CloudFailure(error);
      var result=new string[group.Length];
      foreach(var obj in items){
         var part=obj as JsonMap;int k;object value;
         if(!int.TryParse(Val(part,"id"),out k)||k<1||k>group.Length||result[k-1]!=null||
            !part.TryGetValue("text",out value)||!(value is string)||string.IsNullOrWhiteSpace((string)value))
            throw new CloudFailure(error);
         result[k-1]=((string)value).Trim();
      }
      return result;
   }
   public async Task Prefetch(IEnumerable<string> input,string profile,CancellationToken token,string provider=Gpt,Action<int,int,int> progress=null){
      if(!BatchEngine(provider))throw new InvalidOperationException();
      await gate.WaitAsync(token).ConfigureAwait(false);
      try{
         VerifyAccount(provider,profile);
         var unique=input.Distinct().Where(t=>string.IsNullOrWhiteSpace(Cached(CacheId(provider,profile,t)))).ToArray();
         if(unique.Length==0)return;
         bool fast=Accelerated;
         var groups=GroupRequests(unique,fast?12:8);
         // Protect the whole window with the account gate. Refresh once and snapshot credentials.
         if(provider==Gpt)await Refresh(Data.Current,token).ConfigureAwait(false);
         VerifyAccount(provider,profile);
         var model=provider==Gpt?Data.Current.Selected:Data.DeepModel;
         var credential=provider==Gpt?Data.Current.Access:Data.DeepKey;
         int sent=0,received=0,limit=fast?2:1;
         using(var linked=CancellationTokenSource.CreateLinkedTokenSource(token)){
            var pending=new Dictionary<Task<string[]>,string[]>();
            System.Runtime.ExceptionServices.ExceptionDispatchInfo fault=null;
            try{
               while(sent<groups.Count||pending.Count!=0){
                  token.ThrowIfCancellationRequested();VerifyAccount(provider,profile);
                  while(sent<groups.Count&&pending.Count<limit){
                     var batch=groups[sent++];
                     var work=SendGroup(batch,provider,model,credential,linked.Token);
                     pending.Add(work,batch);
                     if(work.IsFaulted||work.IsCanceled)break;
                  }
                  if(progress!=null)progress(received,unique.Length,pending.Count);
                  var done=await Task.WhenAny(pending.Keys).ConfigureAwait(false);
                  var translated=await done.ConfigureAwait(false);
                  var source=pending[done];pending.Remove(done);
                  token.ThrowIfCancellationRequested();VerifyAccount(provider,profile);
                  // The completed batch stays usable on a later interruption. Each response
                  // has its own ID space. Only this continuation modifies the shared cache.
                  for(int k=0;k<translated.Length;k++)Remember(CacheId(provider,profile,source[k]),translated[k]);
                  received+=source.Length;
               }
            }catch(Exception ex){fault=System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(ex);}
            if(fault!=null){
               linked.Cancel();
               foreach(var task in pending.Keys)try{await task.ConfigureAwait(false);}catch(Exception){}
               fault.Throw();
            }
         }
      }finally{gate.Release();}
   }
 }
}
