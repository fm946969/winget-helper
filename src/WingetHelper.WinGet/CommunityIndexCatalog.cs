using Microsoft.Data.Sqlite;
using WingetHelper.Core.Catalog;

namespace WingetHelper.WinGet;

public sealed class CommunityIndexCatalog(Func<string> getIndexPath) : IPackageCatalog
{
    public Task<CatalogSearchResult> SearchAsync(
        string query,
        string source,
        bool exact,
        int limit,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(query);
        if (source != "winget")
        {
            throw new ArgumentException("The community index supports only the winget source.", nameof(source));
        }
        ArgumentOutOfRangeException.ThrowIfLessThan(limit, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(limit, 1000);

        return Task.Run(() => Search(query.Trim(), exact, limit, cancellationToken), cancellationToken);
    }

    private CatalogSearchResult Search(string query, bool exact, int limit, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        string path = getIndexPath();
        using SqliteConnection connection = new(new SqliteConnectionStringBuilder
        {
            DataSource = path,
            Mode = SqliteOpenMode.ReadOnly,
            Pooling = false
        }.ToString());
        connection.Open();

        using SqliteCommand schema = connection.CreateCommand();
        schema.CommandText = "PRAGMA table_info(packages)";
        HashSet<string> columns = new(StringComparer.OrdinalIgnoreCase);
        using (SqliteDataReader reader = schema.ExecuteReader())
        {
            while (reader.Read())
            {
                columns.Add(reader.GetString(1));
            }
        }
        if (!new[] { "id", "name", "moniker", "latest_version" }.All(columns.Contains))
        {
            throw new InvalidDataException(
                "The installed WinGet community index has an unsupported schema. Update WinGet or its sources.");
        }

        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = "SELECT id, name, moniker, latest_version FROM packages ORDER BY id COLLATE NOCASE";
        using SqliteDataReader rows = command.ExecuteReader();
        List<CatalogPackage> packages = [];
        while (rows.Read())
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (rows.IsDBNull(0) || rows.IsDBNull(1) || rows.IsDBNull(3))
            {
                throw new InvalidDataException("The installed WinGet community index contains an incomplete package.");
            }

            string id = rows.GetString(0);
            string name = rows.GetString(1);
            string? moniker = rows.IsDBNull(2) ? null : rows.GetString(2);
            if (string.Equals(moniker, "None", StringComparison.OrdinalIgnoreCase))
            {
                moniker = null;
            }

            bool matches = exact
                ? id.Equals(query, StringComparison.OrdinalIgnoreCase)
                : id.Contains(query, StringComparison.OrdinalIgnoreCase)
                  || name.Contains(query, StringComparison.OrdinalIgnoreCase)
                  || (moniker?.Contains(query, StringComparison.OrdinalIgnoreCase) ?? false);
            if (!matches)
            {
                continue;
            }

            string? match = !exact && moniker?.Contains(query, StringComparison.OrdinalIgnoreCase) == true
                ? $"Moniker: {moniker}"
                : null;
            packages.Add(new(name, id, rows.GetString(3), "winget", match));
            if (packages.Count == limit)
            {
                break;
            }
        }

        return new(packages, []);
    }
}
