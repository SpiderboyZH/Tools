using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Velopack;
using Velopack.Sources;
using Velopack.Locators;
using PaperMind;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Controls;
public static class UpdateVerify {
 static int tests;
 static void Check(bool pass,string item){if(!pass)throw new Exception("FAILED "+item);Console.WriteLine("PASS "+item);tests++;}
 static void Reject(Action f,string item){
    try{f();}catch(Exception){Check(true,item);return;}
    throw new Exception("FAILED "+item);
 }
 static T Find<T>(DependencyObject root,string s) where T:FrameworkElement{
    if(root is T && (System.Windows.Automation.AutomationProperties.GetName(root)==s || (root as TextBlock)!=null&&((TextBlock)root).Text==s))return (T)root;
    for(int i=0;i<VisualTreeHelper.GetChildrenCount(root);i++){var result=Find<T>(VisualTreeHelper.GetChild(root,i),s);if(result!=null)return result;}
    return null;
 }
 static void Ui(){
    var win=new Reader(Path.GetFullPath("check/desktop-"+Guid.NewGuid().ToString("N")));
    Check(win.Engine.Book.Exact("chronic endometritis")=="慢性子宫内膜炎","bundled medical terms available");
    win.SaveWords("chronic endometritis = 自定义术语","");
    Check(win.Engine.Book.Exact("chronic endometritis")=="自定义术语"&&win.Engine.Book.Count==1,"user terms take priority");
    Check(win.Engine.Book.Exact("window of implantation")=="着床窗口期"&&!win.Engine.Book.Source.Contains("implantation"),"separate default and personal terms");
    win.Navigate(4);var root=win.Frame;root.Width=1250;root.Height=780;
    root.Measure(new Size(1250,780));root.Arrange(new Rect(0,0,1250,780));root.UpdateLayout();win.Updates();root.UpdateLayout();
    Check(Find<Button>(root,"检查更新")!=null&&Find<Button>(root,"选择本地清单")!=null,"update settings and local picker");
    var img=new RenderTargetBitmap(1250,780,96,96,PixelFormats.Pbgra32);img.Render(root);
    var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(img));
    using(var fs=File.Create("update-panel.png"))encoder.Save(fs);
    win.ClosePopup();win.Help();root.UpdateLayout();Check(Find<Button>(root,"软件更新")!=null,"update access from help");
    win.ClosePopup();Check(win.Save(),"save current library before restart");win.Close();
 }
 sealed class GithubFixture : IFileDownloader {
    public List<string> Seen=new List<string>();
    public string Feed;
    public Task<string> DownloadString(string url,IDictionary<string,string> h,double t){
       Seen.Add(url);
       if(url.StartsWith("https://api.github.com/repos/SpiderboyZH/Tools/releases"))
          return Task.FromResult("[{\"id\":1,\"prerelease\":false,\"draft\":false,\"tag_name\":\"v4.2.0\",\"assets\":[{\"id\":2,\"name\":\"releases.win.json\",\"url\":\"https://api.github.com/repos/SpiderboyZH/Tools/releases/assets/2\",\"browser_download_url\":\"https://github.com/SpiderboyZH/Tools/releases/download/v4.2.0/releases.win.json\"},{\"id\":3,\"name\":\"PaperMind.Desktop-4.2.0-full.nupkg\",\"url\":\"https://api.github.com/repos/SpiderboyZH/Tools/releases/assets/3\",\"browser_download_url\":\"https://github.com/SpiderboyZH/Tools/releases/download/v4.2.0/PaperMind.Desktop-4.2.0-full.nupkg\"}]}]");
       if(url.Contains("releases.win.json")||url.EndsWith("/assets/2"))return Task.FromResult(Feed);
       throw new Exception("Unexpected fixture request "+url);
    }
    public async Task<byte[]> DownloadBytes(string url,IDictionary<string,string> h,double t){return Encoding.UTF8.GetBytes(await DownloadString(url,h,t));}
    public Task DownloadFile(string url,string to,Action<int> p,IDictionary<string,string> h,double t,CancellationToken c){
       if(!url.EndsWith("/PaperMind.Desktop-4.2.0-full.nupkg")&&!url.EndsWith("/assets/3"))throw new Exception("Unexpected asset");
       File.WriteAllBytes(to,new byte[4096]);return Task.FromResult(true);
    }
 }
 public static int Run(string[] args){
    var root=Path.GetFullPath("check/updates-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(root);
    var a=new VelopackAsset{FileName="PaperMind.Desktop-4.2.0-full.nupkg",Type=VelopackAssetType.Full,PackageId=PaperFeed.Product,Version=SemanticVersion.Parse("4.2.0"),Size=4096,SHA256=new string('A',64)};
    Check(PaperFeed.Valid(a),"stable x64 full package");
    a.FileName="../"+a.FileName;Check(!PaperFeed.Valid(a),"reject paths");a.FileName=Path.GetFileName(a.FileName);
    a.PackageId="Other";Check(!PaperFeed.Valid(a),"reject other product");a.PackageId=PaperFeed.Product;
    a.Version=SemanticVersion.Parse("4.3.0-beta");Check(!PaperFeed.Valid(a),"no preview builds");a.Version=SemanticVersion.Parse("4.2.0");
    a.SHA256="";Check(!PaperFeed.Valid(a),"require SHA256");a.SHA256=new string('A',64);
    var folder=new PaperFeed(root,CancellationToken.None);
    var fpath=Path.Combine(root,a.FileName);
    File.WriteAllBytes(fpath,new byte[4096]);
    Reject(()=>folder.DownloadReleaseEntry(null,a,fpath+".test",null,CancellationToken.None).GetAwaiter().GetResult(),"reject corrupt download");
    a.SHA256=PaperFeed.HashFile(fpath);
    Reject(()=>folder.DownloadReleaseEntry(null,a,fpath+".cancel",null,new CancellationToken(true)).GetAwaiter().GetResult(),"cancel before copy");
    Check(!File.Exists(fpath+".cancel"),"cancel leaves no package");
    var fixture=new GithubFixture{Feed="{\"Assets\":[{\"PackageId\":\"PaperMind.Desktop\",\"Version\":\"4.2.0\",\"Type\":\"Full\",\"FileName\":\""+a.FileName+"\",\"Size\":4096,\"SHA256\":\""+a.SHA256+"\"}]}"};
    var viaHub=new PaperFeed("",CancellationToken.None,new GithubSource(PaperFeed.Repo,null,false,fixture));
    var hubAssets=viaHub.GetReleaseFeed(null,PaperFeed.Product,"win",null,null).GetAwaiter().GetResult();
    Check(hubAssets.Assets.Length==1&&hubAssets.Assets[0].SHA256==a.SHA256&&fixture.Seen.Count==2,"GitHub Releases fixture with the configured repository");
    viaHub.DownloadReleaseEntry(null,hubAssets.Assets[0],fpath+".github",i=>{},CancellationToken.None).GetAwaiter().GetResult();
    Check(viaHub.FullTransfers==1&&PaperFeed.HashFile(fpath+".github")==a.SHA256,"GitHub attachment download and integrity");
    var index=Path.Combine(root,"releases.win.json");File.WriteAllText(index,fixture.Feed);
    var loc=new TestVelopackLocator(PaperFeed.Product,"4.2.0",root);
    var same=new DesktopUpdate(root,CancellationToken.None,loc);
    Check(!same.Stage(null,CancellationToken.None).GetAwaiter().GetResult(),"same version no download");
    var newer=new DesktopUpdate(root,CancellationToken.None,new TestVelopackLocator(PaperFeed.Product,"4.3.0",root));
    Check(!newer.Stage(null,CancellationToken.None).GetAwaiter().GetResult(),"do not downgrade");
    File.WriteAllText(index,fixture.Feed.Replace(a.FileName,"..\\unexpected.exe"));
    Reject(()=>same.Stage(null,CancellationToken.None).GetAwaiter().GetResult(),"invalid release index");
    Ui();Console.WriteLine("update ok / "+tests);return 0;
 }
}
