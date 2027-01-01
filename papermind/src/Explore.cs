using System;
using System.Linq;
using System.IO;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using UI=System.Windows.FrameworkElement;
namespace PaperMind{
 public partial class Reader{
  HashSet<string> compareIds=new HashSet<string>();bool compared;
  Border table=Box(null);
  List<Paper> Chosen(){return Store.Data.Papers.Where(p=>compareIds.Contains(p.Id)).ToList();}
  void ExportCSV(){
   var docs=Chosen();if(docs.Count==0){Notice("请先勾选文献。",true);return;}
   Output("PaperMind-文献对比.csv","CSV 表格|*.csv",Shelf.CSV(docs));
  }
  public void Compare(){
    if(!compared){compared=true;var real=Store.Data.Papers.Where(p=>!p.Demo).Take(4).ToList();
      foreach(var p in real.Count==0?Store.Data.Papers:real)compareIds.Add(p.Id);}
    var shell=new DockPanel();body.Child=M(shell,28,18);var title=Stack();
    var totalNum=T("",13.5,gray);Add(title,Group(T("文献对比",26,ink,true),M(totalNum,14)));Add(title,T("选择要比较的文献。点击对应的页码，可返回阅读页核对证据。",13,gray),4);
    var links=Group(Btn("全选",()=>{foreach(var p in Store.Data.Papers)compareIds.Add(p.Id);Compare();},"link"),Btn("清空选择",()=>{compareIds.Clear();Compare();},"small"),M(Btn("导出 CSV",ExportCSV,"main","\uE896",13),6));links.VerticalAlignment=VerticalAlignment.Center;At(shell,Pair(title,links));
    var row=new WrapPanel{Orientation=Orientation.Horizontal};
    foreach(var p in Store.Data.Papers){
      var label=Single((p.Demo?"[导读] ":"")+p.Title,13.5,ink);label.MaxWidth=280;
      var check=new CheckBox{Content=label,IsChecked=compareIds.Contains(p.Id),VerticalContentAlignment=VerticalAlignment.Center,Cursor=Cursors.Hand,ToolTip=p.Title,Padding=new Thickness(5,1,0,1)};
      check.Click+=delegate{if(check.IsChecked==true)compareIds.Add(p.Id);else compareIds.Remove(p.Id);DrawTable(totalNum);};
      var tag=Box(check,white,8,6,line);tag.Margin=new Thickness(0,0,8,7);row.Children.Add(tag);
    }
    var select=Scroll(row);select.Margin=new Thickness(0,16,0,9);select.MaxHeight=100;At(shell,select);
    table=Box(null,white,1,7,line);shell.Children.Add(table);DrawTable(totalNum);
  }
  void DrawTable(TextBlock totalNum){
    var docs=Chosen();totalNum.Text=docs.Count+" / "+Store.Data.Papers.Count+" 份";
    if(docs.Count==0){var msg=T("在上方勾选文献，或导入新的 PDF。",15,gray);msg.HorizontalAlignment=HorizontalAlignment.Center;table.Child=msg;return;}
    var grid=Gr(165);var viewer=Scroll(grid,true);table.Child=viewer;
    foreach(var p in docs)grid.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(1,GridUnitType.Star),MinWidth=275});
    Action fit=()=>{double v=viewer.ViewportWidth;if(v>1){double w=Math.Max(275,Math.Floor((v-166)/docs.Count));for(int i=1;i<=docs.Count;i++)grid.ColumnDefinitions[i].Width=new GridLength(w);}};
    viewer.SizeChanged+=delegate{fit();};viewer.ScrollChanged+=delegate(object sender,ScrollChangedEventArgs e){if(Math.Abs(e.ViewportWidthChange)>0.1)fit();};
    Action<int,int,UI,string> cell=(y,x,c,fill)=>{
      var b=Edge(M(c,15,13),0,0,x==docs.Count?0:1,1,fill);Grid.SetRow(b,y);Col(grid,b,x);
    };
    for(int i=-1;i<Shelf.Fields.Length;i++){
      grid.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});
      cell(i+1,0,T(i<0?"研究维度":Shelf.Fields[i],14,i<0?accent:ink,true),i<0?pale:secondary);
      int j=1;foreach(var p in docs){
        var item=Stack();if(i==-1){
         var title=Click(T(p.Title,15.5,accent,true),()=>{Tab=0;Open(p);},"none","none",0,1,true);
         Add(item,title,0,4);if(p.Credit!="")Add(item,T(Shelf.Clip(p.Credit,190),12.5,gray),0,5);
         Add(item,Badge(p.Demo?"公开摘要导读":"导入原文",teal,mint));
        }else{
          var q=p.Cards[i];Add(item,T(q.Text.Length==0?"待补充":q.Text,14,q.Text.Length==0?muted:ink));
          if(q.Page>0)Add(item,Pair(T(q.Automatic?"自动摘录 · 待核对":"",12,amber),Btn(p.Label(q.Page)+"  ↗",()=>{Tab=0;Open(p,q.Page);if(q.Start>=0)Jump(q.Page,q.Start,q.Count);},"link","",3,12.5)),5,0);
        }
        cell(i+1,j++,item,i<0?pale:white);
      }
    }
  }
  public void Search(bool global,string initial=""){
    if(P==null){Notice("请先导入一篇文献。");return;}var layout=M(new DockPanel(),20,17);
    var input=Input(initial,14);var all=new CheckBox{Content="搜索整个文献库",IsChecked=global,VerticalContentAlignment=VerticalAlignment.Center,Foreground=B(gray),FontSize=13};
    var results=Stack();var statusLine=T("",12.5,muted);var sv=Scroll(results);
    Action go=()=>{
     results.Children.Clear();string q=input.Text.Trim();if(q==""){statusLine.Text="可试试样本量、外部验证、AUC 或 AMH。";return;}
     var papers=all.IsChecked==true?Store.Data.Papers:new List<Paper>{P};
     var found=Store.Find(q,papers);var empty=papers.Count(p=>p.Text==null||p.Text.All(string.IsNullOrWhiteSpace));
     statusLine.Text=(found.Count==0?"未找到匹配。试试更短的词或英文原词。":"匹配 "+found.Count+(found.Count==80?"+":"")+" 页，包含中英文相关词")+(empty>0?"  ·  "+empty+" 份缺少文字层":"");
     foreach(var hit in found){
       var h=hit;var item=Stack();Add(item,Pair(Single(h.Paper.Title,14,ink,true),Badge(h.Paper.Label(h.Page))),0,5);
       Add(item,T(h.Sample,13.5,gray));
       var b=Click(item,()=>{ClosePopup();if(Mode!=0||P!=h.Paper){Tab=0;Open(h.Paper,h.Page);}Jump(h.Page,h.Index,h.Match.Length);},white,line,13,11,true);Add(results,b,1,9);
     }
     sv.ScrollToTop();
    };
    var search=Gr(-1,0);Col(search,Hint(input,"查找原文关键词或短语"),0);Col(search,M(Btn("查找",go,"main","\uE721",16),5),1);
    At(layout,search);At(layout,M(Pair(statusLine,all),2,12));layout.Children.Add(sv);
    input.KeyDown+=delegate(object o,KeyEventArgs e){if(e.Key==Key.Enter){go();e.Handled=true;}};
    all.Click+=delegate{go();};Popup("全文检索",layout,745,null,true);go();input.Focus();input.SelectAll();
  }
  public void Glossary(){
    var shell=new DockPanel();body.Child=M(shell,36,24);var head=Stack();Add(head,T("中英术语表",26,ink,true),0,4);
    Add(head,T("先看术语在研究中的含义，再到文献中查看原句。",13.5,gray));
    var filterTerm=Input();var find=SearchField(filterTerm,"查找中文或英文术语",262);find.VerticalAlignment=VerticalAlignment.Center;
    var actions=Group(Btn("术语与翻译设置",()=>TranslationSettings(),"main","\uE713",12,13),M(find,9));
    actions.VerticalAlignment=VerticalAlignment.Center;At(shell,Pair(head,actions));var rows=Stack();var scroll=Scroll(rows);scroll.Margin=new Thickness(0,18,0,0);shell.Children.Add(scroll);
    Action refresh=()=>{
      rows.Children.Clear();foreach(var row in Terms.All){
        if(string.Join(" ",row).IndexOf(filterTerm.Text.Trim(),StringComparison.OrdinalIgnoreCase)<0)continue;
        var g=Gr(230,-1,0);var name=Stack();Add(name,T(row[0],15,ink,true));Add(name,T(row[1],13,accent),3);Col(g,name,0);
        Col(g,M(T(row[2],14,gray),10),1);Col(g,Btn("全库查找",()=>Search(true,row[0]),"link","\uE721",10,13),2);
        Add(rows,Box(g,white,16,13,line),0,9);
      }
      if(rows.Children.Count==0)Add(rows,T("没有匹配词条。",14,gray));scroll.ScrollToTop();
    };
    filterTerm.TextChanged+=delegate{refresh();};refresh();
  }
 }
}
