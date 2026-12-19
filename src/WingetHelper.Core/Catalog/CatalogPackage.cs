namespace WingetHelper.Core.Catalog;

public sealed record CatalogPackage(
    string Name,
    string Id,
    string Version,
    string Source,
    string? Match);

public sealed record CatalogSearchResult(
    IReadOnlyList<CatalogPackage> Packages,
    IReadOnlyList<string> Warnings);
