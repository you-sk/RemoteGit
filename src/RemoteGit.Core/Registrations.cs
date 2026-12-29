using System.Text.Json;

namespace RemoteGit.Core;

public sealed class Registrations(string file)
{
    private sealed record Settings(int Version, Repository[] Repositories);

    public static bool Contains(IEnumerable<Repository> repositories, Repository item) =>
        repositories.Any(r => GitService.Paths.Equals(r.CommonDirectory, item.CommonDirectory));

    public Repository[] Load()
    {
        if (!File.Exists(file)) return [];
        var data = JsonSerializer.Deserialize<Settings>(File.ReadAllBytes(file));
        if (data is not { Version: 1, Repositories: not null } ||
            data.Repositories.Any(r => r == null || !Path.IsPathFullyQualified(r.Anchor ?? "") ||
                !Path.IsPathFullyQualified(r.CommonDirectory ?? "")) ||
            data.Repositories.Select(r => r.CommonDirectory).Distinct(GitService.Paths).Count() != data.Repositories.Length)
            throw new InvalidDataException("Unsupported or invalid repository settings.");
        return data.Repositories;
    }

    public void Save(Repository[] repositories)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        var temp = file + "." + Guid.NewGuid() + ".tmp";
        try
        {
            File.WriteAllBytes(temp, JsonSerializer.SerializeToUtf8Bytes(new Settings(1, repositories)));
            File.Move(temp, file, true);
        }
        finally { File.Delete(temp); }
    }
}
