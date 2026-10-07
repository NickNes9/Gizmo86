"""Offline Wii DATA DOL inventory and non-runnable ELF wrapper for disassembly."""
import argparse
import hashlib
import json
import struct
import sys
from pathlib import Path


def main():
    p = argparse.ArgumentParser(description=__doc__)
    p.add_argument("--sys", type=Path, required=True)
    p.add_argument("--out", type=Path, required=True)
    p.add_argument("--capstone-dir", type=Path)
    p.add_argument("--trace", action="append", default=[], help="VA:size, each in decimal or 0x hex")
    a = p.parse_args()
    if a.out.exists():
        raise SystemExit("Use a new evidence directory.")
    d = (a.sys / "main.dol").read_bytes()
    sections = []
    for i in range(18):
        offset, va, size = (struct.unpack_from(">I", d, b + i * 4)[0] for b in (0, 0x48, 0x90))
        if not size:
            continue
        if offset < 0x100 or offset + size > len(d):
            raise SystemExit("DOL section outside source bounds.")
        sections.append(dict(name=f".text{i}" if i < 7 else f".data{i-7}", offset=offset,
                             va=va, size=size, executable=i < 7))
    def address(offset):
        for s in sections:
            if s["offset"] <= offset < s["offset"] + s["size"]:
                return s["va"] + offset - s["offset"]
        return None
    anchors = []
    for name in ("ChangeFOV", "CameraStartWideScreen", "CameraEndWideScreen"):
        offset = d.find(name.encode() + b"\0")
        if offset < 0 or address(offset) is None:
            continue
        va = address(offset)
        refs, cursor = [], 0
        while True:
            cursor = d.find(struct.pack(">I", va), cursor)
            if cursor < 0:
                break
            if cursor % 4 == 0 and address(cursor) is not None and cursor + 16 <= len(d):
                refs.append(dict(fileOffset=hex(cursor), va=hex(address(cursor)),
                                 dwords=[hex(x) for x in struct.unpack_from(">4I", d, cursor)]))
            cursor += 1
        anchors.append(dict(name=name, fileOffset=hex(offset), va=hex(va), pointerOccurrences=refs))
    # Preserve section bytes/addresses; replace only DOL header with analysis ELF header.
    image = bytearray(d)
    names = b"\0" + b"".join(s["name"].encode() + b"\0" for s in sections) + b".shstrtab\0"
    names_offset = len(image)
    image.extend(names)
    image.extend(b"\0" * (-len(image) % 4))
    shoff = len(image)
    image.extend(bytes(40))
    name_offset = 1
    for s in sections:
        image.extend(struct.pack(">10I", name_offset, 1, 6 if s["executable"] else 3,
                                 s["va"], s["offset"], s["size"], 0, 0, 4, 0))
        name_offset += len(s["name"]) + 1
    image.extend(struct.pack(">10I", name_offset, 3, 0, 0, names_offset, len(names), 0, 0, 1, 0))
    ident = b"\x7fELF\x01\x02\x01" + bytes(9)
    header = struct.pack(">16sHHIIIIIHHHHHH", ident, 2, 20, 1,
                         struct.unpack_from(">I", d, 0xe0)[0], 0, shoff, 0, 52, 0, 0, 40,
                         len(sections) + 2, len(sections) + 1)
    image[:len(header)] = header
    a.out.mkdir(parents=True)
    (a.out / "wii-analysis.elf").write_bytes(image)
    report = dict(source=str((a.sys / "main.dol").resolve()), size=len(d), sha256=hashlib.sha256(d).hexdigest(),
                  discId=(a.sys / "boot.bin").read_bytes()[:6].decode("ascii"),
                  entry=hex(struct.unpack_from(">I", d, 0xe0)[0]), sections=sections, anchors=anchors,
                  analysisOnly=True, executesGame=False, widescreenBehaviorVerified=False)
    if a.trace:
        if a.capstone_dir:
            sys.path.insert(0, str(a.capstone_dir))
        import capstone as cs
        decoder = cs.Cs(cs.CS_ARCH_PPC, cs.CS_MODE_32 | cs.CS_MODE_BIG_ENDIAN | cs.CS_MODE_PS)
        decoder.skipdata = True  # Preserve unsupported words explicitly as .byte, never invent decoding.
        report["decoder"] = {"pythonVersion": cs.__version__, "nativeVersion": list(cs.cs_version()),
                             "mode": "PowerPC32 big endian paired singles", "unknown": ".byte"}
        report["traces"] = []
        for trace in a.trace:
            va, size = (int(x, 0) for x in trace.split(":"))
            s = next((s for s in sections if s["va"] <= va and va + size <= s["va"] + s["size"]), None)
            if s is None or size <= 0 or size > 4096 or va % 4 or size % 4:
                raise SystemExit("Trace must be aligned, bounded and within one section.")
            offset = s["offset"] + va - s["va"]
            text = "\n".join(f"0x{i.address:08x} {i.bytes.hex()} {i.mnemonic} {i.op_str}"
                             for i in decoder.disasm(d[offset:offset + size], va)) + "\n"
            name = f"trace-{va:08x}.asm"
            (a.out / name).write_text(text, encoding="utf-8")
            report["traces"].append(dict(va=hex(va), size=size, file=name, sha256=hashlib.sha256(text.encode()).hexdigest()))
    (a.out / "inventory.json").write_text(json.dumps(report, indent=2) + "\n", encoding="utf-8")
    print(json.dumps(dict(size=len(d), sha256=report["sha256"], discId=report["discId"], anchors=len(anchors))))


if __name__ == "__main__":
    main()
