# DiskMap

A fast disk space analyzer for Windows, in the spirit of WizTree. It shows what takes up your drive as a folder tree, a map of every file, a breakdown by file type and by section (games, videos, downloads, temporary files…), and it remembers each scan so you can see what grew since last time.

![Tree and map](docs/tree-and-map.png)

*The screenshots show the built-in demo drive (`DiskMap.exe --demo`), not anybody's real files.*

## Features

- **Fast.** On NTFS drives it reads the file table (MFT) directly instead of walking folders: about 1.1 million files in 3–5 seconds on a test machine.
- **Exact.** Sizes are the space really taken on the disk. Compressed files, sparse files and hard links are counted correctly, so the total matches what Windows reports as used, within a few megabytes.
- **Tree and map.** A sortable tree with % of parent, size on disk, size, file and folder counts and modification date; under it a map of every file, colored by type. Click a block on the map to find it in the tree.
- **File types.** Which extensions take the most space. Double-click one to list all its files.
- **Files and search.** The biggest files on the drive, and a search by name or mask (`*.mp4`).
- **Sections.** The drive split into Games, Videos, Downloads, Desktop, Documents, Programs, App data, Temporary files, Developer caches, Windows, Page file, Recycle Bin and Other.
- **New in 7 days.** What appeared on the drive in the last week.
- **What changed.** Each scan is saved; the next one shows which folders grew or shrank since then.
- **Read-only.** DiskMap never deletes, moves or changes anything. Right-click shows a file in Explorer, where you decide.
- **No network.** Nothing is sent anywhere.

| Files and search | Sections | New in 7 days |
|---|---|---|
| ![Files and search](docs/files-and-search.png) | ![Sections](docs/sections.png) | ![New in 7 days](docs/new-in-7-days.png) |

## Download and run

1. Download `DiskMap.exe` from [Releases](../../releases).
2. Run it. Windows asks for administrator rights: they are needed to read the file table. Without them DiskMap still works, but walks folders one by one, which is slower and less exact.

The program is not signed, so Windows SmartScreen may warn about it the first time. Choose *More info → Run anyway*, or build it yourself from the source (below).

Requirements: Windows 10 or 11, 64-bit. It uses the .NET Framework 4.x that comes with Windows, nothing has to be installed.

## Using it

| Where | What to do |
|---|---|
| Drive list, top left | Pick another drive. |
| **Rescan** or `F5` | Scan the drive again. |
| Tree | Click a column header to sort. `←` `→` close and open folders, `Enter` shows the item in Explorer. |
| Map | Click a block to select it in the tree. Hover to see its path and size. |
| File types, right of the tree | Double-click a type to list all its files. |
| Any list | Double-click to show the item in the tree (in *What changed*: in Explorer). Right-click for *Show in Explorer* and *Copy path*. |

### Command line

| Command | What it does |
|---|---|
| `DiskMap.exe` | Normal start, system drive. |
| `DiskMap.exe --demo` | Opens a made-up drive, to try the program or take screenshots. |
| `DiskMap.exe --check <folder> [walk\|demo]` | Scans without showing a window and writes `report.txt` and screenshots of every tab into `<folder>`. `walk` forces the folder walk, `demo` uses the demo drive. Used for testing. |

## Build from source

Run `build.bat`. It uses the C# compiler of Visual Studio or its Build Tools when they are installed, otherwise the compiler that ships with Windows (`%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe`). The result is `DiskMap.exe` next to it.

| File | Contents |
|---|---|
| `src/Mft.cs` | Reading the NTFS file table. |
| `src/Walk.cs` | The folder walk, used without administrator rights and on other file systems. |
| `src/Scan.cs` | The tree, sizes, sections and the saved scans. |
| `src/Views.cs` | Tree, map and list controls. |
| `src/Main.cs` | The window and the `--check` mode. |
| `src/Demo.cs` | The demo drive. |

How the scan works and where the numbers come from: [docs/how-it-works.md](docs/how-it-works.md).

## Limitations

- Fixed and removable drives only, no network drives.
- Fast mode needs NTFS and administrator rights. Other file systems (FAT32, exFAT, ReFS) and runs without rights use the folder walk. It can be a few percent off, because files it may not open can't be checked for compression and hard links.
- Memory use is roughly 400–500 MB per million files.
- The interface is in English only.

## License

[MIT](LICENSE)

DiskMap is an independent project and has nothing to do with WizTree or its authors.
