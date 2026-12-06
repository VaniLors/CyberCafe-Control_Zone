using Avalonia.Controls;
using Avalonia.Platform.Storage;
using CyberCafe.Contracts;
using CyberCafe.Desktop.ViewModels;
using CyberCafe.Desktop.Views;
using CyberCafe.Domain;

namespace CyberCafe.Desktop.Services;

/// <summary>
/// Pequeña capa de navegación para que los view models no dependan de ventanas concretas.
/// </summary>
public sealed class UiService
{
    private readonly AppServices _services;

    public UiService(AppServices services)
    {
        _services = services;
    }

    public Window? Owner { get; set; }

    public async Task MessageAsync(string title, string message)
    {
        if (Owner is null)
        {
            return;
        }

        var dialog = new MessageDialog(title, message);
        await dialog.ShowDialog(Owner);
    }

    public async Task<bool> ConfirmAsync(
        string title,
        string message,
        string confirmText = "Aceptar")
    {
        if (Owner is null)
        {
            return false;
        }

        var dialog = new ConfirmDialog(title, message, confirmText);
        return await dialog.ShowDialog<bool>(Owner);
    }

    public async Task<bool> ConfirmLogoutAsync()
    {
        if (Owner is null)
        {
            return false;
        }

        var dialog = new LogoutConfirmDialog();
        return await dialog.ShowDialog<bool>(Owner);
    }

    /// <summary>Pide el motivo antes de anular unidades ya vendidas.</summary>
    public async Task<string?> AskCancelSaleNoteAsync(string productName, int quantity)
    {
        if (Owner is null)
        {
            return null;
        }

        var dialog = new CancelSaleNoteDialog(productName, quantity);
        return await dialog.ShowDialog<string?>(Owner);
    }

    /// <summary>Pide el medio de pago antes de registrar una venta de producto.</summary>
    public async Task<PaymentMethod?> AskPaymentMethodAsync(string productName)
    {
        if (Owner is null)
        {
            return null;
        }

        var dialog = new PaymentMethodPickDialog(
            "Forma de pago",
            $"¿Cómo se pagó «{productName}»?\n\nElige el medio de pago para registrar la venta.");
        return await dialog.ShowDialog<PaymentMethod?>(Owner);
    }

    public async Task<EmployeeProfileUpdateRequest?> EditEmployeeProfileAsync(
        EmployeeView employee,
        bool canEditName)
    {
        if (Owner is null)
        {
            return null;
        }

        var viewModel = new EmployeeProfileEditorViewModel(
            employee,
            canEditName,
            () => PickImageFileAsync("Elegir foto del perfil"));
        var dialog = new EmployeeProfileEditorWindow(viewModel);
        return await dialog.ShowDialog<EmployeeProfileUpdateRequest?>(Owner);
    }

    public async Task<bool> ConfirmDeleteProfileAsync(string employeeName)
    {
        if (Owner is null)
        {
            return false;
        }

        var dialog = new DeleteProfileConfirmDialog(employeeName);
        return await dialog.ShowDialog<bool>(Owner);
    }

    public async Task<ResourceUpsertRequest?> AddResourceAsync(ResourceEditorViewModel editor)
    {
        if (Owner is null)
        {
            return null;
        }

        var dialog = new ResourceEditorWindow(editor);
        return await dialog.ShowDialog<ResourceUpsertRequest?>(Owner);
    }

    public async Task<string?> PickImageFileAsync(string title = "Elegir imagen")
    {
        if (Owner?.StorageProvider is null)
        {
            return null;
        }

        var files = await Owner.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = title,
            AllowMultiple = false,
            FileTypeFilter =
            [
                new FilePickerFileType("Imágenes")
                {
                    Patterns = ["*.png", "*.jpg", "*.jpeg", "*.webp", "*.bmp", "*.gif"],
                    MimeTypes =
                    [
                        "image/png",
                        "image/jpeg",
                        "image/webp",
                        "image/bmp",
                        "image/gif",
                    ],
                },
            ],
        });

        return files.Count == 0 ? null : files[0].TryGetLocalPath();
    }

    public async Task<string?> PickAudioFileAsync()
    {
        if (Owner?.StorageProvider is null)
        {
            return null;
        }

        var files = await Owner.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Elegir sonido de la alarma",
            AllowMultiple = false,
            FileTypeFilter =
            [
                new FilePickerFileType("Audio")
                {
                    Patterns = ["*.wav", "*.mp3"],
                    MimeTypes =
                    [
                        "audio/wav",
                        "audio/x-wav",
                        "audio/mpeg",
                    ],
                },
            ],
        });

        return files.Count == 0 ? null : files[0].TryGetLocalPath();
    }

    public async Task<bool> OpenShiftAsync()
    {
        if (Owner is null || _services.Session.Employee is null)
        {
            return false;
        }

        // El dueño no necesita contar caja ni productos: su turno se abre directo
        // con Caja Inicial en 0 y sin conteo de productos.
        if (_services.Session.IsOwner)
        {
            var employeeId = _services.Session.Employee.Id;
            var result = await _services.Central.OpenShiftAsync(
                new OpenShiftRequest(employeeId, 0m));

            if (!result.Success)
            {
                await MessageAsync("Abrir turno", result.Message);
                return false;
            }

            var opened = await _services.Central.GetSnapshotAsync(employeeId);
            _services.Session.UpdateShift(opened.CurrentShift);
            return true;
        }

        var snapshot = await _services.Central.GetSnapshotAsync(_services.Session.EmployeeId);
        var dialog = new OpenShiftWindow(
            _services,
            _services.Session.Employee.DisplayName,
            _services.Session.IsOwner,
            snapshot.Products);

        return await dialog.ShowDialog<bool>(Owner);
    }

    public async Task<bool> CloseShiftAsync(ShiftSummaryView shift)
    {
        if (Owner is null)
        {
            return false;
        }

        var dialog = new CloseShiftWindow(_services, shift);
        return await dialog.ShowDialog<bool>(Owner);
    }

    public async Task<bool> RegisterCashMovementAsync(CashMovementType type)
    {
        if (Owner is null)
        {
            return false;
        }

        var dialog = new CashMovementWindow(_services, type);
        return await dialog.ShowDialog<bool>(Owner);
    }

    public async Task<bool> RegisterOtherServiceAsync()
    {
        if (Owner is null)
        {
            return false;
        }

        var dialog = new OtherServiceWindow(_services);
        return await dialog.ShowDialog<bool>(Owner);
    }

    public async Task<bool> OpenSessionAsync(ResourceView resource)
    {
        if (Owner is null)
        {
            return false;
        }

        var viewModel = new SessionViewModel(_services, this, resource);
        var window = new SessionWindow
        {
            DataContext = viewModel,
        };

        viewModel.CloseRequested += result => window.Close(result);
        return await window.ShowDialog<bool>(Owner);
    }

    public async Task<bool> OpenMoveSessionAsync(ResourceView resource)
    {
        if (Owner is null)
        {
            return false;
        }

        var viewModel = new MoveSessionViewModel(_services, this, resource);
        await viewModel.LoadAsync();

        var window = new MoveSessionWindow(viewModel);
        return await window.ShowDialog<bool>(Owner);
    }

    public async Task<bool> OpenScreenMonitorAsync(ResourceView resource)
    {
        if (Owner is null)
        {
            return false;
        }

        var viewModel = new ScreenMonitorViewModel(_services, this, resource);
        var window = new ScreenMonitorWindow(viewModel);
        return await window.ShowDialog<bool>(Owner);
    }
}
