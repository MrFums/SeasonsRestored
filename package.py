#!/usr/bin/env python3
"""Builds the release zip: the server mod, the client plugin and the snow cover shader, each in its place.

  python3 package.py [--out DIR] [--no-build] [--spt DIR]

  --out DIR    where the zip goes (default: dist/, which git ignores).
  --no-build   zip what is already in bin/Release and Client/bin/Release.
  --spt DIR    the SPT 5.0 folder to build against (default: spt-path.txt).

Only the files named in main() go in, never a PDB. The five season texture packs come from packs/, which git ignores:
without them there is no zip, so what ships is what was tested. Before the zip is kept, every file in it is searched for local paths, email addresses and the words in "SeasonsRestored Files/privacy-words.txt"
(one per line, not case-sensitive; the folder is never committed). A hit, or no such list, and there is no zip.
"""
import argparse, io, os, re, struct, subprocess, sys, tempfile, zipfile
from concurrent.futures import ProcessPoolExecutor

HERE = os.path.dirname(os.path.abspath(__file__))
WORDS = os.path.join(HERE, "SeasonsRestored Files", "privacy-words.txt")
SERVER = "SPT_Runtime/user/mods/SeasonsRestored/"
CLIENT = "BepInEx/plugins/SeasonsRestored/"

# local paths (a drive or home folder with something after it), cloud folders, email addresses
PATTERNS = [
    ("a Windows path", re.compile(rb"(?<![a-z0-9])[a-z]:[\\/]+(users|games|code|projects|dev|src|repos|spt|navpilot)\b", re.I)),
    ("a Linux path", re.compile(rb"(?<![a-z0-9_.])/(home|root|users|mnt|media)/[a-z0-9_.-]+", re.I)),
    ("a temp path", re.compile(rb"(?<![a-z0-9_.])/tmp/[a-z0-9_.-]+", re.I)),
    ("a cloud folder", re.compile(rb"my drive|onedrive|google ?drive|code projects", re.I)),
    ("a PDB reference", re.compile(rb"[a-z0-9_]\.pdb\b", re.I)),
    ("an email address", re.compile(rb"[a-z0-9._%+-]{3,}@[a-z0-9-]{2,}\.(com|net|org|io|dev|gg|me|co|uk|de)\b", re.I)),
]


def fail(message):
    sys.exit("NOT PACKAGED: " + message)


def snow_pictures():
    """The pictures the client asks of snowcover.swpack; without one of them there is no snow cover at all."""
    names = re.search(rb"PictureNames = \{([^}]*)\}", read("Client", "SnowCover.cs")).group(1)
    return {n.decode() for n in re.findall(rb'"([^"]+)"', names)}


def pack_names(path):
    with open(path, "rb") as f:
        count = struct.unpack("<4sIII", f.read(16))[2]
        names = set()
        for _ in range(count):
            names.add(f.read(struct.unpack("<BBBBH", f.read(6))[4]).decode("utf-8"))
            f.seek(struct.unpack("<iiIIII", f.read(24))[5], 1)
    return names


def read(*parts):
    with open(os.path.join(HERE, *parts), "rb") as f:
        return f.read()


def version():
    """The one version all three places must agree on."""
    found = {
        "SeasonsRestored.csproj": re.search(rb"<Version>([^<]+)<", read("SeasonsRestored.csproj")),
        "SeasonsRestored.Client.csproj": re.search(rb"<Version>([^<]+)<", read("Client", "SeasonsRestored.Client.csproj")),
        "ModMetadata.cs": re.search(rb'Version\s*\{[^}]*\}\s*=\s*new\("([^"]+)"', read("ModMetadata.cs")),
        "Plugin.cs": re.search(rb'const string Version = "([^"]+)"', read("Client", "Plugin.cs")),
    }
    versions = {name: m.group(1).decode() if m else None for name, m in found.items()}
    if None in versions.values() or len(set(versions.values())) != 1:
        fail(f"the versions differ: {versions}")
    return versions["Plugin.cs"]


def build(project, out, spt):
    command = ["dotnet", "build", os.path.join(HERE, project), "-c", "Release", "-nologo", "-v", "q", "-o", out]
    if spt:
        command.append(f"-p:SPTPath={spt}")
    done = subprocess.run(command, capture_output=True, text=True)
    if done.returncode:
        errors = sorted({line for line in done.stdout.splitlines() if ": error " in line})
        fail(f"{project} doesn't build:\n" + "\n".join(errors[:10] or [done.stdout[-1500:] + done.stderr[-500:]]))


def words():
    if not os.path.isfile(WORDS):
        fail('no "SeasonsRestored Files/privacy-words.txt": write your name, user name and email in it, one per line')
    with open(WORDS, encoding="utf-8") as f:
        found = [line.strip() for line in f if line.strip() and not line.startswith("#")]
    if not found:
        fail("privacy-words.txt is empty")
    return found


def scan(name, data, secret):
    """What in one file mustn't leave this PC. Text in a DLL can be UTF-16, so look at it with the zero bytes out too."""
    hits = []
    for view in (data, data.replace(b"\0", b"")):
        for what, pattern in PATTERNS:
            hits += [f"{name}: {what}: {m.group(0)[:60].decode('latin-1')}" for m in pattern.finditer(view)]
        low = view.lower()
        hits += [f"{name}: word {i + 1} of privacy-words.txt" for i, word in enumerate(secret) if word.lower().encode() in low]
    return sorted(set(hits))


def packed(job):
    """One file, checked and compressed into a zip of its own: the big ones take a minute each."""
    name, path, secret = job
    with open(path, "rb") as f:
        data = f.read()
    part = io.BytesIO()
    with zipfile.ZipFile(part, "w", zipfile.ZIP_DEFLATED, compresslevel=9) as z:
        z.writestr(name, data)
    return name, len(data), scan(name, data, secret), part.getvalue()


def join(parts, target):
    """The one-file zips as one zip, without compressing again."""
    directory, at = b"", 0
    with open(target, "wb") as out:
        for part in parts:
            with zipfile.ZipFile(io.BytesIO(part)) as z:
                start = z.start_dir
            end = part.rindex(b"PK\5\6")
            entry = bytearray(part[start:end])
            struct.pack_into("<I", entry, 42, at)
            out.write(part[:start])
            directory += entry
            at += start
        out.write(directory + struct.pack("<4s4H2IH", b"PK\5\6", 0, 0, len(parts), len(parts), len(directory), at, 0))
    with zipfile.ZipFile(target) as z:
        if z.testzip() or len(z.namelist()) != len(parts):
            fail("the zip doesn't read back")


def main():
    ap = argparse.ArgumentParser(description="Build SeasonsRestored's release zip.")
    ap.add_argument("--out", default=os.path.join(HERE, "dist"))
    ap.add_argument("--no-build", action="store_true")
    ap.add_argument("--spt")
    a = ap.parse_args()
    secret = words()
    number = version()

    with tempfile.TemporaryDirectory() as temp:
        if a.no_build:
            server = os.path.join(HERE, "bin", "Release", "SeasonsRestored")
            client = os.path.join(HERE, "Client", "bin", "Release")
        else:
            server, client = os.path.join(temp, "server"), os.path.join(temp, "client")
            build("SeasonsRestored.csproj", server, a.spt)
            build(os.path.join("Client", "SeasonsRestored.Client.csproj"), client, a.spt)

        files = {
            SERVER + "SeasonsRestored.dll": os.path.join(server, "SeasonsRestored.dll"),
            SERVER + "config/config.jsonc": os.path.join(HERE, "config", "config.jsonc"),
            SERVER + "LICENSE": os.path.join(HERE, "LICENSE"),
            CLIENT + "SeasonsRestored.Client.dll": os.path.join(client, "SeasonsRestored.Client.dll"),
            CLIENT + "packs/snowcover.bundle": os.path.join(HERE, "ShaderSource", "snowcover.bundle"),
            CLIENT + "LICENSE": os.path.join(HERE, "LICENSE"),
        }
        for season in ("winter", "summer", "spring", "spring_early", "autumn_late", "snowcover"):
            files[CLIENT + f"packs/{season}.swpack"] = os.path.join(HERE, "packs", f"{season}.swpack")
        for name, path in files.items():
            if not os.path.isfile(path):
                fail(f"{os.path.basename(path)} is missing")
            if name.lower().endswith(".pdb"):
                fail(f"{name} mustn't ship")
        missing = snow_pictures() - pack_names(files[CLIENT + "packs/snowcover.swpack"])
        if missing:
            fail(f"snowcover.swpack has no {', '.join(sorted(missing))}: there would be no snow cover")
        with ProcessPoolExecutor(min(8, os.cpu_count() or 1)) as pool:
            done = list(pool.map(packed, [(name, path, secret) for name, path in files.items()]))
        hits = [hit for d in done for hit in d[2]]
        if hits:
            fail("private details in the files:\n  " + "\n  ".join(hits))

    os.makedirs(a.out, exist_ok=True)
    target = os.path.join(a.out, f"SeasonsRestored-{number}-SPT5.0.zip")
    join([d[3] for d in done], target)
    print(f"{os.path.basename(target)}: {os.path.getsize(target):,} bytes, no private details found")
    for name, size, _, _ in done:
        print(f"  {size:>11,}  {name}")


if __name__ == "__main__":
    main()
