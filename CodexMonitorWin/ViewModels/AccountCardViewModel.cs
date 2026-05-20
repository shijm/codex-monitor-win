using System.Windows.Input;
using CodexMonitorWin.Models;

namespace CodexMonitorWin.ViewModels;

public sealed class AccountCardViewModel : ObservableObject
{
    private AccountRuntimeState _state;
    private bool _isActive;

    public AccountCardViewModel(
        CodexRegistryAccount account,
        AccountRuntimeState state,
        bool isActive,
        Func<string, Task> refreshAccount,
        Func<string, Task> switchAccount,
        Func<string, Task> deleteAccount)
    {
        Account = account;
        _state = state;
        _isActive = isActive;
        RefreshCommand = new AsyncRelayCommand(() => refreshAccount(AccountKey));
        SwitchCommand = new AsyncRelayCommand(() => switchAccount(AccountKey), () => !IsActive);
        DeleteCommand = new AsyncRelayCommand(() => deleteAccount(AccountKey));
    }

    public CodexRegistryAccount Account { get; private set; }
    public AsyncRelayCommand RefreshCommand { get; }
    public AsyncRelayCommand SwitchCommand { get; }
    public AsyncRelayCommand DeleteCommand { get; }

    public string AccountKey => Account.AccountKey;
    public string DisplayName => Account.DisplayName;
    public string? SecondaryIdentityText => Account.SecondaryIdentityText;
    public string Email => Account.Email;
    public string PlanBadge => State.Snapshot?.PlanType ?? NormalizePlan(Account.ResolvedPlan);
    public string StatusText => IsActive ? "当前" : IsUnavailable ? "不可用" : "";
    public bool HasStatus => IsActive || IsUnavailable;
    public bool IsRefreshing => State.IsRefreshing;
    public bool HasError => !string.IsNullOrWhiteSpace(State.ErrorMessage);
    public string? ErrorMessage => State.ErrorMessage;
    public bool HasUsage => State.Snapshot is not null;
    public bool IsUnavailable => State.Snapshot?.IsAvailableForDisplay == false;
    public bool IsActive
    {
        get => _isActive;
        private set => SetProperty(ref _isActive, value);
    }

    public AccountRuntimeState State
    {
        get => _state;
        private set => SetProperty(ref _state, value);
    }

    public string LastUpdatedText => State.LastUpdatedAt is null
        ? "尚未刷新"
        : $"更新 {State.LastUpdatedAt.Value.LocalDateTime:g}";

    public string SubscriptionText
    {
        get
        {
            var subscription = State.SubscriptionSnapshot;
            if (subscription?.ActiveUntil is null)
            {
                return "订阅：未知";
            }

            var days = (subscription.ActiveUntil.Value.Date - DateTimeOffset.Now.Date).Days;
            var suffix = days switch
            {
                < 0 => "已到期",
                0 => "今天到期",
                1 => "明天到期",
                _ => $"{days} 天后到期"
            };
            return $"订阅：{subscription.ActiveUntil.Value.LocalDateTime:yyyy-MM-dd} · {suffix}";
        }
    }

    public IReadOnlyList<UsageMetricViewModel> Metrics
    {
        get
        {
            if (State.Snapshot is null)
            {
                return [];
            }

            return State.Snapshot.Windows.Select(window => new UsageMetricViewModel(
                window.Id,
                window.Title,
                $"{window.RemainingPercent}%",
                window.RemainingPercent,
                window.Id == "secondary" ? "#6F9F8F" : "#4F83A8",
                $"重置 {window.ResetAt.LocalDateTime:g}")).ToList();
        }
    }

    public void Update(CodexRegistryAccount account, AccountRuntimeState state, bool isActive)
    {
        Account = account;
        State = state;
        IsActive = isActive;
        RaiseAll();
    }

    private void RaiseAll()
    {
        OnPropertyChanged(nameof(AccountKey));
        OnPropertyChanged(nameof(DisplayName));
        OnPropertyChanged(nameof(SecondaryIdentityText));
        OnPropertyChanged(nameof(Email));
        OnPropertyChanged(nameof(PlanBadge));
        OnPropertyChanged(nameof(StatusText));
        OnPropertyChanged(nameof(HasStatus));
        OnPropertyChanged(nameof(IsRefreshing));
        OnPropertyChanged(nameof(HasError));
        OnPropertyChanged(nameof(ErrorMessage));
        OnPropertyChanged(nameof(HasUsage));
        OnPropertyChanged(nameof(IsUnavailable));
        OnPropertyChanged(nameof(LastUpdatedText));
        OnPropertyChanged(nameof(SubscriptionText));
        OnPropertyChanged(nameof(Metrics));
        RefreshCommand.RaiseCanExecuteChanged();
        SwitchCommand.RaiseCanExecuteChanged();
        DeleteCommand.RaiseCanExecuteChanged();
    }

    private static string NormalizePlan(string? plan)
    {
        return string.IsNullOrWhiteSpace(plan) ? "UNKNOWN" : plan.Trim().ToUpperInvariant();
    }
}

public sealed record UsageMetricViewModel(
    string Id,
    string Title,
    string RemainingText,
    int RemainingPercent,
    string ProgressBrush,
    string ResetText);
