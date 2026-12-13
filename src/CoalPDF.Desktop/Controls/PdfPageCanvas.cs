using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Rendering.SceneGraph;
using Avalonia.Skia;
using Avalonia.VisualTree;
using CoalPDF.Core;
using CoalPDF.Desktop.Assets;
using CoalPDF.Desktop.ViewModels;
using SkiaSharp;

namespace CoalPDF.Desktop.Controls;

public enum ReaderTool { Select, Pen, Marker, Highlight, Note, TextBox, Rectangle, Ellipse, Eraser, Hand, Arrow, Stamp }

public sealed class PdfPageCanvas : Control
{
    private static readonly PdfRenderService Renderer = new();

    private readonly List<PagePoint> stroke = [];
    private SKImage? image;
    private SKImage? detail;
    private CancellationTokenSource? detailRequest;
    private int detailDpi;
    private int requestedDpi;
    private CancellationTokenSource? renderRequest;
    private PageWord[] words = [];
    private PdfInternalLink[] links = [];
    private PdfInternalLink? hoverLink;
    private PdfInternalLink? pressedLink;
    private DocumentPageSlot? sourcePage;
    private int pageVersion;
    private bool dragging;
    private Point selectionOrigin;
    private int firstWord = -1;
    private int lastWord = -1;
    private int currentDpi;
    private ColorFilterSettings filters = ColorFilterSettings.Original;
    private PageRect contentRegion = PageContentBounds.Full;
    private Point? hover;
    private float pulse;
    private PagePoint? pulseAnchor;
    private double aspect = 612d / 792;

    public PdfPageCanvas() => UseLayoutRounding = true;

    public DocumentTabViewModel? Document { get; private set; }
    public int Page { get; private set; }
    public bool Thumbnail { get; init; }
    public bool IsRasterReady => image is not null;
    public ReaderTool Tool { get; set; }
    public bool Trim { get; set; }
    public bool Loupe { get; private set; }
    public double? RulerLine { get; set; }
    public double RulerHeight { get; set; } = 18;
    public double RulerOpacity { get; set; } = .25;
    public bool RulerFollow { get; set; } = true;
    public string Stamp { get; set; } = "IMPORTANT";
    public IReadOnlyList<PageRect> SelectedBounds => CurrentSelection.Bands;
    private TextSelection CurrentSelection => PdfTextSelectionService.Create(Selection());
    public Point SelectionAnchor => hover ?? new Point(Bounds.Width / 2, Bounds.Height / 2);
    public AnnotationStyle InkStyle { get; set; } = AnnotationStyle.Default;
    public int? PreviewRotation { get; init; }
    private int Rotation => PreviewRotation ??
        PageRotation.Normalize((sourcePage?.Rotation ?? 0) + (Document?.Rotations.GetValueOrDefault(Page) ?? 0));
    private bool IsStroke => Tool is ReaderTool.Pen or ReaderTool.Marker or ReaderTool.Rectangle or ReaderTool.Ellipse or ReaderTool.Arrow;
    public event Action<PdfPageCanvas, Guid>? AnnotationErased;
    public string SelectedText => CurrentSelection.Text;
    public event Action<PdfPageCanvas, PdfInternalLink>? LinkActivated;
    public SearchMatch? Match { get; set; }
    public event Action<PdfPageCanvas, AnnotationItem>? AnnotationCreated;
    public event Action<PdfPageCanvas, PagePoint, AnnotationItem?>? NoteRequested;
    public event Action<PdfPageCanvas>? Activated;
    public event Action<PdfPageCanvas>? TextSelectionChanged;
    public event Action<PdfPageCanvas>? SelectionCompleted;
    public event Action<string>? RenderFailed;

    public void Load(DocumentTabViewModel document, int page, DocumentPageSlot? preview = null)
    {
        if (preview is null && (page < 1 || page > document.Count)) return;
        var source = preview ?? document.GetPage(page);
        if (ReferenceEquals(Document, document) && Page == page && source == sourcePage && pageVersion == document.PageOrderVersion) return;
        sourcePage = source;
        pageVersion = document.PageOrderVersion;
        StopRender();
        Document = document;
        Page = page;
        image = detail = null;
        currentDpi = detailDpi = 0;
        words = [];
        links = [];
        UpdateLink(null);
        pressedLink = null;
        aspect = 612d / 792;
        contentRegion = PageContentBounds.Full;
        hover = null;
        firstWord = lastWord = -1;
        stroke.Clear();
        dragging = false;
        InvalidateVisual();
        if (this.IsAttachedToVisualTree()) _ = RenderPageAsync(Thumbnail ? 38 : PdfRenderService.PreviewDpi);
    }

    private void StopRender()
    {
        renderRequest?.Cancel();
        renderRequest = null;
        CancelDetailRequest();
    }

    public void Configure(double width, double height, double zoom, string fit, ColorFilterSettings value)
    {
        var rotated = PageRotation.SwapsAxes(Rotation);
        var crop = Crop;
        var croppedAspect = aspect * crop.Width / crop.Height;
        var displayAspect = rotated ? 1 / croppedAspect : croppedAspect;
        var naturalWidth = image is null ? 816 : (rotated ? image.Height * crop.Height : image.Width * crop.Width) * 96d / currentDpi;
        var availableWidth = Math.Max(80, width);
        var availableHeight = Math.Max(100, height);
        var fitWidth = Math.Min(1600, availableWidth);
        var baseWidth = fit switch
        {
            "Width" => fitWidth,
            "Actual" => naturalWidth,
            _ => Math.Min(fitWidth, availableHeight * displayAspect)
        };
        Width = Math.Clamp(baseWidth * zoom, 48, 7200);
        Height = Width / displayAspect;
        filters = value;
        InvalidateVisual();
    }

    public void CancelDetailRequest()
    {
        detailRequest?.Cancel();
        detailRequest = null;
        requestedDpi = 0;
    }

    public void RequestResolution(double scaling)
    {
        if (Thumbnail || image is null || sourcePage is not { } source || Bounds.Width <= 0 || Bounds.Height <= 0) return;
        var crop = Crop;
        var naturalWidth = image.Width * (double)crop.Width * 96 / currentDpi;
        var naturalHeight = image.Height * (double)crop.Height * 96 / currentDpi;
        if (PageRotation.SwapsAxes(Rotation)) (naturalWidth, naturalHeight) = (naturalHeight, naturalWidth);
        var visualScale = Math.Max(Bounds.Width / naturalWidth, Bounds.Height / naturalHeight);
        var dpi = PdfRenderService.DetailDpi(visualScale, scaling);
        if (dpi == requestedDpi && detailRequest is not null) return;
        CancelDetailRequest();
        if (dpi == detailDpi) return;
        if (dpi == 0)
        {
            detail = null;
            detailDpi = 0;
            InvalidateVisual();
        }
        else _ = RenderDetailAsync(source, dpi);
    }

    private async Task RenderDetailAsync(DocumentPageSlot source, int dpi)
    {
        using var request = new CancellationTokenSource();
        detailRequest = request;
        requestedDpi = dpi;
        try
        {
            var texture = await Task.Run(() => Renderer.Render(source.Owner.Path, source.Page, dpi, source.Owner.Password), request.Token);
            if (request.IsCancellationRequested) texture.Dispose();
            else
            {
                detail = texture;
                detailDpi = dpi;
                InvalidateVisual();
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            if (!request.IsCancellationRequested) RenderFailed?.Invoke(ex.Message);
        }
        finally
        {
            if (ReferenceEquals(detailRequest, request)) detailRequest = null;
        }
    }

    public event Action? PageSized;

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        if (image is null) _ = RenderPageAsync(Thumbnail ? 38 : PdfRenderService.PreviewDpi);
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        StopRender();
        image = detail = null;
        currentDpi = detailDpi = 0;
        base.OnDetachedFromVisualTree(e);
    }

    private async Task RenderPageAsync(int dpi)
    {
        if (Document is not { } document || sourcePage is not { } source) return;
        var request = new CancellationTokenSource();
        var page = Page;
        renderRequest = request;
        try
        {
            var (rendered, region) = await Task.Run(() =>
                Thumbnail
                    ? new PdfRenderService.PageTexture(Renderer.Render(source.Owner.Path, source.Page, dpi, source.Owner.Password), PageContentBounds.Full)
                    : Renderer.RenderPreview(source.Owner.Path, source.Page, source.Owner.Password), request.Token);
            if (request.IsCancellationRequested)
            {
                if (Thumbnail) rendered.Dispose();
                return;
            }

            image = rendered;
            contentRegion = region;
            currentDpi = dpi;
            aspect = (double)rendered.Width / rendered.Height;
            PageSized?.Invoke();
            InvalidateVisual();
            if (Thumbnail || words.Length != 0) return;
            var extracted = await Task.Run(() => document.GetWords(page), request.Token);
            if (request.IsCancellationRequested) return;
            words = extracted;
            var pageLinks = await Task.Run(() => document.GetLinks(page), request.Token);
            if (!request.IsCancellationRequested) links = pageLinks;
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            if (!request.IsCancellationRequested && !Thumbnail) RenderFailed?.Invoke(ex.Message);
        }
        finally
        {
            if (ReferenceEquals(renderRequest, request)) renderRequest = null;
            request.Dispose();
        }
    }

    public override void Render(DrawingContext context)
    {
        var bounds = new Rect(Bounds.Size);
        if ((detail ?? image) is not { } raster)
        {
            context.FillRectangle(AppChromeTheme.Brush("RaisedBrush"), bounds);
            return;
        }

        var annotations = Thumbnail ? [] : Document?.Annotations.Where(item => item.Page == Page).ToList() ?? [];
        if (stroke.Count > 0)
            annotations.Add(StrokeAnnotation());

        context.Custom(new DrawPage(bounds, raster, filters, Rotation, Crop, annotations.ToArray(),
            Match?.Page == Page ? Match.Bounds : [], SelectedBounds,
            new CanvasFeedback(hover, Loupe, RulerLine, RulerHeight, RulerOpacity, RulerFollow, Tool, InkStyle, pulse, pulseAnchor)));
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (Thumbnail || Document is null || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        Activated?.Invoke(this);
        var point = ToPagePoint(e.GetPosition(this));
        if (Tool == ReaderTool.Select && FindLink(point) is { } link)
        {
            pressedLink = link;
            e.Pointer.Capture(this);
            e.Handled = true;
            return;
        }
        if (Tool == ReaderTool.Stamp)
        {
            AnnotationCreated?.Invoke(this, new AnnotationItem(Page, AnnotationKind.Stamp)
                { Points = [point], Text = Stamp, Style = InkStyle });
            e.Handled = true;
            return;
        }

        if (Tool == ReaderTool.Eraser)
        {
            if (Document.Annotations.LastOrDefault(a => a.Page == Page && a.Hits(point, .024f)) is { } hit)
                AnnotationErased?.Invoke(this, hit.Id);
            e.Handled = true;
            return;
        }

        var existing = FindNote(point);
        if (Tool is ReaderTool.Note or ReaderTool.TextBox || (Tool == ReaderTool.Select && existing is not null))
        {
            NoteRequested?.Invoke(this, point, existing);
            e.Handled = true;
            return;
        }

        if (!IsStroke && !words.Any(word => word.Bounds.DistanceSquared(point) < .00009f))
        {
            firstWord = lastWord = -1;
            TextSelectionChanged?.Invoke(this);
            InvalidateVisual();
            return;
        }
        dragging = true;
        selectionOrigin = e.GetPosition(this);
        e.Pointer.Capture(this);
        if (IsStroke) AddPoint(point);
        else firstWord = lastWord = NearestWord(point);
        InvalidateVisual();
        e.Handled = true;
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (Thumbnail) return;
        hover = e.GetPosition(this);
        SetLoupe(e.KeyModifiers.HasFlag(KeyModifiers.Alt));
        var point = ToPagePoint(hover.Value);
        if (!dragging)
        {
            var link = Tool == ReaderTool.Select ? FindLink(point) : null;
            UpdateLink(link);
            var isText = Tool == ReaderTool.Select && words.Any(word => word.Bounds.DistanceSquared(point) == 0);
            Cursor = link is not null ? LinkCursor : isText ? TextCursor : ArrowCursor;
            InvalidateVisual();
            return;
        }
        if (IsStroke) AddPoint(point);
        else lastWord = NearestWord(point);
        InvalidateVisual();
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (pressedLink is { } link)
        {
            pressedLink = null;
            e.Pointer.Capture(null);
            if (Equals(link, FindLink(ToPagePoint(e.GetPosition(this))))) LinkActivated?.Invoke(this, link);
            e.Handled = true;
            return;
        }
        if (!dragging) return;
        dragging = false;
        e.Pointer.Capture(null);
        if (stroke.Count > 0)
            AnnotationCreated?.Invoke(this, StrokeAnnotation());
        else if (Tool == ReaderTool.Highlight && firstWord >= 0)
        {
            AnnotationCreated?.Invoke(this, new AnnotationItem(Page, AnnotationKind.Highlight)
            { Rectangles = SelectedBounds.ToArray(), Style = InkStyle, Text = SelectedText });
            firstWord = lastWord = -1;
        }
        stroke.Clear();
        if (Tool == ReaderTool.Select)
        {
            TextSelectionChanged?.Invoke(this);
            var p = e.GetPosition(this);
            if (Math.Abs(p.X - selectionOrigin.X) + Math.Abs(p.Y - selectionOrigin.Y) >= 4 && firstWord >= 0)
                SelectionCompleted?.Invoke(this);
        }
        InvalidateVisual();
        e.Handled = true;
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        pressedLink = null;
        if (!dragging) return;
        dragging = false;
        stroke.Clear();
        InvalidateVisual();
    }

    private AnnotationItem? FindNote(PagePoint point) => Document?.Annotations.LastOrDefault(annotation =>
        annotation.Page == Page && annotation.Kind is AnnotationKind.Note or AnnotationKind.TextBox && annotation.Points.Length > 0 &&
        Math.Abs(annotation.Points[0].X - point.X) < .025f && Math.Abs(annotation.Points[0].Y - point.Y) < .025f);

    private static readonly Cursor TextCursor = new(StandardCursorType.Ibeam);
    private static readonly Cursor LinkCursor = new(StandardCursorType.Hand);
    private PdfInternalLink? FindLink(PagePoint point) => links.FirstOrDefault(link => link.Bounds.DistanceSquared(point) == 0);

    private void UpdateLink(PdfInternalLink? link)
    {
        if (Equals(link, hoverLink)) return;
        hoverLink = link;
        ToolTip.SetTip(this, link is null ? null : $"Go to page {link.Page}");
    }

    public void ClearTextSelection()
    {
        firstWord = lastWord = -1;
        InvalidateVisual();
    }

    private static readonly Cursor ArrowCursor = new(StandardCursorType.Arrow);
    private PageRect Crop => Trim ? contentRegion : PageContentBounds.Full;

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        hover = null;
        UpdateLink(null);
        SetLoupe(false);
        InvalidateVisual();
    }

    public void SetLoupe(bool enabled)
    {
        enabled &= hover is not null && !Thumbnail;
        if (Loupe == enabled) return;
        Loupe = enabled;
        InvalidateVisual();
    }

    public void Pulse(PagePoint? anchor = null)
    {
        if (Thumbnail || TopLevel.GetTopLevel(this) is not { } top) return;
        var start = Stopwatch.GetTimestamp();
        pulseAnchor = anchor;
        pulse = 1;
        void Frame(TimeSpan _)
        {
            pulse = Math.Max(0, 1 - (float)Stopwatch.GetElapsedTime(start).TotalSeconds / .65f);
            InvalidateVisual();
            if (pulse > 0 && this.IsAttachedToVisualTree()) top.RequestAnimationFrame(Frame);
        }
        top.RequestAnimationFrame(Frame);
    }

    public PagePoint ToPagePoint(Point point)
    {
        var p = PageRotation.Transform(new(
            (float)Math.Clamp(point.X / Math.Max(1, Bounds.Width), 0, 1),
            (float)Math.Clamp(point.Y / Math.Max(1, Bounds.Height), 0, 1)), -Rotation);
        var crop = Crop;
        return new(crop.X + p.X * crop.Width, crop.Y + p.Y * crop.Height);
    }

    public Point FromPagePoint(PagePoint point)
    {
        var crop = Crop;
        var p = PageRotation.Transform(new((point.X - crop.X) / crop.Width,
            (point.Y - crop.Y) / crop.Height), Rotation);
        return new(p.X * Bounds.Width, p.Y * Bounds.Height);
    }

    public double MatchPosition(PageRect bounds) =>
        FromPagePoint(new(bounds.X + bounds.Width / 2, bounds.Y + bounds.Height / 2)).Y / Math.Max(1, Bounds.Height);

    public (PagePoint Point, double Fraction) ColumnAt(Point pointer)
    {
        var point = ToPagePoint(pointer);
        var crop = Crop;
        if (words.Length == 0 || PageRotation.SwapsAxes(Rotation))
            return (point, .5);
        const int columns = 48;
        var histogram = new int[columns];
        foreach (var word in words)
        {
            var start = Math.Clamp((int)(word.Bounds.X * columns), 0, columns - 1);
            var end = Math.Clamp((int)((word.Bounds.X + word.Bounds.Width) * columns), start, columns - 1);
            for (var x = start; x <= end; x++) histogram[x]++;
        }
        var cursor = Math.Clamp((int)(point.X * columns), 0, columns - 1);
        var left = cursor;
        var right = cursor;
        while (left > 0 && (histogram[left - 1] != 0 || left > 1 && histogram[left - 2] != 0)) left--;
        while (right < columns - 1 && (histogram[right + 1] != 0 || right < columns - 2 && histogram[right + 2] != 0)) right++;
        var width = Math.Clamp((right - left + 4d) / columns / crop.Width, .24, 1);
        return (new PagePoint((left + right + 1f) / (columns * 2), point.Y), width);
    }

    private void AddPoint(PagePoint point)
    {
        if (Tool is ReaderTool.Rectangle or ReaderTool.Ellipse or ReaderTool.Arrow && stroke.Count == 2)
            stroke[1] = point;
        else if (Tool == ReaderTool.Pen && stroke.Count > 0)
        {
            var previous = stroke[^1];
            var distance = Math.Abs(point.X - previous.X) + Math.Abs(point.Y - previous.Y);
            var weight = Math.Clamp(distance * 32, .32f, .9f);
            stroke.Add(new(previous.X + (point.X - previous.X) * weight, previous.Y + (point.Y - previous.Y) * weight));
        }
        else stroke.Add(point);
    }

    private AnnotationItem StrokeAnnotation()
    {
        var kind = Tool switch
        {
            ReaderTool.Pen => AnnotationKind.Pen,
            ReaderTool.Rectangle => AnnotationKind.Rectangle,
            ReaderTool.Ellipse => AnnotationKind.Ellipse,
            ReaderTool.Arrow => AnnotationKind.Arrow,
            _ => AnnotationKind.Marker
        };
        if (kind is AnnotationKind.Rectangle or AnnotationKind.Ellipse)
        {
            var first = stroke[0];
            var last = stroke[^1];
            return new(Page, kind)
            {
                Rectangles = [new(Math.Min(first.X, last.X), Math.Min(first.Y, last.Y),
                    Math.Abs(first.X - last.X), Math.Abs(first.Y - last.Y))],
                Style = InkStyle
            };
        }

        return new(Page, kind) { Points = stroke.ToArray(), Style = InkStyle };
    }

    private int NearestWord(PagePoint point) => words.Length == 0 ? -1 :
        Enumerable.Range(0, words.Length).MinBy(index => words[index].Bounds.DistanceSquared(point));

    private PageWord[] Selection() => firstWord < 0 || lastWord < 0 ? [] :
        words[Math.Min(firstWord, lastWord)..(Math.Max(firstWord, lastWord) + 1)];

    private sealed record CanvasFeedback(Point? Hover, bool Loupe, double? Ruler, double GuideHeight,
        double GuideOpacity, bool GuideFollow, ReaderTool Tool, AnnotationStyle Ink, float Pulse, PagePoint? PulseAnchor);

    private sealed class DrawPage(Rect bounds, SKImage raster, ColorFilterSettings filters, int rotation, PageRect crop,
        AnnotationItem[] annotations, IReadOnlyList<PageRect> matches, IReadOnlyList<PageRect> selection, CanvasFeedback feedback)
        : ICustomDrawOperation
    {
        public Rect Bounds => bounds;
        public bool HitTest(Point point) => bounds.Contains(point);
        public bool Equals(ICustomDrawOperation? other) => ReferenceEquals(this, other);
        public void Dispose() { }

        public void Render(ImmediateDrawingContext context)
        {
            var feature = context.TryGetFeature<ISkiaSharpApiLeaseFeature>();
            if (feature is null) return;
            using var lease = feature.Lease();
            var canvas = lease.SkCanvas;
            var viewport = SKRect.Create((float)bounds.Width, (float)bounds.Height);
            var filter = filters == ColorFilterSettings.Original ? null : SkiaShaderFactory.Borrow(filters);
            using var paint = new SKPaint { IsAntialias = true };
            canvas.Save();
            try
            {
                viewport = SnapViewport(canvas, viewport);
                canvas.ClipRect(viewport);
                DrawContents(canvas, viewport, paint, filter);
                if (feedback.Ruler is double ruler)
                {
                    var position = (float)(feedback.GuideFollow && feedback.Hover is { } pointerPosition
                        ? pointerPosition.Y : ruler * viewport.Height);
                    var height = (float)feedback.GuideHeight;
                    paint.Color = new SKColor(54, 181, 189, (byte)(feedback.GuideOpacity * 255));
                    canvas.DrawRect(0, position - height / 2, viewport.Width, height, paint);
                    paint.Color = new SKColor(95, 220, 224, 155);
                    canvas.DrawRect(0, position + height / 2, viewport.Width, 1, paint);
                }
                if (feedback.Hover is not { } pointer) return;
                var center = new SKPoint((float)pointer.X, (float)pointer.Y);
                if (feedback.Loupe)
                {
                    using var lens = new SKPath();
                    lens.AddCircle(center.X, center.Y, 66);
                    canvas.Save();
                    canvas.ClipPath(lens, antialias: true);
                    canvas.Scale(2.5f, 2.5f, center.X, center.Y);
                    DrawContents(canvas, viewport, paint, filter);
                    canvas.Restore();
                    paint.Style = SKPaintStyle.Stroke;
                    paint.StrokeWidth = 2;
                    paint.Color = new SKColor(102, 211, 218);
                    canvas.DrawCircle(center, 66, paint);
                }
                else DrawReticle(canvas, center, viewport, paint);
            }
            finally { canvas.Restore(); }
        }

        private static SKRect SnapViewport(SKCanvas canvas, SKRect viewport)
        {
            var matrix = canvas.TotalMatrix;
            if (matrix.SkewX != 0 || matrix.SkewY != 0 || matrix.ScaleX <= 0 || matrix.ScaleY <= 0 ||
                !matrix.TryInvert(out var inverse))
                return viewport;
            var pixels = matrix.MapRect(viewport);
            var rounded = new SKRect(MathF.Round(pixels.Left), MathF.Round(pixels.Top),
                MathF.Round(pixels.Right), MathF.Round(pixels.Bottom));
            if (rounded.Width <= 0 || rounded.Height <= 0) return viewport;
            var snapped = inverse.MapRect(rounded);
            canvas.Translate(snapped.Left, snapped.Top);
            return SKRect.Create(snapped.Width, snapped.Height);
        }

        private void DrawContents(SKCanvas canvas, SKRect viewport, SKPaint paint, SKColorFilter? filter)
        {
            canvas.Save();
            try
            {
                canvas.Translate(viewport.MidX, viewport.MidY);
                canvas.RotateDegrees(rotation);
                var frame = PageRotation.SwapsAxes(rotation) ? SKRect.Create(viewport.Height, viewport.Width) : viewport;
                canvas.Translate(-frame.MidX, -frame.MidY);
                var width = frame.Width / crop.Width;
                var height = frame.Height / crop.Height;
                var sheet = SKRect.Create(-crop.X * width, -crop.Y * height, width, height);
                paint.Style = SKPaintStyle.Fill;
                paint.ColorFilter = filter;
                paint.Color = SKColors.White;
                canvas.DrawImage(raster, sheet, new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear), paint);
                paint.ColorFilter = null;
                paint.Color = new SKColor(255, 179, 62, 145);
                foreach (var rect in matches) canvas.DrawRect(AnnotationDrawing.Map(rect, sheet), paint);
                paint.Color = new SKColor(110, 133, 255, 89);
                foreach (var rect in selection) canvas.DrawRoundRect(AnnotationDrawing.Map(rect, sheet), 2, 2, paint);
                if (annotations.Length > 0)
                    AnnotationDrawing.Draw(canvas, sheet, annotations, typeface: StudioTypeface.Annotations);
                if (feedback.Pulse > 0)
                {
                    var marker = new SKPoint(frame.Width / 2, frame.Height * .17f);
                    if (matches.Count > 0)
                    {
                        var hit = AnnotationDrawing.Map(matches[0], sheet);
                        marker = new(hit.MidX, hit.MidY);
                    }
                    else if (feedback.PulseAnchor is { } point)
                        marker = new(sheet.Left + point.X * sheet.Width, sheet.Top + point.Y * sheet.Height);
                    paint.Style = SKPaintStyle.Stroke;
                    paint.StrokeWidth = 2;
                    paint.Color = new SKColor(95, 220, 224, (byte)(230 * feedback.Pulse));
                    canvas.DrawCircle(marker, 10 + (1 - feedback.Pulse) * 26, paint);
                    paint.Style = SKPaintStyle.Fill;
                }
            }
            finally { canvas.Restore(); }
        }

        private void DrawReticle(SKCanvas canvas, SKPoint center, SKRect viewport, SKPaint paint)
        {
            if (feedback.Tool is ReaderTool.Select or ReaderTool.Hand or ReaderTool.TextBox or ReaderTool.Highlight) return;
            var fallback = feedback.Tool == ReaderTool.Marker ? new SKColor(255, 203, 72) : new SKColor(54, 181, 189);
            var color = feedback.Ink.Color is { } hex && SKColor.TryParse(hex, out var selected) ? selected : fallback;
            paint.Color = color.WithAlpha(180);
            var isRing = feedback.Tool is ReaderTool.Pen or ReaderTool.Marker or ReaderTool.Eraser;
            paint.Style = isRing ? SKPaintStyle.Stroke : SKPaintStyle.Fill;
            paint.StrokeWidth = 1;
            var pageWidth = PageRotation.SwapsAxes(rotation) ? viewport.Height / crop.Width : viewport.Width / crop.Width;
            var scale = feedback.Tool == ReaderTool.Marker ? .018f : .004f;
            var radius = feedback.Tool == ReaderTool.Eraser ? pageWidth * .024f :
                pageWidth * scale * Math.Clamp(feedback.Ink.Width / 3, .3f, 6) / 2;
            canvas.DrawCircle(center, isRing ? Math.Max(.75f, radius) : 2.5f, paint);
        }
    }
}
