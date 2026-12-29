using System.Text.Json;

namespace RemoteGit.Core;

public sealed class Registrations(string file)
{
    private sealed record Settings(int Version, Repository[] Repositories, SshHost[]? Hosts = null, bool AutoRefresh = false);

    public static bool Contains(IEnumerable<Repository> repositories, Repository item) =>
        repositories.Any(r => r.HostId == item.HostId &&
            (item.HostId == null ? GitService.Paths : StringComparer.Ordinal).Equals(r.CommonDirectory, item.CommonDirectory));

    public Repository[] Load() => LoadWorkspace().Repositories;

    public (Repository[] Repositories, SshHost[] Hosts, bool AutoRefresh) LoadWorkspace()
    {
        if (!File.Exists(file)) return ([], [], false);
        var data = JsonSerializer.Deserialize<Settings>(File.ReadAllBytes(file));
        if (data is not { Version: 1 or 2, Repositories: not null } ||
            (data.Version == 1 && (data.Hosts != null || data.Repositories.Any(r => r?.HostId != null))) ||
            (data.Version == 2 && data.Hosts == null))
            throw new InvalidDataException("Unsupported or invalid repository settings.");
        var hosts = data.Hosts ?? [];
        Validate(data.Repositories, hosts);
        return (data.Repositories, hosts, data.Version == 2 && data.AutoRefresh);
    }

    private static void Validate(Repository[] repositories, SshHost[] hosts)
    {
        if (hosts.Any(h => h == null || h.Id == Guid.Empty || !SshHost.IsValid(h.Alias)) ||
            hosts.DistinctBy(h => h.Id).Count() != hosts.Length ||
            hosts.DistinctBy(h => h.Alias, StringComparer.OrdinalIgnoreCase).Count() != hosts.Length)
            throw new InvalidDataException("Invalid or duplicate SSH alias.");
        for (int i = 0; i < repositories.Length; i++)
        {
            var r = repositories[i];
            if (r == null || !GitService.Absolute(r.Anchor, r.HostId.HasValue) ||
                !GitService.Absolute(r.CommonDirectory, r.HostId.HasValue) ||
                (r.HostId != null && !hosts.Any(h => h.Id == r.HostId)) || Contains(repositories.Take(i), r))
                throw new InvalidDataException("Invalid or duplicate repository registration.");
        }
    }

    public void Save(Repository[] repositories, SshHost[]? hosts = null, bool autoRefresh = false)
    {
        hosts ??= [];
        Validate(repositories, hosts);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        var temp = file + "." + Guid.NewGuid() + ".tmp";
        try
        {
            File.WriteAllBytes(temp, JsonSerializer.SerializeToUtf8Bytes(new Settings(2, repositories, hosts, autoRefresh)));
            File.Move(temp, file, true);
        }
        finally { File.Delete(temp); }
    }
}
