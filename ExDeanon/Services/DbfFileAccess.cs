using System;
using System.IO;
using System.Threading;

namespace ExDeanon.Services;

/// <summary>
/// Доступ к DBF, устойчивый к «файл используется».
/// Чтение — через снапшот с разделяемым доступом (FileShare.ReadWrite|Delete);
/// запись — тоже с разделяемым доступом и повторами.
/// Позволяет читать и обновлять файл, даже когда его держит открытым другой процесс
/// (аптечная программа, xStarter), если тот открыл файл не в эксклюзивном режиме.
/// </summary>
public static class DbfFileAccess
{
    private const FileShare Share = FileShare.ReadWrite | FileShare.Delete;

    /// <summary>Читает файл целиком, не мешая другим процессам держать его открытым.</summary>
    public static byte[] ReadAllBytesShared(string path)
    {
        using FileStream fs = new(path, FileMode.Open, FileAccess.Read, Share);
        using var ms = new MemoryStream();
        fs.CopyTo(ms);
        return ms.ToArray();
    }

    /// <summary>
    /// Копирует (возможно занятый) файл во временный, чтобы дальше открывать копию.
    /// Вызывающий обязан удалить временный файл после использования.
    /// </summary>
    public static string CopyToTempShared(string path)
    {
        string safeName = Path.GetFileName(path);
        if (string.IsNullOrWhiteSpace(safeName))
        {
            safeName = "file.dbf";
        }

        string tempPath = Path.Combine(Path.GetTempPath(), $"exdeanon_snap_{Guid.NewGuid():N}_{safeName}");
        byte[] data = ReadAllBytesShared(path);
        File.WriteAllBytes(tempPath, data);
        return tempPath;
    }

    /// <summary>Удаляет временный файл, не бросая исключений.</summary>
    public static void TryDeleteTemp(string? tempPath)
    {
        if (string.IsNullOrEmpty(tempPath))
        {
            return;
        }

        try
        {
            File.Delete(tempPath);
        }
        catch
        {
            // временный файл — не критично
        }
    }

    /// <summary>
    /// Пишет файл, не требуя эксклюзивного доступа; несколько попыток на случай короткой блокировки.
    /// Длина не меняется относительно данных, поэтому запись «поверх» безопасна по размеру.
    /// </summary>
    public static void WriteAllBytesShared(string path, byte[] data, int retries = 5)
    {
        IOException? last = null;
        for (int attempt = 0; attempt <= retries; attempt++)
        {
            try
            {
                using FileStream fs = new(path, FileMode.OpenOrCreate, FileAccess.Write, Share);
                fs.Position = 0;
                fs.Write(data, 0, data.Length);
                fs.SetLength(data.Length);
                fs.Flush(true);
                return;
            }
            catch (IOException ex)
            {
                last = ex;
                Thread.Sleep(150);
            }
            catch (UnauthorizedAccessException ex)
            {
                last = new IOException(ex.Message, ex);
                Thread.Sleep(150);
            }
        }

        throw last ?? new IOException($"Не удалось записать файл (занят другим процессом): {path}");
    }
}
