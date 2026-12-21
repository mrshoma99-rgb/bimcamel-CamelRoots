#!/usr/bin/env python3
"""Check that the bundle manifest and the release workflow agree.

An add-in is named in PackageContents.xml, built per Revit year by the release
workflow, and copied into Contents/<year>/ by it, and nothing else connects
those. A year declared but never staged gives a bundle Revit loads and then
fails on; a file staged but not declared is dead weight nobody notices.

Checks, on dist/CamelRoots.bundle/PackageContents.xml:
  * one Components block per supported year (2020-2027), SeriesMin/Max pinned
    to that year, and ModuleName ./Contents/<year>/CamelRoots.addin;
  * the same ComponentEntry shape for every year;
  * Version is a four-part number the installer's BundleVersion can compare;
  * release.yml stages every file the bundle needs and names the required
    files in its own gate, and both workflows build every year.
"""
import re
import sys
import xml.etree.ElementTree as ET
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
MANIFEST = ROOT / "dist" / "CamelRoots.bundle" / "PackageContents.xml"
RELEASE = ROOT / ".github" / "workflows" / "release.yml"
BUILD = ROOT / ".github" / "workflows" / "build.yml"
YEARS = [str(y) for y in range(2020, 2028)]
REQUIRED = ("CamelRoots.dll", "CamelRoots.addin")

problems = []


def fail(message):
    problems.append(message)
    print("FAIL: " + message, file=sys.stderr)


root = ET.parse(MANIFEST).getroot()

if not re.fullmatch(r"\d+(\.\d+){1,3}", root.get("Version") or ""):
    fail(f"Version '{root.get('Version')}' is not numeric major.minor[.build[.revision]]")

modules = {}
for comp in root.findall("Components"):
    year = comp.get("Description") or ""
    req = comp.find("RuntimeRequirements")
    entries = comp.findall("ComponentEntry")
    if req is None or len(entries) != 1:
        fail(f"{year}: needs one RuntimeRequirements and one ComponentEntry")
        continue
    if (req.get("SeriesMin"), req.get("SeriesMax")) != (f"R{year}", f"R{year}"):
        fail(f"{year}: SeriesMin/SeriesMax must both be R{year}")
    modules[year] = entries[0].get("ModuleName") or ""
    if modules[year] != f"./Contents/{year}/CamelRoots.addin":
        fail(f"{year}: ModuleName must be ./Contents/{year}/CamelRoots.addin, got {modules[year]}")

if sorted(modules) != YEARS:
    fail(f"manifest covers {sorted(modules)}, expected {YEARS}")

release = RELEASE.read_text(encoding="utf-8")
build = BUILD.read_text(encoding="utf-8")

# Everything the bundle needs must be staged by the release workflow AND named in the loop
# that fails the release when it is missing.
for name in REQUIRED:
    if name not in release:
        fail(f"{name} is required by the bundle but never copied by release.yml")
    if not re.search(r"foreach \(\$required in [^)]*'" + re.escape(name) + "'", release):
        fail(f"{name} is not in release.yml's required-file gate")

for label, text in (("release.yml", release), ("build.yml", build)):
    if "2020..2027" not in text:
        fail(f"{label} does not build 2020..2027")

if problems:
    sys.exit(1)

print(f"bundle consistent: {len(YEARS)} Revit years, version {root.get('Version')}, "
      "manifest, staging and gates agree")
