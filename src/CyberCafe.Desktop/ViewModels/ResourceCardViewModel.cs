using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CyberCafe.Contracts;
using CyberCafe.Domain;
using CyberCafe.Domain.Billing;

namespace CyberCafe.Desktop.ViewModels;

public partial class ResourceCardViewModel : ObservableObject
{
    private readonly Func<ResourceView, Task> _open;
    private readonly Func<ResourceView, Task>? _delete;
    private ResourceView _view;

    public ResourceCardViewModel(
        ResourceView view,
        Func<ResourceView, Task> open,
        Func<ResourceView, Task>? delete = null)
    {
        _view = view;
        _open = open;
        _delete = delete;
        RefreshLive();
    }

    public ResourceView View => _view;

    public int Id => _view.Id;
    public string Name => _view.Name;
    public string Code => _view.Code;
    public string TypeLabel => Options.TypeLabel(_view.Type);
    public int SessionId => _view.SessionId ?? 0;

    [ObservableProperty]
    private bool _isDeleteMode;

    partial void OnIsDeleteModeChanged(bool value)
    {
        OnPropertyChanged(nameof(CanOpen));
        OnPropertyChanged(nameof(ShowStatus));
    }

    public bool IsInUse => _view.Status == ResourceLiveStatus.InUse && _view.SessionId is not null;
    public bool IsPrepaid => _view.Mode == SessionMode.Prepaid;
    public bool IsOffline => _view.Status == ResourceLiveStatus.Offline;
    public bool IsMaintenance => _view.Status == ResourceLiveStatus.Maintenance;
    public bool IsPc => _view.Type == ResourceType.Pc;
    public bool IsActive => _view.IsActive;

    public string StatusLabel => _view.Status switch
    {
        ResourceLiveStatus.InUse => IsPrepaid ? "Prepago" : "En uso",
        ResourceLiveStatus.Available => "Disponible",
        ResourceLiveStatus.Locked => "Libre",
        ResourceLiveStatus.Offline => "Sin conexión",
        ResourceLiveStatus.Maintenance => "Mantenimiento",
        _ => "—",
    };

    public IBrush StatusBrush => _view.Status switch
    {
        ResourceLiveStatus.InUse => Palette.Accent,
        ResourceLiveStatus.Available => Palette.Success,
        ResourceLiveStatus.Locked => Palette.Success,
        ResourceLiveStatus.Offline => Palette.Danger,
        ResourceLiveStatus.Maintenance => Palette.Warning,
        _ => Palette.Slate,
    };

    /// <summary>Color puro: verde para libre/sin uso, celeste para ocupado.</summary>
    public IBrush CardBackground => _view.Status switch
    {
        ResourceLiveStatus.InUse => Palette.Brush("#33D8DE"),
        ResourceLiveStatus.Available or ResourceLiveStatus.Locked => Palette.Brush("#33DE4F"),
        ResourceLiveStatus.Maintenance => Palette.Brush("#2A2211"),
        ResourceLiveStatus.Offline => Palette.Brush("#1C1218"),
        _ => Palette.Brush("#111C2E"),
    };

    private bool HasLightCard => _view.Status is ResourceLiveStatus.InUse
        or ResourceLiveStatus.Available
        or ResourceLiveStatus.Locked;

    public IBrush CardBorderBrush => HasLightCard ? Palette.Brush("#0B1220") : StatusBrush;

    public IBrush CardTextBrush => HasLightCard ? Palette.Brush("#0B1220") : Palette.Brush("#F8FAFC");

    public IBrush CardSecondaryTextBrush => HasLightCard
        ? Palette.Brush("#173024")
        : Palette.Brush("#94A3B8");

    /// <summary>Tinta profunda del mismo tono, legible sobre el fondo claro.</summary>
    public IBrush CardAccentBrush => _view.Status switch
    {
        ResourceLiveStatus.InUse => Palette.Brush("#0B5A63"),
        ResourceLiveStatus.Available or ResourceLiveStatus.Locked => Palette.Brush("#0B5A22"),
        _ => StatusBrush,
    };

    public string RateText => $"{Fmt.Money(_view.PricePerHour)}/h";

    public string DetailText
    {
        get
        {
            if (IsInUse)
            {
                var owner = string.IsNullOrWhiteSpace(_view.EmployeeName) ? "—" : _view.EmployeeName;
                return $"{owner} · desde {Fmt.Time(_view.StartedAt)}";
            }

            if (IsOffline)
            {
                return _view.LastSeenAt is null
                    ? "El agente no está conectado"
                    : $"Última señal {Fmt.Date(_view.LastSeenAt)}";
            }

            if (IsMaintenance)
            {
                return "Desbloqueada por el dueño";
            }

            return $"{_view.RatePlanName ?? "Sin tarifa"} · mínimo {_view.MinimumMinutes} min";
        }
    }

    public string TimeText { get; private set; } = string.Empty;

    public string AmountText { get; private set; } = string.Empty;

    public string IpText => string.IsNullOrWhiteSpace(_view.IpAddress)
        ? "IP sin asignar"
        : _view.IpAddress!;

    public bool CanOpen => _view.IsActive && !IsDeleteMode;

    public bool ShowStatus => !IsDeleteMode;

    public void Update(ResourceView view)
    {
        _view = view;
        OnPropertyChanged(string.Empty);
    }

    public void Tick() => RefreshLive();

    private void RefreshLive()
    {
        if (IsInUse && _view.StartedAt is not null)
        {
            var now = DateTimeOffset.UtcNow;
            var started = _view.StartedAt.Value;
            var rate = new BillingSnapshot(
                _view.PricePerHour,
                _view.MinimumMinutes,
                _view.BillingIncrementMinutes,
                0);

            if (IsPrepaid && _view.PlannedEndAt is not null)
            {
                var end = _view.PlannedEndAt.Value;
                var remaining = end - now;
                var billing = BillingCalculator.Calculate(started, now, rate);
                var extra = BillingCalculator.ExtraDue(billing.Amount, _view.PrepaidAmount);

                TimeText = remaining > TimeSpan.Zero
                    ? $"Restan {Fmt.Duration(remaining)}"
                    : $"Vencido hace {Fmt.Duration(remaining.Negate())}";

                AmountText = extra > 0
                    ? $"Extra {Fmt.Money(extra)}"
                    : $"Prepago {Fmt.Money(_view.PrepaidAmount)}";
            }
            else
            {
                var billing = BillingCalculator.Calculate(started, now, rate);
                TimeText = Fmt.Duration(billing.ElapsedMinutes);
                AmountText = Fmt.Money(billing.Amount);
            }

            return;
        }

        TimeText = _view.Status switch
        {
            ResourceLiveStatus.Offline => "Apagada o sin red",
            ResourceLiveStatus.Maintenance => "Libre para mantenimiento",
            ResourceLiveStatus.Locked => "Lista para usar",
            _ => "Lista para usar",
        };

        AmountText = $"{Fmt.Money(_view.PricePerHour)}/h";
    }

    [RelayCommand]
    private Task OpenAsync() => _open(_view);

    [RelayCommand]
    private Task DeleteAsync() => _delete is null ? Task.CompletedTask : _delete(_view);
}
