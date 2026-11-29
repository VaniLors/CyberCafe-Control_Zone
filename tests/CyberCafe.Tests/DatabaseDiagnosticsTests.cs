using CyberCafe.Data;
using Microsoft.Data.Sqlite;

namespace CyberCafe.Tests;

public class DatabaseDiagnosticsTests
{
    [Fact]
    public void El_readonly_de_sqlite_se_vuelve_un_mensaje_accionable()
    {
        var directory = Path.Combine(
            Path.GetTempPath(),
            $"cybercafe-diag-{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, "cybercafe.db");
        File.WriteAllText(path, "base de prueba");

        try
        {
            var exception = new SqliteException("attempt to write a readonly database", 8);
            var message = DatabaseDiagnostics.FriendlyWriteError(
                exception,
                path,
                "el cierre del turno");

            Assert.Contains("solo lectura", message, StringComparison.OrdinalIgnoreCase);
            Assert.Contains(path, message, StringComparison.Ordinal);
            Assert.Contains("turno sigue abierto", message, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("atributo solo lectura", message, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("SQLite Error 8", message, StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void Detecta_readonly_anidado_y_deja_pasar_otros_errores()
    {
        var anidado = new Exception(
            "Error al guardar",
            new InvalidOperationException("attempt to write a readonly database"));
        Assert.True(DatabaseDiagnostics.IsReadOnlyError(anidado));

        var otro = new InvalidOperationException("_no es_ readonly");
        Assert.False(DatabaseDiagnostics.IsReadOnlyError(otro));
        Assert.Equal("_no es_ readonly", DatabaseDiagnostics.FriendlyWriteError(otro));
    }
}
