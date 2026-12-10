namespace AzuliaWhiteLabel.Api.Tests.Infrastructure;

internal static class RepositoryPaths
{
    public static string MigrationsDirectory { get; } = Path.Combine(FindRoot(), "db", "migrations");

    // The repository root is the directory that holds the solution file.
    private static string FindRoot()
    {
        for (var current = new DirectoryInfo(AppContext.BaseDirectory); current is not null; current = current.Parent)
        {
            if (File.Exists(Path.Combine(current.FullName, "AzuliaWhiteLabel.sln")))
                return current.FullName;
        }

        throw new InvalidOperationException("Repository root (AzuliaWhiteLabel.sln) not found.");
    }
}
