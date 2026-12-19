#!/usr/bin/env python3
"""Check that the bundle manifest, the installer and the workflows agree on the
supported Revit years. A year missing from PackageContents.xml ships a DLL that
Revit never loads, with no error anywhere."""
import re
import sys
import xml.etree.ElementTree as ET

YEARS = [str(y) for y in range(2020, 2028)]
errors = []

root = ET.parse("dist/CamelRoots.bundle/PackageContents.xml").getroot()
seen = []
for comp in root.findall("Components"):
    req = comp.find("RuntimeRequirements")
    entry = comp.find("ComponentEntry")
    year = comp.get("Description")
    seen.append(year)
    if req.get("SeriesMin") != f"R{year}" or req.get("SeriesMax") != f"R{year}":
        errors.append(f"{year}: SeriesMin/SeriesMax must both be R{year}")
    if entry.get("ModuleName") != f"./Contents/{year}/CamelRoots.addin":
        errors.append(f"{year}: ModuleName must be ./Contents/{year}/CamelRoots.addin")
if sorted(seen) != YEARS:
    errors.append(f"PackageContents.xml years {sorted(seen)} != {YEARS}")
if root.get("Name") != "CamelRoots" or root.get("Author") != "BIMCamel":
    errors.append("PackageContents.xml must be named CamelRoots, author BIMCamel")

engine = open("src/CamelRoots.Installer/InstallerEngine.cs", encoding="utf-8").read()
m = re.search(r"SupportedYears\s*=\s*\{([^}]*)\}", engine)
if not m or re.findall(r"\d{4}", m.group(1)) != YEARS:
    errors.append("InstallerEngine.SupportedYears must list 2020..2027")

for wf in (".github/workflows/build.yml", ".github/workflows/release.yml"):
    if "2020..2027" not in open(wf, encoding="utf-8").read():
        errors.append(f"{wf} must build 2020..2027")

for e in errors:
    print(f"::error::{e}")
if errors:
    sys.exit(1)
print("Manifest, installer and workflows agree on Revit 2020-2027.")
