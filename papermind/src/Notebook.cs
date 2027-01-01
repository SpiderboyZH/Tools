using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Collections.Generic;
using System.Text;
using System.IO;
using System.Threading;
using Microsoft.Win32;
namespace PaperMind{
 public partial class Reader{
   Button bookmarkButton;
   bool Marked(){return P!=null&&P.Notes.Any(n=>n.Bookmark&&n.Page==P.Page);}
   void UpdateBookmark(){
     if(bookmarkButton==null)return;
     bool yes=Marked();
     bookmarkButton.Content=new System.Windows.Shapes.Path{Data=System.Windows.Media.Geometry.Parse("M2,1 L12,1 L12,14 L7,10.5 L2,14 Z"),Stroke=B(yes?accent:gray),StrokeThickness=1.3,Fill=B(yes?accent:"none"),Width=15,Height=16};
     bookmarkButton.ToolTip=(yes?"移除页书签":"添加页书签")+"   Ctrl+B";bookmarkButton.Background=B(yes?pale:"none");
   }
   public void Bookmark(){
      if(P==null||Document==null)return;
      var note=P.Notes.FirstOrDefault(t=>t.Page==P.Page&&t.Bookmark);
      if(note==null)P.Notes.Insert(0,new Note{Page=P.Page,Bookmark=true,Text="第 "+P.Page+" 页书签"});
      else {if(note.Text!="第 "+P.Page+" 页书签"&&MessageBox.Show(this,"这条书签含有自定义笔记，确认移除吗？","书签",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
       P.Notes.Remove(note);}
      UpdateBookmark();RefreshList();RefreshNoteTab();if(Save())Notice(note==null?"已添加书签。在“笔记”中可查找所有页书签。":"已移除页书签。");
   }
   public void GoNote(Paper paper,Note n){
     if(Mode!=0||P!=paper||Document==null)Open(paper,n.Page);
     if(P==paper&&Document!=null){
       Jump(n.Page,n.Start,n.Count);
       if(n.Ranges!=null&&n.Ranges.Count>1){extraRanges=n.Ranges;selection=n.Quote;Paint();Selected();}
     }
   }
   static string Category(Note note){
     if(note.Bookmark)return "书签";
     if(note.Text.StartsWith("[双语阅读")||note.Text.StartsWith("[离线机译")||note.Text.StartsWith("[科研词条")||note.Text.StartsWith("[Ollama"))return "译文";
     if(note.Text.StartsWith("[AI 草稿"))return "AI 草稿";
     return string.IsNullOrWhiteSpace(note.Text)?"高亮":"笔记";
   }
   public List<KeyValuePair<Paper,Note>> FilterNotes(){
     var all=Store.Data.Papers.SelectMany(p=>p.Notes.Select(n=>new KeyValuePair<Paper,Note>(p,n)));
     return all.Where(e=>(noteFilter==""||noteFilter==Category(e.Value))&&(Has(e.Key,noteQuery)||(e.Value.Quote+" "+e.Value.Text).IndexOf(noteQuery.Trim(),StringComparison.OrdinalIgnoreCase)>=0)).OrderByDescending(t=>t.Value.Created).ToList();
   }
   public string NotesFile(){
     var b=new StringBuilder("# PaperMind 文献笔记\n");
     foreach(var group in FilterNotes().GroupBy(v=>v.Key)){
       var p=group.Key;b.AppendLine().AppendLine("## "+p.Title).AppendLine().AppendLine(p.Credit);
       if(p.Doi!="")b.AppendLine("DOI  "+p.Doi);
       if(p.Group!=""||p.Tags!="")b.AppendLine(string.Join("  ·  ",new[]{p.Group,p.Tags}.Where(t=>t!="")));
       if(p.Demo)b.AppendLine("摘要导读，页码指向导读。");
       foreach(var entry in group){
        var note=entry.Value;b.AppendLine().AppendLine("### "+p.Label(note.Page)+"  ·  "+Category(note)+"  ·  "+note.Created).AppendLine();
        if(note.Quote!="")b.AppendLine("> "+Shelf.Clean(note.Quote)).AppendLine();
        if(note.Text!="")b.AppendLine(note.Text);
       }
     }return b.ToString();
   }
   public void ExportNotebook(){
      if(FilterNotes().Count==0){Notice("没有可导出的笔记。");return;}
      Output("PaperMind-笔记.md","Markdown|*.md",NotesFile());
   }
   public void Notebook(){
     var frame=M(new DockPanel(),32,21);body.Child=frame;
     var q=Input(noteQuery,13.5);var ask=SearchField(q,"搜索笔记、文献或标签",264);
     At(frame,Pair(T("我的笔记",26,ink,true),Group(M(ask,11),Btn("导出筛选结果",ExportNotebook,"main","\uE896",12,13))));
     var filters=Stack(true);var rows=Stack();var scroll=Scroll(rows);var count=T("",13,muted);
     var tray=SegmentTray(filters,true);tray.HorizontalAlignment=HorizontalAlignment.Left;
     At(frame,M(Pair(tray,count),0,18));frame.Children.Add(scroll);
     Action update=()=>{
       var items=FilterNotes();count.Text=items.Count+" 条记录    ·    "+items.Select(v=>v.Key).Distinct().Count()+" 份文献";rows.Children.Clear();
       if(items.Count==0){
         var empty=Stack();Add(empty,T("这里还没有记录",16,ink,true),0,7);
         Add(empty,T("在阅读页面拖选文字后点击“高亮”或“笔记”。按 Ctrl+B 可收藏整页。",14,gray));
         Add(rows,Box(empty,white,24,14,line));return;
       }
       foreach(var pair in items){
         var p=pair.Key;var n=pair.Value;var piece=Stack();
         var title=Gr(0,-1,0);
         Col(title,Badge(Category(n),n.Bookmark?accent:teal,n.Bookmark?pale:mint),0);
         var link=Click(Single(p.Title,14.5,ink,true),()=>GoNote(p,n),"none","none",6,1,true);link.ToolTip=p.Title;
         Col(title,link,1);Col(title,T(n.Created,12,muted),2);Add(piece,title,0,8);
         if(n.Quote!=""){
           var quote=Click(T(Shelf.Clip(Shelf.Clean(n.Quote),580),14,"#5C4B20"),()=>GoNote(p,n),"#FFF8E2","none",12,9,true);
           Add(piece,quote,0,8);
         }
         if(n.Text!="")Add(piece,NoteText(Shelf.Clip(n.Text,820),14.5),0,7);
         var actions=Group(Btn("复制",()=>Copy((n.Quote+"\n"+n.Text).Trim()),"small","",8,13),
            Btn("编辑",()=>{GoNote(p,n);ShowTab(1);EditNote(n);},"small","",8,13),
            Btn("回到"+p.Label(n.Page),()=>GoNote(p,n),"link","",9,13));
         Add(piece,Pair(Single(string.Join("   ·   ",new[]{p.Group,p.Tags,p.Doi}.Where(t=>t!="")),12,muted),actions));
         Add(rows,Box(piece,white,18,14,line),0,10);
       }scroll.ScrollToTop();
     };
     foreach(var f in new[]{"","笔记","高亮","译文","书签","AI 草稿"}){
       filters.Children.Add(Segment(f==""?"全部":f,noteFilter==f,()=>{noteFilter=f;Notebook();},"",12,13,true));
     }
     q.TextChanged+=delegate{noteQuery=q.Text;update();};update();Notice("点击笔记中的摘录即可跳回原文。导出只包含当前筛选结果。");
   }
 }
}
