using Windows.Management.Deployment;

namespace WingetHelper.WinGet;

public static class InstalledCommunityIndex
{
    private const string PackageFamily = "Microsoft.Winget.Source_8wekyb3d8bbwe";

    public static string GetPath()
    {
        PackageManager manager = new();
        var packages = manager.FindPackagesForUser(string.Empty, PackageFamily).ToArray();
        if (packages.Length != 1)
        {
            throw new InvalidOperationException(
                "The official WinGet community index is not available. Run 'winget source update --name winget' and try again.");
        }

        string path = Path.Combine(packages[0].InstalledLocation.Path, "Public", "index.db");
        if (!File.Exists(path))
        {
            throw new FileNotFoundException(
                "The official WinGet community index is missing. Update the winget source and try again.", path);
        }

        return path;
    }
}
