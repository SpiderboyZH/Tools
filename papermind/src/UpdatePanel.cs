using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Microsoft.Win32;

namespace PaperMind {
 public partial class Reader {
    DesktopUpdate desktop;
    Button updateLink,updateAction,changeSource;
    TextBlock updateIndicator,updateTitle,updateInfo,updateChannel;
    ProgressBar updateMeter;
    DispatcherTimer updateTimer;
    CancellationTokenSource checking;
    bool updateAuto=true, wasDelta, applying, updateError;
    string updateDirectory="", updateHeadline="准备检查新版本",updateDetail="下载完成后，由你决定何时重启。";
    int updatePercent=-1;
    bool UpdateReady{get{return desktop!=null&&desktop.Ready!=null;}}
    string UpdatePreferences{get{return Path.Combine(Store.Home,"software-updates-v1.txt");}}
    string RestartMarker{get{return Path.Combine(Store.Home,"restart-after-update.txt");}}
    Button UpdateLink(){
       updateIndicator=Single("软件更新",12.2,accent,true);
       updateLink=Click(Group(Symbol("\uE895",12,accent),M(updateIndicator,5)),Updates,"none","none",7,1);
       updateLink.ToolTip="软件更新与下载设置";
       System.Windows.Automation.AutomationProperties.SetName(updateLink,"软件更新");
       return updateLink;
    }
    internal void EnterDesktop(){
       int mode=4;bool restored=false;
       try{
          if(File.Exists(UpdatePreferences)){
             var p=File.ReadAllLines(UpdatePreferences);
             updateAuto=p.Length>0&&p[0]=="auto";
             if(p.Length>1)updateDirectory=p[1];
          }
          if(File.Exists(RestartMarker)){
             var state=File.ReadAllLines(RestartMarker);
             if(state.Length==4&&state[0]==DesktopUpdate.Version&&state[1]==(P==null?"":P.Id)){
                int n,t;
                if(int.TryParse(state[2],out n)&&n>=0&&n<=4)mode=n;
                if(int.TryParse(state[3],out t)&&t>=0&&t<=2)Tab=t;
                restored=true;
             }
             File.Delete(RestartMarker);
          }
       }catch{updateAuto=false;}
       Navigate(mode);
       if(restored)Notice("PaperMind 已更新至 "+DesktopUpdate.Version+"。"+(mode==0?"已回到原页，在线翻译需手动开启。":""));
       updateTimer=new DispatcherTimer{Interval=TimeSpan.FromHours(6)};
       updateTimer.Tick+=delegate{if(updateAuto&&checking==null&&!UpdateReady)CheckDesktop(false);};
       ContentRendered+=FirstDesktopFrame;
       Closed+=delegate{updateTimer.Stop();if(checking!=null)checking.Cancel();};
    }
    void FirstDesktopFrame(object sender,EventArgs e){
       ContentRendered-=FirstDesktopFrame;updateTimer.Start();CheckDesktop(true);
    }
    bool PersistUpdates(bool enabled,string dir){
       try{
          string file=UpdatePreferences, temp=file+".tmp";
          File.WriteAllLines(temp,new[]{enabled?"auto":"manual",dir},new UTF8Encoding(false));
          if(File.Exists(file))File.Replace(temp,file,null);else File.Move(temp,file);
          updateAuto=enabled;updateDirectory=dir;return true;
       }catch{SetUpdate("无法保存更新设置","请检查本地文献库目录的写入权限。",true);return false;}
    }
    void SetUpdate(string title,string detail,bool problem=false,int percent=-1){
       updateHeadline=title;updateDetail=detail;updateError=problem;updatePercent=percent;DrawUpdate();
    }
    void DrawUpdate(){
       bool running=checking!=null,ready=UpdateReady;
       updateIndicator.Text=ready?"更新就绪":running&&updatePercent>=0?"更新 "+updatePercent+"%":"软件更新";
       updateLink.ToolTip=updateHeadline+(ready?" · 点击查看":"");
       if(updateTitle==null)return;
       updateTitle.Text=updateHeadline;updateTitle.Foreground=B(updateError?amber:ready?teal:ink);
       updateInfo.Text=updateDetail;
       updateChannel.Text=updateDirectory==""?"GitHub Releases  ·  SpiderboyZH/Tools":updateDirectory;
       updateMeter.Visibility=running?Visibility.Visible:Visibility.Collapsed;
       updateMeter.IsIndeterminate=updatePercent<0;updateMeter.Value=Math.Max(0,updatePercent);
       changeSource.IsEnabled=!running&&!ready;
       var label=updateAction.Content as TextBlock;
       label.Text=ready?"重启并更新":running?"取消检查或下载":"检查更新";
       System.Windows.Automation.AutomationProperties.SetName(updateAction,label.Text);
       updateAction.IsEnabled=!applying&&(!running||!checking.IsCancellationRequested);
    }
    public void Updates(){
       if(busy||applying)return;
       var box=M(Stack(),23,14);var brand=BrandMark();
       Add(box,Group(brand,M(T("PaperMind",19,ink,true),10),Badge("版本 "+DesktopUpdate.Version)),0,17);
       var section=Stack();updateTitle=T("",15,ink,true);updateInfo=T("",13,gray);
       updateMeter=new ProgressBar{Minimum=0,Maximum=100,Height=5,Foreground=B(accent),Background=B(pale),BorderThickness=new Thickness(0)};
       Add(section,updateTitle,0,4);Add(section,updateInfo);Add(section,updateMeter,12,0);
       Add(box,Box(section,secondary,16,14,line),0,15);
       var follow=new CheckBox{Template=toggleTemplate,Content="自动检查并下载更新",IsChecked=updateAuto,FontSize=13.5,
          Foreground=B(ink),VerticalContentAlignment=VerticalAlignment.Center,Cursor=System.Windows.Input.Cursors.Hand};
       follow.Click+=delegate{
          if(!PersistUpdates(follow.IsChecked==true,updateDirectory)){follow.IsChecked=updateAuto;return;}
          if(!updateAuto&&checking!=null)checking.Cancel();
          if(checking==null&&!UpdateReady)SetUpdate(updateAuto?"已开启自动更新":"已切换为手动更新",updateAuto?"启动时及每 6 小时检查一次。":"需要时点下方“检查更新”。");
       };
       Add(box,follow,0,4);
       Add(box,T("优先下载增量包。缺少基础版本或合并失败时，会下载完整包。阅读时不会自动重启。",12.5,gray),0,13);
       updateChannel=T("",12.5,gray);updateChannel.MaxHeight=58;
       changeSource=Btn(updateDirectory==""?"选择本地清单":"恢复 GitHub",SelectUpdateDirectory,"link","",4,12.5);
       Add(box,Pair(T("更新来源",13,ink,true),changeSource),0,2);Add(box,updateChannel,0,16);
       updateAction=Click(Single("检查更新",13.5,white,true),UpdateClick,blue,"none",16,8);
       updateAction.Template=capsuleTemplate;
       var later=Btn("稍后",ClosePopup,"outline");later.HorizontalAlignment=HorizontalAlignment.Left;
       Add(box,Pair(later,updateAction));
       Popup("软件更新",box,510,delegate{updateTitle=null;updateInfo=null;updateChannel=null;updateMeter=null;updateAction=null;changeSource=null;});
       DrawUpdate();
    }
    void SelectUpdateDirectory(){
       if(checking!=null||UpdateReady)return;
       string dir="";
       if(updateDirectory==""){
          var file=new OpenFileDialog{Title="选择由你信任的发布者提供的本地更新清单",Filter="PaperMind 更新清单|releases.win.json",CheckFileExists=true,Multiselect=false};
          if(file.ShowDialog(this)!=true)return;
          dir=Path.GetDirectoryName(file.FileName);
          if(Path.GetFileName(file.FileName)!="releases.win.json"||dir.StartsWith(@"\\")){SetUpdate("请选择本地 releases.win.json","请使用本机磁盘上的完整发布目录。",true);return;}
          if(MessageBox.Show(this,"此文件夹中的程序包会成为今后的更新来源。仅在确认由你或信任的发布者维护时继续。\n\n"+dir,"信任此发布目录？",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
       }
       if(PersistUpdates(updateAuto,dir)){
          ClosePopup();SetUpdate("已切换更新来源","将使用新来源检查正式版。");Updates();CheckDesktop(false);
       }
    }
    void UpdateClick(){
       if(checking!=null){checking.Cancel();SetUpdate("正在取消…","原版仍可继续使用。");return;}
       if(!UpdateReady){CheckDesktop(false);return;}
       RestartDesktop();
    }
    void PostUpdate(CancellationTokenSource c,Action work){
       if(Dispatcher.HasShutdownStarted)return;
       Dispatcher.BeginInvoke(new Action(()=>{if(!closed&&checking==c&&!c.IsCancellationRequested)work();}));
    }
    async void CheckDesktop(bool startup){
       if(closed||checking!=null||UpdateReady)return;
       var c=new CancellationTokenSource();checking=c;var token=c.Token;
       bool onlyPending=startup&&!updateAuto;
       SetUpdate(onlyPending?"正在核对本机更新":"正在检查更新…","可以关闭此窗口，继续阅读。");
       var dir=updateDirectory;
       try{
          var client=new DesktopUpdate(dir,token);
          if(!client.Installed){SetUpdate("当前是独立构建","请使用 4.2 安装包安装，并从 PaperMind 快捷方式启动。");return;}
          wasDelta=false;
          client.Feed.Transferring=delta=>PostUpdate(c,delegate{
             wasDelta=delta;
             SetUpdate(delta?"正在下载增量包":"正在下载完整更新","下载时可以继续阅读。",false,0);
          });
          int shown=-1;
          bool staged=await Task.Run(async delegate{
             if(startup&&client.Recover())return true;
             if(onlyPending)return false;
             return await client.Stage(p=>{
                int v=Math.Min(100,Math.Max(0,p));if(Interlocked.Exchange(ref shown,v)==v)return;
                PostUpdate(c,delegate{
                  updatePercent=v;if(v>=100)updateHeadline="正在核对更新文件…";DrawUpdate();
                });
             },token).ConfigureAwait(false);
          });
          if(closed)return;
          if(staged){
             var config=await Task.Run(()=>client.ReadPendingRules());
             if(closed)return;
             desktop=client;AcceptRules(config);
             SetUpdate("可更新至 "+client.Ready.Version,(wasDelta?"增量更新已校验。":"更新包已校验。")+"重启后将回到当前文献页，默认使用离线翻译。");
          }else if(onlyPending)SetUpdate("自动更新已关闭","需要时可以手动检查更新。");
          else SetUpdate("已是最新版本","当前为 "+DesktopUpdate.Version+"，已于 "+DateTime.Now.ToString("HH:mm")+" 检查。");
       }catch(Exception ex){
          if(!closed){
             var root=ex.GetBaseException();
             if(token.IsCancellationRequested)SetUpdate("已取消","当前版本保持不变。");
             else if(root is InvalidDataException||root.GetType().Name.IndexOf("Checksum",StringComparison.OrdinalIgnoreCase)>=0)
                SetUpdate("未通过更新校验","没有安装异常文件。请检查发布包和更新清单是否配套。",true);
             else if(root is FileNotFoundException||root is DirectoryNotFoundException)
                SetUpdate("尚未找到可用的正式版",dir==""?"仓库可能未发布公开版本。也可以选择本机发布目录中的清单。":"请确认发布目录内有最新清单和对应程序包。",true);
             else SetUpdate("暂时无法检查或下载",dir==""?"请检查网络及 GitHub 上是否有可公开读取的正式版。也可以选择本地清单。":"请检查文件夹、可用空间和更新包。当前版本可照常使用。",true);
          }
       }finally{
          checking=null;c.Dispose();if(!closed)DrawUpdate();
       }
    }
    internal string RestartBlock(){
       if(busy||connecting!=null||exportJob!=null)return "请等待文献导入、导出或连接操作完成。";
       if(TranslatingBook||PageTranslating||readingRequest!=null)return "翻译尚未结束，请等本页完成或先暂停翻译。";
       if(request!=null||pending!=null)return "AI 还在回答，请等回答完成。";
       if(unsaved!=null||!string.IsNullOrWhiteSpace(question)||revision!=null||figure!=null)return "请先保存回答，发送或清空 AI 提问草稿。";
       return "";
    }
    void RestartDesktop(){
       if(applying||!UpdateReady)return;
       string reason=RestartBlock();
       if(reason!=""){SetUpdate("更新已准备好",reason,true);return;}
       if(Connection.SessionOnly&&MessageBox.Show(this,"Windows 加密当前不可用，仅本次会话中的登录、问答和缓存无法保留。确定已保存重要内容并重启吗？","重启并更新",MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
       if(!Save()){SetUpdate("暂不重启","保存阅读进度失败，请检查磁盘空间。",true);return;}
       applying=true;
       try{
          File.WriteAllLines(RestartMarker,new[]{desktop.Ready.Version.ToString(),P==null?"":P.Id,Mode.ToString(),Tab.ToString()});
          desktop.ApplyAfterClose();
       }catch{
          applying=false;desktop=null;
          try{if(File.Exists(RestartMarker))File.Delete(RestartMarker);}catch{}
          SetUpdate("未能启动更新","当前版本已保留。请重新检查更新。",true);return;
       }
       ClosePopup();Close();
    }
 }
}
