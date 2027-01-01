using System;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Automation;
using System.Windows.Input;
using System.Threading;

namespace PaperMind {
 public partial class Reader {
   Button engineButton;
   void RefreshEngineLabel(){
      if(engineButtonLabel==null||Engine==null)return;
      string who=Plan.ServiceName(Engine.Model);
      engineButtonLabel.Text=Frame.ActualWidth>=1010?"AI 翻译 · "+who:"AI 翻译";
      engineButtonLabel.Foreground=B(Engine.Online?teal:ink);
      if(engineButton!=null)engineButton.ToolTip="当前使用 "+Engine.Provider+"。点击选择翻译接口  Ctrl+,";
   }
   Button EngineRow(string name,string description,string icon,string color,bool active,Action action){
      var grid=Gr(36,-1,24);
      var tile=Box(Symbol(icon,15,color),active?white:"#F1F4FA",0,6);
      tile.Height=tile.Width=29;tile.HorizontalAlignment=HorizontalAlignment.Left;Col(grid,tile,0);
      var text=Stack();Add(text,Single(name,13.5,active?accent:ink,true));
      Add(text,Single(description,12,gray),1);Col(grid,text,1);
      Col(grid,Symbol(active?"\uE73E":"\uE76C",active?14:10,active?teal:muted),2);
      var row=Click(grid,action,active?pale:white,"none",9,5,true);
      row.Tag=name;AutomationProperties.SetName(row,name+" "+description);
      return row;
   }
   public void EngineMenu(){
      if(busy||connecting!=null||exportJob!=null){Notice("请等待当前操作完成。");return;}
      DismissLookup();ClosePopup();
      var menu=M(Stack(),10,9);var data=Connection.Data;
      var title=Pair(Single("AI 翻译接口",15.5,ink,true),Btn("账号设置",()=>Accounts(),"link","",5,12));
      Add(menu,M(title,8),0,5);
      string active=Engine.Model;
      bool gpt=!string.IsNullOrEmpty(Connection.Identity(Plan.Gpt));
      bool deep=!string.IsNullOrEmpty(Connection.Identity(Plan.DeepSeek));
      Action<string> apply=id=>{ClosePopup();if(Engine.Model!=id)ApplyEngine(id);};
      Add(menu,EngineRow("ChatGPT",gpt?data.Current.Selected+"  ·  账号与模型":"登录 ChatGPT，选择可用模型","\uE8BD",accent,active==Plan.Gpt,()=>Accounts()));
      Add(menu,EngineRow("DeepSeek",deep?(data.DeepModel==Plan.Pro?"V4 Pro":"Flash")+"  ·  管理密钥与模型":"Flash / V4 Pro  ·  配置 API Key","\uE945","#2769BE",active==Plan.DeepSeek,DeepSettings),1);
      Add(menu,EngineRow("有道翻译","通用与医学翻译  ·  有道智云","\uE774","#B55C36",active==Plan.Youdao||active==Plan.Medicine,()=>Accounts("",true)),1);
      Add(menu,EngineRow("Ollama","使用本机已安装的模型","\uE7F8",gray,!Engine.Online&&active!="",()=>TranslationSettings("",true)),1);
      Add(menu,EngineRow("内置离线","英文译中文  ·  无需联网或密钥","\uE8D7",teal,active=="",()=>apply("")),1,6);
      var options=M(Stack(),9);
      var fast=new CheckBox{Content="并行加速",Tag="并行加速",IsChecked=Connection.Accelerated,FontSize=13,
         Foreground=B(ink),VerticalContentAlignment=VerticalAlignment.Center,Cursor=Cursors.Hand};
      var state=Single("",12,teal,true);
      Action update=()=>{state.Text=Connection.Accelerated?"最多同时 2 组":"每次 1 组";};
      fast.Click+=delegate{Connection.Accelerated=fast.IsChecked==true;update();};update();
      Add(options,Pair(fast,state),10,4);
      Add(options,T("适用于 ChatGPT 和 DeepSeek。遇到限流时可关闭，下批生效。",12,gray),0,4);
      Add(menu,Edge(options,0,1));
      var card=Box(Scroll(menu),white,0,10,"#CED5E6");
      card.Width=346;card.VerticalAlignment=VerticalAlignment.Top;card.HorizontalAlignment=HorizontalAlignment.Right;
      var layer=new Grid{Background=B("#10132B53")};
      Action place=()=>{
        double pos=engineButton.TranslatePoint(new Point(engineButton.ActualWidth,engineButton.ActualHeight),Frame).X;
        double inset=Math.Max(10,Math.Min(Frame.ActualWidth-card.Width-10,Frame.ActualWidth-pos));
        card.Margin=new Thickness(0,57,inset,8);card.MaxHeight=Math.Max(250,Frame.ActualHeight-69);
      };
      place();layer.SizeChanged+=delegate{if(shade==layer)place();};
      layer.Children.Add(card);shade=layer;Frame.Children.Add(layer);
      layer.MouseDown+=delegate(object sender,MouseButtonEventArgs e){if(e.OriginalSource==layer){e.Handled=true;ClosePopup();}};
      main.IsEnabled=false;Keyboard.ClearFocus();menu.MoveFocus(new TraversalRequest(FocusNavigationDirection.First));
   }

   public void DeepSettings(){
      if(busy||connecting!=null||exportJob!=null)return;
      var hub=Connection;var data=hub.Data;
      bool saved=!string.IsNullOrEmpty(data.DeepKey);
      var body=M(Stack(),22,16);
      Add(body,Pair(Single("DeepSeek 开放平台",14,ink,true),Btn("获取 API Key",()=>{
         Process.Start(new ProcessStartInfo("https://platform.deepseek.com/api_keys"){UseShellExecute=true});
      },"link","\uE8A7",6,12.5)),0,7);
      var key=new PasswordBox{Height=36,Padding=new Thickness(9,6,9,6),FontSize=14,MaxLength=512,BorderBrush=B("#CDD6E7")};
      AutomationProperties.SetName(key,"DeepSeek API Key");
      Add(body,T(saved?"已保存密钥，留空沿用。输入新密钥可替换。":"在此输入 DeepSeek API Key",12.5,gray),0,5);
      Add(body,key,0,5);
      Add(body,T(hub.SessionOnly?"当前 Windows 无法加密保存，密钥仅在本次运行有效。":"密钥由当前 Windows 用户加密保存，不写入文献库备份。",12,muted),0,13);
      var choice=new ComboBox{MinHeight=34,Padding=new Thickness(8,6,8,5),FontSize=13,Tag="DeepSeek 模型"};
      choice.Items.Add("DeepSeek Flash    ·    日常阅读");
      choice.Items.Add("DeepSeek V4 Pro    ·    复杂段落");
      choice.SelectedIndex=data.DeepModel==Plan.Pro?1:0;
      Add(body,T("翻译模型",13,ink,true),0,6);Add(body,choice,0,12);
      Add(body,Box(T("仅切换翻译接口。划译、双语阅读和 PDF 导出会将所需文字发送给 DeepSeek，按 API 用量计费。"+(Dual?"启用后会处理当前页。":"")+"文献问答仍沿用原设置。",12.5,amber),"#FFF6E7",11,7),0,10);
      var status=T("验证密钥时仅查询模型列表。",12.5,gray);Add(body,status,0,10);
      var use=Btn("使用 DeepSeek 翻译",()=>{},"main","",12,13);
      var verify=Btn("验证密钥",()=>{},"outline","",9,13);
      var erase=Btn("清除密钥",()=>{},"small","",4,12.5);Reveal(erase,saved);
      var controls=Pair(erase,Group(M(verify,6),use));Add(body,controls,0,4);
      CancellationTokenSource active=null;bool validated=false;
      key.PasswordChanged+=delegate{validated=false;};
      choice.SelectionChanged+=delegate{validated=false;};
      Action<bool> run=async enable=>{
         if(active!=null)return;
         string current=key.Password.Trim();
         if(current=="")current=data.DeepKey;
         if(string.IsNullOrEmpty(current)){status.Foreground=B(amber);status.Text="请先填写 DeepSeek API Key。";return;}
         var model=choice.SelectedIndex==1?Plan.Pro:Plan.Flash;
         var request=new CancellationTokenSource();active=request;
         controls.IsEnabled=key.IsEnabled=choice.IsEnabled=false;
         status.Text="正在验证密钥和模型…";status.Foreground=B(gray);
         try{
            if(!enable||(!validated&&(current!=data.DeepKey||model!=data.DeepModel)))
               await hub.CheckDeepSeek(current,model,request.Token);
            if(request.IsCancellationRequested||closed)return;
            if(!enable){validated=true;status.Text="验证通过，所选模型可用。点击“使用 DeepSeek 翻译”启用。";status.Foreground=B(teal);return;}
            hub.SaveDeepSeek(current,model);
            key.Clear();ClosePopup();ApplyEngine(Plan.DeepSeek);
         }catch(Exception ex){if(!request.IsCancellationRequested){status.Text=Plan.Info(ex);status.Foreground=B(amber);}}
          finally{active=null;request.Dispose();controls.IsEnabled=key.IsEnabled=choice.IsEnabled=true;}
      };
      verify.Click+=delegate{run(false);};use.Click+=delegate{run(true);};
      erase.Click+=delegate{
         try{
            if(Engine.Model==Plan.DeepSeek)ApplyEngine("");
            hub.SaveDeepSeek("",Plan.Flash);key.Clear();ClosePopup();Notice("已清除 DeepSeek API Key。");
         }catch(Exception ex){status.Text=Plan.Info(ex);status.Foreground=B(amber);}
      };
      Popup("DeepSeek 翻译",body,484,()=>{if(active!=null)active.Cancel();key.Clear();});
      if(!saved)key.Focus();
   }
 }
}
