using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using System.Collections.Generic;
using Velopack;
using Velopack.Logging;
using Velopack.Locators;
using Velopack.Sources;

namespace PaperMind {
 // Accept only stable Windows packages for this application. A selected local
 // directory, like the GitHub release owner, is a trusted software publisher.
 public sealed class PaperFeed : IUpdateSource {
    public const string Product="PaperMind.Desktop";
    public const string Repo="https://github.com/SpiderboyZH/Tools";
    readonly IUpdateSource remote;
    readonly string folder;
    readonly CancellationToken stop;
    public Action<bool> Transferring;
    public int DeltaTransfers,FullTransfers;
    public PaperFeed(string directory,CancellationToken token,IUpdateSource transport=null) {
       stop=token;
       if(string.IsNullOrEmpty(directory))remote=transport??new GithubSource(Repo,null,false);
       else {
          if(!Regex.IsMatch(directory,@"^[a-zA-Z]:[\\/]"))throw new InvalidDataException("请选择本机发布目录。");
          folder=Path.GetFullPath(directory);
       }
    }
    public static bool Valid(VelopackAsset a) {
       if(a==null||a.PackageId!=Product||a.Version==null||a.Version.IsPrerelease||a.Version.HasMetadata||
          (a.Type!=VelopackAssetType.Full&&a.Type!=VelopackAssetType.Delta))return false;
       string v=a.Version.ToString();
       return Regex.IsMatch(v,@"\A\d{1,5}\.\d{1,5}\.\d{1,5}\z") &&
          a.FileName==Product+"-"+v+(a.Type==VelopackAssetType.Full?"-full.nupkg":"-delta.nupkg")&&
          a.Size>0&&a.Size<=536870912 && Regex.IsMatch(a.SHA256??"",@"\A[a-fA-F0-9]{64}\z");
    }
    public async Task<VelopackAssetFeed> GetReleaseFeed(IVelopackLogger log,string appId,string channel,Guid? stagingId,VelopackAsset latest) {
       stop.ThrowIfCancellationRequested();
       if(appId!=Product||channel!="win")throw new InvalidDataException("未知更新通道。");
       VelopackAssetFeed feed;
       if(remote!=null)feed=await remote.GetReleaseFeed(log,appId,channel,null,latest).ConfigureAwait(false);
       else{
          string path=Path.Combine(folder,"releases.win.json");
          if(new FileInfo(path).Length>2097152)throw new InvalidDataException("更新清单过大。");
          feed=VelopackAssetFeed.FromJson(File.ReadAllText(path,Encoding.UTF8));
       }
       stop.ThrowIfCancellationRequested();
       var list=new Dictionary<string,VelopackAsset>(StringComparer.Ordinal);
       foreach(var a in (feed==null?null:feed.Assets)??new VelopackAsset[0]){
          if(a==null||a.PackageId!=Product||a.Version==null||a.Version.IsPrerelease||
             (a.Type!=VelopackAssetType.Full&&a.Type!=VelopackAssetType.Delta))continue;
          if(!Valid(a))throw new InvalidDataException("更新清单校验失败。");
          VelopackAsset other;
          if(list.TryGetValue(a.FileName,out other)){
             if(!string.Equals(other.SHA256,a.SHA256,StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("同一版本包含不同的更新包。");
             continue;
          }
          list.Add(a.FileName,a);
       }
       if(!list.Values.Any(x=>x.Type==VelopackAssetType.Full))throw new FileNotFoundException("没有可用的正式版。");
       return new VelopackAssetFeed{ Assets=list.Values.ToArray() };
    }
    public async Task DownloadReleaseEntry(IVelopackLogger log,VelopackAsset asset,string localFile,Action<int> progress,CancellationToken token) {
       if(!Valid(asset))throw new InvalidDataException("更新文件无效。");
       stop.ThrowIfCancellationRequested();token.ThrowIfCancellationRequested();
       bool delta=asset.Type==VelopackAssetType.Delta;
       if(delta)Interlocked.Increment(ref DeltaTransfers);else Interlocked.Increment(ref FullTransfers);
       if(Transferring!=null)Transferring(delta);
       if(remote!=null)await remote.DownloadReleaseEntry(log,asset,localFile,progress,token).ConfigureAwait(false);
       else {
          using(var f=new FileStream(Path.Combine(folder,asset.FileName),FileMode.Open,FileAccess.Read,FileShare.Read,131072,true)){
             if(f.Length!=asset.Size)throw new InvalidDataException("更新包不完整。");
             using(var w=new FileStream(localFile,FileMode.Create,FileAccess.Write,FileShare.None,131072,true)){
                byte[] b=new byte[131072];int n,last=-1;
                while((n=await f.ReadAsync(b,0,b.Length,token).ConfigureAwait(false))!=0){
                   stop.ThrowIfCancellationRequested();
                   await w.WriteAsync(b,0,n,token).ConfigureAwait(false);
                   int p=(int)(100*f.Position/asset.Size);if(p!=last&&progress!=null){progress(p);last=p;}
                }
             }
          }
       }
       token.ThrowIfCancellationRequested();stop.ThrowIfCancellationRequested();
       if(new FileInfo(localFile).Length!=asset.Size||!string.Equals(HashFile(localFile),asset.SHA256,StringComparison.OrdinalIgnoreCase))
          throw new InvalidDataException("更新包 SHA-256 校验失败。");
    }
    static string Digest(Stream s){using(var sha=SHA256.Create())return BitConverter.ToString(sha.ComputeHash(s)).Replace("-","");}
    public static string HashFile(string path){using(var f=File.OpenRead(path))return Digest(f);}
    // Delta reconstruction may change ZIP compression, timestamps or entry order.
    // Hash every entry and its path to check the reconstructed contents as well.
    public static string Contents(string path){
       using(var f=File.OpenRead(path))using(var z=new ZipArchive(f,ZipArchiveMode.Read)){
          if(z.Entries.Count>1024||z.Entries.Sum(e=>e.Length)>1073741824L||z.GetEntry("lib/app/PaperMind.exe")==null)
             throw new InvalidDataException("不是 PaperMind 程序包。");
          var names=new HashSet<string>(StringComparer.OrdinalIgnoreCase);var text=new StringBuilder();
          foreach(var e in z.Entries.OrderBy(x=>x.FullName,StringComparer.Ordinal)){
             string n=e.FullName;
             if(n.StartsWith("/")||n.Contains("\\")||n.Contains(":")||n.Split('/').Contains("..")||n.Any(char.IsControl)||!names.Add(n))
                throw new InvalidDataException("程序包路径异常。");
             if(n.EndsWith("/"))continue;
             using(var s=e.Open())text.Append(n).Append('\t').Append(Digest(s)).Append('\n');
          }
          using(var bytes=new MemoryStream(Encoding.UTF8.GetBytes(text.ToString())))return Digest(bytes);
       }
    }
    public static string VerifyTarget(VelopackAsset a,string path){
       if(!Valid(a)||a.Type!=VelopackAssetType.Full)throw new InvalidDataException("目标版本无效。");
       var sum=HashFile(path);
       if(!string.Equals(sum,a.SHA256,StringComparison.OrdinalIgnoreCase)){
          var m=Regex.Match(a.NotesMarkdown??"",@"(?m)^PM-Contents-SHA256: ([0-9A-F]{64})\r?$");
          if(!m.Success||Contents(path)!=m.Groups[1].Value)throw new InvalidDataException("合成后的文件校验失败。");
       }
       return sum;
    }
 }
 public sealed class DesktopUpdate {
    public readonly UpdateManager Manager;
    public readonly PaperFeed Feed;
    readonly string folder,receipt;
    public string ReadyHash{get;private set;}
    public VelopackAsset Ready{get;private set;}
    public static string Version {get{return typeof(DesktopUpdate).Assembly.GetName().Version.ToString(3);}}
    public DesktopUpdate(string source,CancellationToken token,IVelopackLocator locator=null,IUpdateSource transport=null){
       Feed=new PaperFeed(source,token,transport);
       locator=locator??VelopackLocator.Current;
       Manager=new UpdateManager(Feed,new UpdateOptions{ExplicitChannel="win",AllowVersionDowngrade=false,MaximumDeltasBeforeFallback=8},locator);
       if(Manager.IsInstalled&&Manager.AppId==PaperFeed.Product){
          folder=locator.PackagesDir;receipt=Path.Combine(folder,"papermind-ready-v1.txt");
       }
    }
    public bool Installed{get{return folder!=null;}}
    bool Accept(VelopackAsset a){
       return Installed&&a!=null&&a.PackageId==PaperFeed.Product&&a.Type==VelopackAssetType.Full&&a.Version!=null&&
         !a.Version.IsPrerelease&&!a.Version.HasMetadata&&a.Version.CompareTo(Manager.CurrentVersion)>0&&
         a.FileName==PaperFeed.Product+"-"+a.Version+"-full.nupkg";
    }
    public bool Recover(){
       if(!Installed||!File.Exists(receipt))return false;
       string[] lines=File.ReadAllLines(receipt);
       var a=Manager.UpdatePendingRestart;
       if(lines.Length!=2||!Accept(a)||lines[0]!=a.FileName||!Regex.IsMatch(lines[1],@"\A[0-9A-F]{64}\z"))return false;
       if(PaperFeed.HashFile(Path.Combine(folder,a.FileName))!=lines[1])return false;
       ReadyHash=lines[1];Ready=a;return true;
    }
    public async Task<bool> Stage(Action<int> progress,CancellationToken token) {
       if(!Installed)throw new InvalidOperationException("请从 4.2 安装版启动。");
       token.ThrowIfCancellationRequested();
       var plan=await Manager.CheckForUpdatesAsync().ConfigureAwait(false);
       token.ThrowIfCancellationRequested();
       if(plan==null)return false;
       var a=plan.TargetFullRelease;
       if(plan.IsDowngrade||!Accept(a)||!PaperFeed.Valid(a))throw new InvalidDataException("请使用较新的正式版本。");
       string path=Path.Combine(folder,a.FileName);
       // Never adopt an unverified local package solely because its name matches.
       if(File.Exists(path)){
          try{PaperFeed.VerifyTarget(a,path);}
          catch(InvalidDataException){File.Move(path,path+"."+Guid.NewGuid().ToString("N")+".invalid");}
       }
       await Manager.DownloadUpdatesAsync(plan,progress,token).ConfigureAwait(false);
       token.ThrowIfCancellationRequested();
       string hash=PaperFeed.VerifyTarget(a,path);
       if(!Accept(Manager.UpdatePendingRestart)||Manager.UpdatePendingRestart.FileName!=a.FileName)
           throw new InvalidDataException("安装目录与更新版本不匹配。");
       token.ThrowIfCancellationRequested();
       Directory.CreateDirectory(folder);
       string temp=receipt+"."+Guid.NewGuid().ToString("N")+".tmp";
       try{
          File.WriteAllLines(temp,new[]{a.FileName,hash});
          if(File.Exists(receipt))File.Replace(temp,receipt,null);else File.Move(temp,receipt);
       }finally{if(File.Exists(temp))File.Delete(temp);}
       ReadyHash=hash;Ready=a;return true;
    }
    internal ReadingRules ReadPendingRules(){
       return Accept(Ready)?ReadingRules.Staged(Path.Combine(folder,Ready.FileName),ReadyHash):null;
    }
    public bool ReadyIsIntact(){
       return Accept(Ready)&&PaperFeed.HashFile(Path.Combine(folder,Ready.FileName))==ReadyHash;
    }
    public void ApplyAfterClose(){
       if(!ReadyIsIntact())throw new InvalidDataException("待安装文件已改变。");
       Manager.WaitExitThenApplyUpdates(Ready,false,true,new string[0]);
    }
 }
}
