namespace ArideevSunoPresence;

public static class AriMessages
{
    public static string Error(string details)
    {
        var clean = Clean(details);
        return clean.StartsWith("Ari,", StringComparison.OrdinalIgnoreCase)
            ? clean
            : $"Ari, esto no funciona: {clean}";
    }

    public static string Success(string message) =>
        $"¡Listo, Ari! {Capitalize(Clean(message))}";

    public static string Note(string message) =>
        $"Ari, {LowercaseInitial(Clean(message))}";

    public static string ForStatus(string message)
    {
        if (message.StartsWith("Ari,", StringComparison.OrdinalIgnoreCase)
            || message.StartsWith("¡Listo, Ari!", StringComparison.OrdinalIgnoreCase))
            return message;

        var normalized = message.ToLowerInvariant();
        if (normalized.Contains("error", StringComparison.Ordinal)
            || normalized.Contains("no se pudo", StringComparison.Ordinal)
            || normalized.Contains("no pudo", StringComparison.Ordinal)
            || normalized.Contains("falta un", StringComparison.Ordinal)
            || normalized.Contains("desconectado", StringComparison.Ordinal)
            || normalized.Contains("rechaz", StringComparison.Ordinal)
            || normalized.Contains("inválido", StringComparison.Ordinal)
            || normalized.Contains("bloquead", StringComparison.Ordinal))
            return Error(message);

        if (normalized.Contains("actualizado", StringComparison.Ordinal)
            || normalized.Contains("conectado", StringComparison.Ordinal)
            || normalized.Contains("aceptó", StringComparison.Ordinal)
            || normalized.Contains("completada", StringComparison.Ordinal)
            || normalized.Contains("restaurada", StringComparison.Ordinal))
            return Success(message);

        return Note(message);
    }

    private static string Clean(string value) =>
        string.IsNullOrWhiteSpace(value)
            ? "algo salió mal"
            : value.Replace('\r', ' ').Replace('\n', ' ').Trim();

    private static string Capitalize(string value) =>
        value.Length == 0 ? value : char.ToUpperInvariant(value[0]) + value[1..];

    private static string LowercaseInitial(string value) =>
        value.Length == 0 ? value : char.ToLowerInvariant(value[0]) + value[1..];
}
