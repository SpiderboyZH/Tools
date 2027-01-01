using System;
using System.Linq;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using UI=System.Windows.FrameworkElement;
namespace PaperMind {
 public partial class Reader {
   TextBox composer;
   Paper returnPaper;
   int returnPage;
   static string TitleFor(QuestionTurn t){
     if(t.Sources==null)return t.Q;
     return string.IsNullOrWhiteSpace(t.UserText)?(string.IsNullOrEmpty(t.TaskName)?t.Q:t.TaskName):t.UserText;
   }
   void AskSelection(){
     if(request==null&&SelectedText!=""&&figure==null&&revision==null)material=Material.Auto;
     if(Dual&&!ChineseOnly&&ChineseFragment)FocusChinese();
     ShowTab(2);FocusComposer();
   }
   void EditQuestion(QuestionTurn t,bool regenerate){
     if(request!=null)return;
     if(t.HasFigure){Notice("图片未保存在历史中，请重新框选原图。");return;}
     if(t.Sources==null||t.Sources.Count==0){Notice("旧记录没有材料快照，请重新选择阅读范围。");return;}
     ClearDraft();question=t.UserText;revision=t;taskNo=Math.Max(0,Array.IndexOf(Tasks,t.TaskName));
     if(regenerate&&(Connected||useLocal)&&SendingProfile==t.Profile&&t.Origin==(useLocal?"Ollama · "+model:"ChatGPT · "+Connection.Data.Current.Selected)){
       StartSend();return;
     }
     Panels();FocusComposer();
     if(regenerate)Notice("当前模型已变更。请检查发送预览后再发送。");
   }
   void FocusComposer(){
     Dispatcher.BeginInvoke(new Action(()=>{if(composer!=null&&composer.IsVisible){
       composer.Focus();composer.CaretIndex=composer.Text.Length;
     }}),DispatcherPriority.Input);
   }
   void OpenSource(Evidence src){
     var p=Store.Data.Papers.FirstOrDefault(x=>x.Id==src.PaperId);
     if(p==null){Notice("文献已移出本机文献库。",true);return;}
     if(request!=null&&p!=P){Notice("请在生成结束后切换文献。");return;}
     Store.Ensure(p);
     bool elsewhere=P!=p;
     if(elsewhere){returnPaper=P;returnPage=P.Page;}
     var note=new Note{Page=src.Page,Start=src.Start,Count=src.Count,Quote=src.Text,Ranges=src.Ranges};
     if(src.Kind==""){
       var text=p.PageText(src.Page)??"";
       if(src.Start<0||src.Start>text.Length-src.Count||text.Substring(src.Start,src.Count)!=src.Text){
         var pos=Shelf.Locate(text,src.Text);note.Start=pos[0];note.Count=pos[1];
       }
     }
     ClosePopup();GoNote(p,note);
     if(elsewhere)ShowTab(2);
     if(note.Start<0)Notice("已定位到 "+src.Label+"，请核对原页。");
     else if(src.Kind.StartsWith("中文"))Notice("已定位译文对应的原文段落。");
     else Notice("已定位材料所在位置，请核对论断与原文。");
   }
   void ViewEvidence(QuestionTurn t){
     var s=M(Stack(),20,13);var used=ReadingScope.Cited(t);
     Add(s,T(t.Scope+"   ·   "+t.Context,13,teal,true),0,6);
     Add(s,T("编号只说明材料来自哪里。请对照原文，确认回答是否忠实。",13,gray),0,13);
     for(int i=0;i<t.Sources.Count;i++){
       var v=t.Sources[i];string tag="[S"+(i+1)+"]  "+v.Label;
       var header=Pair(T((used.Contains(i+1)?"已引用   ":"")+tag+"   "+v.Kind,13,teal,true),Btn("定位原文",()=>OpenSource(v),"tab","",8,12.5));
       Add(s,header,5,4);Add(s,T(v.Title,13.5,ink,true),0,5);
       Add(s,Box(T(t.HasFigure?"框选图片未保存，可查看对应原页。":v.Text,14,gray),bg,10,6),0,12);
     }
     Popup("本次参考材料",s,720);
   }
   void SourceButtons(StackPanel body,QuestionTurn t){
     if(t.Sources==null||t.Sources.Count==0){
       Add(body,Btn("回到"+P.Label(t.Page),()=>GoNote(P,SourceNote(t)),"link","",4,12));return;
     }
     var cited=ReadingScope.Cited(t);
     var all=Btn("材料 "+t.Sources.Count,()=>ViewEvidence(t),"link","",4,12);
     if(cited.Length==0)Add(body,Pair(T("未标注有效来源，请核对",12,amber),all),0,4);
     else{
       var links=new WrapPanel();
       foreach(int n in cited.Take(6)){
         var src=ReadingScope.Anchor(t,n);
         var link=Btn("S"+n+" · p."+src.Page,()=>OpenSource(ReadingScope.Anchor(t,n)),"tab","",6,12);
         link.ToolTip=src.Title+"\n"+src.Label+"\n"+Shelf.Clip(Shelf.Clean(src.Text),165);
         link.Padding=new Thickness(6,3,6,3);link.Margin=new Thickness(0,1,5,4);links.Children.Add(link);
       }
       links.Children.Add(all);Add(body,links,2,3);
     }
   }
   UI RenderQuestion(QuestionTurn t){
     var text=Stack();
     if(!string.IsNullOrWhiteSpace(t.Quote)){
       var citation=Edge(M(T(Shelf.Clip(Shelf.Clean(t.Quote),84),12.5,"#F0F7FF"),8),2,0,0,0,"none");
       citation.BorderBrush=B("#9CFFFFFF");Add(text,citation,1,6);
     }
     Add(text,T(TitleFor(t),14,white,true));
     var bubble=Box(text,blue,12,16);bubble.CornerRadius=new CornerRadius(16,16,4,16);
     bubble.HorizontalAlignment=HorizontalAlignment.Right;
     var questionLine=Stack();questionLine.Margin=new Thickness(20,0,0,0);
     var sourceLabel=Single((string.IsNullOrEmpty(t.UserText)?"":t.TaskName+"  ·  ")+t.Scope,11.8,muted);
     sourceLabel.HorizontalAlignment=HorizontalAlignment.Right;
     if(t.Scope!="")Add(questionLine,sourceLabel,0,5);
     Add(questionLine,bubble);return questionLine;
   }
   UI AnswerName(string name){
     var icon=Box(Symbol("spark",14,accent),pale,0,11);icon.Width=22;icon.Height=22;icon.VerticalAlignment=VerticalAlignment.Center;
     var bar=Gr(25,-1);Col(bar,icon,0);Col(bar,M(Single(name,12.5,gray,true),4),1);
     return bar;
   }
   UI RenderTurn(QuestionTurn t){
     var row=Stack();
     Add(row,RenderQuestion(t),10,11);
     var actions=Group(Icon("\uE8C8","复制原文",()=>Copy(t.A),gray,13),
         Icon("\uE740","放大阅读",()=>ReadAnswer(t),accent,13));
     Add(row,Pair(AnswerName(t.Origin),actions),0,7);
     Add(row,AnswerText(t.A,14.5,t),0,8);
     SourceButtons(row,t);
     var tools=new WrapPanel();
     if(!t.HasFigure&&t.Sources!=null&&request==null){
       var edit=Btn("编辑提问",()=>EditQuestion(t,false),"small","",4,12);
       edit.ToolTip="沿用本轮资料，修改后发为新一轮";tools.Children.Add(edit);
       var retry=Btn("重新生成",()=>EditQuestion(t,true),"small","",4,12);
       retry.ToolTip="沿用本轮资料和此前对话，保留旧回答";tools.Children.Add(retry);
     }
     tools.Children.Add(Btn("存为笔记",()=>SaveTurn(t),"link","",5,12));
     Add(row,tools,0,12);
     return Edge(row,0,0,0,1);
   }
   void Welcome(){
     var intro=Stack();
     var logo=Box(Symbol("spark",24,white),blue,0,14);logo.Width=logo.Height=43;
     logo.Background=Wash("#51B9FF","#155BE5",57);logo.HorizontalAlignment=HorizontalAlignment.Left;
     Add(intro,logo,2,12);
     Add(intro,T("从哪里开始读？",20,ink,true),0,3);
     Add(intro,T("选中原文或译文，直接提问。也可以先选一项精读任务。",13,gray),0,15);
     Add(panel,M(intro,4),13);
     var menu=Stack();int k=0;
     foreach(int index in new[]{5,6,2,11}){
       int i=index;
       var row=Gr(30,-1,15);var icon=new[]{"idea","chart","\uE8A5","goal"}[k];
       var color=new[]{"#AE5E00","#11845E",accent,"#8750C5"}[k];
       var motif=Symbol(icon,18,color);motif.HorizontalAlignment=HorizontalAlignment.Left;
       Col(row,motif,0);Col(row,T(Tasks[i],13.5,ink,true),1);Col(row,Symbol("\uE76C",11,muted),2);
       var action=Click(row,()=>{taskNo=i;Panels();FocusComposer();},i==taskNo?pale:"none","none",11,9,true);
       action.Tag=Tasks[i];action.ToolTip=Prompts[i];Add(menu,action);
       if(++k<4){var rule=Box(null,line);rule.Height=1;rule.Margin=new Thickness(42,0,10,0);menu.Children.Add(rule);}
     }
     Add(panel,Box(menu,bg,3,15),0,8);
     Add(panel,Btn("全部精读任务",ChooseTask,"link","",3,12.8),1,9);
     if(!Connected&&!useLocal)Add(panel,M(T("可复制提示词，或在设置中选择 ChatGPT 或本机 Ollama。",12.5,muted),4),1,8);
   }
   void Assistant(DockPanel shell){
     LoadStudy();
     var history=Btn("本篇问答",History,"link","\uE81C",3,13);
     history.HorizontalAlignment=HorizontalAlignment.Left;
     var top=Pair(history,Group(Icon("\uE710","新对话",NewChat,accent),Icon("\uE713","问答设置",StudySettings)));
     At(shell,Edge(M(top,15,2),0,0,0,1));
     if(returnPaper!=null&&returnPaper!=P&&Store.Data.Papers.Contains(returnPaper)){
       var p=returnPaper;int page=returnPage;
       At(shell,Btn("返回对比会话",()=>{if(request!=null)return;returnPaper=null;Open(p,page);ShowTab(2);},"tab","\uE72B",5,12));
     }
     BuildComposer(shell);
     panel=Stack();sideScroll=Scroll(M(panel,16));shell.Children.Add(sideScroll);
     var scroll=sideScroll;UI target=null;streamPane=null;
     try{
       var items=Conversation().ToList();
       if(unsaved!=null)items.Add(unsaved);
       if(items.Count==0&&pending==null)Welcome();
       if(items.Count>showTurns)Add(panel,Btn("显示更早的对话",()=>{showTurns+=8;Panels();sideScroll.ScrollToTop();},"link","",4,12),8);
       foreach(var t in items.Skip(Math.Max(0,items.Count-showTurns))){
         target=RenderTurn(t);Add(panel,target,3,3);
       }
     }catch(Exception){Add(panel,T("本机问答未能载入。原文件已保留，请检查文献库。",13,amber),10);}
     if(pending!=null){
       Add(panel,RenderQuestion(pending),10,8);
       Add(panel,AnswerName("正在生成  ·  "+pending.Origin),3,8);
       string partial;lock(live)partial=live.ToString();
       streamPane=Box(AnswerText(partial,14.5,pending));
       Add(panel,streamPane,0,12);
     }
     if(chatError!="")Add(panel,Box(T(chatError,13,amber),"#FFF5E6",9,6),5,10);
     int limit=showTurns;
     Dispatcher.BeginInvoke(new Action(()=>{
       if(scroll!=sideScroll||Tab!=2||!scroll.IsVisible||limit>8)return;
       if(pending!=null||chatError!="")scroll.ScrollToEnd();
       else if(target!=null)scroll.ScrollToVerticalOffset(Math.Max(0,target.TranslatePoint(new Point(),panel).Y-5));
     }),DispatcherPriority.Loaded);
   }
   void BuildComposer(DockPanel shell){
     var form=M(Stack(),12,9);bool ready=useLocal||Connected,working=request!=null;
     var inputs=Stack();var well=Stack();
     scope=Single("",12.5,accent,true);RefreshPrompt();
     var select=Click(Pair(scope,Symbol("\uE70D",10,accent)),PickScope,pale,"none",7,6,true);select.Tag="阅读范围";System.Windows.Automation.AutomationProperties.SetName(select,"阅读范围");select.Template=capsuleTemplate;
     var task=Btn(Tasks[taskNo],ChooseTask,"small","\uE70D",3,12);
     task.ToolTip=Prompts[taskNo]+"\n点击更换精读任务";
     Add(inputs,Pair(select,Group(Icon("\uE722","框选图表",PickFigure,accent,16),task)),0,2);
     if(figure!=null){
       var img=Thumbnail(figure,62);
       Add(inputs,Pair(img,Icon("\uE711","移除图片",()=>{figure=null;material=Material.Auto;taskNo=0;Panels();})),0,6);
     }
     if(revision!=null)Add(inputs,Pair(T("沿用原材料，保留旧回答",12,teal),Btn("取消编辑",()=>{ClearDraft();Panels();},"link","",2,12)),0,4);
     composer=Input(question,14,true);var input=composer;
     input.Background=B("none");input.BorderThickness=new Thickness(0);input.Padding=new Thickness(7,6,7,5);input.MinHeight=48;input.Height=56;input.MaxLength=3000;input.ToolTip="Enter 发送，Shift + Enter 换行";
     input.TextChanged+=delegate{question=input.Text;};
     input.PreviewKeyDown+=delegate(object sender,KeyEventArgs e){
       if(e.Key==Key.Enter&&Keyboard.Modifiers==ModifierKeys.None&&!e.IsRepeat){e.Handled=true;if(ready)StartSend();else PreviewTurn();}
     };
     Add(inputs,Hint(input,"输入问题，或直接使用精读任务"),2,3);
     var follow=new CheckBox{Template=toggleTemplate,Content="连续追问",IsChecked=followUp,Foreground=B(gray),FontSize=12,VerticalAlignment=VerticalAlignment.Center,VerticalContentAlignment=VerticalAlignment.Center};
     follow.Click+=delegate{followUp=follow.IsChecked==true;};
     follow.ToolTip="附带本会话同一账号或本机模型最近 8 轮文字，各保留问题前 850 字、回答前 2200 字。可在预览中查看。";
     var preview=Btn(ready?"发送预览":"查看提示词",PreviewTurn,"link","",2,12.5);
     inputs.IsEnabled=!working;Add(well,inputs);
     var send=working?Btn("停止生成",()=>{CancelAI();chatError="已停止，部分回答未保存。";Panels();},"outline","",8,12.5):
       Btn(useLocal?"发送到本机模型":ready?"发送给 ChatGPT":"连接 ChatGPT 会员",StartSend,"main","",10,12.5);
     if(ready&&!working){
       send.Content=Symbol("send",18,white);send.Width=send.Height=32;send.Padding=new Thickness(0);send.ToolTip=send.Tag+"   Enter";
     }
     string display=useLocal?"Ollama  ·  "+model:Connected?"ChatGPT  ·  "+Connection.Data.Current.Selected:"选择模型";
     var engine=Single(display,12.2,gray,true);
     var change=Click(Pair(engine,M(Symbol("\uE70D",10),6)),StudySettings,"none","none",5,5,true);
     change.ToolTip=display+"  ·  问答设置";change.IsEnabled=!working;
     Add(well,Pair(change,send),0,1);
     var field=Box(well,"#F7F8FA",8,19,"#DFE2E7");
     input.IsKeyboardFocusedChanged+=delegate{field.BorderBrush=B(input.IsKeyboardFocused?"#3290F4":"#DFE2E7");field.Background=B(input.IsKeyboardFocused?white:"#F7F8FA");};
     Add(form,field,2,6);
     follow.IsEnabled=preview.IsEnabled=!working;
     Add(form,M(Pair(follow,preview),4),0,1);
     string tip=(study.Include?"含个人背景 · ":"")+(Connection.SessionOnly?"临时记录":"本机保存")+" · 回答请核对";
     var note=Single(tip,11.5,muted);note.HorizontalAlignment=HorizontalAlignment.Center;Add(form,note,3);
     At(shell,form,Dock.Bottom);
   }
 }
}
