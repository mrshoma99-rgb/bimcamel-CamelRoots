# BIMCamel CamelRoots

Free, open-source productivity tools for **Autodesk Revit 2020 – 2027**, by
[BIMCamel](https://bimcamel.com).

CamelRoots puts the everyday data and documentation chores of a Revit project
into one ribbon tab: push parameters out to Excel and back, edit and manage
parameters in bulk, filter and colour elements by rules, renumber and rename,
make views and sheets in bulk, align viewports, batch export, import Excel
tables, and work with survey points and point clouds. Every tool shares one window layout and one design
system with the other BIMCamel plug-ins, and every change to the model is
reviewed before it is written and goes in as a single undo step.

> More free BIM tools: **[bimcamel.com](https://bimcamel.com)** ·
> Licence: [MIT](LICENSE) · Part of the BIMCamel tool family.

---

## Tools

All tools live on the **BIMCamel** ribbon tab, in the *CamelRoots* panels.

| Tool | What it does |
|---|---|
| **Data Link** | Export element and type parameters of any categories (whole model, active view or selection) to `.xlsx`, edit them in Excel, and import them back. The import diffs the workbook against the live model and shows every change, warning and refusal before anything is written. Columns are colour coded: instance, type, read-only. You can also edit in a grid without leaving Revit. |
| **Smart Filter** | Find elements by rules on any parameter (equals, contains, greater than, between, missing, …) with match all or match any. Select, isolate or colour the results by value in the active view. Rules save as presets. |
| **Renumber** | Number elements with prefix, start, step, padding and suffix, in reading order, along a picked line, by axis, or in selection order. Restart per level. Clashes with existing numbers are flagged before writing. |
| **Rename** | Rename families, types, views and sheets with a rule chain: find/replace (regex), prefix/suffix with counters, case changes, tidy spaces, trim. A live preview flags duplicates and characters Revit refuses; swaps are written safely. |
| **Sheet Maker** | Create sheets from a pasted list (Excel, CSV or tab separated) or a numbered series, with a title block, after checking for duplicates, or as placeholder sheets. A third column names a view to place in the middle of each new sheet. A second tab adds or removes revisions on many sheets at once. |
| **Section Box** | Fit a 3D section box around the selection with a margin, in the active 3D view or a dedicated one. |
| **Bulk Edit** | Change one parameter on many elements: set, find and replace, prefix and suffix, add or multiply numbers (units kept), copy from another parameter, build from other parameters (`{Level} - {Mark}`), change case, clear, optionally only where empty or only where conditions match (the same rules as Smart Filter, and rule sets load in either tool). Reviewed before writing; type values written once per type. |
| **Parameter Manager** | Every project parameter with its categories in one list; add shared parameters to many categories at once; create shared parameters from a pasted list; remove parameters in bulk. |
| **View Maker** | Plans for many levels and view types from a name pattern, duplicates of many views (plain, with detailing, as dependents), dependent views per scope box, interior elevations, plan callouts and 3D views per room, and a view template applied to many views. Names checked first. |
| **View Manager** | All views and sheets in one filterable list: open, delete, find views not on a sheet. Hide or show the selection in many views at once. |
| **Align Views** | Put viewports in the same place on every sheet, lining up the centre, a corner or the same model point with a reference, with a preview. |
| **Batch Export** | Sheets and views to PDF (2022+), DWG, DWF, DGN, PNG, IFC and NWC in one run. Each sheet's paper comes from its title block. File names from tokens, including any sheet parameter; combined or separate PDFs; saved export setups; pick sheets from Revit's own print sets. |
| **Table Import** | An Excel sheet or pasted cells become a drafting view of Revit text and lines, sized to the content, or fill a key schedule: new keys add rows, known keys update theirs. |
| **Points** | Export element coordinates in survey coordinates to CSV, place setting-out points from a CSV. Link ReCap point clouds by shared coordinates or origin, relink missing ones, show or hide them in the active view or many views at once, or remove them. |
| **Point Clouds** | A Cloud Manager pane next to the view: show or hide clouds, colour by level or scan, halftone, view presets. Keep only the points between levels or inside a boundary (drawn, or from scope boxes), with undo and redo; boundaries and presets are saved in the project. Export the visible points as PTS, XYZ or DXF, or a mesh, and open them in a new family. Link plain .pts / .xyz files as point clouds. |
| **Family Editor** | Family types and parameters across many families at once, through Revit's family editor in the background. Rename family parameters across many families (find and replace, or one by one). |
| **Model Audit** | Unused families and types, views on no sheet, and warnings grouped by text, in one window. Purge the unused, delete loose views, select the elements behind a warning, and save it all as an Excel report. |
| **IDS Checker** | Work with buildingSMART IDS files (1.0). Pre-validation shows each specification and requirement in plain words with pass, fail or not mapped, filters by status and facet, and selects, isolates or boxes the elements of any row. Map Properties maps IDS properties to Revit parameters, or creates the missing parameters. Export IFC runs Revit's exporter with the mapping as user-defined property sets. Elements are read as the exporter writes them. |
| **Project Standards** | Copy families, view templates, sheets, schedules, filters, materials, patterns, text and dimension styles, system types and scope boxes from one open project into others, with overwrite, skip or ask for name clashes. |
| **Hide Across Views** | Hide or show the selection in many views at once. |
| **Model Purge** | Unused views, sheets, templates, filters, links, images, families and styles in one ticked tree. Clean asks for DELETE first and stays one undo step; a deep clean purges inside the families that stay. |
| **Revision Cleanup** | Delete revision clouds in bulk, optionally keeping their revisions on the sheets so revision schedules don't change. |
| **Style Merge** | Line, fill, text, dimension and other styles side by side with their duplicates: move every use from one style to another, then delete the leftovers. |
| **CAD Layers** | Show, hide and recolour the layers of imported and linked CAD, and trace chosen layers into Revit lines with a line style per layer. |
| **Parameter Join** | Saved links that build a parameter from other parameters, text and separators, run again on the whole model, the active view or the selection. |
| **Parameter Fill** | Write element properties into parameters: location point, line ends and bounding box from the internal origin, project base point or survey point, ids, orientation and rotation. |
| **glTF Export** | The active view or the selection as glTF or GLB: categories and families in a tree, meshes by element or material, normals, materials, loaded links. |
| **Measure 3D** | Two points, one point or an edge in 2D and 3D views, from any origin and in any unit; copy as text or export every measurement to Excel. |
| **Family Previews** | The preview image of the family being edited or of many families: view, display style and detail level, per category if needed. |
| **Settings** | Light, dark or match Revit's theme; the UI language. |

Data Link also exports one row per type (with instance counts), exports schedules exactly as Revit lays them out or one row per element for editing, and imports edited schedules back. It can also read loaded links: pick a link as the source and export its values (links are read only, so a workbook from a link is never imported).

Every name pattern is built from tokens: pick or drag tokens like *Level* or *Sheet number*, drag them to reorder, add your own text, or edit the pattern as text.

## Languages

The windows show English by default and follow Windows' display language when a
translation exists. A translation is a plain text file of `English = translation`
lines: start from `src/CamelRoots.UI/Resources/lang/template.txt` (regenerate it with
`python3 tools/extract-strings.py`), save it as `<code>.txt` (for example `it.txt`),
and either put it in `%AppData%\BIMCamel\CamelRoots\lang\` or send it as a pull
request. Text without a translation stays in English. `python3 tools/extract-strings.py --check it`
lists what a language still lacks.

Shipped: English and Italian (`it.txt`). Tool names stay in English in every
language, as on the ribbon.

## Why CamelRoots

- **Free and open source, for good.** MIT licensed; every tool, no premium tier.
- **Real Excel round trip.** Native `.xlsx` read and write with no Excel install
  and no online service.
- **Review before write.** Imports and bulk edits show a change list first;
  nothing touches the model until you confirm, and it is one undo step.
- **Fast on big models.** Streaming spreadsheet writer and reader, type values
  read once per type, results grids virtualised, previews computed from
  cached data rather than re-querying Revit on every keystroke.
- **One suite, one look.** Shared chrome and colour language across
  every tool and across BIMCamel's Navisworks and IFC plug-ins.
- **Revit 2020 – 2027 in one installer.** Each year gets a DLL built against
  that year's API.

## Install

Download **CamelRootsSetup.exe** from the latest
[release](https://github.com/mrshoma99-rgb/bimcamel-CamelRoots/releases) and run it.
It installs per user (no admin rights) for every supported Revit it finds.
The release also carries the plain bundle zip and a SHA-256 checksum.
Silent modes, manual install and troubleshooting: [docs/INSTALLING.md](docs/INSTALLING.md).

## Repository layout

```
src/CamelRoots.Core/        Revit-free engine: xlsx, diff, rules, numbering, renaming, sheets
src/CamelRoots.Revit/       the add-in: ribbon, design system (UI/), Revit access (Host/), tools
src/CamelRoots.Installer/   per-user WPF installer with the bundle embedded
src/CamelRoots.UI/          the tool windows and design system, Revit-free (talk to an IModel)
src/CamelRoots.Studio/      every window over a sample building, no Revit; renders screenshots
tests/CamelRoots.Core.Tests xunit tests for the engine, run on Linux in CI
dist/                       RELEASE_VERSION and the bundle's PackageContents.xml
tools/                      CI guards (branding, manifest consistency), string extraction
docs/                       user guide, testing checklist, roadmap
```

The engine is compiled into the add-in, so the add-in ships as a single
`CamelRoots.dll` per Revit year with no extra dependencies.

## Build

Requires the .NET 8 and .NET 10 SDKs. No Revit install is needed: the API
reference assemblies come from NuGet (`Autodesk.Revit.Sdk.Refs.<year>`).

```bash
dotnet test tests/CamelRoots.Core.Tests                               # engine tests
dotnet build src/CamelRoots.Revit -c Release -p:RevitYear=2027         # one Revit year
dotnet build src/CamelRoots.Installer -c Release                       # installer, no payload
```

`RevitYear` selects the API and runtime: 2020–2024 build `net48`, 2025–2026
`net8.0-windows`, 2027 `net10.0-windows`. Output goes to
`src/CamelRoots.Revit/bin/<year>/Release/`. A Debug build copies the add-in
into `%APPDATA%\Autodesk\ApplicationPlugins\CamelRoots.bundle` for quick testing.

## CI and releases

- `build.yml` runs on every pull request and push to `main`: engine tests and
  guards on Linux, then all eight Revit years and the installer on Windows.
- `release.yml` runs when `dist/RELEASE_VERSION` changes on `main` (or by manual
  dispatch). It builds and stages each year, checks the year folders hold
  distinct builds, stamps the version, embeds the bundle in the installer, and
  publishes `CamelRootsSetup.exe`, `CamelRoots-bundle-<tag>.zip` and the
  checksum to a GitHub Release.

To release: bump `dist/RELEASE_VERSION` (for example `v0.2.0`) and merge to `main`.

Code signing turns on by itself when the repository has two Actions secrets:
`SIGNING_CERT_PFX` (the code-signing certificate's `.pfx`, base64 encoded) and
`SIGNING_CERT_PASSWORD`. The release then signs every `CamelRoots.dll` before it
goes into the installer, and the installer itself, with a timestamp. Without the
secrets the release still publishes, unsigned, with its checksum.

## Contributing

Issues and pull requests are welcome. Keep Revit calls in `Host/` and the
tools thin; put logic in `CamelRoots.Core` with tests so it can be checked
without Revit. See [docs/TESTING.md](docs/TESTING.md) for the in-Revit checklist and
[docs/ROADMAP.md](docs/ROADMAP.md) for what is next.

## Licence

[MIT](LICENSE) © 2026 BIMCamel. Revit is a trademark of Autodesk, Inc.
CamelRoots is an independent project and is not affiliated with Autodesk.
