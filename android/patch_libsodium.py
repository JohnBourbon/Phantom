#!/usr/bin/env python3
"""Patch NIKKE's Android libsodium.so so crypto_kx_client_session_keys uses the
Phantom server public key instead of the official one (Android equivalent of the
PC launcher's patched sodium.dll).

Usage:  python patch_libsodium.py libsodium_orig.so libsodium_phantom.so [base64_pubkey]
Needs:  pip install pyelftools capstone

Generic: finds the function via .dynsym, locates the copy of the server_pk argument
(x4) near the start of the function, and replaces it with `adr xN, KEY`, where KEY
is 32 zero bytes of padding in the first loaded segment (within ADR's +-1MB range).
"""
import base64, re, struct, sys
from elftools.elf.elffile import ELFFile
import capstone

# JsonDb.ServerPublicKey in Phantom/Phantom/Database/JsonDb.cs
DEFAULT_PK = "04hFDd1e/BOEF2h4b0MdkX2h6W5REeqyW+0r9+eSeh0="


def main():
    src, dst = sys.argv[1], sys.argv[2]
    pk = base64.b64decode(sys.argv[3] if len(sys.argv) > 3 else DEFAULT_PK)
    assert len(pk) == 32
    data = bytearray(open(src, "rb").read())
    elf = ELFFile(open(src, "rb"))

    def v2o(va):  # vaddr -> file offset
        for seg in elf.iter_segments():
            if seg["p_type"] == "PT_LOAD" and seg["p_vaddr"] <= va < seg["p_vaddr"] + seg["p_filesz"]:
                return va - seg["p_vaddr"] + seg["p_offset"]
        raise ValueError(hex(va))

    if pk in data:
        sys.exit("The Phantom key is already present; this looks like it's already patched.")

    sym = {s.name: s["st_value"] for s in elf.get_section_by_name(".dynsym").iter_symbols()}
    fn = sym["crypto_kx_client_session_keys"]
    md = capstone.Cs(capstone.CS_ARCH_ARM64, capstone.CS_MODE_ARM)
    md.detail = True
    insns = list(md.disasm(bytes(data[v2o(fn):v2o(fn) + 0x100]), fn))

    # The first "mov xA, x4" instructions (copies of server_pk). Rewrite the first one as
    # adr xA, KEY and the rest as mov xB, xA so every copy points to our key.
    movs = [i for i in insns if i.mnemonic == "mov" and i.op_str.endswith(", x4")]
    if not movs:
        for i in insns: print(hex(i.address), i.mnemonic, i.op_str)
        sys.exit("No 'mov xN, x4' found: the function changed, review the disassembly by hand.")

    # 32-byte, 16-aligned cave inside the R segment (note/padding), within 1MB
    first_seg = next(s for s in elf.iter_segments() if s["p_type"] == "PT_LOAD")
    # Must start after the ELF header + program headers (their zero fields are NOT free).
    # Preferred: the zero padding inside .note.android.ident (unused at runtime).
    start = elf["e_phoff"] + elf["e_phnum"] * elf["e_phentsize"]
    note = elf.get_section_by_name(".note.android.ident")
    if note is not None:
        start = max(start, note["sh_offset"])
    cave = None
    for m in re.finditer(rb"\x00{48,}", bytes(data[start:first_seg["p_filesz"]])):
        off = (m.start() + start + 15) & ~15
        if off + 32 <= m.end() + start and abs(movs[0].address - off) < 0xFFF00:
            cave = off; break
    assert cave, "no cave found"
    data[cave:cave + 32] = pk  # first segment: file offset == vaddr

    def reg(op): return int(op.split(",")[0].strip()[1:])
    r0 = reg(movs[0].op_str)
    imm = (cave - movs[0].address) & 0x1FFFFF
    adr = 0x10000000 | ((imm & 3) << 29) | ((imm >> 2) << 5) | r0
    data[v2o(movs[0].address):v2o(movs[0].address) + 4] = struct.pack("<I", adr)
    for m in movs[1:]:
        rb_ = reg(m.op_str)  # mov xB, xA  == orr xB, xzr, xA
        data[v2o(m.address):v2o(m.address) + 4] = struct.pack("<I", 0xAA0003E0 | (r0 << 16) | rb_)

    open(dst, "wb").write(data)
    print(f"OK: key at 0x{cave:x}; patched {len(movs)} instruction(s) in crypto_kx_client_session_keys")
    for i in md.disasm(bytes(data[v2o(movs[0].address) - 8:v2o(movs[-1].address) + 8]), movs[0].address - 8):
        print("  ", hex(i.address), i.mnemonic, i.op_str)


if __name__ == "__main__":
    main()
