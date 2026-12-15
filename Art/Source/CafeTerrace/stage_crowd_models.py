"""Stage the seven final humanoids and waiter using their original FBX geometry and rig.

Usage: python3 stage_crowd_models.py /path/to/notes/cafe-terrace/objects
Runtime materials use external diffuse JPEGs. Omit embedded media bytes while
copying all other FBX property payloads (including compressed arrays) verbatim.
"""
import argparse
from pathlib import Path
import struct
import subprocess
import zipfile
from tempfile import TemporaryDirectory


def without_embedded_images(data):
    if not data.startswith(b"Kaydara FBX Binary"):
        raise ValueError("Expected binary FBX")
    version, = struct.unpack_from("<I", data, 23)
    header = struct.Struct("<QQQB" if version >= 7500 else "<IIIB")
    result = bytearray(data[:27])

    def node(pos, parent):
        end, count, size, name_len = header.unpack_from(data, pos)
        if not end:
            result.extend(bytes(header.size))
            return pos + header.size
        name_start = pos + header.size
        name = data[name_start:name_start + name_len]
        prop = name_start + name_len
        child = prop + size
        if parent == b"Video" and name == b"Content":
            return end
        target = len(result)
        result.extend(data[pos:child])
        while child < end:
            child = node(child, name)
        if child != end:
            raise ValueError("Invalid FBX node boundary")
        header.pack_into(result, target, len(result), count, size, name_len)
        return end

    cursor = 27
    while header.unpack_from(data, cursor)[0]:
        cursor = node(cursor, b"")
    # Footer starts with a null element and a 16-byte file identifier.
    cursor = node(cursor, b"")
    result.extend(data[cursor:cursor + 16])
    version_marker = data.rfind(struct.pack("<I", version))
    if version_marker < cursor + 16 or version_marker - (cursor + 16) > 20:
        raise ValueError("Unexpected FBX footer")
    result.extend(bytes((-len(result)) % 16))
    result.extend(data[version_marker:])
    return result


def stage(objects, dest):
    with TemporaryDirectory() as temp:
        for folder in [next(objects.glob(f"{i:02}_*")) for i in range(1, 8)] + [objects / "waiter"]:
            if folder.name == "waiter":
                name = "Waiter"
                rig = folder / "waiter_retopo_mixamo@Idle.fbx"
                with zipfile.ZipFile(folder / "waiter_retopo_mixamo.zip") as archive:
                    texture = Path(temp) / "waiter.png"
                    texture.write_bytes(archive.read(next(n for n in archive.namelist() if n.lower().endswith("basecolor.png"))))
            else:
                name = folder.name
                rig = folder / "rig" / (name + "_rig.fbx")
                texture, = (folder / "rig/textures").glob("*BaseColor.png")
            lean = without_embedded_images(rig.read_bytes())
            (dest / (name + ".fbx")).write_bytes(lean)
            subprocess.run(["sips", "-Z", "2048", "-s", "format", "jpeg", "-s", "formatOptions",
                            "92", str(texture), "--out", str(dest / (name + ".jpg"))], check=True)
            print(name, rig.stat().st_size, "->", len(lean))


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("objects", type=Path)
    args = parser.parse_args()
    stage(args.objects, Path(__file__).resolve().parents[3] / "Assets/CafeTerrace/Crowd")
