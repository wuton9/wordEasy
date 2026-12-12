#!/usr/bin/env python3
"""Convert Resources/locales.tsv into per-language JSON tables."""
import json, os

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
SRC = os.path.join(ROOT, "Resources", "locales.tsv")
OUT = os.path.join(ROOT, "Resources", "locales")

def main():
    rows = [line.rstrip("\n").split("\t") for line in open(SRC, encoding="utf-8")]
    header, data = rows[0], rows[1:]
    os.makedirs(OUT, exist_ok=True)
    for index, lang in enumerate(header[1:]):
        table = {row[0]: row[index + 1] for row in data}
        path = os.path.join(OUT, lang + ".json")
        with open(path, "w", encoding="utf-8") as handle:
            json.dump(table, handle, ensure_ascii=False, indent=1, sort_keys=True)
        print("generated", path, len(table))

if __name__ == "__main__":
    main()
