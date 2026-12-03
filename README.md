# Run Manager

A Windows app that shows every program set to start with Windows in one list, from every place Windows keeps them, and lets you switch them on or off, delete them safely or add new ones.

**Download:** https://github.com/mostakim99m/Run-Manager/releases

## Features

- **Everything in one list:**
  - Registry `Run` keys for this user and for all users (64-bit and 32-bit)
  - `RunOnce` keys
  - the Startup folder (yours and all users')
  - Task Scheduler tasks that run *at log on* or *at startup*
- **On/off switch:** uses the same setting as Task Manager's Startup tab, so both always agree, and nothing is deleted.
- **Safe delete:** every deleted item is backed up and can be put back from **↺ Deleted**.
- **Missing files:** entries whose program no longer exists are shown in red, good candidates to delete.
- **⋯ menu per item:** open the file location, show it in Registry Editor / the Startup folder / Task Scheduler, copy the command.
- **Add** a new startup program for yourself or for all users.
- Filter tabs (Registry, Startup folder, Scheduled tasks), search, program icons and publisher names.
- Windows' own tasks are hidden unless you tick **Windows tasks**.

## How to use

1. Download **RunManager-Setup-x.y.z.exe** from Releases and run it (no admin rights needed).
   It runs on the .NET Framework 4.8 that is built into Windows 10/11, so there is nothing else to install.
   Windows SmartScreen may warn because the app is not code-signed: **More info › Run anyway**.
2. Open Run Manager and flip the switch of anything you don't need at startup.
3. Items for *all users* (shown in orange) and some tasks need administrator rights. Run Manager offers to restart itself as administrator when needed, or click **🛡 Run as admin**.

**Portable:** unzip **RunManager-Portable-x.y.z.zip** anywhere, e.g. `E:\`, and run `E:\RunManager\RunManager.exe`. Backups of deleted items stay in `%APPDATA%\RunManager`.

## Building

- **On GitHub:** Actions › **Build Windows** › **Run workflow**. The Setup .exe and portable zip appear under the run's Artifacts and, with *Publish a Release* ticked, as a Release. Pushing a tag like `v1.0.1` does the same.
  The version comes from `<Version>` in `RunManager/RunManager.csproj`.
- **On your PC:** install the .NET SDK (`winget install Microsoft.DotNet.SDK.8`) and double-click `build.bat`. It runs the core tests and builds `dist\RunManager\RunManager.exe`.

Built with C# / .NET Framework 4.8 (WinForms).

## Privacy

- Run Manager only reads and changes Windows' own startup settings on your PC. No internet, no account.

## বাংলায় সংক্ষেপে

Windows চালু হলে যত প্রোগ্রাম নিজে থেকে চালু হয় (Registry, Startup ফোল্ডার, Task Scheduler), সব এক তালিকায় দেখায়। সুইচ দিয়ে চালু/বন্ধ করা যায়, মুছলে backup থাকে আর **↺ Deleted** থেকে ফেরানো যায়। Releases থেকে Setup .exe বা পোর্টেবল zip নামান।

---

Made by **Mostakim Alam**
