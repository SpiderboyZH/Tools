using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Windows;
using PdfSharp.Drawing;

namespace PaperMind{
 public sealed partial class ParallelPdf{
   // Sample the unmodified page once, and only if a translation actually needs more room.
   // Explicit text boundaries as well as visible rules, graphics and colored cells limit expansion.
   sealed class PageSpace{
     readonly Pdf page;
     readonly List<LayoutBlock> blocks;
     byte[] raster;int width,height;double dx,dy;
     internal PageSpace(Pdf p,List<LayoutBlock> b){page=p;blocks=new List<LayoutBlock>(b);}
     void Load(){
       if(raster!=null)return;
       var img=page.Render((int)Math.Min(1800,page.Width*2.0));width=img.PixelWidth;height=img.PixelHeight;
       dx=width/page.Width;dy=height/page.Height;
       raster=new byte[width*height*4];img.CopyPixels(raster,width*4,0);
     }
     internal double RightEdge(LayoutBlock block,Rect region,double size){
       double limit=page.Width*(block.Source.Column==1?.487:.958);
       foreach(var other in blocks){
         if(other==block)continue;
         foreach(var l in other.Lines){
           var a=l.Bounds;
           if(a.Top>=region.Bottom||a.Bottom<=region.Top||a.Left<=region.Left)continue;
           limit=Math.Min(limit,a.Left-2.5);
         }
       }
       limit=Math.Min(limit,region.Right+Math.Max(size*12,region.Width*.4));
       if(limit-region.Right<2)return region.Right;
       Load();
       int top=Math.Max(0,(int)Math.Floor((region.Top-.5)*dy));
       int bottom=Math.Min(height-1,(int)Math.Ceiling((region.Bottom+.5)*dy));
       int from=(int)Math.Ceiling((region.Right+.65)*dx);
       for(int x=from;x<Math.Min(width,limit*dx);x++){
          for(int y=top;y<=bottom;y++){
            int p=(y*width+x)*4;
            if(raster[p]<239||raster[p+1]<239||raster[p+2]<239)return Math.Max(region.Right,x/dx-2);
          }
       }
       return limit;
     }
   }

   // Recover readable line spacing when the translation needs considerably less room.
   // Avoid mixed styles, tables, images, and irregular paragraph boundaries.
   void BalanceText(LayoutBlock b,XGraphics measure,double em){
      var lines=b.Lines;var first=lines.First();var last=lines.Last();
      double pitch=(last.Base-first.Base)/(lines.Count-1);
      double left=lines.Min(x=>x.Bounds.Left),right=lines.Max(x=>x.Bounds.Right);
      if(pitch<em*.95||pitch>em*1.85||right-left<em*11||first.Bold)return;
      for(int i=0;i<lines.Count;i++){
         var l=lines[i];var r=l.Bounds;
         if(l.Bold!=first.Bold||Math.Abs(l.Size-em)>em*.15||Math.Abs(l.Base-first.Base-i*pitch)>em*.3||
            r.Left-left>em*2||(i+1<lines.Count&&right-r.Right>em*2.2))return;
      }
      var font=Face(Math.Min(em*1.13,pitch*.97),false);
      if(font.Size<b.Runs[0].Size)return;
      string todo=Printable(b.Source.Chinese);var replacement=new List<PlacedRun>();
      double y=Math.Max(first.Base,first.Bounds.Top+font.Size*.82);
      for(int i=0;i<lines.Count&&todo.Length>0;i++){
         var line=lines[i];double x=i==0?first.Bounds.Left:left;
         double room=right-x;
         int take=CountThatFits(measure,font,todo,room);
         if(take<1)return;
         string phrase=todo.Substring(0,take).TrimEnd();
         double width=measure.MeasureString(phrase,font).Width;
         if(width>room+.1||phrase=="")return;
         replacement.Add(new PlacedRun{Left=x,Size=font.Size,Bold=false,Text=phrase,Style=new Pdf.TypeLine{
             Size=font.Size,Bounds=new Rect(x,0,width,font.Size),Red=line.Red,Green=line.Green,Blue=line.Blue}});
         todo=todo.Substring(take).TrimStart();
      }
      if(todo.Length>0||replacement.Count<2)return;
      double dy=Math.Min(font.Size*1.44,(last.Base-y)/(replacement.Count-1));
      if(dy<font.Size*1.10)return;
      for(int i=0;i<replacement.Count;i++){
         var r=replacement[i];r.Baseline=r.Style.Base=y+i*dy;
         r.Style.Bounds=new Rect(r.Left,r.Baseline-r.Size*.82,r.Style.Bounds.Width,r.Size);
      }
      b.Runs=replacement;
   }
   bool Arrange(XGraphics measure,LayoutBlock block,double w,double h,PageSpace space,CancellationToken stop){
      stop.ThrowIfCancellationRequested();
      if(FitLines(measure,block,w,h,false))return true;
      var lines=block.Lines;var a=lines.First();var last=lines.Last();int n=lines.Count;
      var region=a.Bounds;foreach(var line in lines.Skip(1))region.Union(line.Bounds);
      string text=Printable(block.Source.Chinese);
      if(text.Length==0||text.Length>6000||region.Width<1.0||region.Height<=0)return false;
      double em=lines.Select(l=>l.Size).OrderBy(v=>v).ElementAt(n/2);
      if(em<2.8||em>155)return false;
      double pitch=n>1?(last.Base-a.Base)/(n-1):em*1.23;
      double cap=Math.Min(em,Math.Min(pitch*.93,lines.Select(l=>l.Bounds.Height*1.34).OrderBy(v=>v).ElementAt(n/2)));
      double left=region.Left;
      double indent=n>1&&a.Bounds.Left-left<em*2.6?a.Bounds.Left-left:0;
      double start=Math.Max(0,Math.Min(a.Bounds.Top,a.Base-cap*.84));
      double bottom=Math.Min(h,Math.Max(last.Bounds.Bottom,last.Base+cap*.15));
      double right=region.Right;
      bool natural=n<=1||lines.All(l=>Math.Abs(l.Bounds.Left-left)<=em*2.6)&&
          lines.Take(n-1).All(l=>l.Bounds.Width>=region.Width*.48)&&pitch<=em*2.05;
      // Keep irregular contours (tables, sidebars, wraps around figures) in their own line slots.
      if(!natural)return FitLines(measure,block,w,h,true);
      double maximum=space.RightEdge(block,region,em);
      double shortest=Math.Min(cap,Math.Max(5.25,cap*.58));
      for(int i=0;i<=12;i++){
        stop.ThrowIfCancellationRequested();
        double size=Math.Max(shortest,cap*(1-.04*i));
        var font=Face(size,a.Bold);
        foreach(double xEnd in (maximum>right+1?new[]{right,maximum}:new[]{right})){
          double room=xEnd-left;
          int maxLines=Math.Max(1,(int)Math.Floor((bottom-start-font.Size*.97)/(font.Size*1.06))+1);
          if(n==1)maxLines=1;
          var runs=new List<PlacedRun>();string todo=text;
          while(todo.Length>0&&runs.Count<maxLines){
            double pad=runs.Count==0?indent:0;
            int take=CountThatFits(measure,font,todo,room-pad);
            if(take<1)break;
            string piece=todo.Substring(0,take).TrimEnd();
            if(piece=="")break;
            double advance=measure.MeasureString(piece,font).Width;
            if(advance>room-pad+.1)break;
            var style=lines[Math.Min(runs.Count,n-1)];
            runs.Add(new PlacedRun{Left=left+pad,Text=piece,Size=font.Size,Bold=a.Bold,
                Style=new Pdf.TypeLine{Bounds=new Rect(left+pad,0,advance,font.Size),Size=font.Size,
                   Red=style.Red,Green=style.Green,Blue=style.Blue,Bold=a.Bold}});
            todo=todo.Substring(take).TrimStart();
          }
          if(todo.Length!=0)continue;
          double origin=Math.Min(a.Base,start+font.Size*.91);
          origin=Math.Max(origin,start+font.Size*.80);
          double lineHeight=runs.Count<2?0:Math.Min(pitch,(bottom-origin-font.Size*.14)/(runs.Count-1));
          if(runs.Count>1&&lineHeight<font.Size*1.025)continue;
          for(int k=0;k<runs.Count;k++){
             var run=runs[k];run.Baseline=origin+lineHeight*k;
             run.Style.Base=run.Baseline;
             run.Style.Bounds=new Rect(run.Left,run.Baseline-font.Size*.82,run.Style.Bounds.Width,font.Size);
          }
          block.Runs=runs;return true;
        }
        if(size<=shortest+.01)break;
      }
      return FitLines(measure,block,w,h,true);
   }
 }
}
