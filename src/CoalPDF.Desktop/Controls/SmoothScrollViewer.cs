using Avalonia;
using Avalonia.Controls;
using CoalPDF.Core;

namespace CoalPDF.Desktop.Controls;

// Drives the ScrollViewer inside the virtualizing page ListBox without changing its template.
internal sealed class SmoothScrollViewer(Control owner)
{
    private ScrollViewer? viewer;
    private Vector? target;
    private Action? finished;
    private Action<double>? animate;
    private bool pending;
    private TimeSpan? last;
    private double response;
    private double zoomTarget;
    private double zoomValue;
    private double zoomVelocity;
    private bool zooming;
    private Action<double, Point, bool>? applyZoom;
    private Point zoomCenter;

    public bool IsAnimating => zooming || target is not null || animate is not null;
    public bool IsZooming => zooming;

    public void SmoothZoomBy(double factor, Point viewportCenter, double zoom, Action<double, Point, bool> apply)
    {
        if (!zooming)
        {
            Cancel();
            zoomTarget = zoomValue = zoom;
            zooming = true;
        }
        zoomTarget = Math.Clamp(factor == 0 ? 1 : zoomTarget * factor, .25, 5);
        zoomCenter = viewportCenter;
        applyZoom = apply;
        RequestFrame();
    }

    public double ZoomTarget(double current) => zooming ? zoomTarget : current;

    private void AdvanceZoom(double dt)
    {
        if (applyZoom is not { } update) return;
        const double responseRate = 23;
        var displacement = zoomValue - zoomTarget;
        var decay = Math.Exp(-responseRate * dt);
        var momentum = zoomVelocity + responseRate * displacement;
        zoomValue = zoomTarget + (displacement + momentum * dt) * decay;
        zoomVelocity = (zoomVelocity - responseRate * momentum * dt) * decay;
        var finished = Math.Abs(zoomValue - zoomTarget) < .00065 && Math.Abs(zoomVelocity) < .02;
        if (finished) zoomValue = zoomTarget;
        update(zoomValue, zoomCenter, finished);
        if (finished) Cancel();
    }

    public void Wheel(ScrollViewer scroll, Vector delta)
    {
        if (animate is not null) Cancel();
        var from = viewer == scroll && target is { } previous ? previous : scroll.Offset;
        var end = new Vector(ScrollPhysics.WheelTarget(from.X, delta.X, scroll.ScrollBarMaximum.X),
            ScrollPhysics.WheelTarget(from.Y, delta.Y, scroll.ScrollBarMaximum.Y));
        MoveTo(scroll, end, 17);
    }

    public void MoveTo(ScrollViewer scroll, Vector offset, double speed, Action? completed = null)
    {
        viewer = scroll;
        target = offset;
        response = speed;
        finished = completed;
        RequestFrame();
    }

    public void Animate(Action<double> step)
    {
        Cancel();
        animate = step;
        RequestFrame();
    }

    public void Cancel()
    {
        zooming = false;
        zoomVelocity = 0;
        applyZoom = null;
        target = null;
        finished = null;
        animate = null;
        last = null;
    }

    private void RequestFrame()
    {
        if (pending || TopLevel.GetTopLevel(owner) is not { } top) return;
        pending = true;
        top.RequestAnimationFrame(Frame);
    }

    private void Frame(TimeSpan now)
    {
        pending = false;
        if (!IsAnimating || TopLevel.GetTopLevel(owner) is null) { Cancel(); return; }
        var dt = last is { } previous ? Math.Clamp((now - previous).TotalSeconds, 0, .05) : 0;
        last = now;

        if (zooming) AdvanceZoom(dt);
        else if (animate is { } step) step(dt);
        else if (viewer is { } scroll && target is { } offset)
        {
            var end = new Vector(Math.Clamp(offset.X, 0, scroll.ScrollBarMaximum.X),
                Math.Clamp(offset.Y, 0, scroll.ScrollBarMaximum.Y));
            var next = new Vector(ScrollPhysics.Follow(scroll.Offset.X, end.X, dt, response),
                ScrollPhysics.Follow(scroll.Offset.Y, end.Y, dt, response));
            scroll.Offset = next;
            if (next == end)
            {
                var complete = finished;
                Cancel();
                complete?.Invoke();
            }
        }

        if (IsAnimating) RequestFrame();
    }
}
