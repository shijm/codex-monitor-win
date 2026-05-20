using System.IO;
using System.Text;
using System.Text.Json;
using CodexMonitorWin.Models;

namespace CodexMonitorWin.Services;

public sealed class CodexAuthStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        WriteIndented = true
    };

    public DirectoryInfo ResolveCodexHome()
    {
        var overridePath = Environment.GetEnvironmentVariable("CODEX_HOME");
        if (!string.IsNullOrWhiteSpace(overridePath))
        {
            return new DirectoryInfo(Environment.ExpandEnvironmentVariables(overridePath.Trim()));
        }

        var userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        return new DirectoryInfo(Path.Combine(userProfile, ".codex"));
    }

    public DirectoryInfo AccountsDirectory => new(Path.Combine(ResolveCodexHome().FullName, "accounts"));
    public FileInfo ActiveAuthFile => new(Path.Combine(ResolveCodexHome().FullName, "auth.json"));
    public FileInfo RegistryFile => new(Path.Combine(AccountsDirectory.FullName, "registry.json"));
    public FileInfo SubscriptionCacheFile => new(Path.Combine(AccountsDirectory.FullName, "subscriptions.json"));

    public CodexRegistryDocument LoadRegistry()
    {
        var file = RegistryFile;
        if (!file.Exists)
        {
            return CodexRegistryDocument.Empty;
        }

        using var stream = file.OpenRead();
        return JsonSerializer.Deserialize<CodexRegistryDocument>(stream, JsonOptions) ?? CodexRegistryDocument.Empty;
    }

    public void SaveRegistry(CodexRegistryDocument registry)
    {
        AccountsDirectory.Create();
        registry.SchemaVersion = 3;
        var bytes = JsonSerializer.SerializeToUtf8Bytes(registry, JsonOptions);
        BackupIfChanged(RegistryFile, bytes, "registry.json");
        File.WriteAllBytes(RegistryFile.FullName, bytes);
    }

    public CodexSubscriptionCacheDocument LoadSubscriptionCache()
    {
        var file = SubscriptionCacheFile;
        if (!file.Exists)
        {
            return CodexSubscriptionCacheDocument.Empty;
        }

        using var stream = file.OpenRead();
        return JsonSerializer.Deserialize<CodexSubscriptionCacheDocument>(stream, JsonOptions)
            ?? CodexSubscriptionCacheDocument.Empty;
    }

    public void SaveSubscriptionCache(CodexSubscriptionCacheDocument cache)
    {
        AccountsDirectory.Create();
        cache.SchemaVersion = 1;
        var bytes = JsonSerializer.SerializeToUtf8Bytes(cache, JsonOptions);
        BackupIfChanged(SubscriptionCacheFile, bytes, "subscriptions.json");
        File.WriteAllBytes(SubscriptionCacheFile.FullName, bytes);
    }

    public byte[]? ActiveAuthFingerprint()
    {
        var file = ActiveAuthFile;
        return file.Exists ? File.ReadAllBytes(file.FullName) : null;
    }

    public CodexAuthContext? LoadActiveAuthContext()
    {
        var file = ActiveAuthFile;
        return file.Exists ? DecodeAuthContext(file) : null;
    }

    public CodexAuthContext LoadSnapshotAuthContext(string accountKey)
    {
        return DecodeAuthContext(AccountSnapshotFile(accountKey));
    }

    public CodexRegistryDocument SynchronizeActiveAuthIntoRegistry()
    {
        AccountsDirectory.Create();
        var context = LoadActiveAuthContext();
        if (context is null)
        {
            return LoadRegistry();
        }

        var registry = LoadRegistry();
        var nowSeconds = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        var nowMilliseconds = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        var existing = registry.Accounts.FirstOrDefault(account => account.AccountKey == context.RecordKey);

        if (existing is null)
        {
            registry.Accounts.Add(new CodexRegistryAccount
            {
                AccountKey = context.RecordKey,
                ChatgptAccountId = context.ChatgptAccountId,
                ChatgptUserId = context.ChatgptUserId,
                Email = context.Email,
                Alias = "",
                AccountName = null,
                Plan = context.Plan,
                AuthMode = context.AuthMode,
                CreatedAt = nowSeconds,
                LastUsedAt = nowSeconds
            });
        }
        else
        {
            existing.ChatgptAccountId = context.ChatgptAccountId;
            existing.ChatgptUserId = context.ChatgptUserId;
            existing.Email = context.Email;
            existing.Plan = context.Plan ?? existing.Plan;
            existing.AuthMode = context.AuthMode;
            existing.LastUsedAt = nowSeconds;
        }

        if (registry.ActiveAccountKey != context.RecordKey || registry.ActiveAccountActivatedAtMs is null)
        {
            registry.ActiveAccountActivatedAtMs = nowMilliseconds;
        }

        registry.ActiveAccountKey = context.RecordKey;
        CopyFileIfDifferent(ActiveAuthFile, AccountSnapshotFile(context.RecordKey));
        SaveRegistry(registry);
        return registry;
    }

    public CodexRegistryDocument SwitchToAccount(string accountKey)
    {
        var registry = LoadRegistry();
        if (!registry.Accounts.Any(account => account.AccountKey == accountKey))
        {
            throw new InvalidOperationException($"没有找到待切换账号：{accountKey}");
        }

        var snapshot = AccountSnapshotFile(accountKey);
        if (!snapshot.Exists)
        {
            throw new FileNotFoundException($"账号快照文件不存在：{snapshot.Name}", snapshot.FullName);
        }

        ResolveCodexHome().Create();
        BackupAuthIfNeeded(snapshot);
        CopyFileIfDifferent(snapshot, ActiveAuthFile, forceWhenDestinationMissing: true);

        registry.ActiveAccountKey = accountKey;
        registry.ActiveAccountActivatedAtMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        var target = registry.Accounts.First(account => account.AccountKey == accountKey);
        target.LastUsedAt = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        SaveRegistry(registry);
        return registry;
    }

    public CodexRegistryDocument DeleteAccount(string accountKey)
    {
        var registry = LoadRegistry();
        var removed = registry.Accounts.FirstOrDefault(account => account.AccountKey == accountKey);
        if (removed is null)
        {
            return registry;
        }

        registry.Accounts.Remove(removed);
        var snapshot = AccountSnapshotFile(accountKey);
        if (snapshot.Exists)
        {
            snapshot.Delete();
        }

        if (registry.ActiveAccountKey == accountKey)
        {
            var replacement = registry.Accounts.FirstOrDefault();
            if (replacement is null)
            {
                registry.ActiveAccountKey = null;
                registry.ActiveAccountActivatedAtMs = null;
                if (ActiveAuthFile.Exists)
                {
                    ActiveAuthFile.Delete();
                }
            }
            else
            {
                registry.ActiveAccountKey = replacement.AccountKey;
                registry.ActiveAccountActivatedAtMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
                CopyFileIfDifferent(AccountSnapshotFile(replacement.AccountKey), ActiveAuthFile, forceWhenDestinationMissing: true);
            }
        }

        var cache = LoadSubscriptionCache();
        if (cache.Accounts.Remove(accountKey))
        {
            SaveSubscriptionCache(cache);
        }

        SaveRegistry(registry);
        return registry;
    }

    public CodexRegistryDocument UpdateStoredUsage(string accountKey, AccountUsageSnapshot snapshot)
    {
        var registry = LoadRegistry();
        var account = registry.Accounts.FirstOrDefault(item => item.AccountKey == accountKey)
            ?? throw new InvalidOperationException($"没有找到待更新用量的账号：{accountKey}");

        account.Email = snapshot.Email.ToLowerInvariant();
        account.Plan = snapshot.PlanType.ToLowerInvariant();
        account.LastUsage = ToStoredUsage(snapshot);
        account.LastUsageAt = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        SaveRegistry(registry);
        return registry;
    }

    public void UpdateStoredSubscription(string accountKey, AccountSubscriptionSnapshot snapshot)
    {
        var cache = LoadSubscriptionCache();
        cache.Accounts[accountKey] = new CodexStoredSubscriptionSnapshot
        {
            PlanType = snapshot.PlanType,
            ActiveUntil = snapshot.ActiveUntil?.ToUnixTimeSeconds(),
            BillingPeriod = snapshot.BillingPeriod,
            WillRenew = snapshot.WillRenew,
            FetchedAt = snapshot.FetchedAt.ToUnixTimeSeconds()
        };
        SaveSubscriptionCache(cache);
    }

    public FileInfo AccountSnapshotFile(string accountKey)
    {
        return new FileInfo(Path.Combine(AccountsDirectory.FullName, $"{SafeAccountFileKey(accountKey)}.auth.json"));
    }

    private CodexAuthContext DecodeAuthContext(FileInfo file)
    {
        using var stream = file.OpenRead();
        var document = JsonSerializer.Deserialize<CodexStoredAuthDocument>(stream, JsonOptions)
            ?? throw new InvalidOperationException("auth.json 不是有效 JSON。");

        if (!string.IsNullOrWhiteSpace(document.OpenAiApiKey))
        {
            throw new InvalidOperationException("当前 auth.json 是 API Key 模式，暂不支持接入 GUI 用量面板。");
        }

        var tokens = document.Tokens ?? throw new InvalidOperationException("auth.json 缺少 tokens 字段。");
        var idToken = Require(tokens.IdToken, "auth.json 缺少 id_token。");
        var accessToken = Require(tokens.AccessToken, "auth.json 缺少 access_token。");
        var accountId = Require(tokens.AccountId, "auth.json 缺少 account_id。");
        var payload = DecodeJwtPayload(idToken);

        var email = Require(GetString(payload, "email")?.ToLowerInvariant(), "JWT 缺少 email。");
        var authObject = GetObject(payload, "https://api.openai.com/auth")
            ?? throw new InvalidOperationException("JWT 缺少 OpenAI auth claims。");
        var jwtAccountId = Require(GetString(authObject, "chatgpt_account_id"), "JWT 缺少 chatgpt_account_id。");

        if (!string.Equals(jwtAccountId, accountId, StringComparison.Ordinal))
        {
            throw new InvalidOperationException("auth.json 的 account_id 与 JWT 中的 chatgpt_account_id 不一致。");
        }

        var userId = Require(
            GetString(authObject, "chatgpt_user_id") ?? GetString(authObject, "user_id"),
            "JWT 缺少 chatgpt_user_id。");
        var plan = GetString(authObject, "chatgpt_plan_type");
        var recordKey = $"{userId}::{accountId}";

        return new CodexAuthContext(
            email,
            accountId,
            userId,
            recordKey,
            accessToken,
            tokens.RefreshToken?.Trim(),
            document.LastRefresh?.Trim(),
            plan?.Trim().ToLowerInvariant(),
            "chatgpt");
    }

    private static Dictionary<string, JsonElement> DecodeJwtPayload(string jwt)
    {
        var parts = jwt.Split('.');
        if (parts.Length < 2)
        {
            throw new InvalidOperationException("JWT 结构不合法。");
        }

        var base64 = parts[1].Replace('-', '+').Replace('_', '/');
        var padding = base64.Length % 4;
        if (padding > 0)
        {
            base64 += new string('=', 4 - padding);
        }

        var bytes = Convert.FromBase64String(base64);
        return JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(bytes)
            ?? throw new InvalidOperationException("JWT payload 不是 JSON 对象。");
    }

    private static string? GetString(Dictionary<string, JsonElement> payload, string key)
    {
        return payload.TryGetValue(key, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()?.Trim()
            : null;
    }

    private static Dictionary<string, JsonElement>? GetObject(Dictionary<string, JsonElement> payload, string key)
    {
        if (!payload.TryGetValue(key, out var value) || value.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        return JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(value.GetRawText());
    }

    private static string Require(string? value, string message)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new InvalidOperationException(message);
        }

        return value.Trim();
    }

    private static CodexStoredUsageSnapshot ToStoredUsage(AccountUsageSnapshot snapshot)
    {
        var primary = snapshot.Windows.FirstOrDefault(window => window.Id == "primary");
        var secondary = snapshot.Windows.FirstOrDefault(window => window.Id == "secondary");

        return new CodexStoredUsageSnapshot
        {
            PlanType = snapshot.PlanType.ToLowerInvariant(),
            Primary = primary is null ? null : new CodexStoredUsageWindow
            {
                UsedPercent = primary.UsedPercent,
                WindowMinutes = 300,
                ResetsAt = primary.ResetAt.ToUnixTimeSeconds()
            },
            Secondary = secondary is null ? null : new CodexStoredUsageWindow
            {
                UsedPercent = secondary.UsedPercent,
                WindowMinutes = 10080,
                ResetsAt = secondary.ResetAt.ToUnixTimeSeconds()
            }
        };
    }

    private static string SafeAccountFileKey(string accountKey)
    {
        if (accountKey.Length > 0 &&
            accountKey is not "." and not ".." &&
            accountKey.All(ch => char.IsAsciiLetterOrDigit(ch) || ch is '-' or '_' or '.'))
        {
            return accountKey;
        }

        return Convert.ToBase64String(Encoding.UTF8.GetBytes(accountKey))
            .Replace('+', '-')
            .Replace('/', '_')
            .TrimEnd('=');
    }

    private void BackupAuthIfNeeded(FileInfo newAuthFile)
    {
        if (!ActiveAuthFile.Exists)
        {
            return;
        }

        BackupIfChanged(ActiveAuthFile, File.ReadAllBytes(newAuthFile.FullName), "auth.json");
    }

    private void BackupIfChanged(FileInfo currentFile, byte[] newContents, string backupBaseName)
    {
        if (!currentFile.Exists)
        {
            return;
        }

        var currentContents = File.ReadAllBytes(currentFile.FullName);
        if (currentContents.SequenceEqual(newContents))
        {
            return;
        }

        AccountsDirectory.Create();
        var backupPath = MakeBackupPath(backupBaseName);
        File.Copy(currentFile.FullName, backupPath);
        PruneBackups(backupBaseName, 5);
    }

    private string MakeBackupPath(string backupBaseName)
    {
        var stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss");
        var basePath = Path.Combine(AccountsDirectory.FullName, $"{backupBaseName}.bak.{stamp}");
        var candidate = basePath;
        var index = 1;
        while (File.Exists(candidate))
        {
            candidate = $"{basePath}.{index++}";
        }

        return candidate;
    }

    private void PruneBackups(string backupBaseName, int maxCount)
    {
        var backups = AccountsDirectory.Exists
            ? AccountsDirectory.GetFiles($"{backupBaseName}.bak.*").OrderByDescending(file => file.LastWriteTimeUtc).ToList()
            : [];

        foreach (var stale in backups.Skip(maxCount))
        {
            try
            {
                stale.Delete();
            }
            catch
            {
                // Best effort cleanup.
            }
        }
    }

    private static void CopyFileIfDifferent(FileInfo source, FileInfo destination, bool forceWhenDestinationMissing = false)
    {
        var sourceBytes = File.ReadAllBytes(source.FullName);
        if (destination.Exists)
        {
            var destinationBytes = File.ReadAllBytes(destination.FullName);
            if (sourceBytes.SequenceEqual(destinationBytes))
            {
                return;
            }
        }
        else if (!forceWhenDestinationMissing)
        {
            destination.Directory?.Create();
        }

        destination.Directory?.Create();
        File.WriteAllBytes(destination.FullName, sourceBytes);
    }
}
