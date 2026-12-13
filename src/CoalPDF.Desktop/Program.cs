using Avalonia;

namespace CoalPDF.Desktop;

internal static class Program
{
    [STAThread]
    public static void Main(string[] args) => BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);

    public static AppBuilder BuildAvaloniaApp()
    {
        var builder = AppBuilder.Configure<App>().UsePlatformDetect().WithInterFont().LogToTrace();
        builder.With(new Win32PlatformOptions
        {
            RenderingMode = [Win32RenderingMode.AngleEgl, Win32RenderingMode.Wgl, Win32RenderingMode.Software]
        });
        builder.With(new X11PlatformOptions
        {
            RenderingMode = Environment.GetEnvironmentVariable("COALPDF_SOFTWARE_RENDERING") == "1"
                ? [X11RenderingMode.Software]
                : [X11RenderingMode.Glx, X11RenderingMode.Egl, X11RenderingMode.Software]
        });
        builder.With(new AvaloniaNativePlatformOptions
        {
            RenderingMode = [AvaloniaNativeRenderingMode.Metal, AvaloniaNativeRenderingMode.OpenGl, AvaloniaNativeRenderingMode.Software]
        });
        return builder;
    }
}
