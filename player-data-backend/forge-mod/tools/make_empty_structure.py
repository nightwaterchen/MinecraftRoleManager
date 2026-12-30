"""Writes the GameTest template housebridge:empty (16x16x16 of nothing) as GZip NBT.

Run from anywhere with `python -I tools/make_empty_structure.py`; only the standard library is used.
The output is committed, so this only needs to run again if the template changes.
"""
import gzip
import pathlib
import struct

TAG_END, TAG_INT, TAG_STRING, TAG_LIST, TAG_COMPOUND = 0, 3, 8, 9, 10
DATA_VERSION_1_20_1 = 3465


def text(value):
    raw = value.encode("utf-8")
    return struct.pack(">H", len(raw)) + raw


def named(tag_type, name, payload):
    return bytes([tag_type]) + text(name) + payload


def int_list(values):
    return bytes([TAG_INT]) + struct.pack(">i", len(values)) + b"".join(struct.pack(">i", v) for v in values)


def compound_list(payloads):
    return bytes([TAG_COMPOUND]) + struct.pack(">i", len(payloads)) + b"".join(payloads)


def empty_list():
    return bytes([TAG_END]) + struct.pack(">i", 0)


def main():
    air = named(TAG_STRING, "Name", text("minecraft:air")) + bytes([TAG_END])
    root = (
        named(TAG_INT, "DataVersion", struct.pack(">i", DATA_VERSION_1_20_1))
        + named(TAG_LIST, "size", int_list([16, 16, 16]))
        + named(TAG_LIST, "palette", compound_list([air]))
        + named(TAG_LIST, "blocks", empty_list())
        + named(TAG_LIST, "entities", empty_list())
        + bytes([TAG_END])
    )
    data = named(TAG_COMPOUND, "", root)
    out = pathlib.Path(__file__).resolve().parent.parent / "src/main/resources/data/housebridge/structures/empty.nbt"
    out.parent.mkdir(parents=True, exist_ok=True)
    out.write_bytes(gzip.compress(data, mtime=0))
    print(f"wrote {out} ({out.stat().st_size} bytes)")


if __name__ == "__main__":
    main()
