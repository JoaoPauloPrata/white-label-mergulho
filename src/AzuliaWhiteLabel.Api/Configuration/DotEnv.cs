namespace AzuliaWhiteLabel.Api.Configuration;

/// <summary>
/// Loads a local <c>.env</c> (KEY=VALUE per line) into the process environment for development.
/// Searches upward from the working directory. Variables already set in the environment win.
/// The file is git-ignored; <c>.env.example</c> lists the expected keys.
/// </summary>
internal static class DotEnv
{
    public static void Load()
    {
        var path = FindUpward(Directory.GetCurrentDirectory(), ".env");
        if (path is null) return;

        foreach (var rawLine in File.ReadAllLines(path))
        {
            var line = rawLine.Trim();
            if (line.Length == 0 || line.StartsWith('#')) continue;

            var separator = line.IndexOf('=');
            if (separator <= 0) continue;

            var key = line[..separator].Trim();
            var value = line[(separator + 1)..].Trim().Trim('"');

            if (Environment.GetEnvironmentVariable(key) is null)
                Environment.SetEnvironmentVariable(key, value);
        }
    }

    private static string? FindUpward(string directory, string fileName)
    {
        for (var current = new DirectoryInfo(directory); current is not null; current = current.Parent)
        {
            var candidate = Path.Combine(current.FullName, fileName);
            if (File.Exists(candidate)) return candidate;
        }

        return null;
    }
}
