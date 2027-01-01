using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using PdfSharp.Pdf;
using PdfSharp.Drawing;
namespace PaperMind{
 public sealed partial class ParallelPdf{
   static void ReportProgress(int first,int last,int page,TranslationStep step,IProgress<string> caption,IProgress<double> percent){
      if(caption!=null)caption.Report("第 "+page+" 页  ·  "+step.Caption+(step.Total>0?"  "+step.Done+" / "+step.Total+" 段":""));
      double fraction=step.Total==0?0:step.Done/(double)step.Total;
      if(percent!=null)percent.Report(Math.Min(99.0,100.0*(page-first+fraction)/(last-first+1)));
   }
   public static async Task<int> WriteParagraphs(string file,Paper paper,Language engine,int from,int to,CancellationToken cancel,IProgress<string> progress,IProgress<double> percent=null){
    if(from<1||to>paper.Pages||to<from)throw new ArgumentOutOfRangeException("页码范围");
    if(string.Equals(Path.GetFullPath(file),paper.FilePath,StringComparison.OrdinalIgnoreCase))throw new IOException("请选择新文件名，不能覆盖原文。");
    var	tmp=file+"."+Guid.NewGuid().ToString("N")+".part";
    int warnings=0;
    try{
     cancel.ThrowIfCancellationRequested();
     using(var original=new Pdf(paper.Bytes()))
     using(var document=new PdfDocument()){
      var layout=new ParallelPdf();document.Info.Title=paper.Title+"   /   双语阅读";document.Info.Creator="PaperMind 4.2.1";
      document.Options.CompressContentStreams=true;
      for(int k=from;k<=to;k++){
        var item=await engine.ReadPage(original,paper,k,cancel,step=>ReportProgress(from,to,k,step,progress,percent)).ConfigureAwait(false);
        var paragraphs=item.Rows;
        if(paragraphs.Count==0){paragraphs.Add(new Passage{Chinese="本页没有可提取的文字层，已保留原页图像。",Untranslated=true,Message="未翻译。请先对原文进行 OCR。"});warnings++;}
        else{
          warnings+=paragraphs.Count(q=>!string.IsNullOrEmpty(q.Message));
        }
        if(original.Layer!=null&&paragraphs.Count>0){paragraphs[0].Message="英文 OCR 识别页，请核对原图。 "+paragraphs[0].Message;warnings++;}
        cancel.ThrowIfCancellationRequested();
        if(progress!=null)progress.Report("正在排版第 "+k+" 页");
        using(var image=new MemoryStream()){
         var jpeg=new JpegBitmapEncoder{QualityLevel=91};jpeg.Frames.Add(BitmapFrame.Create(original.Render(1600)));jpeg.Save(image);image.Position=0;
         using(var page=XImage.FromStream(image))layout.AddPage(document,page,paragraphs,paper,k,cancel);
        }
      }
      cancel.ThrowIfCancellationRequested();if(progress!=null)progress.Report("正在写入双语 PDF…");
      document.Save(tmp);
     }
     cancel.ThrowIfCancellationRequested();
     if(File.Exists(file))File.Replace(tmp,file,null);else File.Move(tmp,file);
     if(percent!=null)percent.Report(100);return warnings;
    }finally{if(File.Exists(tmp))File.Delete(tmp);}
   }
   static XSolidBrush Ink(int r,int g,int b){return new XSolidBrush(XColor.FromArgb(r,g,b));}
   readonly XSolidBrush navy=Ink(25,40,69),dim=Ink(82,100,128),blue=Ink(67,73,183),green=Ink(10,120,105),light=Ink(228,233,242),wash=Ink(245,247,252),rust=Ink(148,82,14);
   readonly XFont regular,small,heading,numeral;
   XFont Font(string name,double size){return new XFont(name,size,XFontStyle.Regular,new XPdfFontOptions(PdfFontEncoding.Unicode));}
   readonly string fontFamily;
   ParallelPdf(){
     string typeface="DengXian";
     using(var fonts=new System.Drawing.Text.InstalledFontCollection()){
       if(!fonts.Families.Any(f=>f.GetName(1033)=="DengXian"))typeface="Microsoft YaHei";
     }
     fontFamily=typeface;small=Font(typeface,10);regular=Font(typeface,13);heading=Font(typeface,15);numeral=Font("Arial",10);
   }
   static void Print(XGraphics g,string s,XFont font,XSolidBrush brush,double x,double y){g.DrawString(s,font,brush,new XPoint(x,y));}
   static int Fit(XGraphics g,XFont font,string s,double width){
     int a=1,b=s.Length;
     while(a<b){
       int middle=(a+b+1)/2;
       if(g.MeasureString(s.Substring(0,middle),font).Width>width)b=middle-1;else a=middle;
     }
     if(a<s.Length){
       if(char.IsHighSurrogate(s[a-1])&&a>1)a--;
       if(s[a]<128&&s[a-1]<128&&char.IsLetterOrDigit(s[a])&&char.IsLetterOrDigit(s[a-1])){
        int cut=s.LastIndexOf(' ',a-1);if(cut>Math.Max(1,a-28))a=cut+1;
       }
       if(a>2&&"，。？！：；）》、】".Contains(s[a]))a--;
     }
     return a;
   }
   void AddPage(PdfDocument document,XImage original,List<Passage> paragraphs,Paper p,int number,CancellationToken stop){
     int sheet=0;double y=0;XGraphics g=null;
     Action newSheet=()=>{
       if(g!=null)g.Dispose();
       sheet++;var page=document.AddPage();page.Width=XUnit.FromPoint(1190);page.Height=XUnit.FromPoint(842);
       g=XGraphics.FromPdfPage(page);
       g.DrawRectangle(wash,0,0,594,842);g.DrawRectangle(light,594,0,1,842);
       g.DrawRectangle(blue,24,20,12,12);Print(g,"PAPERMIND   /   BILINGUAL READER",numeral,blue,44,31);
       Print(g,(p.Demo?"摘要导读":"原文")+"    "+number+" / "+p.Pages,small,dim,483,31);
       double scale=Math.Min(554.0/original.PixelWidth,737.0/original.PixelHeight);
       double w=scale*original.PixelWidth,h=scale*original.PixelHeight;
       g.DrawImage(original,297-w/2,420-h/2,w,h);
       Print(g,"左侧为原页图像。图表和公式以原文件为准。",small,dim,24,818);
       Print(g,"中文对照"+(sheet>1?"    /    续页 "+sheet:""),heading,blue,621,32);
       Print(g,"原页 "+number+"    /    "+(p.Demo?"公开摘要导读":"机器翻译"),small,green,1035,31);
       g.DrawRectangle(light,621,45,540,1);
       string title=Shelf.Clip(Shelf.Clean(p.Title),115);
       if(title.Length>0){int n=Fit(g,small,title,526);Print(g,title.Substring(0,n)+(n<title.Length?"…":""),small,dim,622,65);}
       g.DrawRectangle(light,621,797,540,1);
       Print(g,"机译仅供阅读参考，请核对分栏顺序、术语和所有数值。",small,dim,622,818);Print(g,"PM    /    "+document.PageCount,numeral,blue,1100,818);
       y=94;
     };
     try{
      newSheet();
      for(int i=0;i<paragraphs.Count;i++){
       stop.ThrowIfCancellationRequested();var part=paragraphs[i];string text=Printable(part.Chinese);if(text=="")continue;
       if(y>758)newSheet();
       Print(g,(i+1).ToString("00"),numeral,part.Message==""?blue:rust,622,y);
       while(text.Length>0){
         if(y>783){newSheet();Print(g,(i+1).ToString("00"),numeral,blue,622,y);}
         int n=Fit(g,regular,text,502);
         Print(g,text.Substring(0,n),regular,part.Untranslated?dim:navy,654,y);
         text=text.Substring(n).TrimStart();y+=21;
       }
       if(part.Message!=""){
         if(y>783)newSheet();Print(g,part.Message,small,rust,654,y);y+=18;
       }
       y+=9;
      }
     }finally{if(g!=null)g.Dispose();}
   }
 }
 public partial class Reader{
   static readonly Lazy<Assembly> writer=new Lazy<Assembly>(()=>Assembly.Load(Pdf.Resource("pdfwriter")));
   // The source bundle already contains the exact same offline libraries.
   static readonly Dictionary<string,Lazy<Assembly>> markdownLibraries=
     new[]{"WpfMath","XamlMath.Shared","Markdig","System.Memory","System.Buffers","System.Numerics.Vectors","System.Runtime.CompilerServices.Unsafe"}
     .ToDictionary(name=>name,name=>new Lazy<Assembly>(()=>{
       using(var stream=typeof(Reader).Assembly.GetManifestResourceStream("project"))
       using(var zip=new ZipArchive(stream,ZipArchiveMode.Read))
       using(var dll=zip.GetEntry(name+".dll").Open())
       using(var buffer=new MemoryStream()){
         dll.CopyTo(buffer);return Assembly.Load(buffer.ToArray());
       }
     }),StringComparer.OrdinalIgnoreCase);
   static Reader(){AppDomain.CurrentDomain.AssemblyResolve+=delegate(object sender,ResolveEventArgs args){
      var name=new AssemblyName(args.Name).Name;
      if(name=="PdfSharp")return writer.Value;
      Lazy<Assembly> library;
      return markdownLibraries.TryGetValue(name,out library)?library.Value:null;
   };}
   CancellationTokenSource exportJob;
   public void ExportBilingual(){ShowPdfExport(false);}
   void ShowPdfExport(bool whole){
     if(P==null||Document==null||exportJob!=null)return;
     var p=P;var engine=Engine;var section=M(Stack(),22,18);
     Add(section,T(p.Title,15.5,ink,true),0,7);
     var format=new ComboBox{MinHeight=34,Padding=new Thickness(9,6,8,5),FontSize=13.5};
     format.Items.Add("原版对照    ·    "+(ChineseOnLeft?"左中文，右原文":"左原文，右中文"));
     format.Items.Add("仅中文    ·    保持原页尺寸");
     format.Items.Add("段落对照    ·    左原图，右译文，可续页");
     format.SelectedIndex=0;Add(section,format,3,9);
     Add(section,T("原版对照按原页尺寸等宽并排，左右顺序跟随阅读设置。中文按原栏和段落位置排版，原位放不下的译文按原页码附在对应页之后。扫描页会尝试英文 OCR，请核对图表、公式和数字。",13,gray),0,12);
     var from=Input(whole?"1":P.Page.ToString());var to=Input(whole?p.Pages.ToString():P.Page.ToString());from.Width=to.Width=57;
     var pages=Group(T("第",13),M(from,6),T("至",13),M(to,6),T("页",13));
     var options=Pair(pages,Group(Btn("本页",()=>{from.Text=to.Text=p.Page.ToString();},"link"),Btn("全文",()=>{from.Text="1";to.Text=p.Pages.ToString();},"link")));
     Add(section,options,3,12);Add(section,T(engine.Provider+"    ·    "+engine.Book.Count+" 条自定义术语",12.5,teal),0,6);
     if(engine.Online)Add(section,T("将复用已有译文。"+Plan.TransferNotice(engine.Model)+"请勿发送敏感材料。",13,amber),0,7);
     else if(engine.Model!="")Add(section,T("将把所选页面的文字交给本机 Ollama 服务处理。",13,amber),0,7);
     var msg=T("",13,amber);Add(section,msg,4,4);
     var exportMeter=Meter("导出进度",6);Reveal(exportMeter,false);Add(section,exportMeter,0,6);
     var startExport=Btn("选择保存位置",()=>{},"main");
     var buttons=Group(Btn("取消",ClosePopup),startExport);buttons.HorizontalAlignment=HorizontalAlignment.Right;Add(section,buttons,8,4);
     CancellationTokenSource job=null;
     startExport.Click+=async delegate{
       int first,last;
       if(!int.TryParse(from.Text,out first)||!int.TryParse(to.Text,out last)||first<1||last>p.Pages||first>last){msg.Text="请输入正确范围，本文共 "+p.Pages+" 页。";return;}
       var form=(OutputForm)format.SelectedIndex;bool reverse=ChineseOnLeft;
       var d=new SaveFileDialog{Filter="PDF 文件|*.pdf",AddExtension=true,FileName=SafeName(p.Title)+(form==OutputForm.Chinese?"-中文-":form==OutputForm.Facing?"-原版对照-":"-段落对照-")+first+"-"+last+".pdf",OverwritePrompt=true};
       if(d.ShowDialog(this)!=true)return;
       if(!ProtectOutput(d.FileName)){msg.Text="不能覆盖文献库里的原文件，请另选文件名。";return;}
       job=new CancellationTokenSource();exportJob=job;var token=job.Token;
       format.IsEnabled=options.IsEnabled=false;startExport.IsEnabled=false;msg.Foreground=B(teal);msg.Text="正在准备导出…";
       exportMeter.Value=0;Reveal(exportMeter,true);
       var meter=new Progress<double>(v=>{if(job!=null&&exportJob==job&&!token.IsCancellationRequested)exportMeter.Value=v;});
       var indicator=new Progress<string>(caption=>{if(job!=null&&exportJob==job&&!token.IsCancellationRequested)msg.Text=caption;});
       try{
        int alerts=await Task.Run(()=>ParallelPdf.Write(d.FileName,p,engine,first,last,token,indicator,form,reverse,meter),token);
        if(!token.IsCancellationRequested&&!closed){exportJob=null;ClosePopup();Notice("已导出"+(form==OutputForm.Chinese?"中文":"双语")+" PDF"+(alerts>0?"，有 "+alerts+" 处待核对":"")+"。  "+d.FileName);}
       }catch(OperationCanceledException){if(!closed)Notice("导出已取消，原文件保持不变。");}
        catch(Exception e){if(!closed){msg.Text="导出失败。"+e.GetBaseException().Message;msg.Foreground=B(amber);format.IsEnabled=options.IsEnabled=true;startExport.IsEnabled=true;}}
       finally{if(exportJob==job)exportJob=null;job.Dispose();job=null;}
     };
     Popup("导出双语 PDF",section,535,()=>{if(job!=null&&exportJob==job)job.Cancel();});
   }
 }
}
