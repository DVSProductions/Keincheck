using Avalonia;
#if KEINCHECK
using Keincheck.Avalonia;
#endif

namespace ConsumerApp;

/// <summary>
/// The whole point of this fixture: one line of Keincheck wiring, reached through a
/// NuGet package reference rather than a project reference.
/// </summary>
/// <remarks>
/// The wiring sits inside <c>#if KEINCHECK</c>, the way the packages expect it: the symbol
/// is defined by the KeincheckEnabled switch the packages carry (on for Debug), and a build
/// with the switch off compiles this out and ships no Keincheck at all. The E2E job builds
/// both and checks each.
/// </remarks>
internal static class Program
{
    [STAThread]
    public static void Main(string[] args) => BuildAvaloniaApp()
        .StartWithClassicDesktopLifetime(args);

    public static AppBuilder BuildAvaloniaApp()
    {
        var builder = AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .LogToTrace();

#if KEINCHECK
        builder = builder.UseMcpClient(o =>
        {
            o.AppId = "consumer";
            o.Log = message => Console.Error.WriteLine($"[keincheck] {message}");
        });
#endif

        return builder;
    }
}
