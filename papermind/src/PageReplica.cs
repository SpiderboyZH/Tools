using System;
using System.IO;
using System.Text;
using System.Linq;
using System.Runtime.InteropServices;
using System.Collections.Generic;
using System.Windows;
using System.Threading;
namespace PaperMind {
 public sealed partial class Pdf {
    [DllImport(Lib)] static extern IntPtr FPDFText_GetTextObject(IntPtr t,int i);
    [DllImport(Lib)] static extern uint FPDFText_GetUnicode(IntPtr t,int i);
    [DllImport(Lib)] static extern double FPDFText_GetFontSize(IntPtr t,int i);
    [DllImport(Lib)] static extern int FPDFText_GetFontWeight(IntPtr t,int i);
    [DllImport(Lib)] static extern uint FPDFText_GetFontInfo(IntPtr t,int i,[Out]byte[] name,uint size,out int flags);
    [DllImport(Lib)] static extern float FPDFText_GetCharAngle(IntPtr t,int i);
    [DllImport(Lib)] static extern int FPDFText_GetFillColor(IntPtr t,int i,out uint r,out uint g,out uint b,out uint a);
    [DllImport(Lib)] static extern int FPDFText_GetCharOrigin(IntPtr t,int i,out double x,out double y);
    [DllImport(Lib)] static extern int FPDFPage_GetRotation(IntPtr p);
    [DllImport(Lib)] static extern int FPDFPage_GetCropBox(IntPtr p,out float left,out float bottom,out float right,out float top);
    [DllImport(Lib)] static extern int FPDFPage_GetMediaBox(IntPtr p,out float left,out float bottom,out float right,out float top);
    [DllImport(Lib)] static extern int FPDFPage_CountObjects(IntPtr p);
    [DllImport(Lib)] static extern IntPtr FPDFPage_GetObject(IntPtr p,int i);
    [DllImport(Lib)] static extern int FPDFPageObj_SetIsActive(IntPtr obj,int active);
    [DllImport(Lib)] static extern IntPtr FPDF_CreateNewDocument();
    [DllImport(Lib)] static extern IntPtr FPDFPage_New(IntPtr dest,int i,double w,double h);
    [DllImport(Lib)] static extern IntPtr FPDF_NewXObjectFromPage(IntPtr dest,IntPtr src,int i);
    [DllImport(Lib)] static extern IntPtr FPDF_NewFormObjectFromXObject(IntPtr xobj);
    [DllImport(Lib)] static extern void FPDF_CloseXObject(IntPtr xobj);
    [DllImport(Lib)] static extern void FPDFPageObj_Transform(IntPtr obj,double a,double b,double c,double d,double x,double y);
    [DllImport(Lib)] static extern int FPDFPage_InsertObject(IntPtr destPage,IntPtr obj);
    [DllImport(Lib)] static extern void FPDFPageObj_Destroy(IntPtr obj);
    [DllImport(Lib)] static extern int FPDFPage_GenerateContent(IntPtr p);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int Block(IntPtr self,IntPtr data,uint n);
    [StructLayout(LayoutKind.Sequential)] struct WriteFile{public int version;public Block output;}
    [DllImport(Lib)] static extern int FPDF_SaveAsCopy(IntPtr book,ref WriteFile file,uint flags);

    [DllImport(Lib)] static extern int FPDFText_IsHyphen(IntPtr txt,int index);
    string CharacterFace(int i){
      byte[] buf=new byte[100];int flags;
      uint n=FPDFText_GetFontInfo(txt,i,buf,(uint)buf.Length,out flags);
      return n>0&&n<=buf.Length?Encoding.ASCII.GetString(buf,0,(int)n).TrimEnd('\0'):"";
    }
    // FPDFText_GetText can omit unmapped glyphs. Keep one UTF-16 unit per PDFium
    // character so text bounds after a discretionary hyphen stay on their own line.
    internal string IndexedText(string fallback){
      lock(Gate){
        if(Layer!=null)return Layer.Text;
        if(txt==IntPtr.Zero)return fallback??"";
        int count=FPDFText_CountChars(txt);
        if(count<1||count>65000)return fallback??"";
        var chars=new char[count];
        for(int i=0;i<count;i++){
          uint c=FPDFText_GetUnicode(txt,i);
          if((c==2||c==0xfffe||c==0xad)&&FPDFText_IsHyphen(txt,i)==1){chars[i]='\u00ad';continue;}
          // These legacy font encodings map operators and units to unrelated WinAnsi codes.
          // Never apply a global character replacement to ordinary Latin letters.
          if(c==1||c==3||c==254||c==188||c=='R'||c=='m'){
            string name=CharacterFace(i);
            if(name=="AdvP4C4E74"){
              if(c==1)c='−';else if(c==3)c='°';else if(c==254)c='+';else if(c==188)c='=';
            }else if(name=="AdvPS4731B1"&&c=='R')c='≥';
            else if(name=="AdvPS4721B4"&&c=='m')c='μ';
          }
          chars[i]=(c<32&&c!=10&&c!=13&&c!=9)||c==0xffff||c>0xffff?'\u200b':(char)c;
        }
        return new string(chars);
      }
    }
    internal sealed class TypeLine{
       public Rect Bounds; public double Size,Base;public int Red=22,Green=24,Blue=30;public bool Bold;
    }
    internal TypeLine MeasureLine(int first,int n){
      lock(Gate){
        var r=Rect.Empty;foreach(var box in Rects(first,n))r.Union(box);
        if(r.IsEmpty||r.Width<=0||r.Height<=0)return null;
        r=new Rect(r.Left*Width,r.Top*Height,r.Width*Width,r.Height*Height);
        var line=new TypeLine{Bounds=r,Size=r.Height*1.08,Base=r.Bottom-r.Height*.13};
        if(txt==IntPtr.Zero||Layer!=null)return line;
        var i=first;int end=Math.Min(first+n,FPDFText_CountChars(txt));
        for(;i<end;i++){
          uint c=FPDFText_GetUnicode(txt,i);
          if(c>32&&c<65535&&char.IsLetterOrDigit((char)c)&&FPDFText_GetTextObject(txt,i)!=IntPtr.Zero)break;
        }
        if(i==end)return line;
        // A drop cap can span three rows. Use the surrounding face and baseline.
        if(n>=6&&i==first&&r.Height>13&&char.IsUpper((char)FPDFText_GetUnicode(txt,first))&&char.IsLower((char)FPDFText_GetUnicode(txt,first+1))){
           var tail=MeasureLine(first+1,n-1);
           if(tail!=null&&r.Height>tail.Bounds.Height*1.65&&tail.Bounds.Width>r.Width*.43){
              tail.Bounds=new Rect(r.Left,tail.Bounds.Top,r.Width,tail.Bounds.Height);return tail;
           }
        }
        double angle=FPDFText_GetCharAngle(txt,i);
        if(Math.Abs(Math.Sin(angle))>.14&&FPDFPage_GetRotation(page)==0)return null;
        double em=FPDFText_GetFontSize(txt,i),x,y;
        if(em>r.Height*.64&&em<r.Height*2.15)line.Size=em;
        if(FPDFText_GetCharOrigin(txt,i,out x,out y)!=0){
           double ly=Normalize(x,y).Y*Height;
           if(ly>r.Top+r.Height*.35&&ly<r.Bottom+2)line.Base=ly;
        }
        int flags;byte[] name=new byte[256];
        var z=FPDFText_GetFontInfo(txt,i,name,(uint)name.Length,out flags);
        var font=z>0&&z<=name.Length?Encoding.ASCII.GetString(name,0,(int)z).TrimEnd('\0').ToLowerInvariant():"";
        line.Bold=font.EndsWith(".b")||font.Contains(".b+")||font.Contains("bold")||font.Contains("black")||font.Contains("demi")||FPDFText_GetFontWeight(txt,i)>=600||(flags&262144)!=0;
        uint red,green,blue,a;
        if(FPDFText_GetFillColor(txt,i,out red,out green,out blue,out a)!=0&&a>12){
           line.Red=(int)red;line.Green=(int)green;line.Blue=(int)blue;
        }
        return line;
      }
    }
    internal bool NeedFlat{
      get{lock(Gate){
        if(FPDFPage_GetRotation(page)!=0)return true;
        float l,b,r,t;
        if(FPDFPage_GetCropBox(page,out l,out b,out r,out t)==0&&FPDFPage_GetMediaBox(page,out l,out b,out r,out t)==0)return true;
        return Math.Abs(l)>.1||Math.Abs(b)>.1||Math.Abs(r-Width)>.3||Math.Abs(t-Height)>.3;
      }}
    }
    // Only hide whole native text objects whose visible characters have replacements.
    // A shared object containing an equation, URL or unaffected label stays intact.
    internal HashSet<IntPtr> ReplacedObjects(List<LayoutBlock> blocks,out bool nested){
      nested=false;var result=new HashSet<IntPtr>();if(Layer!=null||txt==IntPtr.Zero)return result;
      lock(Gate){
        int n=FPDFText_CountChars(txt);
        if(n<1||n>250000){blocks.Clear();return result;}
        int[] map=new int[n];var groups=new Dictionary<IntPtr,HashSet<int>>();var unsafeIds=new HashSet<int>();
        for(int j=0;j<blocks.Count;j++){
          var block=blocks[j];
          foreach(var span in block.Source.Lines){
            int a=span[0],e=a+span[1];
            if(a<0||e>n){unsafeIds.Add(j+1);continue;}
            for(int i=a;i<e;i++)map[i]=j+1;
          }
        }
        var seen=new HashSet<int>();
        for(int i=0;i<n;i++){
          uint ch=FPDFText_GetUnicode(txt,i);if(ch==0||ch==32||ch==10||ch==13||ch==9||ch==160||ch==0x200b||ch==0xffff)continue;
          var o=FPDFText_GetTextObject(txt,i);
          if(o==IntPtr.Zero){if(map[i]>0&&ch<=65535&&char.IsLetterOrDigit((char)ch))unsafeIds.Add(map[i]);continue;}
          HashSet<int> ids;if(!groups.TryGetValue(o,out ids))groups.Add(o,ids=new HashSet<int>());
          ids.Add(map[i]);seen.Add(map[i]);
        }
        unsafeIds.Add(0);int before;
        do{
          before=unsafeIds.Count;
          foreach(var ids in groups.Values)if(ids.Overlaps(unsafeIds))unsafeIds.UnionWith(ids);
        }while(unsafeIds.Count!=before);
        for(int i=blocks.Count-1;i>=0;i--)if(!seen.Contains(i+1)||unsafeIds.Contains(i+1))blocks.RemoveAt(i);
        var direct=new HashSet<IntPtr>();int count=FPDFPage_CountObjects(page);
        for(int i=0;i<count;i++)direct.Add(FPDFPage_GetObject(page,i));
        foreach(var pair in groups)if(!pair.Value.Overlaps(unsafeIds)){result.Add(pair.Key);if(!direct.Contains(pair.Key))nested=true;}
        return result;
      }
    }
    internal void HideText(HashSet<IntPtr> objects,bool regenerate){
      lock(Gate){
        if(objects.Count==0)return;
        if(txt!=IntPtr.Zero){FPDFText_ClosePage(txt);txt=IntPtr.Zero;}
        foreach(var o in objects)if(FPDFPageObj_SetIsActive(o,0)==0)throw new IOException("无法安全分离原文文字层。");
        if(regenerate&&FPDFPage_GenerateContent(page)==0)throw new IOException("无法重建原页图形层。");
      }
    }
    internal sealed class Replica:IDisposable {
       IntPtr book;int number;
       public Replica(){lock(Gate){book=FPDF_CreateNewDocument();if(book==IntPtr.Zero)throw new IOException("无法创建 PDF。");}}
       void AddForm(IntPtr target,Pdf src,double x,double scale=1){
         var form=FPDF_NewXObjectFromPage(book,src.doc,src.Index);
         if(form==IntPtr.Zero)throw new IOException("提取页面版式失败。");
         try{
           var item=FPDF_NewFormObjectFromXObject(form);
           if(item==IntPtr.Zero)throw new IOException("不能嵌入页面。");
           if(x!=0||scale!=1)FPDFPageObj_Transform(item,scale,0,0,scale,x,0);
           if(FPDFPage_InsertObject(target,item)==0){FPDFPageObj_Destroy(item);throw new IOException("页面合成失败。");}
         }finally{FPDF_CloseXObject(form);}
       }
       // Regenerating a PDF stream can change clipping paths and ICC/CMYK fills.
       // Compare the resulting form with the original minus the translated glyphs.
       static bool ChangedBackdrop(Pdf src){
         var before=src.Render(544);
         using(var check=new Replica()){
           var p=FPDFPage_New(check.book,0,src.Width,src.Height);
           if(p==IntPtr.Zero)return true;
           try{
             check.AddForm(p,src,0);
             var after=RenderSurface(p,src.Width,src.Height,544);
             int stride=before.PixelWidth*4;
             var a=new byte[stride*before.PixelHeight];var b=new byte[a.Length];
             before.CopyPixels(a,stride,0);after.CopyPixels(b,stride,0);
             int changed=0,tolerance=Math.Max(40,a.Length/2500);
             for(int k=0;k<a.Length;k+=4){
               int diff=Math.Abs(a[k]-b[k])+Math.Abs(a[k+1]-b[k+1])+Math.Abs(a[k+2]-b[k+2]);
               if(diff>96&&++changed>tolerance)return true;
             }
             return false;
           }finally{FPDF_ClosePage(p);}
         }
       }
       public void Add(Pdf src,byte[] overlay,HashSet<IntPtr> hide,bool pair,bool reverse,bool flat){
         // src is a private, in-memory PDF loaded for this export, never the live reader.
         using(var type=new Pdf(overlay)){
           type.Open(0);
           lock(Gate){
             var w=src.Width;var h=src.Height;
             var target=FPDFPage_New(book,number++,pair?w*2:w,h);
             if(target==IntPtr.Zero)throw new IOException("无法创建对应大小的页面。");
             try{
               double tx=pair&&!reverse?w:0;
               if(!flat){
                 if(pair)AddForm(target,src,reverse?w:0);
                 src.HideText(hide,true);
                 if(hide.Count>0&&ChangedBackdrop(src)){
                    using(var picture=new Pdf(ParallelPdf.Backdrop(src))){
                       picture.Open(0);AddForm(target,picture,tx);
                    }
                 }else AddForm(target,src,tx);
                 AddForm(target,type,tx);
               }else AddForm(target,type,0);
               if(FPDFPage_GenerateContent(target)==0)throw new IOException("页面保存失败。");
             }finally{FPDF_ClosePage(target);}
           }
         }
       }
       public int Append(byte[] bytes,CancellationToken token){
          using(var src=new Pdf(bytes)){
            for(int k=0;k<src.Count;k++){
              token.ThrowIfCancellationRequested();src.Open(k);
              lock(Gate){
                var target=FPDFPage_New(book,number++,src.Width,src.Height);
                if(target==IntPtr.Zero)throw new IOException("无法创建译文续页。");
                try{
                  AddForm(target,src,0);
                  if(FPDFPage_GenerateContent(target)==0)throw new IOException("无法保存译文续页。");
                }finally{FPDF_ClosePage(target);}
              }
            }
            return src.Count;
          }
       }
       public void Write(Stream target,CancellationToken token){
         Exception failed=null;
         var file=new WriteFile{version=1,output=delegate(IntPtr self,IntPtr data,uint count){
           try{
             token.ThrowIfCancellationRequested();byte[] buf=new byte[checked((int)count)];
             Marshal.Copy(data,buf,0,buf.Length);target.Write(buf,0,buf.Length);return 1;
           }catch(Exception ex){failed=ex;return 0;}
         }};
         int ok;lock(Gate){ok=FPDF_SaveAsCopy(book,ref file,2);}
         GC.KeepAlive(file.output);
         if(failed!=null)throw failed;
         if(ok==0)throw new IOException("PDF 文件写入失败。");
       }
       public void Dispose(){lock(Gate){if(book!=IntPtr.Zero)FPDF_CloseDocument(book);book=IntPtr.Zero;}}
    }
 }
}
