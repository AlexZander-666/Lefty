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

internal static class FileSearch
{
    private const int Limit = 50;
    // A late batch may reorder or displace a manually selected file.
    // Never substitute a different file for a pending Enter key.
    internal static int Selection(string[] paths, string? chosen) => chosen == null
        ? (paths.Length == 0 ? -1 : 0)
        : Array.FindIndex(paths, path => string.Equals(path, chosen, StringComparison.OrdinalIgnoreCase));
    private const FileAttributes Excluded = FileAttributes.Hidden | FileAttributes.System |
        FileAttributes.ReparsePoint | FileAttributes.Offline;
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

    private static IEnumerable<string> Roots()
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
                if ((flags & FileAttributes.Directory) == 0 || (flags & FileAttributes.Offline) != 0) return false;
                if ((flags & FileAttributes.ReparsePoint) == 0) continue;
                string? target = new DirectoryInfo(current).LinkTarget;
                if (target == null || !LocalRoot(target, hops + 1)) return false;
            }
            return true;
        }
        catch (Exception ex) when (Inaccessible(ex)) { return false; }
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
            if (parent == null) return false;
            foreach (string folder in parents)
                if ((File.GetAttributes(folder) & Excluded) != 0) return false;
            return (File.GetAttributes(path) & (Excluded | FileAttributes.Directory)) == 0;
        }
        catch (Exception ex) when (Inaccessible(ex)) { return false; }
    }

    internal static Task<string[]> FindAsync(string text, CancellationToken token, IProgress<string[]>? progress = null) =>
        FindInAsync(text, Roots(), WindowsFileIndex.Query, token, progress);

    // Run only while the user has a query. As in Lertaro's LiveDirectorySearcher,
    // show early matches during a breadth-first walk. Keep only the best hits,
    // without a filename database, content reads or a background indexing service.
    internal static Task<string[]> FindInAsync(string text, IEnumerable<string> roots,
        Func<string[], CancellationToken, string[]> index, CancellationToken token, IProgress<string[]>? progress = null)
    {
        return Task.Run(async () =>
        {
            var query = new FileNameQuery(text);
            // A legal full-width character can fold to a reserved ASCII character.
            // The index may decline such a query, but local matching still works.
            if (query.IsEmpty || text.Length > 255 || text.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
                return Array.Empty<string>();
            var timer = Stopwatch.StartNew();
            var found = new SortedSet<Hit>(Comparer<Hit>.Create(Compare));
            var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var directories = new Queue<string>();
            var starting = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string root in roots)
            {
                token.ThrowIfCancellationRequested();
                if (LocalRoot(root) && starting.Add(Path.TrimEndingDirectorySeparator(root))) directories.Enqueue(root);
            }

            bool changed = false;
            long nextUpdate = 0;
            string[] Snapshot() => found.Select(hit => hit.Path).ToArray();
            void Offer(Hit hit)
            {
                if (hit.Rank < 0 || found.Count == Limit && Compare(hit, found.Max) >= 0 || !paths.Add(hit.Path)) return;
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
                catch (Exception ex) when (Inaccessible(ex) || ex is InvalidOperationException or COMException or TimeoutException)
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
                    string name = Path.GetFileName(path);
                    int rank = query.Rank(name);
                    if (rank >= 0 && Available(path, starting)) Offer(new(rank, name, path));
                }
            }

            // Bound work on unindexed disks. Prioritize the current user's files
            // and data drives over system installations and other profiles.
            int remaining = 200_000;
            while (directories.Count > 0 && remaining > 0 && timer.ElapsedMilliseconds < 3000)
            {
                token.ThrowIfCancellationRequested();
                if (!merged && indexed.IsCompletedSuccessfully) Merge(indexed.Result);
                Publish();
                string directory = directories.Dequeue();
                try
                {
                    var entries = new FileSystemEnumerable<Hit>(directory, (ref FileSystemEntry entry) =>
                    {
                        if (entry.IsDirectory) return new Hit(-2, "", entry.ToFullPath());
                        int rank = query.RankEntry(entry.FileName, out string? name);
                        // Equal names still need the full path to break ties.
                        if (rank < 0 || found.Count == Limit && CompareName(rank, entry.FileName, found.Max) > 0)
                            return new Hit(-1, "", "");
                        return new Hit(rank, name ?? entry.FileName.ToString(), entry.ToFullPath());
                    }, Options);
                    foreach (var entry in entries)
                    {
                        token.ThrowIfCancellationRequested();
                        if (entry.Rank == -2)
                        {
                            if (!starting.Contains(entry.Path) && !SystemFolders.Contains(entry.Path))
                                directories.Enqueue(entry.Path);
                        }
                        else if (entry.Rank >= 0) { Offer(entry); Publish(); }
                        if (--remaining == 0 || timer.ElapsedMilliseconds >= 3000) break;
                    }
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            }
            Publish();
            if (!merged)
            {
                try { Merge(await indexed.WaitAsync(TimeSpan.FromMilliseconds(Math.Max(1, 3000 - timer.ElapsedMilliseconds)), token)); }
                catch (TimeoutException) { /* The system provider may still be unwinding. */ }
            }
            token.ThrowIfCancellationRequested();
            return Snapshot();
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
    internal static void Reveal(string path)
    {
        if (!Available(path, Roots().Where(root => LocalRoot(root)).Select(Path.TrimEndingDirectorySeparator)
            .ToHashSet(StringComparer.OrdinalIgnoreCase))) throw new FileNotFoundException();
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
