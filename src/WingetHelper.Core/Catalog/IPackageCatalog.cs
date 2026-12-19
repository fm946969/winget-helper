namespace WingetHelper.Core.Catalog;

public interface IPackageCatalog
{
    Task<CatalogSearchResult> SearchAsync(
        string query,
        string source,
        bool exact,
        int limit,
        CancellationToken cancellationToken = default);
}
