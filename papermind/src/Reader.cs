using System;
using System.Linq;
using System.IO;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Controls;
using System.Collections.Generic;
using UI=System.Windows.FrameworkElement;
namespace PaperMind{
 public partial class Reader{
  public Pdf Document;
  public string selection="";
  List<int[]> extraRanges;
  int start=-1,length,anchor=-1;double zoom=1;bool textMode;
  StackPanel paperPane=Stack();ScrollViewer pageScroll;
  Border pageFrame=Box(null);Grid pageGrid=new Grid();Image img=new Image{Stretch=Stretch.Fill};
  Canvas highlights=new Canvas{IsHitTestVisible=false,ClipToBounds=true};
  TextBlock position=Single("",12,muted),zoomLabel=T("",12,gray),selectionInfo=Single("",12,gray);
  TextBox pageNo=Input("1",12.5),raw;
  Button back,next;bool bound;
  void Release(){if(Document!=null){Document.Dispose();Document=null;}img.Source=null;raw=null;}
  public void Open(Paper p,int target=0){
   CloseDual();bool different=P!=p;
   if(different){CancelAI();ResetSession();Tab=0;textMode=false;zoom=1;}
   ClearSelection();Release();P=p;Store.Data.Current=p==null?"":p.Id;
   Navigate(0);
   if(P==null){
      var blank=Stack();blank.HorizontalAlignment=HorizontalAlignment.Center;blank.VerticalAlignment=VerticalAlignment.Center;
      Add(blank,T("添加第一篇文献",21,ink,true),0,12);Add(blank,T("把 PDF 拖到此窗口，或点击下方按钮。",14,gray),0,18);
      Add(blank,Btn("导入 PDF",Choose,"main","\uE710"));mid.Child=blank;right.Child=null;RefreshList();Touch();return;
   }
   try{
     Store.Ensure(P);Document=new Pdf(P.Bytes());if(target>0)P.Page=Math.Min(P.Pages,target);
     BuildReader();RenderPage();Notice(P.Demo?"正在阅读摘要导读。双击英文单词或拖选英文句子，按 Ctrl+T 翻译。":"双击英文单词或拖选英文，按 Ctrl+T 可手动翻译，Esc 收起译文。");
   }catch(Exception e){
     Release();var err=Stack();err.VerticalAlignment=VerticalAlignment.Center;err.MaxWidth=430;
     Add(err,T("原文暂时无法打开",18,ink,true),0,10);Add(err,T(e.GetBaseException().Message,14,gray),0,15);
     Add(err,T(P.FilePath,12,muted),0,18);Add(err,Btn("重新导入 PDF",Choose,"outline","\uE8E5"));mid.Child=M(err,24);Notice("仍可查看和导出已保存的卡片与笔记。",true);
   }
   ReadTouch();RefreshList();Panels();Touch();
  }
  void BuildReader(){
   mid.Child=null;pageFrame.Child=null;pageGrid.Children.Clear();paperPane=new StackPanel();
   pageGrid=new Grid{Background=Brushes.White,Cursor=Cursors.IBeam,ClipToBounds=true};
   pageGrid.Children.Add(img);pageGrid.Children.Add(highlights);RenderOptions.SetBitmapScalingMode(img,BitmapScalingMode.HighQuality);
   pageGrid.MouseLeftButtonDown+=StartDrag;pageGrid.MouseMove+=Dragging;pageGrid.MouseLeftButtonUp+=FinishDrag;
   pageGrid.LostMouseCapture+=delegate{anchor=-1;};
   pageFrame=Box(pageGrid,white,0,1,"#D6D9DF");pageFrame.HorizontalAlignment=HorizontalAlignment.Center;
   pageFrame.Margin=new Thickness(14,16,14,16);
   img.SnapsToDevicePixels=true;
   var layout=new DockPanel();mid.Child=layout;
   var tools=Gr(0,-1,0);tools.Height=49;var left=Stack(true);
   left.Children.Add(Icon("\uE700","显示或隐藏文献库",()=>{if(Dual){CloseDual();wide=true;}else wide=!wide;ResizePanels();}));
   pageNo=Input(P.Page.ToString(),12.5);pageNo.Background=B(control);pageNo.BorderThickness=new Thickness(0);pageNo.Width=P.Pages>99?47:35;pageNo.MinHeight=25;pageNo.Height=26;pageNo.Padding=new Thickness(2);pageNo.TextAlignment=TextAlignment.Center;pageNo.VerticalAlignment=VerticalAlignment.Center;
   pageNo.ToolTip="输入页码，按回车跳转";pageNo.KeyDown+=delegate(object s,KeyEventArgs e){if(e.Key==Key.Enter){int n;if(int.TryParse(pageNo.Text,out n)&&n>0&&n<=P.Pages)Jump(n);else pageNo.Text=P.Page.ToString();Keyboard.ClearFocus();e.Handled=true;}};
   back=Icon("\uE76B","上一页  ←",()=>Turn(-1),gray,12);next=Icon("\uE76C","下一页  →",()=>Turn(1),gray,12);
   position=Single("/ "+P.Pages,12.5,gray);left.Children.Add(back);left.Children.Add(pageNo);left.Children.Add(M(position,5));left.Children.Add(next);Col(tools,left,0);
   zoomLabel=Single("适宽",12.5,gray);var fit=Click(zoomLabel,()=>SetZoom(1),"none","none",4,4);fit.ToolTip="恢复适应宽度";
   var zoomButtons=Group(Icon("\uE738","缩小",()=>SetZoom(zoom-.15),gray,12),fit,Icon("\uE710","放大",()=>SetZoom(zoom+.15),gray,12));
   var zoomBar=Box(zoomButtons,control,0,16);zoomBar.HorizontalAlignment=HorizontalAlignment.Center;zoomBar.VerticalAlignment=VerticalAlignment.Center;Col(tools,zoomBar,1);
   var mode=Btn(textMode?"版面":"文字",()=>{textMode=!textMode;ClearSelection();BuildReader();RenderPage();},"small","",5,12.5);
   bookmarkButton=Icon("\uE8A4","添加页书签  Ctrl+B",Bookmark);
   Col(tools,Group(bookmarkButton,Icon("\uE721","文内查找  Ctrl+F",()=>Search(false)),mode,Icon("\uE8A0","显示或隐藏精读面板",()=>SetAside(!aside))),2);
   tools.SizeChanged+=delegate{zoomBar.Visibility=tools.ActualWidth<405?Visibility.Collapsed:Visibility.Visible;};
   originalBar=Edge(M(tools,8),0,0,0,1);At(layout,originalBar);
   var action=Gr(0,-1,0);action.Height=46;selectionInfo=Single("",12,muted);Col(action,CreateAuto(),0);Col(action,M(selectionInfo,10),1);
   var translate=Btn("翻译",()=>ShowLookup(),"tab","",7,12.5);translate.Padding=new Thickness(9,4,9,4);translate.ToolTip="翻译选中的英文  Ctrl+T";
   var marks=Group(translate,Icon("\uE8C8","复制选中文字  Ctrl+C",()=>WithText(Copy)),Btn("高亮",Mark,"link","\uE7E6",6,12.5),Btn("笔记",()=>EditNote(null),"link","\uE70B",6,12.5),Btn("问 AI",AskSelection,"tab","",6,12.5));
   marks.VerticalAlignment=VerticalAlignment.Center;Col(action,marks,2);originalActions=Edge(M(action,10),0,1);At(layout,originalActions,Dock.Bottom);
   pageScroll=Scroll(paperPane,true);layout.Children.Add(pageScroll);
   pageScroll.SizeChanged+=delegate{Fit();};pageScroll.ScrollChanged+=delegate(object o,ScrollChangedEventArgs e){if(o!=pageScroll)return;if(Dual&&PageMode)TrackScroll(pageScroll,e);else if(Math.Abs(e.VerticalChange)>.1)FollowScroll();};
   pageScroll.PreviewMouseWheel+=delegate(object sender,MouseWheelEventArgs e){if(Keyboard.Modifiers==ModifierKeys.Control){SetZoom(zoom+(e.Delta>0?.15:-.15));e.Handled=true;}};
   if(textMode){
     raw=Input("",16,true);raw.IsReadOnly=true;raw.Padding=new Thickness(23);raw.VerticalScrollBarVisibility=ScrollBarVisibility.Disabled;
     raw.VerticalAlignment=VerticalAlignment.Top;raw.HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled;raw.Margin=new Thickness(15);raw.SelectionChanged+=delegate{
      if(bound||raw==null)return;selection=raw.SelectedText;start=raw.SelectionLength>0?raw.SelectionStart:-1;length=raw.SelectionLength;Selected();FromSource(start);ScheduleLookup(TextPoint());
     };paperPane.Children.Add(raw);
   }else{raw=null;paperPane.Children.Add(pageFrame);}
   Fit();
  }
  public void SetZoom(double factor){
    DismissLookup();zoom=Math.Max(.65,Math.Min(2.65,Math.Round(factor,2)));Fit();SizeMirror();
    if(!textMode&&Document!=null)try{img.Source=Document.Render(Pixels());}catch(Exception e){Notice(e.Message,true);}
  }
  int Pixels(){return (int)Math.Max(1350,(double.IsNaN(pageGrid.Width)?760:pageGrid.Width)*2.0);}
  // Auto scrollbars reduce ViewportWidth when they appear. Measure the outside once
  // and reserve the same gutter on every pass, including the one without a scrollbar.
  double PageWidth(ScrollViewer view,FrameworkElement parent){
    view.HorizontalScrollBarVisibility=zoom>1?ScrollBarVisibility.Auto:ScrollBarVisibility.Disabled;
    double available=view.ActualWidth>1?view.ActualWidth:Math.Max(250,parent.ActualWidth);
    double w=Math.Floor(Math.Max(100,available-SystemParameters.VerticalScrollBarWidth-33));
    return Math.Floor(w*zoom);
  }
  void Fit(){
    if(Document==null||Document.Width<=0||pageScroll==null)return;
    double w=PageWidth(pageScroll,mid);
    zoomLabel.Text=zoom==1?"适宽":Math.Round(zoom*100)+"%";
    if(textMode){if(raw!=null){raw.Width=Math.Floor(w/zoom);raw.FontSize=16*zoom;}return;}
    pageGrid.Width=w;pageGrid.Height=Math.Floor(w*Document.Height/Document.Width);
    Paint();
  }
  public void RenderPage(){
   if(Document==null)return;Document.Open(P.Page-1);Document.Layer=P.ScanAt(P.Page);pageNo.Text=P.Page.ToString();
   back.IsEnabled=P.Page>1;next.IsEnabled=P.Page<P.Pages;
   if(textMode&&raw!=null){bound=true;raw.Text=P.PageText(P.Page);raw.MinHeight=Math.Max(320,Math.Min(750,mid.ActualHeight-150));bound=false;}
   Fit();if(!textMode)img.Source=Document.Render(Pixels());
   UpdateBookmark();Selected();pageScroll.ScrollToTop();pageScroll.ScrollToLeftEnd();
  }
  public void Turn(int by){if(P==null)return;Jump(P.Page+by);}
  public void Jump(int n,int at=-1,int count=0){
   if(P==null||n<1||n>P.Pages||Document==null)return;
   int previous=P.Page;
   try{
     ClearSelection();P.Page=n;RenderPage();ReadTouch();RefreshList();Touch();
     if(Dual&&previous!=n)RenderDual();
     if(Tab==2)RefreshPrompt();
     if(at>=0&&count>0)SelectRange(at,count,true);
   }catch(Exception e){P.Page=previous;Notice(e.GetBaseException().Message,true);try{RenderPage();}catch{}}
  }
  int Hit(MouseEventArgs e){
    if(Document==null)return -1;var pt=e.GetPosition(pageGrid);return Document.Hit(pt.X/pageGrid.ActualWidth,pt.Y/pageGrid.ActualHeight);
  }
  static bool WordChar(char c){return char.IsLetterOrDigit(c)||c=='-'||c=='\''||c=='\u2019';}
  void StartDrag(object o,MouseButtonEventArgs e){
    Keyboard.ClearFocus();ClearSelection();anchor=Hit(e);if(anchor<0)return;
    if(e.ClickCount>=2){
      int pt=anchor;anchor=-1;string words=Document.Read();if(pt>=words.Length)return;
      int begin=pt,end=pt;
      while(begin>0&&WordChar(words[begin-1]))begin--;while(end<words.Length&&WordChar(words[end]))end++;
      if(end>begin){SelectRange(begin,end-begin);ScheduleLookup(e.GetPosition(Frame));}
      e.Handled=true;return;
    }
    pageGrid.CaptureMouse();SelectRange(anchor,1);e.Handled=true;
  }
  void Dragging(object o,MouseEventArgs e){
    if(anchor<0||e.LeftButton!=MouseButtonState.Pressed)return;int h=Hit(e);if(h<0)return;
    var first=Math.Min(h,anchor);int n=Math.Abs(h-anchor)+1;if(start!=first||n!=length)SelectRange(first,n);
  }
  void FinishDrag(object o,MouseButtonEventArgs e){
    if(anchor<0)return;Dragging(o,e);anchor=-1;pageGrid.ReleaseMouseCapture();Selected();if(length>1)ScheduleLookup(e.GetPosition(Frame));
    else if(Dual&&syncReading&&LinkedPart!=null){
      var part=LinkedPart;if(part.Ranges!=null?part.Ranges.Any(a=>start>=a[0]&&start<a[0]+a[1]):(start>=part.Start&&start<part.Start+part.Count)){
       SelectRange(part.Start,part.Count);if(part.Ranges!=null&&part.Ranges.Count>1){extraRanges=part.Ranges;selection=part.Original;Paint();Selected();}
      }
    }
  }
  public void SelectRange(int first,int count,bool focus=false){
    if(Document==null||first<0||count<1)return;
    extraRanges=null;start=first;length=count;selection=Document.Read(first,count);
    if(raw!=null&&raw.Text.Length>=first){bound=true;raw.Select(first,Math.Min(count,raw.Text.Length-first));bound=false;if(focus){raw.Focus();pageScroll.ScrollToVerticalOffset(Math.Max(0,raw.GetRectFromCharacterIndex(first).Top-65));}}
    Paint();Selected();if(focus||count==1||anchor<0)FromSource(first);
    if(focus&&!textMode){
      var parts=Document.Rects(start,length);if(parts.Count>0){double top=parts[0].Top;
      pageScroll.Dispatcher.BeginInvoke(new Action(()=>{if(pageScroll!=null&&pageGrid!=null){pageScroll.ScrollToVerticalOffset(Math.Max(0,top*pageGrid.Height-120));pageScroll.ScrollToHorizontalOffset(Math.Max(0,parts[0].Left*pageGrid.Width-100));}}),System.Windows.Threading.DispatcherPriority.Loaded);}
    }
  }
  public void ClearSelection(){
    DismissLookup();ClearMirrorMark();extraRanges=null;start=-1;length=0;selection="";if(raw!=null){bound=true;raw.Select(0,0);bound=false;}Paint();Selected();
  }
  void Selected(){
    if(P==null)return;string s=Shelf.Clean(selection);
    selectionInfo.Text=s.Length>0?"已选 "+s.Length+" 字":string.IsNullOrWhiteSpace(P.PageText(P.Page))?"点击双语阅读识别英文扫描页":"拖选原文以标注";
    selectionInfo.ToolTip=s.Length>0?Shelf.Clip(s,260):"支持文字层 PDF。无文字层的英文扫描页可进入双语阅读做本机 OCR。";
    if(Tab==2)RefreshPrompt();
  }
  void DrawRects(int i,int n,string color,double alpha){
    if(i<0||n<1||Document==null)return;
    foreach(var area in Document.Rects(i,n)){
     var b=Box(null,color,0,1);b.Opacity=alpha;b.Width=Math.Max(2,area.Width*pageGrid.Width);b.Height=Math.Max(4,area.Height*pageGrid.Height+2);
     Canvas.SetLeft(b,area.Left*pageGrid.Width);Canvas.SetTop(b,area.Top*pageGrid.Height-1);highlights.Children.Add(b);
    }
  }
  void Paint(){
    highlights.Children.Clear();if(Document==null||P==null||Document.Index!=P.Page-1||textMode||double.IsNaN(pageGrid.Width))return;
    foreach(var n in P.Notes.Where(n=>n.Page==P.Page)){DrawRects(n.Start,n.Count,"#FFD43B",.42);if(n.Ranges!=null)foreach(var range in n.Ranges.Skip(1))DrawRects(range[0],range[1],"#FFD43B",.42);}
    if(extraRanges!=null)foreach(var range in extraRanges.Skip(1))DrawRects(range[0],range[1],"#459EFF",.29);
    DrawRects(start,length,"#459EFF",.29);
  }
  void WithText(Action<string> fn){if(string.IsNullOrWhiteSpace(selection)){Notice("请先在 PDF 页面上拖选一段文字。也可以切换到“文字”视图。",true);return;}fn(selection);}
  public void Mark(){WithText(s=>{
    if(P.Notes.Any(n=>n.Page==P.Page&&n.Start==start&&n.Count==length)){ShowTab(1);Notice("这段内容已经标过了。");return;}
    P.Notes.Insert(0,new Note{Quote=selection,Page=P.Page,Start=start,Count=length,Ranges=extraRanges});AfterNote();
  });}
  void AfterNote(){
    ClearSelection();RefreshList();ShowTab(1);UpdateBookmark();if(Save())Notice("笔记已保存在本机，原 PDF 保持不变。");
  }
 }
}
