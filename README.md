# OpenBoardView.NET

[![Build](../../actions/workflows/build.yml/badge.svg)](../../actions/workflows/build.yml)

A rewrite of [OpenBoardView](https://github.com/OpenBoardView/OpenBoardView), a board file viewer for circuit board
repair, in C# with Avalonia. It needs the .NET 10 SDK to build.

Works so far:

- Altium text PCB and XZZPCB files (XZZPCB needs your key).
- A colour editor, interface scale and font size settings, and the cursor position and FPS under the board.
- A search window for three names at once, with substring, prefix and whole-name modes and suggestions.
- Searching the PDF with whole-word and case options, and searching the board from the PDF (`--reversesearch`).
- The original's behaviour settings: zoom and pan steps, flip mode, pin shapes and sizes and more.
- Light or dark board colours, your own shortcuts, and import of the original's obv.conf.
- Background pictures per board side, and "find in PDF" with SumatraPDF.
- Tebo-ICT View (.tvw) files. They have no board outline, so a rectangle is drawn around the pins. Traces and
  inner layers are not shown.
- KiCad (.kicad_pcb) boards, and Eagle (.brd) boards saved as XML, which is Eagle 6 and later. Pads, nets and the
  board outline are shown, but not traces, vias or copper areas.
- BoardView (.bv) files, which are Access 2000 or later databases. Access 97 ones are not supported.
- BRD, BRD2, BDV, BVR, BVR3, GenCAD and panel .cad, CST, ASC, FZ and CAE files. Encrypted FZ and CAE files need
  your key, entered under Settings.
- Notes on a board (right-click), stored like the original's, so existing ones show up.
- Mirroring, the net web, and keyboard controls.
- Part outlines, part and net lists, finding a part or net by name, selecting a pin to show its net.
- An info panel with the selected parts and their pins, pin names on the board, hover details and view switches.
- A switch to highlight all part names (View ▾).
- A menu that folds down to icons.
- Pan, zoom, rotate and flip, recent files, drag and drop.
- The Mica backdrop on Windows 11 while the window has the focus.

## Updates

About ▸ Check for updates asks GitHub for the newest release and links to its download page. Nothing is contacted
until you press the button, and nothing is installed automatically.

## Searching the board from the PDF

`OpenBoardView --reversesearch "<name>"` hands a name to the running program, and
`--reversesearch <file.pdf> "<name>"` to the window that has that PDF's board open. In SumatraPDF, add this to the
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

Not ported: the original's command line options other than a board file and `--reversesearch`, and its choice of
renderer.

```
dotnet run --project tests/OpenBoardView.Tests
dotnet run --project src/OpenBoardView.Desktop -- samples/demo.brd2
```

The files in `samples` are made-up test boards.

## Licence

OpenBoardView.NET is under the GNU General Public License version 3 (`LICENSE`). It is based on OpenBoardView, which
is under the MIT License; that notice is kept in `NOTICE.md`.
