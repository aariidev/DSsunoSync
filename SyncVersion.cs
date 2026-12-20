using System.Reflection;

namespace ArideevSunoPresence;

/// <summary>
/// Versión centralizada de SunoSync.
/// El archivo "syncversion" de la raíz es la única fuente: el .csproj lo lee al compilar
/// y lo inyecta en la versión del ensamblado, que es la que expone <see cref="syncV"/>.
/// </summary>
public static class SyncVersion
{
    /// <summary>Versión actual de SunoSync (por ejemplo, "1.2.3").</summary>
    public static readonly string syncV = Resolve();

    /// <summary>Versión actual normalizada a Major.Minor.Build.</summary>
    public static Version Current => Parse(syncV);

    private static string Resolve()
    {
        var version = typeof(SyncVersion).Assembly.GetName().Version ?? new Version(0, 0, 0);
        return $"{version.Major}.{version.Minor}.{Math.Max(0, version.Build)}";
    }

    private static Version Parse(string value) =>
        Version.TryParse(value, out var version)
            ? new Version(version.Major, version.Minor, Math.Max(0, version.Build))
            : new Version(0, 0, 0);
}
