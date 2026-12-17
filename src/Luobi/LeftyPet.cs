using System;
using System.Buffers.Binary;
using System.IO;
using System.Runtime.InteropServices;

namespace Luobi;

// The existing C++ Lefty archive, exported by scripts/pet/pack.py. Each clip shares
// its geometry across all skins. Resolve just one 40 x 36 frame at a time.
internal sealed class LeftyPet
{
    internal const int Skins = 50, Actions = 63, Width = 40, Height = 36;
    private const int Table = 20 + (Actions + 1) * 12, FrameSize = 4 + Height * 4;
    private const int MaxPacked = 4_000_000, MaxDecoded = 16_000_000;
    internal static string Path => System.IO.Path.Combine(AppContext.BaseDirectory, "Lefty-pet.lzms");
    internal readonly record struct Clip(int Offset, int Count, int Duration, int Left, int Right, int Top, int Bottom);
    internal Clip[] Clips { get; } = new Clip[Actions + 1];
    private readonly byte[] data;
    private readonly int quads, palette, colors;

    private int Word(int offset) => BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(offset));
    private int Index(int offset) => BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(offset));
    private int Delta(int offset) => BinaryPrimitives.ReadInt16LittleEndian(data.AsSpan(offset));

    [DllImport("cabinet.dll", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern bool CreateDecompressor(uint algorithm, nint allocator, out nint decoder);
    [DllImport("cabinet.dll", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern bool Decompress(nint decoder, byte[] source, nuint size, [Out] byte[] output,
        nuint capacity, out nuint written);
    [DllImport("cabinet.dll", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern bool CloseDecompressor(nint decoder);

    internal static LeftyPet? Load(string path)
    {
        try
        {
            using var file = File.OpenRead(path);
            return Decode(file);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException
            or DllNotFoundException or EntryPointNotFoundException or BadImageFormatException) { return null; }
    }

    internal static LeftyPet? Decode(Stream file)
    {
        if (file.Length is <= 16 or > MaxPacked + 16) return null;
        Span<byte> header = stackalloc byte[16];
        file.ReadExactly(header);
        int packed = BinaryPrimitives.ReadInt32LittleEndian(header[8..]);
        if (!header.StartsWith("LEFTYZ03"u8) || packed != file.Length - 16) return null;
        int size = BinaryPrimitives.ReadInt32LittleEndian(header[12..]);
        if (size is < Table + 1032 or > MaxDecoded) return null;
        var bytes = new byte[packed];
        file.ReadExactly(bytes);
        var raw = new byte[size];
        if (!CreateDecompressor(5 /* LZMS */, 0, out var decoder)) return null;
        try
        {
            if (!Decompress(decoder, bytes, (nuint)packed, raw, (nuint)size, out var written) ||
                written != (nuint)size) return null;
        }
        finally { CloseDecompressor(decoder); }
        var archive = new LeftyPet(raw);
        return archive.Validate() ? archive : null;
    }

    private LeftyPet(byte[] raw)
    {
        data = raw;
        quads = Word(raw.Length - 8);
        palette = Word(raw.Length - 4);
        colors = raw.Length - 1032;
    }

    private bool Validate()
    {
        int rows = Word(16);
        if (!data.AsSpan().StartsWith("LEFTYP02"u8) || Word(8) != 1 || Word(12) != Clips.Length ||
            quads <= Table || palette <= quads || palette >= colors || (palette - quads) % 8 != 0 ||
            (colors - palette) % Skins != 0 || rows <= 0 || rows > (quads - Table) / 20) return false;
        int first = Table + rows * 20;
        if ((quads - first) % FrameSize != 0) return false;
        for (int i = Table; i < first; i += 2)
            if (Index(i) >= (palette - quads) / 8) return false;
        for (int i = quads; i < palette; i += 2)
            if (Index(i) >= (colors - palette) / Skins) return false;
        for (int i = 0; i < Clips.Length; i++)
        {
            int entry = 20 + 12 * i;
            int offset = Word(entry), count = Word(entry + 4), duration = Word(entry + 8);
            if (offset < first || offset >= quads || (offset - first) % FrameSize != 0 ||
                count is < 1 or > 120 || count > (quads - offset) / FrameSize ||
                duration != count * (i == 0 ? 125 : 50)) return false;
            int left = 0, right = 0, top = 0, bottom = 0;
            for (int frame = offset; frame < offset + count * FrameSize; frame += FrameSize)
            {
                int dx = Delta(frame), dy = Delta(frame + 2);
                left = Math.Min(left, dx);
                right = Math.Max(right, dx);
                top = Math.Min(top, dy);
                bottom = Math.Max(bottom, dy);
                for (int row = frame + 4; row < frame + FrameSize; row += 4)
                    if ((uint)Word(row) >= rows) return false;
            }
            Clips[i] = new(offset, count, duration, left, right, top, bottom);
        }
        return true;
    }

    // Compare the complete idle record (position and shared row indices).
    // Stop at the loop boundary and keep the normal retry cadence if a menu
    // or a gesture temporarily blocks an already due action.
    internal int IdleFrameDelay(int ms, long untilAction)
    {
        var clip = Clips[0];
        int step = clip.Duration / clip.Count;
        if (untilAction <= 0) return step - ms % step;
        int index = ms / step, next = index + 1;
        var frame = data.AsSpan(clip.Offset + index * FrameSize, FrameSize);
        while (next < clip.Count && frame.SequenceEqual(data.AsSpan(clip.Offset + next * FrameSize, FrameSize)))
            next++;
        return (int)Math.Min(next * step - ms, untilAction);
    }

    internal (int X, int Y) Position(Clip clip, int index)
    {
        int offset = clip.Offset + index * FrameSize;
        return (Delta(offset), Delta(offset + 2));
    }

    internal void Draw(Clip clip, int index, int skin, Span<int> pixels)
    {
        int frame = clip.Offset + index * FrameSize + 4;
        int dest = 0;
        for (int y = 0; y < Height; ++y)
        {
            int row = Table + Word(frame + y * 4) * 20;
            for (int x = row; x < row + 20; x += 2)
            {
                int quad = quads + Index(x) * 8;
                for (int p = quad; p < quad + 8; p += 2)
                    pixels[dest++] = Word(colors + data[palette + Index(p) * Skins + skin] * 4);
            }
        }
    }
}
