#!/usr/bin/env python3
"""Rebuilds Data/Monsters/monsters.csv from Teamcraft's data (MIT). Run it when releasing after a game patch.

Each line is a monster's body id and the id of its name. The game supplies the names and the models, and the
plugin leaves out any line that the running game does not know.
"""
import json
import pathlib
import urllib.request

SOURCE = "https://raw.githubusercontent.com/ffxiv-teamcraft/ffxiv-teamcraft/{ref}/libs/data/src/lib/json/{file}"
REF = "staging"
TARGET = pathlib.Path(__file__).resolve().parents[2] / "Data" / "Monsters" / "monsters.csv"


def fetch(file: str) -> dict:
    with urllib.request.urlopen(SOURCE.format(ref=REF, file=file)) as response:
        return json.load(response)


def main() -> None:
    names = fetch("mobs.json")
    pairs = fetch("gubal-bnpcs-index.json")
    lines = sorted(
        (int(body), name)
        for body, name in pairs.items()
        if int(body) > 0 and names.get(str(name), {}).get("en"))
    TARGET.write_text("".join(f"{body},{name}\n" for body, name in lines), encoding="ascii")
    print(f"{len(lines)} monsters written to {TARGET}")


if __name__ == "__main__":
    main()
