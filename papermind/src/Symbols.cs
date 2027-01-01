using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Collections.Generic;
using UI=System.Windows.FrameworkElement;
namespace PaperMind {
 public partial class Reader {
   // Original line symbols share a 24-unit canvas to keep stroke ends and optical sizes consistent.
   static readonly Dictionary<string,string> drawings=new Dictionary<string,string>{
     {"\uE8F1","M3 4H7V20H3Z M10 4H13V20H10Z M15 5L18.5 4L22 19L18.5 20Z"},
     {"\uE82D","M12 6Q7 3 2 5V19Q7 17 12 20Q17 17 22 19V5Q17 3 12 6V20"},
     {"\uE89A","M5 4H19Q22 4 22 7V17Q22 20 19 20H5Q2 20 2 17V7Q2 4 5 4Z M12 4V20 M5 9H9 M15 9H19 M5 13H8 M15 13H18"},
     {"\uE70B","M6 3H18Q21 3 21 6V14L14 21H6Q3 21 3 18V6Q3 3 6 3Z M14 21V17Q14 14 17 14H21 M7 8H17 M7 12H11"},
     {"\uE8A9","M3 5Q3 3 5 3H8Q10 3 10 5V19Q10 21 8 21H5Q3 21 3 19Z M14 5Q14 3 16 3H19Q21 3 21 5V19Q21 21 19 21H16Q14 21 14 19Z"},
     {"\uE736","M5 3H19Q20 3 20 4V21H6Q3 21 3 18V6Q3 3 5 3Z M3 18Q3 15 6 15H20 M8 12L11 6L14 12 M9 10H13"},
     {"\uE721","M17 10A7 7 0 1 0 3 10A7 7 0 1 0 17 10 M15 15L21 21"},
     {"\uE710","M4 12H20 M12 4V20"},{"\uE738","M4 12H20"},{"\uE711","M5 5L19 19 M19 5L5 19"},
     {"\uE70D","M4 8L12 16L20 8"},{"\uE76B","M15.5 4L7.5 12L15.5 20"},{"\uE76C","M8.5 4L16.5 12L8.5 20"},
     {"\uE72A","M4 12H20 M13 5L20 12L13 19"},{"\uE72B","M4 12H20 M11 5L4 12L11 19"},
     {"\uE74E","M4 10V18Q4 21 7 21H17Q20 21 20 18V10 M7 7L12 2L17 7 M12 2V15"},
     {"\uE896","M3 15V18Q3 21 6 21H18Q21 21 21 18V15 M7 11L12 16L17 11 M12 16V3"},
     {"\uE897","M22 12A10 10 0 1 0 2 12A10 10 0 1 0 22 12 M9 9C9 5 16 5 15 9C14.6 11.5 12 11 12 14 M12 17V17.25"},
     {"\uE8A4","M7 3H17Q19 3 19 5V21L12 16.5L5 21V5Q5 3 7 3Z"},
     {"\uE823","M22 12A10 10 0 1 0 2 12A10 10 0 1 0 22 12 M12 6V12L16 14"},
     {"\uE73E","M3.5 12.5L9.5 18.5L20.5 6"},{"done","M22 12A10 10 0 1 0 2 12A10 10 0 1 0 22 12 M7 12L11 16L17 9"},
     {"\uE734","M12 2L15.1 8.6L22 9.5L17 14.4L18.25 21.6L12 18L5.75 21.6L7 14.4L2 9.5L8.9 8.6Z"},
     {"\uE8DA","M2 7Q2 4 5 4H9L12 7H19Q22 7 22 10V17Q22 20 19 20H5Q2 20 2 17Z M2 10H22"},
     {"\uE8C8","M10 8H18Q21 8 21 11V18Q21 21 18 21H10Q7 21 7 18V11Q7 8 10 8Z M3 16V6Q3 3 6 3H15"},
     {"\uE700","M5 4H19Q22 4 22 7V17Q22 20 19 20H5Q2 20 2 17V7Q2 4 5 4Z M9 4V20"},
     {"\uE8A0","M5 4H19Q22 4 22 7V17Q22 20 19 20H5Q2 20 2 17V7Q2 4 5 4Z M15 4V20"},
     {"\uE8FD","M5 4H19Q22 4 22 7V17Q22 20 19 20H5Q2 20 2 17V7Q2 4 5 4Z M9 4V20 M5 9H6 M5 13H6"},
     {"\uE740","M4 10V4H10 M4 4L10 10 M20 14V20H14 M20 20L14 14"},
     {"\uE722","M4 7H7L9 4H15L17 7H20Q22 7 22 9V17Q22 20 19 20H5Q2 20 2 17V9Q2 7 4 7Z M16 13A4 4 0 1 1 8 13A4 4 0 1 1 16 13"},
     {"\uE70F","M4 15L16 3Q18 1 20 3L21 4Q22 5 20 7L8 19L3 20Z M14 5L18 9 M12 21H21"},
     {"\uE81C","M3 10A9 9 0 1 1 5 17 M3 5V10H8 M12 7V12L15.5 14"},
     {"\uE8A5","M6 2H14L20 8V20Q20 22 18 22H6Q4 22 4 20V4Q4 2 6 2Z M14 2V8H20 M8 12H16 M8 16H14"},
     {"spark","M10 3C11 10 12 11 19 12C12 13 11 14 10 21C9 14 8 13 1 12C8 11 9 10 10 3Z M19 2V8 M16 5H22"},
     {"send","M12 20V4 M5 11L12 4L19 11"},
     {"sort","M4 5H20 M4 12H15 M4 19H10"},
     {"grid","M3 3H10V10H3Z M14 3H21V10H14Z M3 14H10V21H3Z M14 14H21V21H14Z"},
     {"rows","M4 5H5 M9 5H21 M4 12H5 M9 12H21 M4 19H5 M9 19H21"},
     {"chart","M4 4V20H21 M9 15V10 M14 15V5 M19 15V8"},
     {"idea","M9 17C9 13 5 13 5 8.7A7 7 0 0 1 19 8.7C19 13 15 13 15 17Z M10 21H14"},
     {"goal","M21 12A9 9 0 1 0 3 12A9 9 0 1 0 21 12 M16 12A4 4 0 1 1 8 12A4 4 0 1 1 16 12 M12 12L21 3"}
   };
   static UI Symbol(string key,double size=15,string c=gray){
     string path;
     if(!drawings.TryGetValue(key=="\uE735"?"\uE734":key,out path))
       return new TextBlock{Text=key,FontFamily=new FontFamily("Segoe MDL2 Assets"),Foreground=B(c),FontSize=size,HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center};
     var drawing=new Canvas{Width=24,Height=24};
     drawing.Children.Add(new Path{Data=Geometry.Parse(path),Stroke=B(c),StrokeThickness=size<=12?2.45:1.9,StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round,StrokeLineJoin=PenLineJoin.Round,Fill=key=="\uE735"?B(c):null});
     return new Viewbox{Child=drawing,Width=size,Height=size,HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center,SnapsToDevicePixels=false,UseLayoutRounding=false};
   }
   // Let WPF pick the matching shell frame for the current DPI. The in-app header
   // uses the 512 px version of the same artwork for smooth fractional scaling.
   static System.Windows.Media.Imaging.BitmapFrame LoadBrand(string resource){
     using(var stream=typeof(Reader).Assembly.GetManifestResourceStream(resource)){
       if(stream==null)throw new InvalidOperationException("缺少 PaperMind 图标资源。");
       var frame=System.Windows.Media.Imaging.BitmapFrame.Create(stream,
         System.Windows.Media.Imaging.BitmapCreateOptions.PreservePixelFormat,
         System.Windows.Media.Imaging.BitmapCacheOption.OnLoad);
       frame.Freeze();return frame;
     }
   }
   static readonly System.Windows.Media.Imaging.BitmapFrame AppIcon=LoadBrand("appicon");
   static readonly System.Windows.Media.Imaging.BitmapFrame HeaderIcon=LoadBrand("logo");
   static Image BrandMark(){
     var mark=new Image{Source=HeaderIcon,Stretch=Stretch.Uniform,Width=38,Height=38,
       VerticalAlignment=VerticalAlignment.Center,IsHitTestVisible=false,Tag="PaperMindBrand"};
     RenderOptions.SetBitmapScalingMode(mark,BitmapScalingMode.HighQuality);
     return mark;
   }
 }
}
