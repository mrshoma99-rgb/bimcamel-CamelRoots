#!/usr/bin/env python3
"""List the UI's English strings that the chrome helpers translate.

Writes src/CamelRoots.UI/Resources/lang/template.txt: one "English = " line per string,
for a translator to fill in. With --check LANG, prints the strings LANG has not translated.

Usage: python3 tools/extract-strings.py
       python3 tools/extract-strings.py --check it
"""
import os
import re
import sys

ROOT = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..")
UI = os.path.join(ROOT, "src", "CamelRoots.UI")
LANG = os.path.join(UI, "Resources", "lang")

STR = r'"((?:[^"\\]|\\.)*)"'
CALLS = [
    r'Ui\.(?:Button|Eyebrow|Muted|Labelled|Check|Banner|Column)\(\s*' + STR,
    r'AddTab\(\s*' + STR,
    r'ListHeader\(\s*' + STR,
    r'\bStatus\(\s*' + STR + r'\s*[,)]',
    r'base\(\s*' + STR + r'\s*,\s*' + STR,
    r'Ui\.Search\([^;]*?,\s*' + STR,
    r'tip:\s*' + STR,
]


def strings():
    found = []
    for folder, _, files in os.walk(UI):
        for f in sorted(files):
            if not f.endswith(".cs"):
                continue
            text = open(os.path.join(folder, f), encoding="utf-8").read()
            for pattern in CALLS:
                for m in re.finditer(pattern, text):
                    for g in m.groups():
                        s = g.encode().decode("unicode_escape") if "\\" in g else g
                        if s.strip() and s not in found and not s.startswith("{"):
                            found.append(s)
    return found


def esc(s):
    return s.replace("\\", "\\\\").replace("=", "\\=").replace("\n", "\\n")


def main():
    all_strings = strings()
    if len(sys.argv) == 3 and sys.argv[1] == "--check":
        path = os.path.join(LANG, sys.argv[2] + ".txt")
        have = set()
        for line in open(path, encoding="utf-8"):
            if " = " in line and not line.startswith("#"):
                have.add(line.split(" = ", 1)[0].replace("\\=", "=").replace("\\n", "\n").replace("\\\\", "\\"))
        missing = [s for s in all_strings if s not in have]
        for s in missing:
            print(s)
        print(f"{len(all_strings) - len(missing)} of {len(all_strings)} strings translated.", file=sys.stderr)
        return 0
    os.makedirs(LANG, exist_ok=True)
    with open(os.path.join(LANG, "template.txt"), "w", encoding="utf-8", newline="\n") as out:
        out.write("# CamelRoots UI strings. Copy to <code>.txt (it.txt, de.txt...) and fill in the right side.\n")
        out.write("# Lines left empty show in English. Regenerate with tools/extract-strings.py.\n")
        for s in all_strings:
            out.write(esc(s) + " = \n")
    print(f"{len(all_strings)} strings written.")
    return 0


if __name__ == "__main__":
    sys.exit(main())
