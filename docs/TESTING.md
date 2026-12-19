# Testing CamelRoots

## What CI covers (no Revit)

- `tests/CamelRoots.Core.Tests`: the engine. Spreadsheet write and read
  (including a 50,000-row round trip with a time limit), the Data Link
  workbook layout and import diff, filter rules and value parsing, numbering
  orders and sequences, rename rules and safe write order, sheet lists, and
  shared parameter files.
- The add-in compiles against the real reference assemblies of every Revit
  year from 2020 to 2027.
- The installer compiles; on release it is checked to carry the bundle.
- `tools/check-manifest.py` keeps the bundle manifest, installer and workflows
  in step on the supported years. `tools/check-branding.py` guards names.

## In Revit (main versions: 2023 and 2027)

Install from the release (or build Debug, which deploys to
`%APPDATA%\Autodesk\ApplicationPlugins\CamelRoots.bundle`). Use a copy of a
real project.

**Load**
- [ ] The BIMCamel tab shows the three CamelRoots panels with coloured icons, sharp on a high-DPI screen.
- [ ] With another BIMCamel plug-in installed, both share the one BIMCamel tab.
- [ ] About opens and shows the version.

**Data Link**
- [ ] Whole model / active view / selection scopes list the right categories.
- [ ] Export walls + doors with instance, type and read-only parameters; the workbook opens in Excel with coloured headers and frozen top row.
- [ ] Edit a few instance values, one type value, a read-only value; import. The review lists the changes, refuses the read-only edit, writes the rest as one undo step.
- [ ] Two rows of the same type with different type values are refused with a clear note.
- [ ] Export 20,000+ elements; note the time.
- [ ] "Edit here" grid edits write back the same way.

**Smart Filter**
- [ ] Rules on text, number (with units, e.g. `3000 mm`), Yes/No and missing values.
- [ ] Select, Isolate, Colour by value and Reset colours in a plan and a 3D view.
- [ ] Save a preset, close, reopen, load it.

**Renumber**
- [ ] Rooms in reading order with prefix and padding; doors along a picked line; restart per level.
- [ ] A clash with an existing number is flagged before writing.

**Rename**
- [ ] Rename views with a regex replace and a counter suffix; duplicates and forbidden characters are flagged.
- [ ] Swap two names (A to B, B to A) works.

**Sheet Maker**
- [ ] Paste a list from Excel; create with a title block. Duplicates are refused.

**Section Box**
- [ ] With a selection, fits the box in the active 3D view; from a plan, uses the CamelRoots 3D view.

Report anything odd with the Revit version, the tool, and what you did.
