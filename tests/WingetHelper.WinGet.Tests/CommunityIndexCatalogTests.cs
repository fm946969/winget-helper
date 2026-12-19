using Microsoft.Data.Sqlite;
using WingetHelper.Core.Catalog;

namespace WingetHelper.WinGet.Tests;

public sealed class CommunityIndexCatalogTests : IDisposable
{
    private readonly string directory = Path.Combine(Path.GetTempPath(), $"WingetHelper.Tests-{Guid.NewGuid():N}");
    private readonly string indexPath;

    public CommunityIndexCatalogTests()
    {
        Directory.CreateDirectory(directory);
        indexPath = Path.Combine(directory, "index.db");
    }

    [Fact]
    public async Task SearchesNamesIdsAndMonikersWithoutWildcardInterpretation()
    {
        CreateIndex();
        CommunityIndexCatalog catalog = new(() => indexPath);

        CatalogSearchResult byName = await catalog.SearchAsync("示例", "winget", false, 100);
        CatalogSearchResult byMoniker = await catalog.SearchAsync("ARCHIVE", "winget", false, 100);
        CatalogSearchResult byId = await catalog.SearchAsync("example.", "winget", false, 100);
        CatalogSearchResult wildcard = await catalog.SearchAsync("%", "winget", false, 100);

        Assert.Equal("Example.Unicode", Assert.Single(byName.Packages).Id);
        Assert.Equal("Example.Archiver", Assert.Single(byMoniker.Packages).Id);
        Assert.Equal(2, byId.Packages.Count);
        Assert.Empty(wildcard.Packages);
    }

    [Fact]
    public async Task ExactSearchMatchesOnlyIdsAndHonorsLimit()
    {
        CreateIndex();
        CommunityIndexCatalog catalog = new(() => indexPath);

        var exact = await catalog.SearchAsync("EXAMPLE.ARCHIVER", "winget", true, 100);
        var notId = await catalog.SearchAsync("archive", "winget", true, 100);
        var limited = await catalog.SearchAsync("example", "winget", false, 1);

        Assert.Equal("Example.Archiver", Assert.Single(exact.Packages).Id);
        Assert.Empty(notId.Packages);
        Assert.Single(limited.Packages);
    }

    [Fact]
    public async Task RejectsUnsupportedSchemaWithoutCreatingAnIndex()
    {
        using (SqliteConnection connection = new($"Data Source={indexPath};Pooling=False"))
        {
            connection.Open();
            using SqliteCommand command = connection.CreateCommand();
            command.CommandText = "CREATE TABLE packages (id TEXT)";
            command.ExecuteNonQuery();
        }

        CommunityIndexCatalog catalog = new(() => indexPath);
        InvalidDataException error = await Assert.ThrowsAsync<InvalidDataException>(
            () => catalog.SearchAsync("example", "winget", false, 100));

        Assert.Contains("unsupported schema", error.Message);
        CommunityIndexCatalog missing = new(() => Path.Combine(directory, "missing.db"));
        await Assert.ThrowsAsync<SqliteException>(() => missing.SearchAsync("example", "winget", false, 100));
        Assert.False(File.Exists(Path.Combine(directory, "missing.db")));
    }

    [Fact]
    public async Task CancellationIsRespected()
    {
        CommunityIndexCatalog catalog = new(() => throw new InvalidOperationException("Should not access the index."));
        using CancellationTokenSource cancellation = new();
        cancellation.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => catalog.SearchAsync("example", "winget", false, 100, cancellation.Token));
    }

    private void CreateIndex()
    {
        using SqliteConnection connection = new($"Data Source={indexPath};Pooling=False");
        connection.Open();
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = """
            CREATE TABLE packages (id TEXT NOT NULL, name TEXT NOT NULL, moniker TEXT, latest_version TEXT NOT NULL);
            INSERT INTO packages VALUES ('Example.Archiver', 'Archiver', 'archive', '1.2');
            INSERT INTO packages VALUES ('Example.Unicode', '示例应用', NULL, '2.0');
            INSERT INTO packages VALUES ('Other.Tool', 'Other Tool', 'None', '3.0');
            """;
        command.ExecuteNonQuery();
    }

    public void Dispose()
    {
        if (File.Exists(indexPath))
        {
            File.Delete(indexPath);
        }
        Directory.Delete(directory);
    }
}
