using Avalonia;
using DeflateBmsViewer.Services;

namespace DeflateBmsViewer;

internal sealed class Program
{
    [STAThread]
    public static void Main(string[] args)
    {
        if (args.Length > 0 && args[0] == "--inspect")
        {
            string root = args.Length > 1 ? args[1] : DeflateBundleService.DefaultGamePath;
            string songId = args.Length > 2 ? args[2] : "001";
            DeflateBundleService.RunInspectCli(root, songId);
            return;
        }

        if (args.Length > 0 && args[0] == "--verify")
        {
            string root = args.Length > 1 ? args[1] : DeflateBundleService.DefaultGamePath;
            string songId = args.Length > 2 ? args[2] : "001";
            DeflateBundleService.RunVerifyCli(root, songId);
            return;
        }

        BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
    }

    public static AppBuilder BuildAvaloniaApp()
        => AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .WithInterFont()
            .LogToTrace();
}
