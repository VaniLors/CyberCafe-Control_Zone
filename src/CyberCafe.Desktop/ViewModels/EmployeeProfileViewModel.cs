using Avalonia.Media;
using Avalonia.Media.Imaging;
using CyberCafe.Contracts;
using CyberCafe.Desktop.Services;
using CyberCafe.Domain;

namespace CyberCafe.Desktop.ViewModels;

/// <summary>
/// Fila de la pestaña Ajustes → Perfiles. El dueño puede crear, eliminar y
/// reactivar perfiles; el perfil de dueño nunca se elimina desde aquí.
/// </summary>
public sealed class EmployeeProfileViewModel
{
    public EmployeeProfileViewModel(EmployeeView view)
    {
        Id = view.Id;
        DisplayName = view.DisplayName;
        Role = view.Role;
        IsActive = view.IsActive;
        PhotoSource = view.PhotoSource;
    }

    public int Id { get; }
    public string DisplayName { get; }
    public EmployeeRole Role { get; }
    public bool IsActive { get; }
    public string? PhotoSource { get; }

    public bool IsOwner => Role == EmployeeRole.Owner;

    public string RoleLabel => IsOwner ? "Dueño" : "Personal de turno";

    public string StatusText => IsActive ? "Activo" : "Inactivo";

    public IBrush StatusBrush => IsActive ? Palette.Success : Palette.Warning;

    public Bitmap? PhotoImage => ProductImageCache.Load(PhotoSource);

    public bool HasPhoto => PhotoImage is not null;

    public string Initials
    {
        get
        {
            var parts = DisplayName.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 0)
            {
                return "?";
            }

            return parts.Length == 1
                ? parts[0][..1].ToUpperInvariant()
                : string.Concat(parts.Take(2).Select(x => x[..1].ToUpperInvariant()));
        }
    }

    /// <summary>Permite borrar también perfiles inactivos que quedaron de pruebas anteriores.</summary>
    public bool CanRemove => !IsOwner;

    public bool CanReactivate => !IsOwner && !IsActive;
}
