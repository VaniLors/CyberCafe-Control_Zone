using System.Text.Json;
using CyberCafe.Data;

namespace CyberCafe.Desktop.Services;

/// <summary>
/// Recuerda el último perfil usado en la central. Así, al reabrir el programa después
/// de cerrarlo con la X o desde la bandeja, no vuelve a pedir la contraseña.
/// El botón «Cerrar sesión» sí borra este dato.
/// </summary>
public sealed class DesktopSessionStore
{
    private readonly object _sync = new();
    private readonly string _filePath;

    public DesktopSessionStore(string? baseDirectory = null)
    {
        var root = baseDirectory ?? AppPaths.DataDirectory;
        _filePath = Path.Combine(root, "central.session.json");
    }

    public string FilePath => _filePath;

    public int? Load()
    {
        try
        {
            lock (_sync)
            {
                if (!File.Exists(_filePath))
                {
                    return null;
                }

                var data = JsonSerializer.Deserialize<SessionFile>(File.ReadAllText(_filePath));
                return data?.EmployeeId is > 0 ? data.EmployeeId : null;
            }
        }
        catch
        {
            // Un archivo dañado no debe impedir el ingreso.
            return null;
        }
    }

    public void Save(int employeeId)
    {
        try
        {
            lock (_sync)
            {
                var directory = Path.GetDirectoryName(_filePath);
                if (!string.IsNullOrWhiteSpace(directory))
                {
                    Directory.CreateDirectory(directory);
                }

                File.WriteAllText(
                    _filePath,
                    JsonSerializer.Serialize(new SessionFile { EmployeeId = employeeId }));
            }
        }
        catch
        {
            // Si no se puede guardar, simplemente se volverá a pedir la clave.
        }
    }

    public void Clear()
    {
        try
        {
            lock (_sync)
            {
                if (File.Exists(_filePath))
                {
                    File.Delete(_filePath);
                }
            }
        }
        catch
        {
            // Nada que hacer: el perfil seguirá igual en memoria hasta el cierre.
        }
    }

    private sealed class SessionFile
    {
        public int? EmployeeId { get; set; }
    }
}
