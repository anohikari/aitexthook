using System.Windows;
using AITextHook.Capture;
using AITextHook.Ocr;
using AITextHook.Settings;
using AITextHook.UI;

namespace AITextHook;

public partial class MainWindow : Window
{
    private readonly AppSettings _settings = new();
    private WindowsOcrEngine? _ocr;
    private ScanLoop? _scanLoop;
    private bool _isRunning;
    private string _lastText = string.Empty;

    public MainWindow()
    {
        InitializeComponent();
        Closed += (_, _) => _scanLoop?.Dispose();
    }

    private void SelectRegionBtn_Click(object sender, RoutedEventArgs e)
    {
        bool wasRunning = _isRunning;
        if (wasRunning) StopScan();

        var selector = new RegionSelectorWindow();
        selector.ShowDialog();

        if (selector.SelectedRegion is { } region)
        {
            _settings.ScanIntervalMs = ParseInterval();

            // Lazily create the OCR engine (throws if language not installed)
            if (_ocr is null)
            {
                try { _ocr = new WindowsOcrEngine(_settings.OcrLanguage); }
                catch (Exception ex)
                {
                    MessageBox.Show(ex.Message, "OCR Language Error",
                        MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }
            }

            _scanLoop?.Dispose();
            _scanLoop = new ScanLoop(_settings, _ocr) { Region = region };
            _scanLoop.TextDetected += OnTextDetected;

            RegionLabel.Text = $"({region.X}, {region.Y})  {region.Width}×{region.Height}";
            StartStopBtn.IsEnabled = true;
            StatusLabel.Text = "Region selected. Press Start.";

            if (wasRunning) StartScan();
        }
    }

    private void StartStopBtn_Click(object sender, RoutedEventArgs e)
    {
        if (_isRunning) StopScan();
        else StartScan();
    }

    private void StartScan()
    {
        if (_scanLoop is null) return;
        _settings.ScanIntervalMs = ParseInterval();
        _scanLoop.Start();
        _isRunning = true;
        StartStopBtn.Content = "Stop";
        StatusLabel.Text = "Scanning…";
    }

    private void StopScan()
    {
        _scanLoop?.Stop();
        _isRunning = false;
        StartStopBtn.Content = "Start";
        StatusLabel.Text = "Stopped.";
    }

    private void OnTextDetected(string text)
    {
        // Already on a background thread — marshal to UI thread
        Dispatcher.Invoke(() =>
        {
            if (text == _lastText) return;
            _lastText = text;

            LastTextBox.Text = text;
            Clipboard.SetText(text);
            StatusLabel.Text = $"Copied at {DateTime.Now:HH:mm:ss}";
        });
    }

    private int ParseInterval()
    {
        if (int.TryParse(IntervalBox.Text, out int ms) && ms >= 100)
            return ms;
        IntervalBox.Text = "500";
        return 500;
    }
}
