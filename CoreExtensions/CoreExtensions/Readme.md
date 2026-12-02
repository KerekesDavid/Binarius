![](https://cdn.discordapp.com/attachments/696160463192326154/699775812416831518/Extensions.png)


# CoreExtensionsAPI
C# class library of useful extensions for System classes.


## Features
- Very easy to use; simple API
- Provides extensions for the following namespaces:
  - System
  - System.IO
  - System.Text
  - System.Reflection
  - System.Collections
  - System.Collections.Generic
  - System.Runtime.InteropServices
- Has XML documentation and method descriptions.
- `PathX` makes Windows paths work on other systems: backslashes become directory separators, and files and
  folders are found even when their letter case doesn't match (`GLOBAL\GLOBALB.LZC` finds `Global/GlobalB.lzc`).
  On Windows it does nothing beyond `Path.Combine`.
- Builds as 32-bit (x86) by default on Windows only, so 64-bit programs on Linux can load it.

## Motivation
- Desire to learn and advance in programming
- Need in a library that has extensions that can be used in any projects
- Lack of several classes and methods that are necessary in most circumstances.
