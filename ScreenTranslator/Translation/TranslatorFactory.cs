using ScreenTranslator.Models;

namespace ScreenTranslator.Translation;

public static class TranslatorFactory
{
    public static ITranslator Create(AppSettings settings) => Create(settings, out _);

    public static ITranslator Create(AppSettings settings, out ProxyManager proxies)
    {
        var local = settings.Translator == TranslatorKind.OpenAiCompatible &&
            Policy.Local(OpenAiCompatiblePresets.ResolveBaseUrl(settings.ApiKeys.OpenAiCompatibleProvider, settings.ApiKeys.OpenAiCompatibleBaseUrl));
        proxies = new ProxyManager(local ? new() : settings.ProxyList, settings.RotateProxyPerRequest);
        return settings.Translator switch
        {
            TranslatorKind.DeepL => new DeepLTranslator(settings.ApiKeys.DeepLApiKey, settings.ApiKeys.DeepLUseProEndpoint, proxies),
            TranslatorKind.Google => new GoogleTranslator(settings.ApiKeys.GoogleApiKey, proxies),
            TranslatorKind.Yandex => new YandexTranslator(settings.ApiKeys.YandexApiKey, settings.ApiKeys.YandexFolderId, proxies),
            TranslatorKind.Papago => new PapagoTranslator(settings.ApiKeys.PapagoClientId, settings.ApiKeys.PapagoClientSecret, proxies),
            TranslatorKind.OpenAiCompatible => new OpenAiCompatibleTranslator(
                OpenAiCompatiblePresets.ResolveBaseUrl(settings.ApiKeys.OpenAiCompatibleProvider, settings.ApiKeys.OpenAiCompatibleBaseUrl),
                settings.ApiKeys.OpenAiCompatibleModel, settings.ApiKeys.OpenAiCompatibleApiKey, proxies),
            _ => new DeepLTranslator(settings.ApiKeys.DeepLApiKey, settings.ApiKeys.DeepLUseProEndpoint, proxies)
        };
    }
}
