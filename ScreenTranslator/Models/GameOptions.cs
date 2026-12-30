using System.Drawing;
using System.Text.Json.Serialization;
namespace ScreenTranslator.Models;
public sealed record EndpointProfile(string Model, string Key);
public sealed class GameOptions
{
    public string ProcessName { get; set; } = "";
    public bool NoSpeaker { get; set; }
    public bool AutoDetect { get; set; }
    public string Context { get; set; } = "";
    public string Source { get; set; } = "";
    public string Target { get; set; } = "";
    public OverlaySettings? Style { get; set; }
    public CaptureRegionSettings? Main { get; set; }
    public CaptureRegionSettings? Speaker { get; set; }
    public List<CaptureRegionSettings> Extras { get; set; } = new();
    public Dictionary<string, string> Corrections { get; set; } = new();
    public int BlockLimit { get; set; } = 16;
    public void Store(AppSettings s)
    {
        Source = s.SourceLanguageKey; Target = s.TargetLanguageKey; Context = s.Ai.GameContext;
        Style = s.Overlay.Copy(); Main = s.Region.Copy();
    }
    public void Activate(AppSettings s)
    {
        if (LanguageCatalog.TryByKey(Source) != null) s.SourceLanguageKey = Source;
        if (LanguageCatalog.TryByKey(Target) != null) s.TargetLanguageKey = Target;
        if (Style != null) s.Overlay = Style.Copy();
        s.Region = Main?.Copy() ?? new();
        s.Ai.GameContext = Context;
    }
}
