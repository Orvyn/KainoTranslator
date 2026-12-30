using ScreenTranslator.Models;

namespace ScreenTranslator.Ocr;

public static class OcrEngineFactory
{
    public static IOcrEngine Create(AppSettings settings) => settings.OcrEngine switch
    {
        OcrEngineKind.WindowsOcr => new WindowsOcrEngine(),
        OcrEngineKind.Tesseract => new TesseractOcrEngine(System.IO.Path.GetFullPath(settings.TesseractDataPath, AppContext.BaseDirectory)),
        OcrEngineKind.EasyOcr => new EasyOcrEngine(settings.EasyOcrPythonExePath, System.IO.Path.GetFullPath(settings.EasyOcrWorkerScriptPath, AppContext.BaseDirectory), settings.EasyOcrUseGpu),
        _ => new WindowsOcrEngine()
    };
}
