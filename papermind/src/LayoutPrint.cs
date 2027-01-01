using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Media.Imaging;
using PdfSharp.Pdf;
using PdfSharp.Drawing;
namespace PaperMind{
 public enum OutputForm{Facing,Chinese,Paragraphs}
 internal sealed class LayoutBlock{
    public Passage Source;
    public List<Pdf.TypeLine> Lines=new List<Pdf.TypeLine>();
    public List<PlacedRun> Runs=new List<PlacedRun>();
 }
 internal sealed class PlacedRun{
    public double Left,Baseline,Size;
    public bool Bold;
    public string Text;
    public Pdf.TypeLine Style;
 }
 internal sealed class SheetResult{
    public int Placed;
    public List<Passage> Overflow=new List<Passage>();
    public byte[] Bytes;
    public BitmapSource Print;
    public List<LayoutBlock> Blocks;
 }
 public sealed partial class Pdf{
    internal byte[] SharedSource(){lock(Gate){return (byte[])raw.Target;}}
 }
 public sealed partial class ParallelPdf{
   static readonly object TypesetLock=new object();
   readonly Dictionary<string,XFont> family=new Dictionary<string,XFont>();
   XFont Face(double size,bool bold){
      double points=Math.Max(1,Math.Floor(size*10)/10.0);string id=(bold?"b":"r")+points;
      XFont f;if(!family.TryGetValue(id,out f)){
        try{f=new XFont(fontFamily,points,bold?XFontStyle.Bold:XFontStyle.Regular,new XPdfFontOptions(PdfFontEncoding.Unicode));}
        catch{f=Font(fontFamily,points);}
        family[id]=f;
      }
      return f;
   }
   static readonly Regex Formula=new Regex(@"^(?:\s*[\(\[]?[0-9A-Za-zα-ωΑ-Ω._%+\-−×≤≥≈/=:()\[\] ,^∑√∫]+\s*)$");
   static bool Keep(Passage q){
      if(q.Untranslated||string.IsNullOrWhiteSpace(q.Chinese)||q.Chinese==q.Original)return true;
      var s=q.Original.Trim();
      if(s.Length<190&&Formula.IsMatch(s)&&Regex.IsMatch(s,@"[=∑√∫≈±≤≥]")&&Regex.Matches(s,@"[A-Za-z]{3,}").Count<3)return true;
      if(s.Length<18&&Regex.IsMatch(s,@"^(?:[A-Z][0-9A-Z+-]{0,9}|[A-Za-z]\s*[0-9]+|[0-9 .%()±<>=*]+)$")&&!Regex.IsMatch(s,@"^(?:RESULTS?|METHODS?|ABSTRACT|BACKGROUND|DISCUSSION|INTRODUCTION|CONCLUSIONS?|REFERENCES|OBJECTIVES?|LIMITATIONS?)$"))return true;
      return false;
   }
   static bool Usable(Pdf.TypeLine l,double w,double h){
      return l!=null&&!l.Bounds.IsEmpty&&l.Bounds.Height<=h*.20&&l.Bounds.Width>0&&l.Bounds.Height>0&&
         l.Bounds.Left>=-.1&&l.Bounds.Right<=w+.2&&!double.IsNaN(l.Size)&&l.Base>=0&&l.Base<=h;
   }
   static List<LayoutBlock> Locate(Pdf page,List<Passage> rows){
      var blocks=new List<LayoutBlock>();
      foreach(var q in rows){
        if(Keep(q)||q.Lines==null||q.Lines.Count==0)continue;
        var b=new LayoutBlock{Source=q};
        var pieces=new List<Pdf.TypeLine>();
        foreach(var pair in q.Lines){
           var l=page.MeasureLine(pair[0],pair[1]);
           if(Usable(l,page.Width,page.Height))pieces.Add(l);
        }
        if(pieces.Count==0||pieces.Count<q.Lines.Count)continue;
        // Merge intra-line runs split at superscripts, changes of typeface and inline citations.
        bool safe=true;
        foreach(var l in pieces.OrderBy(z=>z.Bounds.Top).ThenBy(z=>z.Bounds.Left)){
          var last=b.Lines.LastOrDefault();
          if(last!=null){
             var a=last.Bounds;var r=l.Bounds;
             double height=Math.Max(a.Height,r.Height);
             double rowGap=Math.Max(r.Left-a.Right,a.Left-r.Right);
             bool inline=Math.Abs(last.Base-l.Base)<height*.40||
                (Math.Min(a.Bottom,r.Bottom)-Math.Max(a.Top,r.Top)>Math.Min(a.Height,r.Height)*.18&&
                 (rowGap>=-height||Math.Abs(last.Base-l.Base)<height*.50));
             if(inline){
               if(rowGap>Math.Max(12,1.55*height)){safe=false;break;}
               var u=Rect.Union(a,r);
               var dominant=a.Width*last.Size>=r.Width*l.Size?last:l;
               dominant.Bounds=u;b.Lines[b.Lines.Count-1]=dominant;continue;
             }
             if(l.Base-last.Base<Math.Min(l.Size,last.Size)*.54){safe=false;break;}
          }
          b.Lines.Add(l);
        }
        if(safe&&b.Lines.Count>0)blocks.Add(b);
      }
      return blocks;
   }
   // The legacy CJK font subset can have a zero-height U+2212 outline. Use the
   // visible minus glyph consistently for measuring, printing and searching numerals.
   static string Printable(string text){return Shelf.Clean(text).Replace('−','-');}
   static int CountThatFits(XGraphics measure,XFont font,string text,double width){
      if(text.Length==0||width<=0)return 0;
      if(measure.MeasureString(text,font).Width<=width)return text.Length;
      int a=0,b=text.Length;
      while(a<b){int m=(a+b+1)/2;
        if(measure.MeasureString(text.Substring(0,m),font).Width<=width)a=m;else b=m-1;
      }
      if(a>0&&a<text.Length&&char.IsHighSurrogate(text[a-1]))a--;
      if(a>2&&a<text.Length&&"，。；：！？、】）》”’.,;:%)]".Contains(text[a]))a--;
      if(a>2&&a<text.Length&&"（【《“‘([".Contains(text[a-1]))a--;
      if(a>4&&a<text.Length&&text[a-1]<128&&text[a]<128&&char.IsLetterOrDigit(text[a-1])&&char.IsLetterOrDigit(text[a])){
          int k=a;while(k>0&&text[k-1]<128&&char.IsLetterOrDigit(text[k-1]))k--;
          if(k>0&&k>=a*.48)a=k;
      }
      return a;
   }
   bool FitLines(XGraphics measure,LayoutBlock block,double width,double height,bool reduce){
      var lines=block.Lines;
      double em=lines.Select(s=>s.Size).OrderBy(s=>s).ElementAt(lines.Count/2);
      double cap=Math.Min(em*1.01,lines.Select(s=>s.Bounds.Height*1.22).OrderBy(s=>s).ElementAt(lines.Count/2));
      if(lines.Count>1){
        var spacing=lines.Skip(1).Select((s,j)=>s.Base-lines[j].Base).Where(d=>d>0).OrderBy(d=>d).ToList();
        if(spacing.Count>0)cap=Math.Min(cap,spacing[0]*.88);
      }
      if(cap<3.6||cap>155)return false;
      string original=Printable(block.Source.Chinese);
      if(original.Length==0||original.Length>6000)return false;
      var first=lines[0];var bold=first.Bold;
      bool centered=lines.Count==1&&Math.Abs(first.Bounds.Left+first.Bounds.Right-width)<width*.045&&first.Bounds.Width<width*.86;
      foreach(double ratio in (reduce?new[]{.89,.85,.81,.765,.72,.67,.62,.57}:new[]{1.0,.965,.93})){
        double size=cap*ratio;if(size<Math.Min(5.5,cap*.92))break;
        var font=Face(size,bold);string todo=original;block.Runs.Clear();
        for(int j=0;j<lines.Count&&todo.Length>0;j++){
           var line=lines[j];var box=line.Bounds;
           double room=box.Width+.35;
           int n=CountThatFits(measure,font,todo,room);
           if(n<=0)break;
           string part=todo.Substring(0,n).TrimEnd();double w=measure.MeasureString(part,font).Width;
           double x=centered?box.Left+(box.Width-w)*.5:box.Left;
           double baseline=Math.Min(height-font.Size*.19,Math.Max(font.Size*.88,line.Base+(font.Size-em)*.21));
           if(w>room+.1||x<-.4||x+w>width+.5||string.IsNullOrWhiteSpace(part))break;
           block.Runs.Add(new PlacedRun{Left=Math.Max(0,x),Baseline=baseline,Text=part,Size=font.Size,Style=line,Bold=bold});
           todo=todo.Substring(n).TrimStart();
        }
        if(todo.Length==0){
           if(!reduce&&lines.Count>=4&&block.Runs.Count+1<lines.Count)BalanceText(block,measure,em);
           return true;
        }
      }
      block.Runs.Clear();return false;
   }
   static void PlaceBitmap(XGraphics graphics,BitmapSource rendered,double x,double w,double h){
      using(var data=new MemoryStream()){
        var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(rendered));png.Save(data);data.Position=0;
        using(var image=XImage.FromStream(data))graphics.DrawImage(image,x,0,w,h);
      }
   }
   internal static byte[] Backdrop(Pdf page){
      using(var doc=new PdfDocument())using(var buf=new MemoryStream()){
         var layer=doc.AddPage();layer.Width=XUnit.FromPoint(page.Width);layer.Height=XUnit.FromPoint(page.Height);
         using(var canvas=XGraphics.FromPdfPage(layer)){
            var bitmap=page.Render((int)Math.Min(2800,Math.Max(1800,page.Width*3.25)));
            PlaceBitmap(canvas,bitmap,0,page.Width,page.Height);
         }
         doc.Save(buf,false);return buf.ToArray();
      }
   }
   static void ScanBackground(XGraphics canvas,Pdf original,List<LayoutBlock> blocks){
      if(original.Layer==null)return;
      // Cover word boxes only. Do not cover a whole OCR paragraph or the whitespace between columns.
      foreach(var block in blocks)foreach(var row in block.Source.Lines)
         foreach(var r in original.Rects(row[0],row[1])){
            double x=r.X*original.Width,y=r.Y*original.Height,w=r.Width*original.Width,h=r.Height*original.Height;
            double pad=Math.Min(.85,h*.09);canvas.DrawRectangle(XBrushes.White,x-pad,y-pad,w+2*pad,h+2*pad);
         }
   }
   SheetResult Compose(Pdf src,List<Passage> rows,Pdf.Replica output,bool pair,bool reverse,CancellationToken token,bool forceBackground=false){
      token.ThrowIfCancellationRequested();
      double w=src.Width,h=src.Height;bool flat=forceBackground||src.NeedFlat;
      var blocks=Locate(src,rows);
      bool nested;HashSet<IntPtr> hide;
      using(var plate=new PdfDocument())using(var mem=new MemoryStream()){
        plate.Options.CompressContentStreams=true;
        using(var test=XGraphics.CreateMeasureContext(new XSize(w,h),XGraphicsUnit.Point,XPageDirection.Downwards)){
          var space=new PageSpace(src,blocks);
          blocks.RemoveAll(item=>!Arrange(test,item,w,h,space,token));
        }
        hide=src.ReplacedObjects(blocks,out nested);flat=flat||nested;
        var layer=plate.AddPage();layer.Width=XUnit.FromPoint(flat&&pair?2*w:w);layer.Height=XUnit.FromPoint(h);
        using(var g=XGraphics.FromPdfPage(layer)){
          if(flat){
            int pixels=(int)Math.Min(2800,Math.Max(1700,w*3.15));
            if(pair)PlaceBitmap(g,src.Render(pixels),reverse?w:0,w,h);
            src.HideText(hide,false);
            if(pair&&!reverse)g.TranslateTransform(w,0);
            PlaceBitmap(g,src.Render(pixels),0,w,h);
          }
          ScanBackground(g,src,blocks);
          foreach(var b in blocks)foreach(var run in b.Runs){
            token.ThrowIfCancellationRequested();var s=run.Style;
            Print(g,run.Text,Face(run.Size,run.Bold),Ink(s.Red,s.Green,s.Blue),run.Left,run.Baseline);
          }
        }
        plate.Save(mem,false);
        output.Add(src,mem.ToArray(),hide,pair,reverse,flat);
      }
      var placed=new HashSet<Passage>(blocks.Select(b=>b.Source));
      return new SheetResult{Blocks=blocks,Placed=blocks.Count,Overflow=rows.Where(q=>!Keep(q)&&!placed.Contains(q)).ToList()};
   }
   // A final PDF round trip can expose graphics-state errors not present in the in-memory form.
   // Sample horizontal bands; compare suspicious dark coverage with the matching source area.
   static bool NewDarkBand(BitmapSource rendered,byte[] source,int index,CancellationToken token){
      int w=rendered.PixelWidth,h=rendered.PixelHeight;
      var line=new byte[w*4];int band=0;
      for(int k=0;k<120;k++){
         int y=h*(2*k+1)/240;
         rendered.CopyPixels(new Int32Rect(0,y,w,1),line,line.Length,0);
         int dark=0;
         for(int x=0;x<w;x+=4)if(line[x*4]+line[x*4+1]+line[x*4+2]<72)dark++;
         if(dark*4<w*.26){band=0;continue;}
         if(++band<4)continue;
         token.ThrowIfCancellationRequested();
         using(var original=new Pdf(source)){
           original.Open(index);var look=original.Render(560);
           var pixels=new byte[look.PixelWidth*4];int old=0;
           look.CopyPixels(new Int32Rect(0,look.PixelHeight*(2*k+1)/240,look.PixelWidth,1),pixels,pixels.Length,0);
           for(int j=0;j<pixels.Length;j+=4)if(pixels[j]+pixels[j+1]+pixels[j+2]<72)old++;
           if((double)dark*4/w>(double)old/look.PixelWidth+.16)return true;
         }
         band=0;
      }
      return false;
   }
   internal static SheetResult Preview(byte[] source,int index,OcrPage scan,List<Passage> rows,int target,CancellationToken token){
      var result=PreviewLayer(source,index,scan,rows,target,token,false);
      if(!NewDarkBand(result.Print,source,index,token))return result;
      var safe=PreviewLayer(source,index,scan,rows,target,token,true);
      if(NewDarkBand(safe.Print,source,index,token))throw new IOException("译文背景异常，已切换为段落对照。");
      return safe;
   }
   static SheetResult PreviewLayer(byte[] source,int index,OcrPage scan,List<Passage> rows,int target,CancellationToken token,bool safe){
      using(var page=new Pdf(source))using(var document=new Pdf.Replica())using(var buffer=new MemoryStream()){
         page.Open(index);page.Layer=scan;SheetResult result;
         lock(TypesetLock){token.ThrowIfCancellationRequested();result=new ParallelPdf().Compose(page,rows,document,false,false,token,safe);}
         document.Write(buffer,token);result.Bytes=buffer.ToArray();
         using(var view=new Pdf(result.Bytes)){view.Open(0);result.Print=view.Render(target);}
         return result;
      }
   }
   public static async Task<int> Write(string file,Paper paper,Language engine,int from,int to,CancellationToken cancel,IProgress<string> progress,OutputForm form=OutputForm.Facing,bool reverse=false,IProgress<double> percent=null){
      if(form==OutputForm.Paragraphs)return await WriteParagraphs(file,paper,engine,from,to,cancel,progress,percent).ConfigureAwait(false);
      if(from<1||to>paper.Pages||to<from)throw new ArgumentOutOfRangeException("页码范围");
      if(string.Equals(Path.GetFullPath(file),paper.FilePath,StringComparison.OrdinalIgnoreCase))throw new IOException("不能覆盖原文。");
      string work=file+"."+Guid.NewGuid().ToString("N")+".part";int warnings=0,additional=0;
      try{
        cancel.ThrowIfCancellationRequested();
        using(var pdf=new Pdf(paper.Bytes()))using(var book=new Pdf.Replica()){
          ParallelPdf writer;
          lock(TypesetLock){writer=new ParallelPdf();}
          for(int k=from;k<=to;k++){
            var translated=await engine.ReadPage(pdf,paper,k,cancel,step=>ReportProgress(from,to,k,step,progress,percent)).ConfigureAwait(false);
            var rows=translated.Rows;
            if(translated.Scan!=null||rows.Count==0)warnings++;
            warnings+=rows.Count(x=>!string.IsNullOrEmpty(x.Message));
            if(progress!=null)progress.Report("原位排版   "+k+" / "+to);
            lock(TypesetLock){
              var scene=writer.Compose(pdf,rows,book,form==OutputForm.Facing,reverse,cancel);
              if(scene.Overflow.Count>0){
                additional+=writer.AppendTranslation(book,scene.Overflow,rows,k,pdf.Width,pdf.Height,form==OutputForm.Facing,reverse,cancel);
                warnings+=scene.Overflow.Count;
              }
            }
          }
          cancel.ThrowIfCancellationRequested();
          if(progress!=null)progress.Report("正在保存并检查页数…");
          using(var stream=new FileStream(work,FileMode.CreateNew,FileAccess.Write))book.Write(stream,cancel);
        }
        cancel.ThrowIfCancellationRequested();
        using(var verify=new Pdf(File.ReadAllBytes(work))){
           if(verify.Count!=to-from+1+additional)throw new IOException("导出的页数不符，未替换目标文件。");
           verify.Open(0);verify.Open(verify.Count-1);
        }
        cancel.ThrowIfCancellationRequested();
        if(File.Exists(file))File.Replace(work,file,null);else File.Move(work,file);if(percent!=null)percent.Report(100);return warnings;
      }finally{if(File.Exists(work))File.Delete(work);}
   }
 }
}
