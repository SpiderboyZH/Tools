using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
namespace PaperMind {
 public sealed partial class Offline : IDisposable {
   readonly string dir;
   Process engine; bool verified;volatile bool disposed;
   readonly object sync=new object();
   readonly Timer idle;
   readonly Dictionary<string,string> recent=new Dictionary<string,string>(StringComparer.Ordinal);
   static readonly Dictionary<string,string> dictionary=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase){
    {"retrospective","回顾性的，回顾性研究的"},{"prospective","前瞻性的，前瞻性研究的"},{"retrospective study","回顾性研究"},{"prospective study","前瞻性研究"},
    {"cohort","队列，一组具有共同特征的研究对象"},{"cohort study","队列研究"},{"observational study","观察性研究"},{"cross-sectional study","横断面研究"},
    {"controls","对照组，对照者"},{"baseline","基线"},{"endpoint","终点，结局指标"},{"outcome","结局，结果"},{"outcomes","结局，结果"},{"primary outcome","主要结局指标"},
    {"exposure","暴露，暴露因素"},{"confounding","混杂作用"},{"confounder","混杂因素"},{"covariate","协变量"},{"predictor","预测因子"},{"predictors","预测因子"},
    {"risk factor","危险因素"},{"risk factors","危险因素"},{"bias","偏倚"},{"association","关联，相关性"},{"statistically significant","具有统计学显著性"},
    {"logistic regression","逻辑回归（Logistic 回归）"},{"multivariable logistic regression","多变量 Logistic 回归"},{"multivariate logistic regression","多元 Logistic 回归"},
    {"linear regression","线性回归"},{"random forest","随机森林"},{"regression","回归"},{"prediction","预测"},{"odds ratio","比值比（OR）"},{"risk ratio","风险比（RR）"},
    {"hazard ratio","风险率比（HR）"},{"confidence interval","置信区间（CI）"},{"standard deviation","标准差（SD）"},{"median","中位数"},{"mean","均值，平均数"},
    {"interquartile range","四分位距（IQR）"},{"prevalence","患病率，现患率"},{"incidence","发病率，发生率"},{"sample size","样本量"},{"specificity","特异度"},
    {"sensitivity","敏感度，灵敏度"},{"accuracy","准确率"},{"precision","精确率，精密度"},{"recall","召回率"},{"calibration","校准"},{"discrimination","区分度，判别能力"},
    {"area under the curve","曲线下面积（AUC）"},{"AUC","曲线下面积（Area Under the Curve）"},{"ROC","受试者工作特征曲线（Receiver Operating Characteristic Curve）"},
    {"AUROC","ROC 曲线下面积"},{"DCA","决策曲线分析（Decision Curve Analysis）"},{"decision curve analysis","决策曲线分析（DCA）"},{"validation","验证"},
    {"external validation","外部验证"},{"internal validation","内部验证"},{"external cohort","外部队列"},{"validation cohort","验证队列"},{"validation set","验证集"},
    {"training set","训练集"},{"test set","测试集"},{"cross-validation","交叉验证"},{"bootstrap","自助法，重复抽样法"},{"overfitting","过拟合"},{"machine learning","机器学习"},
    {"XGBoost","极端梯度提升（Extreme Gradient Boosting）"},{"LASSO","最小绝对收缩和选择算子"},{"feature selection","特征选择"},{"randomized","随机分组的"},
    {"heterogeneity","异质性"},{"exclusion criteria","排除标准"},{"inclusion criteria","纳入标准"},{"missing data","缺失数据"},{"preoperative","术前的"},{"postoperative","术后的"},
    {"sperm retrieval","取精，精子获取"},{"sperm retrieval rate","取精成功率"},{"azoospermia","无精子症"},{"non-obstructive azoospermia","非梗阻性无精子症（NOA）"},
    {"NOA","非梗阻性无精子症（Non-obstructive azoospermia）"},{"iNOA","特发性非梗阻性无精子症"},{"micro-TESE","显微镜下睾丸取精术"},{"mTESE","显微镜下睾丸取精术"},
    {"microdissection testicular sperm extraction","显微镜下睾丸取精术（micro-TESE）"},{"AMH","抗缪勒管激素"},{"FSH","促卵泡激素"},{"LH","促黄体生成素"},
    {"testosterone","睾酮"},{"infertility","不孕不育"},{"testicular volume","睾丸体积"},{"transcriptome","转录组"},{"gene expression","基因表达"},
    {"chronic endometritis","慢性子宫内膜炎"},{"endometrial receptivity","子宫内膜容受性"},{"abstract","摘要"},{"introduction","引言"},{"methods","研究方法"},
    {"materials and methods","材料与方法"},{"results","结果"},{"discussion","讨论"},{"limitations","局限性"},{"conclusion","结论"},{"conclusions","结论"},{"background","研究背景"}
   };
   // PDFium can encode a discretionary line break with the noncharacter U+FFFE.
   // Discard it only for display or normalization, never in the offset-bearing source.
   public static string Visible(string text){return (text??"").Replace("\uFFFE","").Replace("\uFFFF","").Replace("\u00AD","").Replace("\u200B","");}
   public static string Clean(string text){
     string src=Visible(text);
     string s;
     try{s=src.Normalize(NormalizationForm.FormKC);}catch(ArgumentException){
       s=Encoding.UTF8.GetString(Encoding.UTF8.GetBytes(src));
     }
     s=s.Replace('\u2010','-').Replace('\u2011','-');
     s=Regex.Replace(s,@"(?<=[a-z])-[ \t]*\r?\n[ \t]*(?=[a-z])","");
     return Regex.Replace(s,@"\s+"," ").Trim();
   }
   public static string Term(string text){
     string value;var key=text.Trim(' ','.',',',':',';','(',')','[',']','\"','“','”','?','!');
     if(key=="noa"||key=="Noa"||key=="amh")return null;
     return dictionary.TryGetValue(key,out value)?value:null;
   }
   public Offline(string home){
     string version=Pdf.Hash(Pdf.Resource("mtindex")).Substring(0,12);
     dir=Path.Combine(Path.GetFullPath(home),"runtime","en-zh-"+version);
     idle=new Timer(Idle,null,Timeout.Infinite,Timeout.Infinite);
   }
   static string Digest(string file){
     using(var h=SHA256.Create())using(var f=File.OpenRead(file))return BitConverter.ToString(h.ComputeHash(f)).Replace("-","").ToLowerInvariant();
   }
   void Ensure(CancellationToken token){
     if(verified)return;
     Directory.CreateDirectory(dir);
     using(var rs=typeof(Offline).Assembly.GetManifestResourceStream("mt"))
     using(var zip=new ZipArchive(rs,ZipArchiveMode.Read)){
       foreach(string line in Encoding.ASCII.GetString(Pdf.Resource("mtindex")).Split(new[]{'\n','\r'},StringSplitOptions.RemoveEmptyEntries)){
         token.ThrowIfCancellationRequested();
         string[] cols=line.Split(' ');string name=cols[0],sha=cols[1];
         if(Path.GetFileName(name)!=name||sha.Length!=64)throw new IOException("离线组件清单无效。");
         string path=Path.Combine(dir,name);var item=zip.GetEntry(name);
         if(item==null)throw new IOException("程序缺少离线翻译组件。");
         if(File.Exists(path)&&new FileInfo(path).Length==item.Length&&Digest(path)==sha)continue;
         var tmp=path+"."+Guid.NewGuid().ToString("N")+".part";
         try{
          using(var input=item.Open())using(var target=new FileStream(tmp,FileMode.CreateNew,FileAccess.Write))input.CopyTo(target);
          if(Digest(tmp)!=sha)throw new IOException("离线翻译文件校验失败，请重新下载完整程序。");
          if(File.Exists(path))File.Replace(tmp,path,null);else File.Move(tmp,path);
         }finally{if(File.Exists(tmp))File.Delete(tmp);}
       }
     }
     verified=true;
   }
   string ReadLine(int timeout){
     var job=engine.StandardOutput.ReadLineAsync();
     if(!job.Wait(timeout))throw new TimeoutException("本机翻译等待超时，请缩短选区重试。");
     var line=job.Result;
     if(line==null||!line.StartsWith("PM1 ",StringComparison.Ordinal))throw new IOException("本机翻译组件没有正常启动，请检查磁盘空间和运行权限。");
     return Encoding.UTF8.GetString(Convert.FromBase64String(line.Substring(4)));
   }
   void Start(CancellationToken token){
     if(engine!=null&&!engine.HasExited)return;
     Stop();Ensure(token);token.ThrowIfCancellationRequested();
     if(disposed)throw new OperationCanceledException();
     var start=new ProcessStartInfo{
       FileName=Path.Combine(dir,"node.exe"),WorkingDirectory=dir,Arguments="--no-addons engine.cjs",
       UseShellExecute=false,CreateNoWindow=true,WindowStyle=ProcessWindowStyle.Hidden,
       RedirectStandardInput=true,RedirectStandardOutput=true,RedirectStandardError=true
     };
     start.EnvironmentVariables.Remove("NODE_OPTIONS");start.EnvironmentVariables.Remove("NODE_PATH");
     engine=Process.Start(start);engine.BeginErrorReadLine();
     if(ReadLine(25000)!="READY")throw new IOException("无法载入离线英译中模型。");
   }
   void Stop(){
     Process task=engine;engine=null;
     if(task==null)return;
     try{if(!task.HasExited){task.StandardInput.Close();if(!task.WaitForExit(900))task.Kill();}}catch{}finally{task.Dispose();}
   }
   void Idle(object state){lock(sync){Stop();verified=false;}}
   static string Typography(string text){
     // Add spacing only at Latin/CJK boundaries. Preserve units, decimal points and signs.
     return Regex.Replace(text,@"(?<=[\u3400-\u9fff])(?=[A-Za-z0-9])|(?<=[A-Za-z0-9])(?=[\u3400-\u9fff])"," ");
   }
   public Task<string> Translate(string text,CancellationToken token){
     return Task.Run(()=>{
       token.ThrowIfCancellationRequested();string hit=Term(text);if(hit!=null)return hit;
       lock(sync){
         if(disposed)throw new OperationCanceledException();token.ThrowIfCancellationRequested();
         string existing;if(recent.TryGetValue(text,out existing))return existing;
         try{
           idle.Change(Timeout.Infinite,Timeout.Infinite);Start(token);token.ThrowIfCancellationRequested();
           engine.StandardInput.WriteLine(Convert.ToBase64String(Encoding.UTF8.GetBytes(text)));engine.StandardInput.Flush();
           string result=Typography(ReadLine(35000).Trim());
           if(result.Length==0)throw new IOException("没有生成可显示的译文，请选择完整句子。");
           if(recent.Count>=50)recent.Clear();recent[text]=result;return result;
         }catch(OperationCanceledException){throw;}
         catch{verified=false;Stop();throw;}
         finally{if(!disposed)idle.Change(120000,Timeout.Infinite);}
       }
     },token);
   }
   public void Dispose(){
     disposed=true;
     if(Monitor.TryEnter(sync)){
       try{idle.Dispose();Stop();recent.Clear();}finally{Monitor.Exit(sync);}
     }else{idle.Dispose();ThreadPool.QueueUserWorkItem(delegate{lock(sync){Stop();recent.Clear();}});}
   }
 }
}
