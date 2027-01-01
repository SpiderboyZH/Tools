using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Input;
using System.Windows.Controls;
using System.Windows.Threading;
using Microsoft.Win32;
namespace PaperMind{
 public partial class Reader{
   public bool AutoTranslate{get;private set;}
   public string Chinese{get;private set;}
   public bool TranslationVisible{get{return lookupHost.Children.Count>0;}}
   readonly Canvas lookupHost=new Canvas{ClipToBounds=true};
   readonly DispatcherTimer pause=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(230)};
   CancellationTokenSource readingRequest;
   Offline translator;CheckBox automatic;Point selectionPoint;
   string LookupConfig{get{return Path.Combine(Store.Home,"translation.txt");}}
   void InitLookup(){
      translator=new Offline(Store.Home);AutoTranslate=true;
      try{if(File.Exists(LookupConfig))AutoTranslate=File.ReadAllText(LookupConfig).Trim()!="off";}catch{}
      Frame.Children.Add(lookupHost);
      pause.Tick+=delegate{
        if(textMode&&raw!=null&&raw.IsMouseCaptured&&Mouse.LeftButton==MouseButtonState.Pressed)return;
        pause.Stop();if(AutoForEngine)ShowLookup(false);
      };
      Frame.PreviewMouseDown+=delegate{if(!lookupHost.IsMouseOver)DismissLookup();};
      Frame.PreviewMouseWheel+=delegate{if(!lookupHost.IsMouseOver)DismissLookup();};
      Frame.SizeChanged+=delegate{DismissLookup();};
      Closed+=delegate{DismissLookup();translator.Dispose();};
   }
   CheckBox CreateAuto(){
      automatic=new CheckBox{Template=toggleTemplate,Content="自动划译",IsChecked=AutoTranslate,FontSize=12.5,Foreground=B(gray),VerticalAlignment=VerticalAlignment.Center,VerticalContentAlignment=VerticalAlignment.Center,Padding=new Thickness(4,0,0,0),Cursor=Cursors.Hand,ToolTip="选中英文后自动显示中文。关闭后仍可按 Ctrl+T 翻译。"};
      automatic.Click+=delegate{SetAuto(automatic.IsChecked==true);};
      SyncTranslationMode();return automatic;
   }
   bool AutoForEngine{get{return Engine!=null&&Engine.Online?externalAuto:AutoTranslate;}}
   void SyncTranslationMode(){
      if(Engine==null)return;
      engineHint.Text=Engine.Online?(Engine.Model==Plan.Gpt?"ChatGPT 翻译":Engine.Provider+"翻译")+(externalAuto?"  ·  自动发送":"  ·  手动划译"):"本地文献库";
      engineHint.Foreground=B(Engine.Online?teal:gray);
      RefreshEngineLabel();
      engineHint.ToolTip=Engine.Online?"在线翻译会向所选服务发送文字。按 Ctrl+, 更改翻译设置。":"当前翻译引擎为 "+Engine.Provider+"。";
      if(automatic==null)return;
      automatic.Content=Engine.Online?"选中即发送":"自动划译";
      automatic.ToolTip=Engine.Online?"勾选后，选中英文将自动发往 "+Engine.Provider+" 并消耗额度。仅本次使用此引擎时有效。":"选中英文后自动显示中文。关闭后仍可按 Ctrl+T 翻译。";
      automatic.IsChecked=AutoForEngine;
   }
   public void SetAuto(bool enabled){
      if(Engine!=null&&Engine.Online){
         externalAuto=enabled;SyncTranslationMode();DismissLookup();
         Notice(enabled?"选中文字将自动发往 "+Engine.Provider+"，请勿选择敏感内容。":"已关闭自动发送，按 Ctrl+T 可手动翻译。");return;
      }
      AutoTranslate=enabled;if(automatic!=null)automatic.IsChecked=enabled;DismissLookup();
      try{File.WriteAllText(LookupConfig,enabled?"on":"off");Notice(enabled?"自动划译已开启。选中英文，松开鼠标即可查看中文。":"已关闭自动划译。选中英文后点击“翻译”或按 Ctrl+T。");}
      catch{Notice("划译设置已应用于本次阅读，未能写入配置。",true);}
   }
   public void DismissLookup(){
      pause.Stop();var pending=readingRequest;readingRequest=null;if(pending!=null)pending.Cancel();
      Chinese="";lookupHost.Children.Clear();
   }
   public void ScheduleLookup(Point pos){
      DismissLookup();
      if(!AutoForEngine||P==null||Mode!=0||shade!=null||string.IsNullOrWhiteSpace(selection))return;
      if(!Regex.IsMatch(selection,"[a-zA-Z]"))return;
      selectionPoint=pos;pause.Start();
   }
   Point TextPoint(){
     if(raw!=null&&raw.IsLoaded&&raw.SelectionLength>0){
       try{Rect r=raw.GetRectFromCharacterIndex(raw.SelectionStart+raw.SelectionLength-1,true);
        if(!r.IsEmpty)return raw.TranslatePoint(new Point(r.Right,r.Bottom),Frame);}catch{}
     }
     return new Point(Frame.ActualWidth*.5,Frame.ActualHeight*.43);
   }
   Point EndPoint(){
      if(textMode)return TextPoint();
      if(Document!=null&&pageGrid.IsVisible&&start>=0&&length>0)try{
        var r=Document.Rects(start,length);if(r.Count>0){
          var end=r.Last();return pageGrid.TranslatePoint(new Point(end.Right*pageGrid.ActualWidth,end.Bottom*pageGrid.ActualHeight),Frame);
        }
      }catch{}
      return new Point(Frame.ActualWidth*.5,Frame.ActualHeight*.45);
   }
   static double Clamp(double v,double lo,double hi){return Math.Max(lo,Math.Min(v,hi));}
   void PlaceLookup(Border surface,Point pos){
      double w=Frame.ActualWidth,h=Frame.ActualHeight;
      if(w<=0||h<=0)return;
      double x0=wide?reading.ColumnDefinitions[0].ActualWidth+8:12;
      double x1=w-(aside?right.ActualWidth+10:12);
      if(Dual){
         var pane=ChineseOnly?translationPane:mid;
         x0=pane.TranslatePoint(new Point(0,0),Frame).X+8;x1=x0+pane.ActualWidth-16;
      }
      if(x1-x0<305){x0=12;x1=w-12;}
      surface.Width=Math.Min(435,x1-x0);surface.MaxHeight=Math.Max(230,h-142);
      surface.Measure(new Size(surface.Width,surface.MaxHeight));
      double height=surface.DesiredSize.Height;
      double x=Clamp(pos.X-surface.Width*.52,x0,x1-surface.Width);
      double y=pos.Y+16;
      if(y+height>h-78)y=pos.Y-height-32;
      y=Clamp(y,76,h-height-76);
      Canvas.SetLeft(surface,x);Canvas.SetTop(surface,y);
   }
   public async void ShowLookup(bool manual=true){
      Point pos=manual?EndPoint():selectionPoint;
      DismissLookup();
      if(closed||P==null||Document==null||Mode!=0||shade!=null)return;
      string text;
      try{text=Offline.Clean(selection);}catch{Notice("选区包含无法读取的字符，请重新选取。",true);return;}
      if(text.Length==0){if(manual)Notice("请先在文献中选中要翻译的英文。",true);return;}
      if(!Regex.IsMatch(text,"[A-Za-z]")){if(manual)Notice("划译支持从英文翻译成简体中文。",true);return;}
      var engine=Engine;string personal=engine.Book.Exact(text);string term=personal??(engine.Online?null:Offline.Term(text));
      int page=P.Page,offset=start,n=length;var ranges=extraRanges;
      var paper=P;string excerpt=selection.Trim();
      var stack=Stack();var close=Icon("\uE711","关闭译文  Esc",DismissLookup,muted,12);
      var badge=Badge(personal!=null?"我的译法":term!=null?"科研词条":"英译中",teal,mint);
      var tag=Group(T("划词翻译",15.5,ink,true),M(badge,10),T(term!=null||engine.Model==""?"离线":Plan.ServiceName(engine.Model),12,muted));
      Add(stack,Pair(tag,close),0,4);
      var preview=T(Shelf.Clip(text,300),13.5,gray);preview.MaxHeight=63;preview.TextTrimming=TextTrimming.CharacterEllipsis;
      Add(stack,preview,0,9);Add(stack,Edge(null,0,1),0,9);
      var result=T(engine.Model==""?"正在翻译…  首次使用需加载离线模型":"正在使用 "+engine.Provider+" 翻译…",15,accent);
      var resultPane=Scroll(result);resultPane.MaxHeight=Math.Max(88,Math.Min(220,Frame.ActualHeight-355));
      Add(stack,resultPane,0,7);var caption=T("",12,muted);
      var buttons=Stack(true);buttons.HorizontalAlignment=HorizontalAlignment.Right;
      Add(stack,caption,0,2);Add(stack,buttons,3,0);
      var surface=Box(stack,white,0,12,"#BFC9ED");surface.Padding=new Thickness(16,10,14,12);
      surface.SnapsToDevicePixels=true;surface.BorderBrush=B("#B6C0E3");
      lookupHost.Children.Add(surface);PlaceLookup(surface,pos);
      if(text.Length>3000){
        result.Text="所选内容超过 3,000 字符，请分段选择。";result.Foreground=B(amber);PlaceLookup(surface,pos);return;
      }
      var request=new CancellationTokenSource();readingRequest=request;
      try{
        var data=term==null?await engine.Translate(new Passage{Original=text},request.Token):null;
        string translation=term??data.Chinese;
        if(request!=readingRequest||request.IsCancellationRequested||paper!=P||P.Page!=page||closed)return;
        Chinese=translation;result.Text=translation;result.Foreground=B(ink);result.FontSize=16;result.LineHeight=26;
        if(term==null){
          bool mismatch=Regex.Matches(text,@"[0-9]+(?:\.\d+)?").Cast<Match>().Any(m=>!translation.Contains(m.Value));
          if(data.Message!=""){caption.Text=data.Message;caption.Foreground=B(amber);}
          else if(mismatch){caption.Text="检测到数字格式或数值变化，请核对原文。";caption.Foreground=B(amber);}
          else if(!Regex.IsMatch(translation,@"[\u3400-\u9fff]")){caption.Text="暂未得到中文释义。可多选几个词再试。";caption.Foreground=B(amber);}
          else caption.Text=(data.Hits>0?"已保护 "+data.Hits+" 处术语或标识符。":"机器翻译，")+"请核对专业术语和数字。";
        }
        if(text.Length<=100)buttons.Children.Add(Btn("固定译法",()=>{DismissLookup();TranslationSettings(text);},"link","",6,12.5));
        buttons.Children.Add(M(Btn("复制译文",()=>{Copy(translation);},"outline","\uE8C8",9,12.5),6));
        buttons.Children.Add(Btn("存为笔记",()=>{
           if(P!=paper||page!=P.Page)return;
           string content=(term!=null?"[科研词条] ":(engine.Model==""?"[离线机译 · 待核对] ":engine.Online?"[双语阅读 · "+engine.Provider+" · 待核对] ":"[Ollama 机译 · 待核对] "))+translation;
           var saved=paper.Notes.FirstOrDefault(note=>note.Page==page&&note.Start==offset&&note.Count==n&&note.Text==content);
           if(saved==null)paper.Notes.Insert(0,new Note{Page=page,Start=offset,Count=n,Ranges=ranges,Quote=excerpt,Text=content});
           DismissLookup();AfterNote();
        },"main","\uE70B",10,12.5));
        PlaceLookup(surface,pos);
      }catch(OperationCanceledException){}
       catch(Exception e){
        if(request==readingRequest&&!closed){
         result.Text="本次划译未完成。可重试，或在 AI 助手里复制翻译提示词。";result.Foreground=B(amber);
         caption.Text=Shelf.Clip(e.GetBaseException().Message,130);
         if(engine.Model==Plan.Gpt)buttons.Children.Add(Btn("管理用量",ManageUsage,"link"));
         buttons.Children.Add(Btn("重试",()=>ShowLookup(),"outline"));PlaceLookup(surface,pos);
        }
      }finally{if(request==readingRequest)readingRequest=null;request.Dispose();}
   }
   void SaveSource(){
     var d=new SaveFileDialog{FileName="PaperMind-4.2.1-source.zip",Title="导出源码和可离线构建的依赖",Filter="ZIP 文件|*.zip",OverwritePrompt=true};
     if(d.ShowDialog(this)!=true||!ProtectOutput(d.FileName))return;
     string temp=d.FileName+"."+Guid.NewGuid().ToString("N")+".tmp";
     try{
       using(var file=File.Create(temp))using(var zip=new ZipArchive(file,ZipArchiveMode.Create)){
         using(var source=typeof(Reader).Assembly.GetManifestResourceStream("project"))using(var bundled=new ZipArchive(source,ZipArchiveMode.Read))
          foreach(var entry in bundled.Entries)using(var a=entry.Open())using(var b=zip.CreateEntry(entry.FullName).Open())a.CopyTo(b);
         using(var model=typeof(Reader).Assembly.GetManifestResourceStream("mt"))using(var to=zip.CreateEntry("translation.zip",CompressionLevel.NoCompression).Open())model.CopyTo(to);
       }
       if(File.Exists(d.FileName))File.Replace(temp,d.FileName,null);else File.Move(temp,d.FileName);
       Notice("已导出源码与构建依赖。");
     }catch(Exception ex){Notice("源码导出失败。"+ex.GetBaseException().Message,true);}finally{try{if(File.Exists(temp))File.Delete(temp);}catch{}}
   }
 }
}
