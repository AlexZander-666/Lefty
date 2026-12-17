using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Luobi.Translation;

namespace Luobi;

// Quick and Desk share one CPU model at a time. No cross-request text cache.
internal sealed class LocalTranslation : IDisposable
{
    private readonly object gate = new();
    private Timer? idle;
    private volatile object? current;
    private Translator? engine;
    private bool english;
    private bool disposed;
    // Includes a cold load in progress. Reading this must not block the UI on inference.
    internal bool HasSession => current != null;

    private void ReleaseIfCurrent(object? request)
    {
        // A timer callback can already be queued when new work starts.
        lock (gate)
        {
            if (current == request) Clear();
        }
    }

    internal Task<string> TranslateAsync(string text, bool targetEnglish, CancellationToken token) =>
        Task.Run(() =>
        {
            lock (gate)
            {
                ObjectDisposedException.ThrowIf(disposed, this);
                token.ThrowIfCancellationRequested();
                idle?.Dispose();
                var request = current = new object();
                // A concurrent dismissal may have queued Release for the previous
                // request just before publication. Do not renew that model's lease.
                if (token.IsCancellationRequested)
                {
                    Clear();
                    token.ThrowIfCancellationRequested();
                }
                try
                {
                    if (engine == null || english != targetEnglish)
                    {
                        engine?.Dispose();
                        engine = null;
                        string folder = Path.Combine(AppContext.BaseDirectory, "Translation", targetEnglish ? "zh-en" : "en-zh");
                        engine = new Translator(folder);
                        english = targetEnglish;
                    }
                    return TranslationText.Convert(text, targetEnglish, engine.Translate, token);
                }
                finally
                {
                    if (engine == null) current = null;
                    else idle = new Timer(ReleaseIfCurrent, request, TimeSpan.FromSeconds(30), Timeout.InfiniteTimeSpan);
                }
            }
        }, token);

    internal void Release()
    {
        if (current is { } request) ThreadPool.QueueUserWorkItem(ReleaseIfCurrent, request);
    }

    private void Clear()
    {
        idle?.Dispose();
        idle = null;
        engine?.Dispose();
        engine = null;
        current = null;
    }

    public void Dispose()
    {
        lock (gate)
        {
            disposed = true;
            Clear();
        }
    }
}
