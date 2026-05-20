using System.Text.Json;
using System.Text.Json.Serialization;

namespace CodexMonitorWin.Models;

public sealed class CodexRegistryDocument
{
    [JsonPropertyName("schema_version")]
    public int SchemaVersion { get; set; } = 3;

    [JsonPropertyName("active_account_key")]
    public string? ActiveAccountKey { get; set; }

    [JsonPropertyName("active_account_activated_at_ms")]
    public long? ActiveAccountActivatedAtMs { get; set; }

    [JsonPropertyName("auto_switch")]
    public CodexAutoSwitchConfig AutoSwitch { get; set; } = new();

    [JsonPropertyName("api")]
    public CodexApiConfig Api { get; set; } = new();

    [JsonPropertyName("accounts")]
    public List<CodexRegistryAccount> Accounts { get; set; } = [];

    [JsonExtensionData]
    public Dictionary<string, JsonElement>? ExtensionData { get; set; }

    public static CodexRegistryDocument Empty => new();
}

public sealed class CodexAutoSwitchConfig
{
    [JsonPropertyName("enabled")]
    public bool Enabled { get; set; }

    [JsonPropertyName("threshold_5h_percent")]
    public int Threshold5hPercent { get; set; } = 10;

    [JsonPropertyName("threshold_weekly_percent")]
    public int ThresholdWeeklyPercent { get; set; } = 5;

    [JsonExtensionData]
    public Dictionary<string, JsonElement>? ExtensionData { get; set; }
}

public sealed class CodexApiConfig
{
    [JsonPropertyName("usage")]
    public bool Usage { get; set; } = true;

    [JsonPropertyName("account")]
    public bool Account { get; set; } = true;

    [JsonExtensionData]
    public Dictionary<string, JsonElement>? ExtensionData { get; set; }
}

public sealed class CodexRegistryAccount
{
    [JsonPropertyName("account_key")]
    public string AccountKey { get; set; } = "";

    [JsonPropertyName("chatgpt_account_id")]
    public string ChatgptAccountId { get; set; } = "";

    [JsonPropertyName("chatgpt_user_id")]
    public string ChatgptUserId { get; set; } = "";

    [JsonPropertyName("email")]
    public string Email { get; set; } = "";

    [JsonPropertyName("alias")]
    public string Alias { get; set; } = "";

    [JsonPropertyName("account_name")]
    public string? AccountName { get; set; }

    [JsonPropertyName("plan")]
    public string? Plan { get; set; }

    [JsonPropertyName("auth_mode")]
    public string? AuthMode { get; set; }

    [JsonPropertyName("created_at")]
    public long CreatedAt { get; set; }

    [JsonPropertyName("last_used_at")]
    public long? LastUsedAt { get; set; }

    [JsonPropertyName("last_usage")]
    public CodexStoredUsageSnapshot? LastUsage { get; set; }

    [JsonPropertyName("last_usage_at")]
    public long? LastUsageAt { get; set; }

    [JsonPropertyName("last_local_rollout")]
    public JsonElement? LastLocalRollout { get; set; }

    [JsonExtensionData]
    public Dictionary<string, JsonElement>? ExtensionData { get; set; }

    [JsonIgnore]
    public string DisplayName
    {
        get
        {
            if (!string.IsNullOrWhiteSpace(Alias))
            {
                return Alias.Trim();
            }

            if (!string.IsNullOrWhiteSpace(AccountName))
            {
                return AccountName.Trim();
            }

            return Email;
        }
    }

    [JsonIgnore]
    public string? SecondaryIdentityText =>
        !string.Equals(DisplayName.Trim(), Email.Trim(), StringComparison.OrdinalIgnoreCase) ? Email : null;

    [JsonIgnore]
    public string? ResolvedPlan => LastUsage?.PlanType ?? Plan;
}

public sealed class CodexStoredUsageSnapshot
{
    [JsonPropertyName("primary")]
    public CodexStoredUsageWindow? Primary { get; set; }

    [JsonPropertyName("secondary")]
    public CodexStoredUsageWindow? Secondary { get; set; }

    [JsonPropertyName("credits")]
    public JsonElement? Credits { get; set; }

    [JsonPropertyName("plan_type")]
    public string? PlanType { get; set; }
}

public sealed class CodexStoredUsageWindow
{
    [JsonPropertyName("used_percent")]
    public double UsedPercent { get; set; }

    [JsonPropertyName("window_minutes")]
    public int? WindowMinutes { get; set; }

    [JsonPropertyName("resets_at")]
    public long? ResetsAt { get; set; }
}

public sealed class CodexStoredAuthDocument
{
    [JsonPropertyName("auth_mode")]
    public string? AuthMode { get; set; }

    [JsonPropertyName("OPENAI_API_KEY")]
    public string? OpenAiApiKey { get; set; }

    [JsonPropertyName("tokens")]
    public CodexStoredAuthTokens? Tokens { get; set; }

    [JsonPropertyName("last_refresh")]
    public string? LastRefresh { get; set; }
}

public sealed class CodexStoredAuthTokens
{
    [JsonPropertyName("id_token")]
    public string? IdToken { get; set; }

    [JsonPropertyName("access_token")]
    public string? AccessToken { get; set; }

    [JsonPropertyName("refresh_token")]
    public string? RefreshToken { get; set; }

    [JsonPropertyName("account_id")]
    public string? AccountId { get; set; }
}

public sealed record CodexAuthContext(
    string Email,
    string ChatgptAccountId,
    string ChatgptUserId,
    string RecordKey,
    string AccessToken,
    string? RefreshToken,
    string? LastRefresh,
    string? Plan,
    string AuthMode);

public sealed class CodexUsageResponse
{
    [JsonPropertyName("email")]
    public string? Email { get; set; }

    [JsonPropertyName("plan_type")]
    public string? PlanType { get; set; }

    [JsonPropertyName("rate_limit")]
    public CodexRateLimit? RateLimit { get; set; }
}

public sealed class CodexRateLimit
{
    [JsonPropertyName("allowed")]
    public bool Allowed { get; set; }

    [JsonPropertyName("limit_reached")]
    public bool LimitReached { get; set; }

    [JsonPropertyName("primary_window")]
    public CodexRateLimitWindow? PrimaryWindow { get; set; }

    [JsonPropertyName("secondary_window")]
    public CodexRateLimitWindow? SecondaryWindow { get; set; }
}

public sealed class CodexRateLimitWindow
{
    [JsonPropertyName("used_percent")]
    public int UsedPercent { get; set; }

    [JsonPropertyName("limit_window_seconds")]
    public int LimitWindowSeconds { get; set; }

    [JsonPropertyName("reset_after_seconds")]
    public int ResetAfterSeconds { get; set; }

    [JsonPropertyName("reset_at")]
    public long ResetAt { get; set; }
}

public sealed class CodexSubscriptionResponse
{
    [JsonPropertyName("plan_type")]
    public string? PlanType { get; set; }

    [JsonPropertyName("active_until")]
    public string? ActiveUntil { get; set; }

    [JsonPropertyName("billing_period")]
    public string? BillingPeriod { get; set; }

    [JsonPropertyName("will_renew")]
    public bool? WillRenew { get; set; }
}

public sealed class CodexSubscriptionCacheDocument
{
    [JsonPropertyName("schema_version")]
    public int SchemaVersion { get; set; } = 1;

    [JsonPropertyName("accounts")]
    public Dictionary<string, CodexStoredSubscriptionSnapshot> Accounts { get; set; } = [];

    public static CodexSubscriptionCacheDocument Empty => new();
}

public sealed class CodexStoredSubscriptionSnapshot
{
    [JsonPropertyName("plan_type")]
    public string PlanType { get; set; } = "UNKNOWN";

    [JsonPropertyName("active_until")]
    public long? ActiveUntil { get; set; }

    [JsonPropertyName("billing_period")]
    public string BillingPeriod { get; set; } = "unknown";

    [JsonPropertyName("will_renew")]
    public bool WillRenew { get; set; }

    [JsonPropertyName("fetched_at")]
    public long FetchedAt { get; set; }
}

public sealed record UsageWindowPresentation(
    string Id,
    string Title,
    int RemainingPercent,
    int UsedPercent,
    DateTimeOffset ResetAt);

public sealed record AccountUsageSnapshot(
    string Email,
    string PlanType,
    bool Allowed,
    bool LimitReached,
    DateTimeOffset FetchedAt,
    IReadOnlyList<UsageWindowPresentation> Windows)
{
    public int SummaryRemainingPercent => Windows.Count == 0 ? 0 : Windows.Min(window => window.RemainingPercent);

    public bool IsAvailableForDisplay =>
        Windows.Count == 0 ? Allowed && !LimitReached : Windows.All(window => window.RemainingPercent > 0);
}

public sealed record AccountSubscriptionSnapshot(
    string PlanType,
    DateTimeOffset? ActiveUntil,
    string BillingPeriod,
    bool WillRenew,
    DateTimeOffset FetchedAt);

public sealed class AccountRuntimeState
{
    public bool IsRefreshing { get; set; }
    public DateTimeOffset? LastUpdatedAt { get; set; }
    public AccountUsageSnapshot? Snapshot { get; set; }
    public AccountSubscriptionSnapshot? SubscriptionSnapshot { get; set; }
    public string? ErrorMessage { get; set; }
}

public enum AccountVisibilityFilter
{
    AllAccounts,
    AvailableAccounts
}

public enum AccountPlanFilter
{
    Pro,
    Plus,
    Free
}
