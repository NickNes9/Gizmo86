"""Offline inventory of legacy game captures. Never attaches to or executes the game.

Legacy region metadata is untrusted: dump-all used VirtualQuery on its own process.
Only compare mapped byte ranges; do not use its protection/type labels as target evidence.
"""
import argparse
import hashlib
import json
import re
import shutil
import struct
from pathlib import Path


def digest(data):
    return hashlib.sha256(data).hexdigest()


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--captures", type=Path, required=True)
    parser.add_argument("--out", type=Path, required=True)
    args = parser.parse_args()
    if args.out.exists():
        raise SystemExit("Use a new output directory; evidence is never overwritten.")
    source = args.captures.resolve()
    module = (source / "module.bin").read_bytes()
    regions = (source / "regions.bin").read_bytes()
    base = int((source / "base.txt").read_text().strip().split("=")[1])
    pe = struct.unpack_from("<I", module, 60)[0]
    if module[:2] != b"MZ" or module[pe:pe + 4] != b"PE\0\0":
        raise SystemExit("Not a module PE image.")
    if struct.unpack_from("<H", module, pe + 4)[0] != 0x14c:
        raise SystemExit("Only the documented x86 capture is supported here.")
    report = {"source": str(source), "moduleBase": hex(base),
              "legacyMapTrusted": False, "captureAtomic": False,
              "sourceExecutableFingerprintAtCapture": "not recorded",
              "files": {}, "moduleOverlaps": [], "anchors": []}
    for line in (source / "region-map.txt").read_text().splitlines():
        match = re.match(r"0x([0-9A-F]+) 0x([0-9A-F]+)\s+(\d+).*blob 0x([0-9A-F]+)", line)
        if not match:
            continue
        start, end, size, offset = int(match[1], 16), int(match[2], 16), int(match[3]), int(match[4], 16)
        if end - start != size or offset + size > len(regions):
            raise SystemExit("Invalid legacy blob bounds.")
        lo, hi = max(start, base), min(end, base + len(module))
        if hi > lo:
            a = module[lo - base:hi - base]
            b = regions[offset + lo - start:offset + hi - start]
            report["moduleOverlaps"].append({"start": hex(lo), "size": len(a), "equal": a == b})
    for name in (b"ChangeFOV\0", b"FOV\0", b"ENABLE_CHEAT\0", b"DEBUG_MENU\0",
                 b"DEBUG_PHYSICS\0", b"SKIP_ALL_INTRO_SCREENS\0",
                 b"vsProjectionMatrix", b"vsWorldViewProjectionMatrix"):
        cursor = 0
        while True:
            at = module.find(name, cursor)
            if at < 0:
                break
            target = base + at
            pointer = struct.pack("<I", target)
            refs, pos = [], 0
            while True:
                pos = module.find(pointer, pos)
                if pos < 0:
                    break
                refs.append(hex(base + pos))
                pos += 1
            report["anchors"].append({"name": name.rstrip(b"\0").decode(), "rva": hex(at),
                                      "va": hex(target), "modulePointerOccurrences": refs})
            cursor = at + len(name)
    args.out.mkdir(parents=True)
    for name in ("module.bin", "regions.bin", "region-map.txt", "base.txt"):
        data = (source / name).read_bytes()
        shutil.copyfile(source / name, args.out / name)
        report["files"][name] = {"size": len(data), "sha256": digest(data),
                                 "sourceMtimeNs": (source / name).stat().st_mtime_ns}
    # Analysis PE only: loaded-image offsets are RVAs. Never execute this artifact.
    analysis = bytearray(module)
    count, optional_size = struct.unpack_from("<H", analysis, pe + 6)[0], struct.unpack_from("<H", analysis, pe + 20)[0]
    table = pe + 24 + optional_size
    struct.pack_into("<I", analysis, pe + 24 + 28, base)
    for i in range(count):
        entry = table + i * 40
        virtual_size, rva = struct.unpack_from("<II", analysis, entry + 8)
        if rva > len(analysis):
            raise SystemExit("Section outside captured module.")
        struct.pack_into("<II", analysis, entry + 16, min(virtual_size, len(analysis) - rva), rva)
    (args.out / "module-analysis.pe").write_bytes(analysis)
    report["analysisFile"] = {"name": "module-analysis.pe", "sha256": digest(analysis), "execute": False}
    (args.out / "inventory.json").write_text(json.dumps(report, indent=2) + "\n", encoding="utf-8")
    print(json.dumps({"base": hex(base), "overlapBytes": sum(x["size"] for x in report["moduleOverlaps"]),
                      "allOverlapsEqual": all(x["equal"] for x in report["moduleOverlaps"]),
                      "anchors": len(report["anchors"]), "report": str(args.out / "inventory.json")}))


if __name__ == "__main__":
    main()
