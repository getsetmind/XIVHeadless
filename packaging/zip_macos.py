"""Create a Unix ZIP on the Windows build host, preserving the command's execute bit."""
from pathlib import Path
import re
import sys
from zipfile import ZIP_DEFLATED, ZipFile, ZipInfo


def package(stage, destination):
    required = {
        "XIVHeadless.command", "LICENSE", "THIRD_PARTY.md", "README.md", "ReShade-LICENSE.md",
        "licenses/Zig-LICENSE.txt",
        "bin/probe/dxgi.dll", "bin/probe/XIVHeadless.RenderTest.exe", "bin/XIVHeadless.Session.exe",
        "plugin/XIVHeadless.dll", "plugin/XIVHeadless.json", "lib/client.sh", "bin/xiv-clone",
    }
    files = {p.relative_to(stage).as_posix(): p for p in stage.rglob("*") if p.is_file()}
    notices = {name for name in files if name.startswith("licenses/ReShade/") and
               Path(name).name.lower().startswith(("license", "copying"))}
    if not notices or files.keys() != required | notices:
        raise ValueError(f"Unexpected package contents: {files.keys() ^ (required | notices)}")
    draft = stage.parent / destination.name
    with ZipFile(draft, "w", compression=ZIP_DEFLATED) as archive:
        for name, path in sorted(files.items()):
            data = path.read_bytes()
            if not data or path.is_symlink():
                raise ValueError(f"Expected a nonempty regular file: {name}")
            if name.startswith(("bin/", "plugin/")):
                # Look for build paths, including the debugger record in a PE.
                plain = data.replace(b"\0", b"").replace(b"\\", b"/")
                if re.search(rb"(?i)(?:[A-Z]:/users/|/Users/|/home/)[^/\s]+/", plain):
                    raise ValueError(f"Private build path in {name}")
            if name == "bin/xiv-clone" and not data.startswith(bytes.fromhex("cffaedfe0c000001")):
                raise ValueError("Expected an arm64 Mach-O executable")
            if name in ("XIVHeadless.command", "lib/client.sh"):
                data = data.replace(b"\r\n", b"\n")
                if (name.endswith(".command") and not data.startswith(b"#!/bin/bash\n")) or b"\r" in data:
                    raise ValueError("Expected a Bash script with Unix line endings")
            entry = ZipInfo(f"XIVHeadless/{name}")
            entry.create_system = 3
            executable = name in {"XIVHeadless.command", "bin/xiv-clone"}
            entry.external_attr = (0o100755 if executable else 0o100644) << 16
            archive.writestr(entry, data, compress_type=ZIP_DEFLATED)
    with ZipFile(draft) as archive:
        executable = ("XIVHeadless/XIVHeadless.command", "XIVHeadless/bin/xiv-clone")
        if archive.testzip() or any(not archive.getinfo(n).external_attr >> 16 & 0o100 for n in executable):
            raise ValueError("Invalid ZIP")
    draft.replace(destination)


if __name__ == "__main__":
    package(Path(sys.argv[1]), Path(sys.argv[2]))
