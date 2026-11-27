namespace CyberCafe.Data;

public static class SettingKeys
{
    public const string Port = "Port";
    public const string AgentKey = "AgentKey";

    /// <summary>Clave larga de instalaciones anteriores; se acepta para no desconectar agentes ya configurados.</summary>
    public const string LegacyAgentKey = "AgentKeyLegacy";
    public const string StaffPasswordHash = "StaffPasswordHash";
    public const string OwnerPasswordHash = "OwnerPasswordHash";

    /// <summary>Imagen administrada del QR que se muestra al cobrar por transferencia.</summary>
    public const string QrPaymentImage = "QrPaymentImage";

    /// <summary>Logo administrado del negocio, visible en el acceso y en la barra lateral.</summary>
    public const string LogoImage = "LogoImage";

    /// <summary>Audio administrado que suena cuando un billar o una consola agota su tiempo.</summary>
    public const string AlarmSoundFile = "AlarmSoundFile";

    /// <summary>Evita volver a copiar los recursos incluidos si el dueño los quitó a propósito.</summary>
    public const string DefaultAssetsSeeded = "DefaultAssetsSeeded";
}
