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
    r'Ui\.Label\(\s*' + STR,
    r'Tr\.[TF]\(\s*' + STR,
]
# Either branch of a choice on a line that translates (Status, Tr.T/F, or a status text
# returned by a helper) is a whole string of its own.
BRANCH = re.compile(r'[?:]\s*' + STR)
TRANSLATING = re.compile(r'\bStatus\(|Tr\.[TF]\(|^\s*return .*\?')
HOLE = re.compile(r'\{\d+\}')

# Segment captions are arrays of strings: every string in the array is a caption.
SEGMENTS = re.compile(r'Ui\.Segments\(\s*new\[\]\s*\{([^}]*)\}')
# Rule operators are described in the engine and translated where they are shown.
OPS = os.path.join(ROOT, "src", "CamelRoots.Core", "Filtering", "Rules.cs")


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
                        # A string that ends in a space is the start of a sentence built by
                        # concatenation; it can't be translated as a whole, so it isn't listed.
                        if s.strip() and s not in found and not (s.startswith("{") and not HOLE.match(s)) and not s.endswith(" "):
                            found.append(s)
            for line in text.split("\n"):
                if not TRANSLATING.search(line):
                    continue
                for m in BRANCH.finditer(line):
                    g = m.group(1)
                    if g.strip() and len(g) > 1 and "Tr." not in g and g not in found and not g.endswith(" ") and re.search(r"[A-Za-z]{2}", g) \
                            and not (g.startswith("{") and not HOLE.match(g)):
                        found.append(g)
            for m in SEGMENTS.finditer(text):
                for g in re.findall(STR, m.group(1)):
                    if g.strip() and g not in found:
                        found.append(g)
    for m in re.finditer(r'Op\.\w+ => ' + STR, open(OPS, encoding="utf-8").read()):
        if m.group(1) not in found:
            found.append(m.group(1))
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
