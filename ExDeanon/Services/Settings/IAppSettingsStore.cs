using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using ExDeanon.Models;

namespace ExDeanon.Services.Settings;

public interface IAppSettingsStore
{
    Task LoadIntoAsync(DbfColumnSettings target, CancellationToken cancellationToken = default);

    Task SaveAsync(DbfColumnSettings source, CancellationToken cancellationToken = default);

    /// <summary>Экспорт источников FTP в отдельный JSON-файл.</summary>
    Task ExportSourcesAsync(IReadOnlyList<FtpPricelistSource> sources, string path);

    /// <summary>Импорт источников FTP из JSON-файла.</summary>
    Task<IReadOnlyList<FtpPricelistSource>> ImportSourcesAsync(string path);
}
