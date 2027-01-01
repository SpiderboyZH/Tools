using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace PaperMind {
 public sealed partial class Pdf : IDisposable {
    const string Lib="pdfium.dll";
    const string expected="8ce04d95762c702e1ca4ad22dc32cb3fbc196db80d77dfc9b5682059cb127eaa";
    [DllImport("kernel32.dll",SetLastError=true,CharSet=CharSet.Unicode)] static extern IntPtr LoadLibraryEx(string file,IntPtr hFile,uint flags);
    [DllImport(Lib)] static extern void FPDF_InitLibrary();
    [DllImport(Lib)] static extern IntPtr FPDF_LoadMemDocument(IntPtr data,int size,string password);
    [DllImport(Lib)] static extern uint FPDF_GetLastError();
    [DllImport(Lib)] static extern void FPDF_CloseDocument(IntPtr doc);
    [DllImport(Lib)] static extern int FPDF_GetPageCount(IntPtr doc);
    [DllImport(Lib)] static extern uint FPDF_GetMetaText(IntPtr doc,string key,[Out]byte[] dst,uint length);
    [DllImport(Lib)] static extern IntPtr FPDF_LoadPage(IntPtr doc,int index);
    [DllImport(Lib)] static extern void FPDF_ClosePage(IntPtr page);
    [DllImport(Lib)] static extern float FPDF_GetPageWidthF(IntPtr page);
    [DllImport(Lib)] static extern float FPDF_GetPageHeightF(IntPtr page);
    [DllImport(Lib)] static extern int FPDF_PageToDevice(IntPtr p,int x,int y,int w,int h,int rot,double a,double b,out int u,out int v);
    [DllImport(Lib)] static extern int FPDF_DeviceToPage(IntPtr p,int x,int y,int w,int h,int rot,int a,int b,out double u,out double v);
    [DllImport(Lib)] static extern IntPtr FPDFBitmap_Create(int w,int h,int alpha);
    [DllImport(Lib)] static extern void FPDFBitmap_Destroy(IntPtr b);
    [DllImport(Lib)] static extern int FPDFBitmap_FillRect(IntPtr b,int x,int y,int w,int h,uint color);
    [DllImport(Lib)] static extern void FPDF_RenderPageBitmap(IntPtr b,IntPtr page,int x,int y,int w,int h,int rot,int flags);
    [DllImport(Lib)] static extern int FPDFBitmap_GetStride(IntPtr b);
    [DllImport(Lib)] static extern IntPtr FPDFBitmap_GetBuffer(IntPtr b);
    [DllImport(Lib)] static extern IntPtr FPDFText_LoadPage(IntPtr p);
    [DllImport(Lib)] static extern void FPDFText_ClosePage(IntPtr tp);
    [DllImport(Lib)] static extern int FPDFText_CountChars(IntPtr tp);
    [DllImport(Lib)] static extern int FPDFText_GetText(IntPtr tp,int start,int count,[Out]byte[] bytes);
    [DllImport(Lib)] static extern int FPDFText_GetCharIndexAtPos(IntPtr tp,double x,double y,double tolX,double tolY);
    [DllImport(Lib)] static extern int FPDFText_CountRects(IntPtr tp,int start,int count);
    [DllImport(Lib)] static extern int FPDFText_GetRect(IntPtr tp,int i,out double l,out double t,out double r,out double b);
    static readonly object Gate=new object();
    static bool loaded;
    public static byte[] Resource(string key,bool gz=false){
      using(var rs=typeof(Pdf).Assembly.GetManifestResourceStream(key))
      using(var mem=new MemoryStream()){
       if(rs==null)throw new IOException("缺少程序资源 "+key);
       if(gz){using(var z=new GZipStream(rs,CompressionMode.Decompress))z.CopyTo(mem);}
       else rs.CopyTo(mem);return mem.ToArray();
      }
    }
    public static string Hash(byte[] data){using(var sha=SHA256.Create())return BitConverter.ToString(sha.ComputeHash(data)).Replace("-","").ToLowerInvariant();}
    public static void Init(string root){
     lock(Gate){
       if(loaded)return;
       string dir=Path.Combine(Path.GetFullPath(root),"runtime","pdfium-"+expected.Substring(0,12));
       Directory.CreateDirectory(dir);string file=Path.Combine(dir,Lib);
       if(!File.Exists(file)||Hash(File.ReadAllBytes(file))!=expected){
          byte[] binary=Resource("lib",true);if(Hash(binary)!=expected)throw new IOException("程序资源损坏，请重新下载。");
          var tmp=file+"."+Guid.NewGuid().ToString("N")+".tmp";File.WriteAllBytes(tmp,binary);
          if(File.Exists(file))File.Replace(tmp,file,null);else File.Move(tmp,file);
       }
       if(LoadLibraryEx(file,IntPtr.Zero,0x900)==IntPtr.Zero)throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
       FPDF_InitLibrary();loaded=true;
     }
    }
    IntPtr doc,page,txt;
    GCHandle raw;
    public OcrPage Layer;
    public int Count{get;private set;}
    public int Index=-1;
    public double Width,Height;
    public Pdf(byte[] bytes) {
     lock(Gate){
      if(!loaded)throw new InvalidOperationException();
      raw=GCHandle.Alloc(bytes,GCHandleType.Pinned);
      try{
        doc=FPDF_LoadMemDocument(raw.AddrOfPinnedObject(),bytes.Length,null);
        if(doc==IntPtr.Zero)throw new InvalidDataException(FPDF_GetLastError()==4?"PDF 受密码保护，请使用可直接打开的版本。":"文件损坏或格式不是 PDF。");
        Count=FPDF_GetPageCount(doc);
        if(Count<1||Count>5000)throw new InvalidDataException("仅支持包含 1 至 5000 页的 PDF。");
      }catch{Dispose();throw;}
     }
    }
    public string Meta(string key){
     lock(Gate){
       uint n=FPDF_GetMetaText(doc,key,null,0);if(n<3||n>65536)return "";
       byte[] bytes=new byte[n];FPDF_GetMetaText(doc,key,bytes,n);return Encoding.Unicode.GetString(bytes).Trim('\0',' ','\t','\r','\n');
     }
    }
    public void Open(int number){
     lock(Gate){
        if(Index==number&&page!=IntPtr.Zero)return;
        ClosePage();Layer=null;page=FPDF_LoadPage(doc,number);
        if(page==IntPtr.Zero)throw new IOException("无法打开第 "+(number+1)+" 页。");
        Width=FPDF_GetPageWidthF(page); Height=FPDF_GetPageHeightF(page);
        if(!(Width>0&&Height>0&&Height/Width<40&&Width/Height<40)){ClosePage();throw new IOException("页面尺寸异常。");}
        txt=FPDFText_LoadPage(page);Index=number;
     }
    }
    public string Read(int start=0,int max=250000){
     lock(Gate){
        if(Layer!=null)return start>=0&&start<Layer.Text.Length?Layer.Text.Substring(start,Math.Min(max,Layer.Text.Length-start)):"";
        if(txt==IntPtr.Zero||start<0)return "";
        int count=Math.Min(Math.Min(max,250000),FPDFText_CountChars(txt)-start);if(count<1)return "";
        var bytes=new byte[(count+1)*2];
        int n=FPDFText_GetText(txt,start,count,bytes);
        return n>1?Encoding.Unicode.GetString(bytes,0,Math.Min(n-1,count)*2).Replace('\uFFFE','\u00AD').Replace('\uFFFF','\u200B').Replace('\0','\u200B'):"";
     }
    }
    public BitmapSource Render(int target){
     lock(Gate){return RenderSurface(page,Width,Height,target);}
    }
    static BitmapSource RenderSurface(IntPtr page,double Width,double Height,int target){
     lock(Gate){
        if(page==IntPtr.Zero)throw new InvalidOperationException();
        int w=Math.Max(1,(int)Math.Min(Math.Min(3400,Math.Max(target,400)),4300*Width/Height)),h=Math.Max(1,(int)Math.Round(Height/Width*w));
        var b=FPDFBitmap_Create(w,h,1);if(b==IntPtr.Zero)throw new IOException("无法创建页面图像。");
        try {
          FPDFBitmap_FillRect(b,0,0,w,h,0xffffffff);
          FPDF_RenderPageBitmap(b,page,0,0,w,h,0,3);
          int stride=FPDFBitmap_GetStride(b);
          var img=BitmapSource.Create(w,h,96,96,PixelFormats.Bgra32,null,FPDFBitmap_GetBuffer(b),stride*h,stride);
          img.Freeze();return img;
        }finally{FPDFBitmap_Destroy(b);}
     }
    }
    const int extent=100000;
    public int Hit(double fx,double fy){
     lock(Gate){
       if(Layer!=null)return Layer.Hit(fx,fy);
       if(txt==IntPtr.Zero)return -1;
       double x,y;if(FPDF_DeviceToPage(page,0,0,extent,extent,0,(int)(fx*extent),(int)(fy*extent),out x,out y)==0)return -1;
       return FPDFText_GetCharIndexAtPos(txt,x,y,5,5);
     }
    }
    Point Normalize(double x,double y){
     int a,b;FPDF_PageToDevice(page,0,0,extent,extent,0,x,y,out a,out b);return new Point(a/(double)extent,b/(double)extent);
    }
    public List<Rect> Rects(int start,int count){
     lock(Gate){
       if(Layer!=null)return Layer.Rects(start,count);
       var areas=new List<Rect>();if(txt==IntPtr.Zero||start<0||count<1)return areas;
       int n=FPDFText_CountRects(txt,start,count);for(int i=0;i<Math.Min(n,800);i++){
        double l,t,r,b;if(FPDFText_GetRect(txt,i,out l,out t,out r,out b)!=0&&l<r&&b<t){
          var rect=new Rect(Normalize(l,t),Normalize(r,b));
          rect.Intersect(new Rect(0,0,1,1));if(!rect.IsEmpty)areas.Add(rect);
        }
       }
       return areas;
     }
    }
    void ClosePage(){if(txt!=IntPtr.Zero)FPDFText_ClosePage(txt);txt=IntPtr.Zero;if(page!=IntPtr.Zero)FPDF_ClosePage(page);page=IntPtr.Zero;Index=-1;}
    public void Dispose(){lock(Gate){ClosePage();if(doc!=IntPtr.Zero)FPDF_CloseDocument(doc);doc=IntPtr.Zero;if(raw.IsAllocated)raw.Free();}}
 }
}
