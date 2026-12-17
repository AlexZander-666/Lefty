using System;
using System.IO;
using System.Text.Json;

namespace Luobi;

internal sealed record LinkDownloadSettings(int MaxHeight = 0, string? Folder = null)
{
    // Window self-tests share preferences only for the life of the test process.
    private static LinkDownloadSettings testSettings = new();
#if WINDOWS
    private static string FilePath => Path.Combine(Environment.GetFolderPath(
        Environment.SpecialFolder.LocalApplicationData), "Luobi", "link-download.json");
#endif

    internal static bool Supported(int height) => height is 0 or 2160 or 1440 or 1080 or 720 or 480;

    private bool Valid => Supported(MaxHeight) && (Folder == null ||
        Folder.Length is >= 2 and <= 32767 && Path.IsPathFullyQualified(Folder) &&
        !Folder.StartsWith(@"\\?\", StringComparison.Ordinal) && !Folder.StartsWith(@"\\.\", StringComparison.Ordinal) &&
        Folder.IndexOfAny(Path.GetInvalidPathChars()) < 0 && Folder.IndexOfAny(['*', '?']) < 0 &&
        Folder.IndexOf(':', 2) < 0);

    internal static LinkDownloadSettings Load()
    {
#if WINDOWS
        if (!Program.Testing) return Load(FilePath);
#endif
        return testSettings;
    }

    internal bool Save()
    {
        if (!Valid) return false;
#if WINDOWS
        if (!Program.Testing)
        {
            string path = FilePath;
            return SettingsWriter.TryWrite(path, () => Save(path));
        }
#endif
        testSettings = this;
        return true;
    }

    internal static LinkDownloadSettings Load(string path)
    {
        if (!Path.IsPathFullyQualified(path)) return new();
        try
        {
            using var input = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
            if (input.Length > 256 * 1024) return new();
            var value = JsonSerializer.Deserialize<LinkDownloadSettings>(input);
            return value is { Valid: true } ? value : new();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        {
            return new();
        }
    }

    internal bool Save(string path)
    {
        if (!Valid || !Path.IsPathFullyQualified(path)) return false;
        string temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllBytes(temporary, JsonSerializer.SerializeToUtf8Bytes(this));
            // On Windows an open FileShare.Delete reader can block Move(..., overwrite: true).
            if (File.Exists(path)) File.Replace(temporary, path, null);
            else File.Move(temporary, path);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            try { File.Delete(temporary); }
            catch (Exception cleanup) when (cleanup is IOException or UnauthorizedAccessException) { }
            return false;
        }
    }
}
