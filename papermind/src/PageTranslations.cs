using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace PaperMind {
 // A single page is the unit of work shared by reading, the whole-paper queue and export.
 internal sealed class TranslationStep {
    internal int Done,Total,RowIndex;
    internal string Caption;
    internal Passage Row;
    internal TranslationStep(string caption,int done=0,int total=0,Passage row=null,int index=-1){
      Caption=caption;Done=done;Total=total;Row=row;RowIndex=index;
    }
 }
 internal sealed class PageInterrupted:CloudFailure{
    internal readonly List<Passage> Done;
    internal readonly int Total;
    internal PageInterrupted(List<Passage> rows,int completed,CloudFailure cause):base(cause.Message,cause.Code,cause.Status){
      Done=rows.Take(completed).ToList();Total=rows.Count;
    }
 }
 internal sealed class PageResult {
    internal List<Passage> Rows;
    internal OcrPage Scan;
    internal bool Cached,Unsupported;
    internal bool WithoutTranslation { get{return Unsupported||!Rows.Any(r=>!r.Untranslated);} }
    internal bool NeedsReview { get{return Scan!=null||Rows.Any(r=>!string.IsNullOrEmpty(r.Message));} }
 }
 internal sealed class StoredTranslation {
    public string Chinese,Message;
    public bool Retained;
    public int Hits;
 }
 public sealed partial class Plan {
    // Keep session-only results in memory independently of the small recent-segment cache.
    readonly Dictionary<string,string> pageCopies=new Dictionary<string,string>();
    readonly SemaphoreSlim pageAccess=new SemaphoreSlim(1,1);
    internal async Task<string> ReadTranslated(string id,string provider,string profile,CancellationToken token){
       await pageAccess.WaitAsync(token).ConfigureAwait(false);
       try{
         if(Online(provider))VerifyAccount(provider,profile);
         string value;
         if(pageCopies.TryGetValue(id,out value))return value;
         if(SessionOnly)return null;
         try{
           string path=Path.Combine(cache,id+".dat");
           if(File.Exists(path)&&new FileInfo(path).Length<16000000)return LocalSecret.Read(path);
         }catch(IOException){}catch(UnauthorizedAccessException){}catch(System.Security.Cryptography.CryptographicException){}
         return null;
       }finally{pageAccess.Release();}
    }
    internal async Task StoreTranslated(string id,string value,string provider,string profile,CancellationToken token){
       await pageAccess.WaitAsync(token).ConfigureAwait(false);
       try{
          token.ThrowIfCancellationRequested();
          if(Online(provider))VerifyAccount(provider,profile);
          if(!SessionOnly){
             try{LocalSecret.Save(Path.Combine(cache,id+".dat"),value);return;}
             catch(IOException){}catch(UnauthorizedAccessException){}catch(System.Security.Cryptography.CryptographicException){}
          }
          pageCopies[id]=value;
       }finally{pageAccess.Release();}
    }
 }
 public sealed partial class Language {
   readonly SemaphoreSlim pageLock=new SemaphoreSlim(1,1);
   string pageKeyPrefix;
   string PageKey(Paper paper,int number,List<Passage> pieces){
      if(pageKeyPrefix==null)pageKeyPrefix=LocalSecret.Key("pm-3.2-page\n"+Model+"\n"+bound+"\n"+Book.Source);
      var key=new StringBuilder(pageKeyPrefix).Append('|').Append(paper.Id).Append('|').Append(number);
      foreach(var item in pieces)key.Append('|').Append(item.Original.Length).Append(':').Append(item.Original);
      string rules=Book.RuleKey(key.ToString());
      if(rules!="")key.Append("|terms|").Append(rules);
      return LocalSecret.Key(key.ToString());
   }
   async Task<bool> FromCache(string key,PageResult page,CancellationToken token){
      if(service==null)return false;
      string value=await service.ReadTranslated(key,Model,bound,token).ConfigureAwait(false);
      if(string.IsNullOrEmpty(value))return false;
      StoredTranslation[] cached;
      try{cached=Shelf.Json().Deserialize<StoredTranslation[]>(value);}
      catch(ArgumentException){return false;}catch(InvalidOperationException){return false;}
      if(cached==null||cached.Length!=page.Rows.Count||cached.Any(v=>v==null||(!v.Retained&&string.IsNullOrWhiteSpace(v.Chinese))))return false;
      for(int i=0;i<cached.Length;i++){
        var r=page.Rows[i];var m=cached[i];
        r.Chinese=m.Retained?r.Original:m.Chinese;r.Message=m.Message??"";r.Untranslated=m.Retained;r.Hits=m.Hits;
        if(Model==Plan.Youdao||Model==Plan.Medicine){
          string pre,body,post;
          if(IsContactBlock(r.Original)){
            r.Chinese=r.Original;r.Untranslated=true;r.Message="";r.Hits=0;
          }else if(!r.Untranslated&&SplitReference(r.Original,out pre,out body,out post)&&
                   (!r.Chinese.StartsWith(pre,StringComparison.Ordinal)||!r.Chinese.EndsWith(post,StringComparison.Ordinal))){
            r.Chinese=r.Original;r.Untranslated=true;r.Hits=0;r.Message="旧译文的引文信息不一致，已保留原始引文。";
          }
        }
      }
      page.Cached=true;return true;
   }
   // Call on a worker with a private PDF handle, never the live selection's handle.
   internal async Task<PageResult> ReadPage(Pdf pdf,Paper paper,int number,CancellationToken token,Action<TranslationStep> report){
      token.ThrowIfCancellationRequested();
      Action<TranslationStep> send=report??delegate(TranslationStep ignored){};
      send(new TranslationStep("正在分析页面"));
      pdf.Open(number-1);pdf.Layer=paper.ScanAt(number);
      string raw=pdf.Read();
      if(pdf.Layer==null&&NeedsOcr(raw)){
         send(new TranslationStep("正在本机识别扫描页"));
         var layer=await Scan(pdf.Render(1800),token).ConfigureAwait(false);
         if(layer!=null&&layer.Words.Count>0){pdf.Layer=layer;raw=layer.Text;}
      }
      token.ThrowIfCancellationRequested();
      var rows=Layout(pdf,raw);
      var result=new PageResult{Rows=rows,Scan=pdf.Layer};
      if(rows.Count==0)return result;
      result.Unsupported=rows[0].Spanish&&(Model==""||Model==Plan.Medicine);
      string key=PageKey(paper,number,rows);
      if(await FromCache(key,result,token).ConfigureAwait(false)){
         send(new TranslationStep("已读取本页译文",rows.Count,rows.Count));return result;
      }
      await pageLock.WaitAsync(token).ConfigureAwait(false);
      try{
         // A simultaneous export may just have populated this page while the reader waited.
         if(await FromCache(key,result,token).ConfigureAwait(false)){
            send(new TranslationStep("已读取本页译文",rows.Count,rows.Count));return result;
         }
         int returned=0;
         for(int i=0;i<rows.Count;i++){
            token.ThrowIfCancellationRequested();
            if(i==0)send(new TranslationStep(Plan.BatchEngine(Model)?"正在检查译文缓存":"正在加载"+(Model==""?"离线模型":" "+Provider),0,rows.Count));
            int first=i;
            await Warm(rows,i,token,(completed,total,pending)=>{
               returned=first+completed;
               send(new TranslationStep(Plan.ServiceName(Model)+" · "+(pending>1?"两组并行":"正在翻译"),returned,rows.Count));
            }).ConfigureAwait(false);
            Passage translated;
            try{
               translated=await Translate(rows[i],token,caption=>send(new TranslationStep(caption,first,rows.Count))).ConfigureAwait(false);
            }catch(CloudFailure error){
               token.ThrowIfCancellationRequested();
               if(Model!=Plan.Youdao&&Model!=Plan.Medicine)throw;
               throw new PageInterrupted(rows,i,error);
            }
            token.ThrowIfCancellationRequested();
            send(new TranslationStep(returned>i?"正在核对译文":"正在翻译",Math.Max(returned,i+1),rows.Count,translated,i));
         }
         if(service!=null&&!result.Unsupported){
            var stored=rows.Select(q=>new StoredTranslation{Chinese=q.Untranslated?null:q.Chinese,Retained=q.Untranslated,Message=q.Message,Hits=q.Hits}).ToArray();
            await service.StoreTranslated(key,Shelf.Json().Serialize(stored),Model,bound,token).ConfigureAwait(false);
         }
         return result;
      }finally{pageLock.Release();}
   }
 }
}
