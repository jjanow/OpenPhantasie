#!/usr/bin/env python3
"""Extract Phantasie I DOS's text font (the game disk's ``FONT`` file) into a font file (``phantasie.font/v1``).

``PHANTASI.COM`` opens ``font`` at start-up (COM file 0x82ef) and prints all its text with it, not with the PC's ROM font:
127 characters of 16 bytes, indexed by ASCII code, each 8 rows of a CGA mode-4 word (8 pixels, 2 bits each; ink is
colour 3). Every character of the held DOSBox shots is one of these glyphs (``message-and-text.md`` "The font").

Output: ``src/OpenPhantasie.Data/GameData/phantasie1/graphics/fonts/dos-font-8x8.json`` (the importer's
``DosFont`` writes the same bytes).
"""
from __future__ import annotations

import json
import sys
from pathlib import Path

REPO = Path(__file__).resolve().parents[2]
SOURCE = REPO / "reverse-engineering" / "dos" / "original-files" / "FONT"
FONT_ID = "dos-font-8x8"
OUT = REPO / "src" / "OpenPhantasie.Data" / "GameData" / "phantasie1" / "graphics" / "fonts" / f"{FONT_ID}.json"
NOTE = ("Phantasie I DOS disk, FONT (opened by PHANTASI.COM): 16 bytes a character by ASCII code, 8 rows of 8 CGA "
        "2-bit pixels, ink = colour 3; characters 0x20-0x7e; extracted by tools/scripts/extract_dos_font.py. Fixed "
        "width: the pen moves 8.")


def rows(data: bytes, code: int) -> list[str]:
    out = []
    for y in range(8):
        word = int.from_bytes(data[code * 16 + 2 * y:code * 16 + 2 * y + 2], "big")
        out.append("".join("#" if word >> (14 - 2 * x) & 3 else "." for x in range(8)))
    return out


def build(data: bytes) -> dict:
    if len(data) < 127 * 16:
        raise SystemExit(f"FONT: expected at least {127 * 16} bytes, got {len(data)}")
    return {
        "_schema": "phantasie.font/v1",
        "_note": NOTE,
        "id": FONT_ID,
        "height": 8,
        "line_height": 8,
        "space_advance": 8,
        "fallback": "?",
        "fold_to_upper": False,
        "glyphs": {chr(c): {"rows": rows(data, c), "advance": 8} for c in range(0x20, 0x7F)},
    }


if __name__ == "__main__":
    font = build(SOURCE.read_bytes())
    OUT.write_text(json.dumps(font, indent=1, ensure_ascii=False) + "\n", encoding="utf-8")
    print(f"{len(font['glyphs'])} glyphs -> {OUT.relative_to(REPO)}")
    sys.exit(0)
