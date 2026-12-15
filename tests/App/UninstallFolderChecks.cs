using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;

namespace Luobi;

internal static partial class Checks
{
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern bool CreateHardLinkW(string link, string file, nint security);

    private static void CheckUninstallFolders()
    {
        // Run the same handle-based preflight and removal on a private synthetic tree only.
        var fixture = Directory.CreateTempSubdirectory("Lefty-folders-");
        try
        {
            var root = fixture.FullName;
            // Temp may itself be under a redirected Windows profile. Never allow
            // a junction in the production scanner, even when tests use one.
            for (var part = fixture.Parent; part != null; part = part.Parent)
                if (part.ResolveLinkTarget(true) is { } target)
                {
                    root = Path.Combine(target.FullName, Path.GetRelativePath(part.FullName, root));
                    break;
                }
            var program = Path.Combine(root, "Program Files");
            string resolved = UninstallFolders.ResolveKnownRoot(fixture.FullName);
            Expect((resolved == "" || resolved.Equals(root, StringComparison.OrdinalIgnoreCase)) &&
                UninstallFolders.ResolveKnownRoot(root).Equals(root, StringComparison.OrdinalIgnoreCase) &&
                UninstallFolders.ResolveKnownRoot(Path.GetPathRoot(root)!) == "", "resolve only fixed disk paths with matching suffixes");
            var local = Path.Combine(root, "Local");
            var install = Path.Combine(program, "Northwind", "FrostPad");
            var cache = Path.Combine(local, "FrostPad");
            var vendor = Path.Combine(local, "Northwind", "FrostPad");
            var outside = Path.Combine(root, "Documents", "FrostPad");
            var sibling = Path.Combine(local, "FrostPad Extras");
            string alias = Path.Combine(root, "redirected", "Program Files");
            var scope = new UninstallFolders.Scope([program], [local], new() { [program] = alias });
            var app = new InstalledProgram("sample", "FrostPad", "1", "Northwind", "", install + "\\");
            foreach (var path in new[] { install, cache, vendor, outside, sibling })
                Directory.CreateDirectory(path);
            string[] matched = scope.Find(app, []);
            var cacheId = UninstallFolders.Identify(cache) ?? throw new InvalidDataException();
            var installId = UninstallFolders.Identify(install) ?? throw new InvalidDataException();
            Expect(!scope.Remove(app, [], cache, installId) && Directory.Exists(cache), "wrong directory identity prevents removal");
            Expect(!scope.Find(app with { Publisher = "" }, []).Contains(cache) &&
                !scope.Find(app with { InstallLocation = outside }, []).Contains(cache) &&
                scope.Find(app with { InstallLocation = "", Command = Path.Combine(install, "unins.exe") }, []).Contains(cache),
                "direct data folders require publisher and an exact install or uninstaller location");
            foreach (string protectedName in new[] { "Luobi", "Lefty", "Zephyr" })
            {
                var self = app with { Name = protectedName, InstallLocation = Path.Combine(program, protectedName) };
                Directory.CreateDirectory(self.InstallLocation);
                Directory.CreateDirectory(Path.Combine(local, protectedName));
                Expect(scope.Find(self, []).Length == 0, "preserve app folders across product renames");
            }
            var related = app with { Id = "related", InstallLocation = "", Name = "Premium FrostPad" };
            Expect(scope.Find(app, [related]).Length == 0 &&
                scope.Find(app, [related with { Name = "Weather", Publisher = "Mega FrostPad Inc." }]).Length == 0,
                "conflicts include product and publisher names with internal matches");
            Expect(matched.Length == 3 && matched.Contains(install) && matched.Contains(cache) && matched.Contains(vendor),
                "exact install, product and publisher/product only");
            var logical = app with { InstallLocation = Path.Combine(alias, app.Publisher, app.Name) };
            var shared = app with { Id = "shared", Name = "SnowEdit", InstallLocation = install };
            Expect(scope.Find(app, [shared]).Length == 0 &&
                scope.Find(logical, [shared]).Length == 0 &&
                scope.Find(app, [shared with { InstallLocation = logical.InstallLocation + "\\" }]).Length == 0 &&
                !scope.Remove(app, [shared], cache, cacheId) && Directory.Exists(cache),
                "shared install location protects all product data at review and cleanup");
            Expect(scope.Find(logical, []).Contains(install) && !scope.Remove(logical, [], logical.InstallLocation, installId) &&
                !scope.Remove(app, [logical with { Id = "also", Name = "Other" }], install, installId),
                "compare registrations against either known-root spelling and only offer the physical path");
            Expect(!scope.Remove(app, [], outside, cacheId) && !scope.Remove(app, [], sibling, cacheId) &&
                !scope.Remove(app, [], Path.Combine(local, "..", "Local", app.Name), cacheId) &&
                !scope.Remove(app, [], Path.GetDirectoryName(vendor)!, cacheId), "no documents, aliases or publisher roots");
            foreach (string name in new[] { "Microsoft", "Common Files", "Programs", "Temp" })
                Directory.CreateDirectory(Path.Combine(local, name));
            foreach (string name in new[] { "..", "Microsoft", "Common Files", "Programs", "Temp", "FrostPad.", @"..\FrostPad", "FrostPad:*" })
                Expect(scope.Find(app with { Name = name }, []).Length == 0, "reject ambiguous product names");
            var other = app with { Id = "other", Name = "SnowEdit", InstallLocation = Path.Combine(cache, "nested") };
            Expect(!scope.Remove(app, [other], cache, cacheId) && !scope.Remove(app, [app], install, installId) &&
                !scope.Find(app with { InstallLocation = Path.Combine(program, "..", "Program Files", "Northwind", app.Name) }, []).Contains(install),
                "revalidate ownership and reject traversing InstallLocation");
            string first = Path.Combine(cache, "first.bin");
            string second = Path.Combine(cache, "nested", "second.bin");
            Directory.CreateDirectory(Path.GetDirectoryName(second)!);
            File.WriteAllText(first, "one");
            File.WriteAllText(second, "two");
            var link = Path.Combine(cache, "nested", "alias");
            if (CreateHardLinkW(link, first, 0))
            {
                Expect(!scope.Remove(app, [], cache, cacheId) && File.Exists(second), "preflight rejects multiply linked files");
                File.Delete(link);
            }
            try { Directory.CreateSymbolicLink(link, outside); }
            catch (Exception e) when (e is UnauthorizedAccessException or IOException) { /* Requires developer mode or privilege. */ }
            if (Directory.Exists(link))
            {
                Expect(!scope.Find(app, []).Contains(cache) && !scope.Remove(app, [], cache, cacheId) && File.Exists(first),
                    "never traverse a nested reparse point");
                Directory.Delete(link);
            }
            using (File.Open(second, FileMode.Open, FileAccess.Read, FileShare.None))
                Expect(!scope.Remove(app, [], cache, cacheId) && File.Exists(first), "locked descendant prevents any removal");
            File.SetAttributes(second, FileAttributes.ReadOnly);
            try { Expect(!scope.Remove(app, [], cache, cacheId) && File.Exists(first), "read-only descendant prevents any removal"); }
            finally { File.SetAttributes(second, FileAttributes.Normal); }
            Expect(scope.Remove(app, [], cache, cacheId) && !Directory.Exists(cache) &&
                Directory.Exists(install) && Directory.Exists(vendor) && Directory.Exists(outside) && Directory.Exists(sibling),
                "permanent removal limited to the explicitly selected synthetic product tree");
        }
        finally { fixture.Delete(recursive: true); }
    }
}
