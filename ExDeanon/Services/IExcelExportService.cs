using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Avalonia.Controls;
using ExDeanon.Models;

namespace ExDeanon.Services;

public sealed record OwnUpdateResult(
    bool Success,
    string? BackupPath,
    int TotalRows,
    int UpdatedRows,
    string? ErrorMessage = null);

public interface IExcelExportService
{
    Task<string?> SaveReportAsync(Window owner, PricingReport report);
    Task<OwnUpdateResult> ApplyOwnSupplementInPlaceAsync(
        string sourceDbfPath,
        IReadOnlyList<string> priceColumns,
        string productNameColumn,
        string? productCodeColumn,
        int dbfCodePage,
        IReadOnlyList<PricingRow> reportRows,
        Func<PricingRow, decimal?>? priceSelector = null,
        string? destinationPath = null);
}
