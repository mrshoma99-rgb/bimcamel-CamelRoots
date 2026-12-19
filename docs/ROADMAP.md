# CamelRoots roadmap

Shipped:

- **Data:** Data Link (elements, types, schedules out and back in; linked
  models read only), Bulk Edit (formulas from other parameters, "only where"
  conditions shared with Smart Filter), Renumber, Parameter Manager.
- **Model:** Smart Filter, Rename, Family Editor, Model Audit (unused families,
  loose views, warnings, Excel report), IDS Checker (buildingSMART IDS 1.0,
  elements read as the IFC exporter writes them, Excel report), Section Box.
- **Views and sheets:** Sheet Maker (sheets, placeholders, revisions on many
  sheets, a view placed on each new sheet), View Maker (plans per level,
  duplicates, dependents per scope box, elevations, callouts and 3D views per
  room, templates), View Manager, Align Views (box, corners,
  model position), Batch Export (PDF, DWG, DWF, DGN, PNG, IFC, NWC; paper per
  sheet; saved setups; Revit print sets), Table Import (drafting views, key
  schedules).
- **Site:** Points (coordinates out, setting-out points in), point clouds
  (link, relink, show and hide in many views, remove).
- **Suite:** tool-coloured windows, token builder for every name pattern,
  resizable panels, dark theme (or match Revit 2024+), English and Italian,
  optional code signing in the release.

Next, once the in-Revit checks in [TESTING.md](TESTING.md) pass on 2023 and 2027:

## Next
- **View Maker: per element.** Sections and 3D views around selected elements.
- **Translated messages from the engine.** Problems the checks report (IDS failures, sheet and name checks) are still in English.

## Suite
- **More translations.** From the template in `src/CamelRoots.UI/Resources/lang`.
- **Signing certificate.** Add the two secrets so releases ship signed.
