namespace OptimizadorBS.Core;

internal sealed record AppDefinition(string Id, string Name, string Reason, bool Recommended, string[] Processes);

internal sealed record ServiceDefinition(string Name, string Reason, bool Recommended);

/// <summary>Listas fijas de lo único que se puede cerrar o detener.</summary>
internal static class Catalog
{
    public const string SteamId = "steam";

    public static readonly IReadOnlyList<AppDefinition> Apps =
    [
        new(SteamId, "Steam", "Tienda de juegos. Se pausan sus descargas y el chat.", true, ["steam", "steamwebhelper"]),
        new("epic", "Epic Games", "Lanzador de juegos. Se pausan sus descargas.", true,
            ["EpicGamesLauncher", "EpicWebHelper", "EpicOnlineServicesUserHelper", "EOSOverlayRenderer-Win64-Shipping"]),
        new("riot", "Riot Client", "Lanzador de juegos de Riot. Tendrás que volver a abrirlo.", true,
            ["RiotClientServices", "RiotClientUx", "RiotClientUxRender"]),
        new("ea", "EA app", "Lanzador de juegos de EA. Se pausan sus descargas.", true, ["EADesktop", "EABackgroundService", "EALauncher"]),
        new("ubisoft", "Ubisoft Connect", "Lanzador de juegos de Ubisoft. Se pausan sus descargas.", true, ["upc", "UbisoftConnect"]),
        new("gog", "GOG Galaxy", "Lanzador de juegos. Se pausan sus descargas.", true, ["GalaxyClient"]),
        new("onedrive", "OneDrive", "Sincronización en la nube. Los archivos no se suben hasta que lo abras.", true, ["OneDrive", "OneDrive.Sync.Service"]),
        new("copilot", "Copilot", "Asistente de Microsoft. No podrás usarlo mientras esté cerrado.", true, ["Copilot", "M365Copilot"]),
        new("adobe", "Adobe Creative Cloud", "Servicios en segundo plano de Adobe. Se pausa su sincronización.", true, ["AdobeCollabSync", "Creative Cloud", "CCXProcess"]),
        new("teams", "Microsoft Teams", "Chat y reuniones. No recibirás avisos.", true, ["ms-teams"]),
        new("whatsapp", "WhatsApp", "Mensajería. No recibirás avisos de mensajes.", false, ["WhatsApp", "WhatsApp.Root"]),
        new("telegram", "Telegram", "Mensajería. No recibirás avisos de mensajes.", false, ["Telegram"]),
        new("gdrive", "Google Drive", "Sincronización en la nube. La unidad de Drive deja de estar disponible.", false, ["GoogleDriveFS"]),
        new("dropbox", "Dropbox", "Sincronización en la nube. Los archivos no se sincronizan.", false, ["Dropbox"]),
        new("phonelink", "Enlace Móvil", "Conexión con tu teléfono. No verás sus avisos en el PC.", false, ["PhoneExperienceHost"]),
        new("widgets", "Widgets", "Panel de noticias y el tiempo de Windows.", false, ["Widgets", "WidgetService"]),
    ];

    public static readonly IReadOnlyList<ServiceDefinition> Services =
    [
        new("DiagTrack", "Envía datos de diagnóstico a Microsoft.", true),
        new("SysMain", "Precarga programas en memoria y usa el disco en segundo plano.", true),
        new("WSearch", "Indexa archivos; las búsquedas serán más lentas mientras esté detenido.", true),
        new("Spooler", "Cola de impresión: no podrás imprimir.", false),
        new("MapsBroker", "Mapas sin conexión: no se actualizarán.", false),
        new("MySQL80", "Base de datos MySQL: los programas que la usen dejarán de funcionar.", false),
        new("MySQL", "Base de datos MySQL: los programas que la usen dejarán de funcionar.", false),
        new("MSSQL$SQLEXPRESS", "Base de datos SQL Server: los programas que la usen dejarán de funcionar.", false),
        new("WMPNetworkSvc", "Compartir multimedia de Windows Media Player por la red.", false),
    ];

    private static readonly ServiceDefinition PostgreSql =
        new("postgresql", "Base de datos PostgreSQL: los programas que la usen dejarán de funcionar.", false);

    public static ServiceDefinition? FindService(string name) =>
        Services.FirstOrDefault(s => s.Name.Equals(name, StringComparison.OrdinalIgnoreCase))
        ?? (IsPostgreSql(name) ? PostgreSql with { Name = name } : null);

    public static bool IsCatalogService(string name) => FindService(name) is not null;

    private static bool IsPostgreSql(string name) =>
        name.StartsWith("postgresql", StringComparison.OrdinalIgnoreCase)
        && name.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_' or '.');
}
