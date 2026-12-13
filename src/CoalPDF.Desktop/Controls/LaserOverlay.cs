using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Rendering.SceneGraph;
using Avalonia.Skia;
using SkiaSharp;

namespace CoalPDF.Desktop.Controls;

internal sealed class LaserOverlay : Control
{
    private const double FadeSeconds = .42;
    private readonly List<(Point Position, long Time)> trail = [];
    private bool pressed;
    private bool blue;
    private bool pending;

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        pressed = true;
        blue = e.KeyModifiers.HasFlag(KeyModifiers.Shift);
        trail.Clear();
        e.Pointer.Capture(this);
        Add(e.GetPosition(this));
        e.Handled = true;
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        if (pressed) Add(e.GetPosition(this));
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        if (!pressed) return;
        Add(e.GetPosition(this));
        pressed = false;
        e.Pointer.Capture(null);
        e.Handled = true;
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e) => pressed = false;

    public void Clear()
    {
        pressed = false;
        trail.Clear();
        InvalidateVisual();
    }

    private void Add(Point position)
    {
        trail.Add((position, Stopwatch.GetTimestamp()));
        if (trail.Count > 80) trail.RemoveAt(0);
        InvalidateVisual();
        RequestFrame();
    }

    private void RequestFrame()
    {
        if (pending || TopLevel.GetTopLevel(this) is not { } root) return;
        pending = true;
        root.RequestAnimationFrame(_ =>
        {
            pending = false;
            var now = Stopwatch.GetTimestamp();
            var count = pressed ? Math.Max(0, trail.Count - 1) : trail.Count;
            trail.RemoveAll(sample => count-- > 0 && Stopwatch.GetElapsedTime(sample.Time, now).TotalSeconds >= FadeSeconds);
            InvalidateVisual();
            if (trail.Count > 0 && (!pressed || trail.Count > 1)) RequestFrame();
        });
    }

    public override void Render(DrawingContext context)
    {
        var bounds = new Rect(Bounds.Size);
        context.FillRectangle(Brushes.Transparent, bounds);
        if (trail.Count == 0) return;
        var timestamp = Stopwatch.GetTimestamp();
        var points = trail.Select((sample, i) => (sample.Position,
            Alpha: pressed && i == trail.Count - 1 ? 1f :
                (float)Math.Clamp(1 - Stopwatch.GetElapsedTime(sample.Time, timestamp).TotalSeconds / FadeSeconds, 0, 1))).ToArray();
        context.Custom(new DrawLaser(bounds, points, blue));
    }

    private sealed class DrawLaser(Rect bounds, (Point Position, float Alpha)[] points, bool blue) : ICustomDrawOperation
    {
        public Rect Bounds => bounds;
        public bool HitTest(Point point) => false;
        public bool Equals(ICustomDrawOperation? other) => ReferenceEquals(this, other);
        public void Dispose() { }

        public void Render(ImmediateDrawingContext context)
        {
            if (context.TryGetFeature<ISkiaSharpApiLeaseFeature>() is not { } feature) return;
            using var lease = feature.Lease();
            using var paint = new SKPaint { IsAntialias = true, StrokeCap = SKStrokeCap.Round };
            var color = blue ? new SKColor(64, 167, 255) : new SKColor(255, 50, 71);
            for (var i = 1; i < points.Length; i++)
            {
                var (a, alpha) = points[i - 1];
                var b = points[i].Position;
                paint.Color = color.WithAlpha((byte)(175 * alpha));
                paint.StrokeWidth = 2 + 3 * alpha;
                lease.SkCanvas.DrawLine((float)a.X, (float)a.Y, (float)b.X, (float)b.Y, paint);
            }
            var (last, opacity) = points[^1];
            var center = new SKPoint((float)last.X, (float)last.Y);
            using var glow = SKShader.CreateRadialGradient(center, 14,
                [color.WithAlpha((byte)(240 * opacity)), color.WithAlpha((byte)(80 * opacity)), color.WithAlpha(0)],
                [0, .48f, 1], SKShaderTileMode.Clamp);
            paint.Color = SKColors.White;
            paint.Shader = glow;
            lease.SkCanvas.DrawCircle(center, 14, paint);
            paint.Shader = null;
            paint.Color = new SKColor(255, 255, 255, (byte)(230 * opacity));
            lease.SkCanvas.DrawCircle(center, 2.8f, paint);
        }
    }
}
