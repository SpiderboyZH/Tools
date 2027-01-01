using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace PaperMind {
 public sealed class StudyProfile {
   public bool Include;
   public string Level="本科入门",Topic="";
 }
 public partial class Reader{
   StudyProfile study;
   bool studyReadFailed;
   string StudyFile {get{return System.IO.Path.Combine(Store.Home,"study-v4.dat");}}
   void LoadStudy(){
     if(study!=null)return;
     study=new StudyProfile();
     if(!Connection.SessionOnly&&File.Exists(StudyFile)){
       try{study=Shelf.Json().Deserialize<StudyProfile>(LocalSecret.Read(StudyFile))??new StudyProfile();}
       catch{studyReadFailed=true;}
     }
   }
   void StudySettings(){
     if(request!=null){Notice("请先停止生成。");return;}
     LoadStudy();var s=M(Stack(),22,15);
     Add(s,Pair(T("问答模型",15,ink,true),Group(Btn("ChatGPT 账号",()=>Accounts(),"link","",6,13),Btn("管理用量",ManageUsage,"link","",6,13))),0,8);
     var providers=new ComboBox{ItemsSource=new[]{Connected?"ChatGPT · "+Connection.Data.Current.Selected:"ChatGPT · 尚未连接","本机 Ollama"},SelectedIndex=useLocal?1:0,Padding=new Thickness(8,6,8,6)};
     var name=Input(model,13);name.MaxLength=120;
     var host=Stack();Add(host,Hint(name,"已安装的本机模型名，例如 qwen3:8b"),5,3);
     Add(host,T("使用 127.0.0.1:11434。请确认模型确实在本机运行。",12.5,muted));
     providers.SelectionChanged+=delegate{Reveal(host,providers.SelectedIndex==1);};
     Add(s,providers);Add(s,host);Reveal(host,useLocal);
     Add(s,T("讲解程度",14,ink,true),16,7);
     var levels=new ComboBox{ItemsSource=new[]{"本科入门","有一定专业基础","研究者","简洁总结"},SelectedItem=study.Level,Padding=new Thickness(8,6,8,6)};
     if(levels.SelectedIndex<0)levels.SelectedIndex=0;
     Add(s,levels);
     var enable=new CheckBox{IsChecked=study.Include,Content="每次提问附上我的研究背景",Foreground=B(ink),VerticalContentAlignment=VerticalAlignment.Center};
     Add(s,enable,16,6);
     var topic=Input(study.Topic,13.5,true);topic.MaxLength=750;topic.Height=100;
     Add(s,Hint(topic,"填写课题、希望解决的问题或学习目标。请勿填写患者身份等敏感信息。"));
     Add(s,T("勾选后，背景会随提问交给所选模型，可在发送预览中检查。"+(studyReadFailed?"旧设置无法读取，原文件保留，本次设置仅临时生效。":Connection.SessionOnly?"本次退出后清空。":"背景和程度由当前 Windows 用户加密保存。"),12.5,muted),5,12);
     var warning=T("",12.5,amber);Add(s,warning);
     var apply=Btn("保存设置",()=>{
       bool local=providers.SelectedIndex==1;
       if(local&&(name.Text.Trim()==""||name.Text.IndexOf("cloud",StringComparison.OrdinalIgnoreCase)>=0)){warning.Text="请输入本机的非云端模型名。";return;}
       if(enable.IsChecked==true&&topic.Text.Trim()==""){warning.Text="请填写背景，或取消勾选。";return;}
       var updated=new StudyProfile{Level=levels.SelectedItem.ToString(),Topic=topic.Text.Trim(),Include=enable.IsChecked==true};
       if(!Connection.SessionOnly&&!studyReadFailed)LocalSecret.Save(StudyFile,Shelf.Json().Serialize(updated));
       study=updated;model=name.Text.Trim();useLocal=local;
       ClosePopup();Panels();
     },"main");
     Add(s,Pair(Btn("按关键词找原文",()=>{ClosePopup();Search(false,question.Trim());},"link","",3,13),apply));
     Popup("问答设置",s,510);
   }
   void ChooseTask(){
     var s=M(Stack(),18,14);
     Add(s,T("选择后可补充问题，点击发送才会交给模型。",13,gray),0,9);
     for(int i=0;i<Tasks.Length;i++){
       int k=i;var label=Stack();Add(label,T(Tasks[k],14,k==taskNo?accent:ink,true));Add(label,T(Prompts[k],12.5,gray),3);
       var b=Click(label,()=>{taskNo=k;ClosePopup();Panels();FocusComposer();},k==taskNo?pale:white,line,11,9,true);
       b.Tag=Tasks[k];Add(s,b,0,5);
     }
     Popup("精读任务",s,530);
   }
   void ChooseMaterial(Material next){
     revision=null;chatError="";material=next;
     if(next!=Material.Figure)figure=null;
     ClosePopup();Panels();FocusComposer();
   }
   void PickScope(){
     var body=M(Stack(),20,15);
     Add(body,T(P.Title,14,ink,true),0,9);
     var choices=Gr(-1,-1);
     Action<string,Material,int> option=(name,type,index)=>{
       var b=Btn(name,()=>ChooseMaterial(type),material==type?"tab":"outline","",5,13);
       b.IsEnabled=type!=Material.Selection||SelectedText.Length>0;Col(choices,M(b,3),index);
     };
     option("自动跟随选区或当前页",Material.Auto,0);option("只用当前页",Material.Page,1);Add(body,choices,0,6);
     var pick=Btn((ChineseFragment?"只用所选译文":"只用所选原文")+"  ·  "+SelectedText.Length+" 字",()=>ChooseMaterial(Material.Selection),material==Material.Selection?"tab":"outline","",8,13);
     pick.IsEnabled=SelectedText!="";
     Add(body,pick,0,6);
     if(pick.IsEnabled)Add(body,T(Shelf.Clip(Shelf.Clean(SelectedText),120),12.5,muted),0,9);
     var error=T("",12.5,amber);
     var numbers=Input(chosenPages==null?"":string.Join(",",chosenPages),13);
     Add(body,Pair(Hint(numbers,"指定页码，例如 2, 5-7"),Btn("使用指定页",()=>{
       try{chosenPages=ReadingScope.Pages(numbers.Text,P.Pages);ChooseMaterial(Material.Pages);}
       catch(FormatException e){error.Text=e.Message;}
     },"outline","",9,13)),2,3);
     Add(body,error);
     Add(body,Btn("全文检索",()=>ChooseMaterial(Material.Full),material==Material.Full?"tab":"outline","\uE721"),4,5);
     Add(body,T("在本地检索可读页。材料合计最多 2 万字，超出时按问题和任务选取片段。扫描页需先识别文字。",12.5,gray),0,12);
     Add(body,T("多篇对比",14,ink,true),0,3);
     Add(body,T("包括当前文献。再选 1 至 3 篇，按篇分配材料长度。",12.5,gray),0,6);
     var more=Stack();var selected=new List<CheckBox>();
     foreach(var p in Store.Data.Papers.Where(x=>x!=P)){
       var box=new CheckBox{Content=T(p.Title,13,gray),IsChecked=otherPapers.Contains(p),Tag=p,VerticalContentAlignment=VerticalAlignment.Center};
       selected.Add(box);Add(more,box,3,5);
     }
     if(selected.Count==0)Add(more,T("请先导入其他文献。",13,gray));
     var list=Scroll(more);list.MaxHeight=145;Add(body,list,0,8);
     var hint=T("",12.5,amber);
     Add(body,hint);
     Add(body,Pair(Btn("框选图表",PickFigure,"link","\uE722",6,13),Btn("使用多篇对比",()=>{
       var papers=selected.Where(x=>x.IsChecked==true).Select(x=>(Paper)x.Tag).ToList();
       if(papers.Count<1||papers.Count>3){hint.Text="请另选 1 至 3 篇文献。";return;}
       otherPapers=papers;ChooseMaterial(Material.Compare);
     },"main")));
     Popup("阅读范围",body,520);
   }
   static Image Thumbnail(string encoded,int height){
     var bitmap=new BitmapImage();
     using(var stream=new MemoryStream(Convert.FromBase64String(encoded))){
       bitmap.BeginInit();bitmap.CacheOption=BitmapCacheOption.OnLoad;bitmap.StreamSource=stream;bitmap.DecodePixelHeight=height*2;bitmap.EndInit();bitmap.Freeze();
     }
     return new Image{Source=bitmap,MaxHeight=height,Stretch=Stretch.Uniform,HorizontalAlignment=HorizontalAlignment.Left};
   }
   public static string CropPage(BitmapSource source,Rect region){
     var cut=new Int32Rect(Math.Max(0,(int)(region.Left*source.PixelWidth)),Math.Max(0,(int)(region.Top*source.PixelHeight)),
       (int)(region.Width*source.PixelWidth),(int)(region.Height*source.PixelHeight));
     cut.Width=Math.Min(cut.Width,source.PixelWidth-cut.X);cut.Height=Math.Min(cut.Height,source.PixelHeight-cut.Y);
     if(cut.Width<24||cut.Height<24)throw new InvalidOperationException("请拖出更大的区域。");
     var crop=new CroppedBitmap(source,cut);var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(crop));
     using(var stream=new MemoryStream()){
       png.Save(stream);if(stream.Length>4*1024*1024)throw new InvalidOperationException("图片超过 4 MB，请缩小选区。");
       return Convert.ToBase64String(stream.ToArray());
     }
   }
   public void AttachFigure(BitmapSource bitmap,Rect rect,int page){
     figure=CropPage(bitmap,rect);figurePage=page;taskNo=9;ChooseMaterial(Material.Figure);
   }
   void PickFigure(){
     if(Document==null||request!=null)return;
     int page=P.Page;var bitmap=Document.Render(1750);
     var layout=new DockPanel();var pageView=new Grid{Cursor=Cursors.Cross,VerticalAlignment=VerticalAlignment.Top,HorizontalAlignment=HorizontalAlignment.Center};
     var surface=new Image{Source=bitmap,Stretch=Stretch.Fill};pageView.Children.Add(surface);
     var canvas=new Canvas{Background=Brushes.Transparent};pageView.Children.Add(canvas);
     var area=new Border{Background=new SolidColorBrush(Color.FromArgb(42,60,78,180)),BorderBrush=B(accent),BorderThickness=new Thickness(2),Visibility=Visibility.Collapsed};
     canvas.Children.Add(area);
     var hint=T("在原页拖选。只附上所框区域，图片不写入问答记录。",12.5,gray);
     Point from=new Point();Rect rect=Rect.Empty;
     Action<double> zoomPage=w=>{
       pageView.Width=Math.Max(240,Math.Min(1550,w));pageView.Height=pageView.Width*bitmap.PixelHeight/bitmap.PixelWidth;
       rect=Rect.Empty;area.Visibility=Visibility.Collapsed;
     };
     zoomPage(Math.Min(700,Math.Max(320,Frame.ActualWidth-155)));
     Action<Point> draw=point=>{
       var to=new Point(Math.Max(0,Math.Min(canvas.ActualWidth,point.X)),Math.Max(0,Math.Min(canvas.ActualHeight,point.Y)));
       var box=new Rect(from,to);Canvas.SetLeft(area,box.Left);Canvas.SetTop(area,box.Top);
       area.Width=box.Width;area.Height=box.Height;area.Visibility=Visibility.Visible;
       rect=new Rect(box.X/canvas.ActualWidth,box.Y/canvas.ActualHeight,box.Width/canvas.ActualWidth,box.Height/canvas.ActualHeight);
     };
     canvas.MouseLeftButtonDown+=delegate(object sender,MouseButtonEventArgs e){from=e.GetPosition(canvas);canvas.CaptureMouse();draw(from);e.Handled=true;};
     canvas.MouseMove+=delegate(object sender,MouseEventArgs e){if(canvas.IsMouseCaptured)draw(e.GetPosition(canvas));};
     canvas.MouseLeftButtonUp+=delegate(object sender,MouseButtonEventArgs e){if(canvas.IsMouseCaptured){draw(e.GetPosition(canvas));canvas.ReleaseMouseCapture();}};
     var apply=Btn("附加到提问",()=>{
       if(rect.IsEmpty){hint.Text="请先在页面上拖选图表。";return;}
       try{AttachFigure(bitmap,rect,page);}catch(Exception e){hint.Text=e.Message;return;}
     },"main");
     At(layout,M(Pair(hint,Group(Icon("\uE738","缩小原图",()=>zoomPage(pageView.Width/1.25)),Icon("\uE710","放大原图",()=>zoomPage(pageView.Width*1.25)),apply)),16,8),Dock.Bottom);
     layout.Children.Add(Box(Scroll(pageView,true),bg,8));
     Popup("框选图表  ·  "+P.Label(page),layout,860,null,true);
   }
 }
}
