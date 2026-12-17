using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Enumeration;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;

namespace Luobi;

internal readonly record struct FileSearchResult(string[] Paths, bool Partial = false, bool More = false);

internal static class FileSearch
{
    private const int Limit = 50;
    private const int SearchMilliseconds = 3000;
    private static readonly char[] Invalid = Path.GetInvalidFileNameChars();
    // Check the original input. A legal full-width character can fold to a
    // reserved ASCII character and still be matched by the directory walk.
    internal static bool ValidQuery(string text) =>
        text.Length is > 0 and <= 255 && !string.IsNullOrWhiteSpace(text) && text.IndexOfAny(Invalid) < 0;
    // A late batch may reorder or displace a manually selected file.
    // Never substitute a different file for a pending Enter key.
    internal static int Selection(string[] paths, string? chosen) => chosen == null
        ? (paths.Length == 0 ? -1 : 0)
        : Array.FindIndex(paths, path => string.Equals(path, chosen, StringComparison.OrdinalIgnoreCase));
    // winnt.h: FILE_ATTRIBUTE_RECALL_ON_OPEN and FILE_ATTRIBUTE_RECALL_ON_DATA_ACCESS.
    // Some cloud placeholders advertise only a recall flag, without Offline.
    private const FileAttributes Unavailable = FileAttributes.Offline | (FileAttributes)0x40000 | (FileAttributes)0x400000;
    private const FileAttributes Excluded = FileAttributes.Hidden | FileAttributes.System |
        FileAttributes.ReparsePoint | Unavailable;
    internal static bool Eligible(FileAttributes flags, bool directory) =>
        (flags & Excluded) == 0 && ((flags & FileAttributes.Directory) != 0) == directory;
    private static readonly EnumerationOptions Options = new()
    {
        AttributesToSkip = Excluded, IgnoreInaccessible = true, RecurseSubdirectories = false
    };
    private readonly record struct Hit(int Rank, string Name, string Path);

    private static int CompareName(int rank, ReadOnlySpan<char> name, Hit b) =>
        rank != b.Rank ? rank.CompareTo(b.Rank) : SearchNameOrderComparer.CompareNames(name, b.Name);

    private static int Compare(Hit a, Hit b)
    {
        int order = CompareName(a.Rank, a.Name, b);
        return order != 0 ? order : StringComparer.OrdinalIgnoreCase.Compare(a.Path, b.Path);
    }

    private static IEnumerable<string> KnownFolders()
    {
        static string Known(Environment.SpecialFolder folder) =>
            Environment.GetFolderPath(folder, Environment.SpecialFolderOption.DoNotVerify);
        yield return Known(Environment.SpecialFolder.DesktopDirectory);
        // FOLDERID_Downloads may point outside the profile. KF_FLAG_DONT_VERIFY
        // lets us check the drive before doing any file operations.
        Guid id = new("374DE290-123F-4565-9164-39C4925E467B");
        if (SHGetKnownFolderPath(ref id, 0x4000, 0, out var downloads) == 0) yield return downloads;
        yield return Known(Environment.SpecialFolder.MyDocuments);
        yield return Known(Environment.SpecialFolder.MyPictures);
        yield return Known(Environment.SpecialFolder.MyVideos);
        yield return Known(Environment.SpecialFolder.MyMusic);
        yield return Known(Environment.SpecialFolder.UserProfile);
    }

    private static IEnumerable<string> Roots()
    {
        foreach (string folder in KnownFolders()) yield return folder;
        foreach (var drive in DriveInfo.GetDrives())
            if (drive.DriveType == DriveType.Fixed) yield return drive.Name;
    }

    private static bool Local(string path) => path.Length >= 3 && char.IsAsciiLetter(path[0]) &&
        path[1] == ':' && path[2] == '\\' && new DriveInfo(path[..3]).DriveType == DriveType.Fixed;

    private static bool Inaccessible(Exception ex) =>
        ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException;

    // A profile may have moved to another local drive. Check any junction
    // above a known folder before proceeding. Do not follow links in the walk.
    private static bool LocalRoot(string path, int hops = 0)
    {
        try
        {
            if (!Local(path) || hops > 8) return false;
            string current = path[..3];
            foreach (string component in path[3..].Split('\\', StringSplitOptions.RemoveEmptyEntries))
            {
                current = Path.Combine(current, component);
                var flags = File.GetAttributes(current);
                if ((flags & FileAttributes.Directory) == 0 || (flags & Unavailable) != 0) return false;
                if ((flags & FileAttributes.ReparsePoint) == 0) continue;
                string? target = new DirectoryInfo(current).LinkTarget;
                if (target == null || !LocalRoot(target, hops + 1)) return false;
            }
            return true;
        }
        catch (Exception ex) when (Inaccessible(ex)) { return false; }
    }

    // Known folders can legitimately be redirected to another local volume.
    // Verify the chain again before reading the root. Never follow a link
    // discovered while enumerating a child directory.
    private static bool ReadableRoot(string path)
    {
        if (SystemFolders.Contains(path) || !LocalRoot(path)) return false;
        var flags = File.GetAttributes(path);
        if ((flags & FileAttributes.Directory) == 0 || (flags & Unavailable) != 0) return false;
        return path.Length == 3 || (flags & (FileAttributes.Hidden | FileAttributes.System)) == 0;
    }

    private static bool Available(string path, HashSet<string> roots)
    {
        try
        {
            if (!Local(path) || Path.GetFullPath(path) != path) return false;
            var parents = new Stack<string>();
            string? parent = Path.GetDirectoryName(path);
            while (parent != null && !roots.Contains(parent))
            {
                parents.Push(parent);
                parent = Path.GetDirectoryName(parent);
            }
            if (parent == null || !ReadableRoot(parent)) return false;
            foreach (string folder in parents)
                if (SystemFolders.Contains(folder) || !Eligible(File.GetAttributes(folder), true)) return false;
            return Eligible(File.GetAttributes(path), false);
        }
        catch (Exception ex) when (Inaccessible(ex)) { return false; }
    }

    internal static Task<FileSearchResult> FindAsync(string text, CancellationToken token, IProgress<string[]>? progress = null) =>
        FindInAsync(text, Roots(), WindowsFileIndex.Query, token, progress);

    // Run only while the user has a query. As in Lertaro's LiveDirectorySearcher,
    // show early matches during a breadth-first walk. Keep only the best hits,
    // without a filename database, content reads or a background indexing service.
    internal static Task<FileSearchResult> FindInAsync(string text, IEnumerable<string> roots,
        Func<string[], CancellationToken, string[]> index, CancellationToken token, IProgress<string[]>? progress = null,
        int queueBudget = 4_000_000)
    {
        return Task.Run(async () =>
        {
            if (!ValidQuery(text)) return new FileSearchResult([]);
            var query = new FileNameQuery(text);
            var timer = Stopwatch.StartNew();
            var found = new SortedSet<Hit>(Comparer<Hit>.Create(Compare));
            var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var directories = new Queue<string>();
            var starting = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            int queued = 0;
            bool partial = false, more = false;
            void Enqueue(string path)
            {
                if (path.Length > queueBudget - queued) { partial = true; return; }
                directories.Enqueue(path);
                queued += path.Length;
            }
            foreach (string root in roots)
            {
                token.ThrowIfCancellationRequested();
                string directory = Path.TrimEndingDirectorySeparator(root);
                if (LocalRoot(directory) && starting.Add(directory)) Enqueue(directory);
            }

            bool changed = false;
            long nextUpdate = 0;
            string[] Snapshot() => found.Select(hit => hit.Path).ToArray();
            void Offer(Hit hit)
            {
                if (hit.Rank < 0 || paths.Contains(hit.Path)) return;
                if (found.Count == Limit)
                {
                    more = true;
                    if (Compare(hit, found.Max) >= 0) return;
                }
                paths.Add(hit.Path);
                found.Add(hit);
                if (found.Count > Limit)
                {
                    paths.Remove(found.Max.Path);
                    found.Remove(found.Max);
                }
                changed = true;
            }
            void Publish()
            {
                if (!changed || progress == null || timer.ElapsedMilliseconds < nextUpdate) return;
                token.ThrowIfCancellationRequested();
                progress.Report(Snapshot());
                nextUpdate = timer.ElapsedMilliseconds + 100;
                changed = false;
            }

            var indexed = Task.Run(() =>
            {
                try { return index(query.Terms, token); }
                catch (Exception ex) when (Inaccessible(ex) || ex is InvalidOperationException or COMException)
                {
                    token.ThrowIfCancellationRequested();
                    return Array.Empty<string>();
                }
            }, token);
            bool merged = false;
            void Merge(string[] paths)
            {
                merged = true;
                foreach (string path in paths)
                {
                    token.ThrowIfCancellationRequested();
                    if (timer.ElapsedMilliseconds >= SearchMilliseconds) { partial = true; break; }
                    string name = Path.GetFileName(path);
                    int rank = query.Rank(name);
                    if (rank >= 0 && Available(path, starting)) Offer(new(rank, name, path));
                }
            }

            // Bound work on unindexed disks. Prioritize the current user's files
            // and data drives over system installations and other profiles.
            int remaining = 200_000;
            while (directories.Count > 0 && remaining > 0 && timer.ElapsedMilliseconds < SearchMilliseconds)
            {
                token.ThrowIfCancellationRequested();
                if (!merged && indexed.IsCompletedSuccessfully) Merge(indexed.Result);
                Publish();
                string directory = directories.Dequeue();
                queued -= directory.Length;
                try
                {
                    if (starting.Contains(directory) ? !ReadableRoot(directory) :
                        !Eligible(File.GetAttributes(directory), true)) continue;
                    var entries = new FileSystemEnumerable<Hit>(directory, (ref FileSystemEntry entry) =>
                    {
                        if (entry.IsDirectory) return new Hit(-2, "", entry.ToFullPath());
                        int rank = query.RankEntry(entry.FileName, out string? name);
                        // Equal names still need the full path to break ties.
                        if (rank < 0) return new Hit(-1, "", "");
                        if (found.Count == Limit && CompareName(rank, entry.FileName, found.Max) > 0)
                        {
                            more = true;
                            return new Hit(-1, "", "");
                        }
                        return new Hit(rank, name ?? entry.FileName.ToString(), entry.ToFullPath());
                    }, Options);
                    foreach (var entry in entries)
                    {
                        token.ThrowIfCancellationRequested();
                        if (entry.Rank == -2)
                        {
                            if (!starting.Contains(entry.Path) && !SystemFolders.Contains(entry.Path))
                                Enqueue(entry.Path);
                        }
                        else if (entry.Rank >= 0) { Offer(entry); Publish(); }
                        if (--remaining == 0 || timer.ElapsedMilliseconds >= SearchMilliseconds) { partial = true; break; }
                    }
                }
                catch (Exception ex) when (Inaccessible(ex)) { }
            }
            Publish();
            if (!merged)
            {
                try { Merge(await indexed.WaitAsync(TimeSpan.FromMilliseconds(Math.Max(1, SearchMilliseconds - timer.ElapsedMilliseconds)), token)); }
                catch (TimeoutException) { partial = true; }
            }
            token.ThrowIfCancellationRequested();
            return new FileSearchResult(Snapshot(), partial || directories.Count != 0, more);
        }, token);
    }

    private static readonly HashSet<string> SystemFolders = new(StringComparer.OrdinalIgnoreCase)
    {
        Environment.GetFolderPath(Environment.SpecialFolder.Windows, Environment.SpecialFolderOption.DoNotVerify),
        Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles, Environment.SpecialFolderOption.DoNotVerify),
        Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86, Environment.SpecialFolderOption.DoNotVerify),
        Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData, Environment.SpecialFolderOption.DoNotVerify),
        Path.Combine(Path.GetPathRoot(Environment.SystemDirectory)!, "Users")
    };

    // With cidl = 0 the shell opens the parent and selects the single item.
    // Never launch a matched executable, shortcut or script.
    internal static async Task RevealAsync(string path, CancellationToken token)
    {
        // Available checks the actual drive, matching root (including any
        // redirection), all intervening parents and the file. Other drives
        // need not be enumerated just to select a single result.
        bool available = await Task.Run(() =>
        {
            var roots = KnownFolders().Select(Path.TrimEndingDirectorySeparator)
                .ToHashSet(StringComparer.OrdinalIgnoreCase);
            if (Path.GetPathRoot(path) is { Length: 3 } drive) roots.Add(drive);
            return Available(path, roots);
        }, token);
        // Resume on the requesting STA. A different selection or a closed
        // dialog must never launch Explorer for a stale background check.
        token.ThrowIfCancellationRequested();
        if (!available) throw new FileNotFoundException();
        nint item = ILCreateFromPathW(path);
        if (item == 0) throw new FileNotFoundException();
        try { Marshal.ThrowExceptionForHR(SHOpenFolderAndSelectItems(item, 0, 0, 0)); }
        finally { Marshal.FreeCoTaskMem(item); }
    }

    [DllImport("shell32.dll", ExactSpelling = true)]
    private static extern int SHGetKnownFolderPath(ref Guid id, uint flags, nint token,
        [MarshalAs(UnmanagedType.LPWStr)] out string path);
    [DllImport("shell32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern nint ILCreateFromPathW(string path);
    [DllImport("shell32.dll")]
    private static extern int SHOpenFolderAndSelectItems(nint item, uint count, nint items, uint flags);
}
