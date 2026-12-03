# Run Manager

Every program that starts with Windows, in one list — from the registry, the Startup folders and Task Scheduler.

<p align="center"><img src="docs/screenshot.png" alt="Run Manager" width="760"></p>

## Features

- Enable or disable items using the same setting as Task Manager.
- Safe delete with backup and one-click restore.
- Highlights entries whose program no longer exists.
- Open the file location, the registry key or Task Scheduler; copy the command.
- Add new startup items for the current user or all users.

## Download

Get the latest version from **[Releases](https://github.com/mostakim99m/Run-Manager/releases/latest)**:

| File | Description |
|---|---|
| `RunManager-Setup-x.y.z.exe` | Installer — per-user, no admin rights needed |
| `RunManager-Portable-x.y.z.zip` | Portable — unzip anywhere and run `RunManager.exe` |

Requires Windows 10 or 11 (uses the built-in .NET Framework 4.8). Settings are stored in `%APPDATA%\RunManager`.

> Windows SmartScreen may warn on first run because the app is not code-signed: choose **More info › Run anyway**.

## Getting started

1. Start Run Manager and switch off what you do not need at startup.
2. Items for all users (orange) need administrator rights — use **Run as admin** when prompted.

## Building

Run **Actions › Build Windows › Run workflow** to build the installer and portable zip and publish a release (version from `RunManager/RunManager.csproj`). To build locally, install the .NET SDK and run `build.bat`.

You can also upload a `.zip` of the updated source to the repo root (**Add file › Upload files**): it is unpacked into the repo, built and released automatically. Bump the version first.

---

Developed by **Mostakim Alam**
