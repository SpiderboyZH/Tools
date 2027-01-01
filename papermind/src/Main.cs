using System;
using System.IO;
using System.Text;
using System.Linq;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using System.Reflection;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Markup;
using System.Windows.Input;
using Microsoft.Win32;
using UI=System.Windows.FrameworkElement;
[assembly:AssemblyTitle("PaperMind 文献精读")]
[assembly:AssemblyProduct("PaperMind")]
[assembly:AssemblyDescription("本地文献管理、PDF 阅读、双语翻译、精读与对比")]
[assembly:AssemblyVersion("4.2.1.0")]
[assembly:AssemblyFileVersion("4.2.1.0")]
namespace PaperMind {
 public class Program {
  [STAThread]public static void Main(){
   try{
    Velopack.VelopackApp.Build().SetAutoApplyOnStartup(false).Run();
    System.Net.ServicePointManager.SecurityProtocol=(System.Net.SecurityProtocolType)0;
    bool first;
    using(var activate=new EventWaitHandle(false,EventResetMode.AutoReset,@"Local\PaperMind.Reader.52BED6.show",out first)){
     if(!first){
       activate.Set();
       EventWaitHandle running;
       if(EventWaitHandle.TryOpenExisting(@"Local\PaperMind.Reader.4.2.1.active",out running))running.Dispose();
       else MessageBox.Show("旧版 PaperMind 仍在运行。请先保存并关闭原窗口，再打开 4.2.1。","PaperMind 4.2.1",MessageBoxButton.OK,MessageBoxImage.Information);
       return;
     }
     using(var edition=new EventWaitHandle(false,EventResetMode.ManualReset,@"Local\PaperMind.Reader.4.2.1.active")){
     RenderOptions.ProcessRenderMode=RenderMode.SoftwareOnly;
     var app=new Application();var win=new Reader(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"PaperMind"));win.EnterDesktop();
     var tick=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(300)};
     tick.Tick+=delegate{if(activate.WaitOne(0)){if(win.WindowState==WindowState.Minimized)win.WindowState=WindowState.Normal;win.Activate();}};
     tick.Start();app.Run(win);tick.Stop();
     }
    }
   }catch(Exception e){MessageBox.Show(e.GetBaseException().Message,"PaperMind",MessageBoxButton.OK,MessageBoxImage.Error);}
  }
 }
 public partial class Reader:Window{
  const string ink="#1D1D1F",gray="#50545C",muted="#6B707B",line="#E3E5E9",white="#FFFFFF",bg="#F5F5F7",accent="#0066CC",pale="#E6F1FF",teal="#147556",mint="#E4F6EE",amber="#945016";
  const string ns=" xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' ";
  static Dictionary<string,Brush> brushes=new Dictionary<string,Brush>();
  static Brush B(string code){
    if(code=="none")return Brushes.Transparent;
    if(!brushes.ContainsKey(code)){var b=(SolidColorBrush)new BrushConverter().ConvertFromString(code);b.Freeze();brushes[code]=b;}return brushes[code];
  }
  static TextBlock T(string s,double n=14,string color=ink,bool bold=false){
    return new TextBlock{Text=s,FontSize=n,Foreground=B(color),FontWeight=bold?FontWeights.SemiBold:FontWeights.Normal,TextWrapping=TextWrapping.Wrap,VerticalAlignment=VerticalAlignment.Center,LineHeight=Math.Round(n*1.57)};
  }
  static TextBlock Single(string s,double n=14,string c=ink,bool bold=false){
   var t=T(s,n,c,bold);t.TextWrapping=TextWrapping.NoWrap;t.TextTrimming=TextTrimming.CharacterEllipsis;return t;
  }
  static StackPanel Stack(bool row=false){return new StackPanel{Orientation=row?Orientation.Horizontal:Orientation.Vertical};}
  static Grid Gr(params double[] widths){
    var g=new Grid();foreach(double w in widths)g.ColumnDefinitions.Add(new ColumnDefinition{Width=w<0?new GridLength(-w,GridUnitType.Star):w==0?GridLength.Auto:new GridLength(w)});return g;
  }
  static void Col(Grid g,UI e,int c){Grid.SetColumn(e,c);g.Children.Add(e);}
  static void Add(Panel p,UI e,double top=0,double bottom=0){e.Margin=new Thickness(e.Margin.Left,top,e.Margin.Right,bottom);p.Children.Add(e);}
  static UI Pair(UI left,UI right){var grid=Gr(-1,0);Col(grid,left,0);Col(grid,right,1);return grid;}
  static UI Group(params UI[] items){var s=Stack(true);foreach(var i in items)s.Children.Add(i);return s;}
  static TView M<TView>(TView el,double x,double y=0) where TView:UI{el.Margin=new Thickness(x,y,x,y);return el;}
  static Border Box(UI child,string color=white,double pad=0,double radius=0,string edge="none"){
    return new Border{Child=child,Background=B(color),Padding=new Thickness(pad),CornerRadius=new CornerRadius(radius),BorderBrush=B(edge),BorderThickness=new Thickness(edge=="none"?0:1)};
  }
  static Border Edge(UI el,double l=0,double t=0,double r=0,double b=0,string color=white){
    var edge=Box(el,color,0,0,line);edge.BorderThickness=new Thickness(l,t,r,b);return edge;
  }
  static Border Badge(string label,string c=accent,string color=pale){
    var b=Box(T(label,11.5,c,true),color,0,6);b.Padding=new Thickness(7,2,7,2);b.VerticalAlignment=VerticalAlignment.Center;b.HorizontalAlignment=HorizontalAlignment.Left;return b;
  }
  static ScrollViewer Scroll(UI v,bool hor=false){return new ScrollViewer{Content=v,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=hor?ScrollBarVisibility.Auto:ScrollBarVisibility.Disabled,CanContentScroll=false,PanningMode=PanningMode.Both};}
  static void At(DockPanel parent,UI child,Dock pos=Dock.Top){DockPanel.SetDock(child,pos);parent.Children.Add(child);}
  static TextBox Input(string text="",double size=14,bool multi=false){
   return new TextBox{Template=fieldTemplate,Text=text??"",Padding=new Thickness(9,6,9,6),FontSize=size,Background=B(white),Foreground=B(ink),BorderBrush=B("#D8DADF"),BorderThickness=new Thickness(1),VerticalContentAlignment=multi?VerticalAlignment.Top:VerticalAlignment.Center,VerticalScrollBarVisibility=multi?ScrollBarVisibility.Auto:ScrollBarVisibility.Hidden,MinHeight=multi?90:33,AcceptsReturn=multi,TextWrapping=multi?TextWrapping.Wrap:TextWrapping.NoWrap,CaretBrush=B(accent),SelectionBrush=B("#83BFFF")};
  }
  static UI Hint(TextBox input,string label){
    var g=new Grid();g.Children.Add(input);var hint=T(label,13,muted);hint.Margin=new Thickness(12,input.AcceptsReturn?7:0,8,0);hint.IsHitTestVisible=false;hint.VerticalAlignment=input.AcceptsReturn?VerticalAlignment.Top:VerticalAlignment.Center;g.Children.Add(hint);
    Action show=()=>hint.Visibility=string.IsNullOrEmpty(input.Text)?Visibility.Visible:Visibility.Collapsed;
    input.TextChanged+=delegate{show();};show();System.Windows.Automation.AutomationProperties.SetName(input,label);return g;
  }
  Button Click(UI content,Action fn,string fill="none",string edge="none",double pad=9,double dy=5,bool left=false){
    var b=new Button{Template=buttonTemplate,Content=content,Cursor=Cursors.Hand,Background=B(fill),BorderBrush=B(edge),BorderThickness=new Thickness(1),Padding=new Thickness(pad,dy,pad,dy),HorizontalContentAlignment=left?HorizontalAlignment.Stretch:HorizontalAlignment.Center};
    b.Click+=delegate{try{fn();}catch(Exception e){Notice(e.GetBaseException().Message,true);}};return b;
  }
  Button Btn(string name,Action fn,string style="",string glyph="",double pad=10,double size=13.5){
   string c=style=="main"?white:style=="tab"||style=="link"?accent:style=="bad"?"#B1443E":style=="outline"?ink:gray;
   var label=Stack(true);if(glyph!=""){var icon=Symbol(glyph,14,c);icon.Margin=new Thickness(0,0,7,0);label.Children.Add(icon);}
   label.Children.Add(Single(name,size,c,style=="main"||style=="tab"||style=="link"));
   var btn=Click(label,fn,style=="main"?blue:style=="tab"?pale:style=="outline"?control:"none","none",pad,style=="link"||style=="small"?2:6);
   if(style=="main"||style=="tab"||style=="outline")btn.Template=capsuleTemplate;
   btn.Tag=name;System.Windows.Automation.AutomationProperties.SetName(btn,name);return btn;
  }
  new Button Icon(string glyph,string tip,Action fn,string color=gray,double n=15){
   var btn=Click(Symbol(glyph,n,color),fn,"none","none",7,7);btn.ToolTip=tip;btn.Tag=tip;System.Windows.Automation.AutomationProperties.SetName(btn,tip);return btn;
  }
  public Shelf Store; public Paper P;
  public Grid Frame=new Grid();DockPanel main=new DockPanel();
  StackPanel nav=Stack(true),list=Stack(),filters=Stack(true);
  TextBlock engineHint=T("本地文献库",12,gray),status=Single("",12.5,gray),total=T("",12.5,gray);
  Border body=Box(null,bg);Grid reading=Gr(228,-1,0,0,333);Border mid=Box(null,canvasColor),right=Edge(null,1);
  TextBox query=Input("",13);
  public int Mode,Tab;int filter;bool busy,closed,wide=true,aside=true;public bool Importing{get{return busy;}}
  UI shade;Action leave;bool savePending;
  DispatcherTimer saving=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(450)};
  readonly System.Net.Http.HttpMessageHandler cloudTransport;
  public Reader(string root,System.Net.Http.HttpMessageHandler transport=null){
   cloudTransport=transport;
   Thread.CurrentThread.CurrentCulture=CultureInfo.InvariantCulture;
   Title="PaperMind 4.2.1   ·   文献阅读与管理";FontFamily=new FontFamily("Segoe UI Variable Text, Segoe UI, Microsoft YaHei UI, Microsoft YaHei");FontSize=14;
   InstallControls();base.Icon=AppIcon;UseLayoutRounding=true;SnapsToDevicePixels=true;Background=B(bg);Frame.Background=B(bg);Foreground=B(ink);
   TextOptions.SetTextFormattingMode(this,TextFormattingMode.Display);
   var area=SystemParameters.WorkArea;Width=Math.Min(area.Width*.96,1480);Height=Math.Min(area.Height*.94,960);
   MinWidth=Math.Min(area.Width,890);MinHeight=Math.Min(area.Height,550);WindowStartupLocation=WindowStartupLocation.CenterScreen;
   if(area.Width<1350||area.Height<830)WindowState=WindowState.Maximized;
   Store=new Shelf(root);P=Store.Data.Papers.FirstOrDefault(p=>p.Id==Store.Data.Current)??Store.Data.Papers.FirstOrDefault();
   Content=Frame;Frame.Children.Add(main);InitLookup();LanguageInit();Build();Open(P);initialOpen=false;
   Frame.SizeChanged+=delegate{RefreshEngineLabel();ResizePanels();if((Frame.ActualWidth<1080)!=compactNav)ShowNav();};
   saving.Tick+=delegate{Save();};
   Closing+=delegate(object s,System.ComponentModel.CancelEventArgs e){
      if(busy){e.Cancel=true;Notice("正在处理文献，请等待操作完成。",true);return;}
      if(shade!=null&&leave!=null){e.Cancel=true;Notice("请先完成编辑或取消。");return;}
      if(savePending&&!Save())e.Cancel=MessageBox.Show(this,"保存失败。仍要退出并放弃未保存的更改吗？","PaperMind",MessageBoxButton.YesNo,MessageBoxImage.Warning)!=MessageBoxResult.Yes;
   };
   Closed+=delegate{closed=true;saving.Stop();CancelAI();Release();};
   AllowDrop=true;PreviewDragOver+=delegate(object s,DragEventArgs e){e.Effects=!busy&&shade==null&&e.Data.GetDataPresent(DataFormats.FileDrop)?DragDropEffects.Copy:DragDropEffects.None;e.Handled=true;};
   PreviewDrop+=delegate(object s,DragEventArgs e){if(!busy&&shade==null&&e.Data.GetDataPresent(DataFormats.FileDrop))ImportFiles((string[])e.Data.GetData(DataFormats.FileDrop));e.Handled=true;};
   PreviewKeyDown+=Keys;
  }
  public void Notice(string text,bool error=false){status.Text=text;status.ToolTip=text;status.Foreground=B(error?amber:gray);}
  void Touch(){savePending=true;saving.Stop();saving.Start();}
  public bool Save(){
   saving.Stop();try{Store.Save();savePending=false;return true;}catch(Exception e){savePending=true;Notice("保存失败，请先导出笔记。"+e.Message,true);return false;}
  }
  TextBlock engineButtonLabel;
  void Build(){
    var header=Gr(0,-1,0);
    var brand=Group(BrandMark(),M(T("PaperMind",20,ink,true),10));
    Col(header,M(brand,17),0);
    var tray=SegmentTray(nav,true);tray.HorizontalAlignment=HorizontalAlignment.Center;
    Col(header,tray,1);
    engineButtonLabel=Single("AI 翻译",12.8,gray,true);
    engineButton=Click(Group(engineButtonLabel,M(Symbol("\uE70D",10,gray),5)),EngineMenu,"none","none",6,6);
    engineButton.Tag="AI 翻译";
    System.Windows.Automation.AutomationProperties.SetName(engineButton,"AI 翻译接口");
    RefreshEngineLabel();
    var exp=Icon("\uE74E","导出",Export,gray,18);exp.ToolTip="导出笔记和文献资料   Ctrl+S";
    var acts=Group(engineButton,Icon("\uE897","使用说明与快捷键",Help,gray,17),exp,M(Btn("导入 PDF",Choose,"main","\uE710",14,13),7));
    acts.VerticalAlignment=VerticalAlignment.Center;Col(header,M(acts,10),2);header.Height=65;
    var bar=Edge(header,0,0,0,1);
    bar.Background=Wash("#FFFFFF","#F9FAFC");At(main,bar);
    var foot=Gr(-1,0);Col(foot,status,0);Col(foot,Group(UpdateLink(),Symbol("\uE83D",12,teal),M(engineHint,6)),1);foot.Height=28;
    At(main,Edge(M(foot,17),0,1,0,0,secondary),Dock.Bottom);main.Children.Add(body);
    var side=new DockPanel();var top=Stack();
    Add(top,Pair(T("文献库",19,ink,true),total),15,11);
    Add(top,SearchField(query,"搜索文献"),0,10);Add(top,SegmentTray(filters),0,11);filters.HorizontalAlignment=HorizontalAlignment.Center;
    query.TextChanged+=delegate{RefreshList();};
    At(side,M(top,13));var bottom=Stack();
    Add(bottom,Pair(Btn("全文检索",()=>Search(true),"link","\uE721",6,12.8),Icon("\uE74D","移出当前文献",Remove,muted,14)),10,10);
    At(side,Edge(M(bottom,12),0,1,0,0,railColor),Dock.Bottom);
    side.Children.Add(Scroll(M(list,9)));Col(reading,Edge(side,0,0,1,0,railColor),0);Col(reading,mid,1);
    translationPane=Edge(null,1);Col(reading,translationPane,3);Col(reading,right,4);SetupSpread();
    ResizePanels();
  }
  void ResizePanels(){
   double w=Frame.ActualWidth>100?Frame.ActualWidth:Width;
   reading.ColumnDefinitions[0].Width=new GridLength(wide?(w<1080?195:w<1290?218:242):0);
   ResizeSpread(w);
  }
  void ShowNav(){
   compactNav=Frame.ActualWidth<1080;nav.Children.Clear();
   Action<string,int,string,Action> entry=(label,index,glyph,fn)=>{
       var b=Segment(label,(Dual?5:Mode)==index,fn,compactNav?"":glyph,compactNav?6:10,compactNav?12.5:13.5,true);
       nav.Children.Add(b);
   };
   entry("文献库",4,"\uE8F1",()=>Navigate(4));
   entry("阅读",0,"\uE82D",()=>{Navigate(0);ReadTouch();});
   entry("双语阅读",5,"\uE89A",ToggleDual);
   entry("笔记",3,"\uE70B",()=>Navigate(3));
   entry("文献对比",1,"\uE8A9",()=>Navigate(1));
   entry("术语表",2,"\uE736",()=>Navigate(2));
  }
  public void Navigate(int m){
    DismissLookup();CloseDual();Mode=m;ShowNav();if(m==0){body.Child=reading;ResizePanels();}else if(m==1)Compare();else if(m==2)Glossary();else if(m==3)Notebook();else Library();
  }
  public void RefreshList(){
    filters.Children.Clear();string[] names={"全部","在读","收藏"};
    for(int i=0;i<3;i++){int n=i;var b=Segment(names[i],i==filter,()=>{filter=n;RefreshList();},"",8,12.5);b.Padding=new Thickness(9,2,9,2);filters.Children.Add(b);}
    list.Children.Clear();string q=query.Text.Trim();
    var docs=Store.Data.Papers.Where(p=>(filter==0||(filter==1&&!p.Done)||(filter==2&&p.Star))&&Has(p,q)).ToList();
    total.Text=Store.Data.Papers.Count+" 份";
    foreach(var p in docs){
      var box=Stack();var top=Pair(Single(p.Demo?"示例导读":!string.IsNullOrEmpty(p.Group)?p.Group:"PDF",11.5,p==P?accent:muted),
        p.Star?(UI)Symbol("\uE735",13,"#EB9B08"):T(p.Done?"已读完":p.Pages+" 页",11.5,p.Done?teal:muted));
      Add(box,top,0,4);
      var title=T(p.Title,14,ink,true);title.MaxHeight=66;title.TextTrimming=TextTrimming.CharacterEllipsis;Add(box,title,0,5);
      if(p.Credit!="")Add(box,Single(p.Credit,12,gray),0,3);
      Add(box,Single("第 "+p.Page+" / "+p.Pages+" 页     ·     "+p.Notes.Count+" 条笔记",12,muted),1);
      var item=Click(box,()=>Open(p),p==P?white:"none",p==P?"#16000000":"none",11,10,true);item.Template=rowTemplate;item.ToolTip=p.Title+"\n"+(p.Demo?"公开摘要导读":p.FilePath);
      Add(list,item,2,4);
    }
    if(docs.Count==0)Add(list,M(T("没有符合条件的文献。",13,muted),9),16);
  }
  void Choose(){
    if(busy)return;
    var d=new OpenFileDialog{Title="选择文献，可同时选择多个 PDF",Filter="PDF 文献|*.pdf",Multiselect=true};
    if(d.ShowDialog(this)==true)ImportFiles(d.FileNames);
  }
  public async void ImportFiles(string[] paths){
    if(busy||paths==null||shade!=null)return;var files=paths.Where(f=>f.EndsWith(".pdf",StringComparison.OrdinalIgnoreCase)&&File.Exists(f)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    if(files.Count==0){Notice("请拖入实际 PDF 文件，可一次拖入多篇。",true);return;}
    var loading=M(Stack(),22,18);var state=T("正在准备导入…",14,ink,true);var eta=Single("",13,gray);
    var meter=new ProgressBar{Height=6,Maximum=files.Count,Value=0,Foreground=B(accent),Background=B(pale),BorderThickness=new Thickness(0)};
    bool stop=false;var abort=Btn("停止后续导入",()=>{},"outline");abort.Click+=delegate{stop=true;abort.IsEnabled=false;state.Text="完成当前文件后停止…";};
    Add(loading,state,2,10);Add(loading,eta,0,11);Add(loading,meter,0,16);Add(loading,Pair(T("已完成的文献会保留。",13,muted),abort));
    Popup("添加到文献库",loading,500,()=>{});busy=true;Paper first=null;var errors=new List<string>();int added=0,existing=0;
    try{
     for(int k=0;k<files.Count&&!stop;k++){
      var f=files[k];state.Text="正在提取文字与题录    "+(k+1)+" / "+files.Count;eta.Text=Path.GetFileName(f);meter.Value=k;
      Notice("正在索引 "+(k+1)+" / "+files.Count+"    "+Path.GetFileName(f));
      try{
        var item=await Task.Run(()=>Store.Import(f));var p=Store.Merge(item);if(p==item){if(compared){if(added==0&&Chosen().All(c=>c.Demo))compareIds.Clear();if(added<4)compareIds.Add(item.Id);}added++;}else existing++;if(first==null)first=p;
        if(!Save())break;
      }catch(Exception e){errors.Add(Path.GetFileName(f)+"    "+e.GetBaseException().Message);}
     }
     busy=false;ClosePopup();if(first!=null){bool desk=Mode==4&&files.Count>1;filter=0;query.Clear();Tab=0;wide=true;aside=true;if(desk)initialOpen=true;try{Open(first);}finally{initialOpen=false;}if(desk){sortBy=1;FilterShelf("");}}
     Notice((stop?"已停止。":"")+"已导入 "+added+" 份，已存在 "+existing+" 份"+(errors.Count>0?"，失败 "+errors.Count+" 份":"。原文件保留在原位置。"),errors.Count>0);
     if(errors.Count>0)Info("部分文献未导入",string.Join("\n\n",errors));
     }catch(Exception e){busy=false;ClosePopup();Notice(e.Message,true);}finally{busy=false;}
  }
  void Remove(){
   if(P==null||busy)return;var p=P;
   if(MessageBox.Show(this,"移出《"+p.Title+"》及其精读卡、笔记、本篇问答和文字索引？\n\n原 PDF 不会被改动。请先导出要保留的记录。","移出文献",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
   int at=Store.Data.Papers.IndexOf(p);Store.Data.Papers.Remove(p);if(!Save()){Store.Data.Papers.Insert(at,p);return;}
   Connection.LocalHistory(p.Id).Clear();
   foreach(var cached in new[]{Store.CacheFile(p),Store.OcrFile(p),DialogueFile(p)})if(File.Exists(cached))try{File.Delete(cached);}catch{}
   compareIds.Remove(p.Id);Open(Store.Data.Papers.FirstOrDefault());Notice("已移出文献，原文件未改动。");
  }
  public void Popup(string title,UI contents,double w=540,Action onClose=null,bool full=false){
    DismissLookup();ClosePopup();var content=new DockPanel();var head=Pair(T(title,17.5,ink,true),Icon("\uE711","关闭",ClosePopup));
    At(content,Edge(M(head,22,13),0,0,0,1));content.Children.Add(full?contents:(UI)Scroll(contents));
    var surface=Box(content,white,0,18);surface.HorizontalAlignment=HorizontalAlignment.Center;surface.VerticalAlignment=VerticalAlignment.Center;
    surface.Width=Math.Min(w,Math.Max(400,Frame.ActualWidth-64));surface.MaxHeight=Math.Max(375,Frame.ActualHeight-62);
    if(full)surface.Height=Math.Min(670,surface.MaxHeight);
    shade=Box(surface,"#520E1421");leave=onClose;Frame.Children.Add(shade);main.IsEnabled=false;System.Windows.Input.Keyboard.ClearFocus();
  }
  public void ClosePopup(){if(busy&&shade!=null){Notice("请等待当前操作完成。");return;}if(shade!=null){Frame.Children.Remove(shade);shade=null;main.IsEnabled=true;if(leave!=null){var f=leave;leave=null;f();}}}
  void Info(string title,string text){
   var v=Input(text,14,true);v.IsReadOnly=true;v.BorderThickness=new Thickness(0);v.Background=B(white);Popup(title,M(v,17,11),650,null,true);
  }
  bool ProtectOutput(string filename){
    string full=Path.GetFullPath(filename);
    if(Store.Data.Papers.Any(p=>string.Equals(p.FilePath,full,StringComparison.OrdinalIgnoreCase))||string.Equals(full,Store.FileName,StringComparison.OrdinalIgnoreCase)||string.Equals(full,TermsPath,StringComparison.OrdinalIgnoreCase)){
      Notice("不能覆盖原文或文献库，请另选文件名。",true);return false;
    }
    return true;
  }
  void Copy(string text){if(string.IsNullOrWhiteSpace(text))return;try{Clipboard.SetText(text);Notice("已复制到剪贴板。");}catch{Notice("剪贴板正在使用，请重试。",true);}}
  void Keys(object sender,KeyEventArgs e){
   if(shade!=null){if(e.Key==Key.Escape){ClosePopup();e.Handled=true;}return;}
   bool ctrl=Keyboard.Modifiers==ModifierKeys.Control;
   if(TranslationVisible&&e.Key==Key.Escape)DismissLookup();
   else if(ctrl&&e.Key==Key.T&&Mode==0)ShowLookup();
   else if(ctrl&&e.Key==Key.D)ToggleDual();
   else if(Dual&&e.Key==Key.F8)FocusChinese();
   else if(Dual&&e.Key==Key.F9)SwapSides();
   else if(Dual&&e.Key==Key.Escape&&ChineseOnly)FocusChinese();
   else if(ctrl&&e.Key==Key.B&&Mode==0)Bookmark();
   else if(Keyboard.Modifiers==ModifierKeys.Alt&&e.SystemKey==Key.A&&Dual)FlipEnglish();
   else if(ctrl&&e.Key==Key.OemComma)EngineMenu();
   else if(ctrl&&e.Key==Key.O)Choose();
   else if(ctrl&&e.Key==Key.F)Search(Mode!=0);
   else if(ctrl&&e.Key==Key.S)Export();
   else if(ctrl&&e.Key==Key.N&&Mode==0&&P!=null)EditNote(null);
   else if(Keyboard.FocusedElement is System.Windows.Controls.Primitives.TextBoxBase||Keyboard.FocusedElement is PasswordBox)return;
   else if(ctrl&&e.Key==Key.C&&Dual&&PageMode&&!string.IsNullOrWhiteSpace(SelectedChinese))CopyChinese();
   else if(ctrl&&e.Key==Key.C&&Mode==0&&selection!="")Copy(selection);
   else if(Mode==0&&P!=null&&(e.Key==Key.Left||e.Key==Key.PageUp))Turn(-1);
   else if(Mode==0&&P!=null&&(e.Key==Key.Right||e.Key==Key.PageDown))Turn(1);
   else if(Mode==0&&e.Key==Key.Escape)ClearSelection();else return;
   e.Handled=true;
  }
 }
}
