using Microsoft.Web.WebView2.Core;

namespace SingularityDesktop;

internal static class RendererEnvironment
{
    internal static string Arguments(string adapter) =>
        (
            "--autoplay-policy=no-user-gesture-required --disable-background-timer-throttling --disable-renderer-backgrounding --disable-backgrounding-occluded-windows "
            + GraphicsAdapters.Arguments(adapter)
        ).Trim();

    internal static string Key(string adapter) =>
        Convert.ToHexString(
            System.Security.Cryptography.SHA256.HashData(
                System.Text.Encoding.UTF8.GetBytes(Arguments(adapter))
            )
        )[..16];

    internal static Task<CoreWebView2Environment> Create(string adapter, bool isolated = false)
    {
        var data = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Singularity",
            isolated ? "WebView2DevourTest" : "WebView2Shared-" + Key(adapter)
        );
        return CoreWebView2Environment.CreateAsync(
            null,
            data,
            new CoreWebView2EnvironmentOptions(Arguments(adapter))
        );
    }

    internal static void Memory(CoreWebView2? core, bool low)
    {
        if (core == null)
            return;
        try
        {
            var target = low
                ? CoreWebView2MemoryUsageTargetLevel.Low
                : CoreWebView2MemoryUsageTargetLevel.Normal;
            if (core.MemoryUsageTargetLevel != target)
                core.MemoryUsageTargetLevel = target;
        }
        catch (NotImplementedException) { }
        catch (System.Runtime.InteropServices.COMException) { }
        catch (InvalidOperationException) { }
    }
}
