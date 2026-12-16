using System;
using System.Linq;

namespace Luobi;

internal static partial class Checks
{
    private static void CheckUninstallRegistry()
    {
        // Pure candidate checks only. Never scan or change the test machine's registry.
        var app = new InstalledProgram("id1", "Example Editor", "1", "Example Co., Ltd.", "example");
        var other = new InstalledProgram("id2", "Example Player", "1", app.Publisher, "other");
        var keys = UninstallRegistry.Candidates(app, [other]);
        Expect(keys.Length == 4 && keys.Contains(@"HKEY_CURRENT_USER\SOFTWARE\Example Co., Ltd.\Example Editor") &&
            keys.Contains(@"HKEY_LOCAL_MACHINE\SOFTWARE\Wow6432Node\Example Co., Ltd.\Example Editor") &&
            keys.All(k => k.EndsWith(@"\Example Co., Ltd.\Example Editor", StringComparison.Ordinal)),
            "registry cleanup only proposes exact product keys, never the publisher");
        foreach (var invalid in new[] { "", ".", "..", " ", @"Name\Other", "../Other", "a\0b", "Fake\nApp",
            "Classes", "MICROSOFT", "Policies", "Wow6432Node", "RegisteredApplications", "Shared", "*", "App " })
            Expect(UninstallRegistry.Candidates(app with { Publisher = invalid }, []).Length == 0 &&
                UninstallRegistry.Candidates(app with { Name = invalid }, []).Length == 0,
                "ambiguous and system registry segments are excluded");
        Expect(UninstallRegistry.Candidates(app, [app]).Length == 0 &&
            UninstallRegistry.Candidates(app, [other with { Name = "EXAMPLE EDITOR Pro" }]).Length == 0 &&
            UninstallRegistry.Candidates(app, [other with { Name = "Example Editor", Publisher = "" }]).Length == 0 &&
            UninstallRegistry.Candidates(app, [other with { Command = app.Command }]).Length == 0,
            "reinstalled and potentially shared registry products are retained");
        Expect(UninstallRegistry.Candidates(app with { InstallLocation = @"C:\Example" },
            [other with { InstallLocation = @"c:\example\" }]).Length == 0 &&
            UninstallRegistry.Candidates(app with { InstallLocation = @"C:\Example" },
            [other with { InstallLocation = "\"C:\\Example\\subfolder\"" }]).Length == 0,
            "co-installed programs retain their shared registry settings");
        Expect(UninstallRegistry.Candidates(app with { Publisher = "示例公司", Name = "示例编辑器" }, []).Length == 4,
            "exact Chinese product and publisher names are supported");
        var versioned = new InstalledProgram(
            @"HKEY_LOCAL_MACHINE\SOFTWARE\Wow6432Node\Microsoft\Windows\CurrentVersion\Uninstall\Everything",
            "Everything 1.4.1.1032 (x86)", "1.4.1.1032", "voidtools", "", @"C:\Program Files (x86)\Everything");
        var scope = new UninstallFolders.Scope([@"C:\Program Files (x86)"], []);
        var products = UninstallRegistry.Candidates(versioned, [], scope);
        Expect(products.Length == 8 && products.Count(k => k.EndsWith(@"\voidtools\Everything", StringComparison.Ordinal)) == 4 &&
            products.All(k => k.EndsWith(@"\voidtools\Everything", StringComparison.Ordinal) ||
                k.EndsWith(@"\voidtools\Everything 1.4.1.1032 (x86)", StringComparison.Ordinal)),
            "registry variants stay strictly under the publisher and product in both views");
        foreach (string name in new[] { "Everything (Beta)", "Everything 2025", "Everything Helper", "Everything 1.3 (x64)" })
            Expect(!UninstallRegistry.Candidates(versioned with { Name = name }, [], scope)
                .Any(k => k.EndsWith(@"\voidtools\Everything", StringComparison.Ordinal)),
                "edition names, intrinsic digits and inconsistent versions are not stripped");
        Expect(!UninstallRegistry.Candidates(versioned, [other with { Name = "Everything (x64)" }], scope)
            .Any(k => k.EndsWith(@"\voidtools\Everything", StringComparison.Ordinal)),
            "a second installation keeps its registry data even if the publisher differs");
    }
}
