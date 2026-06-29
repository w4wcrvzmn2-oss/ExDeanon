using System.Collections.Generic;
using System.Threading.Tasks;
using Avalonia.Controls;
using ExDeanon.Models;

namespace ExDeanon.Services;

public interface IFileLoaderService
{
    Task<IReadOnlyList<LoadedFile>> PickFilesAsync(Window owner);
}
