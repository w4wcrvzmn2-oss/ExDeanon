using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using ExDeanon.Models;

namespace ExDeanon.Services.Ftp;

public interface IFtpCatalogMergeService
{
    /// <summary>
    /// Скачивает DBF с каждого настроенного FTP, читает строки по колонкам источника,
    /// объединяет в <see cref="DbfColumnSettings.FtpUnifiedPrepList"/> без дублей по наименованию
    /// и возвращает записи цен поставщиков для расчёта (как при загрузке DBF с FTP).
    /// </summary>
    Task<IReadOnlyList<PriceRecord>> MergeAsync(
        DbfColumnSettings settings,
        IProgress<string>? progress,
        CancellationToken cancellationToken = default);
}
