using System;
using System.IO;
using System.Text;

namespace SunoSync.Setup;

/// <summary>Registro mínimo de diagnóstico para instalaciones y desinstalaciones.</summary>
internal static class SetupLog
{
    private static readonly object Gate = new object();
    public static event Action<string> LineWritten;

    public static void Write(string message)
    {
        var line = "[" + DateTime.Now.ToString("HH:mm:ss") + "] " + message;
        try
        {
            var path = SetupConstants.LogFilePath;
            var directory = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
            lock (Gate) File.AppendAllText(path, "[" + DateTime.Now.ToString("yyyy-MM-dd ") + line.Substring(1) + Environment.NewLine, Encoding.UTF8);
        }
        catch
        {
            // El registro nunca debe interrumpir una instalación.
        }

        try { LineWritten?.Invoke(line); }
        catch
        {
            // La consola visual tampoco debe interrumpir la instalación.
        }
    }
}

internal sealed class SetupException : Exception
{
    public SetupException(string message) : base(message) { }
    public SetupException(string message, Exception innerException) : base(message, innerException) { }
}
