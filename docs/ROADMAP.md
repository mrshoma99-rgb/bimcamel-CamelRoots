# CamelRoots roadmap

Shipped:

- **Data:** Data Link (elements, types, schedules out and back in), Bulk Edit
  (with formulas from other parameters), Renumber, Parameter Manager.
- **Model:** Smart Filter, Rename, Family Editor, Section Box.
- **Views and sheets:** Sheet Maker, View Maker (plans per level, duplicates,
  dependents per scope box, templates), View Manager, Align Views (box, corners,
  model position), Batch Export (PDF, DWG, DWF, DGN, PNG, IFC, NWC; paper per
  sheet; saved setups), Table Import.
- **Site:** Points (coordinates out, setting-out points in), point clouds
  (link, relink, show, hide, remove).
- **Suite:** tool-coloured windows, token builder for every name pattern,
  resizable panels, dark theme (or match Revit 2024+), localisation framework,
  optional code signing in the release.

Next, once the in-Revit checks in [TESTING.md](TESTING.md) pass on 2023 and 2027:

## Data
- **Data Link: linked models.** Read parameters of elements in links (read only).
- **Bulk Edit: conditions.** Change only where another parameter matches a rule.

## Views and sheets
- **Sheet Maker: placeholders and revisions.** Placeholder sheets, and revisions on many sheets at once.
- **Batch Export: print sets.** Pick sheets from Revit's saved print sets.

## Model
- **Purge and audit.** Unused families, views not on sheets, warnings by type, in one report.

## Suite
- **Translations.** Italian first, from the template in `src/CamelRoots.UI/Resources/lang`.
- **Signing certificate.** Add the two secrets so releases ship signed.
