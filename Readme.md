![](Binary/Resources/binarius.png)

# Fork Note
Binarius is a fork that's created to improve Binary with QoL improvements and new features.  
The main library used by this application called Nikki also got forked and renamed to Darius.

# AI Notice
This tool partially utilizes GitHub Copilot and Claude.  
They are used mainly as advanced autocomplete and code-assistance tools to assist with tests, debugging, format research and documentation.  
All AI generated content is reviewed, tested and approved by developers before actually getting implemented.

# Binarius
Binarius is a tool for editing Black Box Need for Speed games binary files, powered by [Darius](https://github.com/nlgxzef/Darius "Darius") and [Endscript](https://github.com/nlgxzef/Endscript "Endscript").

Supported games: Need for Speed Underground, Underground 2, Most Wanted, Carbon, ProStreet and Undercover.

## Features
- UI to edit collection data of databases built using Nikki & Endscript libraries.
- Ability to use various commands, create and restore backups, import and export collections.
- Endscript support: special .end files that are imported to edit databases.
- Easy to use; simple API
- Built-in tools, such as:
  - NFS-Hasher
  - NFS-Raider
  - Swatch Picker
  - Texture Editor
  - String Editor
  - CarPart Editor
  - Career Editor
- User configuration settings that can be changed and applied any time

## Documentation
The [Endscript documentation](https://github.com/nlgxzef/Endscript/blob/master/DOCUMENTATION.md) lists every
endscript command with its format, examples and the version that added it. It also covers how Binarius reads
`version` lines, strings and INI files.

## Building Binarius

Binarius is built from several repositories. They are not linked as Git submodules, so clone each one yourself,
side by side in the same folder.

### Requirements
- Windows
- [.NET 6 SDK](https://dotnet.microsoft.com/download/dotnet/6.0)
- Visual Studio 2022 (optional; you can also build from the command line)

### 1. Clone the repositories

Clone all of them into the same parent folder, keeping their default folder names:

```
git clone https://github.com/nlgxzef/Binarius.git
git clone https://github.com/nlgxzef/Darius.git
git clone https://github.com/nlgxzef/Endscript.git
git clone https://github.com/nlgxzef/CoreExtensions.git
git clone https://github.com/nlgxzef/Footman.git
git clone https://github.com/nlgxzef/ILWrapper.git
```

The folder should then look like this:

```
<your folder>
├── Binarius
├── CoreExtensions
├── Darius
├── Endscript
├── Footman
└── ILWrapper
```

The projects find each other by these relative paths, so don't rename or move the folders.

### 2. Build

Open `Binarius\Binary.sln` in Visual Studio and build the **Release** configuration, or run this from the
`Binarius` folder:

```
dotnet build Binary.sln -c Release
```

The program is built to `Binarius\Binary\bin\Release\net6.0-windows\`.

Binarius is a .NET 6 application, built as 32-bit (x86) by default (the **Any CPU** platform). The **x64** platform
builds it as 64-bit, to `Binarius\Binary\bin\x64\Release\net6.0-windows\`; pick it in Visual Studio, or run:

```
dotnet build Binary.sln -c Release -p:Platform=x64
```

The x64 build needs 64-bit versions of `DevIL.dll` and `ILU.dll` in `ILWrapper\ILWrapper\x64Libs`; the ones next to
the ILWrapper project are 32-bit. Each build copies its own pair, and an x64 build without them warns.
`MakeRelease.bat` builds both and copies each into its own release folder (see the top of the file). Compression and
decompression of the games' blocks (JDLZ, HUFF, RFPK, COMP, RAWW) are done by Footman, which works in both.

### Updating

Pull every repository, not just Binarius, because a Binarius change often needs matching changes in the others:

```
git -C Binarius pull
git -C Darius pull
git -C Endscript pull
git -C CoreExtensions pull
git -C Footman pull
git -C ILWrapper pull
```

### Building only a library

Darius (`Nikki.sln`) and Endscript (`Endscript.sln`) can be built on their own too. They need the same folder layout:
Darius needs CoreExtensions and Footman next to it, and Endscript needs Darius, CoreExtensions and Footman.

## Linux (command line)

The Binarius editor is a Windows program, but its command line mode also runs natively on Linux as `Binarius.Cli`.
It loads a launcher, applies an endscript to it and saves the game files, the same as `Binarius.exe modder ...` on
Windows.

### Requirements
- [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0)
- The repositories from [Building Binarius](#1-clone-the-repositories) cloned side by side. ILWrapper is not needed.

### Build

```
./build-linux.sh
```

This publishes the program to `Binarius.Cli/bin/publish/`, with the `mainkeys` folder next to it.

### Usage

```
Binarius.Cli/bin/publish/Binarius.Cli modder <launcher.end> <script.end>
```

- The `Directory` of the launcher must be a Linux path (`/home/me/games/NFSMW`) or relative to the launcher. A
  Windows path like `C:\Games\NFSMW` does not work.
- Paths in launchers and endscripts can use `\` as on Windows, and letter case does not have to match: `GLOBAL\GLOBALB.LZC`
  finds `Global/GlobalB.lzc`.
- Exit codes:

  | Code | Meaning |
  |---|---|
  | 0 | Done. Warnings don't count as errors. |
  | 1 | Unexpected error, written to `MainLog.txt`. |
  | 2 | Wrong arguments. |
  | 3 | Commands failed, the endscript could not be read, or files could not be loaded or saved. The files are still saved, as on Windows, unless saving was what failed. |
  | 4 | Cancelled: the answer to a question (such as *Save to Desktop?*) was no. |

- Errors and warnings are printed to stderr, and the progress to stdout. The errors and warnings of endscript
  commands are also written to `EndError.log` like on Windows.
- `MainLog.txt` and `EndError.log` are written to the current folder. Settings such as safe saving keep the defaults
  of the Windows program, since there is no options window to change them.
