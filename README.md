# AotInjectUnified

This repository combines the Native AOT hook DLL and the C# hook loader into one project root.

## Layout

```text
AotInjectUnified/
  Directory.Build.props
  run.ps1
  src/
    HookNativeDll/
      HookNativeDll.csproj
      HookExports.cs
    HookLoader/
      HookLoader.csproj
      Program.cs
  artifact/
    .gitkeep
```

## Output directories

All build outputs are placed under `artifact/`:

```text
artifact/bin/HookLoader/<Configuration>/net10.0/HookLoader.exe
artifact/native/<Configuration>/HookNativeDll.dll
artifact/runtime/<Configuration>/HookNativeDll_<timestamp>.dll
artifact/obj/...
```

`run.ps1` publishes the Native AOT DLL, copies it to a timestamped runtime DLL, builds the loader, and starts the loader with the target PID.

The timestamped DLL path is intentional. If the target process has already loaded a previous DLL path, Windows may keep that module in the process until the target exits. A unique file name allows repeated test runs to load a fresh module path.

## Usage

Open PowerShell in this directory:

```powershell
.\run.ps1 <pid>
```

Example:

```powershell
.\run.ps1 8736
```

Default configuration is `Debug`. To build Release:

```powershell
.\run.ps1 8736 Release
```

## Requirements

- .NET SDK matching `net10.0`
- Visual Studio Build Tools with C++ desktop build tools
- x64 target process, because the Native AOT DLL is published as `win-x64`
