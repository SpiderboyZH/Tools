using System;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Linq;
using System.Collections.Generic;
using System.Windows.Threading;
using Newtonsoft.Json.Linq;

namespace PaperMind {
 // Only data is read before a restart. Never load a DLL, script or model worker from staging.
 public sealed class ReadingRules {
    internal readonly WordBook Glossary;
    internal readonly int Spacing;
    internal readonly string[] Templates;
    internal ReadingRules(string json){
       if(json==null||json.Length>131072)throw new InvalidDataException();
       var obj=JObject.Parse(json);
       if((int?)obj["schema"]!=1)throw new InvalidDataException();
       Spacing=(int?)obj["youdaoMinimumMs"]??1100;
       if(Spacing<1100||Spacing>4000)throw new InvalidDataException();
       var terms=obj["terms"] as JArray;
       var prompts=obj["prompts"] as JObject;
       if(terms==null||prompts==null||terms.Count>500||terms.Any(t=>t.Type!=JTokenType.String))throw new InvalidDataException();
       Glossary=new WordBook(string.Join("\n",terms.Select(t=>(string)t)));
       Templates=(string[])Reader.BuiltinPrompts.Clone();
       foreach(var p in prompts.Properties()){
          int i=Array.IndexOf(Reader.Tasks,p.Name);
          if(i<0||p.Value.Type!=JTokenType.String)throw new InvalidDataException();
          string s=((string)p.Value).Trim();
          if(s.Length==0||s.Length>1200||s.Any(char.IsControl))throw new InvalidDataException();
          Templates[i]=s;
       }
    }
    internal static ReadingRules Installed(){
       try{
          string file=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"reading-rules.json");
          if(!File.Exists(file)||new FileInfo(file).Length>131072)return null;
          return new ReadingRules(File.ReadAllText(file,Encoding.UTF8));
       }catch{return null;}
    }
    internal static ReadingRules Staged(string package,string expected){
       try{
          using(var f=File.OpenRead(package)){
             if(PaperFeed.HashFile(package)!=expected)return null;
             using(var z=new ZipArchive(f,ZipArchiveMode.Read)){
                var e=z.GetEntry("lib/app/reading-rules.json");
                if(e==null||e.Length>131072)return null;
                using(var r=new StreamReader(e.Open(),new UTF8Encoding(false,true)))return new ReadingRules(r.ReadToEnd());
             }
          }
       }catch{return null;}
    }
 }
 public sealed partial class Plan {
    internal volatile int RuleMinimumMs=1100;
    internal WordBook BuiltinTerms;
 }
 public partial class Reader {
    DispatcherTimer ruleTimer;
    void AcceptRules(ReadingRules config){
       if(config==null||closed)return;
       if(ruleTimer!=null)ruleTimer.Stop();
       if(busy||request!=null||readingRequest!=null||exportJob!=null||connecting!=null||TranslatingBook||PageTranslating||
          (readingQueue!=null&&readingQueue.Started&&!readingQueue.Complete)||(shade!=null&&updateTitle==null)){
          ruleTimer=new DispatcherTimer{Interval=TimeSpan.FromSeconds(3)};
          ruleTimer.Tick+=delegate{ruleTimer.Stop();if(!closed)AcceptRules(config);};
          ruleTimer.Start();return;
       }
       try{
          var old=Connection.BuiltinTerms;
          if((old==null?"":old.Source)!=config.Glossary.Source){
             Connection.BuiltinTerms=config.Glossary;
             try{Engine=new Language(Engine.Book,translator,Engine.Model,Connection);}
             catch{Connection.BuiltinTerms=old;return;}
          }
          Prompts=config.Templates;
          Connection.RuleMinimumMs=config.Spacing;
          // No re-render here: opening a translation page may send a billable request.
       }catch(InvalidOperationException){}
    }
 }
}
