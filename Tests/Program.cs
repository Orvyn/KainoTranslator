using ScreenTranslator;
using ScreenTranslator.Capture;
using ScreenTranslator.Models;
using ScreenTranslator.Translation;
using static ScreenTranslator.Models.SubtitleTextProcessor;
using System.Collections.Concurrent;
using System.Drawing;
using System.Diagnostics;
int n = 0;
void Check(bool ok, string test) { if (!ok) throw new Exception(test); Console.WriteLine($"PASS {++n} {test}"); }
async Task Until(Func<bool> done, string name, int ms = 4200)
{
    var t = Stopwatch.StartNew();
    while (!done() && t.ElapsedMilliseconds < ms) await Task.Delay(20);
    Check(done(), name);
}
Check(SplitSpeakerAndBody("I need you\nto stay here.").Body == "I need you to stay here.", "English wrap");
Check(SplitSpeakerAndBody("明日は学校に\n行きます。").Body == "明日は学校に行きます。", "Japanese wrap");
Check(SplitSpeakerAndBody("Alice:\nReady").Speaker == "Alice", "speaker");
Check(LooksPlausible("薬"), "single kanji");
List<GlossaryEntry> glossary = [new() { SourceTerm = "Мир", TargetTerm = "World" }, new() { SourceTerm = "0" }, new() { SourceTerm = "Мир Мира", TargetTerm = "Realm" }];
var safe = GlossaryProcessor.ProtectTerms("Мира Мир Мира Мир 0", glossary, out var tags);
Check(GlossaryProcessor.RestoreTerms(safe, tags) == "Мира Realm World 0", "Unicode, overlapping and numeric terms");
Check(GlossaryProcessor.RestoreTerms("⟦0⟧ и ⟦ 0 ⟧", [("⟦0⟧", "A")]) == "A и A", "mixed placeholders");
bool rejected = false;
try { Policy.Check(TranslatorKind.Papago, "ja", "ru"); } catch (NotSupportedException) { rejected = true; }
Check(rejected, "Papago pair"); Policy.Check(TranslatorKind.Papago, "ko", "ru");
Check(Policy.Sample("ja").Contains("こんにちは"), "probe language");
try { Policy.Endpoint("http://example.org"); throw new Exception(); } catch (InvalidOperationException) { Check(true, "HTTPS"); }
Check(Policy.Local(Policy.Endpoint("http://localhost:1234/v1")), "loopback");
var settings = new AppSettings { PollingIntervalMs = 100, Region = new() { HasRegion = true }, GlossaryProfiles = [new() { Entries = [new() { SourceTerm = "Clara", Notes = "woman" }] }] };
var clone = settings.Clone(); clone.Profile.Name = "test"; Check(settings.Profile.Name != "test", "draft isolation");
var fake = new Fake();
using var engine = new TranslationEngine(settings, fake);
var archived = new ConcurrentQueue<string>(); engine.Archived += (stamp, source, target) => archived.Enqueue(target); var updates = new ConcurrentQueue<string>(); var errors = new ConcurrentQueue<string>();
engine.TextUpdated += updates.Enqueue; engine.ErrorOccurred += errors.Enqueue;
engine.ReplacementUpdated += f => { updates.Enqueue(f?.Blocks[0].Text ?? ""); f?.Dispose(); };
ScreenCapture.Text = "You received 100 gold."; engine.Start();
await Until(() => updates.Contains("You received 100 gold."), "initial");
ScreenCapture.Text = "You received 900 gold.";
await Until(() => updates.Contains("You received 900 gold."), "number changed");
ScreenCapture.Text = ""; await Until(() => updates.Last() == "", "empty panel");
ScreenCapture.Text = "retry"; await Until(() => updates.Contains("retry"), "static retry", 5500);
Check(fake.Retries == 2, "no duplicate retry");
ScreenCapture.Text = "slow"; await Until(() => fake.Slow, "slow started");
ScreenCapture.Text = "latest"; await Until(() => updates.Contains("latest"), "fresh result", 1200);
await Until(() => archived.Contains("slow"), "out-of-order response retained in history"); Check(!updates.Contains("slow"), "no late publication");
ScreenCapture.Text = "Clara\nI was ready.";
await Until(() => updates.Contains("Clara\nI was ready."), "keep original speaker");
Check(fake.Last!.GameContext!.Contains("Clara") && fake.Last.GameContext.Contains("woman"), "speaker context");
engine.ClearContext(); ScreenCapture.Text = "new game"; await Until(() => updates.Contains("new game"), "new game");
Check(fake.Last!.PreviousLines.Count == 0, "clear context");
engine.Stop(); settings.Overlay.DisplayMode = OverlayDisplayMode.ReplaceText; ScreenCapture.Text = "薬"; engine.Start();
await Until(() => updates.Last() == "薬", "overlay single kanji");
ScreenCapture.Text = ""; await Until(() => updates.Last() == "", "static empty overlay");
engine.Stop();
Check(errors.Count == 1, "only simulated failure");
Check(NormalizeForComparison("You can open the gate with the silver key.") != NormalizeForComparison("You cannot open the gate with the silver key."), "preserve negative");
Check(SplitSpeakerAndBody("Clara\nHello", settings.ActiveGlossaryEntries, true).Speaker == null, "disable names");

ScreenCapture.Text = "Items\n薬\nExit";
var menu = await engine.TranslateOnceAsync(new Rectangle(0, 0, 500, 200), default);
Check(menu == "Items\n薬\nExit", "menu lines");
Check(!engine.ManualSpeaker, "list has no speaker");
settings.Profile.Game.Corrections["Items\n薬\nExit"] = "Objects\n薬\nExit";
Check(await engine.TranslateOnceAsync(new Rectangle(0,0,500,200),default) == "Objects\n薬\nExit", "multi-block correction");
ScreenCapture.Text = "I need you\nto stay here.";
Check(await engine.TranslateOnceAsync(new Rectangle(0,0,500,200),default) == "I need you to stay here.", "flowing sentence");
ScreenCapture.Text = "Clara\nHello";
Check(await engine.TranslateOnceAsync(new Rectangle(0,0,500,200),default) == "Clara\nHello" && engine.ManualSpeaker, "known name in unified layout");
ScreenCapture.Text = "はい\nいいえ";
Check(await engine.TranslateOnceAsync(new Rectangle(0,0,500,200),default) == "はい\nいいえ", "two choices");
settings.Overlay.DisplayMode = OverlayDisplayMode.Panel;
engine.ClearContext(); ScreenCapture.Text = "Yes"; engine.Start();
await Until(() => updates.Contains("Yes0"),"first answer");
ScreenCapture.Text = "Next";
await Until(() => updates.Contains("Next"),"changed context");
ScreenCapture.Text = "Yes";
await Until(() => updates.Contains("Yes2"),"same input, new context");
int before = fake.SlowCount;
ScreenCapture.Text = "slow"; await engine.RetranslateCurrentAsync(default);
await Until(() => fake.SlowCount > before, "explicit refresh");
await Task.Delay(260); ScreenCapture.Text = "Fresh";
await Until(() => updates.Contains("Fresh"), "fresh after explicit refresh");
await Task.Delay(950);
Check(updates.Last() == "Fresh" && !updates.Contains("slow") && fake.SlowCount == before+1, "single request, no stale overwrite");
engine.Stop(); ScreenCapture.Text = "slow";
var once = engine.RetranslateCurrentAsync(default);
await Until(() => fake.SlowCount > before+1, "stopped refresh");
ScreenCapture.Text = "different"; await once;
Check(!updates.Contains("slow"), "stopped refresh rechecks frame");
ScreenCapture.Text = "slow"; engine.Start();
await Until(() => fake.SlowCount > before+2, "stopping in flight");
engine.Stop(); ScreenCapture.Text = "restart"; engine.Start();
await Until(() => updates.Contains("restart"),"new session");
await Task.Delay(900);
Check(updates.Last() == "restart" && !updates.Contains("slow"), "no prior session publication");
engine.Stop();
using (var blind = new TranslationEngine(settings,fake,getReader: _ => new NoBounds()))
{
    bool protectedHover = false;
    try { await blind.TranslateBlockAtAsync(new Rectangle(0,0,500,200),new Point(10,10),default); }
    catch (NotSupportedException) { protectedHover = true; }
    Check(protectedHover, "hover does not send unbounded block");
}
settings.Profile.Game.Corrections["Wrong"] = "Right"; ScreenCapture.Text = "Wrong";
Check(await engine.TranslateOnceAsync(new Rectangle(0, 0, 500, 200), default) == "Right", "profile correction");
var oldGame = settings.Profile.Game; oldGame.Store(settings);
var alt = new GlossaryProfile { Game = new GameOptions { Source = "ja", Target = "en", Context = "test" } };
settings.GlossaryProfiles.Add(alt); alt.Game.Activate(settings);
Check(settings.SourceLanguageKey == "ja" && settings.Ai.GameContext == "test", "switch profile");
oldGame.Activate(settings); Check(settings.SourceLanguageKey == "en" && settings.TargetLanguageKey == "ru", "restore profile");
var dir = Directory.CreateTempSubdirectory("KainoTest");
try
{
    var file = Path.Combine(dir.FullName, "settings.json");
    AppSettings.TestPath = file;
    File.WriteAllText(file, "{\"Hotkeys\":null,\"Overlay\":null,\"GlossaryProfiles\":[null]}");
    var clean = AppSettings.Load();
    Check(clean.Hotkeys != null && clean.Overlay != null && clean.GlossaryProfiles.Count == 1, "normalize nulls");
    File.WriteAllText(file,"{");
    File.WriteAllText(file+".bak","{\"SourceLanguageKey\":\"ja\",\"GlossaryProfiles\":[{\"Game\":{\"Menu\":true,\"ProcessName\":\"game.exe\"}}]}");
    var recovered = AppSettings.Load();
    Check(recovered.SourceLanguageKey == "ja" && File.Exists(file), "backup restored to disk");
    Check(AppSettings.Load().SourceLanguageKey=="ja", "backup persists on next launch");
    File.Delete(file); Check(AppSettings.Load().SourceLanguageKey=="ja", "missing primary");
    Check(recovered.Profile.Game.ProcessName=="game.exe" && !System.Text.Json.JsonSerializer.Serialize(recovered.Profile.Game).Contains("\"Menu\""),"old flag ignored, profile preserved");
    File.WriteAllText(file,"{\"GlossaryProfiles\":[{\"Id\":\"a\",\"Game\":{\"BlockLimit\":-1}},{\"Id\":\"a\"}]}");
    var normalized = AppSettings.Load();
    Check(normalized.Profile.Game.BlockLimit == 1 && normalized.GlossaryProfiles.DistinctBy(x=>x.Id).Count()==2,"duplicate ids and bounds");
    File.Delete(file); File.Delete(file+".bak");
    if (OperatingSystem.IsWindows())
    {
        clean.ApiKeys.GoogleApiKey = "placeholder-secret"; clean.ProxyList.Add("http://test:fake-pass@localhost:3128");
        Check(clean.Save(), "DPAPI write");
        Check(!File.ReadAllText(file).Contains("placeholder-secret") && !File.ReadAllText(file).Contains("fake-pass"), "no plaintext");
        Check(AppSettings.Load().ApiKeys.GoogleApiKey == "placeholder-secret", "DPAPI read");
        File.WriteAllText(file, "{");
        Check(AppSettings.Load().ApiKeys.GoogleApiKey == "placeholder-secret", "restore backup");
    }
}
finally { AppSettings.TestPath = null; dir.Delete(true); }
var calls = fake.Calls;
ScreenCapture.Text = "Items\n薬\nExit";
await engine.Diagnose(new Rectangle(0,0,500,200),default);
Check(engine.InspectionText == "Objects\n薬\nExit" && engine.Boxes.Length == 3,"inspection preserves corrected lines and boxes");
ScreenCapture.Text = "";
await engine.Diagnose(new Rectangle(0,0,500,200),default);
Check(engine.InspectionText == "" && engine.Boxes.Length == 0,"empty inspection clears old result");
Check(fake.Calls == calls, "inspection does not call translator");
var gameSettings = new AppSettings();
Check(gameSettings.OriginalKey == "F8" && gameSettings.RefreshMs == 1800 && gameSettings.HoverTranslate.BoxWidth == 520 && gameSettings.HoverTranslate.BoxHeight == 140, "shared defaults");
Check(new GameOptions().BlockLimit == 16 && new OverlaySettings().MinReplaceFont == 12, "profile defaults");
Check(InputValues.Seconds("0,15", out var comma) && comma == .15, "comma interval");
Check(InputValues.Seconds("0.15", out var dot) && dot == .15, "point interval");
Check(InputValues.Seconds("0,1",out _) && InputValues.Seconds("5",out _), "interval limits");
Check(!InputValues.Seconds("NaN",out _) && !InputValues.Seconds("0,5.1",out _) && !InputValues.Seconds("0",out _) && !InputValues.Seconds("5.1",out _), "invalid intervals");
Check(InputValues.Matches(" reAN ", "Rean", "Рин", ""), "match original");
Check(InputValues.Matches("РИН", "Rean", "Рин", ""), "match translation");
Check(InputValues.Matches("БРАТ", "Rean", "Рин", "старший брат"), "match note");
Check(!InputValues.Matches("missing", "Rean", "Рин", "") && InputValues.Matches(" ", "", "", ""), "clear search");
Check(LanguageCatalog.All.All(x=>x.DisplayName != x.RussianName) && LanguageCatalog.All.Select(x=>x.RussianName).Distinct().Count()==LanguageCatalog.All.Count,"all localized language labels");
Check(LanguageCatalog.ByKey("ja").RussianName=="Японский" && LanguageCatalog.ByKey("ja").DisplayName=="Japanese", "service language metadata unchanged");
Check(EditorRules.SameGame("Game.exe", "game"), "process extension");
Check(EditorRules.SameGame("  A.b.ExE ", "a.B"), "process normalized");
Check(!EditorRules.SameGame("a.b", "a"), "process suffix retained");
Check(EditorRules.Shortcut("Ctrl+Shift+A")==EditorRules.Shortcut("shift + control + a"), "canonical shortcut modifiers");
Check(EditorRules.Shortcut("Win+F")==EditorRules.Shortcut("Windows+f"), "windows shortcut alias");
Check(EditorRules.Shortcut("Ctrl+A")!=EditorRules.Shortcut("Alt+A"), "distinct bindings");
Check(EditorRules.Shortcut(" Mouse:Right ")==EditorRules.Shortcut("mouse:right"), "mouse binding case");
Check(EditorRules.BadTerm([new(){SourceTerm="Rean"},new(){SourceTerm=" rean "}])==2,"prevent non-importable duplicate export");
Check(EditorRules.BadTerm([new(){Notes="notes only"}])==1,"do not drop orphan notes");
Check(EditorRules.BadTerm([new(){TargetTerm="target only"}])==1,"do not drop orphan translation");
Check(EditorRules.BadTerm([new(),new(){SourceTerm="リィン"}])==0,"empty draft and original-only term");
Check(EditorRules.BadTerm([new(){SourceTerm="空"},new(){SourceTerm="空港"}])==0,"overlap allowed");
Check(EditorRules.TryInterval("0,1505",out var rounded) && rounded==151,"millisecond midpoint");
Check(EditorRules.TryInterval("0.307",out var exact) && exact==307,"custom interval precision");
Check(!EditorRules.TryInterval("5,001",out _),"reject upper overflow");
var legacyUi = System.Text.Json.JsonSerializer.Deserialize<AppSettings>("{}")!.Clone();
Check(legacyUi.DismissKey=="Space" && legacyUi.OriginalKey=="F8", "legacy shortcuts preserved");
Check(legacyUi.Overlay.SpeakerColor=="#FFD166" && legacyUi.Hotkeys.History.Combo=="", "fixed accent and optional history");
legacyUi.Overlay.SpeakerColor="#12AB34"; legacyUi.DismissKey="F9"; legacyUi.OriginalKey="F10"; legacyUi.Hotkeys.History.Combo="Ctrl+Shift+H";
legacyUi.Profile.Game.Store(legacyUi);
var draft6=legacyUi.Clone();
Check(draft6.DismissKey=="F9" && draft6.OriginalKey=="F10" && draft6.Hotkeys.History.Combo=="Ctrl+Shift+H","shortcut round trip");
draft6.Overlay = new OverlaySettings();
draft6.Profile.Game.Activate(draft6);
Check(draft6.Overlay.SpeakerColor=="#12AB34","profile restores accent");
draft6.Overlay.SpeakerColor="";
Check(draft6.Overlay.SpeakerColor=="#FFD166", "reset accent");
var oldAccent = System.Text.Json.JsonSerializer.Deserialize<OverlaySettings>("""{"SpeakerColor":"","BackgroundColorRgb":"#FFFFFF"}""")!;
Check(oldAccent.SpeakerColor=="#FFD166","previous automatic name on light background");
oldAccent.BackgroundColorRgb="#000000";
Check(oldAccent.SpeakerColor=="#FFD166","background does not change name color");
Check(legacyUi.Overlay.SpeakerColor=="#12AB34","accent draft isolation");
var hover7 = new HoverTranslateSettings { BoxWidth=60, BoxHeight=40 };
var leftMonitor = new Rectangle(-1920,-100,1920,1080);
Check(hover7.CaptureArea(leftMonitor, new Point(-1600,440),true)==new Rectangle(-1920,260,1920,360),"monitor wide automatic band");
Check(hover7.CaptureArea(leftMonitor, new Point(-1919,-99),true).Top==-100,"top edge on secondary display");
Check(hover7.CaptureArea(leftMonitor, new Point(-1,979),true).Bottom==980,"bottom edge on secondary display");
Check(hover7.CaptureArea(leftMonitor,new Point(-1,979),false)==new Rectangle(-60,940,60,40),"legacy box stays inside monitor");
hover7.BoxWidth=8192; hover7.BoxHeight=4320;
Check(hover7.CaptureArea(leftMonitor,new Point(-800,440),false)==leftMonitor,"manual size clamped");
Check(hover7.CaptureArea(new Rectangle(0,0,3840,2160),new Point(120,400),true)==new Rectangle(0,40,3840,720),"4K ignores manual size");
var nearby7 = new ScreenTranslator.Ocr.OcrTextLine("full line",new Rectangle(100,50,1280,32));
var distant7 = new ScreenTranslator.Ocr.OcrTextLine("other",new Rectangle(1500,280,300,30));
Check(ScreenTranslator.Ocr.TextBlockLocator.FindBlockAt([nearby7,distant7],new Point(123,62)).Single()==nearby7,"keep full long line and discard distant block");
Check(ScreenTranslator.Ocr.TextBlockLocator.FindBlockAt([nearby7,distant7],new Point(15,325)).Count==0,"empty hover selects nothing");

var regressions = new List<string>();
void Audit(bool ok,string name)
{
    if (ok) Check(true,name);
    else { regressions.Add(name); Console.WriteLine("FAIL "+name); }
}
Audit(SplitSpeakerAndBody("Rean Schwarzer\nWe have to go!").Speaker=="Rean Schwarzer","unmarked speaker before sentence");
Audit(SplitSpeakerAndBody("リィン\n「行こう！」").Speaker=="リィン","Japanese name before quotation");
Audit(SplitSpeakerAndBody("Items\nCancel").Speaker==null,"menu is not a name");
Audit(SplitSpeakerAndBody("Rean\nLet's go!",null,true).Speaker==null,"explicit speaker opt-out");
var old9=Directory.CreateTempSubdirectory("migration");
try {
    var file = Path.Combine(old9.FullName,"settings.json");
    AppSettings.TestPath=file;
    File.WriteAllText(file,"""
    {"SourceLanguageKey":"ja","TargetLanguageKey":"ru","Overlay":{"FontSize":33,"Position":"OverCaptureArea"},
     "Region":{"HasRegion":true,"X":-1600,"Y":230,"Width":820,"Height":145},
     "Ai":{"GameContext":"Erebonia"},"Hotkeys":{"HoverTranslateCombo":{"Combo":"Ctrl+H"}},
     "GlossaryProfiles":[{"Id":"1","Name":"one","Entries":[{"SourceTerm":"Rean"}]},{"Id":"2","Name":"two","Entries":[{"SourceTerm":"Rin"}]}],"ActiveGlossaryProfileId":"1"}
    """);
    var previous=AppSettings.Load();
    Audit(previous.HoverTranslate.TriggerKey=="Ctrl+H","legacy hover binding");
    previous.ActiveGlossaryProfileId="2"; previous.Profile.Game.Activate(previous);
    Audit(previous.Region.HasRegion && previous.Region.X == -1600 && previous.Region.Height==145,"shared 2.0 region after glossary switch");
    Audit(previous.Ai.GameContext=="Erebonia" && previous.SourceLanguageKey=="ja","shared 2.0 context after glossary switch");
    Audit(previous.ActiveGlossaryEntries.Single().SourceTerm=="Rin","legacy dictionary selected");
    previous.Overlay.FontSize=22; previous.Region.Width=480;
    previous.ActiveGlossaryProfileId="1"; previous.Profile.Game.Activate(previous);
    Audit(previous.Overlay.FontSize==33 && previous.Region.Width==820,"legacy profiles have independent styles and regions");
    File.WriteAllText(file,"""{"Region":{"HasRegion":true},"GlossaryProfiles":[{"Id":"a","Game":{}},{"Id":"b","Game":{}}]}""");
    Audit(AppSettings.Load().GlossaryProfiles.All(x=>x.Game.Main==null),"do not copy regions into unconfigured modern games");
} finally { AppSettings.TestPath=null; old9.Delete(true); }

var v9 = new AppSettings().Clone();
v9.Overlay.DisplayMode=OverlayDisplayMode.ReplaceText;
v9.Ai.UseDialogueHistory=false;
var boxes9=new GeometryReader();
var counter9=new CounterTranslator();
int captures9=0;
var region9=new Rectangle(-500,30,500,300);
using(var test9=new TranslationEngine(v9,counter9,getFrame: _=>{Interlocked.Increment(ref captures9);return new Bitmap("frame");},getReader:_=>boxes9))
{
    boxes9.Lines=[new("This is an example",new(10,10,250,25)),new("of a long line.",new(10,40,120,25))];
    using(var f=await test9.TranslateOnceReplaceAsync(region9,default))
    {
        Audit(f!.Blocks.Single().Alignment==ScreenTranslator.Overlay.BlockAlignment.Left,"left-aligned wrapped dialogue");
        Audit(captures9==1,"one screenshot for manual OCR and replacement");
    }
    boxes9.Lines=[new("This is an example",new(10,10,250,25)),new("of a long line.",new(75,40,120,25)),new("Elsewhere",new(22,210,122,22))];
    using(var f=await test9.TranslateOnceReplaceAsync(region9,default))
        Audit(f!.Blocks.Length==2 && f.Blocks.All(b=>b.Alignment==ScreenTranslator.Overlay.BlockAlignment.Center),"independent centered blocks");
    boxes9.Lines=[new("Save",new(10,10,200,25)),new("Load",new(20,40,120,25))];
    using(var f=await test9.TranslateOnceReplaceAsync(region9,default))
        Audit(f!.Blocks.Length==2 && f.Blocks[1].Bounds==new Rectangle(20,40,120,25),"menu preserves real OCR rectangles");
    var hover = await test9.TranslateBlockAtAsync(region9,new Point(-460,48),default);
    Audit(hover.SourceBounds==new Rectangle(-490,40,200,55),"hover anchor covers entire selected block");
    boxes9.Lines=[new("A",new(0,0,20,20)),new("An important dialogue.",new(0,120,300,20)),new("B",new(0,230,20,20))];
    v9.Profile.Game.BlockLimit=1;
    Audit(await test9.TranslateOnceAsync(region9,default)=="An important dialogue.","budget retains substantial text");
    v9.Profile.Game.BlockLimit=16;
    boxes9.Lines=[new("Save",new(0,0,60,20)),new("Load",new(0,60,60,20)),new("Exit",new(0,120,60,20)),new("Save",new(0,180,60,20)),new("Start",new(0,240,60,20))];
    counter9.Peak=counter9.Calls=0;
    Audit(await test9.TranslateOnceAsync(region9,default)=="Save\nLoad\nExit\nSave\nStart","preserve order with varied latency");
    Audit(counter9.Peak==3,"three parallel independent requests");
    Audit(counter9.Calls==4,"deduplicate repeated labels");
}
v9.Ai.UseDialogueHistory=true; v9.Region.HasRegion=true; v9.PollingIntervalMs=100;
v9.Overlay.DisplayMode=OverlayDisplayMode.Panel;
var context9=new Fake();
using(var test9=new TranslationEngine(v9,context9))
{
    var events9=new ConcurrentQueue<string>();
    test9.TextUpdated+=events9.Enqueue;
    ScreenCapture.Text="First line.";test9.Start();
    await Until(()=>events9.Contains("First line."),"seed context");
    test9.Stop();ScreenCapture.Text="Second line.";
    await test9.TranslateOnceAsync(region9,default);
    Audit(context9.Last!.PreviousLines.Count==1,"one-time translation receives enabled context");
    test9.ClearContext();
    await test9.TranslateOnceAsync(region9,default);
    Audit(context9.Last!.PreviousLines.Count==0,"clear context affects manual requests");
}
Console.WriteLine($"Passed {n}");
if (regressions.Count!=0) throw new Exception(string.Join(", ",regressions));

sealed class GeometryReader : ScreenTranslator.Ocr.IOcrEngine
{
    public string Name=>"geometry";
    public bool ProvidesLineBounds=>true;
    public ScreenTranslator.Ocr.OcrTextLine[] Lines=[];
    public ValueTask DisposeAsync()=>ValueTask.CompletedTask;
    public Task<string> RecognizeAsync(Bitmap b,string l,CancellationToken ct)=>Task.FromResult(b.Raw);
    public Task<IReadOnlyList<ScreenTranslator.Ocr.OcrTextLine>?> RecognizeLinesAsync(Bitmap b,string l,CancellationToken ct)
        => Task.FromResult<IReadOnlyList<ScreenTranslator.Ocr.OcrTextLine>?>(Lines);
}
sealed class CounterTranslator : ITranslator
{
    public string Name=>"counter";
    public int Peak, Calls, Active;
    public async Task<string> TranslateAsync(string text,string? a,string b,CancellationToken ct)
    {
        lock(this){ Calls++; Peak=Math.Max(Peak,++Active); }
        try { await Task.Delay(text=="Save"?90:25,ct); return text; }
        finally {lock(this) Active--;}
    }
}

sealed class Fake : IContextualTranslator
{
    public string Name => "test";
    public int Retries, SlowCount, Calls; public volatile bool Slow; public TranslationContext? Last;
    public Task<string> TranslateAsync(string t, string? a, string b, CancellationToken ct) => TranslateAsync(t, a, b, null, ct);
    public async Task<string> TranslateAsync(string t, string? a, string b, TranslationContext? c, CancellationToken ct)
    {
        Interlocked.Increment(ref Calls); Last = c;
        if (t == "retry" && ++Retries == 1) throw new HttpRequestException("retry");
        if (t == "slow") { Slow = true; Interlocked.Increment(ref SlowCount); await Task.Delay(850, ct); }
        return t == "Yes" ? t + c?.PreviousLines.Count : t;
    }
}

sealed class NoBounds : ScreenTranslator.Ocr.IOcrEngine
{
    public string Name => "no bounds";
    public ValueTask DisposeAsync()=>ValueTask.CompletedTask;
    public Task<string> RecognizeAsync(Bitmap b,string l,CancellationToken ct)=>Task.FromResult("unrelated");
}
