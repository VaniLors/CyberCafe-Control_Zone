using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CyberCafe.Contracts;
using CyberCafe.Desktop.Services;
using CyberCafe.Domain;

namespace CyberCafe.Desktop.ViewModels;

/// <summary>
/// Módulo independiente para un tipo de recurso: PCs, Billar o Consolas.
/// Cada módulo mantiene solo sus propias tarjetas para que la operación diaria
/// no mezcle equipos de distintas áreas.
/// </summary>
public partial class ResourceModuleViewModel : ObservableObject
{
    private readonly ResourceType _type;
    private readonly AppServices _services;
    private readonly UiService _ui;
    private readonly Func<Task> _refresh;

    private readonly ShiftReportService _reports = new();

    private IReadOnlyList<ResourceView> _allResources = [];
    private IReadOnlyList<RatePlanView> _rates = [];
    private ShiftSummaryView? _shift;
    private ShiftDetailView? _detail;

    public ResourceModuleViewModel(
        ResourceType type,
        string pluralLabel,
        AppServices services,
        UiService ui,
        Func<Task> refresh)
    {
        _type = type;
        PluralLabel = pluralLabel;
        _services = services;
        _ui = ui;
        _refresh = refresh;
    }

    public string PluralLabel { get; }

    /// <summary>Nombre usado en el título y el archivo del PDF de este módulo.</summary>
    public string ModuleName => char.ToUpperInvariant(PluralLabel[0]) + PluralLabel[1..];

    public bool IsPcModule => _type == ResourceType.Pc;

    [ObservableProperty]
    private bool _hasShift;

    public string InUseLabel => _type switch
    {
        ResourceType.Pc => "PCs en uso",
        ResourceType.Billar => "billares en uso",
        _ => "consolas en uso",
    };

    public string FreeLabel => "libres";
    public string OfflineLabel => "sin conexión";

    public string AddButtonText => _type switch
    {
        ResourceType.Pc => "+ Añadir PC",
        ResourceType.Billar => "+ Añadir billar",
        _ => "+ Añadir consola",
    };

    public string DeleteModeText => IsDeleteMode ? "Cancelar" : "Eliminar";

    public ObservableCollection<ResourceCardViewModel> Resources { get; } = [];

    [ObservableProperty]
    private bool _isOwner;

    public bool CanManage => IsOwner;

    [ObservableProperty]
    private bool _isDeleteMode;

    partial void OnIsOwnerChanged(bool value)
    {
        OnPropertyChanged(nameof(CanManage));
        if (!value)
        {
            IsDeleteMode = false;
        }
    }

    partial void OnIsDeleteModeChanged(bool value)
    {
        OnPropertyChanged(nameof(DeleteModeText));

        foreach (var card in Resources)
        {
            card.IsDeleteMode = value;
        }
    }

    [ObservableProperty]
    private int _total;

    [ObservableProperty]
    private int _inUse;

    [ObservableProperty]
    private int _free;

    [ObservableProperty]
    private int _offline;

    [ObservableProperty]
    private string _summary = string.Empty;

    [ObservableProperty]
    private bool _isEmpty;

    public void ApplySnapshot(CentralSnapshot snapshot)
    {
        _allResources = snapshot.Resources;
        _rates = snapshot.Rates;
        _shift = snapshot.CurrentShift;
        _detail = snapshot.CurrentShiftDetail;
        HasShift = _shift is not null;
        IsOwner = snapshot.IsOwner;

        var incoming = snapshot.Resources
            .Where(x => x.Type == _type && x.IsActive)
            .ToList();

        Sync(Resources, incoming);

        Total = incoming.Count;
        InUse = incoming.Count(x => x.Status == ResourceLiveStatus.InUse);
        Offline = incoming.Count(x => x.Status == ResourceLiveStatus.Offline);
        Free = Math.Max(0, Total - InUse - Offline);

        var noun = _type switch
        {
            ResourceType.Pc => "PCs",
            ResourceType.Billar => "billares",
            _ => "consolas",
        };

        Summary = Total == 0
            ? CanManage
                ? $"Sin {noun} disponibles. Usa Añadir para crear uno."
                : $"Sin {noun} disponibles."
            : IsPcModule
                ? $"{InUse} de {Total} PC en uso · {Free} libres · {Offline} sin conexión"
                : $"{InUse} de {Total} {noun} en uso · {Free} libres";

        IsEmpty = Total == 0;

        if (Total == 0)
        {
            IsDeleteMode = false;
        }
    }

    public void Tick()
    {
        foreach (var card in Resources)
        {
            card.Tick();
        }
    }

    [RelayCommand]
    private async Task AddAsync()
    {
        if (!CanManage || _services.Session.EmployeeId is null)
        {
            return;
        }

        var next = NextNumber(_allResources);
        var editor = new ResourceEditorViewModel(
            null,
            _rates,
            _type,
            BuildCode(next),
            BuildName(next));

        var request = await _ui.AddResourceAsync(editor);
        if (request is null)
        {
            return;
        }

        var result = await _services.Central.UpsertResourceAsync(
            request,
            _services.Session.EmployeeId.Value);

        if (!result.Success)
        {
            await _ui.MessageAsync("No se pudo agregar el recurso", result.Message);
            return;
        }

        IsDeleteMode = false;
        await _refresh();
    }

    [RelayCommand]
    private void ToggleDeleteMode()
    {
        if (!CanManage)
        {
            return;
        }

        IsDeleteMode = !IsDeleteMode;
    }

    /// <summary>Genera el PDF con el historial de este módulo dentro del turno abierto.</summary>
    [RelayCommand(CanExecute = nameof(HasShift))]
    private async Task GenerateReportAsync()
    {
        if (_shift is null)
        {
            return;
        }

        try
        {
            var sessions = ShiftReportService.SessionsForModule(_detail, _type);
            var path = _reports.GenerateModuleAndSave(
                ModuleName,
                _shift,
                sessions,
                Array.Empty<ShiftActivityView>());

            await _ui.MessageAsync(
                "Historial generado",
                $"El historial de {ModuleName} del turno se guardó en Descargas:\n\n{path}\n\n" +
                $"Incluye {sessions.Count} sesión(es) de este módulo, sin los demás equipos.");
        }
        catch (Exception ex)
        {
            await _ui.MessageAsync(
                "No se pudo generar el historial",
                $"Ocurrió un error al guardar el PDF:\n\n{ex.Message}");
        }
    }

    private async Task DeleteResourceAsync(ResourceView view)
    {
        if (!CanManage || _services.Session.EmployeeId is null)
        {
            return;
        }

        var confirmed = await _ui.ConfirmAsync(
            "Eliminar recurso",
            $"¿Eliminar {view.Name} ({view.Code})?\n\n" +
            "Si el recurso tiene sesiones registradas se desactivará para conservar el historial " +
            "y dejará de aparecer en este módulo.",
            "Sí, eliminar");

        if (!confirmed)
        {
            return;
        }

        var result = await _services.Central.DeleteResourceAsync(
            view.Id,
            _services.Session.EmployeeId.Value);

        if (!result.Success)
        {
            await _ui.MessageAsync("No se pudo eliminar el recurso", result.Message);
            return;
        }

        await _ui.MessageAsync("Recurso eliminado", result.Message);
        await _refresh();
    }

    private int NextNumber(IReadOnlyList<ResourceView> resources)
    {
        var prefix = CodePrefix;
        var max = resources
            .Where(x => x.Type == _type)
            .Select(x => ExtractNumber(x.Code, prefix))
            .DefaultIfEmpty(0)
            .Max();

        return max + 1;
    }

    private string CodePrefix => _type switch
    {
        ResourceType.Pc => "PC-",
        ResourceType.Billar => "BILLAR-",
        _ => "PS5-",
    };

    private string BuildCode(int number) => _type switch
    {
        ResourceType.Pc => $"{CodePrefix}{number:00}",
        _ => $"{CodePrefix}{number}",
    };

    private string BuildName(int number) => _type switch
    {
        ResourceType.Pc => $"PC {number:00}",
        ResourceType.Billar => $"Billar {number}",
        _ => $"PlayStation 5 · {number}",
    };

    private static int ExtractNumber(string code, string prefix)
    {
        if (!code.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
        {
            return 0;
        }

        return int.TryParse(code[prefix.Length..], out var number) ? number : 0;
    }

    private void Sync(
        ObservableCollection<ResourceCardViewModel> target,
        IReadOnlyList<ResourceView> source)
    {
        var incoming = source.OrderBy(x => x.Id).ToList();
        var existing = target.ToDictionary(x => x.Id);

        for (var i = 0; i < incoming.Count; i++)
        {
            var view = incoming[i];
            if (existing.TryGetValue(view.Id, out var card))
            {
                card.Update(view);
                card.IsDeleteMode = IsDeleteMode;
                var currentIndex = target.IndexOf(card);
                if (currentIndex != i)
                {
                    target.Move(currentIndex, i);
                }
            }
            else
            {
                target.Insert(i, new ResourceCardViewModel(view, OpenResourceAsync, DeleteResourceAsync)
                {
                    IsDeleteMode = IsDeleteMode,
                });
            }
        }

        while (target.Count > incoming.Count)
        {
            target.RemoveAt(target.Count - 1);
        }
    }

    private async Task OpenResourceAsync(ResourceView view)
    {
        if (IsDeleteMode)
        {
            return;
        }

        if (await _ui.OpenSessionAsync(view))
        {
            await _refresh();
        }
    }
}
