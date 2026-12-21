#!/usr/bin/env python3
"""Fail the build if the repository names products it must not name.

CamelRoots is an independent BIMCamel project. Some third-party product and
tool names must never appear in this repository: not in code, comments, docs,
file names or commit-visible text. The guard stores only truncated SHA-256
hashes of the forbidden words, so the list itself never puts them in the repo.

Matching: text is lower-cased and split into runs of letters and digits. Each
run is hashed and compared with the list. Two adjacent runs joined by a
hyphen, dot or underscore are checked too ("Two-Words"). Runs separated by
whitespace are checked only against the main brand, because several of the
tool names are ordinary English when spaced out ("one parameter").

Usage: python3 tools/check-branding.py            # scan the tracked tree
       python3 tools/check-branding.py --word X    # print the hash to add
"""
import hashlib
import os
import re
import subprocess
import sys

FORBIDDEN = {
    "b230a8bd177d7894", "d5ade68e4537e9ac", "5da4d3ac7ac8f725",
    "a4311589a59f386b", "2e6764dd0bd789f7", "76810d0a4aac6c9d",
    "66a5462dbf0ceaf1", "9ffe6b1186adf860", "920135d82e467f7f",
    "a8172a65da940fb3", "dfa4bdd6d4b4df66", "5eaf44bf817a1ee0",
    "7448baea6a497225", "9015788fe9ec2bd4", "54b78f4138118ce1",
    "aa279b4ab5ad9f08", "dce47cb30e26d7f3", "7ec8c11470365dc4", "2f490aa9157f0d76", "bdb09dd5a59f7849", "40346c316e424d42",
}
BRAND = {"b230a8bd177d7894"}

BINARY = {".png", ".ico", ".dll", ".exe", ".pdb", ".zip", ".xlsx", ".snk"}
TOKEN = re.compile(r"[a-z0-9]+")


def digest(word: str) -> str:
    return hashlib.sha256(word.encode("utf-8")).hexdigest()[:16]


def files():
    try:
        out = subprocess.run(["git", "ls-files", "-co", "--exclude-standard"],
                             capture_output=True, text=True, check=True).stdout
        return [f for f in out.splitlines() if f]
    except (OSError, subprocess.CalledProcessError):
        found = []
        for root, dirs, names in os.walk("."):
            dirs[:] = [d for d in dirs if d not in {".git", "bin", "obj", "staging"}]
            found += [os.path.join(root, n)[2:] for n in names]
        return found


def hits(text: str):
    low = text.lower()
    for tok in TOKEN.findall(low):
        if digest(tok) in FORBIDDEN:
            yield tok
    for m in TOKEN.finditer(low):
        rest = low[m.end():]
        nxt = re.match(r"([^a-z0-9]{1,3})([a-z0-9]+)", rest)
        if not nxt:
            continue
        joined = m.group(0) + nxt.group(2)
        sep = nxt.group(1)
        pool = FORBIDDEN if sep in {"-", ".", "_"} else BRAND
        if digest(joined) in pool:
            yield joined


def main() -> int:
    if len(sys.argv) == 3 and sys.argv[1] == "--word":
        print(digest(sys.argv[2].lower()))
        return 0
    bad = []
    for path in files():
        if any(path.endswith(ext) for ext in BINARY):
            continue
        for _ in hits(path):
            bad.append(f"{path}: forbidden name in the file path")
        try:
            with open(path, encoding="utf-8", errors="ignore") as fh:
                for n, line in enumerate(fh, 1):
                    if any(True for _ in hits(line)):
                        bad.append(f"{path}:{n}: forbidden product name")
        except OSError:
            continue
    for line in bad:
        print(f"::error::{line}")
    if bad:
        print(f"{len(bad)} line(s) name a product this repository must not name.")
        return 1
    print("Branding check passed.")
    return 0


if __name__ == "__main__":
    sys.exit(main())
