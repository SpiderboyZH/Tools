using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Automation;
using System.Windows.Threading;

namespace PaperMind {
 public partial class Reader {
    Button bookButton,pageCancel;
    Border pageCard,bookStrip;
    TextBlock pagePercentage,pageCaption,pageTime,footerCaption,bookSummary,bookCaption,bookPercent;
    ProgressBar pageMeter,footerMeter,bookMeter;
    DispatcherTimer pageClock;
    Action<Passage,int> liveRow;
    Action pauseView;

    static ProgressBar Meter(string title,double h){
       var meter=new ProgressBar{Height=h,Maximum=100,Minimum=0,BorderThickness=new Thickness(0),
          Foreground=B(accent),Background=B("#E3E6F6"),VerticalAlignment=VerticalAlignment.Center};
       AutomationProperties.SetName(meter,title);return meter;
    }
    void InstallPageProgress(Grid host,TextBlock footer){
       footerCaption=footer;
       var body=Stack();
       loadingText=Single("正在翻译第 "+P.Page+" 页",16,ink,true);
       pagePercentage=Single("",15,accent,true);
       Add(body,Pair(loadingText,pagePercentage),0,12);
       pageMeter=Meter("本页翻译进度",7);Add(body,pageMeter,0,9);
       pageCaption=Single("",12.5,gray);pageTime=Single("0 秒",12,muted);
       Add(body,Pair(pageCaption,M(pageTime,4)));
       pageCard=Box(body,white,20,10,"#D9DFEF");
       pageCard.IsHitTestVisible=false;pageCard.MaxWidth=384;
       pageCard.Margin=new Thickness(13,10,24,10);
       pageCard.VerticalAlignment=VerticalAlignment.Center;host.Children.Add(pageCard);
       var elapsed=System.Diagnostics.Stopwatch.StartNew();
       pageClock=new DispatcherTimer{Interval=TimeSpan.FromSeconds(1)};
       pageClock.Tick+=delegate{pageTime.Text=(int)elapsed.Elapsed.TotalSeconds+" 秒";};
       pageClock.Start();DisplayStep(new TranslationStep("正在分析页面"));
    }
    void DisplayStep(TranslationStep step){
       if(pageCard==null)return;
       bool known=step.Total>0,waiting=!known||step.Done==0;
       string counter=known?step.Done+" / "+step.Total+" 段":"";
       double percent=known?Math.Min(100,100.0*step.Done/step.Total):0;
       foreach(var bar in new[]{pageMeter,footerMeter}){
          bar.Value=percent;bar.IsIndeterminate=waiting;
       }
       pagePercentage.Text=known?(int)percent+"%":"";
       string caption=step.Caption+(known?"  ·  "+counter:"");
       pageCaption.Text=caption;pageCaption.ToolTip=caption;
       footerCaption.Text=caption+"  ·  "+Engine.Provider;
       if(step.Row!=null&&liveRow!=null)liveRow(step.Row,step.RowIndex);
    }
    void HidePageProgress(){
       if(pageClock!=null){pageClock.Stop();pageClock=null;}
       if(pageMeter!=null)pageMeter.IsIndeterminate=false;
       if(footerMeter!=null)footerMeter.IsIndeterminate=false;
       Reveal(pageCard,false);Reveal(footerMeter,false);
       pageCard=null;liveRow=null;pageCancel=null;pauseView=null;
    }
    void InstallBookProgress(StackPanel header){
       bookSummary=Single("",12.5,ink,true);bookPercent=Single("",12.5,accent,true);
       bookCaption=Single("",12.5,gray);
       bookMeter=Meter("全文翻译进度",6);
       var row=Gr(0,-1,0,-1);
       Col(row,bookSummary,0);Col(row,M(bookMeter,14),1);Col(row,bookPercent,2);Col(row,M(bookCaption,16),3);
       bookStrip=Box(M(row,16,7),"#F5F7FE");header.Children.Add(bookStrip);
       UpdateBookProgress();
    }
    void UpdateBookProgress(){
       var q=readingQueue;if(bookButton==null)return;
       bool shown=q!=null&&q.Started;
       string label=!shown?"翻译全文":q.Complete?"导出全文":q.Running?"暂停翻译":"继续翻译";
       if(!object.Equals(bookButton.Tag,label)){
          bookButton.Content=Single(label,12.5,white,true);bookButton.Tag=label;
          AutomationProperties.SetName(bookButton,label);
       }
       Reveal(bookStrip,shown);
       if(pageCancel!=null&&PageTranslating)Reveal(pageCancel,!TranslatingBook);
       if(!shown)return;
       int done=q.Finished.Count,total=q.Paper.Pages;
       bookSummary.Text=(q.Complete?"全文已处理":q.Running?"全文翻译":q.Problem!=""?"翻译中断":"已暂停")+"   "+done+" / "+total+" 页";
       var job=q.Active;double count=done;
       string detail="";
       if(q.Complete){
          detail="译出 "+(done-q.Original.Count)+" 页"+(q.Original.Count>0?"  ·  "+q.Original.Count+" 页保留原文":"")+
             (q.Review.Count>0?"  ·  "+q.Review.Count+" 页待核对":"");
       }else if(!q.Running){
          detail=q.Problem!=""?q.Problem:"已保留完成的页面，可继续翻译";
       }else if(job!=null){
          var s=job.Step;
          if(!q.Finished.Contains(job.Number)&&s.Total>0)count+=s.Done/(double)s.Total;
          detail="第 "+job.Number+" 页  ·  "+(s.Total>0?s.Done+" / "+s.Total+" 段":s.Caption);
          if(s.Total>0&&(s.Caption.StartsWith("ChatGPT")||s.Caption.StartsWith("DeepSeek")||s.Caption.StartsWith("有道")))detail+="  ·  "+s.Caption;
       }
       bookMeter.Value=q.Complete?100:Math.Min(99.99,count*100/Math.Max(total,1));
       bookMeter.Foreground=B(q.Complete?teal:accent);
       bookPercent.Text=((int)bookMeter.Value)+"%";
       bookCaption.Text=detail;bookCaption.ToolTip=detail;
       bookCaption.Foreground=B(q.Problem!=""?amber:q.Complete?teal:gray);
    }
 }
}
