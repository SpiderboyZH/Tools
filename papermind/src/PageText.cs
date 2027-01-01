using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media.Imaging;

namespace PaperMind {
 public sealed class OcrWord{
   public double L,T,W,H;public int A,N;
 }
 public sealed class OcrPage{
   public string Text="";public List<OcrWord> Words=new List<OcrWord>();
   public static OcrPage Parse(string tsv,int width,int height){
     var page=new OcrPage();var text=new StringBuilder();string previous="",block="";
     foreach(var line in tsv.Split('\n')){
       var v=line.TrimEnd('\r').Split('\t');if(v.Length<12||v[0]!="5")continue;
       string s=v[11].Trim();if(s.Length==0)continue;
       double x,y,w,h;
       if(!double.TryParse(v[6],out x)||!double.TryParse(v[7],out y)||!double.TryParse(v[8],out w)||!double.TryParse(v[9],out h)||w<=0||h<=0)continue;
       string area=v[2]+"/"+v[3],row=area+"/"+v[4];
       if(text.Length>0)text.Append(block!=area?"\r\n\r\n":previous!=row?"\r\n":" ");
       block=area;previous=row;
       page.Words.Add(new OcrWord{A=text.Length,N=s.Length,L=x/width,T=y/height,W=w/width,H=h/height});
       text.Append(s);
     }
     page.Text=text.ToString();return page;
   }
   public int Hit(double x,double y){
     double score=double.MaxValue;int index=-1;
     foreach(var w in Words){
       if(x<w.L-.007||x>w.L+w.W+.007||y<w.T-.004||y>w.T+w.H+.004)continue;
       double d=Math.Abs(y-w.T-w.H*.5)*2+Math.Max(0,Math.Abs(x-w.L-w.W*.5)-w.W*.5);
       if(d<score){score=d;index=w.A+Math.Min(w.N-1,Math.Max(0,(int)((x-w.L)*w.N/w.W)));}
     }return index;
   }
   public List<Rect> Rects(int start,int count){
     var r=new List<Rect>();
     foreach(var w in Words){if(w.A>=start+count)break;if(w.A+w.N<=start)continue;
       int a=Math.Max(0,start-w.A),b=Math.Min(w.N,start+count-w.A);
       r.Add(new Rect(w.L+w.W*a/w.N,w.T,w.W*(b-a)/w.N,w.H));
     }return r;
   }
 }
 public sealed partial class Offline{
   public Task<OcrPage> Recognize(BitmapSource source,CancellationToken token){
     return Task.Run(()=>{
       token.ThrowIfCancellationRequested();
       var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(source));
       using(var file=new MemoryStream()){
         png.Save(file);var data=Convert.ToBase64String(file.GetBuffer(),0,(int)file.Length);
         lock(sync){
           token.ThrowIfCancellationRequested();if(disposed)throw new OperationCanceledException();
           try{
             idle.Change(Timeout.Infinite,Timeout.Infinite);Start(token);token.ThrowIfCancellationRequested();
             engine.StandardInput.WriteLine("OCR "+data);engine.StandardInput.Flush();
             string tsv=ReadLine(90000);token.ThrowIfCancellationRequested();
             return OcrPage.Parse(tsv,source.PixelWidth,source.PixelHeight);
           }catch(OperationCanceledException){throw;}catch{verified=false;Stop();throw;}
            finally{if(!disposed)idle.Change(120000,Timeout.Infinite);}
         }
       }
     },token);
   }
 }
 public sealed partial class Language{
   class Row{
     public int At,N;public string Text;public Rect Box;
   }
   static readonly Regex Marker=new Regex(@"^(?:(?:doi\s*[:.]?\s*)?10\.\d{4,9}/\S+|(?:https?://|www\.)\S+|(?:pubmed|pmid|pmcid|issn|isbn)\b.*|(?:\{[^{}@]{1,256}\}|[\w.+-]+)@[\w.-]+|\[?\d+(?:\s*[-/]\s*\d+)?\]?|(?:[A-Za-z0-9α-ωΑ-Ω+≤≥×=/<>±() .%_-]+\s*[=<>≤≥±]\s*[\d.() +-]+%?))$",RegexOptions.IgnoreCase);
   static readonly Regex Heading=new Regex(@"^(?:(?:\d+(?:\.\d+)*\.?\s*(?:[|｜]\s*|\s+))?(?:abstract|background|introduction|objectives?|methods?|materials and methods|study design|study population|participants|study participants|data collection|quality control|data analysis|statistical analysis|results?|discussion|conclusions?|figures?|limitations|references|acknowledg(?:e)?ments?|key ?words|supplementary material)\s*[:.]?|[A-Z\d \-\.,/&]{4,75})$",RegexOptions.None);
   static bool Title(string s){
     return Heading.IsMatch(s)||Heading.IsMatch(s.ToLowerInvariant())||Marker.IsMatch(s);
   }
   static Rect Area(Pdf pdf,int i,int count){
     var bounds=Rect.Empty;foreach(var r in pdf.Rects(i,count))bounds.Union(r);return bounds;
   }
   static void Parts(Pdf pdf,string input,int at,List<Row> rows){
     string text=input.Trim();if(text=="")return;
     int start=at+input.IndexOf(text,StringComparison.Ordinal);
     // Soft hyphens may be the only boundary between two or three physical PDF rows.
     int hyphen=text.IndexOf('\u00ad');
     if(hyphen>0&&hyphen<text.Length-1){
       var before=Area(pdf,start+hyphen-1,1);var after=Area(pdf,start+hyphen+1,1);
       if(!before.IsEmpty&&!after.IsEmpty&&(after.Left<before.Left-.01||after.Top>before.Bottom)){
          Parts(pdf,text.Substring(0,hyphen+1),start,rows);
          Parts(pdf,text.Substring(hyphen+1),start+hyphen+1,rows);return;
       }
     }
     var box=Area(pdf,start,text.Length);
     if(box.IsEmpty||box.Height<=0)return;
     // PDFium sometimes supplies only a space at the start of a footnote row.
     // A large return to the left and a lower baseline distinguish that from an inline superscript.
     if(text.Length>=12&&text.Length<=1500&&box.Height*pdf.Height>10){
       var head=Area(pdf,start,Math.Min(5,text.Length));
       if(!head.IsEmpty&&box.Height>1.42*head.Height){
          Rect prior=Rect.Empty;
          foreach(Match unit in Regex.Matches(text,@"\S+")){
             var word=Area(pdf,start+unit.Index,unit.Length);if(word.IsEmpty)continue;
             if(!prior.IsEmpty&&word.Left<prior.Left-.035&&word.Top>prior.Top+Math.Min(prior.Height,word.Height)*.5){
                Parts(pdf,text.Substring(0,unit.Index),start,rows);
                Parts(pdf,text.Substring(unit.Index),start+unit.Index,rows);return;
             }
             prior=word;
          }
       }
       if(char.IsUpper(text[0])&&char.IsLower(text[1])){
          var tail=Area(pdf,start+1,text.Length-1);
          if(!tail.IsEmpty&&box.Height>tail.Height*1.65&&tail.Width>box.Width*.43)
             box=new Rect(box.Left,tail.Top,box.Width,tail.Height);
       }
     }
     if(box.Left<.43&&box.Right>.555&&text.Length>2&&text.Length<900){
       Rect prev=Rect.Empty;int cut=-1;double gap=0;
       foreach(Match m in Regex.Matches(text,@"\S+")){
         var word=Area(pdf,start+m.Index,m.Length);if(word.IsEmpty)continue;
         if(!prev.IsEmpty&&prev.Right<.57&&word.Left>.43&&word.Left-prev.Right>Math.Max(Math.Max(.016,Math.Min(prev.Height,word.Height)*pdf.Height/pdf.Width*.64),gap)&&Math.Abs(word.Top-prev.Top)<.025){
          cut=m.Index;gap=word.Left-prev.Right;
         }prev=word;
       }
       if(cut>0&&cut<text.Length){Parts(pdf,text.Substring(0,cut),start,rows);Parts(pdf,text.Substring(cut),start+cut,rows);return;}
     }
     rows.Add(new Row{Text=text,At=start,N=text.Length,Box=box});
   }
   static double Gutter(List<Row> rows){
     if(rows.Count<6)return 0;int best=0;double split=0;
     foreach(double mid in new[]{.5,.49,.51,.48,.52,.47,.53,.45,.55}){
       var l=rows.Where(r=>r.Box.Right<mid+.006&&r.Box.Width>.123).ToList();
       var rgt=rows.Where(r=>r.Box.Left>mid-.006&&r.Box.Width>.123).ToList();
       if(l.Count<3||rgt.Count<3||l.Count+rgt.Count<rows.Count*.48)continue;
       double overlap=Math.Min(l.Max(x=>x.Box.Bottom),rgt.Max(x=>x.Box.Bottom))-Math.Max(l.Min(x=>x.Box.Top),rgt.Min(x=>x.Box.Top));
       if(overlap<.035)continue;
       int score=l.Count+rgt.Count+2*Math.Min(l.Count,rgt.Count);if(score>best){best=score;split=mid;}
     }return split;
   }
   // Require several labels of a structured abstract to avoid treating a Spanish citation as a page.
   public static bool SpanishAbstract(string raw){
      return Regex.Matches(raw,@"(?i)(?:^|\s)(?:objetivos?|dise.o|entorno|pacientes?|paciente\(s\)|medida de result\w*|resultado(?:s|\(s\))?|conclusiones?)\s*:").Count>=3&&
             !Regex.IsMatch(raw,@"(?i)(?:^|\s)(?:methods|results|conclusions?)\s*:");
   }
   public static List<Passage> Layout(Pdf pdf,string raw){
      var parts=ReadLayout(pdf,raw);
      bool spanish=SpanishAbstract(raw);
      bool reproductive=Regex.IsMatch(raw,@"(?i)\b(?:endometri\w*|implantation|infertility|reproductive)\b")&&
         Regex.IsMatch(raw,@"(?i)\b(?:receptivity|fertility|implantation|endometrium|embryos?|ART|WOI)\b");
      foreach(var piece in parts){piece.Spanish=spanish;piece.Reproductive=reproductive;}
      return parts;
   }
   static List<Passage> ReadLayout(Pdf pdf,string raw){
     raw=pdf.IndexedText(raw);
     if(raw.Length==0||raw.Length>65000)return Split(raw);
     var rows=new List<Row>();foreach(Match line in Regex.Matches(raw,@"[^\r\n]+"))Parts(pdf,line.Value,line.Index,rows);
     if(rows.Count==0||rows.Sum(v=>v.N)<raw.Count(c=>!char.IsWhiteSpace(c))*.9)return Split(raw);
     var parts=new List<Passage>();double gutter=Gutter(rows);
     Action<IEnumerable<Row>,int> emit=(group,col)=>{
       var chunk=new List<Row>();
       Action flush=()=>{
         if(chunk.Count==0)return;
         var combined=Offline.Clean(string.Join("\n",chunk.Select(a=>a.Text)).Replace("\u00ad\n",""));
         if(combined.Length>1800){
           foreach(var a in chunk)foreach(var segment in Split(a.Text)){
              segment.Start+=a.At;segment.Column=col;segment.Vertical=a.Box.Top;
              segment.Lines=new List<int[]>{new[]{segment.Start,segment.Count}};segment.Ranges=segment.Lines;parts.Add(segment);
           }
         }else{
           var ranges=new List<int[]>();foreach(var a in chunk){
             var last=ranges.LastOrDefault();
             int gap=last==null?-1:a.At-last[0]-last[1];
             if(gap>=0&&gap<9&&string.IsNullOrWhiteSpace(raw.Substring(a.At-gap,gap)))last[1]+=gap+a.N;
             else ranges.Add(new[]{a.At,a.N});
           }
           var r=ranges.First();parts.Add(new Passage{Original=combined,Start=r[0],Count=r[1],Ranges=ranges,
            TableLabel=chunk.Count==1&&chunk[0].Box.Width*pdf.Width>combined.Length*chunk[0].Box.Height*pdf.Height*.95&&
               Regex.IsMatch(combined,@"^(?:[A-Z]{1,5}\s+){1,6}[A-Z]{1,5}$|^[A-Z]{1,4}[a-z]?\s+No\.$"),Lines=chunk.Select(v=>new[]{v.At,v.N}).ToList(),Column=col,Vertical=chunk[0].Box.Top});
         }
         chunk.Clear();
       };
       foreach(var row in group){
         var previous=chunk.LastOrDefault();
         if(previous!=null){
           var h=previous.Box.Height;
           if(previous.Text.EndsWith("\u00ad",StringComparison.Ordinal)&&row.Box.Top>=previous.Box.Top&&
              row.Box.Top-previous.Box.Bottom<.025&&chunk.Sum(x=>x.N)<1000){chunk.Add(row);continue;}
           // A footnote or a superscript can make PDFium emit two strings on one baseline.
           bool joins=row.Box.Left>=previous.Box.Right-.004&&row.Box.Left-previous.Box.Right<.016&&
              Math.Abs(row.Box.Top-previous.Box.Top)<Math.Max(h,row.Box.Height)*.74;
           if(joins&&chunk.Sum(x=>x.N)+row.N<1230){chunk.Add(row);continue;}
           bool gap=row.Box.Top-previous.Box.Bottom>Math.Max(.007,h*.88);
           // Lines without descenders can have much shorter glyph boxes than their neighbors.
           if(gap&&char.IsLower(row.Text[0])&&!Regex.IsMatch(previous.Text,@"[.!?。！？]$")&&
              row.Box.Top-previous.Box.Top<Math.Max(.020,2.35*Math.Max(row.Box.Height,h))&&
              Math.Abs(row.Box.Left-previous.Box.Left)<.04)gap=false;
           bool stop=("。！？!?".Contains(previous.Text.Last())||(previous.Text.EndsWith(".")&&!char.IsLower(row.Text[0])))&&
             (previous.Box.Width<(col==0?.61:.325)||row.Box.Left-previous.Box.Left>.01||gap);
           if(row.Box.Top<=previous.Box.Top+h*.34&&row.Box.Left>previous.Box.Right+.014)stop=true;
           bool style=Math.Abs(h-row.Box.Height)>Math.Max(.004,h*.45)&&previous.Text.Length<95;
           if(!style&&row.Box.Top>=previous.Box.Top+h*.68&&(previous.Text.Length<100||row.Text.Length<100)){
              var prevFace=pdf.MeasureLine(previous.At,previous.N);var nextFace=pdf.MeasureLine(row.At,row.N);
              if(prevFace!=null&&nextFace!=null){
                bool changed=prevFace.Bold!=nextFace.Bold;
                bool color=Math.Abs(prevFace.Red-nextFace.Red)+Math.Abs(prevFace.Green-nextFace.Green)+Math.Abs(prevFace.Blue-nextFace.Blue)>110;
                if((changed||color)&&(previous.Text.Length<80||row.Text.Length<80)&&
                   (gap||previous.Box.Width<.30||row.Box.Width<.30||prevFace.Bold||nextFace.Bold||color&&row.Box.Top-previous.Box.Top>h*1.37))style=true;
              }
           }
           if(!gap&&previous.Text.EndsWith(".")&&char.IsUpper(row.Text[0])&&
                row.Box.Top-previous.Box.Top>1.55*Math.Max(previous.Box.Height,row.Box.Height))gap=true;
           bool language=Regex.IsMatch(row.Text,@"[\u3400-\u9fff]")!=Regex.IsMatch(previous.Text,@"[\u3400-\u9fff]");
           if(Title(row.Text)||gap||stop||language||style||row.Box.Top<previous.Box.Top-.05||chunk.Sum(a=>a.N)+row.N>1030||Regex.IsMatch(row.Text,@"^(?:[•●■]|(?:Table|Fig(?:ure)?\.?)\s*\d|\[\d+\]|\d+\.\s+[A-Z]|(?:Objectives?|Results?|Methods?|Conclusions?)\s*:)"))flush();
         }
         chunk.Add(row);if(Title(row.Text))flush();
       }
       flush();
     };
     if(gutter==0){emit(rows,0);return parts;}
     var pending=new List<Row>();
     Action columns=()=>{
        emit(pending.Where(x=>x.Box.Left<gutter-.006),1);emit(pending.Where(x=>x.Box.Left>=gutter-.006),2);pending.Clear();
     };
     foreach(var row in rows.OrderBy(v=>v.Box.Top).ThenBy(v=>v.Box.Left)){
       if(row.Box.Left<gutter-.006&&row.Box.Right>gutter+.006){columns();emit(new[]{row},0);}
       else pending.Add(row);
     }
     columns();return parts;
   }
   public static bool NeedsOcr(string text){
     return string.IsNullOrWhiteSpace(text)||Regex.IsMatch(text.Trim(),@"^(?:Page\s*)?\d{1,4}(?:\s*/\s*\d{1,4})?$",RegexOptions.IgnoreCase);
   }
   public async Task<OcrPage> Scan(BitmapSource image,CancellationToken token){return await offline.Recognize(image,token).ConfigureAwait(false);}
 }
}
