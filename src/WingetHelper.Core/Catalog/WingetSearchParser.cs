using System.Text.RegularExpressions;

namespace WingetHelper.Core.Catalog;

public static partial class WingetSearchParser
{
    public static CatalogSearchResult Parse(string output, string requestedSource)
    {
        ArgumentNullException.ThrowIfNull(output);
        ArgumentException.ThrowIfNullOrWhiteSpace(requestedSource);

        string[] lines = AnsiEscape().Replace(output, "").Replace("\r", "").Split('\n');
        int headerIndex = Array.FindIndex(lines, line => Header().IsMatch(line));
        if (headerIndex < 0)
        {
            if (lines.Any(line => line.Trim().Equals(
                "No package found matching input criteria.", StringComparison.OrdinalIgnoreCase)
                || line.Trim().Equals("No installed package found matching input criteria.", StringComparison.OrdinalIgnoreCase)))
            {
                return new([], []);
            }

            return new([], ["Could not find a recognized winget search table."]);
        }

        Match header = Header().Match(lines[headerIndex]);
        int idColumn = header.Groups["id"].Index;
        int versionColumn = header.Groups["version"].Index;
        bool hasSource = header.Groups["source"].Success;
        int separator = headerIndex + 1;
        while (separator < lines.Length && string.IsNullOrWhiteSpace(lines[separator]))
        {
            separator++;
        }

        if (separator >= lines.Length || !Separator().IsMatch(lines[separator].Trim()))
        {
            return new([], ["Could not find the winget search table separator."]);
        }

        List<CatalogPackage> packages = [];
        List<string> warnings = [];
        foreach (string line in lines.Skip(separator + 1))
        {
            if (string.IsNullOrWhiteSpace(line))
            {
                continue;
            }

            Match separated = SeparatedRow().Match(line);
            string name;
            Match fields;
            if (separated.Success && separated.Groups["id"].Index < versionColumn)
            {
                name = separated.Groups["name"].Value.Trim();
                fields = separated;
            }
            else
            {
                int idStart = Math.Min(idColumn, line.Length);
                while (idStart > 0 && idStart < line.Length &&
                       !char.IsWhiteSpace(line[idStart]) && !char.IsWhiteSpace(line[idStart - 1]))
                {
                    idStart--;
                }
                while (idStart < line.Length && char.IsWhiteSpace(line[idStart]))
                {
                    idStart++;
                }

                name = line[..idStart].Trim();
                fields = RowFields().Match(line[idStart..].Trim());
            }

            if (name.Length == 0 || !fields.Success)
            {
                warnings.Add($"Could not parse search row: {line.Trim()}");
                continue;
            }

            string remainder = fields.Groups["remainder"].Value.Trim();
            string source = requestedSource;
            string? match = null;
            if (hasSource)
            {
                int lastSpace = remainder.LastIndexOf(' ');
                if (remainder.Length == 0)
                {
                    warnings.Add($"Missing source in search row: {line.Trim()}");
                    continue;
                }

                source = remainder[(lastSpace + 1)..];
                match = lastSpace < 0 ? null : remainder[..lastSpace].Trim();
            }
            else if (remainder.Length > 0)
            {
                match = remainder;
            }

            packages.Add(new(name, fields.Groups["id"].Value, fields.Groups["version"].Value,
                source, string.IsNullOrEmpty(match) ? null : match));
        }

        return new(packages, warnings);
    }

    [GeneratedRegex(@"\x1B\[[0-9;?]*[A-Za-z]")]
    private static partial Regex AnsiEscape();

    [GeneratedRegex(@"^\s*Name\s+(?<id>Id)\s+(?<version>Version)(?:\s+(?:Match|Available))?(?:\s+(?<source>Source))?\s*$",
        RegexOptions.IgnoreCase)]
    private static partial Regex Header();

    [GeneratedRegex(@"^-{10,}$")]
    private static partial Regex Separator();

    [GeneratedRegex(@"^(?<id>[A-Za-z0-9][A-Za-z0-9._+\-]*)\s+(?<version>(?:[<>]=?\s+)?\S+)(?:\s+(?<remainder>.*))?$")]
    private static partial Regex RowFields();

    [GeneratedRegex(@"^(?<name>.+?)\s{2,}(?<id>[A-Za-z0-9][A-Za-z0-9._+\-]*)\s+(?<version>(?:[<>]=?\s+)?\S+)(?:\s+(?<remainder>.*))?$")]
    private static partial Regex SeparatedRow();
}
