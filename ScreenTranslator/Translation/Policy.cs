using ScreenTranslator.Models;
using System.Net.Http;
namespace ScreenTranslator.Translation;
public static class Policy
{
    public static string Endpoint(string url)
    {
        if (!Uri.TryCreate(url.Trim(), UriKind.Absolute, out var u) || u.UserInfo != "" || u.Query != "" || u.Fragment != "" ||
           !(u.Scheme == "https" || (u.Scheme == "http" && u.IsLoopback)))
            throw new InvalidOperationException("Укажите HTTPS URL или локальный HTTP сервер без параметров.");
        return u.AbsoluteUri.TrimEnd('/');
    }
    public static bool Local(string url) => Uri.TryCreate(url, UriKind.Absolute, out var uri) && uri.IsLoopback;
    public static void Check(TranslatorKind t, string from, string to)
    {
        if (t != TranslatorKind.Papago) return;
        var a = LanguageCatalog.ByKey(from); var b = LanguageCatalog.ByKey(to);
        var pair = new[] { a.PapagoCode, b.PapagoCode };
        if (a.PapagoSupported && b.PapagoSupported && pair[0] != pair[1] &&
          (pair.Contains("ko") || pair.Contains("en") && !pair.Contains("it") ||
           pair.Contains("ja") && pair.All(x => x is "ja" or "zh-CN" or "zh-TW" or "vi" or "th" or "id" or "fr") ||
           pair.All(x => x is "zh-CN" or "zh-TW"))) return;
        throw new NotSupportedException($"Papago · {from} → {to} — нет прямого перевода / unsupported pair.");
    }
    public static string Sample(string code) => code switch
    {
        "ja" => "こんにちは、世界！",
        "zh-Hans" or "zh-Hant" => "你好，世界！",
        "ko" => "안녕하세요!",
        "ru" => "Здравствуй, мир!",
        "fr" => "Bonjour le monde !",
        "de" => "Hallo Welt!",
        "es" => "¡Hola, mundo!",
        "it" => "Ciao mondo!",
        "pt-BR" or "pt-PT" => "Olá mundo!",
        "nl" => "Hallo wereld!",
        "pl" => "Witaj świecie!",
        "tr" => "Merhaba dünya!",
        "vi" => "Xin chào thế giới!",
        "th" => "สวัสดีโลก",
        "id" => "Halo dunia!",
        "ar" => "مرحبا بالعالم",
        "hi" => "नमस्ते दुनिया",
        "uk" => "Привіт, світе!",
        "cs" => "Ahoj světe!",
        "sv" => "Hej världen!",
        "da" => "Hej verden!",
        "fi" => "Hei maailma!",
        "nb" => "Hei verden!",
        "el" => "Γεια σου κόσμε!",
        "hu" => "Helló világ!",
        "ro" => "Salut lume!",
        "bg" => "Здравей, свят!",
        "sk" => "Ahoj svet!",
        "sl" => "Pozdravljen svet!",
        "et" => "Tere maailm!",
        "lv" => "Sveika, pasaule!",
        "lt" => "Labas pasauli!",
        _ => "Hello, world!"
    };
    public static HttpRequestException Error(string service, HttpResponseMessage r) =>
        new($"{service} · HTTP {(int)r.StatusCode}", null, r.StatusCode);
}
