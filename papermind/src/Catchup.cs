using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using PdfSharp.Drawing;
using PdfSharp.Pdf;

namespace PaperMind{
 public partial class Reader{
   StackPanel overflowPanel;
   readonly Dictionary<Passage,FrameworkElement> overflowLinks=new Dictionary<Passage,FrameworkElement>();
   public int ContinuedCount{get{return sheet==null?0:sheet.Overflow.Count;}}
   void ResetOverflow(){
      overflowLinks.Clear();overflowPanel=null;
   }
   void BuildOverflow(SheetResult page){
      if(page.Overflow.Count==0||overflowPanel==null)return;
      Add(overflowPanel,T("第 "+P.Page+" 页   ·   补排译文",16,ink,true),0,5);
      Add(overflowPanel,T("以下译文无法完整放回原位。点击段落可核对原文。",12.5,gray),0,9);
      foreach(var row in page.Overflow){
         var item=Stack();
         var head=Pair(T("第 "+(BilingualRows.IndexOf(row)+1)+" 段"+(row.Column==1?"  ·  左栏":row.Column==2?"  ·  右栏":""),12,teal,true),
           Group(Btn("复制",()=>Copy(row.Chinese),"link","",7,12.5),Btn("存笔记",()=>SaveSegment(row,new Button()),"link","",7,12.5)));
         Add(item,head,4,4);Add(item,T(Shelf.Clip(row.Original,86),12.5,gray),0,4);
         var text=T(row.Chinese,15,ink);text.LineHeight=25;
         Add(item,Click(text,()=>ShowSegment(row),"none","none",2,3,true),0,8);
         var box=Box(item,white,12,4);
         overflowLinks[row]=box;Add(overflowPanel,box,0,10);
      }
      Reveal(overflowPanel,true);
   }
   void ShowOverflow(Passage q){
      if(!Dual||q==null)return;
      if(!PageMode){ShowSegment(q);ShowLinked(q,true);return;}
      FrameworkElement box;
      if(!overflowLinks.TryGetValue(q,out box))return;
      var view=mirrorScroll;
      Dispatcher.BeginInvoke(new Action(()=>{
        if(view!=mirrorScroll||!PageMode||!box.IsLoaded||!view.IsAncestorOf(box))return;
        double y=box.TranslatePoint(new Point(0,0),view).Y;
        view.ScrollToVerticalOffset(Math.Max(0,view.VerticalOffset+y-18));
      }),DispatcherPriority.Loaded);
   }
 }
 public sealed partial class ParallelPdf{
   // Preserve the source page and write every unmatched paragraph in full on an indexed continuation.
   int AppendTranslation(Pdf.Replica dest,List<Passage> missing,List<Passage> all,int page,double width,double height,bool pair,bool reverse,CancellationToken token){
      using(var extra=new PdfDocument())using(var output=new MemoryStream()){
         if(width<200||height<230){width=595;height=842;}
         double margin=Math.Min(42,width*.075);
         double tx=pair&&!reverse?width:0,ox=reverse?width:0;
         double y=0;XGraphics g=null;
         var face=Face(Math.Min(12,width/32),false);
         double lead=face.Size*1.6;
         Action next=()=>{
           if(g!=null)g.Dispose();token.ThrowIfCancellationRequested();
           var p=extra.AddPage();p.Width=XUnit.FromPoint(pair?2*width:width);p.Height=XUnit.FromPoint(height);
           g=XGraphics.FromPdfPage(p);
           if(pair){g.DrawRectangle(wash,ox,0,width,height);Print(g,"原文   ·   第 "+page+" 页",small,dim,ox+margin,margin);}
           Print(g,"补排译文   ·   原文第 "+page+" 页",small,green,tx+margin,margin);
           g.DrawRectangle(light,margin,margin+10,(pair?2:1)*width-2*margin,.7);y=margin+lead*2;
         };
         try{
           next();
           foreach(var q in missing){
             string cn=Printable(q.Chinese),en=pair?Printable(q.Original):"";
             string label="第 "+(all.IndexOf(q)+1)+" 段"+(q.Column>0?(q.Column==1?"  ·  左栏":"  ·  右栏"):"");
             if(y+lead*2>height-margin)next();
             Print(g,label,small,blue,tx+margin,y);
             if(pair)Print(g,label,small,blue,ox+margin,y);
             y+=lead;
             while(cn.Length>0||en.Length>0){
               token.ThrowIfCancellationRequested();
               if(y>height-margin)next();
               if(cn.Length>0){
                  int take=Fit(g,face,cn,width-2*margin);Print(g,cn.Substring(0,take),face,navy,tx+margin,y);
                  cn=cn.Substring(take).TrimStart();
               }
               if(en.Length>0){
                  int take=Fit(g,face,en,width-2*margin);Print(g,en.Substring(0,take),face,dim,ox+margin,y);
                  en=en.Substring(take).TrimStart();
               }
               y+=lead;
             }
             y+=lead*.75;
           }
         }finally{if(g!=null)g.Dispose();}
         extra.Save(output,false);return dest.Append(output.ToArray(),token);
      }
   }
 }
}
