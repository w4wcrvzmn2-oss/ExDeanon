using System;
using System.IO;

namespace ExDeanon;

internal static class StartupCrashLog
{
    private static readonly object Gate = new();

    internal static void Write(Exception ex, string? context = null)
    {
        try
        {
            lock (Gate)
            {
                string dir = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "ExDeanon");
                Directory.CreateDirectory(dir);
                string path = Path.Combine(dir, "startup-error.txt");
                string head = $"[{DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss zzz}] {context ?? "Ошибка"}\r\n";
                File.AppendAllText(path, head + ex + "\r\n---\r\n");
            }
        }
        catch
        {
            // не мешаем завершению процесса
        }
    }
}
