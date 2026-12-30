using ScreenTranslator;
using ScreenTranslator.Capture;
using ScreenTranslator.Models;
using ScreenTranslator.Translation;
using System.Drawing;
using System.Collections.Concurrent;
var dir=Directory.CreateTempSubdirectory("rc1");
try{
var f=AppSettings.TestPath=Path.Combine(dir.FullName,"test.json");
File.WriteAllText(f,"{");File.WriteAllText(f+".bak","{\"SourceLanguageKey\":\"ja\"}");
Console.WriteLine("backup "+AppSettings.Load().SourceLanguageKey+" -> "+AppSettings.Load().SourceLanguageKey);
}finally{AppSettings.TestPath=null;dir.Delete(true);}
var s=new AppSettings{PollingIntervalMs=100,Region=new(){HasRegion=true,Width=400,Height=300},GlossaryProfiles=[new()]};
var api=new Probe();
using var e=new TranslationEngine(s,api);
var q=new ConcurrentQueue<string>(); e.TextUpdated+=x=>{if(x!="")q.Enqueue(x);};
ScreenCapture.Text="Items\n薬\nExit";
Console.WriteLine("rows "+(await e.TranslateOnceAsync(new Rectangle(0,0,400,300),default)).Replace("\n","|"));
ScreenCapture.Text="Yes";e.Start(); await Task.Delay(600);
ScreenCapture.Text="Next"; await Task.Delay(550);
ScreenCapture.Text="Yes";await Task.Delay(550);
Console.WriteLine("context "+string.Join(",",q));
ScreenCapture.Text="slow";var t=e.RetranslateCurrentAsync(default);await Task.Delay(270);
ScreenCapture.Text="new";await t;await Task.Delay(500);e.Stop();
Console.WriteLine("stale "+string.Join(",",q)+" requests "+api.slow);
sealed class Probe:IContextualTranslator{
 public string Name=>"probe";public int slow;
 public Task<string> TranslateAsync(string t,string? a,string b,CancellationToken ct)=>TranslateAsync(t,a,b,null,ct);
 public async Task<string> TranslateAsync(string t,string? a,string b,TranslationContext? c,CancellationToken ct){
 if(t=="slow"){slow++;await Task.Delay(950,ct);}
 return t=="Yes"?t+c?.PreviousLines.Count:t;
 }}
