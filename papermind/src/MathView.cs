using System;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Automation;
using D=System.Windows.Documents;
using WpfMath;
using WpfMath.Parsers;
using WpfMath.Rendering;
using XamlMath;

namespace PaperMind {
 public partial class Reader {
   // Restrict TeX from generated answers to short mathematical expressions.
   static readonly Regex AllowedTeX=new Regex(@"^(?:frac|dfrac|tfrac|binom|sqrt|sum|prod|int|iint|infty|partial|nabla|pm|mp|times|div|cdot|ldots|cdots|dots|ldotp|leq?|geq?|neq?|approx|equiv|sim|propto|to|mapsto|in|notin|cup|cap|subset|subseteq|forall|exists|left|right|langle|rangle|lvert|rvert|vert|mid|big|Big|log|ln|sin|cos|tan|exp|max|min|lim|sup|inf|det|Pr|hat|widehat|bar|dot|ddot|tilde|vec|overline|underline|text|mathrm|mathbf|mathit|mathcal|mathbb|operatorname|quad|qquad|rightarrow|Rightarrow|alpha|beta|gamma|delta|epsilon|varepsilon|zeta|eta|theta|iota|kappa|lambda|mu|nu|xi|pi|rho|sigma|tau|upsilon|phi|varphi|chi|psi|omega|Gamma|Delta|Theta|Lambda|Xi|Pi|Sigma|Upsilon|Phi|Psi|Omega)$");
   static string NormalizeTeX(string text){
     if(!text.Contains(@"\(")&&!text.Contains(@"\["))return text;
     return Regex.Replace(text,@"(?s)(?<tick>\x60+|~{3,}).*?\k<tick>|\\\((?<a>[^\r\n]{1,460}?)\\\)|\\\[(?<b>.{1,460}?)\\\]",m=>{
       if(m.Groups["a"].Success)return "$"+m.Groups["a"].Value.Trim()+"$";
       if(m.Groups["b"].Success)return "\n\n$$\n"+m.Groups["b"].Value.Trim()+"\n$$\n\n";
       return m.Value;
     },RegexOptions.None,TimeSpan.FromMilliseconds(150));
   }
   static D.Inline Formula(string expression,bool display){
     var text=expression.Trim();
     try{
       if(text.Length==0||text.Length>460||Regex.IsMatch(text,@"[<>]{3}|[\u0000-\u0008\u000B\u000C\u000E-\u001F]|[#$]"))throw new FormatException();
       int level=0,ops=0;
       foreach(char c in text){
         if(c=='{'&&++level>12)throw new FormatException();
         if(c=='}'&&--level<0)throw new FormatException();
         if((c=='\\'||c=='^'||c=='_')&&++ops>55)throw new FormatException();
       }
       if(level!=0)throw new FormatException();
       foreach(Match cmd in Regex.Matches(text,@"\\([a-zA-Z]+)"))if(!AllowedTeX.IsMatch(cmd.Groups[1].Value))throw new FormatException();
       var math=WpfTeXFormulaParser.Instance.Parse(text);
       var env=WpfTeXEnvironment.Create(display?TexStyle.Display:TexStyle.Text,display?48:42,"Arial");
       var bmp=math.RenderToBitmap(env);
       var image=new Image{Source=bmp,Width=Math.Min(display?245:210,bmp.PixelWidth*.84),MaxHeight=display?120:56,Stretch=Stretch.Uniform,ToolTip=text};
       AutomationProperties.SetName(image,"公式 "+text);
       return new D.InlineUIContainer(image){BaselineAlignment=BaselineAlignment.Center};
     }catch(Exception){
       return new D.Run(text){FontFamily=new FontFamily("Cambria Math, Consolas"),Foreground=B("#364371")};
     }
   }
 }
}
