using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using System.Collections.Generic;
using System.Windows.Threading;
namespace PaperMind{
 public partial class Reader{
  public static string[] Tasks={"智能精读","逐句翻译","解释方法","出一道自测题","自由提问","背景与动机","设计与样本","生信方法","统计方法","图表解读","研究局限","联系我的毕设","开题可引用内容","检查我的理解"};
  string[] Prompts=BuiltinPrompts;
  internal static readonly string[] BuiltinPrompts={
    "有问题时直接回答。没有问题时，概括研究问题、关键证据、局限和启发，最后只问一道理解题，不提前给答案。",
    "按顺序逐句中英对照，保留数字、单位、缩写与不确定措辞，不补写省略的句子。",
    "用直观的例子说明所用方法、它能回答什么、有哪些前提。区分论文事实和通用解释。",
    "围绕设计或结果出一道问题。只给问题，暂时不要给答案。",
    "回答我的具体问题，缺少证据时指出下一步应查看的章节。",
    "解释已有认识、研究空白、科学问题和假设，各用一两句。",
    "按研究对象、样本量、分组与配对、纳排标准、时间点、结局逐项梳理。区分受试者数、样本数与细胞数。",
    "分步说明数据从哪里来、预处理和标准化、比较组、筛选阈值与验证。先解释概念，再说明本文具体做法。",
    "逐项解释变量类型、独立或配对、假设检验、效应量、多重校正与局限。区分作者选择的阈值和通用原则。",
    "逐面板讲清横纵轴、颜色和分组、样本量、统计标记和证据。区分图像、图注与推断，没看到图时不要猜。",
    "分别列出作者承认的局限和额外可能的偏倚，说明各自影响哪条结论。",
    "依据我提供的课题背景，将直接相关、可借鉴和不能外推的部分分开。没有课题信息时先请我补充。",
    "给出可用于开题报告的中文转述、对应短原句与证据边界。只引用确实读到的内容，标明待核对处。",
    "用苏格拉底式追问。若有我的回答先简短反馈，再问一个问题，等待我回答后再讲解。"
  };
  string question="",model="",chatError="";
  int taskNo;
  bool useLocal;
  CancellationTokenSource request;
  QuestionTurn pending,unsaved;
  TextBlock scope;Border streamPane;
  StringBuilder live;
  void ClearDraft(){
    question="";material=Material.Auto;figure=null;revision=null;otherPapers.Clear();chosenPages=null;chatError="";
  }
  void ResetSession(){ClearDraft();taskNo=0;unsaved=null;showTurns=8;}
  void CancelAI(){
    var active=request;request=null;pending=null;live=null;
    if(active!=null)active.Cancel();
  }
  public static async Task<string> Ollama(string prompt,string name,CancellationToken cancel){
    return await RunRequest(prompt,name,cancel,new HttpClientHandler{UseProxy=false,AllowAutoRedirect=false}).ConfigureAwait(false);
  }
  public static async Task<string> RunRequest(string prompt,string name,CancellationToken cancel,HttpMessageHandler transport,
     Action<string> delta=null,string picture=null,IEnumerable<QuestionTurn> previous=null){
    if(string.IsNullOrWhiteSpace(name)||name.IndexOf("cloud",StringComparison.OrdinalIgnoreCase)>=0)throw new Exception("请填写本机已安装的非云端模型名。");
    var messages=new List<object>();
    if(previous!=null)foreach(var t in previous.Where(x=>x.Profile=="local").Reverse().Take(8).Reverse()){
      messages.Add(new{role="user",content=Plan.TrimContext(t.Q,850)});
      messages.Add(new{role="assistant",content=Plan.TrimContext(t.A,2200)});
    }
    if(picture==null)messages.Add(new{role="user",content=prompt});
    else messages.Add(new{role="user",content=prompt,images=new[]{picture}});
    var body=Shelf.Json().Serialize(new{model=name,stream=true,messages=messages.ToArray(),options=new{temperature=0.15,num_predict=4096}});
    using(var limit=CancellationTokenSource.CreateLinkedTokenSource(cancel))
    using(var client=new HttpClient(transport)){
     limit.CancelAfter(TimeSpan.FromMinutes(4));var ct=limit.Token;
     using(var req=new HttpRequestMessage(HttpMethod.Post,"http://127.0.0.1:11434/api/chat")){
      req.Content=new StringContent(body,Encoding.UTF8,"application/json");
      using(var res=await client.SendAsync(req,HttpCompletionOption.ResponseHeadersRead,ct).ConfigureAwait(false)){
       if(!res.IsSuccessStatusCode)throw new Exception("本机请求失败（"+(int)res.StatusCode+"）。请核对 Ollama 模型名和输入类型。");
       using(var wire=await res.Content.ReadAsStreamAsync().ConfigureAwait(false))
       using(ct.Register(()=>wire.Dispose()))
       using(var reader=new StreamReader(wire,Encoding.UTF8)){
         var answer=new StringBuilder();int bytes=0;
         while(true){
           ct.ThrowIfCancellationRequested();
           string line=await reader.ReadLineAsync().ConfigureAwait(false);
           if(line==null)break;if(line.Length==0)continue;
           bytes+=line.Length;if(bytes>4194304)throw new Exception("本机回复过长，请分段提问。");
           var obj=Shelf.Json().Deserialize<Dictionary<string,object>>(line);
           if(obj==null||obj.ContainsKey("error"))throw new Exception("本机模型无法完成请求，请检查模型与上下文长度。");
           object value;
           var msg=obj.TryGetValue("message",out value)?value as Dictionary<string,object>:null;
           if(msg!=null&&msg.TryGetValue("content",out value)){
             string chunk=Convert.ToString(value);answer.Append(chunk);
             if(answer.Length>150000)throw new Exception("本机回复过长，请分段提问。");
             if(delta!=null)delta(chunk);
           }
           if(obj.TryGetValue("done",out value)&&true.Equals(value)){
             ct.ThrowIfCancellationRequested();
             if(obj.TryGetValue("done_reason",out value)&&Convert.ToString(value)=="length")break;
             if(answer.ToString().Trim().Length>0)return answer.ToString().Trim();
             break;
           }
         }
         throw new Exception("本机回复为空或不完整，未保存。请缩短材料重试。");
       }
      }
     }
    }
  }
  void StartSend(){
    if(request!=null||P==null)return;
    if(!useLocal&&!Connected){Accounts();return;}
    if(useLocal&&string.IsNullOrWhiteSpace(model)){StudySettings();return;}
    if(question.Trim().Length==0&&taskNo==4){Notice("请先输入问题。",true);return;}
    try{
      var turn=Prepare();string prompt=Compose(turn);showTurns=8;
      var recent=Previous().ToArray();
      Ask(turn,prompt,recent);
    }catch(Exception e){chatError=e.Message;Panels();Notice(chatError,true);}
  }
  bool Connected{get{return Connection.Data.Current!=null&&Connection.Data.Current.Ready;}}
  string SendingProfile{get{return useLocal?"local":Connected?Connection.Data.Current.Key:"";}}
  async void Ask(QuestionTurn turn,string prompt,QuestionTurn[] recent){
    var token=new CancellationTokenSource();var paper=P;bool gpt=!useLocal;
    string picture=turn.HasFigure?figure:null;
    turn.Origin=gpt?"ChatGPT · "+Connection.Data.Current.Selected:"Ollama · "+model;
    turn.Profile=SendingProfile;
    request=token;pending=turn;chatError="";var buffer=new StringBuilder();live=buffer;
    Action<string> update=chunk=>{lock(buffer)buffer.Append(chunk);};
    int seen=0;
    var clock=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(185)};
    clock.Tick+=delegate{
      if(request!=token||closed){clock.Stop();return;}
      if(Tab!=2||streamPane==null||!streamPane.IsVisible)return;
      bool follow=sideScroll.ScrollableHeight-sideScroll.VerticalOffset<56;
      string partial;
      lock(buffer){
        if(seen==buffer.Length)return;
        partial=buffer.ToString();seen=buffer.Length;
      }
      clock.Interval=TimeSpan.FromMilliseconds(Math.Min(900,185+seen/55));
      streamPane.Child=AnswerText(partial,14,turn);
      if(follow)sideScroll.ScrollToEnd();
    };
    try{
     Panels();clock.Start();
     string result=gpt?await Connection.Ask(prompt,recent,Connection.Identity(Plan.Gpt),token.Token,update,picture):
      await RunRequest(prompt,model,token.Token,new HttpClientHandler{UseProxy=false,AllowAutoRedirect=false},update,picture,recent);
     if(!closed&&paper==P&&request==token&&!token.IsCancellationRequested){
       turn.A=result;turn.Time=DateTime.Now.ToString("yyyy-MM-dd HH:mm");
       question="";revision=null;unsaved=null;
       if(turn.HasFigure){figure=null;material=Material.Auto;taskNo=0;}
       try{RecordTurn(paper,turn);sessions[paper.Id]=turn.Session;}
       catch{unsaved=turn;chatError="回答未写入历史，请立即复制或存为笔记。";}
     }
    }catch(Exception e){
      if(request==token){
        chatError=e is OperationCanceledException?"生成超时，请重试。":gpt?Plan.Info(e):e is HttpRequestException?"未连接到本机 Ollama，请检查服务。":e.Message;
        if(picture!=null)chatError+=" 请确认模型支持图片。图片仍在草稿中。";
      }
    }finally{
      clock.Stop();
      if(request==token&&!closed){
        request=null;pending=null;live=null;
        if(Tab==2&&P==paper)Panels();
        if(chatError!="")Notice(chatError,true);
      }
      token.Dispose();
    }
  }
 }
}