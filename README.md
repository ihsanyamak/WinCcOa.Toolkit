# WinCcOa.Toolkit

[![Build & Test](https://github.com/ihsanyamak/WinCcOa.Toolkit/actions/workflows/ci.yml/badge.svg)](https://github.com/ihsanyamak/WinCcOa.Toolkit/actions/workflows/ci.yml)
[![Avalonia 12](https://img.shields.io/badge/Avalonia%20UI-12.1-8B44AC)](https://avaloniaui.net/)
[![.NET 8 / 10](https://img.shields.io/badge/.NET-8.0%20%7C%2010.0-512BD4?logo=dotnet)](https://dotnet.microsoft.com/)
[![License: MIT](https://img.shields.io/badge/License-MIT-green.svg)](LICENSE)

**.NET 8 / 10** SDK, **Avalonia 12 desktop application**, and CLI for **SIMATIC WinCC OA (Open Architecture)** mass engineering — converting **Siemens TIA Portal S7-1500 (`CPU 1513-1 PN`) & PROFINET `ET 200SP` Remote I/O** CSV lists, Tag Table XMLs, and SCL `.db` blocks (including nested `STRUCT`s) into WinCC OA **ASCII Manager V4 (`.dpl`)** imports, **CTRL provisioning scripts (`.ctl`)**, **native ET 200SP I/O diagnostics & control XML panels**, and **field FAT/SAT checklists**.

![WinCcOa.Toolkit Desktop Application Preview](docs/app-preview.png)

Companion to [SimaticMl.Toolkit](https://github.com/ihsanyamak/SimaticMl.Toolkit) (Siemens TIA Portal), [PlcOpenXml.Toolkit](https://github.com/ihsanyamak/PlcOpenXml.Toolkit) (CODESYS / Schneider), and [ScadaGraphics.Studio](https://github.com/ihsanyamak/ScadaGraphics.Studio) (Multi-SCADA Vector & WinCC OA Panel Studio).

## Projects & Modules

| Project / Module | Target | What It Does |
| :--- | :--- | :--- |
| `src/WinCcOa.Toolkit` | `net8.0;net10.0` (0 NuGet deps) | Core SDK: `TiaToWinCcOaConverter` (ET 200SP CSV round-trip, TIA Tag Table XML / SimaticML, nested-`STRUCT` SCL `.db`), `DplWriter` (strict TAB-delimited V4 `.dpl` with S7Plus `1001..1015` / OPC UA `750` `_address.._datatype` and `_AlertClass` DP names `warning.`/`alert.`), `DplLinter` (header-driven `OA-DPL-001..009` + 1-click space-to-TAB fixer for `Error -14`), `CtrlProvisioningGenerator` (`dpTypeCreate`, `dpCreate`, `dpSetWait` for `_distrib`, `_address`, binary & 4-limit analog `_alert_hdl`, `_archive`), and `RioPanelAndChecklistGenerator` (`<panel version="14">` `.xml` with GEDI `Geometry`/`X-Radius`/`Y-Radius`, `dpConnectUserData`, `Toggle DQ`/`Set AQ`, and `$trendPanel`/`$alarmPanel` overrides). |
| `src/WinCcOa.App` | `net10.0` (`Avalonia 12.1`) | Cross-platform desktop workbench with drag-and-drop import (`.csv`, `.xml`, `.db`, `.dpl`), editable I/O & alarm table with live S7Plus/OPC UA reference preview, live generated file viewer, interactive ET 200SP RIO panel threshold simulator, standalone `.dpl` linter with jump-to-line & space-delimiter repair, and copyable `WCCOAascii` / `WCCOActrl` deployment guide. |
| `src/WinCcOa.Cli` | `net10.0` | Headless CLI (`convert`, `lint`, `inspect`) for batch generation and CI validation before `WCCOAascii -in`. |
| `tests/WinCcOa.Toolkit.Tests` | `net10.0` (`xUnit`) | Automated tests covering S7Plus/OPC UA `.dpl` generation with `_address.._datatype` and `_AlertClass` names, all 9 linter rules (`OA-DPL-001..009`) + `OA-DPL-001` repair + reordered headers, nested SCL `STRUCT` parsing, CSV round-trip, GEDI `Geometry`/`dpConnectUserData`/`Set AQ` panel XML, analog `_alert_hdl` CTRL ranges, CLI flows, and `MainWindowViewModel`. |

## Quick Start

### Launch Desktop Application
```bash
git clone https://github.com/ihsanyamak/WinCcOa.Toolkit.git
cd WinCcOa.Toolkit
dotnet run --project src/WinCcOa.App
```
The desktop app opens preloaded with `samples/s7_1513_et200sp_rio.csv` (and includes built-in buttons for `samples/tia_tag_table_sample.xml` and `samples/db_plant_io.db`). Drag and drop any `.csv`, `.xml`, `.db`, or `.dpl` file directly onto the window.

### Headless CLI
```bash
# Generate complete WinCC OA bundle using S7Plus symbolic driver
dotnet run --project src/WinCcOa.Cli -- convert samples/s7_1513_et200sp_rio.csv --driver s7plus --connection _S7Plus_CPU1513 --out ./out-s7plus

# Generate complete WinCC OA bundle using OPC UA driver (ns=3;s=...)
dotnet run --project src/WinCcOa.Cli -- convert samples/s7_1513_et200sp_rio.csv --driver opcua --connection _OpcUa_CPU1513 --out ./out-opcua

# Validate any WinCC OA ASCII Manager .dpl file in CI before WCCOAascii -in
dotnet run --project src/WinCcOa.Cli -- lint ./out-s7plus/project_import.dpl

# Inspect DPT, DP, driver address, alarm, and archive counts in a .dpl dump
dotnet run --project src/WinCcOa.Cli -- inspect ./out-s7plus/project_import.dpl
```

Generated bundle layout:
- `project_import.dpl` — Tab-delimited V4 ASCII Manager import (`WCCOAascii -in project_import.dpl`)
- `provision.ctl` — Symbolic CTRL provisioning script (`WCCOActrl provision.ctl`)
- `panels/RIO_<Station>.xml` — Editable WinCC OA I/O diagnostics & DQ/AQ control panel per ET 200SP station
- `commissioning_checklist.csv` & `commissioning_checklist.md` — Field FAT/SAT loop-check sheets

## Compatibility & Field Verification Notes

- **Prerequisites in target WinCC OA project:** The driver connection DP (`_S7Plus_CPU1513` / `_OpcUa_CPU1513`), `_AlertClass` DPs (`warning.` / `alert.` — editable in the left panel or options), and archive class (`_ValueArchive_3`) must match your target project before import.
- **ASCII Manager version alignment:** Because `WCCOAascii` V4 column schemas can vary slightly across WinCC OA versions (`3.18`–`3.20`), export one sample DP via `WCCOAascii -out` on your target server first if you need to match site-specific columns; `provision.ctl` (`WCCOActrl`) is provided as a version-tolerant alternative.
- **Offline tool scope:** Automated tests validate `.dpl`, `.ctl`, and `<panel version="14">` XML syntax offline against official WinCC OA specifications; live import into a licensed WinCC OA server/GEDI should be verified on a test project before plant deployment.

## Build & Test

```bash
dotnet build --configuration Release
dotnet test --configuration Release --no-build --verbosity normal
```

## Author

Built by **[İhsan Yamak](https://github.com/ihsanyamak)** — Automation & Industrial Software Engineer.
