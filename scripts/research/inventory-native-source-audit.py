"""Reproduce the inventory ABI evidence from the existing unpacked capture. No live process access."""
from pathlib import Path
import hashlib
import re
import struct

ROOT = Path(__file__).resolve().parents[2]
module = (ROOT / "artifacts/research/runtime-r00b-20261005/module.bin").read_bytes()
assert hashlib.sha256(module).hexdigest() == "5f52450c7fc026df7e955661274928213f9e9fbb84f46937447a3ace40e97909"
native = (ROOT / "native/d3d9proxy/live_inventory.h").read_text(encoding="utf-8")
base = 0x400000
ranges = {"add": (0x506170, 53), "remove": (0x5061B0, 156), "lookup": (0x506ED0, 111),
          "unlock": (0x5076F0, 337), "disable": (0x507670, 118)}
for name, (address, length) in ranges.items():
    definition = re.search(r"bridge_inventory_" + name + r"_code\[\] = \{([^}]+)\}", native).group(1)
    signature = bytes(int(value, 16) for value in definition.split(",") if value.strip())
    assert signature == module[address-base:address-base+length], name
assert module[0x106170+50:0x106170+53] == bytes.fromhex("c20400")
assert module[0x1061B0+153:0x1061B0+156] == bytes.fromhex("c20400")
for callsite, target, hotbar_load in [(0x4E9E51, 0x506170, 0x4E9E30), (0x4E9EB0, 0x5061B0, 0x4E9E98)]:
    assert module[callsite-base] == 0xE8
    assert callsite + 5 + struct.unpack_from("<i", module, callsite-base+1)[0] == target
    assert module[hotbar_load-base:hotbar_load-base+6] in (bytes.fromhex("8b883c090000"), bytes.fromhex("8b913c090000"))
expected = [0x915AA574,0x04ADF9C7,0xC024157C,0x9608A818,0xEE6B156E,0xFB3D82AC,0xCFC909C3,0xE51C8F72]
for index, value in enumerate(expected):
    assert struct.unpack_from("<I", module, 0x4EEB90+index*28+12)[0] == value
    assert "case 0x%08Xu: return %d;" % (value, index) in native
protocol = (ROOT / "src/Gizmo86.Core/Control/GizmoInventoryProtocol.cs").read_text(encoding="utf-8")
assert set(int(x,16) for x in re.findall(r"0x([0-9A-F]{8})", protocol)) == set(expected)
print("PASS: saved module hash; five complete native signatures; x86 thiscall returns; add/remove wrapper call targets and hotbar loads; eight table hashes and Core/native allowlists.")
