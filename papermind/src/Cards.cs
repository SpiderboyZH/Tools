using System;
using System.IO;
using System.Text;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Microsoft.Win32;
using UI=System.Windows.FrameworkElement;
namespace PaperMind{
 public partial class Reader{
  StackPanel panel=Stack(); ScrollViewer sideScroll;
  Button notesTab;
  string NoteLabel(){return "笔记"+(P.Notes.Count>0?" "+P.Notes.Count:"");}
  void RefreshNoteTab(){
    if(Tab==1||notesTab==null){Panels();return;}
    string label=NoteLabel();
    notesTab.Content=Single(label,13.5,gray);notesTab.Tag=label;
    System.Windows.Automation.AutomationProperties.SetName(notesTab,label);
  }
  public void ShowTab(int n){
    if(Dual&&!ChineseOnly)CloseDual();
    SetAside(true);Tab=n;ResizePanels();RestorePosition();Panels();
  }
  public void Panels(){
    if(P==null)return;
    right.Child=null;var shell=new DockPanel();right.Child=shell;
    var tabs=Gr(-1,-1,-1);
    string[] labels={"精读卡",NoteLabel(),"AI 助手"};
    for(int i=0;i<3;i++){
      int value=i;var b=Segment(labels[i],i==Tab,()=>ShowTab(value),"",1,13);
      b.Padding=new Thickness(1,3,1,3);if(i==1)notesTab=b;Col(tabs,b,i);
    }
    var sections=SegmentTray(tabs);At(shell,M(sections,13,10));
    if(Tab==2){Assistant(shell);return;}
    panel=Stack();sideScroll=Scroll(M(panel,17));shell.Children.Add(sideScroll);
    if(Tab==0)Cards();if(Tab==1)Notes();
  }
  void Cards(){
    var heading=Pair(Badge(P.Demo?"摘要导读":"文献资料",teal,mint),Group(Icon(P.Star?"\uE735":"\uE734",P.Star?"取消收藏":"收藏",()=>{P.Star=!P.Star;RefreshList();Panels();Touch();},P.Star?"#B8771B":gray),Icon("\uE70F","编辑文献信息",EditPaper)));
    Add(panel,heading,4,4);Add(panel,T(P.Title,17.5,ink,true),0,6);
    if(P.Credit!="")Add(panel,T(Shelf.Clip(P.Credit,225),12.5,gray),0,5);
    if(P.Doi!=""){
      var doi=Click(Single("DOI   "+P.Doi,12.5,accent),()=>Copy(P.Doi),"none","none",0,1,true);doi.ToolTip="点击复制 DOI";Add(panel,doi,0,7);
    }
    var done=Btn(P.Done?"已读完":"标为已读",()=>{P.Done=!P.Done;RefreshList();Panels();Touch();},P.Done?"tab":"outline","\uE73E",8,12.5);
    done.Padding=new Thickness(9,4,9,4);
    Add(panel,Pair(T(P.Demo?"页码指向导读":"点选摘录即可编辑",12,muted),done),6,10);
    if(!P.Demo){
     var warning=P.Text==null?"原文索引不可用，仍可编辑已有摘录。":P.Text.All(string.IsNullOrWhiteSpace)?"本页没有文字层。进入双语阅读可识别英文扫描页。":"自动摘录可能缺少上下文。点击页码核对原句。";
     Add(panel,Box(T(warning,12.5,amber),"#FFF6E6",11,11),4,12);
    }
    for(int i=0;i<Shelf.Fields.Length;i++){
      int k=i;Quote q=P.Cards[i];var field=Stack();
      UI source=q.Page>0?(UI)Btn("p. "+q.Page,()=>Jump(q.Page,q.Start,q.Count),"link","",3,12.5):T("待补充",12,muted);
      var title=Group(T(Shelf.Fields[k],14,ink,true));
      Add(field,Pair(title,source),13,3);
      if(q.Automatic)Add(field,Single("自动摘录 · 待核对",11.6,muted),2,4);
      var content=Click(T(string.IsNullOrWhiteSpace(q.Text)?"＋  填入选区或手动编辑":q.Text,14,string.IsNullOrWhiteSpace(q.Text)?muted:gray),()=>EditCard(k),"none","none",2,3,true);
      content.ToolTip="点击编辑，可填入所选原文";Add(field,content,0,10);
      Add(panel,Edge(field,0,1));
    }
  }
  UI Actions(string label,Action ok){
    var r=Group(Btn("取消",ClosePopup),M(Btn(label,ok,"main"),5));r.HorizontalAlignment=HorizontalAlignment.Right;return r;
  }
  public void EditPaper(){EditMetadata(P);}
  public void EditMetadata(Paper entry){
    var s=M(Stack(),22,15);var title=Input(entry.Title,14,true);title.Height=92;
    var who=Input(entry.By);var doi=Input(entry.Doi);var group=Input(entry.Group);var tags=Input(entry.Tags);
    Add(s,T("文献标题",13.5,ink,true),0,6);Add(s,title);
    Add(s,T("作者或原有出处",13.5,ink,true),14,6);Add(s,who);
    var separate=new CheckBox{Content="作者已按分号分隔，可分别导出到 RIS",VerticalContentAlignment=VerticalAlignment.Center,FontSize=12.5,IsChecked=entry.NamedAuthors};
    Add(s,separate,8,5);var journal=Input(entry.Journal);var year=Input(entry.Year);year.MaxLength=4;var refrow=Gr(-1,105);
    Col(refrow,Hint(journal,"期刊"),0);Col(refrow,M(Hint(year,"年份"),5),1);Add(s,refrow,5);
    Add(s,T("DOI",13.5,ink,true),14,6);Add(s,doi);Add(s,T("分组",13,ink,true),13,5);Add(s,Hint(group,"例如  毕设核心论文"));Add(s,T("标签",13,ink,true),13,5);Add(s,Hint(tags,"多个标签用逗号分隔"));Add(s,T("仅更改本地文献库中的信息，不重命名原文件。",12.5,gray),12);
    Add(s,Actions("保存",()=>{if(title.Text.Trim()==""){title.Focus();return;}entry.Title=Shelf.Clean(title.Text);entry.By=who.Text.Trim();entry.NamedAuthors=separate.IsChecked==true;entry.Journal=Shelf.Clean(journal.Text);entry.Year=Shelf.Clean(year.Text);entry.Doi=doi.Text.Trim();entry.Group=Shelf.Clean(group.Text);entry.Tags=TagText(tags.Text);ClosePopup();RefreshList();if(P!=null)Panels();Save();if(Mode==4)Library();}),17,6);
    Popup("编辑文献信息",s,540,()=>{});title.Focus();
  }
  public void EditCard(int k){
    var q=P.Cards[k];var s=M(Stack(),22,16);
    var text=Input(q.Text,14,true);text.Height=185;
    var page=Input(q.Page>0?q.Page.ToString():"");page.Width=60;
    var error=T("",12.5,amber);
    Add(s,T("核对原文后编辑，保存后会同步到文献对比表。",13,gray),0,8);
    Add(s,Hint(text,"写下摘要、原文摘录或思考…"));
    var row=Group(T(P.Location+"页码",13,ink,true),M(page,9),T("/ "+P.Pages+"   可留空",13,muted));
    Add(s,Pair(row,Btn("使用当前页",()=>page.Text=P.Page.ToString(),"link","",5,13)),12,6);
    if(!string.IsNullOrWhiteSpace(selection)){
       Add(s,Btn("用选中的原文填入  ·  p. "+P.Page,()=>{text.Text=selection.Trim();page.Text=P.Page.ToString();},"outline"),5);
    }
    Add(s,error,6);Add(s,Actions("保存精读卡",()=>{
      int n=0;if(page.Text.Trim()!=""&&(!int.TryParse(page.Text,out n)||n<1||n>P.Pages)){error.Text="请填写 1 到 "+P.Pages+" 之间的页码。";return;}
      q.Text=text.Text.Trim();q.Page=q.Text==""?0:n;q.Automatic=false;
      var span=Shelf.Locate(P.PageText(q.Page),q.Text.Trim('…'));q.Start=span[0];q.Count=span[1];double top=sideScroll.VerticalOffset;
      ClosePopup();Panels();sideScroll.ScrollToVerticalOffset(top);if(Save())Notice("已保存“"+Shelf.Fields[k]+"”。");
    }),14,5);Popup(Shelf.Fields[k],s,560,()=>{});text.Focus();
  }
  void Notes(){
    Add(panel,Pair(T("高亮与笔记",16,ink,true),Btn("写笔记",()=>EditNote(null),"main","\uE710",10,13)),17,10);
    if(P.Notes.Count==0){
      Add(panel,T("拖选一段原文，点击下方的“高亮”或“笔记”。也可以直接给当前页写一条笔记。",14,gray),8,9);
      if(P.Demo)Add(panel,Box(T("为什么要区分建模集、内部验证集和外部验证集的 AUC？",13.5,accent),pale,13,11),4);return;
    }
    foreach(var note in P.Notes){
      var n=note;var item=Stack();
      Add(item,Pair(Btn(P.Label(n.Page),()=>GoNote(P,n),"link","",3,13),Group(Icon("\uE70F","编辑笔记",()=>EditNote(n)),Icon("\uE74D","删除笔记",()=>{
        if(MessageBox.Show(this,"确定删除这条笔记及高亮吗？","PaperMind",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)==MessageBoxResult.Yes){P.Notes.Remove(n);AfterNote();}
      }))),7,7);
      if(n.Quote!=""){
        var excerpt=Click(T(Shelf.Clip(Shelf.Clean(n.Quote),550),13.5,"#594923"),()=>GoNote(P,n),"#FFF6DB","none",10,9,true);
        excerpt.ToolTip="回到对应页面";Add(item,excerpt,0,7);
      }
      if(n.Text!="")Add(item,NoteText(n.Text,14),2,5);
      Add(item,Pair(T(n.Created,11.5,muted),Btn("复制",()=>Copy((n.Quote+"\n"+n.Text).Trim()),"link","",4,12.5)),1,10);Add(panel,Edge(item,0,1));
    }
  }
  public void EditNote(Note existing){
    if(P==null)return;
    var n=existing??new Note{Page=P.Page,Start=start,Count=length,Quote=selection,Ranges=extraRanges};var s=M(Stack(),22,18);
    if(n.Quote!="")Add(s,Box(T(Shelf.Clip(Shelf.Clean(n.Quote),520),13.5,"#665024"),"#FFF6D8",11,7),0,13);
    var text=Input(n.Text,14,true);text.Height=150;
    Add(s,Hint(text,"写下你的理解、疑问或与课题的联系…"));
    var error=T("",12,amber);Add(s,error,4);
    Add(s,Actions("保存笔记",()=>{
     if(text.Text.Trim()==""&&string.IsNullOrWhiteSpace(n.Quote)){error.Text="请输入笔记内容。";return;}
     n.Text=text.Text.Trim();if(existing==null)P.Notes.Insert(0,n);ClosePopup();AfterNote();
    }),14,4);Popup((existing==null?"添加笔记":"编辑笔记")+"   ·   "+P.Label(n.Page),s,560,()=>{});text.Focus();
  }
  static string SafeName(string s){
    foreach(char ch in Path.GetInvalidFileNameChars())s=s.Replace(ch,'-');return Shelf.Clip(s,72).TrimEnd(' ','.');
  }
  public void Export(){
    if(Mode==4){ExportCatalog();return;}if(Mode==3){ExportNotebook();return;}
    if(Dual){ExportBilingual();return;}
    if(Mode==1){ExportCSV();return;}
    if(P==null){Notice("请先导入一篇文献。",true);return;}
    Output(SafeName(P.Title)+"-精读笔记.md","Markdown 笔记|*.md",Shelf.Markdown(P));
  }
  void Output(string name,string filter,string content){
   var d=new SaveFileDialog{Title="选择导出位置",FileName=name,Filter=filter,AddExtension=true,OverwritePrompt=true};
   if(d.ShowDialog(this)!=true||!ProtectOutput(d.FileName))return;
   string tmp=d.FileName+"."+Guid.NewGuid().ToString("N")+".tmp";
   try{
     File.WriteAllText(tmp,content,new UTF8Encoding(true));
     if(File.Exists(d.FileName))File.Replace(tmp,d.FileName,null);else File.Move(tmp,d.FileName);
     Notice("已导出至 "+d.FileName);
   }catch(Exception ex){Notice("无法导出。"+ex.GetBaseException().Message,true);}
   finally{try{if(File.Exists(tmp))File.Delete(tmp);}catch{}}
  }
  public void Help(){
   var v=M(Stack(),24,19);
   Action<string,string> section=(title,bodyText)=>{Add(v,T(title,14.5,ink,true),3,4);Add(v,T(bodyText,13.5,gray),0,14);};
   Add(v,Pair(T("PaperMind  "+DesktopUpdate.Version,14,ink,true),Btn("软件更新",Updates,"outline","\uE895",10,13)),0,13);
     section("第一步    /    文献库","点击“导入 PDF”或拖入文件，支持多选。排序菜单旁可切换列表与封面。点“继续阅读”回到上次打开的页码。用“导入目录”读取一个文件夹的顶层 PDF。勾选后点“整理”，可批量分组、加标签、标为已读。点击文献名打开，点击“双语”直接看中英对照。进度按打开过的不同页数计算，读完可手动标记。");
   section("双语阅读    /    Ctrl+D","拖动中线预览宽度，松手后调整两页，双击等宽。F9 左右互换，F8 专注中文或恢复对照。专注中文时，右侧可切换精读卡、笔记和 AI 助手。点“收起侧栏”放大译文，点“展开侧栏”恢复。栏宽和顺序自动记住。页码左边可开关缩略图。点击中文核对原文，拖选后可按 Ctrl+C 复制。Alt+A 切换段落英文。Ctrl+S 可按范围导出等宽原版对照、仅中文或段落对照。译文放不下时，点“查看补排”定位到页末。导出时会附上对应续页。请核对图表、公式和数字。");
   section("翻译全文","默认只译当前页。点击“翻译全文”后可边翻页边阅读，支持暂停和继续。进度条按实际处理的页数和段数更新。保留原文的页面会单独计数。完成后点“导出全文”保存 PDF。在线引擎使用授权额度或按量计费。");
   section("术语与引擎","从“术语表”或“双语阅读”进入设置，可指定自己的固定译法。默认使用内置离线模型。若主动切换到本机 Ollama，所需文本将发给本机服务，重启后恢复内置模型。");
   section("划词翻译    /    英译中","双击英文单词或拖选一段英文，松开鼠标后查看译文。打开“自动划译”后生效。也可点击底部“翻译”或按 Ctrl+T。Esc 收起弹窗。“存为笔记”会同时保存原文、译文与页码。单次最多 3,000 字符。使用内置离线模型时，首次翻译句子会解压约 160 MB 本机组件，不上传原文。");
   section("与 Zotero 配合","在 Zotero 的附件菜单点“显示文件”，把 PDF 拖入 PaperMind。要补全资料，可在 Zotero 中右键选中条目，导出 UTF-8 的 RIS 文件，再点本软件文献库的“Zotero”预览。只处理 DOI 一一匹配且由你勾选的条目。这里不写回 Zotero，不改动原 PDF。移动文件后重新导入同一 PDF 即可恢复关联。");
   section("在原文里查证","按 ← → 翻页，输入页码后回车跳转。Ctrl+滚轮缩放。Ctrl+F 可查找当前文献或全库。拖选原文后按 Ctrl+C 复制，Ctrl+N 记笔记，Ctrl+B 增减页书签。双语阅读会尝试识别无文字层的英文扫描件，复杂版式的文本顺序请结合版面核对。");
   section("笔记与导出    /    Ctrl+S","在“笔记”中搜索多篇论文的译文、书签、高亮或笔记。点击摘录回到相应页面。Ctrl+S 在笔记页导出筛选结果，在阅读页导出单篇精读笔记，在文献对比页导出 CSV，在文献库导出 RIS。自动摘录按关键词定位，需要对照原文确认。示例导读的页码仅指向导读。");
   section("备份与迁移","原 PDF 保留原位。文献库点击“备份与恢复”，跨电脑迁移请勾选附带 PDF。恢复时保留已有数据并合并新增笔记。请仅打开可信文件。本地资料及 ZIP 均未加密，请勿放入可识别患者的资料。首次保存 1.x 的旧索引前会在下方目录复制一份。请勿交替使用旧版。");
   var path=Input(Store.Home,12.5);path.IsReadOnly=true;Add(v,path,0,12);
   section("AI 翻译","点右上角“AI 翻译”或按 Ctrl+, 选择接口。ChatGPT 和 DeepSeek 默认同时处理最多两组段落。遇到限流时可关闭并行加速。DeepSeek 需要单独的 API Key，可选择 Flash 或 V4 Pro，按量计费。文献问答沿用原有设置。");
   section("使用 ChatGPT 会员","从“AI 翻译”选择 ChatGPT，在系统浏览器完成授权。选择账号可用的模型后，可以只用于问答，也可以启用在线翻译。可用模型和用量以授权结果为准，额度不足时停止。登录凭据由 Windows 当前用户加密保存。加密不可用时只保留到软件关闭。");
   section("有道智云","在“AI 翻译”里选择“有道翻译”，点“检测有道连接”。检测只检查接口可达性，不发送应用凭据或论文。密钥已设置时会自动沿用。需要时可切换连接方式，点击“使用通用翻译”或“使用医学翻译”生效。把 ChatGPT 设为仅用于问答会保留有道翻译。遇到 411 或 412 时请等待倒计时，中途可以取消。持续限流会暂停，请稍后点“继续本页”或“继续翻译”。");
   section("在线翻译","划词后按 Ctrl+T 发送选区，勾选“选中即发送”可开启自动发送。双语模式会在翻页时发送相应页面的文字。导出时只处理指定的范围。重复译文优先使用本地缓存。重启后恢复离线。也可选有道智云，需自备应用凭据，医学领域需要相应权限。请勿发送敏感信息。");
   section("AI 助手    /    连续精读","在阅读页或专注中文时打开右侧 AI 助手。点输入框上方的范围选择选区、当前页、指定页、全文检索或多篇对比。相机按钮可框选原页图表，需要支持图片的模型。点“智能精读”选择学习任务。右上角齿轮可以设置讲解程度和可选的课题背景。");
   section("发送和核对","连接模型后，点蓝色上箭头或按 Enter 发送，Shift + Enter 换行。点“发送预览”检查文字和图片。全文检索按关键词挑选，材料最多 2 万字。连续追问最多附上同一会话、同一账号或本机的 8 轮问答片段。用加号新建会话，从“本篇问答”切换。");
   section("阅读回答","支持 Markdown、表格和常用公式。点放大图标查看长回答或 Markdown 原文。点有效的 [S1] 等编号回到材料出处，点“材料”核对各片段。编号只对应本轮材料，请自行验证结论。编辑和重新生成会保留旧回答。");
   Add(v,Pair(T("PaperMind  4.2.1   /   Windows x64",12.5,muted),Group(Btn("导出源码",SaveSource,"small"),Btn("第三方许可",()=>Info("第三方组件与开源许可",Encoding.UTF8.GetString(Pdf.Resource("licenses",true))),"link"))));
   Popup("使用说明",v,620);
  }
 }
}
