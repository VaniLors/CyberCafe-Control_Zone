using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CyberCafe.Contracts;
using CyberCafe.Desktop.Services;

namespace CyberCafe.Desktop.ViewModels;

/// <summary>ViewModel de la ventana para editar el nombre y/o la foto del perfil propio.</summary>
public sealed partial class EmployeeProfileEditorViewModel : ObservableObject
{
    private readonly Func<Task<string?>> _pickPhoto;

    public EmployeeProfileEditorViewModel(
        EmployeeView employee,
        bool canEditName,
        Func<Task<string?>> pickPhoto)
    {
        Employee = employee;
        CanEditName = canEditName;
        _pickPhoto = pickPhoto;
        DisplayName = employee.DisplayName;
        ImageSource = employee.PhotoSource ?? string.Empty;
    }

    public EmployeeView Employee { get; }
    public bool CanEditName { get; }

    [ObservableProperty]
    private string _displayName = string.Empty;

    [ObservableProperty]
    private string _imageSource = string.Empty;

    public string Initials
    {
        get
        {
            var parts = DisplayName.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            return parts.Length == 0
                ? "?"
                : parts.Length == 1
                    ? parts[0][..1].ToUpperInvariant()
                    : string.Concat(parts.Take(2).Select(p => p[..1].ToUpperInvariant()));
        }
    }

    partial void OnDisplayNameChanged(string value) => OnPropertyChanged(nameof(Initials));

    public Bitmap? PhotoImage => ProductImageCache.Load(ImageSource);

    public bool HasPhoto => PhotoImage is not null;

    public string PhotoStatus => HasPhoto
        ? "Foto lista. Se guardará una copia en la central."
        : "Sin foto. Se muestra la inicial del nombre.";

    partial void OnImageSourceChanged(string value)
    {
        OnPropertyChanged(nameof(PhotoImage));
        OnPropertyChanged(nameof(HasPhoto));
        OnPropertyChanged(nameof(PhotoStatus));
    }

    [RelayCommand]
    private async Task PickPhotoAsync()
    {
        var path = await _pickPhoto();
        if (!string.IsNullOrWhiteSpace(path))
        {
            ImageSource = path;
        }
    }

    [RelayCommand]
    private void ClearPhoto() => ImageSource = string.Empty;

    public EmployeeProfileUpdateRequest BuildRequest()
        => new(
            Employee.Id,
            DisplayName.Trim(),
            string.IsNullOrWhiteSpace(ImageSource) ? null : ImageSource.Trim());
}
