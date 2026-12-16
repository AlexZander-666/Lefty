"""Compress the palette and shared animation with the Windows Compression API."""
import ctypes as c
from pathlib import Path
import struct


def compact(source):
    """Preserve clip timing and row numbers. Intern four-pixel spans and ARGB values."""
    magic, skins, clips, rows = struct.unpack_from('<8sIII', source)
    if (magic, skins, clips) != (b'LEFTYP01', 1, 64):
        raise ValueError('expected Palette.java output')
    table = 20 + clips * 12
    frames = table + rows * 160
    palette, = struct.unpack_from('<I', source, len(source) - 4)
    if not frames < palette < len(source) - 4 or (len(source) - 4 - palette) % 200:
        raise ValueError('invalid palette offset')
    out = bytearray(source[:table])
    out[:8] = b'LEFTYP02'
    quads = {}
    for values in struct.iter_unpack('<4I', source[table:frames]):
        index = quads.setdefault(values, len(quads))
        out.extend(struct.pack('<H', index))
    for at in range(20, table, 12):
        offset, = struct.unpack_from('<I', source, at)
        struct.pack_into('<I', out, at, offset - frames + len(out))
    out.extend(source[frames:palette])
    quad_start = len(out)
    for values in quads:
        out.extend(struct.pack('<4H', *values))
    palette_start = len(out)
    colors = {}
    for value, in struct.iter_unpack('<I', source[palette:-4]):
        out.append(colors.setdefault(value, len(colors)))
    # Fixed-size ARGB table so each byte is a valid subscript.
    out.extend(struct.pack('<256I', *colors, *([0] * (256 - len(colors)))))
    out.extend(struct.pack('<II', quad_start, palette_start))
    return bytes(out)


root = Path(__file__).resolve().parents[2]
raw = compact((root / 'artifacts/android12/palette.bin').read_bytes())
cab = c.WinDLL('cabinet',use_last_error=True)
handle = c.c_void_p()
if not cab.CreateCompressor(5,None,c.byref(handle)):
    raise c.WinError(c.get_last_error())
try:
    dest = c.create_string_buffer(len(raw)+65536)
    size = c.c_size_t()
    if not cab.Compress(handle,raw,c.c_size_t(len(raw)),dest,c.c_size_t(len(dest)),c.byref(size)):
        raise c.WinError(c.get_last_error())
    packed = b'LEFTYZ03'+struct.pack('<II',size.value,len(raw))+dest[:size.value]
finally:
    cab.CloseCompressor(handle)
(root / 'assets/Lefty-pet.lzms').write_bytes(packed)
print(len(packed))
