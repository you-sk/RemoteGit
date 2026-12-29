using System.Text;

namespace RemoteGit.Core;

public sealed record Worktree(string Path, string? Head, string? Branch, bool Main,
    bool Detached, bool Locked, bool Prunable, bool Bare);

public enum ChangeKind { Conflicted, Staged, Unstaged, Untracked }

public sealed record Change(string Path, ChangeKind Kind, string Code, string? Original = null);

public sealed record GitStatus(string Branch, string? Head, string? Upstream, int? Ahead, int? Behind,
    IReadOnlyList<Change> Changes)
{
    public string Warning { get; init; } = "";
    public bool IsClean => Changes.Count == 0 && Warning.Length == 0;
    public int Count => Changes.Select(c => c.Path).Distinct().Count();
}

public static class Porcelain
{
    private static readonly UTF8Encoding Utf8 = new(false, true);

    public static string Decode(ReadOnlySpan<byte> bytes)
    {
        try { return Utf8.GetString(bytes); }
        catch (DecoderFallbackException) { throw new InvalidDataException("Unsupported encoding. Expected UTF-8."); }
    }

    private static IEnumerable<string> Records(byte[] data)
    {
        int start = 0;
        while (start < data.Length)
        {
            int end = Array.IndexOf(data, (byte)0, start);
            if (end < 0) throw new InvalidDataException("Incomplete Git record.");
            yield return Decode(data.AsSpan(start, end - start));
            start = end + 1;
        }
    }

    private static bool IsObjectId(string value) =>
        value.Length is 40 or 64 && value.All(char.IsAsciiHexDigit);

    public static List<Worktree> Worktrees(byte[] bytes, bool remote = false)
    {
        var result = new List<Worktree>();
        Worktree? current = null;
        foreach (var line in Records(bytes))
        {
            var parts = line.Split(' ', 2);
            if (parts[0] == "worktree" && parts.Length == 2 && current == null)
            {
                if (!GitService.Absolute(parts[1], remote))
                    throw new InvalidDataException("Expected an absolute worktree path.");
                current = new(remote ? parts[1] : Path.GetFullPath(parts[1]), null, null, result.Count == 0, false, false, false, false);
                continue;
            }
            if (current == null) throw new InvalidDataException("Invalid worktree record.");
            switch (parts[0])
            {
                case "":
                    if (!current.Bare && (current.Head == null || current.Detached == (current.Branch != null)))
                        throw new InvalidDataException("Missing or conflicting worktree state.");
                    result.Add(current);
                    current = null;
                    break;
                case "HEAD":
                    if (parts.Length != 2 || !IsObjectId(parts[1]))
                        throw new InvalidDataException("Invalid worktree HEAD.");
                    current = current with { Head = parts[1] };
                    break;
                case "branch":
                    const string prefix = "refs/heads/";
                    if (parts.Length != 2 || !parts[1].StartsWith(prefix, StringComparison.Ordinal) || parts[1] == prefix)
                        throw new InvalidDataException("Invalid worktree branch.");
                    current = current with { Branch = parts[1][prefix.Length..] };
                    break;
                case "detached": current = current with { Detached = true }; break;
                case "locked": current = current with { Locked = true }; break;
                case "prunable": current = current with { Prunable = true }; break;
                case "bare": current = current with { Bare = true }; break;
            }
        }
        if (current != null || result.Count == 0) throw new InvalidDataException("Incomplete worktree list.");
        return result;
    }

    public static GitStatus Status(byte[] bytes)
    {
        string? branch = null, head = null, upstream = null;
        int? ahead = null, behind = null;
        var changes = new List<Change>();
        using var records = Records(bytes).GetEnumerator();
        while (records.MoveNext())
        {
            string line = records.Current;
            if (line.StartsWith("# "))
            {
                var header = line.Split(' ', 3);
                if (header.Length != 3) continue;
                switch (header[1])
                {
                    case "branch.head": branch = header[2]; break;
                    case "branch.oid": head = header[2]; break;
                    case "branch.upstream": upstream = header[2]; break;
                    case "branch.ab":
                        var counts = header[2].Split(' ');
                        if (counts.Length == 2 && int.TryParse(counts[0], out int a) && int.TryParse(counts[1], out int b))
                            (ahead, behind) = (a, -b);
                        break;
                }
                continue;
            }
            if (line.StartsWith("? "))
            {
                changes.Add(new(line[2..], ChangeKind.Untracked, "?"));
                continue;
            }
            int length = line.FirstOrDefault() switch
            {
                '1' => 9, '2' => 10, 'u' => 11,
                _ => throw new InvalidDataException("Unknown status record.")
            };
            var fields = line.Split(' ', length);
            if (fields.Length != length || fields[1].Length != 2 || fields[^1].Length == 0)
                throw new InvalidDataException("Invalid status record.");
            string xy = fields[1], path = fields[^1];
            string? original = null;
            if (line[0] == '2')
                original = records.MoveNext() ? records.Current : throw new InvalidDataException("Missing rename source.");
            if (line[0] == 'u')
            {
                changes.Add(new(path, ChangeKind.Conflicted, xy));
                continue;
            }
            if (xy[0] != '.') changes.Add(new(path, ChangeKind.Staged, xy[..1], xy[0] is 'R' or 'C' ? original : null));
            if (xy[1] != '.') changes.Add(new(path, ChangeKind.Unstaged, xy[1..], xy[1] is 'R' or 'C' ? original : null));
        }
        if (string.IsNullOrEmpty(branch) || head == null || (head != "(initial)" && !IsObjectId(head)))
            throw new InvalidDataException("Invalid or missing branch status.");
        return new(branch, head == "(initial)" ? null : head, upstream, ahead, behind, changes);
    }
}
