using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Automation;
using System.Windows.Threading;
using UI=System.Windows.FrameworkElement;

namespace PaperMind {
 public partial class Reader {
   bool coverView;
   readonly Dictionary<string,BitmapSource> coverCache=new Dictionary<string,BitmapSource>();
   readonly SemaphoreSlim coverLock=new SemaphoreSlim(1,1);
   static string Byline(Paper p){
     return p.Credit!=""?p.Credit:p.Doi!=""?p.Doi:System.IO.Path.GetFileName(p.FilePath);
   }
   static string ReadingLabel(Paper p){
     return p.Done?"已读完":p.Visited.Count==0?"待读":p.Visited.Distinct().Count()+" / "+p.Pages+" 页";
   }
   Button ViewButton(string name,string glyph,bool covers){
     bool active=coverView==covers;
     var b=Click(Symbol(glyph,16,active?ink:gray),()=>{if(coverView!=covers){coverView=covers;Library();}},active?white:"none",active?"#12000000":"none",8,5);
     b.ToolTip=name;b.Tag=name;AutomationProperties.SetName(b,name);
     return b;
   }
   UI ResumeBanner(Paper p){
     var g=Gr(100,-1,0);
     var papers=new Grid{Width=84,Height=104};
     var back=Box(null,"#EFF8FF",0,4,"#250051A0");
     back.RenderTransformOrigin=new Point(.5,.5);back.RenderTransform=new RotateTransform(9);
     papers.Children.Add(back);
     var cover=new Image{Width=77,Height=99,Stretch=Stretch.Uniform};
     if(Document!=null)cover.Source=img.Source;
     RenderOptions.SetBitmapScalingMode(cover,BitmapScalingMode.HighQuality);
     UI content=cover.Source==null?Symbol("\uE8A5",32,accent):(UI)cover;
     var front=Box(content,white,2,4,"#24003767");
     front.Effect=Lift(11,3,.20);front.RenderTransform=new RotateTransform(-5);front.RenderTransformOrigin=new Point(.5,.5);
     papers.Children.Add(front);Col(g,papers,0);
     var detail=Stack();detail.VerticalAlignment=VerticalAlignment.Center;
     Add(detail,Single(p.Demo?"示例导读  ·  公开摘要":"上次阅读",12.5,accent,true),0,5);
     var title=T(p.Title,18,ink,true);title.MaxHeight=56;title.TextTrimming=TextTrimming.CharacterEllipsis;title.ToolTip=p.Title;Add(detail,title,0,5);
     Add(detail,Single(Byline(p),13,gray),0,6);
     var page=Single("第 "+p.Page+" / "+p.Pages+" 页     ·     "+p.Notes.Count+" 条笔记",12.5,gray);
     Add(detail,page);
     var titleButton=Click(detail,()=>HomeOpen(p),"none","none",9,3,true);
     titleButton.ToolTip=p.Title;Col(g,M(titleButton,12),1);
     var resume=Btn("继续阅读",()=>HomeOpen(p),"main","\uE82D",16,13.5);
     resume.VerticalAlignment=VerticalAlignment.Center;Col(g,resume,2);
     var banner=Box(g,"#E6F2FF",21,20,"#0F0066C8");
     var wash=new LinearGradientBrush{StartPoint=new Point(.05,0),EndPoint=new Point(1,.75)};
     wash.GradientStops.Add(new GradientStop(Color.FromRgb(208,230,255),0));
     wash.GradientStops.Add(new GradientStop(Color.FromRgb(231,243,255),.40));
     wash.GradientStops.Add(new GradientStop(Color.FromRgb(240,245,254),1));
     banner.Background=wash;
     return banner;
   }
   // Only the visible shelf reads PDFs, one local first page at a time. No OCR, network or persistent cache.
   async void CoverImage(Paper paper,Image image,Border frame){
     if(image.Tag!=null||!image.IsVisible||closed||!coverView||Mode!=4)return;
     image.Tag=paper.Id;
     try{
       BitmapSource picture;
       if(!coverCache.TryGetValue(paper.Id,out picture)){
         await coverLock.WaitAsync();
         try{
           if(!image.IsVisible||closed||!coverView||Mode!=4){image.Tag=null;return;}
           if(!coverCache.TryGetValue(paper.Id,out picture)){
             picture=await Task.Run(()=>{
               using(var pdf=new Pdf(paper.Bytes())){
                 pdf.Open(0);
                 var page=pdf.Render(400);
                 double scale=Math.Min(1,385.0/Math.Max(page.PixelWidth,page.PixelHeight));
                 var small=new TransformedBitmap(page,new ScaleTransform(scale,scale));small.Freeze();return (BitmapSource)small;
               }
             });
             if(coverCache.Count>=48)coverCache.Remove(coverCache.Keys.First());
             if(!closed&&Store.Data.Papers.Contains(paper))coverCache[paper.Id]=picture;
           }
         }finally{coverLock.Release();}
       }
       image.Source=picture;frame.Background=B(white);
     }catch{frame.ToolTip="暂时无法预览，请检查原文件位置。";}
   }
   UI CoverTile(Paper p,CheckBox pick,Action<Paper> star,bool duplicate,ScrollViewer viewer){
     var column=Stack();var wrap=new Grid{Height=182};
     var img=new Image{Height=144,Width=110,Stretch=Stretch.Uniform};
     RenderOptions.SetBitmapScalingMode(img,BitmapScalingMode.HighQuality);
     var page=new Grid();page.Children.Add(Symbol("\uE8A5",23,muted));page.Children.Add(img);
     var frame=Box(page,white,3,3,"#1C000000");
     frame.Effect=Lift(9,3,.17);frame.VerticalAlignment=VerticalAlignment.Center;frame.HorizontalAlignment=HorizontalAlignment.Center;
     var open=Click(frame,()=>HomeOpen(p),bg,"none",4,6,true);open.Template=rowTemplate;
     open.ToolTip=p.Title;open.Tag="封面 "+p.Title;AutomationProperties.SetName(open,p.Title);
     wrap.Children.Add(open);pick.HorizontalAlignment=HorizontalAlignment.Left;pick.VerticalAlignment=VerticalAlignment.Top;wrap.Children.Add(M(pick,10,12));
     var fav=Icon(p.Star?"\uE735":"\uE734",p.Star?"取消收藏":"收藏",()=>star(p),p.Star?"#D18900":gray);
     fav.HorizontalAlignment=HorizontalAlignment.Right;fav.VerticalAlignment=VerticalAlignment.Top;wrap.Children.Add(M(fav,4,4));
     Add(column,wrap,0,8);
     var title=T(p.Title,14,ink,true);title.TextTrimming=TextTrimming.CharacterEllipsis;title.MaxHeight=44;
     var name=Click(title,()=>HomeOpen(p),"none","none",1,0,true);name.ToolTip=p.Title;Add(column,name);
     Add(column,Single((duplicate?"相同 DOI   ·   ":p.Demo?"导读   ·   ":"")+Byline(p),12.5,duplicate?amber:muted),1,3);
     Add(column,Pair(Single(ReadingLabel(p),12,p.Done?teal:gray),Group(
       Btn("双语",()=>HomeOpen(p,true),"link","",5,12),Icon("\uE70F","编辑",()=>EditMetadata(p),gray,14),Icon("\uE712","文献菜单",()=>PaperMenu(p),gray,14))));
     Add(column,ProgressLine(p),2,4);
     Action check=()=>{
       if(!img.IsVisible||img.Tag!=null||!viewer.IsAncestorOf(img))return;
       double y=img.TranslatePoint(new Point(),viewer).Y;
       if(y>=-220&&y<=viewer.ActualHeight+100)CoverImage(p,img,frame);
     };
     ScrollChangedEventHandler moved=delegate{check();};
     img.Loaded+=delegate{viewer.ScrollChanged+=moved;check();};
     img.Unloaded+=delegate{viewer.ScrollChanged-=moved;};
     var surface=M(column,8,5);surface.VerticalAlignment=VerticalAlignment.Top;
     return surface;
   }
 }
}
