#!/usr/bin/env python3
"""Per-id provenance of the original text in the string tables (10-importer.md 2.7 / 7.4, s158).

The string tables (`GameData/<folder>/strings/en.json`) mix our own text with lines the games print. The public repo
must not ship the games' lines, so this script finds, for every id, which parts of its value are original text and
where each part sits in the player's own copy, and writes `GameData/<folder>/strings/en.sources.json`:

    "strings": { "<id>": [ { "from": "<version profile>", "parts": [ "<our text>", ["<file>", offset, length], ... ] },
                           ... alternatives, preferred first ... ] }

A part is either our own literal text (format placeholders such as `{0,-10}`, glue spaces, punctuation) or a reference
`[file, offset, length]` into one of the version's files (latin-1 bytes). Files: the raw key file by name, or a decoded
image (`PHANTASI.COM:unpacked` = the EXEPACK-unpacked load image, `MAIN.EXE:root` = III's unpacked root module).
Concatenating the parts of any alternative gives the private table's value exactly (checked here and by the importer's
golden test). The importer (`OpenPhantasie.Importer.Pipelines.ImportedStrings`) resolves the references from the
player's copy into `strings/en.<profile>.json`, which `StringTable.ForGame` lays over the shipped table; the public
repo (10-importer.md 8) ships each such id with the references replaced by "...".

Phantasie IV is not covered: its public `en.json` is the id-keyed patch (ids whose English differs from the Japanese)
and the importer adds the rest from the player's P4.X (4.6).

Phantasie II's Apple II copy (`p2-apple2`, user s159, DIFFERENCES-II D2-050) is added after the rest, so it changes no
other alternative: an id the ST gives gets a `p2-apple2` alternative when every original part of the ST's is found
verbatim in the Apple's programs (the same text), and the ids the Apple prints in its own wording get the
hand-mapped alternatives of `p2_apple2_own_wording.json` (references only, marked `"wording": "own"`: they resolve
to the Apple's text, not to the committed value). The ids neither covers get the remaster's own wording from
`GameData/phantasie2/strings/fallback.en.json` (written by the importer under every imported file).
s212: every `p2-apple2` alternative gets a `p2-apple2-2.1` twin right after it (the Apple's v2.1 8/19/86, an RDOS 3.3
disk pair): the same text, its references moved to where v2.1's files hold the same bytes (a program file by its
Applesoft line, the rest at the same offset), and checked to resolve to v1.0's text.

Phantasie I's Amiga (`p1-amiga-1.0`, s201: an Amiga-only import gives I's tables) prints Zeus's speech in its own
wording (upper case, its own line breaks): `p1_amiga_own_wording.json` maps those ids, added last as `"wording": "own"`
alternatives (`--show-amiga` prints what they resolve to). Phantasie III's Amiga (`p3-amiga-1.0`, s212) does the same
for two lines it words its own way (`p3_amiga_own_wording.json`: the Mystic's Scandor rank line, the greeting answer).
Phantasie III's Apple II v3.0 (`p3-apple2`, s216, DIFFERENCES-III D3-077) too: `p3_apple2_own_wording.json` maps the ids
it prints in its own words (the Mystic, the monsters' answers, combat / dungeon lines, the Astral Plane, the reward
speech) into its programs, added as `"wording": "own"` alternatives after its verbatim ones (`--show-apple3`).
Phantasie III's C64 (`p3-c64` v1.0, `p3-c64-1.2` v1.2 (alt), s221) the same: `p3_c64_own_wording.json`, keyed per
build, maps the ids each build prints in its own words into its `<file>:low7` programs (`--show-c64-3`).

Run with `python3 -I tools/scripts/build_string_sources.py` (`--check` compares with the committed files;
`--folders=phantasie1,shared` limits both to those tables).
"""
from __future__ import annotations

import json
import re
import sys
from pathlib import Path

REPO = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(Path(__file__).resolve().parent))
import re_common  # noqa: E402
import extract_dos_p3_common as p3  # noqa: E402
from a2_rdos import RdosDisk  # noqa: E402
from a2_applesoft import lines as applesoft_lines  # noqa: E402
from extract_a2_p2_tables import text_page  # noqa: E402

GAMEDATA = REPO / "src" / "OpenPhantasie.Data" / "GameData"
RE = REPO / "reverse-engineering"

# Version profile -> {file key: bytes}. Keys are what the importer resolves (ImportedStrings.cs).
def load_versions() -> dict[str, dict[str, bytes]]:
    dos1 = RE / "dos" / "original-files"
    p3exe = p3.MAIN_EXE.read_bytes()
    return {
        "p1-dos-1987": {
            "OV1.OVR": (dos1 / "OV1.OVR").read_bytes(),
            "OV2.OVR": (dos1 / "OV2.OVR").read_bytes(),
            "PHANTASI.COM:unpacked": re_common.unpack_phantasi_com(),
        },
        "p1-amiga-1.0": {"game": (RE / "amiga" / "unpacked" / "PHANT" / "game").read_bytes()},
        "p2-st-1.0": {"PHANT.PRG": (RE / "atari-st" / "phantasie2" / "unpacked" / "disk1" / "PHANT.PRG").read_bytes()},
        "p3-dos-1988": {"MAIN.EXE": p3exe, "MAIN.EXE:root": p3.unpack_root(p3exe)[0]},
        "p3-amiga-1.0": {"PhantasieIII": (RE / "amiga" / "phantasie3" / "unpacked" / "PhantasieIII" / "PhantasieIII").read_bytes()},
        "p4-x68000-1.02": {"P4.X": (RE / "x68000" / "phantasie4" / "unpacked" / "disk1" / "P4.X").read_bytes()},
    }

# Phantasie II, Apple II (4am crack): the Applesoft programs whose names are on one side only (FileSet.Find takes the
# first match, and MN2x / PHANTASIE II are on both), plus SCROLLL0 (Pluto's speech) as its decoded text page.
A2_IMAGES = RE / "apple2" / "original-images" / "phantasie2" / "4am-crack"
A2_PROGRAMS = {"a": ["OUTDOORS2", "TOWN2", "CEMETARY2", "CHAR2", "INTRO2", "INFO"], "b": ["DUNGON2", "WIN"]}
A2_OWN = Path(__file__).resolve().parent / "p2_apple2_own_wording.json"
# s212: Phantasie II v2.1 (p2-apple2-2.1), the A2CAN original pair (RDOS 3.3); its alternatives follow v1.0's.
A2_V21_IMAGES = RE / "apple2" / "original-images" / "phantasie2" / "v2.1-a2can"
A2_V21_SIDES = {"a": "phantasie2-v2.1-side-a-boot.dsk", "b": "phantasie2-v2.1-side-b-dungeon.dsk"}
A2_V21 = "p2-apple2-2.1"
# s201: Phantasie I's Amiga (p1-amiga-1.0): ids it prints in its own wording (Zeus's speech), for an Amiga-only import.
P1A_OWN = Path(__file__).resolve().parent / "p1_amiga_own_wording.json"
# s212: Phantasie III's Amiga (p3-amiga-1.0): two lines it words its own way (the Mystic's Scandor rank, the greeting).
P3A_OWN = Path(__file__).resolve().parent / "p3_amiga_own_wording.json"
# Own-wording files of the Amiga versions, by profile (added last, after every other alternative of the id).
AMIGA_OWN = {"p1-amiga-1.0": P1A_OWN, "p3-amiga-1.0": P3A_OWN}
# s216: Phantasie III's Apple II v3.0 (p3-apple2): the ids it prints in its own wording (D3-077), into its programs.
P3A2_OWN = Path(__file__).resolve().parent / "p3_apple2_own_wording.json"


def load_amiga_own() -> dict[str, dict]:
    """profile → {folder: {id: parts}} of each Amiga own-wording file."""
    return {prof: json.loads(path.read_text(encoding="utf-8"))["strings"]
            for prof, path in AMIGA_OWN.items() if path.exists()}


def a2_page_text(raw: bytes) -> bytes:
    """A text-page dump as the importer's `<file>:page` key: its 24 rows (right-stripped) joined by newlines."""
    return "\n".join(text_page(raw)).encode("latin-1")


def load_apple2() -> dict[str, bytes]:
    out: dict[str, bytes] = {}
    for side, names in A2_PROGRAMS.items():
        disk = RdosDisk(A2_IMAGES / f"phantasie2-4am-side-{side}.dsk")
        for n in names:
            out[n] = disk.read(n)
    out["SCROLLL0:page"] = a2_page_text(RdosDisk(A2_IMAGES / "phantasie2-4am-side-b.dsk").read("SCROLLL0"))
    return out


def load_apple2_v21() -> dict[str, bytes]:
    out: dict[str, bytes] = {}
    for side, names in A2_PROGRAMS.items():
        disk = RdosDisk(A2_V21_IMAGES / A2_V21_SIDES[side])
        for n in names:
            out[n] = disk.read(n)
    out["SCROLLL0:page"] = a2_page_text(RdosDisk(A2_V21_IMAGES / A2_V21_SIDES["b"]).read("SCROLLL0"))
    return out


# The Applesoft programs among the Apple keys (a reference moves with its line); the rest stay at their offset.
A2_APPLESOFT = {"OUTDOORS2", "TOWN2", "CEMETARY2", "INTRO2", "DUNGON2", "WIN"}


def relocate_v21(apple: dict[str, bytes], v21: dict[str, bytes], parts: list) -> list | None:
    """v1.0's references moved to the same bytes in v2.1's files; None when one is not there."""
    out: list = []
    for p in parts:
        if isinstance(p, str):
            out.append(p)
            continue
        name, at, n = p
        want, data = apple[name][at:at + n], v21[name]
        if name in A2_APPLESOFT and apple[name] != data:
            old = next(((q, ln) for q, ln, _ in applesoft_lines(apple[name]) if q <= at < apple[name].index(0, q + 4)), None)
            new = {ln: q for q, ln, _ in applesoft_lines(data)}
            if old is None or old[1] not in new:
                return None
            at = new[old[1]] + at - old[0]
        if data[at:at + n] != want:
            return None
        out.append([name, at, n])
    return out


def add_v21(apple: dict[str, bytes], v21: dict[str, bytes], folder: str, sid: str, alts: list) -> list:
    """Each p2-apple2 alternative followed by its p2-apple2-2.1 twin (same text from v2.1's files)."""
    out = []
    for a in alts:
        out.append(a)
        if a["from"] != "p2-apple2":
            continue
        parts = relocate_v21(apple, v21, a["parts"])
        if parts is None:
            raise SystemExit(f"{folder} {sid}: a p2-apple2 part is not in v2.1's files")
        assert resolve(v21, parts) == resolve(apple, a["parts"]), (folder, sid)
        out.append({"from": A2_V21, **{k: v for k, v in a.items() if k not in ("from", "parts")}, "parts": parts})
    return out


P1 = ["p1-dos-1987", "p1-amiga-1.0"]
P2 = ["p2-st-1.0"]
P3 = ["p3-dos-1988", "p3-amiga-1.0"]
P4 = ["p4-x68000-1.02"]
ALL = P1 + P2 + P3 + P4

# Areas that are ours by definition (the remaster's shell: options, menus, window title).
OURS = ("p1town.sack", "option.", "options.", "menu.", "game.", "core.treasury.", "saveslots.",
        "inventory.sell_x_for_x")  # s175: the Guild treasury is our own text; QoL save slots and modern-inventory selling too

# folder -> (primary versions, secondary versions) for ids not covered by AREA_RULES.
FOLDERS = {
    "phantasie1": (P1, P2 + P3),  # II and III extend I's table
    "phantasie2": (P2, P1),
    "phantasie3": (P3, P1),
    "shared": (ALL, []),
}
# shared table areas that belong to one game
AREA_RULES = [("p1", P1, P2 + P3), ("p2", P2, P1), ("p3", P3, P1), ("p4", P4, [])]

PLACEHOLDER = re.compile(r"\{[^{}]*\}")
MIN_LEN = 4


def candidates(folder: str, sid: str) -> tuple[list[str], list[str]]:
    if folder == "shared":
        area = sid.split(".", 1)[0]
        for prefix, prim, sec in AREA_RULES:
            if area.startswith(prefix) and (len(area) == len(prefix) or not area[len(prefix)].isdigit()):
                return prim, sec
    return FOLDERS[folder]


def segments(value: str) -> list[tuple[str, bool]]:
    """Split into (text, is_placeholder) runs."""
    out, pos = [], 0
    for m in PLACEHOLDER.finditer(value):
        if m.start() > pos:
            out.append((value[pos:m.start()], False))
        out.append((m.group(0), True))
        pos = m.end()
    if pos < len(value):
        out.append((value[pos:], False))
    return out


def core_of(text: str) -> tuple[str, str, str]:
    stripped = text.strip()
    if not stripped:
        return text, "", ""
    lead = text[:len(text) - len(text.lstrip())]
    trail = text[len(text.rstrip()):]
    return lead, stripped, trail


def eligible(core: str) -> bool:
    return len(core) >= MIN_LEN and sum(c.isalpha() for c in core) >= 2


def find(files: dict[str, bytes], core: str):
    try:
        needle = core.encode("latin-1")
    except UnicodeEncodeError:
        return None
    for name, data in files.items():
        at = data.find(needle)
        if at >= 0:
            return [name, at, len(needle)]
    return None


def pieces(files: dict[str, bytes], text: str, runs: bool) -> list[tuple[int, int, list]]:
    """(start, end, ref) pieces of one literal run that are found in a version's files: the whole run (less its outer
    spaces), else (with ``runs``: the game's own versions, not the secondary ones, whose matches would be
    coincidences), for a run of three or more words (the ST joins a box's lines into one sentence), the longest runs of
    two or more whole words (10 characters or more) found, left to right."""
    lead, core, _ = core_of(text)
    if not eligible(core):
        return []
    if (ref := find(files, core)) is not None:
        return [(len(lead), len(lead) + len(core), ref)]
    toks = [(m.start(), m.end()) for m in re.finditer(r"\S+", text)]
    if not runs or len(toks) < 3:
        return []
    out, i = [], 0
    while i < len(toks):
        for j in range(len(toks), i, -1):
            a, b = toks[i][0], toks[j - 1][1]
            piece = text[a:b]
            if j - i >= 2 and len(piece) >= 10 and (ref := find(files, piece)) is not None:
                out.append((a, b, ref))
                i = j
                break
        else:
            i += 1
    return out


def sources_for(versions, folder: str, sid: str, value: str):
    prim, sec = candidates(folder, sid)
    segs = segments(value)
    found: dict[str, dict[int, list]] = {}
    covered: dict[str, set] = {}
    for v in prim + sec:
        found[v] = {i: pieces(versions[v], text, v in prim) for i, (text, ph) in enumerate(segs) if not ph}
        covered[v] = {(i, c) for i, ps in found[v].items() for a, b, _ in ps for c in range(a, b)}
    original = set().union(*(covered[v] for v in prim)) or set().union(*(covered[v] for v in sec))
    if not original:
        return None
    if not any(original <= covered[v] for v in prim + sec):
        # Versions found different pieces (one version's wording, another's coincidences): keep the version that
        # covers most, as the original parts, and the alternatives that cover at least that.
        best = max(prim + sec, key=lambda v: (len(covered[v]), v in prim))
        original = covered[best]
    alts = []
    for v in prim + sec:
        if not original <= covered[v]:
            continue
        parts: list = []
        for i, (text, ph) in enumerate(segs):
            pos = 0
            for a, b, ref in ([] if ph else found[v][i]):
                if a > pos:
                    parts.append(text[pos:a])
                parts.append(ref)
                pos = b
            if pos < len(text):
                parts.append(text[pos:])
        merged: list = []
        for p in parts:
            if isinstance(p, str) and merged and isinstance(merged[-1], str):
                merged[-1] += p
            else:
                merged.append(p)
        resolved = "".join(p if isinstance(p, str) else versions[v][p[0]][p[1]:p[1] + p[2]].decode("latin-1")
                           for p in merged)
        assert resolved == value, (sid, v, resolved, value)
        alts.append({"from": v, "parts": merged})
    return alts


# s212: Phantasie III's Apple II (p3-apple2, an Apple-only III): its v3.0 programs whose names are on one side only. An
# id gets a `p3-apple2` alternative when every original part of III's DOS (or Amiga) alternative is in them verbatim
# (the Apple prints upper case, so mostly status words). The importer resolves them from v3.0's programs only.
A3_IMAGES = RE / "apple2" / "original-images" / "phantasie3" / "woz-original-v3.0"
A3_PROGRAMS = {"side-a-boot": ["TOWN3", "OUTDOORS3", "STARTER", "CEMETARY3", "INTRO3", "QUITER"],
               "side-b-utilities": ["DUNGON3", "BACKUP", "WIN", "DNGLD3", "DNGOUT3"]}


def load_apple3() -> dict[str, bytes]:
    from a2_woz import load_image  # noqa: E402 (a .woz decode; imported here so the other tables need no image)
    out: dict[str, bytes] = {}
    for side, names in A3_PROGRAMS.items():
        disk = RdosDisk(load_image(A3_IMAGES / f"phantasie3-v3.0-disk1-{side}.woz"))
        for n in names:
            out[n] = disk.read(n)
    return out


def apple3_verbatim(apple3: dict[str, bytes], versions, alts: list) -> dict | None:
    """The `p3-apple2` alternative of an id whose DOS III (or Amiga III) parts are all in the Apple's programs."""
    ref = next((a for a in alts if a["from"] in P3), None)
    if ref is None:
        return None
    parts: list = []
    for p in ref["parts"]:
        if isinstance(p, str):
            parts.append(p)
            continue
        if (hit := find(apple3, versions[ref["from"]][p[0]][p[1]:p[1] + p[2]].decode("latin-1"))) is None:
            return None
        parts.append(hit)
    return {"from": "p3-apple2", "parts": parts}


# s216: Phantasie I's C64 (p1-c64, a C64-only I): its v1.4 programs (the raw files, load address included, as the
# importer's FileSet reads them). An id gets a `p1-c64` alternative when every original part of I's DOS (or Amiga)
# alternative is in them verbatim (the C64 prints upper case: status words, sheet labels, combat lines).
C64_IMAGES = RE / "c64" / "original-images" / "phantasie1" / "c64pp"
C64_PROGRAMS = {"phantasie_s1[ssi_1985](v1_4).g64": ["TOWNR", "OUTDOORS"],
                "phantasie_s2[ssi_1985](v1_4).g64": ["DUNGEON", "CEMETARY", "P.END"]}


def load_c64() -> dict[str, bytes]:
    import extract_c64_d64 as d64  # noqa: E402 (a .g64 decode; imported here so the other tables need no image)
    out: dict[str, bytes] = {}
    for image, names in C64_PROGRAMS.items():
        img = d64.load_image(C64_IMAGES / image)
        files = {e["name"]: d64.read_chain(img, *e["start"]) for e in d64.directory(img)}
        for n in names:
            out[n] = files[n]
    return out


# s218: Phantasie III's C64 (p3-c64 = v1.0, p3-c64-1.2 = v1.2 (alt); a C64-only III): its machine-code programs, each
# byte's bit 7 cleared (bit 7 ends every string; the importer's `<file>:low7` key). An id gets an alternative of each
# build when every original part of III's DOS (or Amiga) alternative is in that build's programs verbatim (upper case:
# status words, sheet labels). v1.2's programs are laid out differently, so its alternatives are found in its own files.
C64P3_IMAGES = RE / "c64" / "original-images" / "phantasie3" / "c64pp"
C64P3_PROGRAMS = {
    "p3-c64": {"phantasie_iii_s1[ssi_1987](v1_0)(!).g64": ["PHANT.OBJ"],
               "phantasie_iii_s2[ssi_1987](v1_0)(!).g64": ["TOWN.OBJ", "DUNGEON.OBJ"]},
    "p3-c64-1.2": {"phantasie_iii_s1[ssi_1987](v1_2)(alt).g64": ["PHANT.OBJ"],
                   "phantasie_iii_s2[ssi_1987](v1_2)(alt).g64": ["TOWN.OBJ", "DUNGEON.OBJ"]},
}


def load_c64_p3() -> dict[str, dict[str, bytes]]:
    """profile -> {`<file>:low7`: the program with bit 7 cleared} of each C64 III build."""
    import extract_c64_d64 as d64  # noqa: E402
    out: dict[str, dict[str, bytes]] = {}
    for prof, images in C64P3_PROGRAMS.items():
        files: dict[str, bytes] = {}
        for image, names in images.items():
            img = d64.load_image(C64P3_IMAGES / image)
            raw = {e["name"]: d64.read_chain(img, *e["start"]) for e in d64.directory(img)}
            for n in names:
                files[f"{n}:low7"] = bytes(b & 0x7F for b in raw[n])
        out[prof] = files
    return out


# s221: the ids C64 III prints in its own wording, per build (the Mystic, the monsters' answers, combat / dungeon / Guild
# lines, the Astral Plane, the reward speech; as the Apple III's, D3-077), into each build's `<file>:low7` programs.
C64P3_OWN = Path(__file__).resolve().parent / "p3_c64_own_wording.json"


def c64p3_verbatim(prof: str, files: dict[str, bytes], versions, alts: list) -> dict | None:
    """The alternative of C64 III build `prof` for an id whose DOS III (or Amiga III) parts are all in its programs."""
    ref = next((a for a in alts if a["from"] in P3), None)
    if ref is None:
        return None
    parts: list = []
    for p in ref["parts"]:
        if isinstance(p, str):
            parts.append(p)
            continue
        if (hit := find(files, versions[ref["from"]][p[0]][p[1]:p[1] + p[2]].decode("latin-1"))) is None:
            return None
        parts.append(hit)
    return {"from": prof, "parts": parts}


# The ids the C64 prints in its own wording (Zeus's speech, PETSCII mixed case: the importer's `P.END:petscii` key).
C64_OWN = Path(__file__).resolve().parent / "p1_c64_own_wording.json"


def petscii_mixed(raw: bytes) -> bytes:
    """As the importer's `<file>:petscii` key: the lower / upper-case set's letters made ASCII, other bytes kept."""
    return bytes(c - 0x80 if 0xC1 <= c <= 0xDA else c + 0x20 if 0x41 <= c <= 0x5A else c for c in raw)


def c64_verbatim(c64: dict[str, bytes], versions, alts: list) -> dict | None:
    """The `p1-c64` alternative of an id whose DOS I (or Amiga I) parts are all in the C64's programs."""
    ref = next((a for a in alts if a["from"] in P1), None)
    if ref is None:
        return None
    parts: list = []
    for p in ref["parts"]:
        if isinstance(p, str):
            parts.append(p)
            continue
        if (hit := find(c64, versions[ref["from"]][p[0]][p[1]:p[1] + p[2]].decode("latin-1"))) is None:
            return None
        parts.append(hit)
    return {"from": "p1-c64", "parts": parts}


# s222: Phantasie I's Apple II (p1-apple2, an Apple-only I): its Applesoft programs (the raw RDOS files, as the
# importer's FileSet reads them; names on one side only). An id gets a `p1-apple2` alternative when every original part
# of I's DOS (or Amiga) alternative is in them verbatim (the Apple prints upper case).
A1_IMAGES = RE / "apple2" / "original-images" / "phantasie1" / "4am-crack"
A1_PROGRAMS = {"phantasie1-4am-side-a-boot.dsk": ["TOWN", "OUTDOORS", "CEMETARY"],
               "phantasie1-4am-side-b-dungeon.dsk": ["DUNGON"]}
# s224: the end scenes' lines (CEMETARY, FLASH?), ids only the Apple's apple2_scenes prints: their p1-apple2 alternative
# (FLASH? is read for these only, so no other id finds a verbatim match in it).
A1_SCENES = Path(__file__).resolve().parent / "p1_apple2_scene_text.json"


def load_apple1() -> dict[str, bytes]:
    out: dict[str, bytes] = {}
    for image, names in A1_PROGRAMS.items():
        disk = RdosDisk(A1_IMAGES / image)
        for n in names:
            out[n] = disk.read(n)
    return out


def apple1_verbatim(apple1: dict[str, bytes], versions, alts: list) -> dict | None:
    """The `p1-apple2` alternative of an id whose DOS I (or Amiga I) parts are all in the Apple's programs."""
    ref = next((a for a in alts if a["from"] in P1), None)
    if ref is None:
        return None
    parts: list = []
    for p in ref["parts"]:
        if isinstance(p, str):
            parts.append(p)
            continue
        if (hit := find(apple1, versions[ref["from"]][p[0]][p[1]:p[1] + p[2]].decode("latin-1"))) is None:
            return None
        parts.append(hit)
    return {"from": "p1-apple2", "parts": parts}


# s218: Phantasie II's C64 (p2-c64, a C64-only II): its v1.2 programs (raw files, load address included, as the
# importer's FileSet reads them). An id gets a `p2-c64` alternative when every original part of the ST's alternative is
# in them verbatim (the C64 prints upper case: status words, menus, combat lines; SCROLL0 / WIN hold Pluto's and
# Filmon's speeches).
C64_2_IMAGES = RE / "c64" / "original-images" / "phantasie2" / "c64pp"
C64_2_PROGRAMS = {"phantasie_ii_s1[ssi_1986](v1_2)(never_used).g64": ["TOWN2", "OUTDOORS2"],
                  "phantasie_ii_s2[ssi_1986](v1_2)(never_used)(!).g64": ["DUNGEON2", "CEMETARY2", "WIN", "SCROLL0"]}


# The ids the C64 II prints in its own wording (Pluto's speech, the Filmon ending, the Mystic; as the Apple's, D2-050).
C64_2_OWN = Path(__file__).resolve().parent / "p2_c64_own_wording.json"


def load_c64_2() -> dict[str, bytes]:
    import extract_c64_d64 as d64  # noqa: E402
    out: dict[str, bytes] = {}
    for image, names in C64_2_PROGRAMS.items():
        img = d64.load_image(C64_2_IMAGES / image)
        files = {e["name"]: d64.read_chain(img, *e["start"]) for e in d64.directory(img)}
        for n in names:
            out[n] = files[n]
    return out


def c64_2_verbatim(c64_2: dict[str, bytes], versions, alts: list) -> dict | None:
    """The `p2-c64` alternative of an id whose ST parts are all found verbatim in the C64 II's programs."""
    st = next((a for a in alts if a["from"] == "p2-st-1.0"), None)
    if st is None:
        return None
    parts: list = []
    for p in st["parts"]:
        if isinstance(p, str):
            parts.append(p)
            continue
        if (ref := find(c64_2, versions["p2-st-1.0"][p[0]][p[1]:p[1] + p[2]].decode("latin-1"))) is None:
            return None
        parts.append(ref)
    return {"from": "p2-c64", "parts": parts}


def apple2_verbatim(apple: dict[str, bytes], versions, alts: list) -> dict | None:
    """The `p2-apple2` alternative of an id whose ST parts are all found verbatim in the Apple's programs."""
    st = next((a for a in alts if a["from"] == "p2-st-1.0"), None)
    if st is None:
        return None
    parts: list = []
    for p in st["parts"]:
        if isinstance(p, str):
            parts.append(p)
            continue
        if (ref := find(apple, versions["p2-st-1.0"][p[0]][p[1]:p[1] + p[2]].decode("latin-1"))) is None:
            return None
        parts.append(ref)
    return {"from": "p2-apple2", "parts": parts}


def resolve(files: dict[str, bytes], parts: list) -> str:
    return "".join(p if isinstance(p, str) else files[p[0]][p[1]:p[1] + p[2]].decode("latin-1") for p in parts)


def build(versions, folder: str, apple: dict[str, bytes], own: dict, own_amiga: dict | None = None,
          v21: dict[str, bytes] | None = None, apple3: dict[str, bytes] | None = None,
          own3: dict | None = None, c64: dict[str, bytes] | None = None, c64_2: dict[str, bytes] | None = None,
          c64p3: dict[str, dict[str, bytes]] | None = None, apple1: dict[str, bytes] | None = None) -> dict:
    table = json.loads((GAMEDATA / folder / "strings" / "en.json").read_text(encoding="utf-8"))
    own_amiga = own_amiga or {}
    own3 = own3 or {}
    c64_own = json.loads(C64_OWN.read_text(encoding="utf-8"))["strings"] if c64 is not None and C64_OWN.exists() else {}
    c64_2_own = json.loads(C64_2_OWN.read_text(encoding="utf-8"))["strings"] if c64_2 is not None and C64_2_OWN.exists() else {}
    c64p3_own = json.loads(C64P3_OWN.read_text(encoding="utf-8"))["strings"] if c64p3 and C64P3_OWN.exists() else {}
    a1_scenes = json.loads(A1_SCENES.read_text(encoding="utf-8"))["strings"] if apple1 is not None and A1_SCENES.exists() else {}
    a1_scene_files = {**apple1, "FLASH?": RdosDisk(A1_IMAGES / "phantasie1-4am-side-b-dungeon.dsk").read("FLASH?")} \
        if a1_scenes.get(folder) else {}
    # s224: lines only the C64 prints (no other version has them: I's closing page after Zeus's grant, II's cheer line and
    # title rows): the json files' "only" ids, a plain p1-c64 / p2-c64 alternative whose text is the committed value.
    c64_only = json.loads(C64_OWN.read_text(encoding="utf-8")).get("only", {}) if c64 is not None else {}
    c64_2_only = json.loads(C64_2_OWN.read_text(encoding="utf-8")).get("only", {}) if c64_2 is not None else {}
    out = {}
    for sid, value in table["strings"].items():
        if not isinstance(value, str) or sid.startswith(OURS):
            continue
        if sid in a1_scenes.get(folder, {}):
            parts = a1_scenes[folder][sid]
            assert resolve(a1_scene_files, parts) == value, (folder, sid, resolve(a1_scene_files, parts))
            out[sid] = [{"from": "p1-apple2", "parts": parts}]
            continue
        only = [(prof, files, ids[folder][sid]) for prof, files, ids in
                (("p1-c64", {**c64, "P.END:petscii": petscii_mixed(c64["P.END"])} if c64 is not None else None, c64_only),
                 ("p2-c64", c64_2, c64_2_only)) if files is not None and sid in ids.get(folder, {})]
        if only:
            out[sid] = []
            for prof, files, parts in only:
                text = resolve(files, parts)
                if text != value:
                    raise SystemExit(f"{folder} {sid}: the {prof} 'only' parts read {text!r}, en.json has {value!r}")
                out[sid].append({"from": prof, "parts": parts})
            continue
        if (alts := sources_for(versions, folder, sid, value)) is not None:
            if not alts:
                raise SystemExit(f"{folder} {sid}: original parts but no version has them all")
            if (a2 := apple2_verbatim(apple, versions, alts)) is not None:
                assert resolve(apple, a2["parts"]) == value, (folder, sid)
                alts.append(a2)
            elif sid in own.get(folder, {}):
                parts = own[folder][sid]
                text = resolve(apple, parts)
                assert text.strip() and "\x00" not in text, (folder, sid, text)
                alts.append({"from": "p2-apple2", "wording": "own", "parts": parts})
            # s212: Phantasie III's Apple II, verbatim (an Apple-only III).
            if apple3 is not None and (a3 := apple3_verbatim(apple3, versions, alts)) is not None:
                assert resolve(apple3, a3["parts"]) == value, (folder, sid)
                alts.append(a3)
            # s216: Phantasie III's Apple II in its own wording (an Apple-only III, its tables the Apple's).
            if apple3 is not None and sid in own3.get(folder, {}):
                if any(a["from"] == "p3-apple2" for a in alts):
                    raise SystemExit(f"{folder} {sid}: in {P3A2_OWN.name} but the Apple holds it verbatim")
                parts = own3[folder][sid]
                text = resolve(apple3, parts)
                assert text.strip() and "\x00" not in text, (folder, sid, text)
                assert not any(c in text for c in "=@<>;"), (folder, sid, text)  # an undecoded hi-res window byte
                alts.append({"from": "p3-apple2", "wording": "own", "parts": parts})
            # s218: Phantasie III's C64 (v1.0, v1.2 (alt)), verbatim (a C64-only III).
            for prof, files in (c64p3 or {}).items():
                if (c3 := c64p3_verbatim(prof, files, versions, alts)) is not None:
                    if sid in c64p3_own.get(prof, {}).get(folder, {}):
                        raise SystemExit(f"{folder} {sid}: in {C64P3_OWN.name} ({prof}) but the C64 holds it verbatim")
                    assert resolve(files, c3["parts"]) == value, (folder, sid, prof)
                    alts.append(c3)
            # s221: Phantasie III's C64 in its own wording (a C64-only III, its tables the C64's), per build.
            for prof, files in (c64p3 or {}).items():
                if sid in c64p3_own.get(prof, {}).get(folder, {}):
                    parts = c64p3_own[prof][folder][sid]
                    text = resolve(files, parts)
                    assert text.strip() and "\x00" not in text, (folder, sid, prof, text)
                    assert not any(c in text for c in "=@<>;`"), (folder, sid, prof, text)  # an undecoded window byte
                    alts.append({"from": prof, "wording": "own", "parts": parts})
            # s216: Phantasie I's C64, verbatim (a C64-only I).
            if c64 is not None and (c := c64_verbatim(c64, versions, alts)) is not None:
                assert resolve(c64, c["parts"]) == value, (folder, sid)
                alts.append(c)
            elif c64 is not None and sid in c64_own.get(folder, {}):
                parts = c64_own[folder][sid]
                files = {**c64, "P.END:petscii": petscii_mixed(c64["P.END"])}
                text = resolve(files, parts)
                assert text.strip() and "\x00" not in text, (folder, sid, text)
                alts.append({"from": "p1-c64", "wording": "own", "parts": parts})
            # s222: Phantasie I's Apple II, verbatim (an Apple-only I).
            if apple1 is not None and (a1 := apple1_verbatim(apple1, versions, alts)) is not None:
                assert resolve(apple1, a1["parts"]) == value, (folder, sid)
                alts.append(a1)
            # s218: Phantasie II's C64, verbatim (a C64-only II), else in its own wording.
            if c64_2 is not None and (c2 := c64_2_verbatim(c64_2, versions, alts)) is not None:
                if sid in c64_2_own.get(folder, {}):
                    raise SystemExit(f"{folder} {sid}: in {C64_2_OWN.name} but the C64 holds it verbatim")
                assert resolve(c64_2, c2["parts"]) == value, (folder, sid)
                alts.append(c2)
            elif c64_2 is not None and sid in c64_2_own.get(folder, {}):
                parts = c64_2_own[folder][sid]
                text = resolve(c64_2, parts)
                assert text.strip() and "\x00" not in text, (folder, sid, text)
                alts.append({"from": "p2-c64", "wording": "own", "parts": parts})
            # s201 / s212: an Amiga's lines in its own wording (an Amiga-only import, its tables the Amiga's).
            for prof, ids in own_amiga.items():
                if sid not in ids.get(folder, {}):
                    continue
                if any(a["from"] == prof for a in alts):
                    raise SystemExit(f"{folder} {sid}: in {AMIGA_OWN[prof].name} but the Amiga holds it verbatim")
                parts = ids[folder][sid]
                text = resolve(versions[prof], parts)
                assert text.strip() and "\x00" not in text, (folder, sid, text)
                alts.append({"from": prof, "wording": "own", "parts": parts})
            out[sid] = add_v21(apple, v21, folder, sid, alts) if v21 is not None else alts
    for sid in own.get(folder, {}):
        if sid not in out or not any(a["from"] == "p2-apple2" for a in out[sid]):
            raise SystemExit(f"{folder} {sid}: in {A2_OWN.name} but not an id the Apple lacks verbatim")
    for sid in c64_2_own.get(folder, {}):
        if sid not in out or not any(a["from"] == "p2-c64" for a in out[sid]):
            raise SystemExit(f"{folder} {sid}: in {C64_2_OWN.name} but not an id with original parts")
    for prof, folders in c64p3_own.items():
        for sid in folders.get(folder, {}):
            if sid not in out:
                raise SystemExit(f"{folder} {sid}: in {C64P3_OWN.name} ({prof}) but not an id with original parts")
    for sid in own3.get(folder, {}):
        if sid not in out:
            raise SystemExit(f"{folder} {sid}: in {P3A2_OWN.name} but not an id with original parts")
    for prof, ids in own_amiga.items():
        for sid in ids.get(folder, {}):
            if sid not in out:
                raise SystemExit(f"{folder} {sid}: in {AMIGA_OWN[prof].name} but not an id with original parts")
    return {
        "_schema": "openphantasie.string-sources/v1",
        "_note": "Generated by tools/scripts/build_string_sources.py: where each id's original text sits in the "
                 "player's own copy (version profile, file, offset, length; latin-1). Literal parts are ours. The "
                 "importer resolves these into strings/en.<profile>.json; the public en.json ships the ids with "
                 "\"...\" in place of each reference. \"wording\": \"own\" = the version prints this line in its own "
                 "wording (Phantasie II's Apple II, D2-050): it resolves to that text, not to the en.json value.",
        "game": table.get("game", folder),
        "language": "en",
        "strings": out,
    }


def main() -> int:
    check = "--check" in sys.argv[1:]
    versions = load_versions()
    apple = load_apple2()
    v21 = load_apple2_v21()
    apple3 = load_apple3()
    c64 = load_c64()
    c64_2 = load_c64_2()
    c64p3 = load_c64_p3()
    apple1 = load_apple1()
    own = json.loads(A2_OWN.read_text(encoding="utf-8"))["strings"] if A2_OWN.exists() else {}
    own_amiga = load_amiga_own()
    own3 = json.loads(P3A2_OWN.read_text(encoding="utf-8"))["strings"] if P3A2_OWN.exists() else {}
    if "--show-apple3" in sys.argv[1:]:
        for folder, ids in own3.items():
            for sid, parts in ids.items():
                print(f"{folder} {sid}: {resolve(apple3, parts)!r}")
        return 0
    if "--show-c64-3" in sys.argv[1:]:
        c64p3_own = json.loads(C64P3_OWN.read_text(encoding="utf-8"))["strings"]
        for prof, folders in c64p3_own.items():
            for folder, ids in folders.items():
                for sid, parts in ids.items():
                    print(f"{prof} {folder} {sid}: {resolve(c64p3[prof], parts)!r}")
        return 0
    if "--show-apple" in sys.argv[1:]:
        for folder, ids in own.items():
            for sid, parts in ids.items():
                print(f"{folder} {sid}: {resolve(apple, parts)!r}")
        return 0
    if "--show-amiga" in sys.argv[1:]:
        for prof, folders in own_amiga.items():
            for folder, ids in folders.items():
                for sid, parts in ids.items():
                    print(f"{prof} {folder} {sid}: {resolve(versions[prof], parts)!r}")
        return 0
    # --folders a,b: build / check only those tables.
    only = next((a.split("=", 1)[1].split(",") for a in sys.argv[1:] if a.startswith("--folders=")), list(FOLDERS))
    bad = 0
    for folder in FOLDERS:
        if folder not in only:
            continue
        data = build(versions, folder, apple, own, own_amiga, v21=v21, apple3=apple3, own3=own3, c64=c64,
                     c64_2=c64_2, c64p3=c64p3, apple1=apple1)
        path = GAMEDATA / folder / "strings" / "en.sources.json"
        text = json.dumps(data, indent=1, ensure_ascii=False) + "\n"
        if check:
            if not path.exists() or path.read_text(encoding="utf-8") != text:
                print(f"stale: {path.relative_to(REPO)}")
                bad = 1
        else:
            path.write_text(text, encoding="utf-8")
            print(f"{path.relative_to(REPO)}: {len(data['strings'])} ids")
    return bad


if __name__ == "__main__":
    raise SystemExit(main())
