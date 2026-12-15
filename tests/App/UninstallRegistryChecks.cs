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
    }
}
