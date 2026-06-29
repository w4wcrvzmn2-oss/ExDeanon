using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Avalonia.Controls;
using ExDeanon.Models;

namespace ExDeanon.Services;

public sealed record FagotUpdateResult(
    bool Success,
    string? BackupPath,
    int TotalRows,
    int UpdatedRows,
    string? ErrorMessage = null);

public interface IExcelExportService
{
    Task<string?> SaveReportAsync(Window owner, PricingReport report);
    Task<FagotUpdateResult> ApplyFagotSupplementInPlaceAsync(
        string sourceDbfPath,
        IReadOnlyList<string> priceColumns,
        string productNameColumn,
        string? productCodeColumn,
        int dbfCodePage,
        IReadOnlyList<PricingRow> reportRows,
        Func<PricingRow, decimal?>? priceSelector = null,
        string? destinationPath = null);
}
