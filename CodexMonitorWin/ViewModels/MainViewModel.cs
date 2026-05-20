using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Input;
using CodexMonitorWin.Models;
using CodexMonitorWin.Services;

namespace CodexMonitorWin.ViewModels;

public sealed class MainViewModel : ObservableObject, IDisposable
{
    private readonly CodexAuthStore _authStore = new();
    private readonly CodexUsageApiClient _apiClient = new();
    private readonly CodexLoginService _loginService = new();
    private readonly Dictionary<string, AccountRuntimeState> _runtimeStates = [];
    private readonly HashSet<string> _refreshingAccountKeys = [];
    private readonly CancellationTokenSource _shutdown = new();
    private AccountVisibilityFilter _visibilityFilter = AccountVisibilityFilter.AllAccounts;
    private bool _showPro = true;
    private bool _showPlus = true;
    private bool _showFree = true;
    private bool _isLaunchingLogin;
    private string _summaryText = "正在读取 Codex 账号";
    private string _codexHomePath = "";
    private byte[]? _loginBaselineFingerprint;

    public MainViewModel()
    {
        RefreshAllCommand = new AsyncRelayCommand(RefreshAllAccountsAsync);
        ToggleLoginCommand = new RelayCommand(() => _ = ToggleLoginAsync());
        ExitCommand = new RelayCommand(() => System.Windows.Application.Current.Shutdown());
        ReloadFromDisk();
        _ = RefreshAllAccountsAsync();
        _ = RunRefreshLoopAsync(_shutdown.Token);
    }

    public ObservableCollection<AccountCardViewModel> Accounts { get; } = [];
    public ObservableCollection<AccountCardViewModel> DisplayedAccounts { get; } = [];
    public ICommand RefreshAllCommand { get; }
    public ICommand ToggleLoginCommand { get; }
    public ICommand ExitCommand { get; }

    public IReadOnlyList<AccountVisibilityFilter> VisibilityFilters { get; } =
        [AccountVisibilityFilter.AllAccounts, AccountVisibilityFilter.AvailableAccounts];

    public AccountVisibilityFilter VisibilityFilter
    {
        get => _visibilityFilter;
        set
        {
            if (SetProperty(ref _visibilityFilter, value))
            {
                RebuildDisplayedAccounts();
            }
        }
    }

    public bool ShowPro
    {
        get => _showPro;
        set
        {
            if (SetProperty(ref _showPro, value))
            {
                RebuildDisplayedAccounts();
            }
        }
    }

    public bool ShowPlus
    {
        get => _showPlus;
        set
        {
            if (SetProperty(ref _showPlus, value))
            {
                RebuildDisplayedAccounts();
            }
        }
    }

    public bool ShowFree
    {
        get => _showFree;
        set
        {
            if (SetProperty(ref _showFree, value))
            {
                RebuildDisplayedAccounts();
            }
        }
    }

    public bool IsLaunchingLogin
    {
        get => _isLaunchingLogin;
        private set
        {
            if (SetProperty(ref _isLaunchingLogin, value))
            {
                OnPropertyChanged(nameof(LoginButtonText));
            }
        }
    }

    public string LoginButtonText => IsLaunchingLogin ? "取消登录" : "添加账号";

    public string SummaryText
    {
        get => _summaryText;
        private set => SetProperty(ref _summaryText, value);
    }

    public string CodexHomePath
    {
        get => _codexHomePath;
        private set => SetProperty(ref _codexHomePath, value);
    }

    public bool IsEmpty => Accounts.Count == 0;
    public bool IsDisplayedEmpty => DisplayedAccounts.Count == 0;

    public async Task RefreshAllAccountsAsync()
    {
        ReloadFromDisk();
        var accountKeys = Accounts.Select(account => account.AccountKey).ToList();
        foreach (var accountKey in accountKeys)
        {
            await RefreshAccountAsync(accountKey);
        }
    }

    public async Task RefreshAccountAsync(string accountKey)
    {
        if (!_refreshingAccountKeys.Add(accountKey))
        {
            return;
        }

        try
        {
            var state = GetState(accountKey);
            state.IsRefreshing = true;
            state.ErrorMessage = null;
            RebuildAccountsFromRegistry(_lastRegistry ?? _authStore.LoadRegistry());

            if (_lastRegistry?.ActiveAccountKey == accountKey)
            {
                TrySynchronizeActiveAuth();
            }

            var context = _authStore.LoadSnapshotAuthContext(accountKey);
            var usage = await _apiClient.FetchUsageAsync(context, _shutdown.Token);
            var subscription = await RefreshSubscriptionIfNeededAsync(accountKey, context, state);

            state.IsRefreshing = false;
            state.LastUpdatedAt = usage.FetchedAt;
            state.Snapshot = usage;
            state.SubscriptionSnapshot = subscription;
            state.ErrorMessage = null;

            _lastRegistry = _authStore.UpdateStoredUsage(accountKey, usage);
            RebuildAccountsFromRegistry(_lastRegistry);
        }
        catch (Exception ex)
        {
            var state = GetState(accountKey);
            state.IsRefreshing = false;
            state.ErrorMessage = ex.Message;
            RebuildAccountsFromRegistry(_lastRegistry ?? _authStore.LoadRegistry());
        }
        finally
        {
            _refreshingAccountKeys.Remove(accountKey);
        }
    }

    public async Task SwitchAccountAsync(string accountKey)
    {
        try
        {
            _lastRegistry = _authStore.SwitchToAccount(accountKey);
            RebuildAccountsFromRegistry(_lastRegistry);
            await PromptRestartCodexAfterSwitchAsync(accountKey);
            await RefreshAccountAsync(accountKey);
        }
        catch (Exception ex)
        {
            System.Windows.MessageBox.Show(ex.Message, "切换账号失败", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    public Task DeleteAccountAsync(string accountKey)
    {
        var account = Accounts.FirstOrDefault(item => item.AccountKey == accountKey);
        var title = account?.DisplayName ?? accountKey;
        var result = System.Windows.MessageBox.Show(
            $"确定要删除这个账号吗？\n\n{title}\n\n删除后会移除这个账号的 registry 记录和 auth 快照，此操作无法撤销。",
            "确认删除账号",
            MessageBoxButton.YesNo,
            MessageBoxImage.Warning);

        if (result != MessageBoxResult.Yes)
        {
            return Task.CompletedTask;
        }

        try
        {
            _lastRegistry = _authStore.DeleteAccount(accountKey);
            _runtimeStates.Remove(accountKey);
            RebuildAccountsFromRegistry(_lastRegistry);
        }
        catch (Exception ex)
        {
            System.Windows.MessageBox.Show(ex.Message, "删除账号失败", MessageBoxButton.OK, MessageBoxImage.Warning);
        }

        return Task.CompletedTask;
    }

    public async Task ToggleLoginAsync()
    {
        if (IsLaunchingLogin)
        {
            _loginService.Cancel();
            IsLaunchingLogin = false;
            return;
        }

        try
        {
            _loginBaselineFingerprint = _authStore.ActiveAuthFingerprint();
            _loginService.StartLogin(_authStore.ResolveCodexHome(), OpenUri);
            IsLaunchingLogin = true;
            await WatchLoginAsync(_shutdown.Token);
        }
        catch (Exception ex)
        {
            IsLaunchingLogin = false;
            System.Windows.MessageBox.Show(
                $"{ex.Message}\n\n请确认官方 Codex CLI 已安装，并且可在命令行执行 codex login。",
                "启动登录失败",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
        }
    }

    public void ReloadFromDisk()
    {
        CodexHomePath = _authStore.ResolveCodexHome().FullName;
        TrySynchronizeActiveAuth();
        RebuildAccountsFromRegistry(_lastRegistry ?? _authStore.LoadRegistry());
    }

    public void Dispose()
    {
        _shutdown.Cancel();
        _loginService.Cancel();
        _shutdown.Dispose();
    }

    private CodexRegistryDocument? _lastRegistry;

    private void TrySynchronizeActiveAuth()
    {
        try
        {
            _lastRegistry = _authStore.SynchronizeActiveAuthIntoRegistry();
        }
        catch
        {
            _lastRegistry = _authStore.LoadRegistry();
        }
    }

    private void RebuildAccountsFromRegistry(CodexRegistryDocument registry)
    {
        _lastRegistry = registry;
        var cache = SafeLoadSubscriptionCache();
        var orderedAccounts = registry.Accounts
            .OrderByDescending(account => account.AccountKey == registry.ActiveAccountKey)
            .ThenBy(account => account.Email, StringComparer.OrdinalIgnoreCase)
            .ToList();

        foreach (var account in orderedAccounts)
        {
            var state = GetState(account.AccountKey);
            RestoreStoredSnapshots(account, state, cache);
            var existing = Accounts.FirstOrDefault(item => item.AccountKey == account.AccountKey);
            if (existing is null)
            {
                Accounts.Add(new AccountCardViewModel(
                    account,
                    state,
                    account.AccountKey == registry.ActiveAccountKey,
                    RefreshAccountAsync,
                    SwitchAccountAsync,
                    DeleteAccountAsync));
            }
            else
            {
                existing.Update(account, state, account.AccountKey == registry.ActiveAccountKey);
            }
        }

        foreach (var stale in Accounts.Where(item => orderedAccounts.All(account => account.AccountKey != item.AccountKey)).ToList())
        {
            Accounts.Remove(stale);
        }

        RebuildDisplayedAccounts();
        RebuildSummary(registry);
        OnPropertyChanged(nameof(IsEmpty));
    }

    private void RestoreStoredSnapshots(
        CodexRegistryAccount account,
        AccountRuntimeState state,
        CodexSubscriptionCacheDocument cache)
    {
        if (account.LastUsage is not null && state.Snapshot is null)
        {
            state.Snapshot = FromStoredUsage(account);
            state.LastUpdatedAt = account.LastUsageAt is null
                ? DateTimeOffset.FromUnixTimeSeconds(account.CreatedAt).ToLocalTime()
                : DateTimeOffset.FromUnixTimeSeconds(account.LastUsageAt.Value).ToLocalTime();
        }

        if (cache.Accounts.TryGetValue(account.AccountKey, out var storedSubscription) &&
            state.SubscriptionSnapshot is null)
        {
            state.SubscriptionSnapshot = new AccountSubscriptionSnapshot(
                storedSubscription.PlanType,
                storedSubscription.ActiveUntil is null
                    ? null
                    : DateTimeOffset.FromUnixTimeSeconds(storedSubscription.ActiveUntil.Value).ToLocalTime(),
                storedSubscription.BillingPeriod,
                storedSubscription.WillRenew,
                DateTimeOffset.FromUnixTimeSeconds(storedSubscription.FetchedAt).ToLocalTime());
        }
    }

    private static AccountUsageSnapshot FromStoredUsage(CodexRegistryAccount account)
    {
        var usage = account.LastUsage!;
        var windows = new List<UsageWindowPresentation>();
        if (usage.Primary?.ResetsAt is not null)
        {
            windows.Add(new UsageWindowPresentation(
                "primary",
                "5 小时额度",
                Math.Max(0, (int)Math.Round(100 - usage.Primary.UsedPercent)),
                (int)Math.Round(usage.Primary.UsedPercent),
                DateTimeOffset.FromUnixTimeSeconds(usage.Primary.ResetsAt.Value).ToLocalTime()));
        }

        if (usage.Secondary?.ResetsAt is not null)
        {
            windows.Add(new UsageWindowPresentation(
                "secondary",
                "每周额度",
                Math.Max(0, (int)Math.Round(100 - usage.Secondary.UsedPercent)),
                (int)Math.Round(usage.Secondary.UsedPercent),
                DateTimeOffset.FromUnixTimeSeconds(usage.Secondary.ResetsAt.Value).ToLocalTime()));
        }

        var allowed = windows.Count == 0 || windows.Any(window => window.RemainingPercent > 0);
        return new AccountUsageSnapshot(
            account.Email,
            (usage.PlanType ?? account.ResolvedPlan ?? "UNKNOWN").ToUpperInvariant(),
            allowed,
            !allowed,
            DateTimeOffset.Now,
            windows);
    }

    private async Task<AccountSubscriptionSnapshot?> RefreshSubscriptionIfNeededAsync(
        string accountKey,
        CodexAuthContext context,
        AccountRuntimeState state)
    {
        if (state.SubscriptionSnapshot is not null &&
            DateTimeOffset.Now - state.SubscriptionSnapshot.FetchedAt < TimeSpan.FromHours(12))
        {
            return state.SubscriptionSnapshot;
        }

        try
        {
            var snapshot = await _apiClient.FetchSubscriptionAsync(context, _shutdown.Token);
            _authStore.UpdateStoredSubscription(accountKey, snapshot);
            return snapshot;
        }
        catch
        {
            return state.SubscriptionSnapshot;
        }
    }

    private CodexSubscriptionCacheDocument SafeLoadSubscriptionCache()
    {
        try
        {
            return _authStore.LoadSubscriptionCache();
        }
        catch
        {
            return CodexSubscriptionCacheDocument.Empty;
        }
    }

    private AccountRuntimeState GetState(string accountKey)
    {
        if (!_runtimeStates.TryGetValue(accountKey, out var state))
        {
            state = new AccountRuntimeState();
            _runtimeStates[accountKey] = state;
        }

        return state;
    }

    private void RebuildDisplayedAccounts()
    {
        DisplayedAccounts.Clear();
        foreach (var account in Accounts.Where(ShouldDisplayAccount))
        {
            DisplayedAccounts.Add(account);
        }

        OnPropertyChanged(nameof(IsDisplayedEmpty));
    }

    private bool ShouldDisplayAccount(AccountCardViewModel account)
    {
        if (!ShouldDisplayPlan(account.PlanBadge))
        {
            return false;
        }

        return VisibilityFilter == AccountVisibilityFilter.AllAccounts || !account.IsUnavailable;
    }

    private bool ShouldDisplayPlan(string plan)
    {
        var normalized = plan.Trim().ToLowerInvariant();
        if (ShowPro && ShowPlus && ShowFree)
        {
            return true;
        }

        if (normalized.Contains("pro"))
        {
            return ShowPro;
        }

        if (normalized == "plus")
        {
            return ShowPlus;
        }

        if (normalized == "free")
        {
            return ShowFree;
        }

        return false;
    }

    private void RebuildSummary(CodexRegistryDocument registry)
    {
        var activeAccount = Accounts.FirstOrDefault(account => account.AccountKey == registry.ActiveAccountKey);
        if (activeAccount is not null)
        {
            SummaryText = $"{Accounts.Count} 个账号，当前使用 {activeAccount.DisplayName}";
            return;
        }

        SummaryText = IsLaunchingLogin ? "浏览器登录进行中" : $"{Accounts.Count} 个账号";
    }

    private async Task RunRefreshLoopAsync(CancellationToken cancellationToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(5));
        try
        {
            while (await timer.WaitForNextTickAsync(cancellationToken))
            {
                var refreshTask = await System.Windows.Application.Current.Dispatcher.InvokeAsync(RefreshAllAccountsAsync);
                await refreshTask;
            }
        }
        catch (OperationCanceledException)
        {
            // Normal shutdown.
        }
    }

    private async Task WatchLoginAsync(CancellationToken cancellationToken)
    {
        var startedAt = DateTimeOffset.Now;
        while (!cancellationToken.IsCancellationRequested &&
               IsLaunchingLogin &&
               DateTimeOffset.Now - startedAt < TimeSpan.FromMinutes(3))
        {
            await Task.Delay(TimeSpan.FromSeconds(2), cancellationToken);
            var latest = _authStore.ActiveAuthFingerprint();
            if (latest is not null &&
                (_loginBaselineFingerprint is null || !latest.SequenceEqual(_loginBaselineFingerprint)))
            {
                _lastRegistry = _authStore.SynchronizeActiveAuthIntoRegistry();
                RebuildAccountsFromRegistry(_lastRegistry);
                IsLaunchingLogin = false;
                if (_lastRegistry.ActiveAccountKey is not null)
                {
                    await RefreshAccountAsync(_lastRegistry.ActiveAccountKey);
                }

                return;
            }

            if (!_loginService.IsRunning)
            {
                IsLaunchingLogin = false;
                return;
            }
        }

        IsLaunchingLogin = false;
    }

    private static void OpenUri(Uri uri)
    {
        try
        {
            Process.Start(new ProcessStartInfo(uri.AbsoluteUri)
            {
                UseShellExecute = true
            });
        }
        catch
        {
            // The login process may already have opened the browser.
        }
    }

    private async Task PromptRestartCodexAfterSwitchAsync(string accountKey)
    {
        var account = Accounts.FirstOrDefault(item => item.AccountKey == accountKey);
        var title = account?.DisplayName ?? "选中的账号";
        var processes = GetRunningCodexProcesses();
        if (processes.Count == 0)
        {
            System.Windows.MessageBox.Show(
                $"已切换到 {title}。\n\n当前没有检测到正在运行的 Codex。下次启动 Codex 时会使用新账号。",
                "账号已切换",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
            return;
        }

        var result = System.Windows.MessageBox.Show(
            $"已切换到 {title}。\n\nCodex 正在运行，需要重启后才会读取新的账号信息。\n\n是否马上重启 Codex？",
            "账号已切换",
            MessageBoxButton.YesNo,
            MessageBoxImage.Information);

        if (result != MessageBoxResult.Yes)
        {
            return;
        }

        try
        {
            var restarted = await RestartCodexAsync(processes);
            System.Windows.MessageBox.Show(
                restarted
                    ? "已尝试重启 Codex，新账号应该会在重新打开后生效。"
                    : "已切换账号，但没有找到可用于重新启动 Codex 的程序路径。请手动重启 Codex。",
                "重启 Codex",
                MessageBoxButton.OK,
                restarted ? MessageBoxImage.Information : MessageBoxImage.Warning);
        }
        catch (Exception ex)
        {
            System.Windows.MessageBox.Show(
                $"账号已切换，但自动重启 Codex 失败。\n\n{ex.Message}\n\n请手动重启 Codex 让新账号生效。",
                "重启 Codex 失败",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
        }
        finally
        {
            foreach (var process in processes)
            {
                process.Dispose();
            }
        }
    }

    private static List<Process> GetRunningCodexProcesses()
    {
        return Process.GetProcessesByName("Codex")
            .Where(process => process.Id != Environment.ProcessId)
            .ToList();
    }

    private static async Task<bool> RestartCodexAsync(IReadOnlyCollection<Process> processes)
    {
        var launchPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var process in processes)
        {
            var path = TryGetProcessPath(process);
            if (!string.IsNullOrWhiteSpace(path))
            {
                launchPaths.Add(path);
            }
        }

        foreach (var process in processes)
        {
            try
            {
                if (!process.HasExited)
                {
                    process.CloseMainWindow();
                }
            }
            catch
            {
                // Continue trying other Codex processes.
            }
        }

        foreach (var process in processes)
        {
            try
            {
                if (!process.HasExited)
                {
                    await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(8));
                }
            }
            catch
            {
                // If Codex refuses to close, still try launching a fresh instance below.
            }
        }

        foreach (var path in launchPaths)
        {
            Process.Start(new ProcessStartInfo(path)
            {
                UseShellExecute = true
            });
        }

        return launchPaths.Count > 0;
    }

    private static string? TryGetProcessPath(Process process)
    {
        try
        {
            return process.MainModule?.FileName;
        }
        catch
        {
            return null;
        }
    }
}
