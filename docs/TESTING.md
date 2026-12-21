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

## First pass in Revit: 2023 and 2027 (about an hour each)

Run this short list first, on a copy of a real project, in both years. It touches
every part that CI can't reach: the ribbon, transactions, the Revit API calls
that differ between years, and the dark theme. The full list follows.

1. [ ] **Load.** The BIMCamel tab shows the CamelRoots panels; icons are sharp; Settings opens the theme and language, About opens the black BIMCamel About window with the version and working links.
2. [ ] **Theme.** 2027 in dark theme: the windows open dark with "Match Revit". 2023 (no dark theme): they open light; the moon switch turns them dark.
3. [ ] **Language.** Settings > Language > Italiano, Save, open Data Link: tabs, buttons and labels are in Italian.
4. [ ] **Data Link.** Export doors with Mark and a type parameter; change two values in Excel; Import shows two changes; write; Undo once reverts both.
5. [ ] **Linked model.** With a link loaded, pick it as Source, export its walls. Import of that workbook is refused.
6. [ ] **Bulk Edit.** Comments on doors only where Level equals a level name: the review lists only those doors.
7. [ ] **Smart Filter.** Colour by value in a plan, then Reset colours.
8. [ ] **Renumber.** Rooms along a picked line.
9. [ ] **Sheet Maker.** Three sheets from a pasted list, two placeholder sheets, then one revision added to three sheets.
10. [ ] **View Maker.** Plans for two levels; dependents by scope box.
11. [ ] **Batch Export.** Two sheets to PDF (separate and combined) and DWG; pick a print set.
12. [ ] **Model Audit.** Counts look right against Purge Unused and Warnings; purge one unused family; Undo brings it back.
13. [ ] **Points.** Export coordinates of columns; place three points from a pasted list.
14. [ ] **Family Editor.** Change a type parameter in two door families; both reload with the new value.
15. [ ] **IDS Checker.** Open an IDS file with a door fire rating and an external wall width rule; Check model; the failing doors are the ones with no rating; Select failing selects them.

Note anything slow (over 5 seconds) with the model size.

## In Revit, full list (main versions: 2023 and 2027)

Install from the release (or build Debug, which deploys to
`%APPDATA%\Autodesk\ApplicationPlugins\CamelRoots.bundle`). Use a copy of a
real project.

**Load**
- [ ] The BIMCamel tab shows the CamelRoots panels (Data, Model, Views and Sheets, Site and Point Clouds, CamelRoots) with coloured icons, sharp on a high-DPI screen. Each panel has its main tools as large buttons and the rest stacked three high, and on a 1920 px screen nothing collapses into a drop-down unless other add-ins fill the tab.
- [ ] With another BIMCamel plug-in installed, both share the one BIMCamel tab.
- [ ] About opens and shows the version.

**Data Link**
- [ ] Whole model / active view / selection scopes list the right categories.
- [ ] Export walls + doors with instance, type and read-only parameters; the workbook opens in Excel with coloured headers and frozen top row.
- [ ] Edit a few instance values, one type value, a read-only value; import. The review lists the changes, refuses the read-only edit, writes the rest as one undo step.
- [ ] Two rows of the same type with different type values are refused with a clear note.
- [ ] Export 20,000+ elements; note the time.
- [ ] "Edit here" grid edits write back the same way.
- [ ] One row per type: export doors, edit a type value, import; it is written once to the type.
- [ ] Schedules tab: export two schedules; each sheet matches Revit's layout, numbers sum in Excel.
- [ ] Linked models: with a loaded link, the Source picker lists it (once, even with two instances). Pick it: the scope choice, Edit here and Import turn off and the banner shows. Export its walls; the workbook's Read me names the link.
- [ ] Try to import that workbook into the host: it is refused with a note, and nothing is written.
- [ ] Unload the link while the window is closed, reopen: the link is not listed.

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
- [ ] Switch to "Placeholder sheets": the title block is greyed and the button reads "Create placeholders". The new sheets show in the Project Browser's placeholder list and in a sheet list schedule.
- [ ] Revisions on sheets: tick three sheets and one revision, Add. Each sheet's revision schedule shows it; one undo step. Remove takes it off again.
- [ ] A sheet with a revision cloud lists that revision as "(cloud)", and Remove leaves it.
- [ ] Adding an issued revision: if Revit refuses it, the failure is listed per sheet and the rest are written.

**Model Audit**
- [ ] On a real project the window opens in a few seconds; the counts match Manage > Purge Unused (families) and Manage > Warnings (warnings).
- [ ] Profiles, title blocks, tags, railing parts, curtain panels and in-place families are never listed as unused.
- [ ] Purge four ticked families and one type; one undo step brings them back. A family Revit refuses is listed with its reason.
- [ ] Delete two loose views; the counts update.
- [ ] Tick a warning group, Select elements: the window closes with those elements selected.
- [ ] Save report: the workbook has Summary, Unused families, Views on no sheet and Warnings sheets.

**IDS Checker**
- [ ] Doors, walls, rooms and generic models get IFCDOOR, IFCWALL, IFCSPACE and IFCBUILDINGELEMENTPROXY; an IfcExportAs value on the type changes the class; DontExport leaves the element out.
- [ ] A shared parameter named Pset_DoorCommon.FireRating, and a plain FireRating parameter, both satisfy a Pset_DoorCommon FireRating rule.
- [ ] Wall Width compares in metres (a 290 mm wall passes "at least 0.25").
- [ ] Walls with Function = Exterior have IsExternal TRUE.
- [ ] 2023: Assembly Code reads as Uniformat. 2027: note what system the Classification Code should be named, so the checker can use the same name.
- [ ] A whole model of 20,000 elements checks in under 15 seconds; note the time.
- [ ] Compare one result with the same IDS in another checker on the exported IFC; note differences.
- [ ] Map Properties: map a custom-set property (e.g. CustomPset_Door.Internal Face Color) to Comments; Run Pre-validation counts it; the mapping comes back after reopening with the same profile.
- [ ] Create Parameters: create two parameters from not-mapped rows; they appear bound to the right categories under the chosen group, and the rows switch to the new names.
- [ ] Right-click a failed row: Select Failing, Isolate and Create Section Box act on that row's elements (the box opens in the 3D view when the window closes).
- [ ] Export IFC: the file has the mapped custom property sets with values (open it in an IFC viewer); Active View exports only what the view shows.

**Phase 7 additions**
- [ ] Sheet Maker: paste `A-501; Details; Level 1` (third column a view name): the view lands in the middle of the new sheet. A view already on a sheet, or named twice, is flagged before anything is made. A schedule can go on several new sheets.
- [ ] Points: tick two clouds, Ticked views, tick three plans, Hide: hidden in all three, one undo step. A view whose template controls visibility is reported.
- [ ] Table Import into a key schedule: a sheet headed Key Name, Floor Finish adds new keys as rows and updates known ones; a column not in the schedule is reported and left out; Yes/No and number fields take their values.
- [ ] Family Editor, Rename parameters: rename a family parameter in three families; formulas using it still work; a shared parameter is reported, not renamed.
- [ ] View Maker, Views per room: four interior elevations per room, cropped to the room's walls with the offset; a plan callout; a 3D view with the section box around the room. Note which elevation letter faces which side.

**Section Box**
- [ ] With a selection, fits the box in the active 3D view; from a plan, uses the CamelRoots 3D view.

**Bulk Edit**
- [ ] Prefix marks on doors and windows; the review lists every change; one undo step.
- [ ] Add 100 to a length (e.g. Head Height); the unit is kept and the value reads back right.
- [ ] Set a type parameter; it is written once per type. "Only change empty values" leaves filled ones alone.
- [ ] Only where: set Comments on doors where Level equals Level 1 and Fire Rating has no value; only those doors are in the review. Switch to "Any condition" and the count grows.
- [ ] Save the conditions, open Smart Filter and load the same file; it finds the same doors.

**Parameter Manager**
- [ ] The list matches Manage > Project Parameters (name, instance/type, shared, group, categories).
- [ ] Create three parameters from a pasted list into a new shared file; the file opens in Revit's Shared Parameters dialog.
- [ ] Add two of them to doors and rooms as instance, under Identity Data. Revit's shared parameter file setting is unchanged afterwards.
- [ ] Remove a test parameter; its values are gone; undo brings it back.

**View Maker**
- [ ] Floor and ceiling plans for four levels with a template; names follow the pattern; clashes skipped.
- [ ] Duplicate three plans with detailing and as dependents; a view that cannot have dependents is skipped and reported.
- [ ] Apply a template to plans and sections; views it does not fit are reported, not changed.

**View Manager**
- [ ] Filter "Not on a sheet only"; the list matches the project browser. Open a view by double click.
- [ ] Delete two views and a sheet; the active view is refused. Undo restores them.
- [ ] Hide the selection in five plans, then show it again.

**Align Views**
- [ ] Line up the plans on A-101..A-104 with A-101, by centre and by top left; the preview matches the result; one undo step.
- [ ] By model position: plans at the same scale but with different crops line up so the same grid intersection sits in the same place on every sheet. Check once with annotation crop on.

**Batch Export**
- [ ] PDF per sheet and combined (2023 and 2027); DWG with a saved export setup; PNG at 3000 px; IFC and NWC from a 3D view (NWC needs the Navisworks exporter).
- [ ] A name pattern with {Current Revision} gives the right file names. Save a setup, reopen the tool, load it.
- [ ] The Paper column shows A1 / A3 etc. for sheets with different title blocks; the PDFs come out on those sizes.
- [ ] DWF and DGN from three sheets open in Design Review / MicroStation (or a viewer).
- [ ] Print sets: with two View/Sheet Sets saved in Revit, the Print set picker lists them; picking one ticks exactly its sheets and views.
- [ ] Token builder: add tokens by click and by drag, reorder by drag, drag one back to the list to remove it, "Edit as text" round trip.

**Table Import**
- [ ] An .xlsx with 10 columns becomes a drafting view; text fits the cells for 2.5 mm and 3.5 mm text types; place it on a sheet and print.

**Points**
- [ ] Export columns' coordinates; compare two points with the survey point and a spot coordinate in Revit (check a rotated project, where true north is not up).
- [ ] Paste five points and place them with a generic model; they land at the right survey coordinates and heights; Mark carries the name.
- [ ] Point clouds tab lists the clouds; hide and show in the active view.
- [ ] Link an .rcp by shared coordinates in a project with a survey point that is moved and rotated; it lands on the model. Link the same file origin to origin; it sits at internal origin. A .txt and a second copy of the same file are refused before linking.
- [ ] Rename a cloud's folder, reopen: it shows "Not found"; Relink… to the new folder brings it back in place. Remove one cloud; undo restores it.

**Bulk Edit formulas**
- [ ] On doors, build Mark from `{Level} - {value}`; then from `{Type Name}-{nnn}`. Type parameters read correctly; the review shows every change.

**Data Link schedules**
- [ ] Export a door schedule "Editable, one row per element", change Mark and Comments in Excel, import it: the review lists those cells only; read-only columns are refused.

**View Maker by scope box**
- [ ] Three scope boxes, two plans: six dependents named after the boxes, each cropped to its box.

**Family Editor**
- [ ] Ten door families: list their types and parameters, change a type parameter in three families and add a type; the families reload into the project. Revit 2023 and 2027.

**Point clouds** (needs a ReCap .rcp or .rcs linked in the project)
- [ ] Point Clouds > Cloud Manager opens a pane on the right; it lists the clouds of the active view, and the eye hides and shows each one. Switching views updates the list.
- [ ] Mark three levels as Building Story. Click a band between two levels in the pane: only those points stay; Shift+click a second band widens the range; Undo and Redo step back and forth; Reset shows everything.
- [ ] In a plan, Select Points: drag a rectangle; only points inside stay, in the plan and in a 3D view. Check the points are the right ones (the filter is applied in the cloud's own coordinates; a rotated or moved cloud is the real test).
- [ ] New boundary in the pane, then Batch from two scope boxes: three boundaries; clicking one isolates it; a boundary with no points shows greyed. Close and reopen the project: boundaries and presets are still there.
- [ ] Color by Levels and Halftone in Display Settings change the cloud in the view.
- [ ] Export Points as PTS and DXF at Low density; open the DXF with "Open Family After Export": a new family opens with the points in it.
- [ ] Link ASCII: a .xyz or .pts file shows as a point cloud in the right place; it survives closing and reopening the project with CamelRoots loaded.

**Model Purge and Revision Cleanup**
- [ ] Model Purge with every kind ticked: only unused items are listed, the active view is locked. Clean asks for DELETE; afterwards one Undo brings everything back. On 2024+ the list matches Revit's own Purge Unused for families and types.
- [ ] Deep clean on three families: they stay, and their unused nested families and types are gone after reload.
- [ ] Revision Cleanup: delete clouds of one revision with "Keep Revisions on Sheet" on; the revision schedule on those sheets is unchanged.

**Style Merge**
- [ ] Two line styles "Thin" and "Thin 1": merge 1 into Thin; the detail lines now use Thin and the old style is gone. Same for a text type and a dimension type.

**CAD Layers**
- [ ] A linked DWG: hide two layers in the active view and recolour one; the view updates. Tracing draws the ticked layers in a new drafting view with the chosen line styles, in the right place.

**Parameter Join and Parameter Fill**
- [ ] A link "{Level}-{Mark}" into Comments on doors, run on the active view: Comments filled, other doors untouched. The link is still there after restarting Revit.
- [ ] Parameter Fill: location X/Y/Z from the survey point into three Number parameters on columns; compare one with Revit's spot coordinate. Rotation of a rotated column is right.

**glTF Export**
- [ ] A 3D view: export as GLB, grouped by element, normals Medium. It opens in the Windows 3D viewer and in https://gltf-viewer.donmccurdy.com with materials in their colours, Y up, metres. Group by material gives a few large meshes. With "Include linked files", a linked model comes in the right place.

**Measure 3D**
- [ ] In a plan: two points snap to wall ends; the length matches Revit's own measure. In a 3D view: points on faces. Edge: pick a railing edge and a family instance edge; lengths match and the points sit on the edge (instance edges are moved by the instance transform, which is the part to check).
- [ ] Switch to the project base point and the survey point: coordinates match Revit's spot coordinates. Copy and Export to Excel work.

**Family Previews**
- [ ] In a door family: Update Current, then check the preview in Windows Explorer and in Revit's Load Family dialog. The "Preview" 3D view exists and is oriented top, front, right.
- [ ] Batch from a folder of ten families, saving in place: each gets a .backup.rfa and a new preview; with an output folder instead, the originals are untouched.

**Theme and language**
- [ ] Revit 2027 in dark theme: windows open dark with Match Revit. The sun/moon switch flips the window and is remembered. Settings > Light overrides Revit.
- [ ] Put a two-line `it.txt` in `%AppData%\BIMCamel\CamelRoots\lang`, choose Italiano in Settings: those two strings show in Italian, the rest in English.

**Installer (when a certificate is set up)**
- [ ] The installer and `CamelRoots.dll` show BIMCamel as publisher in their properties; Revit loads the add-in without the unknown publisher prompt.

Report anything odd with the Revit version, the tool, and what you did.
