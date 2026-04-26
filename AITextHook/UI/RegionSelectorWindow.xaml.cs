using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace AITextHook.UI;

/// <summary>
/// Full-screen transparent overlay that lets the user drag-select a screen region.
/// </summary>
public partial class RegionSelectorWindow : Window
{
    private System.Windows.Point _startPoint;
    private bool _isDragging;

    /// <summary>The selected region in screen (physical) coordinates, or null if cancelled.</summary>
    public Int32Rect? SelectedRegion { get; private set; }

    public RegionSelectorWindow()
    {
        InitializeComponent();
        KeyDown += (_, e) => { if (e.Key == Key.Escape) { SelectedRegion = null; Close(); } };
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        _startPoint = e.GetPosition(RootCanvas);
        _isDragging = true;
        SelectionRect.Visibility = Visibility.Visible;
        CaptureMouse();
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (!_isDragging) return;

        var current = e.GetPosition(RootCanvas);
        double x = Math.Min(_startPoint.X, current.X);
        double y = Math.Min(_startPoint.Y, current.Y);
        double w = Math.Abs(current.X - _startPoint.X);
        double h = Math.Abs(current.Y - _startPoint.Y);

        Canvas.SetLeft(SelectionRect, x);
        Canvas.SetTop(SelectionRect, y);
        SelectionRect.Width = w;
        SelectionRect.Height = h;
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
        if (!_isDragging) return;
        _isDragging = false;
        ReleaseMouseCapture();

        var end = e.GetPosition(RootCanvas);
        int x = (int)Math.Min(_startPoint.X, end.X);
        int y = (int)Math.Min(_startPoint.Y, end.Y);
        int w = (int)Math.Abs(end.X - _startPoint.X);
        int h = (int)Math.Abs(end.Y - _startPoint.Y);

        if (w > 10 && h > 10)
        {
            // Convert WPF logical pixels → screen physical pixels
            var source = PresentationSource.FromVisual(this);
            double dpiX = source?.CompositionTarget?.TransformToDevice.M11 ?? 1.0;
            double dpiY = source?.CompositionTarget?.TransformToDevice.M22 ?? 1.0;

            SelectedRegion = new Int32Rect(
                (int)(x * dpiX), (int)(y * dpiY),
                (int)(w * dpiX), (int)(h * dpiY));
        }

        Close();
    }
}
