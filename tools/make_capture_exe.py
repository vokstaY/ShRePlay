"""
Make ShRePlayCapture.exe from a BtbN ffmpeg.exe build: same program, plus a version resource, so Windows Task
Manager shows it as "ShRePlay Capture" instead of a bare "ffmpeg.exe". The existing resources (the manifest) are
copied as they are; the new resource directory goes into an extra section at the end of the file and the resource
data directory points to it. Nothing else in the file changes.

usage: python3 make_capture_exe.py ffmpeg.exe ShRePlayCapture.exe 1.6.2.0
"""
import struct, sys
import pefile

def utf16z(s):
    return s.encode('utf-16-le') + b'\0\0'

def pad4(b):
    return b + b'\0' * ((4 - len(b) % 4) % 4)

def node(key, value=b'', value_len=0, typ=1, children=b''):
    # VS_VERSIONINFO-style block: wLength, wValueLength, wType, szKey, padding, value, padding, children
    head = struct.pack('<HHH', 0, value_len, typ) + utf16z(key)
    body = pad4(head) + (pad4(value) if children else value)
    data = (pad4(body) + children) if children else body
    return struct.pack('<H', len(data)) + data[2:]

def string_entry(key, text):
    v = utf16z(text)
    return pad4(node(key, v, len(v) // 2, 1))

def version_info(ver, strings):
    a, b, c, d = [int(x) for x in ver.split('.')]
    ms, ls = (a << 16) | b, (c << 16) | d
    fixed = struct.pack('<13I', 0xFEEF04BD, 0x00010000, ms, ls, ms, ls, 0x3F, 0, 0x00040004, 1, 0, 0, 0)
    table = b''.join(string_entry(k, v) for k, v in strings)
    string_table = pad4(node('040904B0', children=table, typ=1))
    sfi = pad4(node('StringFileInfo', children=string_table, typ=1))
    var = pad4(node('Translation', struct.pack('<HH', 0x0409, 0x04B0), 4, 0))
    vfi = pad4(node('VarFileInfo', children=var, typ=1))
    return node('VS_VERSION_INFO', fixed, len(fixed), 0, sfi + vfi)

def build_rsrc(entries, base_rva):
    """entries: list of (type_id, name_id, lang_id, data); ids only. Returns section bytes."""
    types = sorted(set(e[0] for e in entries))
    # layout: root dir, then per type a name dir, then per (type,name) a lang dir, then data entries, then data
    dirs = []      # (key, entry list)
    root = [(t, ('type', t)) for t in types]
    tree = {}
    for t, n, l, d in entries:
        tree.setdefault(t, {}).setdefault(n, []).append((l, d))
    out_dirs = [('root', root)]
    for t in types:
        out_dirs.append((('type', t), [(n, ('name', t, n)) for n in sorted(tree[t])]))
        for n in sorted(tree[t]):
            out_dirs.append((('name', t, n), [(l, ('data', t, n, l)) for l, _ in sorted(tree[t][n])]))
    offsets, pos = {}, 0
    for key, items in out_dirs:
        offsets[key] = pos
        pos += 16 + 8 * len(items)
    data_entries = [(t, n, l, d) for t in types for n in sorted(tree[t]) for l, d in sorted(tree[t][n])]
    for t, n, l, d in data_entries:
        offsets[('data', t, n, l)] = pos
        pos += 16
    blobs, data_pos = {}, (pos + 15) & ~15
    for t, n, l, d in data_entries:
        blobs[(t, n, l)] = data_pos
        data_pos = (data_pos + len(d) + 15) & ~15
    out = bytearray(data_pos)
    for key, items in out_dirs:
        o = offsets[key]
        struct.pack_into('<IIHHHH', out, o, 0, 0, 0, 0, 0, len(items))
        for i, (ident, target) in enumerate(items):
            is_dir = target[0] != 'data'
            struct.pack_into('<II', out, o + 16 + 8 * i, ident, offsets[target] | (0x80000000 if is_dir else 0))
    for t, n, l, d in data_entries:
        o = offsets[('data', t, n, l)]
        struct.pack_into('<IIII', out, o, base_rva + blobs[(t, n, l)], len(d), 0, 0)
        out[blobs[(t, n, l)]:blobs[(t, n, l)] + len(d)] = d
    return bytes(out)

def main(src, dst, ver):
    pe = pefile.PE(src)
    entries = []
    for e in pe.DIRECTORY_ENTRY_RESOURCE.entries:
        if e.id == 16:
            continue                                    # replaced below
        for e2 in e.directory.entries:
            for e3 in e2.directory.entries:
                d = e3.data.struct
                entries.append((e.id, e2.id, e3.id, pe.get_data(d.OffsetToData, d.Size)))
    short = '.'.join(ver.split('.')[:3])
    entries.append((16, 1, 1033, version_info(ver, [
        ('CompanyName', 'ShRePlay'),
        ('FileDescription', 'ShRePlay Capture'),
        ('FileVersion', ver),
        ('InternalName', 'ShRePlayCapture'),
        ('LegalCopyright', 'FFmpeg, LGPL 2.1 or later (see ffmpeg-LICENSE.txt)'),
        ('OriginalFilename', 'ShRePlayCapture.exe'),
        ('ProductName', 'ShRePlay'),
        ('ProductVersion', short),
        ('Comments', 'FFmpeg (ffmpeg.org) recording the screen for ShRePlay'),
    ])))

    oh, fh = pe.OPTIONAL_HEADER, pe.FILE_HEADER
    salign, falign = oh.SectionAlignment, oh.FileAlignment
    last = pe.sections[-1]
    rva = (last.VirtualAddress + max(last.Misc_VirtualSize, last.SizeOfRawData) + salign - 1) & ~(salign - 1)
    data = build_rsrc(entries, rva)
    raw_size = (len(data) + falign - 1) & ~(falign - 1)

    blob = bytearray(pe.write())
    if pe.get_overlay_data_start_offset() is not None:
        raise SystemExit('file has overlay data, not handled')
    raw_ptr = (len(blob) + falign - 1) & ~(falign - 1)
    blob += b'\0' * (raw_ptr - len(blob))
    hdr = pe.DOS_HEADER.e_lfanew + 4 + 20 + fh.SizeOfOptionalHeader + 40 * fh.NumberOfSections
    if hdr + 40 > oh.SizeOfHeaders or any(blob[hdr:hdr + 40]):
        raise SystemExit('no room for another section header')
    # the new resources take the usual name; the old (now unused) section is renamed
    for i, sec in enumerate(pe.sections):
        if sec.Name.rstrip(b'\0') == b'.rsrc':
            off = pe.DOS_HEADER.e_lfanew + 4 + 20 + fh.SizeOfOptionalHeader + 40 * i
            blob[off:off + 8] = b'.rsrc_0\0'
    struct.pack_into('<8sIIIIIIHHI', blob, hdr, b'.rsrc\0\0\0', len(data), rva, raw_size, raw_ptr, 0, 0, 0, 0, 0x40000040)
    blob += data + b'\0' * (raw_size - len(data))

    out = pefile.PE(data=bytes(blob), fast_load=True)
    out.FILE_HEADER.NumberOfSections = fh.NumberOfSections + 1
    out.OPTIONAL_HEADER.SizeOfImage = (rva + len(data) + salign - 1) & ~(salign - 1)
    out.OPTIONAL_HEADER.SizeOfInitializedData += raw_size
    res = out.OPTIONAL_HEADER.DATA_DIRECTORY[2]
    res.VirtualAddress, res.Size = rva, len(data)
    blob = bytearray(out.write())
    out = pefile.PE(data=bytes(blob))
    out.OPTIONAL_HEADER.CheckSum = out.generate_checksum()
    out.write(dst)

if __name__ == '__main__':
    main(sys.argv[1], sys.argv[2], sys.argv[3])
