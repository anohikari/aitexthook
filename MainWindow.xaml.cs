using System.Diagnostics;
using System.IO;
using System.Windows;
using AITextHook.Capture;
using AITextHook.Frequency;
using AITextHook.Ocr;
using AITextHook.Settings;
using AITextHook.UI;
using AITextHook.Web;

namespace AITextHook;

public partial class MainWindow : Window
{
    private readonly AppSettings _settings = new();
    private readonly OcrWebServer _webServer = new();
    private WindowsOcrEngine? _ocr;
    private ScanLoop? _scanLoop;
    private bool _isRunning;
    private string _lastText = string.Empty;

    public MainWindow()
    {
        InitializeComponent();
        LoadFrequencyData();
        _webServer.Start(5000);
        OpenBrowser();
        Closed += (_, _) =>
        {
            _scanLoop?.Dispose();
            _webServer.Stop();
        };
    }

    private static void OpenBrowser()
    {
        try
        {
            Process.Start(new ProcessStartInfo("http://localhost:5000/") { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[Browser] Failed to open: {ex.Message}");
        }
    }

    private void LoadFrequencyData()
    {
        // Look for the CSV next to the exe first, then in the project root during dev
        var candidates = new[]
        {
            Path.Combine(AppContext.BaseDirectory, "jpdb_v2.2_freq_list_2024-10-13.csv"),
            Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..",
                         "jpdb_v2.2_freq_list_2024-10-13.csv"),
        };

        foreach (var path in candidates)
        {
            var full = Path.GetFullPath(path);
            if (!File.Exists(full)) continue;
            try
            {
                var data = new JpdbFrequencyData();
                data.Load(full);
                _webServer.SetFrequencyData(data);
                StatusLabel.Text = $"Frequency data loaded ({data.TotalEntries:N0} entries).";
                return;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[Freq] Failed to load {full}: {ex.Message}");
            }
        }

        System.Diagnostics.Debug.WriteLine("[Freq] No frequency CSV found — tooltip will show 'not found'.");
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
            StatusLabel.Text = "Region selected.";

            // Automatically begin scanning as soon as a region is chosen
            StartScan();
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
        // Skip near-duplicate OCR results (jitter in punctuation, etc.)
        if (IsFuzzyDuplicate(text, _lastText))
            return;

        // Broadcast to browser clients (thread-safe, no UI dispatch needed)
        _webServer.Broadcast(text);

        // Marshal to UI thread for WPF controls
        Dispatcher.Invoke(() =>
        {
            _lastText = text;

            LastTextBox.Text = text;

            if (ClipboardCheckBox.IsChecked == true)
                Clipboard.SetText(text);

            StatusLabel.Text = $"Sent to browser at {DateTime.Now:HH:mm:ss}";
        });
    }

    /// <summary>
    /// Returns true when two strings are identical or nearly identical,
    /// differing only by minor OCR jitter (e.g. 。 vs . or small character swaps).
    /// Uses Levenshtein distance scaled to the longer string's length.
    /// </summary>
    private static bool IsFuzzyDuplicate(string a, string b)
    {
        if (a == b) return true;
        if (string.IsNullOrEmpty(a) || string.IsNullOrEmpty(b)) return false;

        int maxLen = Math.Max(a.Length, b.Length);
        int distance = LevenshteinDistance(a, b);

        // Allow up to ~10% difference or 2 edits, whichever is greater
        int threshold = Math.Max(2, maxLen / 10);
        return distance <= threshold;
    }

    private static int LevenshteinDistance(string s, string t)
    {
        int n = s.Length, m = t.Length;
        var d = new int[n + 1, m + 1];

        for (int i = 0; i <= n; i++) d[i, 0] = i;
        for (int j = 0; j <= m; j++) d[0, j] = j;

        for (int i = 1; i <= n; i++)
        {
            for (int j = 1; j <= m; j++)
            {
                int cost = s[i - 1] == t[j - 1] ? 0 : 1;
                d[i, j] = Math.Min(
                    Math.Min(d[i - 1, j] + 1, d[i, j - 1] + 1),
                    d[i - 1, j - 1] + cost);
            }
        }

        return d[n, m];
    }

    private void OpenBrowserBtn_Click(object sender, RoutedEventArgs e) => OpenBrowser();

    private int ParseInterval()
    {
        if (int.TryParse(IntervalBox.Text, out int ms) && ms >= 100)
            return ms;
        IntervalBox.Text = "500";
        return 500;
    }
}
