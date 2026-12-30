using System.IO;
using System.Drawing;
using System.Diagnostics;
using System.Net.Http;
using ScreenTranslator.Capture;
using ScreenTranslator.Models;
using ScreenTranslator.Ocr;
using ScreenTranslator.Overlay;
using ScreenTranslator.Translation;
using static ScreenTranslator.Models.SubtitleTextProcessor;
using Point = System.Drawing.Point;
namespace ScreenTranslator;

// Commands and publication are serialized by the WPF dispatcher. Pixel and OCR work runs off it.
public sealed class TranslationEngine : IDisposable
{
    public event Action<string>? TextUpdated, ErrorOccurred;
    public event Action<bool>? RunningStateChanged;
    public event Action<long, string, string>? Archived;
    public event Action<ReplacementFrame?>? ReplacementUpdated;
    public bool IsRunning => loop != null;
    public bool SupportsBlockDetection => ocr.ProvidesLineBounds;
    public bool AllowReplacement = true;
    public bool ReplaceModeActive => settings.Overlay.DisplayMode == OverlayDisplayMode.ReplaceText && SupportsBlockDetection && AllowReplacement;
    public long Order { get; private set; }
    public bool HasSpeaker { get; private set; }
    public bool ManualSpeaker { get; private set; }
    public string Original { get; private set; } = "";
    public Rectangle LastArea { get; private set; }
    public string Metrics { get; private set; } = "";
    public long RenderMs;
    AppSettings settings;
    GameOptions Game => settings.Profile.Game;
    IOcrEngine ocr;
    ITranslator translator;
    ProxyManager proxies;
    readonly SemaphoreSlim reader = new(1, 1), changes = new(1, 1);
    CancellationTokenSource life = new();
    CancellationTokenSource? loop;
    readonly HashSet<Task> jobs = new();
    bool changing, disposed;
    long revision;
    readonly Queue<string> context = new();
    int contextVersion;
    readonly Dictionary<string, (Answer Value, LinkedListNode<string> Node)> cache = new();
    readonly LinkedList<string> recency = new();
    readonly SemaphoreSlim blockSlots = new(3, 3);
    void ClearCache()
    {
        lock (cache) { cache.Clear(); recency.Clear(); }
    }
    Answer? Cached(string key)
    {
        lock (cache)
        {
            if (!cache.TryGetValue(key, out var item)) return null;
            recency.Remove(item.Node);
            recency.AddFirst(item.Node);
            return item.Value;
        }
    }
    void Remember(string key, Answer answer)
    {
        lock (cache)
        {
            if (cache.Remove(key, out var old)) recency.Remove(old.Node);
            cache[key] = (answer, recency.AddFirst(key));
            if (cache.Count > 512) { cache.Remove(recency.Last!.Value); recency.RemoveLast(); }
        }
    }
    readonly TimeProvider timer;
    readonly long origin;
    readonly Func<Rectangle, Bitmap> capture;
    readonly Func<AppSettings, IOcrEngine> createReader;
    long NowMs => (long)timer.GetElapsedTime(origin).TotalMilliseconds;
    public TranslationEngine(AppSettings s, ITranslator? adapter = null, TimeProvider? time = null,
        Func<Rectangle, Bitmap>? getFrame = null, Func<AppSettings, IOcrEngine>? getReader = null)
    {
        timer = time ?? TimeProvider.System;
        origin = timer.GetTimestamp();
        capture = getFrame ?? ScreenCapture.CaptureRegion;
        createReader = getReader ?? OcrEngineFactory.Create;
        settings = s; ocr = createReader(s);
        translator = TranslatorFactory.Create(s, out proxies); if (adapter != null) translator = adapter;
    }
    async Task<T> Track<T>(Func<CancellationToken, Task<T>> action, CancellationToken external)
    {
        if (changing || disposed) throw new OperationCanceledException();
        using var token = CancellationTokenSource.CreateLinkedTokenSource(life.Token, external);
        token.Token.ThrowIfCancellationRequested();
        var task = action(token.Token);
        jobs.Add(task);
        try { return await task; } finally { jobs.Remove(task); }
    }
    public void ClearContext() { context.Clear(); contextVersion++; ClearCache(); }
    public async Task ApplySettingsAsync(AppSettings s)
    {
        await changes.WaitAsync();
        try
        {
            if (disposed) return;
            var resume = IsRunning;
            changing = true; Stop(); life.Cancel();
            try { await Task.WhenAll(jobs.ToArray()); } catch { }
            await ocr.DisposeAsync(); proxies.Dispose(); life.Dispose();
            life = new(); settings = s; ClearContext();
            ocr = createReader(s); translator = TranslatorFactory.Create(s, out proxies);
            changing = false;
            if (resume) Start();
        }
        finally { changing = false; changes.Release(); }
    }
    public void Start()
    {
        if (IsRunning || changing || disposed) return;
        try { Policy.Check(settings.Translator, settings.SourceLanguageKey, settings.TargetLanguageKey); }
        catch (Exception ex) { ErrorOccurred?.Invoke(ex.Message); return; }
        if (!settings.Region.HasRegion) { ErrorOccurred?.Invoke("Выберите область захвата."); return; }
        loop = new();
        RunningStateChanged?.Invoke(true);
        _ = Track(Run, loop.Token);
    }
    public void Stop()
    {
        var old = loop; loop = null; revision++;
        old?.Cancel(); old?.Dispose();
        TextUpdated?.Invoke(""); ReplacementUpdated?.Invoke(null);
        if (old != null) RunningStateChanged?.Invoke(false);
    }
    public void Toggle() { if (IsRunning) Stop(); else Start(); }
    public void Dispose()
    {
        if (disposed) return;
        disposed = true; loop?.Cancel(); life.Cancel();
        _ = ReleaseAsync();
    }
    async Task ReleaseAsync()
    {
        try { await Task.WhenAll(jobs.ToArray()); } catch { }
        await ocr.DisposeAsync(); proxies.Dispose();
    }

    sealed record Piece(Rectangle Box, string Text, double Height, int Lines, BlockAlignment Alignment = BlockAlignment.Center);
    internal static BlockAlignment AlignmentOf(IReadOnlyList<OcrTextLine> lines)
    {
        if (lines.Count < 2) return BlockAlignment.Center;
        var left = lines.Max(l => l.Bounds.Left) - lines.Min(l => l.Bounds.Left);
        static double Mid(OcrTextLine l) => l.Bounds.Left + l.Bounds.Width / 2d;
        return lines.Max(Mid) - lines.Min(Mid) + 2 < left ? BlockAlignment.Center : BlockAlignment.Left;
    }
    sealed record Reading(Rectangle Area, List<Piece> Parts, long Hash)
    {
        public long Stamp { get; init; } = DateTime.UtcNow.Ticks;
        public string Raw => string.Join("\n", Parts.Select(x => x.Text));
        public string Key => string.Join("\u001e", Parts.Select(x => NormalizeForComparison(x.Text)));
    }
    sealed record Answer(string? Name, string Body);
    sealed record Result(Reading Input, List<Answer> Parts)
    {
        public string Text => string.Join("\n", Parts.Select(x => Combine(x.Name, x.Body)));
    }
    bool Bound => !string.IsNullOrWhiteSpace(Game.ProcessName);
    Rectangle? Client()
    {
        if (!Bound)
        {
            if (settings.Region.Relative || Game.Extras.Any(r => r.Relative) || Game.Speaker?.Relative == true) return null;
            return Rectangle.Empty;
        }
        var active = GameWindow.Active();
        return GameWindow.Match(Game.ProcessName, active.Name) ? active.Bounds : null;
    }
    public Rectangle CurrentArea => GameWindow.Resolve(settings.Region, Client() ?? Rectangle.Empty);
    async Task<Reading?> Read(Rectangle? single, Point? point, long? previous, CancellationToken ct, bool diagnostics = false, Bitmap? snapshot = null)
    {
        await reader.WaitAsync(ct);
        try
        {
            return await Task.Run(async () =>
            {
                Rectangle? client = single.HasValue ? Rectangle.Empty : Client();
                if (client == null) return null;
                var areas = single.HasValue ? new[] { single.Value } : new[] { settings.Region }.Concat(Game.Extras)
                    .Where(x => x.HasRegion).Select(x => GameWindow.Resolve(x, client.Value)).Where(r => r.Width > 0 && r.Height > 0).ToArray();
                if (areas.Length == 0) return null;
                var area = areas.Aggregate(Rectangle.Union);
                var speaker = single == null && !Game.NoSpeaker && Game.Speaker is { HasRegion: true } sp ? GameWindow.Resolve(sp, client.Value) : Rectangle.Empty;
                var frames = new List<Bitmap>(); long hash = 17;
                var clock = Stopwatch.StartNew();
                try
                {
                    foreach (var r in speaker.Width > 0 && speaker.Height > 0 ? areas.Append(speaker) : areas.AsEnumerable())
                    {
                        ct.ThrowIfCancellationRequested();
                        if (single == null && Client() != client) return null;
                        var bmp = snapshot == null ? capture(r) : (Bitmap)snapshot.Clone(); frames.Add(bmp);
                        hash = unchecked(hash * 31 + ScreenCapture.QuickHash(bmp) + r.GetHashCode());
                    }
                    captureMs = clock.ElapsedMilliseconds;
                    if (previous == hash) return new Reading(area, new(), hash);
                    clock.Restart();
                    string label = frames.Count > areas.Length ? (await ocr.RecognizeAsync(frames[^1], settings.SourceLanguageKey, ct)).Replace("\n", " ").Trim() : "";
                    var parts = new List<Piece>();
                    for (int i = 0; i < areas.Length; i++)
                    {
                        var r = areas[i]; var bmp = frames[i];
                        var lines = (ReplaceModeActive || point.HasValue || diagnostics) && SupportsBlockDetection ?
                            await ocr.RecognizeLinesAsync(bmp, settings.SourceLanguageKey, ct) : null;
                        if (lines == null)
                        {
                            if (point.HasValue) throw new NotSupportedException("Для наведения нужен Windows OCR / Hover requires Windows OCR");
                            var raw = await ocr.RecognizeAsync(bmp, settings.SourceLanguageKey, ct);
                            Add(raw, r, 24, 1);
                        }
                        else
                        {
                            var relevant = point.HasValue ? TextBlockLocator.FindBlockAt(lines, new Point(point.Value.X - r.Left, point.Value.Y - r.Top)) : lines.ToList();
                            var groups = point.HasValue ? new List<List<OcrTextLine>> { relevant } : TextBlockLocator.GroupIntoBlocks(relevant);
                            foreach (var group in groups.Where(g => g.Count > 0))
                            {
                                var box = group.Select(l => l.Bounds).Aggregate(Rectangle.Union); box.Offset(r.Location);
                                Add(string.Join("\n", group.Select(l => l.Text)), box, group.Average(l => (double)l.Bounds.Height), group.Count, group);
                            }
                        }
                        void Add(string raw, Rectangle box, double height, int count, IReadOnlyList<OcrTextLine>? geometry = null)
                        {
                            if (raw.Contains('\n') && (i != 0 || label == "" || parts.Count > 0) &&
                                SeparateRows(raw.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries), settings.ActiveGlossaryEntries, Game.NoSpeaker))
                            {
                                var rows = raw.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                                for (var index = 0; index < rows.Length; index++)
                                {
                                    if (geometry?.Count == rows.Length)
                                    {
                                        var bounds = geometry[index].Bounds;
                                        bounds.Offset(r.Location);
                                        Add(rows[index], bounds, bounds.Height, 1);
                                        continue;
                                    }
                                    var y = box.Top + index * box.Height / rows.Length;
                                    var band = new Rectangle(box.Left, y, box.Width, Math.Max(1, box.Height / rows.Length));
                                    Add(rows[index], band, band.Height, 1);
                                }
                                return;
                            }
                            raw = raw.Trim(); if (!LooksPlausible(raw) && !(single.HasValue && raw.Length > 0)) return;
                            if (i == 0 && !Game.NoSpeaker && label != "" && parts.Count == 0) raw = label.TrimEnd(':', '：') + ":\n" + raw;
                            raw = raw.ReplaceLineEndings("\n");
                            parts.Add(new(box, raw, height, count, geometry == null ? BlockAlignment.Center : AlignmentOf(geometry)));
                        }
                    }
                    int limit = Math.Clamp(Game.BlockLimit, 1, 100);
                    if (parts.Count > limit)
                        parts = parts.Select((part, index) => (part, index))
                            .OrderByDescending(x => x.part.Text.Length).Take(limit)
                            .OrderBy(x => x.index).Select(x => x.part).ToList();
                    var combined = string.Join("\n", parts.Select(x => x.Text));
                    if (Game.Corrections.TryGetValue(combined, out var correction) && parts.Count > 1 &&
                        correction.Split('\n').Length == combined.Split('\n').Length)
                    {
                        var rows = correction.Split('\n'); int offset = 0;
                        for (int j = 0; j < parts.Count; j++)
                        {
                            int count = 1 + parts[j].Text.Count(ch => ch == '\n');
                            parts[j] = parts[j] with { Text = string.Join("\n", rows, offset, count) };
                            offset += count;
                        }
                    }
                    else for (int j = 0; j < parts.Count; j++)
                        if (Game.Corrections.TryGetValue(parts[j].Text, out var fixedText)) parts[j] = parts[j] with { Text = fixedText };
                    ocrMs = clock.ElapsedMilliseconds;
                    return new Reading(area, parts, hash) { Stamp = timer.GetUtcNow().UtcTicks };
                }
                finally { foreach (var bmp in frames) bmp.Dispose(); }
            }, ct);
        }
        finally { reader.Release(); }
    }
    long captureMs, ocrMs, networkMs;
    string Stats(string stage) => $"{stage} · Capture {captureMs} ms · OCR {ocrMs} ms · API {networkMs} ms · UI {RenderMs} ms";
    public string InspectionText { get; private set; } = "";
    public Rectangle[] Boxes { get; private set; } = [];
    public async Task<string> Diagnose(Rectangle area, CancellationToken token, Bitmap? snapshot = null) => await Track(async ct =>
    {
        var r = await Read(area, null, null, ct, true, snapshot);
        InspectionText = r!.Raw;
        Boxes = r!.Parts.Select(x => x.Box).ToArray();
        return Stats("Offline") + "\n" + string.Join("\n", r!.Parts.Select(x =>
        {
            var (name, body) = SplitSpeakerAndBody(x.Text, settings.ActiveGlossaryEntries, Game.NoSpeaker);
            return $"{x.Box}  {x.Text}\n→ {name} | {body}";
        }));
    }, token);
    async Task<Result> Translate(Reading r, bool force, bool dialogue, CancellationToken ct)
    {
        Policy.Check(settings.Translator, settings.SourceLanguageKey, settings.TargetLanguageKey);
        int epoch = contextVersion;
        var watch = Stopwatch.StartNew();
        var answers = new List<Answer>();
        var recent = dialogue && settings.Ai.UseDialogueHistory ? context.ToList() : new List<string>();
        var glossary = settings.ActiveGlossaryEntries;
        bool dependent = dialogue && translator is IContextualTranslator && settings.Ai.UseDialogueHistory;
        async Task<Answer> One(Piece piece)
        {
            ct.ThrowIfCancellationRequested();
            var (name, body) = SplitSpeakerAndBody(piece.Text, glossary, Game.NoSpeaker);
            string key = Combine(name, body);
            var cacheable = !force && !dependent;
            if (cacheable && Cached(key) is { } found) return found;
            var entry = GlossaryProcessor.FindSpeakerEntry(name, glossary);
            string? speaker = name;
            if (entry != null && !string.IsNullOrWhiteSpace(entry.TargetTerm)) speaker = entry.TargetTerm;
            var ai = translator as IContextualTranslator;
            async Task<string> Request(string text, bool isName)
            {
                if (ai != null)
                {
                    var info = settings.Ai.GameContext;
                    if (!isName && name != null) info += "\nSpeaker (context only): " + name + " " + (settings.Ai.UseGlossary ? entry?.Notes : "");
                    var ctx = new TranslationContext(info, settings.Ai.UseGlossary ? glossary : Array.Empty<GlossaryEntry>(),
                        isName ? Array.Empty<string>() : recent.TakeLast(3).ToArray(), isName);
                    return await ai.TranslateAsync(text, settings.SourceLanguageKey, settings.TargetLanguageKey, ctx, ct);
                }
                var (safe, list) = await Task.Run(() =>
                {
                    var value = GlossaryProcessor.ProtectTerms(text, glossary, out var markers);
                    return (value, markers);
                }, ct);
                var translated = await translator.TranslateAsync(safe, settings.SourceLanguageKey, settings.TargetLanguageKey, ct);
                return GlossaryProcessor.RestoreTerms(translated, list);
            }
            var translated = await Request(body, false);
            if (string.IsNullOrWhiteSpace(translated)) throw new IOException("Пустой ответ / Empty response");
            if (name != null && entry == null) speaker = await Request(name, true);
            ct.ThrowIfCancellationRequested();
            var answer = new Answer(speaker, translated);
            if (dependent) recent.Add(piece.Text + " → " + Combine(speaker, translated));
            if (epoch == contextVersion && cacheable) Remember(key, answer);
            return answer;
        }
        async Task<Answer> Limited(Piece piece)
        {
            await blockSlots.WaitAsync(ct);
            try { return await One(piece); }
            finally { blockSlots.Release(); }
        }
        if (dependent || r.Parts.Count == 1)
        {
            foreach (var piece in r.Parts) answers.Add(await One(piece));
        }
        else
        {
            // Keep reading order and reuse one request for repeated menu items.
            var unique = new Dictionary<string, Task<Answer>>();
            var tasks = new List<Task<Answer>>();
            foreach (var piece in r.Parts)
            {
                if (!unique.TryGetValue(piece.Text, out var task))
                    unique[piece.Text] = task = Limited(piece);
                tasks.Add(task);
            }
            answers.AddRange(await Task.WhenAll(tasks));
        }
        networkMs = watch.ElapsedMilliseconds;
        return new Result(r, answers);
    }
    async Task<ReplacementFrame> Frame(Result result, CancellationToken ct, Bitmap? snapshot = null)
    {
        var r = result.Input;
        var blocks = r.Parts.Select((p, i) =>
        {
            var box = p.Box; box.Offset(-r.Area.X, -r.Area.Y);
            return new ReplacementBlock(box, result.Parts[i].Name, result.Parts[i].Body, p.Height, p.Lines, p.Alignment);
        }).ToArray();
        return await Task.Run(() =>
        {
            ct.ThrowIfCancellationRequested();
            var frame = new ReplacementFrame(snapshot == null ? capture(r.Area) : (Bitmap)snapshot.Clone(), r.Area.Location, blocks);
            try { frame.Prepare(ct); ct.ThrowIfCancellationRequested(); return frame; }
            catch { frame.Dispose(); throw; }
        }, ct);
    }
    async Task<bool> Show(Result result, CancellationToken ct)
    {
        var client = Client();
        if (client == null) return false;
        var stamp = revision;
        var frame = ReplaceModeActive ? await Frame(result, ct) : null;
        if (Client() != client || stamp != revision) { frame?.Dispose(); return false; }
        if (ct.IsCancellationRequested) { frame?.Dispose(); return false; }
        HasSpeaker = result.Parts.FirstOrDefault()?.Name != null;
        Order = result.Input.Stamp; Original = result.Input.Raw; LastArea = result.Input.Area;
        var sw = Stopwatch.StartNew();
        if (frame != null) ReplacementUpdated?.Invoke(frame); else TextUpdated?.Invoke(result.Text);
        RenderMs = sw.ElapsedMilliseconds; Metrics = Stats("OK"); return true;
    }
    async Task<bool> Run(CancellationToken ct)
    {
        long? hash = null; long refresh = 0, empty = 0, shown = 0, retry = 0, redrawn = 0;
        int reads = 0, failures = 0; bool growing = false;
        Reading? last = null;
        Result? visible = null;
        Task<Result>? pending = null;
        CancellationTokenSource? active = null;
        long seenRevision = revision;
        int epoch = 0;
        void Hide() { TextUpdated?.Invoke(""); ReplacementUpdated?.Invoke(null); visible = null; }
        // Keep at most three already-started requests for the history, never for the screen.
        var late = new Queue<CancellationTokenSource>();
        async Task Archive(Task<Result> task, CancellationTokenSource source, int version)
        {
            try
            {
                var result = await task;
                if (!ct.IsCancellationRequested && !source.IsCancellationRequested && version == contextVersion)
                    Archived?.Invoke(result.Input.Stamp, result.Input.Raw, result.Text);
            }
            catch { /* no retry for a line no longer visible */ }
            finally { source.Dispose(); }
        }
        void Retire()
        {
            if (pending == null || active == null || pending.IsFaulted) { Cancel(); return; }
            if (late.Count >= 3) { var first = late.Dequeue(); try { first.Cancel(); } catch (ObjectDisposedException) { } }
            late.Enqueue(active);
            var prior = pending; var handle = active; var version = epoch;
            pending = null; active = null;
            _ = Track(async token => { await Archive(prior, handle, version); return true; }, ct);
        }
        void Cancel()
        {
            active?.Cancel(); active?.Dispose(); active = null;
            if (pending != null) _ = Observe(pending);
            pending = null;
        }
        static async Task Observe(Task task) { try { await task; } catch { } }
        try
        {
            while (!ct.IsCancellationRequested)
            {
                var now = NowMs;
                try
                {
                    if (seenRevision != revision) { Cancel(); hash = null; last = null; visible = null; reads = 0; retry = 0; seenRevision = revision; }
                    var client = Client();
                    if (client == null)
                    {
                        if (last != null || visible != null) { Cancel(); Hide(); last = null; hash = null; reads = 0; retry = 0; }
                        Metrics = "Пауза · окно игры неактивно";
                    }
                    else
                    {
                        var read = await Read(null, null, settings.SkipOcrWhenFrameUnchanged && now < refresh ? hash : null, ct);
                        ct.ThrowIfCancellationRequested();
                        if (client != Client() || read == null) { Cancel(); Hide(); last = null; hash = null; reads = 0; await Task.Delay(TimeSpan.FromMilliseconds(250), timer, ct); continue; }
                        if (seenRevision != revision) continue;
                        if (hash == read.Hash && now < refresh && settings.SkipOcrWhenFrameUnchanged && last != null)
                        { read = last; Metrics = Stats("Кадр без изменений"); }
                        else { refresh = now + settings.RefreshMs; hash = read.Hash; }
                        if (read.Key != last?.Key)
                        {
                            growing = last is { Parts.Count: > 0 } && read.Key.Length > last.Key.Length &&
                                read.Key.StartsWith(last.Key, StringComparison.Ordinal);
                            Retire(); retry = 0; failures = 0; reads = 1;
                            if (read.Parts.Count == 0) empty = now;
                            else { empty = 0; if (visible != null && visible.Input.Key != read.Key) Hide(); }
                        }
                        else { reads++; if (last != null) read = read with { Stamp = last.Stamp }; }
                        last = read;
                        if (read.Parts.Count == 0)
                        {
                            if (visible != null && (ReplaceModeActive ? now - empty >= 1500 : now - shown >= 1200)) Hide();
                        }
                        else if (visible?.Input.Key == read.Key)
                        {
                            if (visible.Input.Area != read.Area || (ReplaceModeActive &&
                              (!visible.Input.Parts.Select(x => (x.Box, x.Alignment)).SequenceEqual(read.Parts.Select(x => (x.Box, x.Alignment))) ||
                              (now - redrawn >= 1200 && visible.Input.Hash != read.Hash))))
                            {
                                var moved = visible with { Input = read };
                                if (await Show(moved, ct)) { visible = moved; redrawn = now; }
                            }
                        }
                        else if (reads >= (growing ? 3 : 2) && now >= retry)
                        {
                            if (pending == null)
                            {
                                active = CancellationTokenSource.CreateLinkedTokenSource(ct);
                                epoch = contextVersion;
                                pending = Translate(read, false, true, active.Token);
                            }
                            if (pending.IsCompleted)
                            {
                                var result = (await pending) with { Input = read };
                                if (epoch != contextVersion) { Cancel(); continue; }
                                if (seenRevision != revision || !await Show(result, active!.Token))
                                { Cancel(); hash = null; last = null; reads = 0; continue; }
                                if (settings.Ai.UseDialogueHistory && translator is IContextualTranslator)
                                {
                                    for (int i = 0; i < read.Parts.Count; i++)
                                    {
                                        var line = read.Parts[i].Text + " → " + Combine(result.Parts[i].Name, result.Parts[i].Body);
                                        if (context.LastOrDefault() != line) context.Enqueue(line);
                                        while (context.Count > 3) context.Dequeue();
                                    }
                                }
                                visible = result; shown = redrawn = NowMs; failures = 0;
                                active.Dispose(); active = null; pending = null;
                            }
                        }
                    }
                }
                catch (OperationCanceledException) when (ct.IsCancellationRequested) { break; }
                catch (Exception ex)
                {
                    if (ct.IsCancellationRequested) break;
                    Cancel(); hash = null;
                    var permanent = ex is NotSupportedException or InvalidOperationException ||
                      ex is HttpRequestException h && (int?)h.StatusCode is >= 400 and < 500 and not 429 and not 408;
                    retry = permanent ? long.MaxValue : NowMs + Math.Min(30000, 1000 << Math.Min(++failures, 5));
                    Metrics = ex.Message; ErrorOccurred?.Invoke(ex.Message);
                    if (last == null || ex is not HttpRequestException) await Task.Delay(TimeSpan.FromMilliseconds(700), timer, ct);
                }
                var wait = Math.Max(20, settings.PollingIntervalMs - (int)(NowMs - now));
                if (pending != null) await Task.WhenAny(pending, Task.Delay(TimeSpan.FromMilliseconds(wait), timer, ct));
                else await Task.Delay(TimeSpan.FromMilliseconds(wait), timer, ct);
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { }
        finally
        {
            Cancel();
            foreach (var item in late) try { item.Cancel(); } catch (ObjectDisposedException) { }
        }
        return true;
    }
    public string ManualOriginal { get; private set; } = "";
    async Task<Result?> Manual(Rectangle region, Point? point, CancellationToken ct, Bitmap? snapshot = null)
    {
        var input = await Read(region, point, null, ct, snapshot: snapshot);
        if (input == null || input.Parts.Count == 0) return null;
        var result = await Translate(input, true, true, ct);
        ct.ThrowIfCancellationRequested(); ManualSpeaker = result.Parts.FirstOrDefault()?.Name != null; ManualOriginal = input.Raw; Metrics = Stats("OK");
        return result;
    }
    public Task<string> TranslateOnceAsync(Rectangle r, CancellationToken t) => Track(async ct =>
        (await Manual(r, null, ct))?.Text ?? "", t);
    public Task<(string Translated, Rectangle? SourceBounds)> TranslateBlockAtAsync(Rectangle r, Point p, CancellationToken t) => Track(async ct =>
    {
        var result = await Manual(r, p, ct);
        return (result?.Text ?? "", result?.Input.Parts.Select(x => x.Box).Aggregate(Rectangle.Union));
    }, t);
    public Task<ReplacementFrame?> TranslateOnceReplaceAsync(Rectangle r, CancellationToken t) => Replace(r, null, t);
    public Task<ReplacementFrame?> TranslateBlockAtReplaceAsync(Rectangle r, Point p, CancellationToken t) => Replace(r, p, t);
    Task<ReplacementFrame?> Replace(Rectangle r, Point? p, CancellationToken t) => Track(async ct =>
    {
        using var image = await Task.Run(() => capture(r), ct);
        var result = await Manual(r, p, ct, image);
        return result == null ? null : await Frame(result, ct, image);
    }, t);
    public Task RetranslateCurrentAsync(CancellationToken t) => Track(async ct =>
    {
        ct.ThrowIfCancellationRequested();
        var id = ++revision; ClearCache();
        // One owner of live translation, including explicit refreshes.
        if (IsRunning) { TextUpdated?.Invoke(""); ReplacementUpdated?.Invoke(null); return true; }
        var input = await Read(null, null, null, ct);
        if (input != null && input.Parts.Count > 0)
        {
            var result = await Translate(input, true, true, ct);
            if (id == revision && !IsRunning)
            {
                var current = await Read(null, null, null, ct);
                if (id == revision && !IsRunning && current?.Key == input.Key)
                    await Show(result with { Input = current }, ct);
            }
        }
        return true;
    }, t);
    public Task<string> Repeat(string original, CancellationToken t) => Track(async ct =>
    {
        var input = new Reading(Rectangle.Empty, new() { new(Rectangle.Empty, original, 20, 1) }, 0);
        return (await Translate(input, true, false, ct)).Text;
    }, t);
}
