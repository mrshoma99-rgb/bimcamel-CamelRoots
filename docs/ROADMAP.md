# CamelRoots roadmap

Shipped:

- **Data:** Data Link (elements, types, schedules out and back in; linked
  models read only), Bulk Edit (formulas from other parameters, "only where"
  conditions shared with Smart Filter), Renumber, Parameter Manager.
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

## Views and sheets
- **Sheet Maker: placeholders and revisions.** Placeholder sheets, and revisions on many sheets at once.
- **Batch Export: print sets.** Pick sheets from Revit's saved print sets.

## Model
- **Purge and audit.** Unused families, views not on sheets, warnings by type, in one report.

## Suite
- **Translations.** Italian first, from the template in `src/CamelRoots.UI/Resources/lang`.
- **Signing certificate.** Add the two secrets so releases ship signed.
