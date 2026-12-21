# Installing

## The installer

Download `CamelRootsSetup.exe` from the repository's
[latest release](https://github.com/mrshoma99-rgb/bimcamel-CamelRoots/releases/latest) and run it.

- Installs **per user**, into `%APPDATA%\Autodesk\ApplicationPlugins\CamelRoots.bundle`.
- **No admin rights** needed.
- Registers an Apps & Features entry (**BIMCamel CamelRoots**), so it uninstalls like anything else.
- Writes the files itself, so they carry no "downloaded from the internet" mark. That mark is the
  usual cause of an add-in that is present but never loads.
- Running it again upgrades in place. Installing an older release over a newer one is allowed (that
  is how you roll back) and the final line says so.

Start Revit and the **BIMCamel** tab appears with the CamelRoots tools.

Stable links, for scripts and the website:

```
https://github.com/mrshoma99-rgb/bimcamel-CamelRoots/releases/latest/download/CamelRootsSetup.exe
https://github.com/mrshoma99-rgb/bimcamel-CamelRoots/releases/latest/download/CamelRootsSetup.exe.sha256
```

Check the download against the checksum:

```powershell
(Get-FileHash CamelRootsSetup.exe -Algorithm SHA256).Hash.ToLower()
```

If the build is not code-signed, SmartScreen shows an unknown publisher: **More info → Run anyway**.

## Silent and scripted installs

| Command | Does |
|---|---|
| `CamelRootsSetup.exe` | Interactive install |
| `CamelRootsSetup.exe /silent` | Install with no window |
| `CamelRootsSetup.exe /uninstall` | Opens on the removal screen (what Apps & Features runs) |
| `CamelRootsSetup.exe /uninstall /silent` | Remove with no window |

A silent run exits `0` on success and `1` on failure, with the reason on standard error.

## What it runs in

| | |
|---|---|
| Revit | 2020, 2021, 2022, 2023, 2024, 2025, 2026, 2027 |

The bundle ships one folder per year, each built against that year's API, and Revit loads the
matching one through `PackageContents.xml`. The installer reports which years it found on your
machine and warns rather than refuses if it finds none. Close Revit before installing, or restart
it afterwards.

## Installing by hand

1. Take `CamelRoots.bundle/` from the release zip (`CamelRoots-bundle-<tag>.zip`).
2. Copy the whole folder into `%APPDATA%\Autodesk\ApplicationPlugins\`.
3. Unblock the files, because Windows marks anything that arrived from a browser:

   ```powershell
   Get-ChildItem "$env:APPDATA\Autodesk\ApplicationPlugins\CamelRoots.bundle" -Recurse -File | Unblock-File
   ```

4. Restart Revit.

## Troubleshooting

| Symptom | Fix |
|---|---|
| No BIMCamel tab, add-in listed but not loaded | Run the `Unblock-File` command above, restart Revit |
| Nothing happens after install | Revit was open: restart it |
| Tab missing on one Revit year only | That year is not in `%APPDATA%\Autodesk\ApplicationPlugins\CamelRoots.bundle\Contents\` — reinstall |
| Installer says the payload is missing | The download is corrupt: re-download and check the SHA-256 |

## Uninstalling

Apps & Features → **BIMCamel CamelRoots** → Uninstall, or `CamelRootsSetup.exe /uninstall`. Or delete
`%APPDATA%\Autodesk\ApplicationPlugins\CamelRoots.bundle`. Your Revit projects and settings are not
touched.
