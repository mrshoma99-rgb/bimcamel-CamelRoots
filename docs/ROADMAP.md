# CamelRoots roadmap

Shipped:

- **Data:** Data Link (elements, types, schedules out and back in; linked
  models read only), Bulk Edit (formulas from other parameters, "only where"
  conditions shared with Smart Filter), Renumber, Parameter Manager.
- **Model:** Smart Filter, Rename, Family Editor, Model Audit (unused families,
  loose views, warnings, Excel report), Section Box.
- **Views and sheets:** Sheet Maker (sheets, placeholders, revisions on many
  sheets), View Maker (plans per level, duplicates,
  dependents per scope box, templates), View Manager, Align Views (box, corners,
  model position), Batch Export (PDF, DWG, DWF, DGN, PNG, IFC, NWC; paper per
  sheet; saved setups; Revit print sets), Table Import.
- **Site:** Points (coordinates out, setting-out points in), point clouds
  (link, relink, show, hide, remove).
- **Suite:** tool-coloured windows, token builder for every name pattern,
  resizable panels, dark theme (or match Revit 2024+), English and Italian,
  optional code signing in the release.

Next, once the in-Revit checks in [TESTING.md](TESTING.md) pass on 2023 and 2027:

## Model
- **IDS Checker.** Check the model against a buildingSMART IDS file: requirements
  per element, pass and fail, select failures, Excel report.

## Gaps against the reference workflows
- **View Maker: per room and per element.** Room elevations, callouts and 3D views per room.
- **Sheet Maker: views on new sheets.** Place a view on each sheet as it is made.
- **Table Import: into schedules.** Fill a key schedule from Excel.
- **Point clouds per view.** Show and hide clouds in many views at once.
- **Family Editor: rename family parameters.**

## Suite
- **More translations.** From the template in `src/CamelRoots.UI/Resources/lang`.
- **Signing certificate.** Add the two secrets so releases ship signed.
