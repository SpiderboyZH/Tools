using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace PaperMind {
 public partial class Reader {
    // All queue ownership changes occur on the WPF dispatcher. Only immutable PDF
    // bytes and a separate document handle are given to the worker.
    sealed class PageWork {
       internal int Number;
       internal readonly CancellationTokenSource Stop=new CancellationTokenSource();
       internal Task<PageResult> Result;
       internal TranslationStep Step=new TranslationStep("正在分析页面");
       internal void Cancel(){if(Result!=null&&!Result.IsCompleted)Stop.Cancel();}
    }
    sealed class ReadingQueue {
       internal Paper Paper;
       internal Language Engine;
       internal byte[] Data;
       internal readonly HashSet<int> Finished=new HashSet<int>(),Original=new HashSet<int>(),Review=new HashSet<int>();
       internal PageWork Active,View;
       internal TaskCompletionSource<bool> Waiting;
       internal bool Started,Running;
       internal string Problem="";
       internal int FailedPage;
       internal bool Complete{get{return Finished.Count==Paper.Pages;}}
       internal void Wake(bool resume){
          var w=Waiting;Waiting=null;
          if(w!=null){if(resume)w.TrySetResult(true);else w.TrySetCanceled();}
       }
    }
    ReadingQueue readingQueue;
    public bool TranslatingBook{get{return readingQueue!=null&&readingQueue.Running;}}
    public int ProcessedPages{get{return readingQueue==null?0:readingQueue.Finished.Count;}}
    public int OriginalPages{get{return readingQueue==null?0:readingQueue.Original.Count;}}
    public int BackgroundPage{get{return !TranslatingBook||readingQueue.Active==null?0:readingQueue.Active.Number;}}
    public string BookProblem{get{return readingQueue==null?"":readingQueue.Problem;}}
    void AttachReadingQueue(){
       var q=readingQueue;
       if(q!=null&&q.Paper==P&&q.Engine==Engine)return;
       ForgetReadingQueue();
       readingQueue=new ReadingQueue{Paper=P,Engine=Engine,Data=Document.SharedSource()};
    }
    void ForgetReadingQueue(){
       var q=readingQueue;readingQueue=null;
       if(q==null)return;
       q.Running=false;q.Wake(false);
       if(q.Active!=null)q.Active.Cancel();
       if(q.View!=null&&q.View!=q.Active)q.View.Cancel();
       q.Data=null;
    }
    void ReleaseViewWork(){
       var q=readingQueue;if(q==null)return;
       q.Wake(false);
       if(q.View!=null&&q.View!=q.Active)q.View.Cancel();
       q.View=null;
    }
    PageWork LaunchPage(ReadingQueue q,int number){
       var task=new PageWork{Number=number};
       task.Result=ProcessPage(q,task);
       return task;
    }
    async Task<PageResult> ProcessPage(ReadingQueue q,PageWork job){
       int page=job.Number;var token=job.Stop.Token;var source=q.Data;
       IProgress<TranslationStep> updates=new Progress<TranslationStep>(s=>{
          if(q!=readingQueue||token.IsCancellationRequested||closed||q.Finished.Contains(page))return;
          job.Step=s;
          if(q.Active==job)UpdateBookProgress();
          if(q.View==job&&P==q.Paper&&P.Page==page&&pageJob!=null)DisplayStep(s);
       });
       try{
          var result=await Task.Run(async ()=>{
             using(var privateCopy=new Pdf(source)){
                return await q.Engine.ReadPage(privateCopy,q.Paper,page,token,updates.Report).ConfigureAwait(false);
             }
          },token);
          token.ThrowIfCancellationRequested();
          if(q!=readingQueue||closed)throw new OperationCanceledException();
          if(result.Scan!=null&&q.Paper.ScanAt(page)==null){
             try{Store.SaveOcr(q.Paper,page,result.Scan);}
             catch(Exception e){Notice("未能保存本页文字识别结果。"+e.Message,true);}
          }
          if(result.WithoutTranslation)q.Original.Add(page);
          if(!result.WithoutTranslation&&result.NeedsReview)q.Review.Add(page);
          q.Finished.Add(page);
          if(q.FailedPage==page){q.FailedPage=0;q.Problem="";}
          MarkThumbnail(page);UpdateBookProgress();
          return result;
       }finally{job.Stop.Dispose();}
    }
    async Task<PageResult> ViewPage(int page,CancellationToken token){
       var q=readingQueue;
       while(q.Running&&!q.Finished.Contains(page)){
          token.ThrowIfCancellationRequested();
          if(q.Active!=null&&q.Active.Number==page){
             q.View=q.Active;DisplayStep(q.View.Step);
             return await q.View.Result;
          }
          // Navigation never aborts a paid batch. The requested page goes next.
          var signal=new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
          q.Waiting=signal;
          DisplayStep(new TranslationStep("当前任务结束后优先翻译本页"));
          await signal.Task;
          token.ThrowIfCancellationRequested();
          if(q!=readingQueue||!q.Running&&!q.Finished.Contains(page))throw new OperationCanceledException();
       }
       token.ThrowIfCancellationRequested();
       q.View=LaunchPage(q,page);
       return await q.View.Result;
    }
    void OnBookAction(){
       var q=readingQueue;
       if(!Dual||q==null||exportJob!=null)return;
       if(q.Running){PauseBook();return;}
       if(q.Started&&q.Complete){ShowPdfExport(true);return;}
       if(q.Engine.Online&&!q.Started&&!q.Complete){
          var info=M(Stack(),22,16);
          Add(info,T(q.Paper.Title,15,ink,true),0,10);
          Add(info,T(q.Engine.Provider+"   ·   共 "+q.Paper.Pages+" 页",13,teal,true),0,10);
          Add(info,T("先翻译当前页，其余页面在后台继续。可随时翻页、暂停和继续，已有译文会优先复用。",13.5,gray),0,12);
          Add(info,Box(T(Plan.TransferNotice(q.Engine.Model)+"请确认全文适合提交。",13,amber),"#FFF6E7",12,7),0,16);
          var actions=Group(Btn("取消",ClosePopup),M(Btn("开始全文翻译",()=>{ClosePopup();if(q==readingQueue)RunBook(q);},"main"),6));
          actions.HorizontalAlignment=HorizontalAlignment.Right;Add(info,actions);
          Popup("翻译全文",info,478);return;
       }
       RunBook(q);
    }
    public void PauseBook(){
       var q=readingQueue;if(q==null||!q.Running)return;
       q.Running=false;
       var job=q.Active;q.Active=null;
       bool visible=q.Waiting!=null||job!=null&&q.View==job;
       if(job!=null){job.Cancel();if(q.View==job)q.View=null;}
       if(visible&&pauseView!=null)pauseView();
       q.Wake(false);UpdateBookProgress();
       Notice("全文翻译已暂停。已处理的页面可以继续阅读，点击“继续翻译”接着处理。");
    }
    async void RunBook(ReadingQueue q){
       if(q.Running||q!=readingQueue||q.Engine!=Engine||P!=q.Paper||!Dual||closed)return;
       q.Started=true;q.Problem="";q.Running=true;
       int cursor=1;PageWork owned=null;
       try{
         while(q==readingQueue&&q.Running&&!q.Complete){
            while(cursor<=q.Paper.Pages&&q.Finished.Contains(cursor))cursor++;
            int n=!q.Finished.Contains(P.Page)?P.Page:q.FailedPage>0?q.FailedPage:cursor;
            var shown=q.View;
            owned=shown!=null&&shown.Number==n&&!shown.Result.IsCompleted?shown:LaunchPage(q,n);
            q.Active=owned;UpdateBookProgress();
            if(q.Waiting!=null)q.Wake(true);
            else if(n==P.Page&&!PageTranslating)RenderDual();
            await owned.Result;
            if(q!=readingQueue||q.Active!=owned||!q.Running)return;
         }
         if(q!=readingQueue||!q.Running)return;
         q.Active=null;q.Running=false;q.Wake(true);UpdateBookProgress();
         Notice("全文已处理 "+q.Finished.Count+" 页，译出 "+(q.Finished.Count-q.Original.Count)+" 页"+
           (q.Original.Count>0?"，"+q.Original.Count+" 页保留原文":"")+"。可直接翻页或点击“导出全文”。");
       }catch(Exception ex){
          if(q!=readingQueue||q.Active!=owned||!q.Running)return;
          q.FailedPage=owned==null?P.Page:owned.Number;
          q.Active=null;q.Running=false;q.Wake(false);
          q.Problem="第 "+q.FailedPage+" 页中断。"+ex.GetBaseException().Message;
          UpdateBookProgress();Notice(q.Problem,true);
       }
    }
 }
}
