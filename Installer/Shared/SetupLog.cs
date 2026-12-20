using System;
using System.IO;
using System.Text;

namespace SunoSync.Setup;

/// <summary>Registro mínimo de diagnóstico para instalaciones y desinstalaciones.</summary>
internal static class SetupLog
{
    private static readonly object Gate = new object();

    public static void Write(string message)
    {
        try
        {
            var path = SetupConstants.LogFilePath;
            var directory = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
            var line = "[" + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "] " + message + Environment.NewLine;
            lock (Gate) File.AppendAllText(path, line, Encoding.UTF8);
        }
        catch
        {
            // El registro nunca debe interrumpir una instalación.
        }
    }
}

internal sealed class SetupException : Exception
{
    public SetupException(string message) : base(message) { }
    public SetupException(string message, Exception innerException) : base(message, innerException) { }
}
