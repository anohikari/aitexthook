using System.Windows;
using AITextHook.Ocr;
using AITextHook.Settings;

namespace AITextHook.Capture;

/// <summary>
/// Drives the periodic screen-capture → OCR → clipboard pipeline.
/// </summary>
public sealed class ScanLoop : IDisposable
{
    private readonly AppSettings _settings;
    private readonly WindowsOcrEngine _ocr;
    private PeriodicTimer? _timer;
    private CancellationTokenSource? _cts;
    private Task? _loopTask;
    private long _lastHash;

    public Int32Rect Region { get; set; }

    /// <summary>Raised on the calling thread when new text is detected.</summary>
    public event Action<string>? TextDetected;

    public ScanLoop(AppSettings settings, WindowsOcrEngine ocr)
    {
        _settings = settings;
        _ocr = ocr;
    }

    public void Start()
    {
        if (_loopTask is { IsCompleted: false }) return;

        _cts = new CancellationTokenSource();
        _timer = new PeriodicTimer(TimeSpan.FromMilliseconds(_settings.ScanIntervalMs));
        _loopTask = RunAsync(_cts.Token);
    }

    public void Stop()
    {
        _cts?.Cancel();
        _timer?.Dispose();
        _timer = null;
    }

    private async Task RunAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested && _timer is not null)
        {
            try
            {
                await _timer.WaitForNextTickAsync(ct);
                await ScanOnceAsync();
            }
            catch (OperationCanceledException) { break; }
            catch (Exception ex)
            {
                // Log and continue — don't crash the loop on transient errors
                System.Diagnostics.Debug.WriteLine($"[ScanLoop] {ex.Message}");
            }
        }
    }

    private async Task ScanOnceAsync()
    {
        if (Region.Width <= 0 || Region.Height <= 0) return;

        using var bmp = ScreenCapture.CaptureRegion(Region);

        if (_settings.SkipUnchangedFrames)
        {
            long hash = ScreenCapture.QuickHash(bmp);
            if (hash == _lastHash) return;
            _lastHash = hash;
        }

        string text = await _ocr.RecognizeAsync(bmp);
        text = text.Trim();

        if (!string.IsNullOrWhiteSpace(text))
            TextDetected?.Invoke(text);
    }

    public void Dispose()
    {
        Stop();
        _cts?.Dispose();
    }
}
