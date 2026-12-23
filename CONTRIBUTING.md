# Contributing to MonitorSnap

Thanks for taking the time to contribute!

## Prerequisites

- Windows 10 or Windows 11
- [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0) (or newer with roll-forward)

## Development Workflow

```powershell
dotnet build MonitorSnap.sln -c Release
dotnet test MonitorSnap.sln -c Release
```

Please keep builds warning-free (`0 Warnings, 0 Errors`) and add unit tests in `tests/MonitorSnap.Tests` for any geometry, hotkey parsing, or config changes.

## Pull Request Checklist

- Keep changes focused and minimal; avoid heavy third-party UI dependencies.
- Verify `dotnet test MonitorSnap.sln -c Release` passes locally.
- Describe the problem solved, the monitors/DPI setup you tested on, and any UI screenshots if applicable.
