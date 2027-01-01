using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;

namespace PaperMind{
 public class Citation{
    public string Title="",Journal="",Year="",Doi="";
    public readonly List<string> Authors=new List<string>(),Keywords=new List<string>();
    public static string Identifier(string value){
      string v=Regex.Replace((value??"").Trim(),@"^(?:(?:https?://)?(?:dx\.)?doi\.org/|doi\s*:\s*)","",RegexOptions.IgnoreCase).Trim().TrimEnd('.',',',';');
      return Regex.IsMatch(v,@"^10\.\d{4,9}/\S+$")?v.ToLowerInvariant():"";
    }
    public static List<Citation> Read(string input){
       var records=new List<Citation>();Citation r=null;
       using(var reader=new StringReader(input.TrimStart('\ufeff'))){
        for(string line;(line=reader.ReadLine())!=null;){
          if(line.Length>64000)continue;
          var match=Regex.Match(line,@"^\s*([A-Za-z0-9]{2})\s{1,4}-\s*(.*)$");if(!match.Success)continue;
          string tag=match.Groups[1].Value.ToUpperInvariant(),v=Shelf.Clean(match.Groups[2].Value);
          if(tag=="TY"){r=new Citation();continue;}
          if(r==null)continue;
          if(tag=="ER"){records.Add(r);r=null;continue;}
          if(v=="")continue;
          switch(tag){
            case "DO":r.Doi=Identifier(v);break;
            case "UR":if(r.Doi=="")r.Doi=Identifier(v);break;
            case "TI":r.Title=Shelf.Clip(v,1200);break;
            case "T1":case "CT":if(r.Title=="")r.Title=Shelf.Clip(v,1200);break;
            case "JO":case "JF":r.Journal=Shelf.Clip(v,380);break;
            case "T2":case "JA":case "J2":if(r.Journal=="")r.Journal=Shelf.Clip(v,380);break;
            case "PY":case "Y1":case "DA":if(r.Year==""||tag=="PY")r.Year=Regex.Match(v,@"\b(?:1[5-9]|20|21)\d{2}\b").Value;break;
            case "A1":case "AU":if(r.Authors.Count<1000)r.Authors.Add(Shelf.Clip(v,260));break;
            case "KW":if(r.Keywords.Count<180)r.Keywords.Add(Shelf.Clip(v,200));break;
          }
        }
       }
       return records;
    }
    public static Dictionary<Paper,Citation> Pairs(IEnumerable<Paper> papers,List<Citation> citations){
       var refs=citations.Where(c=>c.Doi!="").GroupBy(c=>c.Doi).Where(g=>g.Count()==1&&g.Any(c=>c.Title!=""||c.Authors.Count>0||c.Year!=""||c.Journal!="")).ToDictionary(g=>g.Key,g=>g.First());
       var pairs=new Dictionary<Paper,Citation>();
       foreach(var g in papers.Where(p=>!p.Demo).GroupBy(p=>Identifier(p.Doi))){
         Citation c;if(g.Count()==1&&refs.TryGetValue(g.Key,out c))pairs.Add(g.First(),c);
       }
       return pairs;
    }
    public void Apply(Paper p,bool keywords){
       if(Identifier(p.Doi)==""||Identifier(p.Doi)!=Doi)throw new InvalidDataException("文献 DOI 已变动，请重新核对。");
       if(Title!="")p.Title=Title;
       if(Authors.Count>0){p.By=string.Join("；",Authors);p.NamedAuthors=true;}
       if(Year!="")p.Year=Year;if(Journal!="")p.Journal=Journal;
       if(keywords)p.Tags=Reader.TagText(p.Tags+"，"+string.Join("，",Keywords));
    }
    public static string Export(IEnumerable<Paper> papers){
      var b=new StringBuilder();
      Action<string,string> field=(tag,s)=>{if(!string.IsNullOrWhiteSpace(s))b.AppendLine(tag+"  - "+Shelf.Clean(s));};
      foreach(var p in papers.Where(p=>!p.Demo)){
       field("TY","JOUR");field("TI",p.Title);
       field("DO",Identifier(p.Doi)==""?p.Doi:Identifier(p.Doi));field("JO",p.Journal);field("PY",p.Year);
       if(p.NamedAuthors){foreach(var a in Regex.Split(p.By,@"[;；\r\n]+"))field("AU",a);}
       else field("N1",p.By);
       foreach(var t in Reader.Tags(p.Tags))field("KW",t);
       b.AppendLine("ER  - ").AppendLine();
      }
      return b.ToString();
    }
 }
 public partial class Reader{
    public void ReferencesDialog(){
       var form=M(Stack(),23,17);
       Add(form,T("从 Zotero 补全文献信息",16,ink,true),0,6);
       Add(form,T("先把 PDF 导入文献库。在 Zotero 选中这些条目，右键导出为 RIS（UTF-8）。选择文件后会列出 DOI 一一对应的记录，你可以逐项确认。",13.5,gray),0,10);
       var msg=T("",13,amber);
       Add(form,Btn("选择 RIS 并预览",()=>{
          if(busy)return;
          var dialog=new OpenFileDialog{Filter="RIS 题录|*.ris|文本|*.txt",Title="选择导出的 RIS 文件"};
          if(dialog.ShowDialog(this)!=true)return;
          try{
            if(new FileInfo(dialog.FileName).Length>16*1024*1024)throw new IOException("文件超过 16 MB，请分批导出题录。");
            var entries=Citation.Read(File.ReadAllText(dialog.FileName,new UTF8Encoding(false,true)));
            if(entries.Count==0){msg.Text="未找到有效 RIS 记录，请核对文件格式。";return;}
            PreviewReferences(entries);
          }catch(DecoderFallbackException){msg.Text="请以 UTF-8 编码重新导出这个 RIS 文件。";}
           catch(Exception e){msg.Text=e.GetBaseException().Message;}
       },"main"),0,4);Add(form,msg,1,10);
       Add(form,Edge(null,0,1),2,14);Add(form,T("导出文献目录",16,ink,true),0,6);
       Add(form,T("优先导出勾选项。未勾选时导出当前筛选结果，跳过示例。以期刊论文格式写入题名、DOI、标签和已确认的作者、期刊、年份。未拆分的作者资料在备注里。",13.5,gray),0,10);
       Add(form,Btn("导出 RIS",()=>{ClosePopup();ExportCatalog();},"outline"),0,10);
       Add(form,T("文件交换在本机完成，不会连接或修改 Zotero 数据库。",12.8,teal),5,1);
       Popup("Zotero 与 RIS",form,530);
    }
    public void PreviewReferences(List<Citation> entries){
       var matches=Citation.Pairs(Store.Data.Papers,entries);
       var shell=M(new DockPanel(),23,18);var head=Stack();
       Add(head,T("共 "+entries.Count+" 条题录，唯一匹配 "+matches.Count+" 份文献",16,ink,true),0,6);
       Add(head,T("仅采用勾选条目的非空资料，会替换本机对应字段。缺少 DOI、重复匹配或未导入 PDF 的条目会跳过。请核对题名。",13.5,gray),0,10);
       var keywords=new CheckBox{Content="把关键词追加为标签",VerticalContentAlignment=VerticalAlignment.Center,FontSize=13};
       var selected=new HashSet<Paper>();
       var apply=Btn("应用选择",()=>{},"main");apply.IsEnabled=false;
       var opts=new List<CheckBox>();var choose=Btn("全选",()=>{foreach(var b in opts)b.IsChecked=true;},"link");
       Add(head,Pair(keywords,Group(choose,Btn("清空",()=>{foreach(var b in opts)b.IsChecked=false;},"small"))),0,9);
       At(shell,head);
       At(shell,Pair(T("仅更新文献资料，保留笔记与进度。",12.5,teal),Group(M(Btn("取消",ClosePopup),7),apply)),Dock.Bottom);
       var rows=Stack();shell.Children.Add(Scroll(rows));
       if(matches.Count==0)Add(rows,T("暂无匹配。在文献库点击“编辑”，核对每篇论文的 DOI 后重试。",14,gray),15);
       foreach(var pair in matches){
          var p=pair.Key;var c=pair.Value;var col=Stack();
          var tick=new CheckBox{Content=T(c.Doi,13,accent,true),VerticalContentAlignment=VerticalAlignment.Center};
          opts.Add(tick);Add(col,tick,1,7);
          Add(col,T("原资料    "+Shelf.Clip(p.Title+"   "+p.Credit,290),12.8,gray),0,5);
          if(c.Title!="")Add(col,T(c.Title,14,ink,true),0,4);
          Add(col,T(Shelf.Clip(string.Join("；",c.Authors),156)+"    "+c.Journal+"    "+c.Year,13,gray));
          if(c.Keywords.Count>0)Add(col,T(Shelf.Clip(string.Join(" · ",c.Keywords),160),12.3,teal),3);
          RoutedEventHandler change=delegate{if(tick.IsChecked==true)selected.Add(p);else selected.Remove(p);apply.IsEnabled=selected.Count>0;};
          tick.Checked+=change;tick.Unchecked+=change;
          Add(rows,Box(col,white,13,7,line),0,10);
       }
       apply.Click+=delegate{
          foreach(var p in selected)matches[p].Apply(p,keywords.IsChecked==true);
          ClosePopup();RefreshList();if(P!=null)Panels();Library();if(Save())Notice("已补全 "+selected.Count+" 份文献资料。");
       };
       Popup("核对 RIS 匹配结果",shell,685,null,true);
    }
 }
}
