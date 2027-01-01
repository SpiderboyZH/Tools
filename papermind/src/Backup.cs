using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
namespace PaperMind{
 public sealed class Portable{
   const string stamp="PaperMind-v2";
   public class Package{public string Format=stamp;public Archive Library;public string PreferredTerms;}
   static void Entry(ZipArchive zip,string name,byte[] data){
     using(var file=zip.CreateEntry(name,CompressionLevel.Fastest).Open())file.Write(data,0,data.Length);
   }
   static byte[] Bytes(ZipArchiveEntry entry,long limit){
     if(entry==null||entry.Length>limit)throw new InvalidDataException("备份缺少必要文件，或文件过大。");
     using(var stream=entry.Open())using(var data=new MemoryStream()){
       byte[] b=new byte[65536];int k;
       while((k=stream.Read(b,0,b.Length))>0){if(data.Length+k>limit||data.Length+k>entry.Length)throw new InvalidDataException("备份长度不符。");data.Write(b,0,k);}
       if(data.Length!=entry.Length)throw new InvalidDataException("备份读取不完整。");return data.ToArray();
     }
   }
   public static int SaveBackup(string path,Archive library,string terms,bool include){
     var tmp=path+"."+Guid.NewGuid().ToString("N")+".work";int missing=0;
     if(library.Papers.Any(p=>string.Equals(path,p.FilePath,StringComparison.OrdinalIgnoreCase)))throw new IOException("请使用不同的备份文件名。");
     try{
       using(var file=new FileStream(tmp,FileMode.CreateNew,FileAccess.Write))using(var zip=new ZipArchive(file,ZipArchiveMode.Create)){
         var contents=new Package{Library=library,PreferredTerms=terms};
         Entry(zip,"papermind.json",Encoding.UTF8.GetBytes(Shelf.Json().Serialize(contents)));
         if(include)foreach(var p in library.Papers.Where(p=>!p.Demo)){
           byte[] data;try{data=p.Bytes();}catch(IOException){missing++;continue;}catch(UnauthorizedAccessException){missing++;continue;}
           Entry(zip,"papers/"+p.Id+".pdf",data);
         }
       }
       if(File.Exists(path))File.Replace(tmp,path,null);else File.Move(tmp,path);return missing;
     }finally{if(File.Exists(tmp))File.Delete(tmp);}
   }
   static void Check(Paper p){
     if(p==null||!Regex.IsMatch(p.Id??"","^[0-9a-f]{64}$")||p.Pages<1||p.Pages>5000||p.Notes==null||p.Cards==null||p.Title==null||p.Cards.Count>Shelf.Fields.Length)throw new InvalidDataException("有文献的记录缺失或不完整。");
     p.Page=Math.Max(1,Math.Min(p.Page,p.Pages));p.By=p.By??"";p.Year=p.Year??"";p.Journal=p.Journal??"";p.Group=p.Group??"";p.Tags=p.Tags??"";p.Doi=p.Doi??"";p.FilePath=p.FilePath??"";p.Guide=p.Guide??"";
     p.Visited=(p.Visited??new List<int>()).Where(i=>i>0&&i<=p.Pages).Distinct().ToList();
     foreach(var n in p.Notes){
       if(n==null||n.Page<1||n.Page>p.Pages||n.Start < -1||n.Start>250000||n.Count<0||n.Count>250000)throw new InvalidDataException("笔记位置不完整。");
       n.Text=n.Text??"";n.Quote=n.Quote??"";n.Created=n.Created??"";
       if(n.Ranges!=null&&n.Ranges.Any(pair=>pair==null||pair.Length!=2||pair[0]<0||pair[1]<1||pair[0]>250000||pair[1]>250000))n.Ranges=null;
     }
     while(p.Cards.Count<Shelf.Fields.Length)p.Cards.Add(new Quote());
     foreach(var c in p.Cards){
       if(c==null||c.Page<0||c.Page>p.Pages||c.Start < -1||c.Start>250000||c.Count<0||c.Count>250000)throw new InvalidDataException("精读卡位置异常。");c.Text=c.Text??"";
     }
     if(p.Demo){if(p.Id!=Pdf.Hash(Pdf.Resource(p.Guide))||p.Pages!=2)throw new InvalidDataException("导读版本不同，无法恢复。");p.FilePath="";}
     else if(!Regex.IsMatch(p.FilePath,@"^[A-Za-z]:\\[^:]+\.pdf$",RegexOptions.IgnoreCase))p.FilePath="";
   }
   public static Package Merge(string path,string home,Archive library){
     var combined=Shelf.Json().Deserialize<Archive>(Shelf.Json().Serialize(library));
     Package data;
     using(var file=File.OpenRead(path))using(var zip=new ZipArchive(file,ZipArchiveMode.Read)){
       data=Shelf.Json().Deserialize<Package>(Encoding.UTF8.GetString(Bytes(zip.GetEntry("papermind.json"),64L*1024*1024)));
       if(data==null||data.Format!=stamp||data.Library==null||data.Library.Papers==null||data.Library.Schema>2)throw new InvalidDataException("无法识别为 PaperMind 2.0 或 3.0 备份。");
       foreach(var p in data.Library.Papers)Check(p);
       string dir=Path.Combine(home,"restored");
       foreach(var p in data.Library.Papers){
         var old=combined.Papers.FirstOrDefault(t=>t.Id==p.Id);
         var pdf=zip.GetEntry("papers/"+p.Id+".pdf");
         bool relink=old==null||(!old.Demo&&!File.Exists(old.FilePath));
         if(pdf!=null&&!p.Demo&&relink){
           var bytes=Bytes(pdf,220L*1024*1024);if(Pdf.Hash(bytes)!=p.Id)throw new InvalidDataException("有 PDF 未通过完整性检查。");
           Directory.CreateDirectory(dir);
           var target=Path.Combine(dir,p.Id+".pdf");
           if(File.Exists(target)){
             if(Pdf.Hash(Shelf.ReadPDF(target))!=p.Id)throw new IOException("恢复目录中存在不匹配的文件，已保留原文件。");
           }else using(var stream=new FileStream(target,FileMode.CreateNew,FileAccess.Write))stream.Write(bytes,0,bytes.Length);
           p.FilePath=target;
         }
         if(old==null){combined.Papers.Add(p);continue;}
         if(relink&&File.Exists(p.FilePath))old.FilePath=p.FilePath;
         foreach(var n in p.Notes)if(!old.Notes.Any(a=>a.Page==n.Page&&a.Start==n.Start&&a.Quote==n.Quote&&a.Text==n.Text&&a.Bookmark==n.Bookmark))old.Notes.Add(n);
         if(old.By==""){old.By=p.By;old.NamedAuthors=p.NamedAuthors;}if(old.Year=="")old.Year=p.Year;if(old.Journal=="")old.Journal=p.Journal;
         if(old.Group=="")old.Group=p.Group;old.Tags=Reader.TagText(old.Tags+"，"+p.Tags);
         old.Visited=old.Visited.Union(p.Visited).ToList();
         for(int i=0;i<old.Cards.Count;i++){
          var c=p.Cards[i];if(string.IsNullOrWhiteSpace(c.Text))continue;
          if(string.IsNullOrWhiteSpace(old.Cards[i].Text)||old.Cards[i].Automatic&&!c.Automatic)old.Cards[i]=c;
          else if(!c.Automatic&&old.Cards[i].Text!=c.Text){
            string msg="[恢复的精读卡] "+Shelf.Fields[i]+"\n"+c.Text;
            if(!old.Notes.Any(t=>t.Text==msg))old.Notes.Add(new Note{Text=msg,Page=Math.Max(1,c.Page)});
          }
         }
       }
       if(string.IsNullOrWhiteSpace(combined.Current))combined.Current=data.Library.Current;
     }
     data.Library=combined;return data;
   }
 }
 public partial class Reader{
   void BackupDialog(){
     if(busy){Notice("正在处理文献，请稍后。");return;}
     var box=M(Stack(),23,16);
     Add(box,T("备份本地文献库",16,ink,true),1,5);
     Add(box,T("包含文献资料、路径、笔记、书签、精读卡、分组、阅读进度和固定译法。账号、译文缓存和问答记录留在本机，不随备份迁移。要保留的回答请先存为笔记。ZIP 未加密，请保存在可信位置。",13.5,gray),0,12);
     var also=new CheckBox{Content="附带可用的原 PDF，方便迁移电脑",IsChecked=false,VerticalContentAlignment=VerticalAlignment.Center};Add(box,also,0,11);
     var backup=Btn("保存备份",()=>{},"main","\uE896");Add(box,backup,0,14);
     Add(box,Edge(null,0,1),4,12);Add(box,T("从已有备份合并",16,ink,true),0,5);
     Add(box,T("只选择你信任的备份。按文件内容去重，已有精读卡优先，冲突内容存为笔记。保留本机收藏和阅读状态。备份中附带的 PDF 会按需还原到本机。",13.5,gray),0,10);
     var terms=new CheckBox{Content="补充本机尚未定义的固定译法",IsChecked=true,VerticalContentAlignment=VerticalAlignment.Center};Add(box,terms,0,11);
     var restore=Btn("选择备份并合并",()=>{},"outline");Add(box,restore);
     var state=T("",13,teal);Add(box,state,10,3);
     Action<bool> working=value=>{busy=value;restore.IsEnabled=backup.IsEnabled=also.IsEnabled=terms.IsEnabled=!value;};
     backup.Click+=async delegate{
       var dialog=new SaveFileDialog{Filter="PaperMind 备份|*.zip",FileName="PaperMind-备份-"+DateTime.Now.ToString("yyyyMMdd-HHmm")+".zip",AddExtension=true};
       if(dialog.ShowDialog(this)!=true||!ProtectOutput(dialog.FileName))return;
       bool files=also.IsChecked==true;var data=Store.Data;string preferred=Engine.Book.Source;working(true);
       try{
         state.Text="正在备份，请稍候…";state.Foreground=B(teal);int lost=await Task.Run(()=>Portable.SaveBackup(dialog.FileName,data,preferred,files));
         state.Text=lost==0?"备份已保存。":"已保存，但 "+lost+" 个原 PDF 无法读取，仅保存了资料和笔记。";Notice(state.Text+"  "+dialog.FileName,lost>0);
       }catch(Exception e){state.Text=e.GetBaseException().Message;state.Foreground=B(amber);}
       finally{working(false);}
     };
     restore.Click+=async delegate{
       var dialog=new OpenFileDialog{Filter="PaperMind 备份|*.zip",Title="选择可信的文献库备份"};
       if(dialog.ShowDialog(this)!=true)return;
       if(!Save())return;
       working(true);var before=Store.Data;var id=before.Current;
       try{
         state.Text="正在读取和验证备份…";var merged=await Task.Run(()=>Portable.Merge(dialog.FileName,Store.Home,before));
         int added=merged.Library.Papers.Count-before.Papers.Count;
         var preferred=Engine.Book.Source;
         if(terms.IsChecked==true&&!string.IsNullOrWhiteSpace(merged.PreferredTerms)){
           var old=preferred.Split('\n').Where(t=>t.Contains("=")).Select(t=>t.Split('=')[0].Trim()).ToList();
           var incoming=new WordBook(merged.PreferredTerms).Source.Split('\n').Where(s=>s.Contains("=")&&!old.Contains(s.Split('=')[0].Trim(),StringComparer.OrdinalIgnoreCase));
           preferred=new WordBook(preferred+"\n"+string.Join("\n",incoming)).Source;
         }
         Store.Data=merged.Library;if(!Save()){Store.Data=before;throw new IOException("无法写入合并结果。");}
         string msg="已合并备份，新增 "+added+" 份文献，原有笔记已保留。";
         try{SaveWords(preferred,Engine.Model);}catch{msg+=" 自定义译法未能写入。";}
         P=null;initialOpen=true;try{Open(Store.Data.Papers.FirstOrDefault(p=>p.Id==id)??Store.Data.Papers.FirstOrDefault());}finally{initialOpen=false;}
         working(false);ClosePopup();FilterShelf("");Notice(msg);
       }catch(Exception e){state.Text=e.GetBaseException().Message;state.Foreground=B(amber);}
       finally{working(false);}
     };
     Popup("备份与恢复",box,530,()=>{});
   }
   void ExportCatalog(){
     var docs=FilteredPapers().Where(p=>checkedIds.Count==0||checkedIds.Contains(p.Id)).Where(p=>!p.Demo).ToList();
     if(docs.Count==0){Notice("请选择导入的论文。示例导读不作为正式文献导出。",true);return;}
     Output("PaperMind-文献目录.ris","RIS 文献目录|*.ris",Citation.Export(docs));
   }
 }
}
