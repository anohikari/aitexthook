namespace AITextHook.Settings;

public class AppSettings
{
    /// <summary>Milliseconds between each OCR scan.</summary>
    public int ScanIntervalMs { get; set; } = 500;

    /// <summary>BCP-47 language tag for Windows.Media.Ocr (e.g. "ja", "en").</summary>
    public string OcrLanguage { get; set; } = "ja";

    /// <summary>Skip OCR if the captured bitmap is identical to the previous one.</summary>
    public bool SkipUnchangedFrames { get; set; } = true;
}
