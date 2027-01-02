<div align="center">

<img src="src/OpenBoardView.Desktop/Assets/icon.png" width="96" alt="">

# OpenBoardView.NET

**A board file viewer for circuit board repair, written in C# with Avalonia.**

[![Build](../../actions/workflows/build.yml/badge.svg)](../../actions/workflows/build.yml)
[![Release](https://img.shields.io/github/v/release/LokiAnomaly/OpenBoardView.NET)](../../releases/latest)
[![License: GPL v3](https://img.shields.io/badge/license-GPL--3.0-blue)](LICENSE)
![Platforms](https://img.shields.io/badge/platform-Windows%20%7C%20Linux-lightgrey)

[Download](../../releases/latest) · [Screenshots](#screenshots) · [Features](#features) · [Build](#build-from-source)

![A graphics card board open in the viewer](screenshots/board.webp)

</div>

An independent .NET rewrite of [OpenBoardView](https://github.com/OpenBoardView/OpenBoardView), built with C# and Avalonia.

## Screenshots

**Selected net, with the info panel**

![Highlighted parts and net web beside the info panel](screenshots/board%20with%20info%20panel.webp)

| Parts | Nets |
| :---: | :---: |
| ![Filterable part list](screenshots/parts.webp) | ![Filterable net list](screenshots/nets.webp) |
| **Images & PDF** | **Settings** |
| ![Board pictures and PDF page](screenshots/images%20and%20PDF.webp) | ![Settings page](screenshots/settings.webp) |

<details>
<summary>About page</summary>

![About page with the update checker](screenshots/about.webp)

</details>

## Features

### Viewing

- Pan, zoom, rotate, flip and mirror, with keyboard controls.
- Top, bottom, both overlaid with the far side drawn faintly, or side by side with linked pan and zoom.
- Part outlines, pin names, hover details and the net web. Select a pin to show its net.
- An info panel with the selected parts and their pins. For a net it also suggests where the signal goes on through
  a resistor, coil or fuse, guessed from the part names.
- Copper traces and vias for TVW, GenCAD, KiCad, Eagle and Altium files that contain them, with a switch for each layer. Any layer can be shown from either side, and buttons show all, none or the outer one only.
- Background pictures for each board side.
- Notes on a board (right-click), stored like the original’s, so existing ones show up.

### Search

- Part and net lists, and finding a part or net by name.
- A search window for three names at once, with substring, prefix and whole-name modes and suggestions.
- Find in PDF with SumatraPDF, with whole-word and case options, and search the board from the PDF.

### Customisation

- Light or dark board colours with a colour editor, and your own shortcuts.
- Interface scale, font size, zoom and pan steps, flip mode, pin shapes and sizes and more.
- Import of the original’s `obv.conf`.
- A menu that folds down to icons, and the Mica backdrop on Windows 11.
- Recent files and drag and drop.

## Supported formats

| Format | Notes |
| --- | --- |
| BRD, BRD2, BDV, BVR, BVR3, CST, ASC | |
| GenCAD and panel `.cad` | |
| IPC-D-356 and D-356A (`.ipc`, `.356`, `.d356`) | Netlist only: pads, vias and nets, plus the outline if the file has one. No part shapes or copper. |
| FZ, CAE | Encrypted files need your key. |
| XZZPCB | Needs your key. |
| Altium PcbDoc, binary or text | Planes and pours from binary files only. |
| KiCad `.kicad_pcb` | Pads, nets, outline, traces, vias and filled zones. |
| Eagle `.brd` | XML only (Eagle 6 and later); no copper areas. |
| Tebo-ICT View `.tvw` | No copper areas. A rectangle around the pins stands in for the outline. |
| BoardView `.bv` | Access 2000 or later databases; Access 97 is not supported. |

Keys are entered under **Settings**.

## Android (early)

A viewer only, in Material 3: open a board, pan and pinch to zoom, search with matches listed as you type, browse all
parts or nets, tap a pin to list its net and jump along it or on through a resistor, coil or fuse, choose what is shown
and which copper layers, and look at either side, both, or side by side. The last eight files opened are listed in the
menu; the app keeps a copy of each, left out of Android's backup. It has no notes, readings, keys for encrypted files or
PDF link, and cannot open split ASC boards. It follows the phone's light or dark theme and, from Android 12, its
colours. Board files can be opened from other apps with "Open with", or shared to it where that app hides their names;
zips are only opened from inside the app. Android 7 or later.

The build workflow makes the APK (`OpenBoardView-android`). It is signed with a throwaway key, so uninstall the old
one before installing a newer build.

## Search the board from the PDF

`OpenBoardView --reversesearch "<name>"` hands a name to the running program, and
`--reversesearch <file.pdf> "<name>"` to the window that has that PDF’s board open. In SumatraPDF, add this to the
advanced settings:

```
SelectionHandlers [
  [
    Name = Find on &board
    Exe = "C:\Tools\OpenBoardView\OpenBoardView.exe" --reversesearch "${selection}"
    Key = Ctrl + b
  ]
]
```

With Evince on Linux, selecting text after a PDF search from the board does the same.

## Updates

**About ▸ Check for updates** asks GitHub for the newest release and links to its download page. Nothing is contacted
until you press the button, and nothing is installed automatically.

## Build from source

You need the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0).

```sh
dotnet run --project tests/OpenBoardView.Tests
dotnet run --project src/OpenBoardView.Desktop -- samples/demo.brd2
```

The files in `samples` are made-up test boards.

## Differences from the original

The only command line options are a board file and `--reversesearch`, and there is no choice of renderer.

## Licence

OpenBoardView.NET is under the [GNU General Public License version 3](LICENSE). It is based on OpenBoardView, which is
under the MIT License; that notice is kept in [NOTICE.md](NOTICE.md).
