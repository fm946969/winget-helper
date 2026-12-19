using WingetHelper.Core.Catalog;

namespace WingetHelper.WinGet;

public sealed class SourceCatalog(IPackageCatalog communityIndex, IPackageCatalog storeCatalog) : IPackageCatalog
{
    public Task<CatalogSearchResult> SearchAsync(
        string query,
        string source,
        bool exact,
        int limit,
        CancellationToken cancellationToken = default) =>
        source switch
        {
            "winget" => communityIndex.SearchAsync(query, source, exact, limit, cancellationToken),
            "msstore" => storeCatalog.SearchAsync(query, source, exact, limit, cancellationToken),
            _ => throw new ArgumentException("Source must be winget or msstore.", nameof(source))
        };
}
