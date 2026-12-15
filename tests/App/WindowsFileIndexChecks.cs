using System;
using System.Threading;

namespace Luobi;

internal static partial class Checks
{
    internal static void WindowsFileIndexChecks()
    {
        // Never query a user's index in a desktop self-test.
        string sql = WindowsFileIndex.CommandText(["年报", "O'Brien", "100%_final[1]"]) ?? "";
        Expect(sql.StartsWith("SELECT TOP 100 System.ItemPathDisplay FROM SystemIndex ", StringComparison.Ordinal) &&
            sql.Contains("System.ItemUrl LIKE 'file:%'") && sql.Contains("System.ItemType <> 'Directory'") &&
            !sql.Contains("System.Search.Contents") && !sql.Contains("CONTAINS"),
            "local index selects only bounded file paths and never searches contents");
        Expect(sql.EndsWith(" AND System.FileName LIKE '%年报%' AND System.FileName LIKE '%O''Brien%'" +
            " AND System.FileName LIKE '%100[%][_]final[[]1]%'", StringComparison.Ordinal),
            "filename terms use literal quotes, wildcards and brackets in any order");
        Expect(WindowsFileIndex.CommandText([]) == null && WindowsFileIndex.CommandText([" "]) == null &&
            WindowsFileIndex.CommandText(["name\0rest"]) == null && WindowsFileIndex.CommandText(["*"]) == null &&
            WindowsFileIndex.CommandText(["file:"]) == null && WindowsFileIndex.CommandText([new string('a', 256)]) == null,
            "empty, invalid or overlong filename terms cannot enumerate the index");
        object[,] rows = { { @"D:\Test\报告[1].txt", @"\\host\share\file", @"\\?\C:\file", @"C:relative",
            @"\rooted", "https://example.org/file", DBNull.Value, @"C:\Test\O'Brien.txt" } };
        Expect(WindowsFileIndex.LocalPaths(rows, default) is [@"D:\Test\报告[1].txt", @"C:\Test\O'Brien.txt"],
            "only drive-qualified local candidates reach the file verifier");
        try
        {
            WindowsFileIndex.Query(["cancelled"], new CancellationToken(true));
            Expect(false, "cancel index search before opening a connection");
        }
        catch (OperationCanceledException) { Expect(true, "cancel index search before opening a connection"); }
    }
}
