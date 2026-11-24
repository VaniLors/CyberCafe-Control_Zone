using Avalonia.Media;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CyberCafe.Contracts;
using CyberCafe.Desktop.Services;
using CyberCafe.Domain;

namespace CyberCafe.Desktop.ViewModels;

public partial class ProfileCardViewModel : ObservableObject
{
    private readonly Action<ProfileCardViewModel> _select;

    public ProfileCardViewModel(EmployeeView employee, Action<ProfileCardViewModel> select)
    {
        Employee = employee;
        _select = select;
    }

    public EmployeeView Employee { get; }

    public int Id => Employee.Id;
    public string Name => Employee.DisplayName;
    public bool IsOwner => Employee.Role == EmployeeRole.Owner;
    public string RoleLabel => IsOwner ? "Dueño · acceso total" : "Personal de turno";

    public string Initials
    {
        get
        {
            var parts = Employee.DisplayName
                .Split(' ', StringSplitOptions.RemoveEmptyEntries);

            if (parts.Length == 0)
            {
                return "?";
            }

            return parts.Length == 1
                ? parts[0][..1].ToUpperInvariant()
                : string.Concat(parts.Take(2).Select(p => p[..1].ToUpperInvariant()));
        }
    }

    public IBrush AccentBrush => IsOwner ? Palette.Accent : Palette.Purple;

    public Bitmap? PhotoImage => ProductImageCache.Load(Employee.PhotoSource);

    public bool HasPhoto => PhotoImage is not null;

    [ObservableProperty]
    private bool _isSelected;

    [RelayCommand]
    private void Select() => _select(this);
}
