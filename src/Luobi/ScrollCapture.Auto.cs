using System;
using System.Threading.Tasks;
using System.Windows.Threading;
using Rectangle = System.Drawing.Rectangle;

namespace Luobi;

internal static partial class ScrollCapture
{
    // The sampler is single-flight. Keep the previous sample untouched for
    // comparison and reuse the other array, without pooling desktop pixels.
    internal sealed class ProbeBuffers
    {
        private byte[]? current, previous;

        internal byte[] Next(int size)
        {
            (previous, current) = (current, previous);
            if (current == null || current.Length != size) current = new byte[size];
            return current;
        }
    }

    internal sealed partial class Session
    {
        private DispatcherTimer? sampler;
        private byte[]? lastProbe;
        private bool probing, tracking;
        private int unchanged;
        private static readonly TimeSpan ActiveInterval = TimeSpan.FromMilliseconds(40);

        private void StartAuto()
        {
            if (sampler != null || current != this) return;
            lastProbe = null;
            unchanged = 0;
            sampler = new DispatcherTimer(DispatcherPriority.Input) { Interval = ActiveInterval };
            sampler.Tick += Sample;
            sampler.Start();
        }

        private void StopAuto()
        {
            if (sampler == null) return;
            sampler.Stop();
            sampler.Tick -= Sample;
            sampler = null;
            lastProbe = null;
            tracking = false;
        }

        private async void Sample(object? sender, EventArgs args)
        {
            if (sampler == null || sampler != sender || probing || !CanSample) return;
            probing = true;
            try
            {
                // While rows keep arriving take the next frame directly.
                // Waiting for the wheel to stop can skip a whole viewport.
                if (!tracking && sequence != null && probe is { } sample)
                {
                    if (!Native.GetWindowRect(this.Handle(), out var r)) return;
                    var bar = controlsExcluded ? Rectangle.Empty : Rectangle.FromLTRB(r.Left, r.Top, r.Right, r.Bottom);
                    if (bar.Contains(area)) { Place(); await CaptureView(); return; }
                    var pixels = await Task.Run(() => sample(area, bar), closed.Token);
                    if (sampler == null || sampler != sender) return;
                    if (!CanSample) { lastProbe = null; return; }
                    if (lastProbe != null && pixels.AsSpan().SequenceEqual(lastProbe))
                    {
                        lastProbe = pixels;
                        if (++unchanged == 6) sampler.Interval = TimeSpan.FromMilliseconds(90);
                        // A full refresh also catches movement between probe bands.
                        if (unchanged < 18) return;
                    }
                    lastProbe = pixels;
                }
                else lastProbe = null;
                unchanged = 0;
                var interval = probe == null && !tracking ? TimeSpan.FromMilliseconds(100) : ActiveInterval;
                if (sampler.Interval != interval) sampler.Interval = interval;
                tracking = false;
                await CaptureView();
            }
            catch (Exception)
            {
                if (sampler != sender || current != this) return;
                // A driver may reject narrow GDI+ reads while BitBlt works.
                // Fall back to full frames without asking for a manual click.
                probe = null;
                lastProbe = null;
                await CaptureView();
            }
            finally { probing = false; }
        }

    }

    internal static byte[] ProbeScreen(Rectangle area, Rectangle bar, ProbeBuffers? buffers = null)
    {
        // Read only inside the selected rectangle. Ignore our own preview
        // so that each successful append cannot trigger another one.
        const int bands = 5;
        int h = Math.Min(12, area.Height / bands);
        using var probe = new System.Drawing.Bitmap(area.Width, h * bands, System.Drawing.Imaging.PixelFormat.Format24bppRgb);
        using (var graphics = System.Drawing.Graphics.FromImage(probe))
        {
            for (int i = 0; i < bands; ++i)
            {
                int y = area.Top + (2 * i + 1) * area.Height / (2 * bands) - h / 2;
                var strip = new Rectangle(area.Left, y, area.Width, h);
                graphics.CopyFromScreen(area.Left, y, 0, i * h, strip.Size);
                var cover = Rectangle.Intersect(strip, bar);
                if (cover.Width > 0 && cover.Height > 0)
                    graphics.FillRectangle(System.Drawing.Brushes.Black, cover.Left - area.Left, i * h, cover.Width, h);
            }
        }
        // A page with regular line spacing can put *every* horizontal
        // sample in the whitespace. Cross those gaps with vertical samples.
        int w = Math.Min(10, area.Width / 3);
        using var columns = new System.Drawing.Bitmap(w * 3, area.Height, System.Drawing.Imaging.PixelFormat.Format24bppRgb);
        using (var graphics = System.Drawing.Graphics.FromImage(columns))
        {
            for (int i = 0; i < 3; i++)
            {
                int x = area.Left + (2 * i + 1) * area.Width / 6 - w / 2;
                var strip = new Rectangle(x, area.Top, w, area.Height);
                graphics.CopyFromScreen(x, area.Top, i * w, 0, strip.Size);
                var cover = Rectangle.Intersect(strip, bar);
                if (cover.Width > 0 && cover.Height > 0)
                    graphics.FillRectangle(System.Drawing.Brushes.Black, i * w, cover.Top - area.Top, w, cover.Height);
            }
        }
        int offset = probe.Width * probe.Height * 3;
        int size = offset + columns.Width * columns.Height * 3;
        var pixels = buffers?.Next(size) ?? new byte[size];
        Snip.FreezePixels(probe).CopyPixels(pixels, probe.Width * 3, 0);
        Snip.FreezePixels(columns).CopyPixels(pixels, columns.Width * 3, offset);
        return pixels;
    }
}
