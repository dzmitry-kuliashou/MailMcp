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
            if (OperatingSystem.IsWindows())
            {
                using var shell = Process.Start(new ProcessStartInfo(uri.AbsoluteUri) { UseShellExecute = true });
                return shell is not null;
            }

            // Without redirection the child inherits stdin and stdout, which carry the MCP protocol.
            var process = Process.Start(new ProcessStartInfo("xdg-open", uri.AbsoluteUri)
            {
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            });
            if (process is null)
            {
                return false;
            }

            _ = DiscardOutputAsync(process);
            return true;
        }
        catch (Exception exception) when (exception is Win32Exception or InvalidOperationException)
        {
            return false;
        }
    }

    // The pipes are read to their end, because a browser that keeps them could otherwise block or fail on write.
    private static async Task DiscardOutputAsync(Process process)
    {
        using (process)
        {
            try
            {
                process.StandardInput.Close();
                await Task.WhenAll(
                    process.StandardOutput.BaseStream.CopyToAsync(Stream.Null),
                    process.StandardError.BaseStream.CopyToAsync(Stream.Null));
            }
            catch (IOException)
            {
                // The output is discarded anyway.
            }
        }
    }
}
