using System.Globalization;
using System.Net.Http;
using System.Text.Json;
using CodexMonitorWin.Models;

namespace CodexMonitorWin.Services;

public sealed class CodexUsageApiClient
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    private static readonly string BrowserUserAgent =
        "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/136.0.0.0 Safari/537.36";

    private readonly HttpClient _httpClient;

    public CodexUsageApiClient()
    {
        _httpClient = new HttpClient(new SocketsHttpHandler
        {
            UseCookies = false
        })
        {
            Timeout = TimeSpan.FromSeconds(30)
        };
    }

    public async Task<AccountUsageSnapshot> FetchUsageAsync(CodexAuthContext context, CancellationToken cancellationToken)
    {
        using var request = MakeAuthorizedRequest(
            new Uri("https://chatgpt.com/backend-api/wham/usage"),
            context);
        using var response = await _httpClient.SendAsync(request, cancellationToken);
        var body = await response.Content.ReadAsStringAsync(cancellationToken);

        if (!response.IsSuccessStatusCode)
        {
            throw new InvalidOperationException($"请求用量失败：HTTP {(int)response.StatusCode} {TrimBody(body)}");
        }

        var payload = JsonSerializer.Deserialize<CodexUsageResponse>(body, JsonOptions)
            ?? throw new InvalidOperationException("用量接口返回为空。");
        return ToUsageSnapshot(payload);
    }

    public async Task<AccountSubscriptionSnapshot> FetchSubscriptionAsync(CodexAuthContext context, CancellationToken cancellationToken)
    {
        var url = new Uri($"https://chatgpt.com/backend-api/subscriptions?account_id={Uri.EscapeDataString(context.ChatgptAccountId)}");
        using var request = MakeAuthorizedRequest(url, context);
        using var response = await _httpClient.SendAsync(request, cancellationToken);
        var body = await response.Content.ReadAsStringAsync(cancellationToken);

        if (!response.IsSuccessStatusCode)
        {
            throw new InvalidOperationException($"请求订阅失败：HTTP {(int)response.StatusCode} {TrimBody(body)}");
        }

        var payload = JsonSerializer.Deserialize<CodexSubscriptionResponse>(body, JsonOptions)
            ?? throw new InvalidOperationException("订阅接口返回为空。");
        return ToSubscriptionSnapshot(payload);
    }

    private static HttpRequestMessage MakeAuthorizedRequest(Uri uri, CodexAuthContext context)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, uri);
        request.Headers.TryAddWithoutValidation("Accept", "*/*");
        request.Headers.TryAddWithoutValidation("Authorization", $"Bearer {context.AccessToken}");
        request.Headers.TryAddWithoutValidation("ChatGPT-Account-Id", context.ChatgptAccountId);
        request.Headers.TryAddWithoutValidation("User-Agent", BrowserUserAgent);
        return request;
    }

    private static AccountUsageSnapshot ToUsageSnapshot(CodexUsageResponse response)
    {
        var windows = new List<UsageWindowPresentation>();
        if (response.RateLimit?.PrimaryWindow is { } primary)
        {
            windows.Add(ToWindow("primary", "5 小时额度", primary));
        }

        if (response.RateLimit?.SecondaryWindow is { } secondary)
        {
            windows.Add(ToWindow("secondary", "每周额度", secondary));
        }

        return new AccountUsageSnapshot(
            response.Email ?? "unknown",
            (response.PlanType ?? "UNKNOWN").ToUpperInvariant(),
            response.RateLimit?.Allowed ?? false,
            response.RateLimit?.LimitReached ?? false,
            DateTimeOffset.Now,
            windows);
    }

    private static UsageWindowPresentation ToWindow(string id, string title, CodexRateLimitWindow window)
    {
        var remainingPercent = Math.Max(0, 100 - window.UsedPercent);
        return new UsageWindowPresentation(
            id,
            title,
            remainingPercent,
            window.UsedPercent,
            DateTimeOffset.FromUnixTimeSeconds(window.ResetAt).ToLocalTime());
    }

    private static AccountSubscriptionSnapshot ToSubscriptionSnapshot(CodexSubscriptionResponse response)
    {
        DateTimeOffset? activeUntil = null;
        if (!string.IsNullOrWhiteSpace(response.ActiveUntil) &&
            DateTimeOffset.TryParse(
                response.ActiveUntil,
                CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal,
                out var parsed))
        {
            activeUntil = parsed.ToLocalTime();
        }

        return new AccountSubscriptionSnapshot(
            (response.PlanType ?? "UNKNOWN").ToUpperInvariant(),
            activeUntil,
            response.BillingPeriod ?? "unknown",
            response.WillRenew ?? false,
            DateTimeOffset.Now);
    }

    private static string TrimBody(string body)
    {
        if (string.IsNullOrWhiteSpace(body))
        {
            return "";
        }

        return body.Trim().Length > 220 ? body.Trim()[..220] + "..." : body.Trim();
    }
}
