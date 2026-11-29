using Microsoft.Data.Sqlite;

namespace CyberCafe.Data;

/// <summary>
/// Convierte el error SQLITE_READONLY de SQLite en un mensaje que diga qué revisar.
/// La base no se abre en modo de solo lectura en el código: cuando aparece este error,
/// Windows (permisos, atributo o un programa externo) le quitó la escritura al archivo
/// o a la carpeta donde SQLite debe crear el journal.
/// </summary>
public static class DatabaseDiagnostics
{
    private const int SqliteReadOnly = 8;

    /// <summary>Detecta el error 8 de SQLite, incluso si viene dentro de otra excepción.</summary>
    public static bool IsReadOnlyError(Exception? exception)
    {
        while (exception is not null)
        {
            if (exception is SqliteException sqlite && sqlite.SqliteErrorCode == SqliteReadOnly)
            {
                return true;
            }

            if (exception.Message.Contains("readonly database", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            exception = exception.InnerException;
        }

        return false;
    }

    /// <summary>
    /// Mensaje para el usuario. No expone el error crudo de SQLite, pero sí la ruta
    /// exacta y el estado que se pudo comprobar en ese momento.
    /// </summary>
    public static string FriendlyWriteError(
        Exception exception,
        string? databasePath = null,
        string action = "el cambio")
    {
        if (!IsReadOnlyError(exception))
        {
            return exception.Message;
        }

        var path = databasePath ?? AppPaths.DatabasePath;

        return $"No se pudo guardar {action}: la base de datos está de solo lectura. " +
               $"El turno sigue abierto y no se perdió ninguna venta. Revisa {path}. " +
               $"{Inspect(path)} " +
               "Quita el atributo «Solo lectura» y da permiso de escritura a esa carpeta. " +
               "Si un antivirus, Copia Segura o una restauración reemplazó la base mientras el programa estaba abierto, " +
               "excluye la carpeta y vuelve a abrir la central.";
    }

    /// <summary>Estado mínimo de archivo y carpeta para incluir en el aviso y en el log.</summary>
    public static string Inspect(string databasePath)
    {
        try
        {
            var file = new FileInfo(databasePath);
            if (!file.Exists)
            {
                return $"Estado: no existe el archivo {databasePath}.";
            }

            var readOnly = (file.Attributes & FileAttributes.ReadOnly) != 0;
            var folder = file.DirectoryName ?? Path.GetDirectoryName(databasePath) ?? string.Empty;
            var folderWritable = CanWrite(folder);

            return $"Estado: archivo presente; atributo solo lectura: {YesNo(readOnly)}; carpeta escribible: {YesNo(folderWritable)}.";
        }
        catch (Exception ex)
        {
            return $"Estado: no se pudo revisar la base ({ex.Message}).";
        }
    }

    private static bool CanWrite(string folder)
    {
        if (string.IsNullOrWhiteSpace(folder) || !Directory.Exists(folder))
        {
            return false;
        }

        var probe = Path.Combine(folder, $".cybercafe-write-{Guid.NewGuid():N}");
        try
        {
            File.WriteAllText(probe, "ok");
            return true;
        }
        catch
        {
            return false;
        }
        finally
        {
            try
            {
                if (File.Exists(probe))
                {
                    File.Delete(probe);
                }
            }
            catch
            {
                // El archivo temporal es solo una prueba; si no se puede borrar, no afecta.
            }
        }
    }

    private static string YesNo(bool value) => value ? "sí" : "no";
}
