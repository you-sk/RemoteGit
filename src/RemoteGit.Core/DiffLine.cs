using System.Text.RegularExpressions;

namespace RemoteGit.Core;

public sealed record DiffLine(int? Old, int? New, string Text)
{
    public bool Added => Old == null && New != null;
    public bool Removed => Old != null && New == null;

    public static List<DiffLine> Parse(string patch)
    {
        var lines = new List<DiffLine>();
        int before = 0, after = 0;
        bool inHunk = false;
        using var reader = new StringReader(patch);
        while (reader.ReadLine() is { } text)
        {
            if (lines.Count == 20000 || text.Length > 16384)
                return [new(null, null, "Diff too large to display.")];
            if (text.StartsWith("@@") || text.StartsWith("diff "))
            {
                var match = Regex.Match(text, @"^@@ -(\d+)(?:,\d+)? \+(\d+)(?:,\d+)? @@");
                inHunk = match.Success;
                if (inHunk)
                {
                    before = int.Parse(match.Groups[1].Value);
                    after = int.Parse(match.Groups[2].Value);
                }
            }
            lines.Add((inHunk ? text.FirstOrDefault() : '\0') switch
            {
                '+' => new(null, after++, text),
                '-' => new(before++, null, text),
                ' ' => new(before++, after++, text),
                _ => new(null, null, text)
            });
        }
        return lines;
    }
}
