using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using CoalPDF.Core;
using CoalPDF.Desktop.ViewModels;

namespace CoalPDF.Desktop.Controls;

public sealed class ReaderPane : UserControl
{
    private readonly ListBox pages = new();
    private bool continuous;
    private int orderVersion;
    private string fit = "Page";
    private ReaderTool tool;
    private SearchMatch? match;
    private ColorFilterSettings filters = new();
    private int navigationVersion;
    private bool revealing;
    private readonly SmoothScrollViewer motion;
    private IPointer? panPointer;
    private Point panStart;
    private Vector panOffset;
    private Vector panVelocity;
    private Point panLast;
    private long panTime;
    private double? columnReturn;
    private bool trim;
    private double? ruler;
    private double rulerHeight = 18;
    private double rulerOpacity = .25;
    private bool rulerFollow = true;
    private string stamp = "IMPORTANT";
    private bool autoScroll;
    private TimeSpan? autoTimestamp;
    private bool autoPending;
    private int pulsePage;
    private PagePoint? jumpAnchor;
    private readonly DispatcherTimer resolutionTimer = new() { Interval = TimeSpan.FromMilliseconds(120) };
    private (int Page, Point Fraction, Point Pivot)? zoomAnchor;
    private int zoomFrame;
    private AnnotationStyle annotationStyle = AnnotationStyle.Default;

    public ReaderPane()
    {
        Focusable = true;
        motion = new(this);
        resolutionTimer.Tick += (_, _) => RefreshResolution();
        AttachedToVisualTree += (_, _) =>
        {
            if (TopLevel.GetTopLevel(this) is { } root) root.ScalingChanged += OnScalingChanged;
        };
        DetachedFromVisualTree += (_, e) =>
        {
            if (e.RootVisual is TopLevel root) root.ScalingChanged -= OnScalingChanged;
            resolutionTimer.Stop();
        };
        pages.Classes.Add("reader");
        pages.Focusable = false;
        AddHandler(PointerPressedEvent, StartPan, RoutingStrategies.Tunnel);
        AddHandler(PointerMovedEvent, MovePan, RoutingStrategies.Tunnel);
        AddHandler(PointerReleasedEvent, EndPan, RoutingStrategies.Tunnel);
        PointerCaptureLost += (_, _) => panPointer = null;
        pages.SetValue(ScrollViewer.HorizontalScrollBarVisibilityProperty, Avalonia.Controls.Primitives.ScrollBarVisibility.Auto);
        pages.ItemsPanel = new FuncTemplate<Panel?>(() => new VirtualizingStackPanel());
        pages.ItemTemplate = new FuncDataTemplate<int>((_, _) =>
        {
            var canvas = new PdfPageCanvas { Margin = new Thickness(16, 10) };
            canvas.DataContextChanged += (_, _) => SetupCanvas(canvas);
            canvas.PageSized += () =>
            {
                Resize(canvas);
                ScheduleResolution();
                if (canvas.Page == pulsePage) FlashJump();
            };
            canvas.TextSelectionChanged += _ => Interacted?.Invoke(this);
            canvas.SelectionCompleted += selected => SelectionCompleted?.Invoke(selected);
            canvas.LinkActivated += (_, link) => LinkActivated?.Invoke(this, link);
            canvas.Activated += page => { ActiveCanvas = page; Interacted?.Invoke(this); };
            canvas.AnnotationErased += (page, id) => AnnotationErased?.Invoke(page, id);
            canvas.AnnotationCreated += (page, annotation) => AnnotationCreated?.Invoke(page, annotation);
            canvas.NoteRequested += (page, location, note) => NoteRequested?.Invoke(page, location, note);
            canvas.RenderFailed += message => RenderFailed?.Invoke(message);
            return canvas;
        }, supportsRecycling: true);
        pages.AddHandler(ScrollViewer.ScrollChangedEvent, OnScrollChanged);
        AddHandler(PointerWheelChangedEvent, OnWheel, RoutingStrategies.Tunnel);
        SizeChanged += (_, _) =>
        {
            Refresh();
            ScheduleResolution();
        };
        Content = pages;
    }

    public DocumentTabViewModel? Document { get; private set; }
    public int Page { get; private set; } = 1;
    public double Zoom { get; private set; } = 1;
    public string FitMode => fit;
    public PdfPageCanvas? ActiveCanvas { get; private set; }
    public bool SpaceDown { get; set; }
    public double AutoScrollSpeed { get; set; } = 1;
    public event Action? AutoScrollEnded;
    public event Action<ReaderPane, double>? ScrollProgressChanged;
    public event Action<PdfPageCanvas>? SelectionCompleted;
    public event Action<ReaderPane, PdfInternalLink>? LinkActivated;
    public event Action<ReaderPane>? PageChanged;
    public event Action<ReaderPane>? Interacted;
    public event Action<ReaderPane>? ZoomChanged;
    public event Action<PdfPageCanvas, AnnotationItem>? AnnotationCreated;
    public event Action<PdfPageCanvas, Guid>? AnnotationErased;
    public event Action<PdfPageCanvas, PagePoint, AnnotationItem?>? NoteRequested;
    public event Action<string>? RenderFailed;

    public void SetDocument(DocumentTabViewModel? document, int page, bool scroll)
    {
        if (Document == document && continuous == scroll && orderVersion == (document?.PageOrderVersion ?? 0))
        {
            if (Page != page) GoTo(page);
            return;
        }

        CancelMotion();
        Document = document;
        orderVersion = document?.PageOrderVersion ?? 0;
        continuous = scroll;
        Page = document is null ? 1 : Math.Clamp(page, 1, document.Count);
        ActiveCanvas = null;
        columnReturn = null;
        pulsePage = 0;
        jumpAnchor = null;
        pages.ItemsSource = document is null ? [] : continuous ? document.Pages.ToArray() : new[] { Page };
        Refresh();
        Reveal(animate: false);
    }

    public void GoTo(int page, PagePoint? anchor = null)
    {
        if (Document is not { } document) return;
        Page = Math.Clamp(page, 1, document.Count);
        pulsePage = Page;
        jumpAnchor = anchor;
        if (!continuous) pages.ItemsSource = new[] { Page };
        Reveal(animate: true);
        PageChanged?.Invoke(this);
    }

    public void SetAppearance(ColorFilterSettings readingFilters, ReaderTool readerTool, SearchMatch? searchMatch, AnnotationStyle style)
    {
        filters = readingFilters;
        tool = readerTool;
        match = searchMatch;
        annotationStyle = style;
        Refresh();
    }

    public void SetFit(string mode)
    {
        fit = mode;
        CancelMotion();
        Zoom = 1;
        Refresh();
        ScheduleResolution();
        ZoomChanged?.Invoke(this);
    }

    public void SetZoom(double multiplier)
    {
        CancelMotion();
        Zoom = Math.Clamp(multiplier, .25, 5);
        Refresh();
        ScheduleResolution();
        ZoomChanged?.Invoke(this);
    }

    public void SmoothZoomIn() => ZoomAtCenter(1.15);
    public void SmoothZoomOut() => ZoomAtCenter(1 / 1.15);
    public void SmoothZoomReset() => ZoomAtCenter(0);
    public void SmoothZoomTo(double scale) => ZoomAtCenter(scale / motion.ZoomTarget(Zoom));

    private void ZoomAtCenter(double factor)
    {
        if (Document is null || Viewport is not { } scroll) return;
        var center = new Point(scroll.Viewport.Width / 2, scroll.Viewport.Height / 2);
        var canvas = Canvases().Where(item => item.IsVisible && item.Bounds.Width > 0)
            .MinBy(item => item.TranslatePoint(new Point(item.Bounds.Width / 2, item.Bounds.Height / 2), scroll)
                is { } middle ? Math.Abs(center.Y - middle.Y) : double.MaxValue);
        ZoomAround(scroll, factor, canvas, center);
    }

    private void OnScalingChanged(object? sender, EventArgs e) => ScheduleResolution();

    private void ScheduleResolution()
    {
        if (motion.IsZooming || !this.IsAttachedToVisualTree()) return;
        resolutionTimer.Stop();
        resolutionTimer.Start();
    }

    private void RefreshResolution()
    {
        resolutionTimer.Stop();
        if (motion.IsZooming || Viewport is not { } scroll) return;
        var viewport = new Rect(scroll.Viewport);
        var scaling = TopLevel.GetTopLevel(this)?.RenderScaling ?? 1;
        foreach (var canvas in Canvases())
            if (canvas.TranslatePoint(default, scroll) is { } origin && new Rect(origin, canvas.Bounds.Size).Intersects(viewport))
                canvas.RequestResolution(scaling);
    }

    public void InvalidateAnnotations(DocumentTabViewModel document)
    {
        if (Document != document) return;
        foreach (var canvas in Canvases()) canvas.InvalidateVisual();
    }

    public ReadingPosition CapturePosition()
    {
        if (Viewport is not { } scroll) return new(Page, 0, 0);
        var origin = FindPage(Page)?.TranslatePoint(default, scroll);
        return new(Page, scroll.Offset.X, scroll.Offset.Y, origin is { } found ? -found.Y : null);
    }

    public void RestorePosition(ReadingPosition position)
    {
        if (Document is not { } document) return;
        CancelMotion();
        var version = ++navigationVersion;
        revealing = true;
        Page = Math.Clamp(position.Page, 1, document.Count);
        if (!continuous) pages.ItemsSource = new[] { Page };
        PageChanged?.Invoke(this);
        Dispatcher.UIThread.Post(() =>
        {
            if (version != navigationVersion || Viewport is not { } scroll) return;
            motion.MoveTo(scroll, new(position.X, position.Y), 23, Finish);
            void Finish()
            {
                if (version != navigationVersion) return;
                if (continuous && FindPage(Page) is null)
                    pages.ScrollIntoView(Page - 1);
                Dispatcher.UIThread.Post(() =>
                {
                    if (version != navigationVersion) return;
                    if (position.WithinPageY is double within &&
                        FindPage(Page)?.TranslatePoint(default, scroll) is { } origin)
                    {
                        var adjusted = scroll.Offset.Y + origin.Y + within;
                        motion.MoveTo(scroll, new(position.X, adjusted), 25, () => revealing = false);
                    }
                    else revealing = false;
                }, DispatcherPriority.Loaded);
            }
        }, DispatcherPriority.Loaded);
    }

    private ScrollViewer? Viewport => pages.Scroll as ScrollViewer;

    private void Reveal(bool animate)
    {
        motion.Cancel();
        var version = ++navigationVersion;
        revealing = true;
        Dispatcher.UIThread.Post(() =>
        {
            if (version != navigationVersion) return;
            if (Document is null || Viewport is not { } scroll)
            {
                revealing = false;
                return;
            }

            if (!continuous)
            {
                scroll.Offset = default;
                if (match?.Page == Page || jumpAnchor.HasValue) RevealExact(version, animate);
                else
                {
                    if (animate) AnimateSinglePage();
                    FlashJump();
                    revealing = false;
                }
                return;
            }

            var canvas = FindPage(Page);
            if (animate && canvas is null && Canvases().FirstOrDefault() is { } visible)
            {
                var estimate = scroll.Offset.Y + (Page - visible.Page) * (visible.Bounds.Height + 20);
                motion.MoveTo(scroll, new(scroll.Offset.X, estimate), 27,
                    () => RevealExact(version, animate: true));
            }
            else RevealExact(version, animate);
        }, DispatcherPriority.Loaded);
    }

    private void RevealExact(int version, bool animate)
    {
        if (version != navigationVersion || Viewport is not { } scroll) return;
        if (FindPage(Page) is { } canvas && canvas.TranslatePoint(default, scroll) is { } origin)
        {
            var focus = match?.Page == Page && match.Bounds.Count > 0
                ? canvas.MatchPosition(match.Bounds[0]) * canvas.Bounds.Height
                : jumpAnchor is { } region ? canvas.FromPagePoint(region).Y : 0;
            var matchY = Math.Max(0, focus - scroll.Viewport.Height * .35);
            var target = new Vector(scroll.Offset.X, scroll.Offset.Y + origin.Y - 10 + matchY);
            if (animate)
            {
                motion.MoveTo(scroll, target, 23, () => { FlashJump(); revealing = false; });
                return;
            }
            scroll.Offset = target;
        }
        else pages.ScrollIntoView(continuous ? Page - 1 : 0);
        FlashJump();
        revealing = false;
    }

    private void AnimateSinglePage()
    {
        pages.Opacity = .66;
        motion.Animate(dt =>
        {
            pages.Opacity = ScrollPhysics.Follow(pages.Opacity * 100, 100, dt, 30) / 100;
            if (pages.Opacity >= 1) motion.Cancel();
        });
    }

    private void FlashJump()
    {
        if (pulsePage == Page && FindPage(Page) is { IsRasterReady: true } canvas && canvas.IsAttachedToVisualTree())
        {
            pulsePage = 0;
            canvas.Pulse(jumpAnchor);
        }
    }

    private PdfPageCanvas? FindPage(int page) => Canvases().FirstOrDefault(canvas => canvas.Page == page);

    private void CancelMotion()
    {
        navigationVersion++;
        revealing = false;
        zoomFrame++;
        zoomAnchor = null;
        motion.Cancel();
        pages.Opacity = 1;
    }

    private void StartPan(object? sender, PointerPressedEventArgs e)
    {
        if (Viewport is not { } scroll) return;
        var pointer = e.GetCurrentPoint(this).Properties;
        if (!pointer.IsMiddleButtonPressed && !((SpaceDown || tool == ReaderTool.Hand) && pointer.IsLeftButtonPressed))
        {
            if (e.ClickCount == 2 && pointer.IsLeftButtonPressed && tool == ReaderTool.Select &&
                CanvasAt(e) is { } canvas)
            {
                var (location, fraction) = canvas.ColumnAt(e.GetPosition(canvas));
                var target = columnReturn ?? Math.Clamp(Zoom * (scroll.Viewport.Width - 36) /
                    Math.Max(1, canvas.Bounds.Width * fraction), .25, 5);
                var returning = columnReturn.HasValue;
                columnReturn = returning ? null : Zoom;
                ZoomAround(scroll, target / motion.ZoomTarget(Zoom), canvas,
                    new Point(scroll.Viewport.Width / 2, e.GetPosition(scroll).Y), canvas.FromPagePoint(location));
                e.Handled = true;
            }
            return;
        }

        CancelMotion();
        Interacted?.Invoke(this);
        panPointer = e.Pointer;
        panStart = e.GetPosition(this);
        panOffset = scroll.Offset;
        panLast = panStart;
        panTime = Stopwatch.GetTimestamp();
        panVelocity = default;
        e.Pointer.Capture(this);
        e.Handled = true;
    }

    private void MovePan(object? sender, PointerEventArgs e)
    {
        if (panPointer != e.Pointer || Viewport is not { } scroll) return;
        var point = e.GetPosition(this);
        var dt = Math.Max(.001, Stopwatch.GetElapsedTime(panTime).TotalSeconds);
        panVelocity = panVelocity * .28 + (panLast - point) / dt * .72;
        panTime = Stopwatch.GetTimestamp();
        panLast = point;
        scroll.Offset = panOffset - (point - panStart);
        e.Handled = true;
    }

    private void EndPan(object? sender, PointerReleasedEventArgs e)
    {
        if (panPointer != e.Pointer) return;
        panPointer = null;
        e.Pointer.Capture(null);
        if (Viewport is { } scroll && Stopwatch.GetElapsedTime(panTime).TotalSeconds < .13)
        {
            var velocity = new Vector(Math.Clamp(panVelocity.X, -3600, 3600), Math.Clamp(panVelocity.Y, -3600, 3600));
            motion.MoveTo(scroll, scroll.Offset + velocity / 8, 8);
        }
        e.Handled = true;
    }

    public void SetReadingTools(bool trimMargins, double? rulerPosition, string stampText, double guideHeight, double guideOpacity, bool follow)
    {
        trim = trimMargins;
        ruler = rulerPosition;
        rulerHeight = guideHeight;
        rulerOpacity = guideOpacity;
        rulerFollow = follow;
        stamp = stampText;
        Refresh();
    }

    public void SetLoupe(bool enabled)
    {
        foreach (var canvas in Canvases()) canvas.SetLoupe(enabled);
    }

    public void SetScrollProgress(double progress)
    {
        if (Viewport is not { } scroll || scroll.ScrollBarMaximum.Y <= 0) return;
        var y = progress * scroll.ScrollBarMaximum.Y;
        if (Math.Abs(y - scroll.Offset.Y) > .5) scroll.Offset = new Vector(scroll.Offset.X, y);
    }

    public void SetAutoScroll(bool enabled)
    {
        autoScroll = enabled;
        autoTimestamp = null;
        ScheduleAutoFrame();
    }

    private void ScheduleAutoFrame()
    {
        if (!autoScroll || autoPending || TopLevel.GetTopLevel(this) is not { } top) return;
        autoPending = true;
        top.RequestAnimationFrame(AutoFrame);
    }

    private void AutoFrame(TimeSpan timestamp)
    {
        autoPending = false;
        if (!autoScroll) return;
        var dt = autoTimestamp is { } previous ? Math.Clamp((timestamp - previous).TotalSeconds, 0, .05) : 0;
        autoTimestamp = timestamp;
        if (Viewport is { } scroll && !motion.IsAnimating && panPointer is null)
        {
            var y = Math.Min(scroll.ScrollBarMaximum.Y, scroll.Offset.Y + dt * AutoScrollSpeed * 42);
            scroll.Offset = new Vector(scroll.Offset.X, y);
            if (y >= scroll.ScrollBarMaximum.Y && Page >= Document?.Count)
            {
                autoScroll = false;
                AutoScrollEnded?.Invoke();
            }
        }
        ScheduleAutoFrame();
    }

    private void SetupCanvas(PdfPageCanvas canvas)
    {
        if (Document is { } document && canvas.DataContext is int number)
            canvas.Load(document, number);
        Resize(canvas);
        if (canvas.Page == pulsePage) FlashJump();
    }

    private void Resize(PdfPageCanvas canvas)
    {
        canvas.Tool = tool;
        canvas.InkStyle = annotationStyle;
        canvas.Trim = trim;
        canvas.RulerLine = ruler;
        canvas.RulerHeight = rulerHeight;
        canvas.RulerOpacity = rulerOpacity;
        canvas.RulerFollow = rulerFollow;
        canvas.Stamp = stamp;
        canvas.Match = match;
        canvas.Configure(Bounds.Width - 50, Bounds.Height - 24, Zoom, fit, filters);
    }

    private IEnumerable<PdfPageCanvas> Canvases() => pages.GetVisualDescendants().OfType<PdfPageCanvas>();

    private void Refresh()
    {
        foreach (var canvas in Canvases()) SetupCanvas(canvas);
    }

    private void OnWheel(object? sender, PointerWheelEventArgs e)
    {
        if (Viewport is not { } scroll || Document is null) return;
        Interacted?.Invoke(this);
        if (e.KeyModifiers.HasFlag(KeyModifiers.Control))
        {
            columnReturn = null;
            ZoomAround(scroll, Math.Pow(1.15, e.Delta.Y), CanvasAt(e), e.GetPosition(scroll));
        }
        else
        {
            if (revealing || motion.IsZooming) CancelMotion();
            var delta = e.KeyModifiers.HasFlag(KeyModifiers.Shift) ? new Vector(e.Delta.Y, e.Delta.X) : e.Delta;
            motion.Wheel(scroll, delta);
        }
        e.Handled = true;
    }

    private PdfPageCanvas? CanvasAt(PointerEventArgs e) =>
        Canvases().FirstOrDefault(canvas => new Rect(canvas.Bounds.Size).Contains(e.GetPosition(canvas)));

    private void ZoomAround(ScrollViewer scroll, double factor, PdfPageCanvas? canvas, Point pivot, Point? local = null)
    {
        if (!motion.IsZooming || zoomAnchor?.Pivot != pivot || local.HasValue)
        {
            zoomAnchor = null;
            if (canvas is not null && canvas.Bounds.Width > 0 && canvas.Bounds.Height > 0 &&
                (local ?? scroll.TranslatePoint(pivot, canvas)) is { } point)
                zoomAnchor = (canvas.Page, new Point(point.X / canvas.Bounds.Width, point.Y / canvas.Bounds.Height), pivot);
        }
        if (!motion.IsZooming)
        {
            resolutionTimer.Stop();
            foreach (var visible in Canvases()) visible.CancelDetailRequest();
        }

        pages.Opacity = 1;
        revealing = false;
        navigationVersion++;
        motion.SmoothZoomBy(factor, pivot, Zoom, (scale, center, finished) =>
        {
            if (scale != Zoom)
            {
                Zoom = scale;
                foreach (var visible in Canvases()) Resize(visible);
                ZoomChanged?.Invoke(this);
            }

            var stamp = ++zoomFrame;
            Dispatcher.UIThread.Post(() =>
            {
                if (stamp != zoomFrame) return;
                if (zoomAnchor is { } anchor && FindPage(anchor.Page) is { } current)
                {
                    var position = new Point(anchor.Fraction.X * current.Bounds.Width, anchor.Fraction.Y * current.Bounds.Height);
                    if (current.TranslatePoint(position, scroll) is { } moved) scroll.Offset += moved - center;
                }
                if (finished) ScheduleResolution();
            }, DispatcherPriority.Loaded);
        });
    }

    private void OnScrollChanged(object? sender, ScrollChangedEventArgs e)
    {
        if (e.OffsetDelta.X != 0 || e.OffsetDelta.Y != 0 || e.ViewportDelta != default) ScheduleResolution();
        if (e.OffsetDelta.Y == 0) return;
        if (Viewport is { } scroll && scroll.ScrollBarMaximum.Y > 0)
            ScrollProgressChanged?.Invoke(this, scroll.Offset.Y / scroll.ScrollBarMaximum.Y);
        if (revealing || !continuous || Document is null) return;
        var presenter = pages.GetVisualDescendants().OfType<ScrollContentPresenter>().FirstOrDefault();
        if (presenter is null) return;
        var firstVisible = Canvases().Select(canvas => (Canvas: canvas, Origin: canvas.TranslatePoint(default, presenter)))
            .Where(item => item.Origin is { } origin && origin.Y < presenter.Bounds.Height &&
                origin.Y + item.Canvas.Bounds.Height > Math.Min(36, presenter.Bounds.Height / 2))
            .OrderBy(item => item.Origin!.Value.Y).FirstOrDefault().Canvas;
        if (firstVisible is null || firstVisible.Page == Page) return;
        Page = firstVisible.Page;
        PageChanged?.Invoke(this);
    }
}
