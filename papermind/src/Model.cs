using System;
using System.IO;
using System.Text;
using System.Linq;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
namespace PaperMind {
 public class Quote {public string Text=""; public int Page,Start=-1,Count; public bool Automatic;}
 public class Note {public bool Bookmark;public List<int[]> Ranges;public string Quote="",Text="",Created=DateTime.Now.ToString("yyyy-MM-dd HH:mm"); public int Page,Start=-1,Count;}
 public class Paper {
    public string Id="",FilePath="",Title="",By="",Doi="",Guide="";
    public string Journal="",Year="",Group="",Tags="";public bool NamedAuthors;
    [ScriptIgnore] public string Credit{get{return string.Join("  ·  ",new[]{By,Journal,Year}.Where(v=>!string.IsNullOrWhiteSpace(v)));}}public long LastRead;public List<int> Visited=new List<int>();
    public int Page=1,Pages; public bool Star,Done;
    public List<Note> Notes=new List<Note>(); public List<Quote> Cards=new List<Quote>();
    [ScriptIgnore] public string[] Text;
    [ScriptIgnore] public Dictionary<int,OcrPage> Scans=new Dictionary<int,OcrPage>();
    public OcrPage ScanAt(int n){lock(Scans){OcrPage layer;return Scans.TryGetValue(n,out layer)?layer:null;}}
    [ScriptIgnore] public bool Demo {get{return Guide=="xi"||Guide=="zheng";}}
    [ScriptIgnore] public string Location {get{return Demo?"导读":"原文";}}
    public byte[] Bytes(){
     if(Demo)return Pdf.Resource(Guide);
     if(!File.Exists(FilePath))throw new IOException("找不到原文件。请重新导入同一份 PDF 以恢复路径和笔记。");
     var b=Shelf.ReadPDF(FilePath);if(Pdf.Hash(b)!=Id)throw new IOException("此路径的 PDF 已改变。请重新导入，避免笔记与页码错位。");return b;
    }
    public string PageText(int number){return Text!=null&&number>0&&number<=Text.Length?Text[number-1]:"";}
    public string Label(int page){return Location+" p."+page;}
 }
 public class Archive {public int Schema;public string Current="";public List<Paper> Papers=new List<Paper>();}
 public class MatchPage {public Paper Paper;public int Page,Rank,Index;public string Sample,Match;}
 public class Shelf {
    public static readonly string[] Fields={"研究问题","研究对象与样本量","纳入与排除标准","变量与结局","统计方法与模型","验证方式","结果与模型表现","局限与待核实项","对我的研究有何启发"};
    static readonly string[] Rules={
     @"\b(aimed|aims?|objective|purpose|we sought|we investigated|to (?:assess|investigate|evaluate|develop|predict|determine))\b|研究目的|本研究旨在",
     @"\b[0-9][0-9,]* (?:patients?|participants?|men|subjects?|cases?|women|individuals?|adults?|children)\b|\bn ?= ?\d+|\d+\s*(?:名|例|人)|样本量",
     @"\b(inclusion criteria|exclusion criteria|eligible|excluded|eligibility|were included)\b|纳入标准|排除标准|入组标准",
     @"\b(primary (?:outcome|endpoint)|predictors?|outcome was|independent variables?|end point|covariates)\b|主要结局|结局指标|预测因子|自变量",
     @"\b(regression|xgboost|cox model|machine learning|random forest|statistical analysis|t-test|chi.square|lasso|survival analysis|anova|deep learning)\b|回归|方差分析|机器学习|卡方检验|统计分析",
     @"\b(validat\w*|test (?:set|cohort)|cross-validation|bootstrapp\w*)\b|验证集|内部验证|外部验证|交叉验证|前瞻性验证",
     @"(?:\b(?:auc|auroc|accuracy|sensitivity|c-statistic|odds ratio|confidence interval|area under|hazard ratio|f1 score|p\s*[=<])\b|准确率|敏感度|置信区间|曲线下面积|特异度).{0,95}\d",
     @"\b(limitation[s]?|limited by|bias|small sample size|single.center|further studies)\b|局限性|研究不足|存在偏倚|单中心"
    };
    public readonly string Home,Cache,FileName; public Archive Data;
    public static JavaScriptSerializer Json(){return new JavaScriptSerializer{MaxJsonLength=128*1024*1024,RecursionLimit=50};}
    public Shelf(string home){
      Home=Path.GetFullPath(home);Cache=Path.Combine(Home,"pages");FileName=Path.Combine(Home,"library.json");
      Directory.CreateDirectory(Cache);Pdf.Init(Home);
      if(File.Exists(FileName)){
        try{Data=Json().Deserialize<Archive>(File.ReadAllText(FileName));if(Data==null||Data.Papers==null||Data.Schema>2)throw new Exception();foreach(var p in Data.Papers){
          if(!Regex.IsMatch(p.Id,@"^[0-9a-f]{64}$")||p.Pages<1||p.Cards==null||p.Notes==null)throw new Exception();
          p.Page=Math.Max(1,Math.Min(p.Pages,p.Page));if(p.LastRead==0&&(p.Page>1||p.Notes.Count>0||p.Done)&&!p.Visited.Contains(p.Page))p.Visited.Add(p.Page);while(p.Cards.Count<Fields.Length)p.Cards.Add(new Quote());
        }}catch{throw new IOException("文献索引无法读取，已保留原文件。请检查 "+FileName+" 及同目录的 .bak 备份。");}
      } else {
       Data=new Archive();Data.Papers.Add(Example(true));Data.Papers.Add(Example(false));
       Data.Current=Data.Papers[0].Id;Save();
      }
    }
    public static string Clean(string s){return Regex.Replace(Offline.Visible(s),@"\s+"," ").Trim();}
    public static string Clip(string s,int len){return s.Length>len?s.Substring(0,len)+"…":s;}
    public static byte[] ReadPDF(string path){if(new FileInfo(path).Length>220L*1024*1024)throw new IOException("PDF 超过 220 MB，请拆分后再导入。");return File.ReadAllBytes(path);}
    public string CacheFile(Paper p){return Path.Combine(Cache,p.Id+".json");}
    static void Write(string path,string s,bool bak=false){
       string tmp=path+"."+Guid.NewGuid().ToString("N")+".new";File.WriteAllText(tmp,s,new UTF8Encoding(false));
       if(File.Exists(path))File.Replace(tmp,path,bak?path+".bak":null);else File.Move(tmp,path);
    }
    public void Save(){
      if(Data.Schema<2&&File.Exists(FileName)){
        string copy=Path.Combine(Home,"library.before-2.0."+DateTime.Now.ToString("yyyyMMdd-HHmmss-ffff")+".json");
        File.Copy(FileName,copy,false);
      }
      Data.Schema=2;Write(FileName,Json().Serialize(Data),true);
    }
    public string OcrFile(Paper p){return Path.Combine(Cache,p.Id+".ocr.json");}
    public void SaveOcr(Paper p,int page,OcrPage scan){
      if(scan==null||scan.Words.Count==0)return;
      lock(p.Scans)p.Scans[page]=scan;p.Text[page-1]=scan.Text;
      Write(OcrFile(p),Json().Serialize(p.Scans.ToDictionary(k=>k.Key.ToString(),k=>k.Value)));
    }
    void LoadScans(Paper p){
      if(!File.Exists(OcrFile(p)))return;
      try{
        var layers=Json().Deserialize<Dictionary<string,OcrPage>>(File.ReadAllText(OcrFile(p)));
        foreach(var kv in layers){
          int i;if(!int.TryParse(kv.Key,out i)||i<1||i>p.Pages||kv.Value==null||kv.Value.Words==null)continue;
          lock(p.Scans)p.Scans[i]=kv.Value;p.Text[i-1]=kv.Value.Text;
        }
      }catch{}
    }
    public void Ensure(Paper p){
      if(p.Text!=null)return;
      try{var text=Json().Deserialize<string[]>(File.ReadAllText(CacheFile(p)));if(text!=null&&text.Length==p.Pages){p.Text=text;LoadScans(p);return;}}catch{}
      using(var pdf=new Pdf(p.Bytes()))Index(p,pdf);LoadScans(p);
    }
    void Index(Paper p,Pdf pdf){
      int total=0;var text=new string[pdf.Count];
      for(int j=0;j<text.Length;j++){
       pdf.Open(j);text[j]=pdf.Read();total+=text[j].Length;
       if(total>18000000)throw new IOException("文字索引过大，请将文档分卷导入。");
      }
      p.Text=text;p.Pages=pdf.Count;Write(CacheFile(p),Json().Serialize(text));
    }
    public Paper Import(string path){
      path=Path.GetFullPath(path);byte[] b=ReadPDF(path);var id=Pdf.Hash(b);
      var p=new Paper{Id=id,FilePath=path};
      using(var pdf=new Pdf(b)){
        string title=Clean(pdf.Meta("Title"));
        p.Title=title.Length<4||title.Length>320||Regex.IsMatch(title,@"^(Microsoft Word|untitled|无标题|pdf$|https?://)",RegexOptions.IgnoreCase)?Path.GetFileNameWithoutExtension(path):title;
        p.By=Clip(Clean(pdf.Meta("Author")),140);Index(p,pdf);
      }
      var doi=Regex.Match(string.Join(" ",p.Text.Take(2)),@"10\.\d{4,9}/[-._;()/:A-Z0-9]+",RegexOptions.IgnoreCase);
      if(doi.Success)p.Doi=doi.Value.TrimEnd('.',';',',');
      var indexed=p.Text.Select(Clean).ToArray();
      for(int i=0;i<Fields.Length;i++){
       var card=new Quote();
       if(i<Rules.Length){
        var re=new Regex(Rules[i],RegexOptions.IgnoreCase|RegexOptions.CultureInvariant,TimeSpan.FromMilliseconds(250));
        for(int j=0;j<p.Pages;j++){
          var s=indexed[j];Match m;
          try{m=re.Match(s);}catch(RegexMatchTimeoutException){continue;}
          if(m.Success){
            string excerpt=Context(s,m.Index,m.Length,185);
            var position=Locate(p.Text[j],excerpt.Trim('…'));
            card=new Quote{Text=excerpt,Page=j+1,Automatic=true,Start=position[0],Count=position[1]};break;
          }
        }
       }
       p.Cards.Add(card);
      }
      return p;
    }
    static readonly char[] Invisible={'\uFFFE','\uFFFF','\u00AD','\u200B'};
    static bool HasBreak(string s){return s.IndexOfAny(Invisible)>=0;}
    public static int[] Locate(string source,string fragment){
      var fail=new int[]{-1,0};if(string.IsNullOrWhiteSpace(source)||string.IsNullOrWhiteSpace(fragment))return fail;
      var key=Clean(fragment);if(key=="")return fail;var i=source.IndexOf(key,StringComparison.OrdinalIgnoreCase);
      if(i>=0)return new int[]{i,key.Length};
      if(key.Length>1000)return fail;
      var words=string.Join(@"\s+",key.Split(' ').Select(Regex.Escape));
      if(HasBreak(source)){
        if(Clean(source).IndexOf(key,StringComparison.OrdinalIgnoreCase)<0)return fail;
        words=string.Join(@"[\u00AD\uFFFE\uFFFF\u200B]*",key.Select(ch=>ch==' '?@"\s+":Regex.Escape(ch.ToString())));
      }
      try{var m=Regex.Match(source,words,RegexOptions.IgnoreCase,TimeSpan.FromMilliseconds(200));if(m.Success)return new int[]{m.Index,m.Length};}catch(RegexMatchTimeoutException){}
      return fail;
    }
    public Paper Merge(Paper item){
      var seen=Data.Papers.FirstOrDefault(p=>p.Id==item.Id);
      if(seen==null){Data.Papers.Insert(0,item);return item;}
      if(!seen.Demo)seen.FilePath=item.FilePath;seen.Text=item.Text;LoadScans(seen);return seen;
    }
    public static string Context(string s,int index,int len,int limit){
      int a=Math.Max(0,index-(limit-Math.Min(limit,len))/3),b=Math.Min(s.Length,a+limit);
      for(int k=index-1;k>=a;k--)if("。！？.!?\n".IndexOf(s[k])>=0&&(k+1==s.Length||!char.IsDigit(s[k+1]))){a=k+1;break;}
      for(int k=index+len;k<b;k++)if("。！？!?\n".IndexOf(s[k])>=0||(s[k]=='.'&&(k+1==s.Length||s[k+1]==' '))){b=k+1;break;}
      return (a>0&&"。！？.!?\n".IndexOf(s[a-1])<0?"…":"")+s.Substring(a,b-a).Trim()+(b<s.Length&&"。！？.!?\n".IndexOf(s[b-1])<0?"…":"");
    }
    public List<MatchPage> Find(string input,IEnumerable<Paper> papers){
      if(string.IsNullOrWhiteSpace(input))return new List<MatchPage>();var terms=Terms.Expand(input).Where(t=>t.Length>0).Take(18).ToArray();
      var hits=new List<MatchPage>();if(terms.Length==0)return hits;
      foreach(var p in papers){
       try{Ensure(p);}catch{continue;}
       for(int j=0;j<p.Pages;j++){
        string s=p.Text[j];int k=-1,score=0;string word="";
        foreach(var t in terms){
          int pos=s.IndexOf(t,StringComparison.OrdinalIgnoreCase);string found=t;
          if(pos<0&&(t.Contains(" ")||HasBreak(s))){var span=Locate(s,t);pos=span[0];if(pos>=0)found=s.Substring(pos,span[1]);}
          if(pos<0)continue;
          score+=t==input?10:2;if(k<0){k=pos;word=found;}
        }
        if(k>=0)hits.Add(new MatchPage{Paper=p,Page=j+1,Index=k,Match=word,Rank=score,Sample=Clean(Context(s,k,word.Length,210))});
       }
      }
      return hits.OrderByDescending(v=>v.Rank).Take(80).ToList();
    }
    Paper Example(bool xi){
      var key=xi?"xi":"zheng";byte[] bytes=Pdf.Resource(key);
      var p=new Paper{Guide=key,Id=Pdf.Hash(bytes),By=xi?"Xi et al.  ·  Andrology, 2026":"Zheng et al.  ·  Reprod Sci, 2024",Doi=xi?"10.1111/andr.70114":"10.1007/s43032-023-01362-1"};
      using(var pdf=new Pdf(bytes)){p.Title=pdf.Meta("Title");Index(p,pdf);}
      string[] values=xi?new[]{
        "能否用术前资料预测 NOA 患者显微取精的结局？","多中心，超过 2,800 名接受显微取精术的 NOA 患者。","需核对全文的具体标准和各中心入组时间。","以术前临床资料为输入，预测是否成功取精。","比较 8 种机器学习模型，最终选用 XGBoost。","分别报告内部与外部队列的验证结果。","最高平均 AUC 0.9183，内部验证 0.8469，外部验证 0.8301。","核对外部队列规模与校准结果，仅凭区分度无法判断概率是否准确。","记录 AUC 时把数据集分开，明确哪一个数字来自外部验证。"
      }:new[]{
        "术前激素能否帮助预测特发性 NOA 患者的取精结局？","同一中心，回顾性建模 261 人，前瞻性验证 48 人。","核对特发性 NOA 定义与完整纳排标准。","关注抗缪勒管激素（AMH）与显微取精结局。","Logistic 回归。","同一中心后续纳入的前瞻性队列。","摘要报告 AUC 0.811。前瞻性验证中 41/48 判断正确，准确率 85.42%。","后续患者来自同一中心，跨中心表现仍需核实。","区分 AUC 和准确率，核对不同文献纳入的人群是否一致。"
      };
      for(int i=0;i<values.Length;i++)p.Cards.Add(new Quote{Text=values[i],Page=i==2||i>=7?2:1});return p;
    }
    public static string Markdown(Paper p){
     var b=new StringBuilder();b.AppendLine("# "+Clean(p.Title)).AppendLine().AppendLine(Clean(p.Credit)).AppendLine();
     if(p.Doi!="")b.AppendLine("DOI  "+Clean(p.Doi)).AppendLine();
     if(p.Group!=""||p.Tags!="")b.AppendLine(string.Join("  ·  ",new[]{p.Group,p.Tags}.Where(v=>v!=""))).AppendLine();
     if(p.Demo)b.AppendLine("本条为公开摘要的学习导读，页码指向导读，未收录论文全文。").AppendLine();
     for(int i=0;i<Fields.Length;i++){
      var q=p.Cards[i];b.AppendLine("## "+Fields[i]).AppendLine();
      if(!string.IsNullOrWhiteSpace(q.Text))b.AppendLine((q.Automatic?"[自动摘录，待核对] ":"")+q.Text+(q.Page>0?"  （"+p.Label(q.Page)+"）":"")).AppendLine();
      else b.AppendLine("待补充").AppendLine();
     }
     b.AppendLine("## 高亮与笔记").AppendLine();
     foreach(var n in p.Notes.OrderBy(n=>n.Page)){b.AppendLine("### "+p.Label(n.Page)+"  ·  "+n.Created).AppendLine();if(n.Quote!="")b.AppendLine("> "+Clean(n.Quote)).AppendLine();b.AppendLine(n.Text).AppendLine();}
     return b.ToString();
    }
    static string Cell(string value){string s=Clean(value);if(s.Length>0&&"=+-@＝＋－＠".Contains(s[0]))s="'"+s;return "\""+s.Replace("\"","\"\"")+"\"";}
    public static string CSV(List<Paper> papers){
      var b=new StringBuilder();Action<string,Func<Paper,string>> row=(label,fn)=>b.AppendLine(Cell(label)+","+string.Join(",",papers.Select(p=>Cell(fn(p)))));
      row("文献",p=>p.Title);row("作者与出处",p=>p.Credit);row("分组",p=>p.Group);row("标签",p=>p.Tags);row("DOI",p=>p.Doi);row("资料类型",p=>p.Demo?"公开摘要导读，页码指向导读":"用户导入 PDF");
      for(int i=0;i<Fields.Length;i++)row(Fields[i],p=>{var c=p.Cards[i];return(c.Automatic?"[自动摘录，待核对] ":"")+c.Text+(c.Page>0?" ("+p.Label(c.Page)+")":"");});return b.ToString();
    }
 }
 public static class Terms {
   public static string[][] All={
    new[]{"外部验证","External validation","用建模数据之外的独立数据考察模型表现。留意数据来自哪些中心、时间段与人群。","external cohort","external validation"},
    new[]{"内部验证","Internal validation","用同一来源的数据评估模型，例如重抽样或交叉验证。","internal cohort","cross-validation","bootstrap"},
    new[]{"区分度","AUC","衡量排序能力。看见 AUC 时，先核对结局的定义和评估所用的数据集。","AUROC","area under","discrimination","ROC"},
    new[]{"校准","Calibration","模型预测的概率与实际观察到的比例是否相符。可关注校准曲线、截距和斜率。","calibration plot","calibration curve"},
    new[]{"准确率","Accuracy","分类正确的人数除以总人数。它会随分类阈值和样本构成变化。","correctly classified"},
    new[]{"敏感度","Sensitivity","实际为阳性的人中，被模型判为阳性的比例。","灵敏度","true positive rate"},
    new[]{"特异度","Specificity","实际为阴性的人中，被模型判为阴性的比例。","特异性","true negative rate"},
    new[]{"样本量","Sample size","区分总例数、建模人数、验证人数和结局事件数。","patients","participants","enrolled","included","纳入"},
    new[]{"纳入标准","Inclusion criteria","什么人满足研究要求？结合排除条件判断能否推广到其他人群。","exclusion criteria","eligible","排除标准"},
    new[]{"回归","Regression","描述变量与结局之间的关系。二分类结局常见 Logistic 回归。","logistic","multivariable"},
    new[]{"置信区间","Confidence interval","表示估计的不确定性。解读时应同时记录估计值和区间。","95% CI","95%CI"},
    new[]{"决策曲线","Decision curve analysis","比较不同阈值下使用模型和参照策略的净获益。","DCA","net benefit"},
    new[]{"显微取精","micro-TESE","显微镜下睾丸取精术。摘录研究时核对手术方式及成功取精的定义。","mTESE","microdissection","sperm retrieval"},
    new[]{"非梗阻性无精子症","NOA","阅读时需分清 NOA 整体人群与特发性亚组 iNOA。","non-obstructive azoospermia","nonobstructive azoospermia","iNOA"},
    new[]{"抗缪勒管激素","AMH","摘录激素指标时，记录检测时间、单位与进入模型的形式。","anti-Müllerian hormone"},
    new[]{"局限性","Limitations","留意样本选择、缺失值处理、来源单一和验证不足。","limitation","bias","limited by","偏倚"}
   };
   public static IEnumerable<string> Expand(string query){
     query=query.Trim();var list=new List<string>{query};
     if(query.Length<2)return list;
     foreach(var row in All){
       var keys=row.Where((s,i)=>i!=2).ToArray();if(keys.Any(k=>query.IndexOf(k,StringComparison.OrdinalIgnoreCase)>=0))list.AddRange(keys);
     }
     return list.Distinct(StringComparer.OrdinalIgnoreCase);
   }
 }
}
