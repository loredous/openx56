namespace OpenX56.Core.Configuration;

/// <summary>Files that the user names, such as presets and mapping profiles.</summary>
internal static class NamedFiles
{
    private const int MaximumNameLength = 60;

    public static string PathFor(string folder, string name) => Path.Combine(folder, name.Trim() + ".json");

    /// <returns>Null when a file can have this name.</returns>
    public static string? FindNameProblem(string name, string kind) => name.Trim() switch
    {
        "" => $"Enter a name for the {kind}.",
        { Length: > MaximumNameLength } => $"The name can't be longer than {MaximumNameLength} characters.",
        var n when n.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 => "The name can't contain any of these: \\ / : * ? \" < > |",
        var n when n.StartsWith('.') || n.EndsWith('.') => "The name can't start or end with a period.",
        var n when IsReserved(n) => "Windows reserves that name. Choose another one.",
        _ => null,
    };

    /// <exception cref="IOException">It couldn't be saved, or it exists and <paramref name="replace"/> is false.</exception>
    public static void Save(string folder, string name, string contents, bool replace)
    {
        Directory.CreateDirectory(folder);
        // Write a separate file first, so that a failure can't damage an existing one.
        var temporary = Path.Combine(folder, $"{Guid.NewGuid():N}.tmp");
        try
        {
            File.WriteAllText(temporary, contents);
            File.Move(temporary, PathFor(folder, name), replace);
        }
        finally { File.Delete(temporary); }
    }

    private static bool IsReserved(string name)
    {
        var stem = name.Split('.')[0].Trim().ToUpperInvariant();
        return stem is "CON" or "PRN" or "AUX" or "NUL" || (stem.Length == 4 && stem[..3] is ("COM" or "LPT") && char.IsDigit(stem[3]));
    }
}
