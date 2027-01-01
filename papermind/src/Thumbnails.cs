using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using UI=System.Windows.FrameworkElement;
namespace PaperMind{
 public partial class Reader{
   UI libraryPane;
   Border thumbnailPane=Box(null,railColor);
   Canvas thumbnailList=new Canvas{Width=126};
   ScrollViewer pageStrip;
   readonly Dictionary<int,TextBlock> thumbStatus=new Dictionary<int,TextBlock>();
   void MarkThumbnail(int page){
     TextBlock label;var q=readingQueue;
     if(!thumbStatus.TryGetValue(page,out label)||q==null||!q.Finished.Contains(page))return;
     bool original=q.Original.Contains(page),review=q.Review.Contains(page);
     label.Text=page+" · "+(original?"原文":review?"待核对":"已译");
     label.Foreground=B(original||review?amber:teal);
   }
   bool showThumbnails;
   const int thumbHeight=170;
   readonly Dictionary<int,BitmapSource> thumbnails=new Dictionary<int,BitmapSource>();
   readonly Dictionary<int,Image> previews=new Dictionary<int,Image>();
   CancellationTokenSource thumbJob;
   int stripFirst,stripLast,stripPage;
   void SetupThumbnails(){
     pageStrip=Scroll(thumbnailList);
     thumbnailPane.Child=pageStrip;
     thumbnailPane.BorderThickness=new Thickness(0,0,1,0);thumbnailPane.BorderBrush=B(line);
     pageStrip.ScrollChanged+=delegate(object sender,ScrollChangedEventArgs e){if(showThumbnails)PaintThumbnails();};
   }
   public void ToggleThumbnails(){
      if(!Dual||Document==null)return;
      if(showThumbnails)CloseThumbnails();
      else{showThumbnails=true;thumbnailList.Height=thumbHeight*P.Pages+10;FollowThumbnail();}
      BuildSpreadHeader();ResizePanels();RestorePosition();
   }
   void FollowThumbnail(){
      if(P==null||!showThumbnails)return;
      var y=thumbHeight*(P.Page-1);var top=pageStrip.VerticalOffset;
      double h=pageStrip.ViewportHeight>100?pageStrip.ViewportHeight:500;
      if(y<top||y+thumbHeight+8>top+h)pageStrip.ScrollToVerticalOffset(Math.Max(0,y-(h-thumbHeight)*.5));
      Dispatcher.BeginInvoke(new Action(PaintThumbnails),System.Windows.Threading.DispatcherPriority.Loaded);
   }
   void CloseThumbnails(){
      showThumbnails=false;stripFirst=stripPage=stripLast=0;
      if(thumbJob!=null){thumbJob.Cancel();thumbJob=null;}
      thumbnails.Clear();thumbStatus.Clear();previews.Clear();thumbnailList.Children.Clear();
   }
   // Render a small, moving set of original pages. This never invokes the translator.
   async void PaintThumbnails(){
      if(!Dual||!showThumbnails||closed||Document==null||P==null)return;
      int first=Math.Max(1,(int)(pageStrip.VerticalOffset/thumbHeight));
      int last=Math.Min(P.Pages,first+Math.Max(4,(int)Math.Ceiling(pageStrip.ViewportHeight/thumbHeight)+2));
      if(first==stripFirst&&last==stripLast&&stripPage==P.Page)return;
      stripFirst=first;stripLast=last;stripPage=P.Page;
      if(thumbJob!=null){thumbJob.Cancel();thumbJob=null;}
      thumbStatus.Clear();previews.Clear();thumbnailList.Children.Clear();
      foreach(var old in thumbnails.Keys.Where(x=>x<first-3||x>last+3).ToList())thumbnails.Remove(old);
      var needed=new List<int>();
      for(int k=first;k<=last;k++){
        int num=k;bool here=P.Page==k;
        var preview=new Image{Width=94,Height=126,Stretch=Stretch.Uniform};
        RenderOptions.SetBitmapScalingMode(preview,BitmapScalingMode.HighQuality);previews[num]=preview;
        if(thumbnails.ContainsKey(k))preview.Source=thumbnails[k];else needed.Add(num);
        var item=Stack();var frame=Box(preview,white,3,4,here?accent:line);frame.BorderThickness=new Thickness(here?2:1);
        item.Children.Add(frame);var label=Single(num.ToString(),12.5,here?accent:gray,here);
        thumbStatus[num]=label;MarkThumbnail(num);label.HorizontalAlignment=HorizontalAlignment.Center;Add(item,label,3);
        var go=Click(item,()=>{if(Dual&&P!=null&&P.Page!=num)Jump(num);},here?pale:"none","none",6,4);
        go.Tag="缩略图 "+num;go.ToolTip="跳至第 "+num+" 页";
        Canvas.SetTop(go,thumbHeight*(k-1)+6);Canvas.SetLeft(go,4);thumbnailList.Children.Add(go);
      }
      if(needed.Count==0)return;
      var current=new CancellationTokenSource();thumbJob=current;var cancel=current.Token;
      try{
        var data=Document.SharedSource();
        await Task.Delay(75,cancel);
        using(var pdf=await Task.Run(()=>new Pdf(data),cancel)){
          foreach(int num in needed.OrderBy(n=>Math.Abs(n-stripPage))){
            cancel.ThrowIfCancellationRequested();
            var image=await Task.Run(()=>{pdf.Open(num-1);return pdf.Render(400);},cancel);
            if(thumbJob!=current||closed||cancel.IsCancellationRequested)return;
            thumbnails[num]=image;previews[num].Source=image;
          }
        }
      }catch(OperationCanceledException){}
       catch(Exception){if(thumbJob==current&&!closed)Notice("部分页面缩略图暂时无法显示，可用页码框跳转。",true);}
       finally{if(thumbJob==current)thumbJob=null;current.Dispose();}
   }
 }
}
