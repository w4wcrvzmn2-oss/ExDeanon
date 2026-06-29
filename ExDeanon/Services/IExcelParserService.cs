using System.Collections.Generic;
using System.Threading.Tasks;
using ExDeanon.Models;

namespace ExDeanon.Services;

public interface IExcelParserService
{
    Task<IReadOnlyList<PriceRecord>> ParseAsync(IReadOnlyList<LoadedFile> files, DbfParseOptions options);
}
