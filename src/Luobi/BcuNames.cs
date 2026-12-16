// Adapted from Bulk Crap Uninstaller 30da609, Apache-2.0.
// Copyright (c) 2017 Marcin Szeniak (https://github.com/Klocman/).
// KlocTools/Tools/StringTools.StripStringFromVersionNumber and
// UninstallTools/Junk/Confidence/ConfidenceGenerators. Lefty recognizes only
// explicit suffixes, never arbitrary parentheticals, fuzzy names or editions.
using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace Luobi;

internal static class BcuNames
{
    private const RegexOptions Options = RegexOptions.CultureInvariant | RegexOptions.IgnoreCase | RegexOptions.NonBacktracking;
    private const string Platform = @"(?:x86|x64|arm64|32[- ]?bit|64[- ]?bit)";
    private static readonly Regex Architecture = new($@" (?:\({Platform}\)|{Platform})\z", Options);
    private static readonly Regex Version = new(@" (?:v|version )?([0-9]+(?:\.[0-9]+){1,5})\z", Options);

    // This is only a candidate. An independent exact path check is mandatory.
    internal static string? ShortName(InstalledProgram app, InstalledProgram[] others)
    {
        string name = Architecture.Replace(app.Name, "");
        var version = Version.Match(name);
        if (version.Success)
        {
            if (app.Version.Length != 0 && !version.Groups[1].Value.Equals(app.Version.TrimStart('v', 'V'), StringComparison.Ordinal))
                return null;
            bool hadPlatform = name.Length != app.Name.Length;
            name = name[..version.Index];
            if (!hadPlatform) name = Architecture.Replace(name, "");
        }
        if (name.Length <= 4 || name == app.Name || app.Publisher.Contains(name, StringComparison.OrdinalIgnoreCase))
            return null;
        const StringComparison comparison = StringComparison.OrdinalIgnoreCase;
        // A shorter spelling may belong to another edition, a publisher or
        // an installation with missing display metadata. Ambiguity only vetoes.
        if (others.Any(other => other.Name.Contains(name, comparison) || other.Publisher.Contains(name, comparison) ||
            name.Equals(Path.GetFileName(other.Id), comparison) ||
            name.Equals(Path.GetFileName(other.InstallLocation.Trim('"', '\\', '/')), comparison)))
            return null;
        return name;
    }
}
