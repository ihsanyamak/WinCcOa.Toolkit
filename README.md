# WinCcOa.Toolkit

[![Build & Test](https://github.com/ihsanyamak/WinCcOa.Toolkit/actions/workflows/ci.yml/badge.svg)](https://github.com/ihsanyamak/WinCcOa.Toolkit/actions/workflows/ci.yml)
[![.NET 8 / 10](https://img.shields.io/badge/.NET-8.0%20%7C%2010.0-512BD4?logo=dotnet)](https://dotnet.microsoft.com/)
[![License: MIT](https://img.shields.io/badge/License-MIT-green.svg)](LICENSE)

Zero-dependency **.NET 8 / 10** SDK and CLI for **SIMATIC WinCC OA (Open Architecture)** mass engineering — bridging **Siemens TIA Portal S7-1500 (`CPU 1513-1 PN`) & PROFINET `ET 200SP` Remote I/O** lists, Tag Table XMLs, and SCL `.db` blocks into WinCC OA **ASCII Manager V4 (`.dpl`)** imports, **CTRL provisioning scripts (`.ctl`)**, **native ET 200SP I/O diagnostics & control XML panels**, and **field commissioning checklists**.

Companion to [SimaticMl.Toolkit](https://github.com/ihsanyamak/SimaticMl.Toolkit) (Siemens TIA Portal), [PlcOpenXml.Toolkit](https://github.com/ihsanyamak/PlcOpenXml.Toolkit) (CODESYS / Schneider), and [ScadaGraphics.Studio](https://github.com/ihsanyamak/ScadaGraphics.Studio) (Multi-SCADA Vector & WinCC OA Panel Studio).

## Features

| Module | What It Does |
| :--- | :--- |
| `TiaToWinCcOaConverter` | Reads ET 200SP PROFINET RIO CSV lists, TIA Portal Tag Table XML (`<Tagtable>` & SimaticML `SW.Tags.PlcTag`), and SCL `.db` sources; generates standardized DPTs (`DPT_ET200SP_DI`, `DPT_ET200SP_DQ`, `DPT_ET200SP_AI`, `DPT_ET200SP_AQ`, `DPT_RioStation`), DPs, and station PROFINET health alarms. |
| `DplWriter` | Emits strict **TAB-delimited** WinCC OA ASCII Manager V4 (`.dpl`) files (`WCCOAascii -in`): `TypeName` (`DPEL_*`), `DpName`, `Aliases/Comments` (`_common` EN/TR), `DistributionInfo` (`56`), `PeriphAddrMain` (`16`, **S7Plus** `"S7PLUS"` or **OPC UA** `"OPCUA"`), `AlertValue` (binary `12` & 4-limit analog `13`), and `ArchiveInfo` (`45`/`15` with smoothing). |
| `DplLinter` | Validates `.dpl` files before import — catching space-instead-of-TAB delimiter bugs (`WCCOAascii Error -14`), undefined DPTs, duplicate DPs, duplicate S7Plus/OPC UA references, missing `_distrib` bindings, inverted analog alarm limits (`LL < L < H < HH`), and invalid OA identifiers. |
| `CtrlProvisioningGenerator` | Emits a standalone WinCC OA CTRL script (`provision.ctl`) using symbolic WinCC OA constants (`dpTypeCreate`, `dpCreate`, `dpSetWait` for `_distrib`, `_address`, `_alert_hdl`, `_archive`, `_common`) for deployment via `WCCOActrl`. |
| `RioPanelAndChecklistGenerator` | Emits editable WinCC OA `<panel version="14">` `.xml` diagnostics/control panels per ET 200SP station (`dpConnect` live LEDs/analog readouts, `dpSet` manual DQ toggle buttons, `ChildPanelOnCentral` Trend & Alarm launchers) plus CSV/Markdown I/O commissioning checklists. |

## Quick Start (CLI)

Run against the included synthetic **S7-1500 (`CPU 1513-1 PN`) + ET 200SP PROFINET RIO** sample (`samples/s7_1513_et200sp_rio.csv`):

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
- `panels/RIO_<Station>.xml` — Native editable WinCC OA I/O monitoring & DQ control panel per ET 200SP station
- `commissioning_checklist.csv` & `commissioning_checklist.md` — Field FAT/SAT loop-check sheets

## Build & Test

```bash
dotnet build --configuration Release
dotnet test --configuration Release --no-build --verbosity normal
```

## Author

Built by **[İhsan Yamak](https://github.com/ihsanyamak)** — Automation & Industrial Software Engineer.
