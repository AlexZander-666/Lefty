using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;

namespace Luobi;

internal sealed record VoiceInput(string Id, string Name, uint DeviceId);
internal sealed class VoiceInputUnavailableException : InvalidOperationException { }

// WinMM device numbers change on hot plug. Only persist opaque endpoint IDs.
// https://learn.microsoft.com/windows/win32/coreaudio/endpoint-id-strings
internal static class VoiceInputs
{
    private const uint Mapper = uint.MaxValue;
    private const uint PreferredGet = 0x2015; // DRVM_MAPPER_PREFERRED_GET
    private const uint InstanceIdSize = 0x812, InstanceId = 0x811; // mmddk.h

    internal static VoiceInput[] List()
    {
        var inputs = new List<VoiceInput>();
        uint count = waveInGetNumDevs();
        for (uint i = 0; i < count; i++)
        {
            string? id = Endpoint(i);
            // Hot-plug can also reorder endpoints while reading the chooser.
            // Do not attach one device's display name to another device's ID.
            if (id == null || waveInGetDevCapsW(i, out var caps, Marshal.SizeOf<Caps>()) != 0 ||
                string.IsNullOrWhiteSpace(caps.Name) || !SameEndpoint(Endpoint(i), id)) continue;
            inputs.Add(new VoiceInput(id, caps.Name, i));
        }
        return inputs.ToArray();
    }

    internal static VoiceInput Resolve(string? id)
    {
        uint preferred = Mapper;
        if (string.IsNullOrEmpty(id) && GetPreferred(-1, PreferredGet, out var index, out _) == 0)
            preferred = index;
        return Select(List(), id, preferred);
    }

    internal static VoiceInput Select(VoiceInput[] inputs, string? id, uint preferred)
    {
        if (string.IsNullOrEmpty(id))
            return new VoiceInput("", Array.Find(inputs, input => input.DeviceId == preferred)?.Name ?? "", Mapper);
        VoiceInput? selected = null;
        foreach (var input in inputs)
        {
            if (!SameEndpoint(input.Id, id)) continue;
            if (selected != null) throw new VoiceInputUnavailableException();
            selected = input;
        }
        return selected ?? throw new VoiceInputUnavailableException();
    }

    // waveInMessage expects a numeric ID, not the handle returned by waveInOpen.
    // Recheck it before queuing buffers in case enumeration changed during open.
    internal static bool Matches(nint openWaveIn, string id) => openWaveIn != 0 &&
        waveInGetID(openWaveIn, out uint index) == 0 && index != Mapper && SameEndpoint(Endpoint(index), id);

    internal static bool SameEndpoint(string? actual, string expected) =>
        !string.IsNullOrEmpty(actual) && string.Equals(actual, expected, StringComparison.Ordinal);

    private static string? Endpoint(uint index)
    {
        if (GetSize((nint)index, InstanceIdSize, out uint bytes, 0) != 0 ||
            bytes is < 4 or > 8192 || bytes % 2 != 0) return null;
        var id = new StringBuilder((int)bytes / 2);
        return GetId((nint)index, InstanceId, id, bytes) == 0 && id.Length > 0 ? id.ToString() : null;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct Caps
    {
        public ushort Manufacturer, Product;
        public uint Version;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Name;
        public uint Formats;
        public ushort Channels, Reserved;
    }

    [DllImport("winmm.dll")] private static extern uint waveInGetNumDevs();
    [DllImport("winmm.dll")] private static extern uint waveInGetID(nint handle, out uint index);
    [DllImport("winmm.dll", ExactSpelling = true, CharSet = CharSet.Unicode)]
    private static extern uint waveInGetDevCapsW(nuint index, out Caps caps, int size);
    [DllImport("winmm.dll", EntryPoint = "waveInMessage")]
    private static extern uint GetPreferred(nint mapper, uint message, out uint index, out uint flags);
    [DllImport("winmm.dll", EntryPoint = "waveInMessage")]
    private static extern uint GetSize(nint index, uint message, out uint bytes, nint unused);
    [DllImport("winmm.dll", EntryPoint = "waveInMessage", ExactSpelling = true, CharSet = CharSet.Unicode)]
    private static extern uint GetId(nint index, uint message, [Out] StringBuilder id, nuint bytes);
}
