using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
namespace PaperMind{
 public partial class Reader{
   public bool Dual{get;private set;}
   CheckBox originalSwitch;
   bool syncReading=true;
   ScrollViewer translationScroll;
   readonly Dictionary<Passage,Border> segmentViews=new Dictionary<Passage,Border>();
   public Passage LinkedPart{get;private set;}
   DateTime freezeSync;
   void ClearLinks(){LinkedPart=null;segmentViews.Clear();translationScroll=null;originalSwitch=null;freezeSync=DateTime.MinValue;}
   void ShowLinked(Passage target,bool reveal){
      if(!Dual||target==null||translationScroll==null||!segmentViews.ContainsKey(target))return;
      if(LinkedPart!=null&&segmentViews.ContainsKey(LinkedPart))segmentViews[LinkedPart].Background=B(white);
      LinkedPart=target;firstChinese=-1;SelectedChinese="";MarkMirror(target,reveal);var view=segmentViews[target];view.Background=B("#EEF3FF");
      var scroller=translationScroll;if(!reveal||PageMode)return;
      Action adjust=()=>{
        if(!Dual||translationScroll!=scroller||LinkedPart!=target||!view.IsLoaded||!scroller.IsAncestorOf(view))return;
        double top=view.TranslatePoint(new Point(0,0),scroller).Y;
        if(top<0||top+view.ActualHeight>scroller.ViewportHeight)
           scroller.ScrollToVerticalOffset(Math.Max(0,scroller.VerticalOffset+top-18));
      };
      if(view.IsLoaded)adjust();else Dispatcher.BeginInvoke(adjust,System.Windows.Threading.DispatcherPriority.Loaded);
   }
   void FromSource(int offset){
      if(!Dual||(!syncReading&&!ChineseOnly)||offset<0)return;
      var part=BilingualRows.FirstOrDefault(t=>t.Ranges!=null?t.Ranges.Any(a=>offset>=a[0]&&offset<a[0]+a[1]):(offset>=t.Start&&offset<t.Start+t.Count));
      if(part==null)return;
      freezeSync=DateTime.UtcNow.AddMilliseconds(470);ShowLinked(part,true);
   }
   void FollowScroll(){
      if(!Dual||!syncReading||textMode||BilingualRows.Count==0||pageGrid.ActualHeight<1||DateTime.UtcNow<freezeSync)return;
      int column=LinkedPart!=null&&LinkedPart.Column!=0?LinkedPart.Column:1;
      if(pageGrid.IsMouseOver)column=Mouse.GetPosition(pageGrid).X>pageGrid.ActualWidth*.5?2:1;
      double y=pageScroll.VerticalOffset<2?0:(pageScroll.VerticalOffset+Math.Min(108,pageScroll.ViewportHeight*.22)-16)/pageGrid.ActualHeight;
      var best=BilingualRows.Where(x=>x.Vertical>0&&(x.Column==0||x.Column==column)).OrderBy(x=>Math.Abs(x.Vertical-y)).FirstOrDefault();
      if(best!=null&&best!=LinkedPart)ShowLinked(best,true);
   }
   void FlipEnglish(){if(PageMode)SwitchReading(false);if(originalSwitch!=null)originalSwitch.IsChecked=originalSwitch.IsChecked!=true;}
   public Language Engine{get;private set;}
   public List<Passage> BilingualRows=new List<Passage>();
   CancellationTokenSource pageJob;
   bool oldWidth,oldAside,showOriginal=false;
   public bool PageTranslating{get{return pageJob!=null;}}
   string TermsPath{get{return Path.Combine(Store.Home,"translation-terms.txt");}}
   string oldTerms;
   void LanguageInit(){
     Connection=new Plan(Store.Home,cloudTransport);
     WordBook book;
     try{oldTerms=File.Exists(TermsPath)?File.ReadAllText(TermsPath,Encoding.UTF8):WordBook.Starting;book=new WordBook(oldTerms);}
     catch{book=new WordBook("");}
     Engine=new Language(book,translator,"",Connection);
     AcceptRules(ReadingRules.Installed());
     Closed+=delegate{if(ruleTimer!=null)ruleTimer.Stop();ForgetReadingQueue();CloseThumbnails();ReleaseSheet();StopPage();if(exportJob!=null)exportJob.Cancel();if(connecting!=null)connecting.Cancel();Connection.Dispose();};
   }
   public void SaveWords(string entries,string name){
     var book=new WordBook(entries);
     var candidate=new Language(book,translator,name,Connection);
     if(!string.IsNullOrWhiteSpace(name)&&(name.Length>140||name.IndexOf("cloud",StringComparison.OrdinalIgnoreCase)>=0))throw new FormatException("请填写本机已安装的模型名，不支持云端模型名。");
     string tmp=TermsPath+"."+Guid.NewGuid().ToString("N")+".new";
     try{
       File.WriteAllText(tmp,book.Source,new UTF8Encoding(false));
       if(File.Exists(TermsPath))File.Replace(tmp,TermsPath,TermsPath+".bak");else File.Move(tmp,TermsPath);
     }finally{if(File.Exists(tmp))File.Delete(tmp);}
     oldTerms=book.Source;if(Engine.Model!=candidate.Model)externalAuto=false;Engine=candidate;SyncTranslationMode();
     DismissLookup();StopPage();if(Dual)RenderDual();
   }
   public void TranslationSettings(string selected="",bool localModel=false){
     string previous=oldTerms??Engine.Book.Source;
     var s=M(Stack(),22,15);
     var box=Input(previous,13.5,true);box.Height=167;
     var statusWord=T("",12.5,amber);
     ComboBox selector=null;
     Add(s,Pair(T("翻译引擎",14,ink,true),Btn("账号与授权",()=>{if(box.Text!=previous){statusWord.Text="请先保存已修改的术语。";return;}if(selector.SelectedIndex==5)DeepSettings();else Accounts("",selector.SelectedIndex==3||selector.SelectedIndex==4);},"link","",6,13)),0,6);
     selector=new ComboBox{MinHeight=34,Padding=new Thickness(9,6,8,5),FontSize=13.5};
     selector.Items.Add("内置离线翻译    ·    英文 → 简体中文");selector.Items.Add("本机 Ollama    ·    使用已安装的模型");
     selector.Items.Add("ChatGPT    ·    使用账号授权额度");selector.Items.Add("有道智云    ·    通用");selector.Items.Add("有道智云    ·    医药领域");
     selector.Items.Add("DeepSeek    ·    API Key");
     selector.SelectedIndex=localModel?1:Engine.Model==""?0:Engine.Model==Plan.Gpt?2:Engine.Model==Plan.Youdao?3:Engine.Model==Plan.Medicine?4:Engine.Model==Plan.DeepSeek?5:1;Add(s,selector);
     var name=Input(Engine.Model==""||Engine.Online?model:Engine.Model,13.5);var modelHint=Hint(name,"本地模型名，例如 qwen3:8b");
     var desc=T("",12.5,muted);
     Add(s,modelHint,6,0);Add(s,desc,6,14);
     Action refresh=()=>{bool ollama=selector.SelectedIndex==1;modelHint.Visibility=ollama?Visibility.Visible:Visibility.Collapsed;
       if(selector.SelectedIndex>=2){desc.Text=(selector.SelectedIndex==2?"ChatGPT 消耗套餐授权额度。":selector.SelectedIndex==5?"DeepSeek API 按量计费。":"有道智云可能按量计费。")+"划译发送所选文字，双语模式会在翻页时发送该页文字。请勿发送敏感资料。";desc.Foreground=B(amber);return;}
       desc.Text=ollama?"仅本次启动有效。自动划译、双语阅读和导出会将所需文本发往 127.0.0.1:11434。请确认是本机模型，不要使用敏感资料。":"不联网、不需要密钥。术语表保存在这台电脑上，下次启动继续生效。";desc.Foreground=B(ollama?amber:muted);};
     selector.SelectionChanged+=delegate{refresh();};refresh();
     Add(s,Pair(T("我的固定译法",14,ink,true),Btn("恢复示例",()=>box.Text=WordBook.Starting,"link","",5,12.5)),0,2);
     Add(s,T("每行写一对“英文 = 中文”，也能直接粘贴 Excel 两列。长词组优先，短的全大写缩写区分大小写。删除对应行即可取消。",12.5,gray),0,9);
     Add(s,Hint(box,"例如  validation cohort = 验证队列"),0,6);
     var addRow=Gr(-1,18,-1,0);
     var left=Input(selected,13);var rightValue=Input(Engine.Book.Exact(selected)??"",13);
     Col(addRow,Hint(left,"英文术语"),0);Col(addRow,T(" →",13,gray),1);Col(addRow,Hint(rightValue,"固定译法"),2);
     Func<bool> addPair=()=>{
       string pair=left.Text.Trim(),value=rightValue.Text.Trim();
       if(pair==""||value==""){statusWord.Text="请同时填入英文术语和中文译法。";return false;}
       try{
         var valid=new WordBook(pair+" = "+value);var words=new WordBook(box.Text);
         var lines=words.Source.Split(new[]{"\r\n"},StringSplitOptions.RemoveEmptyEntries).Where(a=>!a.Split('=')[0].Trim().Equals(pair,StringComparison.OrdinalIgnoreCase)).ToList();
         lines.Add(valid.Source);box.Text=string.Join("\r\n",lines);box.CaretIndex=box.Text.Length;box.ScrollToEnd();
         left.Clear();rightValue.Clear();statusWord.Text="已加入列表。点击保存后生效。";return true;
       }catch(Exception ex){statusWord.Text=ex.Message;return false;}
     };
     Col(addRow,M(Btn("加入",()=>addPair(),"outline","",10,13),5),3);Add(s,addRow,4);
     Add(s,statusWord,6);Add(s,Actions("保存并应用",()=>{
       try{
        if((!string.IsNullOrWhiteSpace(left.Text)||!string.IsNullOrWhiteSpace(rightValue.Text))&&!addPair())return;
        if(selector.SelectedIndex==1&&string.IsNullOrWhiteSpace(name.Text)){statusWord.Text="请填写本机 Ollama 模型名。";return;}
        int choice=selector.SelectedIndex;
        if(choice==1&&name.Text.Trim().StartsWith("@")){statusWord.Text="请使用本机模型名。";return;}
        var id=choice==5?Plan.DeepSeek:choice==2?Plan.Gpt:choice==3?Plan.Youdao:choice==4?Plan.Medicine:choice==1?name.Text:"";
        if(Plan.Online(id)&&string.IsNullOrEmpty(Connection.Identity(id))){statusWord.Text="请先通过上方“账号与授权”配置该服务。";return;}
        SaveWords(box.Text,id);ClosePopup();Notice("已应用 "+Engine.Book.Count+" 条自定义译法。当前引擎为 "+Engine.Provider+"。");
        if(selected!=""&&Mode==0&&selection!="")ShowLookup();
       }catch(Exception ex){statusWord.Text=ex.GetBaseException().Message;}
     }),10,5);Popup("术语与翻译设置",s,620,()=>{});if(selected!="")rightValue.Focus();
   }
   public void ToggleDual(){
     DismissLookup();
     if(Dual){CloseDual();return;}
     if(P==null||Document==null){Notice("请先打开可以阅读的 PDF。",true);return;}
     if(Mode!=0)Navigate(0);
     ReadTouch();BeginSpread();oldWidth=wide;oldAside=aside;wide=false;aside=true;Dual=true;
     pageScroll.VerticalScrollBarVisibility=ScrollBarVisibility.Visible;
     ResizePanels();ShowNav();RenderDual();
   }
   void CloseDual(){
     if(!Dual)return;ForgetReadingQueue();StopPage();ClearLinks();Dual=false;EndSpread();pageScroll.VerticalScrollBarVisibility=ScrollBarVisibility.Auto;wide=oldWidth;aside=oldAside;
     BilingualRows.Clear();ResizePanels();ShowNav();if(P!=null)Panels();
   }
   void StopPage(){var previous=pageJob;pageJob=null;if(previous!=null)previous.Cancel();ReleaseViewWork();HidePageProgress();}
   void ShowSegment(Passage part){
     if(!Dual||Document==null)return;
     DismissLookup();freezeSync=DateTime.UtcNow.AddMilliseconds(470);ShowLinked(part,false);SelectRange(part.Start,part.Count,true);if(part.Ranges!=null&&part.Ranges.Count>1){extraRanges=part.Ranges;selection=part.Original;Paint();Selected();}Notice("已在第 "+P.Page+" 页定位原文。");
   }
   void SaveSegment(Passage part,Button b){
     if(!Dual||P==null)return;
     string text="[双语阅读 · 待核对] "+part.Chinese;
     if(!P.Notes.Any(n=>n.Page==P.Page&&n.Start==part.Start&&n.Text==text)){
        P.Notes.Insert(0,new Note{Quote=part.Original,Text=text,Page=P.Page,Start=part.Start,Count=part.Count,Ranges=part.Ranges});
        Paint();RefreshList();RefreshNoteTab();if(!Save())return;
     }
     b.IsEnabled=false;b.Content=T("已保存",12.5,teal,true);Notice("已把原文和译文保存到“笔记”。");
   }
   void AddSegment(StackPanel rows,Passage part,int idx,List<TextBlock> originals){
     var area=Stack();var label=(StackPanel)Group(T((idx+1).ToString("00"),12.5,muted,true));
     if(part.Untranslated)label.Children.Add(M(Badge("原文",gray,bg),8));
     else if(part.Hits>0)label.Children.Add(M(Badge("保护 "+part.Hits+" 处",teal,mint),8));
     var note=Btn("存笔记",()=>{},"link","",6,12.5);
     note.Click+=delegate{SaveSegment(part,note);};
     if(part.Column!=0)label.Children.Add(M(T(part.Column==1?"左栏":"右栏",12,gray),5));
     var tools=Group(Btn("定位原文",()=>ShowSegment(part),"link","",6,12.5),Icon("\uE8C8","复制译文",()=>Copy(part.Chinese)),note);
     Add(area,Pair(label,tools),10,5);
     if(!part.Untranslated){
       var english=T(part.Original,13.5,gray);english.Visibility=showOriginal?Visibility.Visible:Visibility.Collapsed;
       originals.Add(english);Add(area,english,0,6);
     }
     var content=Click(T(part.Chinese,15.5,ink),()=>ShowSegment(part),"none","none",2,3,true);
     content.ToolTip="定位到 PDF 对应段落";Add(area,content,0,10);
     if(!string.IsNullOrEmpty(part.Message))Add(area,T(part.Message,12,amber),0,9);
     var view=Edge(M(area,6),0,0,0,1);segmentViews[part]=view;Add(rows,view);
   }
   public void RenderDual(){RenderDualCore(false);}
   async void RenderDualCore(bool singleRequested){
     StopPage();if(!Dual||P==null||Document==null||closed)return;
     AttachReadingQueue();
     ClearLinks();BilingualRows=new List<Passage>();var shell=new DockPanel();var header=Stack();var p=P;int page=p.Page;var engine=Engine;
     Add(header,Pair(T("段落译文    "+page+" / "+p.Pages,15,ink,true),Single(engine.Provider,12.5,teal)),12,6);
     var originals=new List<TextBlock>();var show=new CheckBox{Content="显示英文",IsChecked=showOriginal,VerticalContentAlignment=VerticalAlignment.Center,FontSize=12.5,Foreground=B(gray),Cursor=Cursors.Hand};
     originalSwitch=show;show.ToolTip="Alt+A 切换段落英文";RoutedEventHandler change=delegate{showOriginal=show.IsChecked==true;foreach(var v in originals)v.Visibility=showOriginal?Visibility.Visible:Visibility.Collapsed;};show.Checked+=change;show.Unchecked+=change;
     Add(header,Pair(T("点译文定位原文",12,gray),show),2,12);
     At(shell,Edge(M(header,17),0,0,0,1));
     var progress=T("准备翻译…",12.5,gray);var cancel=Btn("停止",()=>{},"link","",5,12.5);
     var row=Gr(-1,0,0);var statusBox=Stack();footerMeter=Meter("本页进度",3);Add(statusBox,progress);Add(statusBox,footerMeter,3);Col(row,statusBox,0);Col(row,cancel,1);
     var review=Btn("逐项核对",()=>{},"outline","",7,12.5);review.Visibility=Visibility.Collapsed;Col(row,review,2);

     var items=Stack();var scroll=Scroll(M(items,12));shell.Children.Add(scroll);translationScroll=scroll;StartSpread(shell,row,progress);
     
     var current=new CancellationTokenSource();pageJob=current;var token=current.Token;pageCancel=cancel;Reveal(cancel,!TranslatingBook);
     Action<Passage,int> append=(part,i)=>{
       if(pageJob!=current||token.IsCancellationRequested||p!=P||P.Page!=page||closed||i!=BilingualRows.Count)return;
       BilingualRows.Add(part);AddSegment(items,part,i,originals);if(start>=0&&LinkedPart==null)FromSource(start);
     };
     liveRow=append;
     Action stop=()=>{StopPage();SwitchReading(false);progress.Text="已停止。再次翻译可继续核对本页。";cancel.Content=T("重试",13,accent,true);};
     bool ended=false;
     cancel.Click+=delegate{if(ended){RenderDualCore(true);return;}stop();ended=true;};
     pauseView=()=>{
       if(pageJob!=current)return;
       var card=pageCard;
       StopPage();
       pageCard=card;Reveal(card,true);
       loadingText.Text="第 "+page+" 页已暂停";
       pagePercentage.Text="";pageTime.Text="";
       pageCaption.Text="点击上方“继续翻译”，也可单独翻译本页。";
       pageCaption.ToolTip=pageCaption.Text;
       progress.Text="全文已暂停  ·  本页尚未完成";
       ended=true;Reveal(cancel,true);cancel.Content=T("翻译本页",13,accent,true);
       cancel.Tag="翻译本页";System.Windows.Automation.AutomationProperties.SetName(cancel,"翻译本页");
     };
     try{
       // A paused queue must not send fresh requests just because the user turns a page.
       if(!singleRequested&&readingQueue.Started&&!readingQueue.Running&&!readingQueue.Finished.Contains(page)){pauseView();return;}
       var result=await ViewPage(page,token);
       if(pageJob!=current||token.IsCancellationRequested||p!=P||P.Page!=page||closed)return;
       bool scanned=result.Scan!=null;
       if(scanned){
         Document.Layer=result.Scan;
         if(raw!=null){bound=true;raw.Text=result.Scan.Text;bound=false;}Selected();
       }
       var pieces=result.Rows;
       if(scanned)Add(items,Box(T("本页为英文 OCR 识别结果，请核对数字、符号与专有名词。",12.5,amber),"#FFF5DF",9,6),11,0);
       if(pieces.Count==0){SwitchReading(false);Add(items,T("未识别到英文文字。可查看原图，或给当前页添加笔记。",14,gray),25);progress.Text="本页没有可翻译的文字。";cancel.Visibility=Visibility.Collapsed;return;}
       if(pieces[0].Spanish&&(engine.Model==""||engine.Model==Plan.Medicine)){
          SwitchReading(false);
          Add(items,T("检测到西班牙语摘要。当前引擎仅支持英译中。可在“术语与引擎”里切换到支持西班牙语的引擎，再翻译本页。",14,gray),25);
          progress.Text="西班牙语摘要  ·  已保留原文";cancel.Visibility=Visibility.Collapsed;return;
       }
       for(int i=BilingualRows.Count;i<pieces.Count;i++){
          token.ThrowIfCancellationRequested();append(pieces[i],i);
          if(i%12==11)await Task.Delay(1,token);
       }
       if(pageJob!=current)return;
       DisplayStep(new TranslationStep(result.Cached?"正在排版缓存译文":"正在按原版式排版",pieces.Count,pieces.Count));
       var source=Document.SharedSource();var scan=Document.Layer;var rows=BilingualRows.ToList();
       progress.Text="正在按原版式排版…";
       string message;
       try{
         var ready=await Task.Run(()=>ParallelPdf.Preview(source,page-1,scan,rows,2450,token),token);
         if(pageJob!=current||token.IsCancellationRequested||p!=P||P.Page!=page||closed)return;
         ShowSheet(ready);
         message="原位译出 "+ready.Placed+" 段"+(ready.Overflow.Count>0?"  ·  "+ready.Overflow.Count+" 段见页末补排":"");
         if(ready.Overflow.Count>0){
           int hop=0;
           var more=Btn("查看补排",()=>{var part=ready.Overflow[hop++%ready.Overflow.Count];ShowOverflow(part);},"outline","",7,12.5);
           row.ColumnDefinitions.Add(new ColumnDefinition{Width=GridLength.Auto});Col(row,more,3);
         }
         if(ready.Placed==0&&ready.Overflow.Count>0)SwitchReading(false);
       }catch(OperationCanceledException){throw;}
        catch(Exception ex){
           if(pageJob!=current||token.IsCancellationRequested||p!=P||P.Page!=page||closed)return;
           message="原版排版失败，已显示段落译文";SwitchReading(false);
           Add(items,T(ex.GetBaseException().Message,12,amber),10);
        }
       int missing=BilingualRows.Count(v=>v.Untranslated&&!string.IsNullOrEmpty(v.Message));
       if(missing>0)message+="  ·  "+missing+" 段未译出";
       int attention=BilingualRows.Count(v=>!string.IsNullOrEmpty(v.Message));
       progress.Text=(scanned?"英文 OCR  ·  ":"")+message+(attention>0?"  ·  "+attention+" 段待核对":"")+"  ·  "+engine.Provider;
       cancel.Visibility=Visibility.Collapsed;
       if(attention>0){
         var flagged=BilingualRows.Where(q=>q.Message!="").OrderBy(q=>q.Untranslated?1:0).ToList();int at=0;
         review.Visibility=Visibility.Visible;
         review.Click+=delegate{
           var part=flagged[at];if(PageMode)SwitchReading(false);ShowSegment(part);ShowLinked(part,true);
           progress.Text="第 "+(at+1)+" / "+flagged.Count+" 处    ·    "+(part.Untranslated?"保留原文":"请核对译文");
           Notice(part.Message,true);at=(at+1)%flagged.Count;
         };
       }
       Notice(ChineseOnly?"点击中文段落可选中对应原文。按 F8 恢复对照。":"拖动中线调宽，双击等宽。F8 专注中文，F9 左右互换。点译文核对原文，拖选后按 Ctrl+C 复制。");
     }catch(OperationCanceledException){
        if(pageJob==current){
           if(TranslatingBook){RenderDual();return;}
           if(pauseView!=null)pauseView();
        }
      }
      catch(Exception ex){
         if(pageJob==current){
           SwitchReading(false);Reveal(cancel,true);
           var failure=ex as PageInterrupted;
           if(failure!=null){
             for(int i=BilingualRows.Count;i<failure.Done.Count;i++)append(failure.Done[i],i);
           }
           bool limited=failure!=null&&(failure.Code=="youdao_411"||failure.Code=="youdao_412");
           string count=failure==null?"":"  ·  已处理 "+failure.Done.Count+" / "+failure.Total+" 段";
           progress.Text=(limited?"有道限流":"翻译中断")+count;ended=true;
           cancel.Content=T("重试",13,accent,true);cancel.Tag="重试";
           System.Windows.Automation.AutomationProperties.SetName(cancel,"重试");
           var warning=Stack();var options=new WrapPanel();
           string reason=IsYoudao(engine.Model)?Plan.Info(ex):ex.GetBaseException().Message;
           var messageText=T(reason,13,amber);messageText.Tag="TranslationFailure";Add(warning,messageText,0,7);
           if(engine.Model==Plan.Gpt)options.Children.Add(Btn("管理用量",ManageUsage,"outline"));
           if(engine.Model==Plan.DeepSeek)options.Children.Add(Btn("DeepSeek 设置",DeepSettings,"outline"));
           if(IsYoudao(engine.Model)){
             if(failure!=null&&failure.Done.Count>0){
               var resume=Btn("继续本页",()=>RenderDualCore(true),"main","",10,12.5);
               resume.ToolTip="复用已缓存译文，从中断处继续";options.Children.Add(resume);
             }
             options.Children.Add(M(Btn("有道设置",()=>Accounts("",true),"outline","",10,12.5),5));
           }
           if(engine.Online)options.Children.Add(Btn("切换离线",()=>ApplyEngine(""),"outline","",10,12.5));
           if(options.Children.Count>0)Add(warning,options);
           Add(header,Box(warning,"#FFF7E9",11,11),0,9);
         }
       }
      finally{if(pageJob==current){pageJob=null;HidePageProgress();}current.Dispose();}
   }
 }
}
