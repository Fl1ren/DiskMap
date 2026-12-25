# How DiskMap works

## Fast mode: reading the file table

Every NTFS volume keeps a table, the MFT, with one record for each file and folder: its name, the folder it belongs to, its dates and where its data lies. Reading that table in big sequential pieces is far faster than asking Windows about every folder, and that is what WizTree-like tools do.

1. DiskMap opens the volume (`\\.\C:`) **for reading only**. Windows allows this only to administrators, which is why the program asks for those rights.
2. The boot sector gives the cluster size, the record size and where the MFT starts. The first MFT record describes the MFT itself, including its pieces if it is fragmented (with an attribute list for heavily fragmented tables).
3. The table is read in 4 MB blocks by several threads at once. Each record is checked (the `FILE` signature and the sector "fixups"); records not in use are skipped.
4. From each record DiskMap takes the name (not the short DOS name), the parent folder, the creation and modification times, the size of the data and the **space allocated** for it. Compressed and sparse files have a smaller allocated size than their length; the allocated size is what fills the disk, so it is what DiskMap adds up.
5. A file with several names (a hard link; Windows uses many of them between `Windows\WinSxS` and `System32`) is counted once, under the name outside `WinSxS`.
6. The records are joined into a tree. The volume's own metadata files (`$MFT`, `$LogFile`, `$Bitmap` …) go into a folder named `[NTFS metadata]`, so the total of the tree matches the used space of the volume.

On a test machine the tree differed from the used space Windows reports by about 20 MB out of 387 GB: that is space NTFS reserves for itself.

## Slow mode: walking folders

Without administrator rights, or on a drive that is not NTFS, DiskMap lists folders one by one with several threads. For files in `Windows`, `Program Files` and `ProgramData` and for every file of 1 MB or more it also asks for the allocated size and the hard link count, so compressed system files and hard links are counted correctly as far as it can open them. Files and folders it may not read are left out. On the test machine this mode was about 1 % above the real used space.

## Sections

Every item gets a section from its path: the known folders of the current user (Videos, Desktop, Documents, Pictures, Music, Downloads, AppData), `Program Files`, `ProgramData`, `Windows`, the Recycle Bin, the page file, common game folders (`Epic Games`, `Steam`, `XboxGames`, `Riot Games` …), temporary folders and developer caches (`.nuget`, `.gradle`, `.cargo`, `npm-cache`, `pip` …). A folder inside another section is counted in its own section only: `AppData\Local\Temp` is in *Temporary files*, not in *App data*.

## Saved scans

After every scan DiskMap writes a compressed text file to `%LOCALAPPDATA%\DiskMap`: one line per file or folder of 5 MB or more, with its size and path. It keeps the last 30 scans per drive and deletes older ones, only its own files. The *What changed* tab compares the new scan with the last saved one and shows the folders that grew or shrank by 20 MB or more. Exact and folder-walk scans are kept apart, so they are never compared with each other.

These files never leave the computer. Delete the folder to forget all scans.

## New in 7 days

Files created in the last 7 days are summed up per folder. The list shows the folders and files that explain at least 100 MB of new data.
