using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using Microsoft.CSharp.RuntimeBinder;

namespace Luobi;

// Windows Search is an optional, read-only accelerator. Use the system ADO
// provider on the caller's MTA worker, without an indexer, SDK or persistent cache.
internal static class WindowsFileIndex
{
    private static readonly char[] Invalid = Path.GetInvalidFileNameChars();
    private static readonly SemaphoreSlim Gate = new(1);

    // https://learn.microsoft.com/windows/win32/search/-search-sql-like
    // SQL quotes and LIKE metacharacters have different literal escapes.
    internal static string? CommandText(string[] terms)
    {
        if (terms.Length == 0) return null;
        var sql = new StringBuilder("SELECT TOP 100 System.ItemPathDisplay FROM SystemIndex " +
            "WHERE System.ItemUrl LIKE 'file:%' AND System.ItemType <> 'Directory'");
        foreach (string term in terms)
        {
            if (string.IsNullOrWhiteSpace(term) || term.Length > 255 || term.IndexOfAny(Invalid) >= 0) return null;
            sql.Append(" AND System.FileName LIKE '%");
            foreach (char c in term)
            {
                if (c == '\'') sql.Append("''");
                else if (c is '[' or '%' or '_') sql.Append('[').Append(c).Append(']');
                else sql.Append(c);
            }
            sql.Append("%'");
        }
        return sql.ToString();
    }

    internal static string[] Query(string[] terms, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        string? sql = CommandText(terms);
        // A synchronous COM call may outlive a keystroke. Never stack native
        // queries or run a blocking COM cancellation callback on the UI thread.
        if (sql == null || !Gate.Wait(2000, token)) return [];
        try
        {
            token.ThrowIfCancellationRequested();
            var type = Type.GetTypeFromProgID("ADODB.Connection");
            if (type == null) return [];
            dynamic connection = Activator.CreateInstance(type)!;
            try
            {
                connection.ConnectionTimeout = 2;
                connection.CommandTimeout = 2;
                connection.Open("Provider=Search.CollatorDSO;Extended Properties='Application=Windows';");
                token.ThrowIfCancellationRequested();
                dynamic rows = connection.Execute(sql);
                try
                {
                    token.ThrowIfCancellationRequested();
                    bool empty = rows.EOF; // The provider can defer execution until the first fetch.
                    token.ThrowIfCancellationRequested();
                    if (empty) return [];
                    // GetRows avoids creating a COM Fields/Field wrapper per result.
                    object[,] values = rows.GetRows();
                    return LocalPaths(values, token);
                }
                finally { Marshal.FinalReleaseComObject((object)rows); }
            }
            finally { Marshal.FinalReleaseComObject((object)connection); }
        }
        catch (Exception e) when (e is COMException or InvalidCastException or RuntimeBinderException or TypeLoadException)
        {
            token.ThrowIfCancellationRequested();
            return [];
        }
        finally { Gate.Release(); }
    }

    // Reject virtual items, UNC and device paths before any filesystem access.
    // The caller verifies drive type, file existence and the literal name.
    internal static string[] LocalPaths(object[,] values, CancellationToken token)
    {
        var paths = new List<string>(values.GetLength(1));
        foreach (object value in values)
        {
            token.ThrowIfCancellationRequested();
            if (value is string { Length: > 3 } path && char.IsAsciiLetter(path[0]) &&
                path[1] == ':' && Path.IsPathFullyQualified(path)) paths.Add(path);
        }
        return paths.ToArray();
    }
}
