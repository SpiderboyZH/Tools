using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Text;
namespace PaperMind{
 public partial class Reader{
   bool followUp=true;
   string DialogueFile(Paper p){
      return Path.Combine(Store.Home,"chats-v3",LocalSecret.Key("paper:"+p.Id)+".dat");
   }
   public List<QuestionTurn> ReadTurns(Paper p){
      if(Connection.SessionOnly)return new List<QuestionTurn>(Connection.LocalHistory(p.Id));
      var file=DialogueFile(p);
      if(!File.Exists(file))return new List<QuestionTurn>();
      var list=Shelf.Json().Deserialize<List<QuestionTurn>>(LocalSecret.Read(file));
      if(list==null||list.Any(x=>x==null||x.Q==null||x.A==null))throw new InvalidDataException("问答记录格式有误。");
      return list;
   }
   void RecordTurn(Paper paper,QuestionTurn turn){
      if(Connection.SessionOnly){Connection.LocalHistory(paper.Id).Add(turn);return;}
      var turns=ReadTurns(paper);turns.Add(turn);
      LocalSecret.Save(DialogueFile(paper),Shelf.Json().Serialize(turns));
   }
   static Note SourceNote(QuestionTurn t,string text=""){
      return new Note{Page=t.Page,Start=t.Start,Count=t.Count,Quote=t.Quote??"",Ranges=t.Ranges,Text=text};
   }
   void SaveTurn(QuestionTurn t){
      var note=SourceNote(t);var sources=new StringBuilder();bool located=note.Start>=0;
      foreach(int number in ReadingScope.Cited(t)){
        var e=ReadingScope.Anchor(t,number);
        sources.Append("\n- [S").Append(number).Append("] ").Append(Shelf.Clean(e.Title)).Append(" · ").Append(e.Label);
        if(!located&&e.PaperId==P.Id){
          note.Page=e.Page;located=true;
          if(e.Start>=0&&e.Count>0&&e.Count<=420){
            note.Start=e.Start;note.Count=e.Count;note.Ranges=e.Ranges;note.Quote=e.Text;
          }
        }
      }
      note.Text="[AI 草稿 · 待核对] "+P.Label(note.Page)+" · "+t.Origin+"\n"+t.Q+
        (sources.Length==0?"":"\n\n**来源对照**"+sources.ToString()+"\n")+"\n"+t.A;
      if(!P.Notes.Any(n=>n.Page==note.Page&&n.Start==note.Start&&n.Text==note.Text))P.Notes.Insert(0,note);
      AfterNote();
   }
   readonly Dictionary<string,string> sessions=new Dictionary<string,string>();
   int showTurns=8;
   string SessionId(){
     string id;
     if(sessions.TryGetValue(P.Id,out id))return id;
     var turn=ReadTurns(P).LastOrDefault();
     return sessions[P.Id]=turn==null?Guid.NewGuid().ToString("N"):turn.Session??"";
   }
   IEnumerable<QuestionTurn> Conversation(){
     var session=SessionId();
     return ReadTurns(P).Where(x=>(x.Session??"")==session);
   }
   void SwitchChat(string id){
     if(request!=null){Notice("请先停止生成。");return;}
     ClosePopup();ResetSession();sessions[P.Id]=id;ShowTab(2);
   }
   void NewChat(){SwitchChat(Guid.NewGuid().ToString("N"));}
   public void History(){
      if(P==null)return;
      var p=P;var body=M(Stack(),20,14);List<QuestionTurn> items=null;
      try{items=ReadTurns(p);}catch{Add(body,T("本机无法读取这篇文献的加密问答。原文件已保留。",13,amber));}
      if(items==null||items.Count==0){
        if(items!=null)Add(body,T("这篇文献还没有已完成的问答。",14,gray),0,9);
        Popup("本篇问答",body,545);return;
      }
      Add(body,T(p.Title,15,ink,true),0,6);
      var groups=items.GroupBy(t=>t.Session??"").OrderByDescending(g=>items.LastIndexOf(g.Last())).ToList();
      Add(body,Pair(T((Connection.SessionOnly?"临时问答，退出后清空":"本机全部账号")+"  ·  "+groups.Count+" 个会话",12.5,teal),Group(Btn("新对话",NewChat,"tab"),Btn("清空本篇问答",()=>{
         if(request!=null){Notice("请先停止当前回答。");return;}
         if(MessageBox.Show(this,"清空本机这篇文献的所有问答？已存的笔记会保留。","清空问答",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
         if(Connection.SessionOnly)Connection.LocalHistory(p.Id).Clear();else File.Delete(DialogueFile(p));NewChat();Notice("已清空本篇问答。");
      },"small","",6,12.5))),0,10);
      var selector=Stack();
      foreach(var g in groups){
        var id=g.Key;var first=g.First();
        var name=Shelf.Clean(string.IsNullOrEmpty(first.UserText)?first.Q:first.UserText);
        var row=Pair(Single((id==SessionId()?"当前   ":"")+name,13.5,ink,true),T(g.Count()+" 轮   "+g.Last().Time,12,muted));
        var button=Click(row,()=>SwitchChat(id),id==SessionId()?pale:white,"none",10,8,true);
        button.Tag="继续会话 "+name;button.ToolTip="点击继续这个会话";Add(selector,button,0,3);
      }
      var choices=Scroll(selector);choices.MaxHeight=170;Add(body,choices,0,12);
      var active=items.Where(v=>(v.Session??"")==SessionId()).ToList();
      if(active.Count==0)Add(body,T("选择上方会话继续阅读。",13,gray));
      int position=active.Count;
      var more=Btn("查看更早的问答",()=>{},"outline","",9,13);
      var list=Stack();Add(body,list);Add(body,more,2,6);
      Action append=()=>{
         int end=Math.Max(0,position-8);
         while(position>end){
           var t=active[--position];var content=Stack();
           Add(content,Pair(T(t.Origin,12.5,teal,true),T(t.Time,12,muted)),0,6);
           Add(content,T(t.Q,14,ink,true),0,7);
           if(!string.IsNullOrWhiteSpace(t.Quote)){
             var excerpt=T(Plan.TrimContext(Shelf.Clean(t.Quote),215)+(t.Quote.Length>215?"…":""),12.5,gray);
             Add(content,Box(excerpt,bg,8,5),0,8);
           }
           Add(content,AnswerText(t.A,14.5,t),0,8);
           Add(content,Pair(Btn("回到"+p.Label(t.Page),()=>{ClosePopup();GoNote(p,SourceNote(t));},"link","",4,12.5),
             Group(Btn("放大阅读",()=>ReadAnswer(t),"link","",6,12.5),Btn("复制回答",()=>Copy(t.A),"link","",6,12.5),Btn("存为笔记",()=>{ClosePopup();SaveTurn(t);},"outline","",8,12.5))));
           Add(list,Box(content,white,13,9,line),0,10);
         }
         if(position<=0)more.Visibility=Visibility.Collapsed;
      };
      more.Click+=delegate{append();};append();
      Popup("本篇问答",body,750);
   }
   IEnumerable<QuestionTurn> Previous(){
     if(!followUp||P==null||SendingProfile=="")return Enumerable.Empty<QuestionTurn>();
     string id=SendingProfile;
     return Conversation().TakeWhile(v=>revision==null||v.Id!=revision.Id).Where(v=>v.Profile==id).Reverse().Take(8).Reverse().ToArray();
   }
   void PreviewTurn(){
     try{
       var plan=Prepare();
       var prompt=Compose(plan);
       var turns=Previous().Select(t=>new {Q=Plan.TrimContext(t.Q,850),A=Plan.TrimContext(t.A,2200)}).ToArray();
       var s=new StringBuilder();
       foreach(var t in turns){
         s.AppendLine("上轮问题    "+t.Q);s.AppendLine("上轮回答    "+t.A);s.AppendLine();
       }
       s.Append(prompt);
       string pic=plan.HasFigure?figure:null;
       OpenFormatted((useLocal?"本机模型":"ChatGPT")+" 提问预览",s.ToString(),doc=>{
         SectionLabel(doc,"本次包含 "+turns.Length+" 轮历史 · "+plan.Sources.Count+" 个来源"+(pic==null?"":" · 另附下图"));
         if(pic!=null)doc.Blocks.Add(new System.Windows.Documents.BlockUIContainer(Thumbnail(pic,240)));
         foreach(var t in turns){
           SectionLabel(doc,"上轮问题");doc.Blocks.Add(Plain(t.Q));
           SectionLabel(doc,"上轮回答");AppendAnswer(doc,t.A);
         }
         SectionLabel(doc,"本次提问");doc.Blocks.Add(Plain(prompt));
       },"原始文本");
     }catch(Exception e){chatError=e.Message;Panels();Notice(chatError,true);}
   }
 }
}