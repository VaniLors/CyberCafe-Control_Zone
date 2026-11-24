namespace CyberCafe.Data;

public static class AppPaths
{
    /// <summary>
    /// Carpeta de datos. Se puede cambiar con la variable de entorno CYBERCAFE_DATA_DIR
    /// (útil para pruebas o para llevar la base a otro disco).
    /// </summary>
    public static string DataDirectory
    {
        get
        {
            var custom = Environment.GetEnvironmentVariable("CYBERCAFE_DATA_DIR");
            if (!string.IsNullOrWhiteSpace(custom))
            {
                Directory.CreateDirectory(custom);
                return custom;
            }

            string path;
            if (OperatingSystem.IsWindows())
            {
                path = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
                    "CyberCafe");
            }
            else
            {
                var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
                path = Path.Combine(home, ".local", "share", "CyberCafe");
            }

            Directory.CreateDirectory(path);
            return path;
        }
    }

    public static string DatabasePath => Path.Combine(DataDirectory, "cybercafe.db");

    /// <summary>Carpeta de imágenes de productos administradas por el sistema.</summary>
    public static string ProductImagesDirectory
    {
        get
        {
            var path = Path.Combine(DataDirectory, "images", "products");
            Directory.CreateDirectory(path);
            return path;
        }
    }

    public static string LogsDirectory
    {
        get
        {
            var path = Path.Combine(DataDirectory, "logs");
            Directory.CreateDirectory(path);
            return path;
        }
    }
}
