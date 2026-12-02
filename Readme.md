![](Binary/Resources/binarius.png)

# Binarius

Binarius is an editor for the binary files of the Black Box Need for Speed games: Underground, Underground 2,
Most Wanted, Carbon, ProStreet and Undercover.

It is a fork of Binary that adds quality-of-life improvements and new features. Binary's main library, Nikki, was
forked along with it and renamed Darius.

## Features

- Edit the collections in the game databases: cars, parts, materials, careers, strings, textures and more.
- Run endscripts: `.end` files that mods use to describe their changes.
- Create and restore backups, and import and export collections.
- Built-in tools: NFS-Hasher, NFS-Raider, Swatch Picker, Texture Editor, String Editor, CarPart Editor and Career
  Editor.
- Settings that can be changed and applied at any time.
- A command line mode that applies an endscript without opening the editor, also on
  [Linux](#linux-command-line).

## Documentation

[Endscript/DOCUMENTATION.md](Endscript/DOCUMENTATION.md) lists every endscript command with its format, examples
and the version that added it. It also covers how Binarius reads `version` lines, strings and INI files.

## Repository layout

The libraries Binarius is built from are subfolders of this repository, so a single clone has everything.

| Folder | What it is |
|---|---|
| `Binary` | The Windows editor (`Binarius.exe`). |
| `Binarius.Cli` | The command line program for Linux. It shares its code with the command line mode of `Binary`. |
| `Darius` | The Nikki library (`Nikki.dll`): loads, edits and saves the game databases, with one `Support.<Game>` folder per game. |
| `Endscript` | The endscript parser and commands. |
| `CoreExtensions` | General helpers: binary readers and writers, INI files, paths, reflection and native calls. |
| `Footman` | Compression and decompression of the games' data blocks (JDLZ, HUFF, RAWW, COMP, RFPK). |
| `ILWrapper` | A wrapper for the DevIL image library, used by the Texture Editor. Windows only. |

Darius, Endscript, CoreExtensions, Footman and ILWrapper were separate repositories. They were merged in with their
history, and each still has its own solution (`Darius/Nikki.sln`, `Endscript/Endscript.sln`...) that builds it on
its own.

## Building on Windows

### Requirements

- Windows
- [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0) or newer. Binarius targets .NET 6, which the
  newer SDKs can build; Footman also targets .NET 8.
- Visual Studio 2022 (optional; you can also build from the command line)

### Build

Open `Binary.sln` in Visual Studio and build the **Release** configuration, or run:

```
dotnet build Binary.sln -c Release
```

The program is built to `Binary\bin\Release\net6.0-windows\`.

Binarius is built as 32-bit (x86) by default (the **Any CPU** platform). The **x64** platform builds it as 64-bit,
to `Binary\bin\x64\Release\net6.0-windows\`; pick it in Visual Studio, or run:

```
dotnet build Binary.sln -c Release -p:Platform=x64
```

Each build copies its own `DevIL.dll` and `ILU.dll`: the 32-bit ones from `ILWrapper\ILWrapper`, the 64-bit ones
from `ILWrapper\ILWrapper\x64Libs`.

### Release

`MakeRelease.bat [release folder]` builds both platforms and copies each into its own folder of the release, together
with `Endscript\DOCUMENTATION.md`. See the top of the file for what the release folder needs.

## Linux (command line)

The editor is a Windows program, but its command line mode also runs natively on Linux as `Binarius.Cli`. It loads
a launcher, applies an endscript to it and saves the game files, the same as `Binarius.exe modder ...` on Windows.

### Requirements

- [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0)

### Build

```
./build-linux.sh [output folder]
```

The program is published to `Binarius.Cli/bin/publish/` by default, with the `mainkeys` folder next to it.

### Usage

```
Binarius.Cli/bin/publish/Binarius.Cli modder <launcher.end> <script.end>
```

- The `Directory` of the launcher must be a Linux path (`/home/me/games/NFSMW`) or relative to the launcher. A
  Windows path like `C:\Games\NFSMW` does not work.
- Paths in launchers and endscripts can use `\` as on Windows, and letter case does not have to match:
  `GLOBAL\GLOBALB.LZC` finds `Global/GlobalB.lzc`.
- Errors and warnings are printed to stderr, and the progress to stdout. The errors and warnings of endscript
  commands are also written to `EndError.log`, as on Windows.
- `MainLog.txt` and `EndError.log` are written to the current folder.
- Settings such as safe saving keep the defaults of the Windows program, since there is no options window to change
  them.

Exit codes:

| Code | Meaning |
|---|---|
| 0 | Done. Warnings don't count as errors. |
| 1 | Unexpected error, written to `MainLog.txt`. |
| 2 | Wrong arguments. |
| 3 | Commands failed, the endscript could not be read, or files could not be loaded or saved. The files are still saved, as on Windows, unless saving was what failed. |
| 4 | Cancelled: the answer to a question (such as *Save to Desktop?*) was no. |

## Updating a library from its original repository

The libraries were merged with `git subtree`, so changes made to their original repositories can still be pulled
in. For example, for Darius:

```
git subtree pull --prefix=Darius https://github.com/nlgxzef/Darius.git master
```

Use `--prefix=Endscript`, `CoreExtensions`, `Footman` or `ILWrapper` with the matching repository for the others.
Footman's branch is `main`.

## AI notice

Binarius is developed partly with GitHub Copilot and Claude. They are used mainly as advanced autocomplete and code
assistants, for tests, debugging, format research and documentation. All AI-generated content is reviewed, tested
and approved by the developers before it is used.
