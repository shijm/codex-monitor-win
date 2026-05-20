using System.Diagnostics;
using System.IO;
using System.Text.RegularExpressions;

namespace CodexMonitorWin.Services;

public sealed class CodexLoginService
{
    private static readonly Regex UrlRegex = new(@"https?://[^\s<>""']+", RegexOptions.Compiled | RegexOptions.IgnoreCase);
    private static readonly TimeSpan FallbackOpenDelay = TimeSpan.FromSeconds(2);
    private readonly object _sync = new();
    private readonly HashSet<string> _seenLoginUrls = new(StringComparer.OrdinalIgnoreCase);
    private CancellationTokenSource? _fallbackOpenCancellation;
    private Process? _process;

    public bool IsRunning => _process is { HasExited: false };

    public Process StartLogin(DirectoryInfo codexHome, Action<Uri> openLoginUri)
    {
        Cancel();
        _seenLoginUrls.Clear();
        codexHome.Create();

        var process = new Process
        {
            StartInfo = new ProcessStartInfo
            {
                FileName = "cmd.exe",
                Arguments = "/d /c codex login",
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardError = true,
                RedirectStandardOutput = true,
                RedirectStandardInput = true
            },
            EnableRaisingEvents = true
        };

        process.StartInfo.Environment["CODEX_HOME"] = codexHome.FullName;

        process.OutputDataReceived += (_, args) => QueueFallbackOpen(args.Data, openLoginUri);
        process.ErrorDataReceived += (_, args) => QueueFallbackOpen(args.Data, openLoginUri);

        if (!process.Start())
        {
            throw new InvalidOperationException("无法启动 codex login。");
        }

        process.BeginOutputReadLine();
        process.BeginErrorReadLine();
        _process = process;
        return process;
    }

    public void Cancel()
    {
        try
        {
            _fallbackOpenCancellation?.Cancel();
            if (_process is { HasExited: false })
            {
                _process.Kill(entireProcessTree: true);
            }
        }
        catch
        {
            // Best effort cancellation.
        }
        finally
        {
            _fallbackOpenCancellation?.Dispose();
            _fallbackOpenCancellation = null;
            _process?.Dispose();
            _process = null;
        }
    }

    private void QueueFallbackOpen(string? text, Action<Uri> openLoginUri)
    {
        var uri = FindLoginUri(text);
        if (uri is null)
        {
            return;
        }

        lock (_sync)
        {
            if (!_seenLoginUrls.Add(uri.AbsoluteUri))
            {
                return;
            }

            _fallbackOpenCancellation?.Cancel();
            _fallbackOpenCancellation?.Dispose();
            _fallbackOpenCancellation = new CancellationTokenSource();
            _ = OpenFallbackUrlIfLoginStillWaitingAsync(uri, openLoginUri, _fallbackOpenCancellation.Token);
        }
    }

    private async Task OpenFallbackUrlIfLoginStillWaitingAsync(
        Uri uri,
        Action<Uri> openLoginUri,
        CancellationToken cancellationToken)
    {
        try
        {
            await Task.Delay(FallbackOpenDelay, cancellationToken);
            if (!cancellationToken.IsCancellationRequested && IsRunning)
            {
                openLoginUri(uri);
            }
        }
        catch (OperationCanceledException)
        {
            // A newer login URL or cancellation superseded this fallback.
        }
    }

    private static Uri? FindLoginUri(string? text)
    {
        if (string.IsNullOrWhiteSpace(text) ||
            !text.Contains("http", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        foreach (Match match in UrlRegex.Matches(text))
        {
            var raw = match.Value.TrimEnd('.', ',', ';', ':', ')', ']');
            if (Uri.TryCreate(raw, UriKind.Absolute, out var uri) && IsExternalOpenAiUrl(uri))
            {
                return uri;
            }
        }

        return null;
    }

    private static bool IsExternalOpenAiUrl(Uri uri)
    {
        if (!string.Equals(uri.Scheme, "https", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var host = uri.Host.ToLowerInvariant();
        if (host is "localhost" or "127.0.0.1" or "::1")
        {
            return false;
        }

        return host == "auth.openai.com" ||
               host.EndsWith(".auth.openai.com", StringComparison.Ordinal) ||
               host == "chatgpt.com" ||
               host.EndsWith(".chatgpt.com", StringComparison.Ordinal) ||
               host == "openai.com" ||
               host.EndsWith(".openai.com", StringComparison.Ordinal);
    }
}
