using System;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Automation;
using Markdig;
using Markdig.Extensions.EmphasisExtras;
using D=System.Windows.Documents;
using Md=Markdig.Syntax;
using Mi=Markdig.Syntax.Inlines;
using Mt=Markdig.Extensions.Tables;

namespace PaperMind {
 public partial class Reader {
   // Build native, selectable text. Never pass answers or PDF text to HTML,
   // XAML, a browser, an image loader, or a URI navigation handler.
   sealed class AnswerMarkup {
     readonly QuestionTurn turn;
     readonly Reader owner;
     int formulaCount;
     D.Inline MathSpan(string expression,bool display){
       return ++formulaCount<=90?Formula(expression,display):new D.Run(expression);
     }
     public AnswerMarkup(Reader reader,QuestionTurn record){owner=reader;turn=record;}
     void Literal(D.InlineCollection target,string text){
       if(turn==null||turn.Sources==null||text.IndexOf('[')<0){target.Add(new D.Run(text));return;}
       int from=0;
       foreach(Match m in Regex.Matches(text,@"\[S(\d{1,3})\]",RegexOptions.IgnoreCase)){
         if(m.Index>from)target.Add(new D.Run(text.Substring(from,m.Index-from)));
         int n=int.Parse(m.Groups[1].Value);
         if(n>0&&n<=turn.Sources.Count){
           var v=turn.Sources[n-1];
           var link=new D.Hyperlink(new D.Run(m.Value)){Foreground=B(accent),FontWeight=FontWeights.SemiBold,
             ToolTip=v.Label+"   "+v.Title+"\n"+Shelf.Clip(Shelf.Clean(v.Text),180)};
           link.Click+=delegate{try{owner.OpenSource(ReadingScope.Anchor(turn,n));}catch(Exception ex){owner.Notice(ex.Message,true);}};
           target.Add(link);
         }else target.Add(new D.Run(m.Value+"（未匹配）"){Foreground=B(amber)});
         from=m.Index+m.Length;
       }
       if(from<text.Length)target.Add(new D.Run(text.Substring(from)));
     }
     static readonly MarkdownPipeline pipeline=new MarkdownPipelineBuilder()
       .DisableHtml().UseMathematics().UsePipeTables().UseTaskLists()
       .UseEmphasisExtras(EmphasisExtraOptions.Strikethrough).Build();
     static readonly FontFamily mono=new FontFamily("Consolas, Microsoft YaHei UI");
     public void Append(D.FlowDocument doc,string source){
       var content=new D.Section{Margin=new Thickness(0)};
       Blocks(content.Blocks,Markdown.Parse(NormalizeTeX(source),pipeline),doc.FontSize,0);
       if(content.Blocks.Count==0&&source.Length>0)content.Blocks.Add(Plain(source));
       doc.Blocks.Add(content);
     }
     void Inlines(D.InlineCollection outText,Mi.ContainerInline items,int depth){
       if(items==null)return;
       if(depth>48)throw new FormatException();
       var pending=new System.Text.StringBuilder();
       foreach(var value in items){
         var literal=value as Mi.LiteralInline;
         if(literal!=null){pending.Append(literal.Content.ToString());continue;}
         if(pending.Length!=0){Literal(outText,pending.ToString());pending.Clear();}
         var math=value as Markdig.Extensions.Mathematics.MathInline;
         if(math!=null){outText.Add(MathSpan(math.Content.ToString(),false));continue;}
         if(value is Mi.LineBreakInline){outText.Add(new D.LineBreak());continue;}
         var code=value as Mi.CodeInline;
         if(code!=null){
           outText.Add(new D.Run(code.Content){FontFamily=mono,Background=B("#EDF1F8"),Foreground=B("#254570")});
           continue;
         }
         var task=value as Markdig.Extensions.TaskLists.TaskList;
         if(task!=null){outText.Add(new D.Run(task.Checked?"☑ ":"☐ "){Foreground=B(teal)});continue;}
         var entity=value as Mi.HtmlEntityInline;
         if(entity!=null){outText.Add(new D.Run(entity.Transcoded.ToString()));continue;}
         var auto=value as Mi.AutolinkInline;
         if(auto!=null){outText.Add(new D.Run(auto.Url){Foreground=B(accent)});continue;}
         var parent=value as Mi.ContainerInline;
         if(parent==null){outText.Add(new D.Run(value.ToString()));continue;}
         var span=new D.Span();
         var emph=parent as Mi.EmphasisInline;
         if(emph!=null){
           if(emph.DelimiterChar=='~')span.TextDecorations=TextDecorations.Strikethrough;
           else{
             if(emph.DelimiterCount>=2){span.FontWeight=FontWeights.Bold;span.Foreground=B(ink);}
             if(emph.DelimiterCount%2==1)span.FontStyle=FontStyles.Italic;
           }
         }
         var link=parent as Mi.LinkInline;
         if(link!=null){
           span.Foreground=B(accent);span.ToolTip=link.Url;
           if(link.IsImage)span.Inlines.Add(new D.Run("图片 · "));
           if(parent.FirstChild==null)span.Inlines.Add(new D.Run(link.Url??""));
         }
         Inlines(span.Inlines,parent,depth+1);outText.Add(span);
       }
       if(pending.Length!=0)Literal(outText,pending.ToString());
     }
     void Blocks(D.BlockCollection output,Md.ContainerBlock container,double size,int depth){
       if(depth>24)throw new FormatException();
       foreach(var block in container){
         var heading=block as Md.HeadingBlock;
         var leaf=block as Md.LeafBlock;
         if(block is Markdig.Extensions.Mathematics.MathBlock){
           var eq=new D.Paragraph(MathSpan(leaf.Lines.ToString(),true)){Margin=new Thickness(0,5,0,11),TextAlignment=TextAlignment.Center};
           eq.ClearValue(D.Block.LineHeightProperty);output.Add(eq);
         }else if(heading!=null||block is Md.ParagraphBlock){
           var para=new D.Paragraph{Margin=new Thickness(0,0,0,depth>0?4:9)};
           if(heading!=null){
             para.FontSize=size+(heading.Level==1?6:heading.Level==2?4:2);
             para.FontWeight=FontWeights.Bold;para.Foreground=B(ink);para.LineHeight=Math.Round(para.FontSize*1.48);
             para.Margin=new Thickness(0,output.Count==0?0:8,0,7);
           }
           Inlines(para.Inlines,leaf.Inline,0);output.Add(para);
         }else if(block is Md.ThematicBreakBlock){
           output.Add(new D.Paragraph{BorderBrush=B(line),BorderThickness=new Thickness(0,1,0,0),
              FontSize=1,LineHeight=1,Margin=new Thickness(0,5,0,6)});
         }else if(block is Md.QuoteBlock){
           var quote=new D.Section{Padding=new Thickness(12,8,10,6),Margin=new Thickness(0,2,0,11),
             BorderBrush=B("#51A6FA"),BorderThickness=new Thickness(3,0,0,0),
             Foreground=B("#314662"),Background=B("#F0F6FF")};
           Blocks(quote.Blocks,(Md.QuoteBlock)block,size,depth+1);output.Add(quote);
         }else if(block is Md.ListBlock){
           var mdList=(Md.ListBlock)block;
           var list=new D.List{MarkerStyle=mdList.IsOrdered?TextMarkerStyle.Decimal:TextMarkerStyle.Disc,
             MarkerOffset=5,Padding=new Thickness(mdList.IsOrdered?26:19,0,0,0),Margin=new Thickness(0,1,0,7)};
           int first;
           if(mdList.IsOrdered&&int.TryParse(mdList.OrderedStart,out first)&&first>0&&first<100000)list.StartIndex=first;
           foreach(var child in mdList.OfType<Md.ListItemBlock>()){
             var item=new D.ListItem{Margin=new Thickness(0,0,0,mdList.IsLoose?6:1)};
             Blocks(item.Blocks,child,size,depth+1);list.ListItems.Add(item);
           }
           output.Add(list);
         }else if(block is Md.CodeBlock){
           var code=Plain(leaf.Lines.ToString().TrimEnd('\r','\n'));
           code.FontFamily=mono;code.FontSize=size-.5;code.Foreground=B("#27405B");
           code.Background=B("#F1F4FA");code.Padding=new Thickness(10,7,10,7);
           output.Add(code);
         }else if(block is Mt.Table){
           output.Add(Table((Mt.Table)block,size,depth));
         }else if(block is Md.ContainerBlock){
           Blocks(output,(Md.ContainerBlock)block,size,depth+1);
         }else if(leaf!=null&&leaf.Inline!=null){
           var para=new D.Paragraph();Inlines(para.Inlines,leaf.Inline,0);output.Add(para);
         }
       }
     }
     D.Table Table(Mt.Table source,double size,int depth){
       int count=source.OfType<Mt.TableRow>().Select(row=>row.Count).DefaultIfEmpty(0).Max();
       if(count<1||count>48)throw new FormatException();
       var table=new D.Table{CellSpacing=0,Margin=new Thickness(0,3,0,11),FontSize=size-.5,
         BorderBrush=B(line),BorderThickness=new Thickness(1,1,0,0)};
       for(int k=0;k<count;k++)table.Columns.Add(new D.TableColumn{Width=new GridLength(1,GridUnitType.Star)});
       var group=new D.TableRowGroup();table.RowGroups.Add(group);
       foreach(var row in source.OfType<Mt.TableRow>()){
         var target=new D.TableRow{Background=B(row.IsHeader?"#F1F3F6":group.Rows.Count%2==0?"#F8FAFD":white)};
         if(row.IsHeader)target.FontWeight=FontWeights.Bold;
         foreach(var cell in row.OfType<Mt.TableCell>()){
           var box=new D.TableCell{Padding=new Thickness(6,5,6,1),BorderThickness=new Thickness(0,0,1,1),BorderBrush=B(line)};
           Blocks(box.Blocks,cell,size,depth+1);
           if(box.Blocks.Count==0)box.Blocks.Add(new D.Paragraph());
           target.Cells.Add(box);
         }
         group.Rows.Add(target);
       }
       return table;
     }
   }

   static D.Paragraph Plain(string text){
     return new D.Paragraph(new D.Run(text??"")){Margin=new Thickness(0,0,0,10)};
   }
   static void SectionLabel(D.FlowDocument doc,string label){
     var p=Plain(label);p.FontSize=13;p.Foreground=B(teal);p.FontWeight=FontWeights.Bold;
     p.Margin=new Thickness(0,doc.Blocks.Count==0?0:8,0,6);doc.Blocks.Add(p);
   }
   void AppendAnswer(D.FlowDocument doc,string text,QuestionTurn record=null){
     try{new AnswerMarkup(this,record).Append(doc,text);}
     catch(Exception){doc.Blocks.Add(Plain(text));}
   }
   RichTextBox ReadingText(double size,bool scroll){
     var doc=new D.FlowDocument{FontFamily=FontFamily,FontSize=size,LineHeight=Math.Round(size*1.68),
       PagePadding=new Thickness(0),TextAlignment=TextAlignment.Left,Foreground=B("#25262A")};
     var view=new RichTextBox(doc){IsReadOnly=true,IsUndoEnabled=false,IsDocumentEnabled=true,
       BorderThickness=new Thickness(0),Background=Brushes.Transparent,Padding=new Thickness(0),
       HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,
       VerticalScrollBarVisibility=scroll?ScrollBarVisibility.Auto:ScrollBarVisibility.Disabled};
     AutomationProperties.SetName(view,"AI 回答");
     // Embedded replies share the sidebar/history scrollbar. A RichTextBox
     // can otherwise consume wheel input even with its own scrollbar disabled.
     if(!scroll)view.PreviewMouseWheel+=delegate(object sender,MouseWheelEventArgs e){
       var parent=VisualTreeHelper.GetParent(view) as UIElement;
       if(parent==null||e.Handled||Keyboard.Modifiers!=ModifierKeys.None)return;
       e.Handled=true;
       parent.RaiseEvent(new MouseWheelEventArgs(e.MouseDevice,e.Timestamp,e.Delta){RoutedEvent=Mouse.MouseWheelEvent});
     };
     return view;
   }
   RichTextBox AnswerText(string text,double size=14,QuestionTurn record=null){
     var view=ReadingText(size,false);
     AppendAnswer(view.Document,text,record);return view;
   }
   FrameworkElement NoteText(string text,double size){
     if(text.StartsWith("[AI 草稿",StringComparison.Ordinal))return AnswerText(text,size);
     return T(text,size,ink);
   }
   void ReadAnswer(QuestionTurn turn){
     if(turn==null)return;
     OpenFormatted("AI 回答   ·   "+P.Label(turn.Page),turn.A,doc=>AppendAnswer(doc,turn.A,turn),"Markdown 原文");
   }
   // Keep the original text separate. Switching views and copying never
   // round-trip Markdown through WPF, so no characters or whitespace are lost.
   void OpenFormatted(string title,string raw,Action<D.FlowDocument> render,string sourceLabel){
     var area=new DockPanel();
     var view=ReadingText(15.5,true);render(view.Document);
     var source=Input(raw,14,true);source.IsReadOnly=true;source.BorderThickness=new Thickness(0);
     source.Padding=new Thickness(0);source.FontFamily=new FontFamily("Consolas, Microsoft YaHei UI");
     source.VerticalScrollBarVisibility=ScrollBarVisibility.Auto;
     var body=Box(view);body.Margin=new Thickness(24,15,16,16);
     var tabs=Stack(true);
     Action<bool> switchTo=null;
     switchTo=asText=>{
       body.Child=asText?(UIElement)source:view;
       tabs.Children.Clear();
       tabs.Children.Add(Btn("排版阅读",()=>switchTo(false),asText?"small":"tab","",11,13));
       tabs.Children.Add(M(Btn(sourceLabel,()=>switchTo(true),asText?"tab":"small","",11,13),5));
     };
     switchTo(false);
     var controls=Pair(tabs,Btn("复制原文",()=>Copy(raw),"link","\uE8C8",7,13));
     At(area,Edge(M(controls,18,7),0,0,0,1));area.Children.Add(body);
     Popup(title,area,820,null,true);
   }
 }
}
