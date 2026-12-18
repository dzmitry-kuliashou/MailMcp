using System.ComponentModel;
using System.Diagnostics;

namespace MailMcp.Email.OAuth;

public interface IBrowserLauncher
{
    bool TryOpen(Uri uri);
}

public sealed class SystemBrowserLauncher : IBrowserLauncher
{
    public bool TryOpen(Uri uri)
    {
        try
        {
            var startInfo = OperatingSystem.IsWindows()
                ? new ProcessStartInfo(uri.AbsoluteUri) { UseShellExecute = true }
                : new ProcessStartInfo("xdg-open", uri.AbsoluteUri);
            using var process = Process.Start(startInfo);
            return process is not null;
        }
        catch (Exception exception) when (exception is Win32Exception or InvalidOperationException)
        {
            return false;
        }
    }
}
