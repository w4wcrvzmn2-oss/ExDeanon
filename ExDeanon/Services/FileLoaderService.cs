using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Platform.Storage;
using ExDeanon.Models;

namespace ExDeanon.Services;

public sealed class FileLoaderService : IFileLoaderService
{
    public async Task<IReadOnlyList<LoadedFile>> PickFilesAsync(Window owner)
    {
        IReadOnlyList<IStorageFile> files = await owner.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            AllowMultiple = true,
            Title = "Выберите DBF (Фагот; остальное — внешние прайсы)",
            FileTypeFilter =
            [
                new FilePickerFileType("DBF files")
                {
                    Patterns = ["*.dbf"]
                },
                new FilePickerFileType("All files")
                {
                    Patterns = ["*.*"]
                }
            ]
        });

        return files
            .Select(file =>
            {
                string name = file.Name;
                string path = file.TryGetLocalPath() ?? file.Name;
                string listName = Path.GetFileNameWithoutExtension(file.Name);
                PriceSourceType type = InferSourceType(name);
                return new LoadedFile
                {
                    FileName = name,
                    FullPath = path,
                    PriceListName = listName,
                    SourceType = type,
                    FtpSourceLabel = type == PriceSourceType.FtpSupplier ? listName : null
                };
            })
            .ToList();
    }

    private static PriceSourceType InferSourceType(string fileName)
    {
        string normalized = fileName.Trim().ToLowerInvariant();

        string[] fagotKeys = ["fagot", "фагот", "afarma", "афарма", "фармснаб", "pharmsnab"];
        if (fagotKeys.Any(key => normalized.Contains(key)))
        {
            return PriceSourceType.Fagot;
        }

        string[] ftpKeys = ["ftp_", "ftp-", "_ftp"];
        if (ftpKeys.Any(key => normalized.Contains(key)))
        {
            return PriceSourceType.FtpSupplier;
        }

        return PriceSourceType.Competitor;
    }
}
