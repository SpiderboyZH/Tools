using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Markup;
using System.Windows.Input;
using System.Windows.Automation;
using UI=System.Windows.FrameworkElement;
namespace PaperMind {
 public partial class Reader {
   const string railColor="#F2F4F7",canvasColor="#E5E8ED",control="#EFF1F4",secondary="#FAFBFC",blue="#0071E3";
   static LinearGradientBrush Wash(string start,string end,double angle=90){
     var fill=new LinearGradientBrush(((SolidColorBrush)B(start)).Color,((SolidColorBrush)B(end)).Color,angle);fill.Freeze();return fill;
   }
   static DropShadowEffect Lift(double blur=7,double depth=2,double alpha=.115){
     var effect=new DropShadowEffect{Color=Color.FromRgb(23,36,55),Direction=270,BlurRadius=blur,ShadowDepth=depth,Opacity=alpha,RenderingBias=RenderingBias.Performance};
     effect.Freeze();return effect;
   }
   // Static templates contain only built-in UI descriptions, never document or model text.
   static ControlTemplate Skin(string xaml){return (ControlTemplate)XamlReader.Parse("<ControlTemplate "+ns+xaml+"</ControlTemplate>");}
   static ControlTemplate ButtonSkin(int radius){
     return Skin(@"TargetType='Button'>
      <Grid Background='Transparent'>
       <Border x:Name='back' CornerRadius='"+radius+@"' Background='{TemplateBinding Background}' BorderBrush='{TemplateBinding BorderBrush}' BorderThickness='{TemplateBinding BorderThickness}' Padding='{TemplateBinding Padding}'>
        <ContentPresenter HorizontalAlignment='{TemplateBinding HorizontalContentAlignment}' VerticalAlignment='Center' RecognizesAccessKey='False'/>
       </Border>
       <Border x:Name='hover' CornerRadius='"+radius+@"' IsHitTestVisible='False'/>
      </Grid>
      <ControlTemplate.Triggers>
        <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='hover' Property='Background' Value='#0D273C55'/></Trigger>
        <Trigger Property='IsKeyboardFocused' Value='True'><Setter TargetName='back' Property='BorderBrush' Value='#4391EE'/></Trigger>
        <Trigger Property='IsPressed' Value='True'><Setter TargetName='hover' Property='Background' Value='#1F163D68'/></Trigger>
        <Trigger Property='IsEnabled' Value='False'><Setter TargetName='back' Property='Opacity' Value='.48'/></Trigger>
      </ControlTemplate.Triggers>");
   }
   static readonly ControlTemplate buttonTemplate=ButtonSkin(9),capsuleTemplate=ButtonSkin(17),rowTemplate=ButtonSkin(13);
   static readonly ControlTemplate fieldTemplate=Skin(@"TargetType='TextBox'>
     <Border x:Name='field' CornerRadius='9' BorderBrush='{TemplateBinding BorderBrush}' Background='{TemplateBinding Background}' BorderThickness='{TemplateBinding BorderThickness}'>
       <ScrollViewer x:Name='PART_ContentHost' Focusable='False' VerticalAlignment='{TemplateBinding VerticalContentAlignment}'/>
     </Border>
     <ControlTemplate.Triggers>
       <Trigger Property='IsKeyboardFocused' Value='True'><Setter TargetName='field' Property='BorderBrush' Value='#449BFF'/></Trigger>
       <Trigger Property='IsEnabled' Value='False'><Setter TargetName='field' Property='Opacity' Value='.55'/></Trigger>
     </ControlTemplate.Triggers>");
   static ControlTemplate CheckSkin(bool toggle){
     string mark=toggle?@"<Border x:Name='case' Background='#C9CBD1' CornerRadius='10' Width='30' Height='18' VerticalAlignment='Center'>
         <Border x:Name='knob' Width='14' Height='14' Background='White' CornerRadius='7' Margin='2' HorizontalAlignment='Left'/>
       </Border>":@"<Border x:Name='case' Background='White' BorderBrush='#B9BEC6' BorderThickness='1' CornerRadius='4' Width='15' Height='15' VerticalAlignment='Center'>
       <Path x:Name='knob' Data='M 1 5 L 4 8 L 10 1.5' StrokeStartLineCap='Round' StrokeEndLineCap='Round' StrokeLineJoin='Round' Stroke='White' StrokeThickness='1.8' Visibility='Hidden' HorizontalAlignment='Center' VerticalAlignment='Center'/>
       </Border>";
     string active=toggle?"<Setter TargetName='knob' Property='HorizontalAlignment' Value='Right'/>":"<Setter TargetName='knob' Property='Visibility' Value='Visible'/><Setter TargetName='case' Property='BorderBrush' Value='#0076ED'/>";
     return Skin(@"TargetType='CheckBox'><DockPanel Background='Transparent' LastChildFill='True'>"+mark+@"
        <ContentPresenter Margin='6,0,0,0' VerticalAlignment='Center' RecognizesAccessKey='False'/>
       </DockPanel>
       <ControlTemplate.Triggers>
        <Trigger Property='IsChecked' Value='True'><Setter TargetName='case' Property='Background' Value='#0076ED'/>"+active+@"</Trigger>
        <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='case' Property='BorderBrush' Value='#5EA7F5'/></Trigger>
        <Trigger Property='IsKeyboardFocused' Value='True'><Setter TargetName='case' Property='BorderBrush' Value='#005ABB'/></Trigger>
        <Trigger Property='IsEnabled' Value='False'><Setter Property='Opacity' Value='.50'/></Trigger>
       </ControlTemplate.Triggers>");
   }
   static readonly ControlTemplate toggleTemplate=CheckSkin(true);
   void InstallControls(){
     var checks=new Style(typeof(CheckBox));
     checks.Setters.Add(new Setter(Control.TemplateProperty,CheckSkin(false)));
     checks.Setters.Add(new Setter(Control.ForegroundProperty,B(gray)));
     checks.Setters.Add(new Setter(Control.CursorProperty,Cursors.Hand));Resources[typeof(CheckBox)]=checks;
     var sliders=new Style(typeof(ScrollBar));
     sliders.Setters.Add(new Setter(Control.TemplateProperty,Skin(@"TargetType='ScrollBar'>
       <Grid Background='Transparent' SnapsToDevicePixels='True' x:Name='base'>
         <Track x:Name='PART_Track' IsDirectionReversed='True' Orientation='{TemplateBinding Orientation}'>
           <Track.DecreaseRepeatButton><RepeatButton x:Name='before' Command='ScrollBar.PageUpCommand' Opacity='0' Focusable='False'/></Track.DecreaseRepeatButton>
           <Track.Thumb><Thumb x:Name='slider' Width='11' Background='#579198A3' MinHeight='18'><Thumb.Template><ControlTemplate TargetType='Thumb'>
             <Border Margin='2,2' CornerRadius='5' Background='{TemplateBinding Background}'/>
           </ControlTemplate></Thumb.Template></Thumb></Track.Thumb>
           <Track.IncreaseRepeatButton><RepeatButton x:Name='after' Command='ScrollBar.PageDownCommand' Opacity='0' Focusable='False'/></Track.IncreaseRepeatButton>
         </Track>
       </Grid><ControlTemplate.Triggers>
         <Trigger Property='Orientation' Value='Horizontal'>
           <Setter TargetName='PART_Track' Property='IsDirectionReversed' Value='False'/>
           <Setter TargetName='before' Property='Command' Value='ScrollBar.PageLeftCommand'/><Setter TargetName='after' Property='Command' Value='ScrollBar.PageRightCommand'/>
           <Setter TargetName='slider' Property='Width' Value='Auto'/><Setter TargetName='slider' Property='Height' Value='11'/><Setter TargetName='slider' Property='MinHeight' Value='0'/><Setter TargetName='slider' Property='MinWidth' Value='18'/>
           <Setter Property='Height' Value='10'/><Setter Property='Width' Value='Auto'/>
         </Trigger>
         <Trigger Property='Orientation' Value='Vertical'><Setter Property='Width' Value='10'/><Setter Property='Height' Value='Auto'/></Trigger>
         <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='slider' Property='Background' Value='#AA737B86'/></Trigger>
       </ControlTemplate.Triggers>")));
     Resources[typeof(ScrollBar)]=sliders;
     var combos=new Style(typeof(ComboBox));
     combos.Setters.Add(new Setter(Control.ForegroundProperty,B(ink)));
     combos.Setters.Add(new Setter(Control.TemplateProperty,Skin(@"TargetType='ComboBox'>
      <Grid><ToggleButton x:Name='drop' ClickMode='Press' Focusable='False' IsChecked='{Binding IsDropDownOpen,Mode=TwoWay,RelativeSource={RelativeSource TemplatedParent}}'>
       <ToggleButton.Template><ControlTemplate TargetType='ToggleButton'>
        <Border Background='#F0F2F5' CornerRadius='9' x:Name='body' BorderThickness='1' BorderBrush='#09000000'/>
        <ControlTemplate.Triggers><Trigger Property='IsMouseOver' Value='True'><Setter TargetName='body' Property='Background' Value='#E6EAF0'/></Trigger>
        <Trigger Property='IsChecked' Value='True'><Setter TargetName='body' Property='BorderBrush' Value='#4E9BEF'/></Trigger></ControlTemplate.Triggers>
       </ControlTemplate></ToggleButton.Template></ToggleButton>
       <ContentPresenter IsHitTestVisible='False' Content='{TemplateBinding SelectionBoxItem}' ContentTemplate='{TemplateBinding SelectionBoxItemTemplate}' Margin='12,5,27,5' VerticalAlignment='Center' ClipToBounds='True'/>
       <Path Data='M 1 4 L 4 1 L 7 4 M 1 8 L 4 11 L 7 8' Stroke='#545B66' StrokeThickness='1.4' StrokeLineJoin='Round' Margin='0,0,11,0' VerticalAlignment='Center' HorizontalAlignment='Right' IsHitTestVisible='False'/>
       <Popup x:Name='PART_Popup' IsOpen='{TemplateBinding IsDropDownOpen}' AllowsTransparency='True' Focusable='False' Placement='Bottom' PopupAnimation='Fade'>
        <Border Background='White' BorderBrush='#D9DFE5' BorderThickness='1' CornerRadius='10' Margin='0,3' MinWidth='{Binding ActualWidth,ElementName=drop}' MaxHeight='{TemplateBinding MaxDropDownHeight}' Padding='5'>
         <ScrollViewer VerticalScrollBarVisibility='Auto' HorizontalScrollBarVisibility='Disabled'><ItemsPresenter/></ScrollViewer>
        </Border>
       </Popup></Grid>
      <ControlTemplate.Triggers><Trigger Property='IsEnabled' Value='False'><Setter Property='Opacity' Value='.55'/></Trigger>
       <Trigger Property='IsKeyboardFocusWithin' Value='True'><Setter TargetName='drop' Property='Opacity' Value='.75'/></Trigger></ControlTemplate.Triggers>")));
     Resources[typeof(ComboBox)]=combos;
     var items=new Style(typeof(ComboBoxItem));
     items.Setters.Add(new Setter(Control.TemplateProperty,Skin(@"TargetType='ComboBoxItem'>
       <Border x:Name='row' Padding='10,5' Background='Transparent' CornerRadius='6'><ContentPresenter/></Border>
       <ControlTemplate.Triggers>
       <Trigger Property='IsSelected' Value='True'><Setter TargetName='row' Property='Background' Value='#E3F0FF'/></Trigger>
       <Trigger Property='IsHighlighted' Value='True'><Setter TargetName='row' Property='Background' Value='#0071E3'/><Setter Property='Foreground' Value='White'/></Trigger>
       </ControlTemplate.Triggers>")));
     Resources[typeof(ComboBoxItem)]=items;
   }
   static Border SegmentTray(UI child,bool round=false){
      var b=Box(child,control,3,round?24:11);b.VerticalAlignment=VerticalAlignment.Center;return b;
   }
   Button Segment(string label,bool selected,Action action,string icon="",double pad=9,double size=13,bool round=false){
     var c=selected?ink:gray;var content=Stack(true);
     if(icon!=""){var sym=Symbol(icon,15,selected?accent:gray);sym.Margin=new Thickness(0,0,6,0);content.Children.Add(sym);}
     content.Children.Add(Single(label,size,c,selected));
     var btn=Click(content,action,selected?white:"none",selected?"#0B000000":"none",pad,4);
     btn.Tag=label;AutomationProperties.SetName(btn,label);
     if(round)btn.Template=capsuleTemplate;
     if(selected)btn.BorderThickness=new Thickness(1,1,1,1.5);
     return btn;
   }
   UI SearchField(TextBox entry,string hint,double width=double.NaN){
     entry.BorderThickness=new Thickness(0);entry.Background=Brushes.Transparent;
     var field=Gr(23,-1,0);Col(field,Symbol("\uE721",15,muted),0);
     entry.Padding=new Thickness(3,6,4,6);entry.MinHeight=32;
     var fieldText=Hint(entry,hint);var caption=(TextBlock)((Grid)fieldText).Children[1];caption.Margin=new Thickness(5,0,3,0);caption.TextWrapping=TextWrapping.NoWrap;caption.TextTrimming=TextTrimming.CharacterEllipsis;
     Col(field,fieldText,1);
     var clear=Icon("\uE711","清空搜索",()=>{entry.Clear();entry.Focus();},muted,10);
     clear.Padding=new Thickness(5);Reveal(clear,entry.Text.Length!=0);Col(field,clear,2);
     entry.TextChanged+=delegate{Reveal(clear,entry.Text.Length!=0);};
     var box=Box(field,"#0C20283E",0,11,"#0B1F2632");box.Width=width;box.VerticalAlignment=VerticalAlignment.Center;
     box.Padding=new Thickness(7,0,4,0);
     entry.IsKeyboardFocusedChanged+=delegate{box.BorderBrush=B(entry.IsKeyboardFocused?"#4098F9":"#0B1F2632");};
     box.MouseLeftButtonDown+=delegate{entry.Focus();};
     return box;
   }
 }
}
