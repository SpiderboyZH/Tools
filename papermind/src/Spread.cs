using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using UI=System.Windows.FrameworkElement;
namespace PaperMind{
 public partial class Reader{
   public bool ChineseOnly{get;private set;}
   public bool ChineseOnLeft{get;private set;}
   public double ChineseRatio{get;private set;}
   public bool PageMode{get;private set;}
   public int PlacedCount{get{return sheet==null?0:sheet.Placed;}}
   public double ChineseWidth{get{return translationPane.ActualWidth;}}
   public double OriginalWidth{get{return mid.ActualWidth;}}
   Border originalBar,originalActions,translationPane;
   Border spreadHead=Box(null),spreadFoot=Box(null);
   Thumb separator;
   readonly Border dragGuide=new Border{Background=B(accent),Width=3,HorizontalAlignment=HorizontalAlignment.Left,IsHitTestVisible=false,Visibility=Visibility.Collapsed};
   readonly TranslateTransform guideShift=new TranslateTransform();
   bool draggingRatio;
   double dragStartLeft,pendingRatio;
   DockPanel paragraphs;
   Grid mirrorShell,mirrorGrid;
   ScrollViewer mirrorScroll;
   Image mirrorImage;
   Canvas mirrorMarks;
   TextBlock ratioLabel,zoomStatus,loadingText;
   CheckBox lockScroll;
   bool wasText;
   SheetResult sheet;
   double progressY,progressX;
   int lastPageInSpread;
   bool restoring;
   const double splitSize=11;
   string SplitSettings{get{return Path.Combine(Store.Home,"spread-view.txt");}}
   void ReadSplit(){
      ChineseRatio=.5;ChineseOnLeft=false;
      try{
        if(!File.Exists(SplitSettings))return;
        var p=File.ReadAllText(SplitSettings).Trim().Split(' ');int n;
        if(p.Length!=2||!int.TryParse(p[0],out n)||n<180||n>820||!(p[1]=="L"||p[1]=="R"))return;
        ChineseRatio=n/1000.0;ChineseOnLeft=p[1]=="L";
      }catch(IOException){}catch(UnauthorizedAccessException){}
   }
   void SaveSplit(){
      try{File.WriteAllText(SplitSettings,Math.Round(ChineseRatio*1000)+(ChineseOnLeft?" L":" R"));}
      catch(Exception){Notice("本次调整已生效。未能保存下次阅读时的栏宽。",true);}
   }
   static void Reveal(UI item,bool show){if(item!=null)item.Visibility=show?Visibility.Visible:Visibility.Collapsed;}
   void SetupSpread(){
      ReadSplit();PageMode=true;
      libraryPane=(UI)reading.Children[0];Col(reading,thumbnailPane,0);SetupThumbnails();
      reading.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});
      reading.RowDefinitions.Add(new RowDefinition{Height=new GridLength(1,GridUnitType.Star)});
      reading.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});
      separator=new Thumb{Cursor=Cursors.SizeWE,Focusable=true,Background=B("#D6DADF"),ToolTip="拖动调整中英文宽度，双击恢复等宽。也可使用方向键微调。"};
      separator.Template=(ControlTemplate)System.Windows.Markup.XamlReader.Parse(
       "<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' TargetType='Thumb'><Border Background='{TemplateBinding Background}'><Border Background='#8E929D' Width='3' Height='42' CornerRadius='2'/></Border></ControlTemplate>");
      System.Windows.Automation.AutomationProperties.SetName(separator,"调整中英文宽度");
      separator.MouseEnter+=delegate{separator.Background=B("#A2D2FF");};
      separator.MouseLeave+=delegate{if(!separator.IsDragging)separator.Background=B("#D6DADF");};
      separator.DragStarted+=delegate{BeginDivider();};
      separator.DragDelta+=delegate(object sender,DragDeltaEventArgs e){PreviewDivider(e.HorizontalChange);};
      separator.DragCompleted+=delegate(object sender,DragCompletedEventArgs e){FinishDivider(e.Canceled);};
      separator.PreviewMouseDoubleClick+=delegate(object sender,MouseButtonEventArgs e){SetRatio(.5);e.Handled=true;};
      separator.PreviewKeyDown+=delegate(object sender,KeyEventArgs e){
        if(e.Key==Key.Home)SetRatio(.5);
        else if(e.Key==Key.Right||e.Key==Key.Left)SetRatio(ChineseRatio+((e.Key==Key.Right)==ChineseOnLeft?.025:-.025));
        else return;e.Handled=true;
      };
      Col(reading,separator,2);
      dragGuide.RenderTransform=guideShift;Grid.SetColumnSpan(dragGuide,4);Panel.SetZIndex(dragGuide,8);
      reading.Children.Add(dragGuide);
      foreach(UI child in reading.Children)Grid.SetRow(child,1);
      foreach(var bar in new[]{spreadHead,spreadFoot}){Grid.SetColumnSpan(bar,4);reading.Children.Add(bar);}
      Grid.SetRow(spreadFoot,2);spreadHead.BorderBrush=spreadFoot.BorderBrush=B(line);
      spreadHead.BorderThickness=new Thickness(0,0,0,1);spreadFoot.BorderThickness=new Thickness(0,1,0,0);
   }
   void ResizeSpread(double w){
      if(translationPane==null)return;
      bool left=Dual&&ChineseOnLeft,only=Dual&&ChineseOnly;
      // The notes panel stays on the right even if the two PDF panes swap.
      bool showSide=aside&&(!Dual||only);
      bool wideBars=only&&showSide&&w<1080;
      Reveal(right,showSide);Reveal(translationPane,Dual);
      reading.ColumnDefinitions[4].Width=new GridLength(showSide?(w<1080?277:Tab==2?(w<1290?348:w<1500?382:420):w<1290?308:350):0);
      Grid.SetRow(right,wideBars?1:0);Grid.SetRowSpan(right,wideBars?1:3);
      Grid.SetColumnSpan(spreadHead,wideBars?5:4);Grid.SetColumnSpan(spreadFoot,wideBars?5:4);
      Reveal(libraryPane,!Dual);Reveal(thumbnailPane,Dual&&showThumbnails);
      if(Dual&&showThumbnails){reading.ColumnDefinitions[0].Width=new GridLength(148);w-=148;}
      Grid.SetColumn(mid,left?3:1);Grid.SetColumn(translationPane,left?1:3);
      Reveal(mid,!only);Reveal(separator,Dual&&!only);
      Reveal(spreadHead,Dual);Reveal(spreadFoot,Dual);
      Reveal(originalBar,!Dual);Reveal(originalActions,!Dual);
      var cols=reading.ColumnDefinitions;
      cols[2].Width=new GridLength(Dual&&!only?splitSize:0);
      if(!Dual){
        cols[1].Width=new GridLength(1,GridUnitType.Star);
        cols[3].Width=new GridLength(0);
        return;
      }
      double chinese=only?1:ClampRatio(ChineseRatio,w-splitSize);
      cols[left?1:3].Width=new GridLength(chinese,GridUnitType.Star);
      cols[left?3:1].Width=new GridLength(1-chinese,GridUnitType.Star);
      if(ratioLabel!=null)ratioLabel.Text=only?"中文":(left?"左中文 ":"右中文 ")+Math.Round(chinese*100)+"%";
      if(lockScroll!=null)lockScroll.IsEnabled=!only;
   }
   double ClampRatio(double value,double width){
      double min=Math.Min(.46,246/Math.Max(1,width));
      return Math.Max(Math.Max(.18,min),Math.Max(PageMode?min:Math.Min(.54,392/Math.Max(1,width)),Math.Min(Math.Min(.82,1-min),value)));
   }
   void BeginDivider(){
      if(!Dual||ChineseOnly)return;
      DismissLookup();dragStartLeft=reading.ColumnDefinitions[1].ActualWidth;
      pendingRatio=ChineseRatio;draggingRatio=true;
   }
   void PreviewDivider(double delta){
      if(!draggingRatio)BeginDivider();
      if(!draggingRatio)return;
      double start=reading.ColumnDefinitions[0].ActualWidth,usable=reading.ActualWidth-start-splitSize;
      if(usable<1||double.IsInfinity(delta)||double.IsNaN(delta))return;
      // The Thumb stays still. WPF reports the current displacement from its grip point.
      double left=(dragStartLeft+delta)/usable;
      pendingRatio=ClampRatio(ChineseOnLeft?left:1-left,usable);
      guideShift.X=start+usable*(ChineseOnLeft?pendingRatio:1-pendingRatio)+(splitSize-dragGuide.Width)*.5;
      Reveal(dragGuide,true);
      if(ratioLabel!=null){
         string label=(ChineseOnLeft?"左中文 ":"右中文 ")+Math.Round(pendingRatio*100)+"%";
         if(label!=ratioLabel.Text)ratioLabel.Text=label;
      }
   }
   void FinishDivider(bool cancel){
      Reveal(dragGuide,false);separator.Background=B("#D6DADF");
      if(!draggingRatio)return;
      draggingRatio=false;
      if(!cancel&&Dual&&!ChineseOnly)ChangeRatio(pendingRatio,true);
      else ResizePanels();
   }
   void ChangeRatio(double value,bool persist){
      if(!Dual||double.IsNaN(value)||double.IsInfinity(value))return;
      bool restore=ChineseOnly;ChineseOnly=false;
      ChineseRatio=Math.Round(Math.Min(.82,Math.Max(.18,value)),3);
      if(persist)SaveSplit();
      if(restore)BuildSpreadHeader();ResizePanels();RestorePosition();
   }
   public void SetRatio(double value){ChangeRatio(value,true);}
   public void SwapSides(){
      if(!Dual)return;DismissLookup();ChineseOnly=false;ChineseOnLeft=!ChineseOnLeft;
      SaveSplit();BuildSpreadHeader();ResizePanels();RestorePosition();
   }
   public void FocusChinese(){
      if(!Dual)return;DismissLookup();ChineseOnly=!ChineseOnly;
      BuildSpreadHeader();ResizePanels();RestorePosition();
      Notice(ChineseOnly?"点击中文段落可选中对应原文。按 F8 恢复对照。":"已恢复中英对照。按 F8 专注中文。");
   }
   void SetAside(bool show){
      if(aside==show)return;
      DismissLookup();aside=show;
      if(ChineseOnly)BuildSpreadHeader();
      ResizePanels();RestorePosition();
   }
   public void SwitchReading(bool pages){
      if(!Dual||paragraphs==null)return;
      if(pages&&sheet==null&&!PageTranslating&&pageCard==null){Notice("本页原版译文暂不可用。请先查看段落译文，或重试本页翻译。");return;}
      PageMode=pages;DismissLookup();Reveal(paragraphs,!pages);Reveal(mirrorShell,pages);
      BuildSpreadHeader();ResizePanels();
      if(pages){SizeMirror();MarkMirror(LinkedPart,false);RestorePosition();}
      else if(LinkedPart!=null)ShowLinked(LinkedPart,true);
   }
   void BeginSpread(){
      PageMode=true;ChineseOnly=false;wasText=textMode;lastPageInSpread=P.Page;
      if(textMode){textMode=false;ClearSelection();BuildReader();RenderPage();}
   }
   void EndSpread(){
      HidePageProgress();bookButton=null;bookStrip=null;draggingRatio=false;Reveal(dragGuide,false);CloseThumbnails();ReleaseSheet();ChineseOnly=false;PageMode=true;sheet=null;mirrorGrid=mirrorShell=null;
      mirrorScroll=null;mirrorImage=null;mirrorMarks=null;paragraphs=null;loadingText=null;
      spreadHead.Child=spreadFoot.Child=null;ratioLabel=zoomStatus=null;lockScroll=null;
      translationPane.Child=null;
      if(wasText&&Document!=null){wasText=false;textMode=true;BuildReader();RenderPage();}
   }
   void BuildSpreadHeader(){
      var no=Input(P.Page.ToString(),12.5);no.Background=B(control);no.BorderThickness=new Thickness(0);no.MinHeight=26;no.Height=26;no.Width=P.Pages>99?45:34;
      no.TextAlignment=TextAlignment.Center;no.Padding=new Thickness(2);no.VerticalAlignment=VerticalAlignment.Center;
      no.ToolTip="输入页码，按回车跳转";no.KeyDown+=delegate(object s,KeyEventArgs e){
         if(e.Key!=Key.Enter)return;int n;if(int.TryParse(no.Text,out n)&&n>0&&n<=P.Pages)Jump(n);else no.Text=P.Page.ToString();Keyboard.ClearFocus();e.Handled=true;
      };
      var before=Icon("\uE76B","上一页  ←",()=>Turn(-1),gray,12);before.IsEnabled=P.Page>1;
      var after=Icon("\uE76C","下一页  →",()=>Turn(1),gray,12);after.IsEnabled=P.Page<P.Pages;
      var thumbs=Icon("\uE8FD","页面缩略图",ToggleThumbnails,showThumbnails?accent:gray,14);
      var pager=Group(thumbs,before,no,M(Single("/ "+P.Pages,12.5,gray),4),after);
      zoomStatus=Single(zoom==1?"适宽":Math.Round(zoom*100)+"%",12.5,gray);
      var zooms=Group(Icon("\uE738","缩小",()=>SetZoom(zoom-.15),gray,12),Click(zoomStatus,()=>SetZoom(1),"none","none",4,4),Icon("\uE710","放大",()=>SetZoom(zoom+.15),gray,12));
      ratioLabel=Single("",12.5,teal,true);
      var flip=Btn("左右互换",SwapSides,"link","",7,13);flip.ToolTip="交换原文和译文的位置  F9";
      var big=Btn(ChineseOnly?"恢复对照":"专注中文",FocusChinese,ChineseOnly?"main":"tab","",10,13);big.ToolTip="切换中文单页和双栏  F8";
      var reset=Btn("等宽",()=>SetRatio(.5),"small","",7,13);reset.ToolTip="恢复 50% / 50%";
      var wider=Btn("中文加宽",()=>SetRatio(.68),"small","",7,13);wider.ToolTip="让译文占约三分之二，保留原文供参考";
      lockScroll=new CheckBox{Template=toggleTemplate,Content="同步滚动",IsChecked=syncReading,VerticalAlignment=VerticalAlignment.Center,FontSize=12.5,Foreground=B(gray),Cursor=Cursors.Hand};
      lockScroll.Click+=delegate{syncReading=lockScroll.IsChecked==true;if(syncReading){if(PageMode)RestorePosition();else FollowScroll();}};
      var opts=Group(M(ratioLabel,7),flip,reset,wider,M(big,5),M(lockScroll,8));
      if(ChineseOnly){
         var toggle=Btn(aside?"收起侧栏":"展开侧栏",()=>SetAside(!aside),"outline",aside?"\uE76C":"\uE76B",9,12.5);
         toggle.ToolTip="显示或隐藏精读卡、笔记和 AI 助手";
         ((StackPanel)opts).Children.Add(toggle);
      }
      var view=Btn(PageMode?"段落译文":"原版对照",()=>SwitchReading(!PageMode),"outline","",9,12.5);
      var termsButton=Btn("术语与引擎",()=>TranslationSettings(),"link","",7,12.5);
      bookButton=Btn("翻译全文",OnBookAction,"main","",11,12.5);
      var more=Group(view,M(termsButton,3),M(bookButton,4),
         Btn("双语 PDF",ExportBilingual,"outline","\uE896",9,12.5),Icon("\uE711","返回精读卡",CloseDual));
      var lineGrid=Gr(0,-1,0);lineGrid.Height=50;
      opts.VerticalAlignment=more.VerticalAlignment=VerticalAlignment.Center;
      opts.HorizontalAlignment=HorizontalAlignment.Center;
      var zoomPill=Box(zooms,control,0,16);zoomPill.VerticalAlignment=VerticalAlignment.Center;Col(lineGrid,Group(pager,M(zoomPill,4)),0);Col(lineGrid,opts,1);Col(lineGrid,more,2);
      lineGrid.SizeChanged+=delegate{
        double w=lineGrid.ActualWidth;
        Reveal(wider,w>=760&&!ChineseOnly);Reveal(ratioLabel,w>=1200&&!ChineseOnly);
        Reveal(reset,!ChineseOnly&&w>=1120);Reveal(flip,!ChineseOnly&&w>=884);Reveal(lockScroll,!ChineseOnly&&w>=1020);
        Reveal(zoomPill,w>=(ChineseOnly?770:940));Reveal(termsButton,w>=(ChineseOnly?875:1060));
      };
      var head=Stack();head.Children.Add(M(lineGrid,9));InstallBookProgress(head);spreadHead.Child=head;
   }
   Pdf mirrorPdf;
   int chineseAnchor=-1,firstChinese=-1,countChinese;
   public string SelectedChinese{get;private set;}
   void ReleaseSheet(){
     ResetOverflow();
     if(mirrorPdf!=null)mirrorPdf.Dispose();mirrorPdf=null;
     if(mirrorImage!=null)mirrorImage.Source=null;
     sheet=null;chineseAnchor=-1;ClearMirrorMark();
   }
   void StartSpread(DockPanel section,Grid statusRow,TextBlock progress){
      ReleaseSheet();
      progressY=pageScroll!=null&&pageScroll.ScrollableHeight>0&&P.Page==lastPageInSpread?Clamp01(pageScroll.VerticalOffset/pageScroll.ScrollableHeight):0;
      progressX=pageScroll!=null&&pageScroll.ScrollableWidth>0&&P.Page==lastPageInSpread?Clamp01(pageScroll.HorizontalOffset/pageScroll.ScrollableWidth):0;
      lastPageInSpread=P.Page;
      if(showThumbnails)FollowThumbnail();
      paragraphs=section;var pages=new Grid{Background=B(canvasColor)};mirrorShell=pages;
      var root=new Grid();translationPane.Child=root;root.Children.Add(pages);root.Children.Add(section);
      var surface=new Grid{Background=Brushes.White,ClipToBounds=true,Cursor=Cursors.IBeam};
      mirrorGrid=surface;mirrorImage=new Image{Stretch=Stretch.Fill,SnapsToDevicePixels=true};
      RenderOptions.SetBitmapScalingMode(mirrorImage,BitmapScalingMode.HighQuality);
      mirrorMarks=new Canvas{IsHitTestVisible=false,ClipToBounds=true};
      surface.Children.Add(mirrorImage);surface.Children.Add(mirrorMarks);
      var frame=Box(surface,white,0,1,"#D6D9DF");frame.Margin=new Thickness(14,16,14,16);
      frame.HorizontalAlignment=HorizontalAlignment.Center;
      var pane=Stack();pane.Children.Add(frame);
      overflowPanel=Stack();overflowPanel.HorizontalAlignment=HorizontalAlignment.Center;
      Reveal(overflowPanel,false);pane.Children.Add(overflowPanel);
      var scroll=Scroll(pane,true);scroll.VerticalScrollBarVisibility=ScrollBarVisibility.Visible;mirrorScroll=scroll;
      pages.Children.Add(scroll);
      InstallPageProgress(pages,progress);
      scroll.SizeChanged+=delegate{if(mirrorScroll==scroll)SizeMirror();};
      scroll.ScrollChanged+=delegate(object sender,ScrollChangedEventArgs e){
         if(scroll!=mirrorScroll||e.OriginalSource!=scroll)return;
         TrackScroll(scroll,e);
      };
      scroll.PreviewMouseWheel+=delegate(object s,MouseWheelEventArgs e){
         if(Keyboard.Modifiers==ModifierKeys.Control){SetZoom(zoom+(e.Delta>0?.15:-.15));e.Handled=true;}
      };
      surface.MouseLeftButtonDown+=BeginChineseSelection;
      surface.MouseMove+=DragChinese;surface.MouseLeftButtonUp+=SelectChinese;
      surface.LostMouseCapture+=delegate{chineseAnchor=-1;};
      var context=new ContextMenu();
      var copyItem=new MenuItem{Header="复制译文    Ctrl+C"};copyItem.Click+=delegate{CopyChinese();};context.Items.Add(copyItem);
      var locateItem=new MenuItem{Header="对照原文"};locateItem.Click+=delegate{if(ChineseOnly)FocusChinese();if(LinkedPart!=null)ShowSegment(LinkedPart);};context.Items.Add(locateItem);
      var notesItem=new MenuItem{Header="保存双语笔记"};notesItem.Click+=delegate{SavePair();};context.Items.Add(notesItem);
      surface.ContextMenu=context;
      surface.PreviewMouseRightButtonDown+=delegate(object s,MouseButtonEventArgs e){
        if(!string.IsNullOrEmpty(SelectedChinese))return;
        var block=BlockAt(e.GetPosition(surface));if(block!=null)ChooseBlock(block);
      };
      var copy=Btn("复制译文",CopyChinese,"link","",7,12.5);
      var notes=Btn("存双语笔记",SavePair,"link","",7,12.5);
      var more=Group(Btn("划译",()=>ShowLookup(),"link","",7,12.5),Btn("高亮",Mark,"link","",7,12.5),copy,notes,
         Btn("问 AI",AskSelection,"tab","",7,12.5));
      more.VerticalAlignment=VerticalAlignment.Center;var footer=Gr(-1,0);Col(footer,statusRow,0);Col(footer,more,1);
      spreadFoot.Child=M(footer,17,6);
      Reveal(section,!PageMode);Reveal(pages,PageMode);BuildSpreadHeader();ResizePanels();SizeMirror();
   }
   void SizeMirror(){
      if(zoomStatus!=null)zoomStatus.Text=zoom==1?"适宽":Math.Round(zoom*100)+"%";
      if(!Dual||Document==null||mirrorScroll==null||mirrorGrid==null||Document.Width<=0)return;
      double w=PageWidth(mirrorScroll,translationPane);
      if(overflowPanel!=null)overflowPanel.Width=w;
      mirrorGrid.Width=w;mirrorGrid.Height=Math.Floor(w*Document.Height/Document.Width);
      if(firstChinese>=0)PaintChineseSelection();else MarkMirror(LinkedPart,false);
   }
   void ShowSheet(SheetResult ready){
     mirrorPdf=new Pdf(ready.Bytes);mirrorPdf.Open(0);
     sheet=ready;sheet.Bytes=null;mirrorImage.Source=ready.Print;
     HidePageProgress();BuildOverflow(ready);SizeMirror();RestorePosition();
     // A card or note can select a range before the translated page is laid out.
     var target=LinkedPart;
     if(ChineseOnly&&target!=null)Dispatcher.BeginInvoke(new Action(()=>{
       if(!closed&&sheet==ready&&ChineseOnly&&PageMode&&target==LinkedPart)MarkMirror(target,true);
     }),DispatcherPriority.ContextIdle);
   }
   void CopyChinese(){
      if(!string.IsNullOrWhiteSpace(SelectedChinese)){Copy(SelectedChinese);return;}
      if(LinkedPart==null){Notice("请点击中文段落，或拖选要复制的文字。");return;}
      Copy(LinkedPart.Chinese);
   }
   void SavePair(){
      if(LinkedPart==null){Notice("请先点击要保存的原文或译文段落。");return;}
      SaveSegment(LinkedPart,new Button());
   }
   LayoutBlock BlockAt(Point point){
      if(sheet==null||Document==null||mirrorGrid.ActualWidth<=0||mirrorGrid.ActualHeight<=0)return null;
      var pos=new Point(point.X/mirrorGrid.ActualWidth*Document.Width,point.Y/mirrorGrid.ActualHeight*Document.Height);
      foreach(var b in sheet.Blocks)foreach(var run in b.Runs){
         Rect r=run.Style.Bounds;r.Inflate(2,1.2);if(r.Contains(pos))return b;
      }
      return null;
   }
   void ChooseBlock(LayoutBlock b){
      var q=b.Source;DismissLookup();ShowLinked(q,false);
      SelectRange(q.Start,q.Count);
      if(q.Ranges!=null&&q.Ranges.Count>1){extraRanges=q.Ranges;selection=q.Original;Paint();Selected();}
      if(!ChineseOnly&&syncReading)RevealLine(pageScroll,pageGrid,b.Lines[0].Bounds);
      Notice(ChineseOnly?"已选中中文段落。按 F8 恢复对照，Ctrl+C 复制译文。":"已定位对应原文。拖选可复制部分译文。");
   }
   int ChineseHit(Point p){
      if(mirrorPdf==null||mirrorGrid.ActualWidth<1||mirrorGrid.ActualHeight<1)return -1;
      return mirrorPdf.Hit(p.X/mirrorGrid.ActualWidth,p.Y/mirrorGrid.ActualHeight);
   }
   void BeginChineseSelection(object sender,MouseButtonEventArgs e){
     if(mirrorPdf==null)return;
     Keyboard.ClearFocus();ClearSelection();var pos=e.GetPosition(mirrorGrid);var b=BlockAt(pos);
     if(b!=null)ChooseBlock(b);
     chineseAnchor=ChineseHit(pos);if(chineseAnchor>=0)mirrorGrid.CaptureMouse();e.Handled=true;
   }
   void DragChinese(object s,MouseEventArgs e){
     if(mirrorPdf==null||chineseAnchor<0||e.LeftButton!=MouseButtonState.Pressed)return;
     int h=ChineseHit(e.GetPosition(mirrorGrid));if(h<0||h==chineseAnchor)return;
     SelectChineseRange(Math.Min(h,chineseAnchor),Math.Abs(h-chineseAnchor)+1);
   }
   public void SelectChineseRange(int offset,int count){
     if(mirrorPdf==null||offset<0||count<1)return;
     firstChinese=offset;countChinese=count;
     SelectedChinese=mirrorPdf.Read(firstChinese,countChinese);PaintChineseSelection();if(Tab==2)RefreshPrompt();
   }
   void SelectChinese(object s,MouseButtonEventArgs e){
     if(chineseAnchor<0)return;
     chineseAnchor=-1;mirrorGrid.ReleaseMouseCapture();
     if(firstChinese>=0)Notice("已选 "+countChinese+" 个字符，按 Ctrl+C 复制译文。");
     else if(LinkedPart!=null)SelectedChinese=LinkedPart.Chinese;
     e.Handled=true;
   }
   void PaintChineseSelection(){
      if(mirrorPdf==null||firstChinese<0)return;
      mirrorMarks.Children.Clear();
      foreach(var rect in mirrorPdf.Rects(firstChinese,countChinese))Tint(rect);
   }
   void Tint(Rect area){
      var box=new Border{Background=B("#459EFF"),Opacity=.25,Width=Math.Max(1,mirrorGrid.Width*area.Width),Height=Math.Max(1,mirrorGrid.Height*area.Height)};
      Canvas.SetLeft(box,area.Left*mirrorGrid.Width);Canvas.SetTop(box,area.Top*mirrorGrid.Height);
      mirrorMarks.Children.Add(box);
   }
   void ClearMirrorMark(){
      if(LinkedPart!=null&&segmentViews.ContainsKey(LinkedPart))segmentViews[LinkedPart].Background=B(white);
      if(mirrorMarks!=null)mirrorMarks.Children.Clear();
      firstChinese=-1;countChinese=0;SelectedChinese="";LinkedPart=null;
   }
   void MarkMirror(Passage target,bool reveal){
      if(mirrorMarks==null||mirrorGrid==null||Document==null||sheet==null)return;
      mirrorMarks.Children.Clear();
      if(target==null)return;
      var block=sheet.Blocks.FirstOrDefault(b=>b.Source==target);if(block==null){if(reveal&&PageMode&&overflowLinks.ContainsKey(target))ShowOverflow(target);return;}
      foreach(var run in block.Runs){
         var r=run.Style.Bounds;
         Tint(new Rect(r.X/Document.Width,r.Y/Document.Height,r.Width/Document.Width,r.Height/Document.Height));
      }
      if(reveal&&PageMode)RevealLine(mirrorScroll,mirrorGrid,block.Lines[0].Bounds);
   }
   void RevealLine(ScrollViewer view,Grid surface,Rect rect){
      if(view==null||surface==null||Document==null||double.IsNaN(surface.Height))return;
      double top=rect.Y/Document.Height*surface.Height+16,x=rect.X/Document.Width*surface.Width+14;
      if(top<view.VerticalOffset||top+15>view.VerticalOffset+view.ViewportHeight)
         view.ScrollToVerticalOffset(Math.Max(0,top-view.ViewportHeight*.22));
      if(x<view.HorizontalOffset||x>view.HorizontalOffset+view.ViewportWidth)
         view.ScrollToHorizontalOffset(Math.Max(0,x-30));
   }
   static double Clamp01(double x){return Math.Max(0,Math.Min(1,x));}
   static void MoveScroll(ScrollViewer v,double y,double x){
      if(v==null||!v.IsVisible)return;
      double top=y*v.ScrollableHeight,across=x*v.ScrollableWidth;
      if(Math.Abs(v.VerticalOffset-top)>.9)v.ScrollToVerticalOffset(top);
      if(Math.Abs(v.HorizontalOffset-across)>.9)v.ScrollToHorizontalOffset(across);
   }
   void RestorePosition(){
      if(!Dual||!PageMode||restoring)return;
      restoring=true;
      Dispatcher.BeginInvoke(new Action(()=>{
        restoring=false;
        if(!Dual||!PageMode||closed)return;
        MoveScroll(mirrorScroll,progressY,progressX);
        if(syncReading&&!ChineseOnly)MoveScroll(pageScroll,progressY,progressX);
      }),DispatcherPriority.Loaded);
   }
   void TrackScroll(ScrollViewer source,ScrollChangedEventArgs e){
      if(!Dual||!PageMode||mirrorScroll==null||e.OriginalSource!=source)return;
      if(source==pageScroll&&(ChineseOnly||!syncReading))return;
      if(Math.Abs(e.ExtentHeightChange)+Math.Abs(e.ViewportHeightChange)+Math.Abs(e.ExtentWidthChange)+Math.Abs(e.ViewportWidthChange)>.01){
        RestorePosition();return;
      }
      if(restoring)return;
      // Ignore the rounded echo of our last scroll request. On a short pane
      // a single rounded pixel can otherwise move the long pane by many lines.
      bool vertical=source.ScrollableHeight>.5&&Math.Abs(e.VerticalChange)>.01&&Math.Abs(source.VerticalOffset-progressY*source.ScrollableHeight)>.9;
      bool horizontal=source.ScrollableWidth>.5&&Math.Abs(e.HorizontalChange)>.01&&Math.Abs(source.HorizontalOffset-progressX*source.ScrollableWidth)>.9;
      if(!vertical&&!horizontal)return;
      if(vertical)progressY=Clamp01(source.VerticalOffset/source.ScrollableHeight);
      if(horizontal)progressX=Clamp01(source.HorizontalOffset/source.ScrollableWidth);
      if(syncReading&&!ChineseOnly)MoveScroll(source==pageScroll?mirrorScroll:pageScroll,progressY,progressX);
   }
 }
}
