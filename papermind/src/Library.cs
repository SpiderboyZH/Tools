using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Microsoft.Win32;
using UI=System.Windows.FrameworkElement;
namespace PaperMind{
 public partial class Reader{
  string libraryGroup="",libraryTag="",libraryFilter="",libraryQuery="",noteQuery="",noteFilter="";
  int sortBy;bool compactNav;
  readonly HashSet<string> checkedIds=new HashSet<string>();
  readonly string[] sorts={"最近阅读","最近导入","按标题","笔记最多"};
  public static string[] Tags(string text){
   return Regex.Split(text??"",@"[,，;；、#\r\n]+").Select(Shelf.Clean).Where(t=>t!="").Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
  }
  public static string TagText(string s){return string.Join("，",Tags(s));}
  public static bool Has(Paper paper,string term){
    return (paper.Title+" "+paper.Credit+" "+paper.Doi+" "+paper.Group+" "+paper.Tags+" "+paper.FilePath).IndexOf(term.Trim(),StringComparison.OrdinalIgnoreCase)>=0;
  }
  static bool MatchFilter(Paper paper,string f){
    switch(f){
       case "我的收藏":return paper.Star;
       case "待读":return !paper.Done&&paper.Visited.Count==0;
       case "阅读中":return !paper.Done&&paper.Visited.Count>0;
       case "已读完":return paper.Done;
       case "有笔记":return paper.Notes.Count>0;
       case "未分组":return paper.Group=="";
       default:return true;
    }
  }
  void ReadTouch(){
   if(P==null||Document==null||initialOpen)return;
   if(!P.Visited.Contains(P.Page))P.Visited.Add(P.Page);
   P.LastRead=DateTime.UtcNow.Ticks;Touch();
  }
  bool initialOpen=true;
  public void HomeOpen(Paper paper,bool translate=false){
   if(paper==null)return;
   if(P!=paper||Document==null)Open(paper);
   else{Navigate(0);ReadTouch();RefreshList();}
   if(translate&&Document!=null)ToggleDual();
  }
  public void FilterShelf(string f,string group="",string tag=""){
   libraryFilter=f;libraryGroup=group;libraryTag=tag;libraryQuery="";checkedIds.Clear();Navigate(4);
  }
  public List<Paper> FilteredPapers(){
    var matches=Store.Data.Papers.Where(p=>Has(p,libraryQuery)&&MatchFilter(p,libraryFilter)&&(libraryGroup==""||p.Group==libraryGroup)&&(libraryTag==""||Tags(p.Tags).Contains(libraryTag,StringComparer.OrdinalIgnoreCase)));
    if(sortBy==2)matches=matches.OrderBy(p=>p.Title,StringComparer.CurrentCultureIgnoreCase);
    else if(sortBy==3)matches=matches.OrderByDescending(p=>p.Notes.Count);
    else if(sortBy==0)matches=matches.OrderByDescending(p=>p.LastRead);
    return matches.ToList();
  }
  Button Selector(string name,string glyph,int count,bool picked,Action fn){
    var head=Gr(26,-1,0);
    var icon=Symbol(glyph,17,picked?white:name=="我的收藏"?"#CB7800":name=="已读完"?"#15805F":accent);
    icon.HorizontalAlignment=HorizontalAlignment.Left;Col(head,icon,0);
    Col(head,Single(name,14,picked?white:ink,picked),1);
    Col(head,Single(count.ToString(),12.5,picked?"#F2F7FF":muted),2);
    var b=Click(head,fn,picked?blue:"none","none",11,6,true);
    b.ToolTip=name;b.Tag=name;System.Windows.Automation.AutomationProperties.SetName(b,name);return b;
  }
  static Border ProgressLine(Paper p){
    double v=p.Done?1:Math.Min(1,p.Visited.Distinct().Count()/(double)Math.Max(1,p.Pages));
    var g=Gr(-Math.Max(.00001,v),-Math.Max(.00001,1-v));var bar=Box(null,p.Done?teal:accent,0,2);if(v==0)bar.Visibility=Visibility.Collapsed;Col(g,bar,0);
    var b=Box(g,"#E7E9EE",0,2);b.Height=4;b.ToolTip="已打开 "+p.Visited.Count+" / "+p.Pages+" 页。可在精读卡手动标为已读。";return b;
  }
  public void Library(){
    var outer=Gr(216,-1);body.Child=outer;outer.Background=B(white);
    var left=new DockPanel();Col(outer,Edge(left,0,0,1,0,railColor),0);
    var tools=Stack();
    Action<string,string,Action> source=(name,glyph,fn)=>{
      var b=Btn(name,fn,"small",glyph,9,13.5);b.HorizontalContentAlignment=HorizontalAlignment.Left;b.Padding=new Thickness(10,5,10,5);Add(tools,b,1,0);
    };
    source("导入目录","\uE8DA",ImportFolder);source("Zotero","\uE89A",ReferencesDialog);source("备份与恢复","\uE896",BackupDialog);
    At(left,Edge(M(tools,12,11),0,1,0,0,railColor),Dock.Bottom);
    var rail=Stack();left.Children.Add(Scroll(M(rail,12)));
    var docs=Store.Data.Papers;var n=docs.Count;
    Add(rail,M(T("文献库",12.5,muted,true),10),18,7);
    var bins=new[]{"全部文献","我的收藏","待读","阅读中","已读完","有笔记"};
    var glyphs=new[]{"\uE8F1","\uE734","\uE823","\uE82D","done","\uE70B"};
    for(int i=0;i<bins.Length;i++){
      string key=i==0?"":bins[i];Add(rail,Selector(bins[i],glyphs[i],docs.Count(p=>MatchFilter(p,key)),libraryFilter==key&&libraryGroup==""&&libraryTag=="",()=>FilterShelf(key)),1,1);
    }
    Add(rail,M(T("分组",12.5,muted,true),9),21,6);
    Add(rail,Selector("未分组","\uE8DA",docs.Count(p=>p.Group==""),libraryFilter=="未分组",()=>FilterShelf("未分组")));
    foreach(var group in docs.Where(p=>p.Group!="").GroupBy(p=>p.Group).OrderBy(g=>g.Key)){
       string k=group.Key;Add(rail,Selector(k,"\uE8DA",group.Count(),libraryGroup==k,()=>FilterShelf("",k)),1,1);
    }
    Add(rail,M(T("标签",12.5,muted,true),9),19,6);
    var tags=new WrapPanel();foreach(string tag in docs.SelectMany(p=>Tags(p.Tags)).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(t=>t)){
      var t=Btn(tag,()=>FilterShelf("","",tag),tag==libraryTag?"tab":"outline","",8,12.5);t.Padding=new Thickness(7,3,7,3);t.Margin=new Thickness(0,0,5,6);t.MaxWidth=153;t.ToolTip=tag;tags.Children.Add(t);
    }
    if(tags.Children.Count==0)Add(rail,M(T("选中文献后可添加标签",12,muted),9),0,11);else Add(rail,M(tags,7),2,12);
    var screen=new DockPanel();Col(outer,M(screen,26,18),1);
    var title=libraryGroup!=""?libraryGroup:libraryTag!=""?"# "+libraryTag:libraryFilter!=""?libraryFilter:"全部文献";
    var search=Input(libraryQuery,13.5);var prompt=SearchField(search,"搜索标题、作者或 DOI",245);
    var sort=new ComboBox{ItemsSource=sorts,SelectedIndex=sortBy,Width=106,VerticalContentAlignment=VerticalAlignment.Center,FontSize=13,Height=34,Margin=new Thickness(8,0,0,0)};
    var views=Group(ViewButton("列表视图","rows",false),ViewButton("封面视图","grid",true));
    var top=Pair(Single(title,26,ink,true),Group(prompt,sort,M(SegmentTray(views),9)));
    At(screen,M(top,0,3));
    var mainList=Stack();var scroll=Scroll(mainList);
    var toolbar=Gr(0,-1,0);var count=Single("",12.7,gray);
    var selectAll=new CheckBox{Content=count,VerticalAlignment=VerticalAlignment.Center,VerticalContentAlignment=VerticalAlignment.Center,ToolTip="全选当前结果或取消全选"};
    Col(toolbar,selectAll,0);
    Func<List<Paper>> chosen=()=>FilteredPapers().Where(p=>checkedIds.Contains(p.Id)).ToList();
    var organize=Btn("整理",()=>Batch(chosen()),"tab","",12,12.5);
    var compare=Btn("对比",()=>{var selected=chosen();if(selected.Count<2)return;compareIds=new HashSet<string>(selected.Select(p=>p.Id));compared=true;Navigate(1);},"tab","",12,12.5);
    var bulk=Group(organize,M(compare,6));bulk.HorizontalAlignment=HorizontalAlignment.Left;
    Col(toolbar,M(bulk,15),1);
    var deep=Btn("全文检索",()=>Search(true),"link","\uE721",3,13);
    Col(toolbar,deep,2);
    toolbar.Height=34;At(screen,M(toolbar,2,9));screen.Children.Add(scroll);
    screen.SizeChanged+=delegate{prompt.Width=screen.ActualWidth<680?176:screen.ActualWidth<800?212:245;};
    var duplicates=new HashSet<string>(docs.Where(p=>Citation.Identifier(p.Doi)!="").GroupBy(p=>Citation.Identifier(p.Doi),StringComparer.OrdinalIgnoreCase).Where(g=>g.Count()>1).Select(g=>g.Key),StringComparer.OrdinalIgnoreCase);
    Action update=()=>{
      int k=chosen().Count,available=FilteredPapers().Count;Reveal(bulk,k>0);organize.IsEnabled=k>0;compare.IsEnabled=k>1;selectAll.IsChecked=k>0&&k==available;
      count.Text=k>0?"已选 "+k+" 份":"共 "+available+" 份";
    };
    Action draw=()=>{
      var listDocs=FilteredPapers();mainList.Children.Clear();update();scroll.ScrollToTop();
      if(P!=null&&libraryQuery==""&&libraryFilter==""&&libraryGroup==""&&libraryTag==""){
        Add(mainList,ResumeBanner(P),3,19);
      }
      if(listDocs.Count==0){
        var empty=Stack();Add(empty,T(n==0?"欢迎使用 PaperMind":"没有匹配的文献",18,ink,true),0,8);
        Add(empty,T(n==0?"把论文 PDF 拖入窗口，或从上方导入整个目录。":"可切换分组或清空搜索条件。",14,gray),0,14);
        Add(empty,Btn(n==0?"导入 PDF":"查看全部文献",()=>{if(n==0)Choose();else FilterShelf("");},"outline"));
        Add(mainList,Box(empty,white,25,10,line));return;
      }
      Action<Paper> star=p=>{p.Star=!p.Star;RefreshList();Save();Library();};
      Func<Paper,CheckBox> pick=p=>{
         var tick=new CheckBox{IsChecked=checkedIds.Contains(p.Id),VerticalAlignment=VerticalAlignment.Center,ToolTip="选择这份文献"};
         tick.Click+=delegate{if(tick.IsChecked==true)checkedIds.Add(p.Id);else checkedIds.Remove(p.Id);update();};return tick;
      };
      if(coverView){
        var tiles=new System.Windows.Controls.Primitives.UniformGrid{Columns=3};
        tiles.SizeChanged+=delegate{tiles.Columns=Math.Max(2,Math.Min(7,(int)Math.Floor(tiles.ActualWidth/220)));};
        foreach(var item in listDocs)tiles.Children.Add(CoverTile(item,pick(item),star,duplicates.Contains(Citation.Identifier(item.Doi)),scroll));
        Add(mainList,tiles);return;
      }
      var surface=Stack();var header=Gr(67,-1,105,138);
      Col(header,Single("标题与出处",12.5,muted,true),1);Col(header,M(T("阅读进度",12.5,muted,true),7),2);
      var actions=T("操作",12.5,muted,true);actions.HorizontalAlignment=HorizontalAlignment.Center;Col(header,actions,3);
      Add(surface,Box(M(header,8,7),bg,0,9),0,2);
      foreach(var paper in listDocs){
        var p=paper;var row=Gr(27,40,-1,105,138);Col(row,pick(p),0);
        var tile=Box(Symbol(p.Demo?"\uE82D":"\uE8A5",18,p.Demo?accent:"#C64C42"),p.Demo?pale:"#FFF0ED",0,9);
        tile.Width=tile.Height=32;tile.HorizontalAlignment=HorizontalAlignment.Left;Col(row,tile,1);
        var label=Stack();label.VerticalAlignment=VerticalAlignment.Center;
        var name=T(p.Title,15,ink,true);name.TextTrimming=TextTrimming.CharacterEllipsis;name.MaxHeight=50;name.UseLayoutRounding=false;Add(label,name,0,3);
        Add(label,Single((p.Demo?"导读   ·   ":"")+Byline(p),12.5,muted));
        var infoLine=new WrapPanel();
        Action<UI> pill=v=>{v.Margin=new Thickness(0,0,6,2);infoLine.Children.Add(v);};
        if(duplicates.Contains(Citation.Identifier(p.Doi)))pill(Badge("相同 DOI",amber,"#FFF2DF"));
        if(p.Group!="")pill(Badge(Shelf.Clip(p.Group,19),accent,pale));
        foreach(var tag in Tags(p.Tags).Take(3))pill(Badge(Shelf.Clip(tag,16),gray,bg));
        if(infoLine.Children.Count>0)Add(label,infoLine,5);
        var open=Click(label,()=>HomeOpen(p),"none","none",3,5,true);open.ToolTip=p.Title+"\n"+p.Doi;Col(row,open,2);
        var stat=Stack();stat.VerticalAlignment=VerticalAlignment.Center;
        Add(stat,T(ReadingLabel(p),12.3,p.Done?teal:gray),0,6);Add(stat,ProgressLine(p));
        Col(row,M(stat,7),3);
        var links=Group(Icon(p.Star?"\uE735":"\uE734",p.Star?"取消收藏":"收藏",()=>star(p),p.Star?"#D18900":gray),
          Btn("双语",()=>HomeOpen(p,true),"link","",3,12.8),Icon("\uE70F","编辑",()=>EditMetadata(p)),Icon("\uE712","文献菜单",()=>PaperMenu(p)));
        links.HorizontalAlignment=HorizontalAlignment.Center;links.VerticalAlignment=VerticalAlignment.Center;Col(row,links,4);
        Add(surface,Edge(M(row,8,9),0,0,0,1));
      }
      Add(mainList,surface,0,12);
    };
    search.TextChanged+=delegate{libraryQuery=search.Text;checkedIds.Clear();draw();};
    sort.SelectionChanged+=delegate{sortBy=sort.SelectedIndex;draw();};
    selectAll.Click+=delegate{checkedIds.Clear();if(selectAll.IsChecked==true)foreach(var item in FilteredPapers())checkedIds.Add(item.Id);draw();};draw();
    Notice(Engine.Online?"当前启用 "+Engine.Provider+"。点击“双语”会发送当页文字。":"勾选文献可批量整理或对比。");
  }
  void ImportFolder(){
    if(busy)return;
    using(var d=new System.Windows.Forms.FolderBrowserDialog()){
      d.Description="选择包含论文 PDF 的文件夹，仅读取当前层";d.ShowNewFolderButton=false;
      if(d.ShowDialog()!=System.Windows.Forms.DialogResult.OK)return;
      string[] files;try{files=Directory.GetFiles(d.SelectedPath,"*.pdf",SearchOption.TopDirectoryOnly);}catch(Exception ex){Notice("无法读取所选文件夹。"+ex.Message,true);return;}
      if(files.Length==0){Notice("此文件夹顶层没有 PDF。",true);return;}ImportFiles(files);
    }
  }
  public void Batch(List<Paper> selected){
    if(selected.Count==0)return;
    var s=M(Stack(),21,16);Add(s,T("整理 "+selected.Count+" 份文献",16,ink,true),0,7);
    Add(s,T("未填写的项目保持原样。分组只影响本地文献库，文件位置不变。",13,gray),0,16);
    var group=Input();var tags=Input();var method=new ComboBox{ItemsSource=new[]{"保留阅读状态","标为已读完","取消已读标记"},SelectedIndex=0,Height=34,Padding=new Thickness(8,4,6,4)};
    Add(s,T("移动到分组",13,ink,true),0,6);Add(s,Hint(group,"输入已有或新的分组名"));
    Add(s,T("追加标签",13,ink,true),13,6);Add(s,Hint(tags,"多个标签用逗号分隔"));
    Add(s,method,13,5);Add(s,Actions("应用",()=>{
      foreach(var p in selected){if(!string.IsNullOrWhiteSpace(group.Text))p.Group=Shelf.Clean(group.Text);
       p.Tags=TagText(p.Tags+"，"+tags.Text);if(method.SelectedIndex>0)p.Done=method.SelectedIndex==1;}
      ClosePopup();RefreshList();checkedIds.Clear();Save();FilterShelf("");
    }),14);Popup("批量整理",s,480,()=>{});
  }
  public void PaperMenu(Paper p){
    var menu=M(Stack(),20,15);Add(menu,T(p.Title,15,ink,true),0,10);
    Action<string,Action> link=(name,fn)=>Add(menu,Btn(name,()=>{ClosePopup();fn();},"outline"),3,3);
    link(p.Done?"取消已读标记":"标为已读完",()=>{p.Done=!p.Done;Save();RefreshList();Library();});
    link("整理分组与标签",()=>Batch(new List<Paper>{p}));
    link("导出本篇精读笔记",()=>Output(SafeName(p.Title)+"-笔记.md","Markdown|*.md",Shelf.Markdown(p)));
    if(p.Doi!="")link("复制 DOI",()=>Copy(p.Doi));
    if(!p.Demo)link("复制原文件路径",()=>Copy(p.FilePath));
    link("从文献库移出",()=>{if(P!=p)Open(p);Remove();Navigate(4);});Popup("管理文献",menu,405);
  }
 }
}
