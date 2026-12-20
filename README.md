<p align="center">
  <img src="icon.png" width="112" alt="DiskPilot icon">
</p>

<h1 align="center">DiskPilot: portable disk cleaner and disk space analyzer for Windows and Linux</h1>

<p align="center">
  Find out what is taking up space on your C drive, clean junk files, find duplicate files<br>
  and move large caches to another drive. Runs on Windows 10 and 11 and on Linux without installation.
</p>

<p align="center">
  <b>English</b> · <a href="README.fa.md">فارسی</a> · <a href="README.es.md">Español</a> · <a href="README.tr.md">Türkçe</a>
</p>

---

## Download and run, no installation needed

DiskPilot is a single `.exe` file of less than 1 MB.

1. Download `DiskPilot.exe` from the [Releases page](https://github.com/rezakm/diskpilot/releases).
2. Double-click it.

You can keep it in any folder or on a USB stick. To remove it, delete the file (see [What it stores](#what-it-stores-on-your-computer)).

**Windows requirements:** 64-bit Windows 11, or 64-bit Windows 10 version 1903 or later. These versions already include .NET Framework 4.8, the only thing DiskPilot needs.

> **Windows SmartScreen:** the file is not digitally signed yet, so Windows may show "Windows protected your PC" the first time. Download it only from this repository. Then choose **More info → Run anyway**, or build it yourself from the source code.

If you prefer a normal installation, use `DiskPilot-Setup.exe`. It installs for the current user without administrator rights, and adds Start menu and desktop shortcuts and an uninstaller.

## Linux (Ubuntu and other desktops), beta

> The Linux edition is new and still a beta. It has been tested on Ubuntu 24.04, but not yet on many desktops. Look for the release marked *Pre-release*, and please [report problems](https://github.com/rezakm/diskpilot/issues).

The Linux edition has the same pages and languages, made for Ubuntu Desktop and other 64-bit Intel/AMD distributions with GNOME, KDE or another desktop. .NET is included, so there is nothing else to install.

- **Portable:** download `DiskPilot-x86_64.AppImage` from the [Releases page](https://github.com/rezakm/diskpilot/releases), allow it to run, and start it:

  ```bash
  chmod +x DiskPilot-x86_64.AppImage
  ./DiskPilot-x86_64.AppImage
  ```

- **Ubuntu, Debian, Mint:** install the `.deb` file with `sudo apt install ./diskpilot_*_amd64.deb`.

What is different on Linux:

- Cleanup knows APT or DNF packages, systemd journals, old logs, Snap revisions, Flatpak caches and the trash.
- DiskPilot runs as a normal user. For system files, the system itself asks for your password.
- Caches of programs that are open are left alone.
- Moving a folder leaves a symbolic link, and the target drive must use a Linux file system such as ext4 or Btrfs.
- Windows-only tools, such as rebuilding the search index, are not included.

## Features

| Page | What you can do there |
|---|---|
| **Dashboard** | See drives, memory and processor at a glance, plus disk health: temperature, power-on hours and remaining SSD life |
| **Space analysis** | Scan a whole drive quickly, browse the largest folders and files, see them as a treemap, and find what has grown recently |
| **Cleanup** | Remove temporary files, Windows Update leftovers, crash dumps, and browser, app and developer-tool caches. Every item is marked *Safe* or *Caution* |
| **Duplicate files** | Find files with identical content and send the extra copies to the Recycle Bin |
| **Project cleanup** | Find folders that can be recreated (`node_modules`, `.venv`, `bin`/`obj`, `target`, `build`…) in projects you have not touched for a while; show Docker usage and compact WSL/Docker virtual disks |
| **Move to another drive** | Move caches and SDKs (npm, pip, uv, Gradle, NuGet, Android SDK, LM Studio models…) to another drive. A junction stays at the old path, so programs keep working, and you can move everything back |
| **Performance** | Turn startup programs on or off, free up memory, change the power plan, and run Windows maintenance tools |
| **Installed programs** | See programs by their real size on disk and start their own uninstallers |
| **Settings and log** | Choose a dark or light theme, schedule automatic cleanup, send cleaned files to the Recycle Bin, and review a log of what the app has done |

An optional tray icon can warn you when a drive is running low, when free space drops suddenly, or when junk files pile up.

**Languages:** English, Persian, Spanish and Turkish are built in. You can [add another one](#add-a-language) without rebuilding the app.

## Safety

- Nothing is cleaned until you select it and start the cleanup. Automatic cleanup is off by default and only touches *Safe* items.
- Cleanup never follows junctions or symbolic links, and it skips files that are in use.
- **Cleaned files are deleted permanently by default.** Turn on *Reversible deletion* in Settings to send them to the Recycle Bin instead.
- A folder is not moved while a program is using it. If the copy fails, the original folder is put back.
- Turning off a startup program uses the same mechanism as Task Manager. Nothing is deleted.
- DiskPilot starts without administrator rights. A few items, such as Windows temporary files and TRIM, need them; use the **Run as administrator** button for those.

Some maintenance tools change Windows itself, for example turning off hibernation or limiting restore point storage. Read the description before you run one, and keep a backup of important files.

## Privacy

DiskPilot has no ads, no account and no telemetry. It connects to the internet itself only when you press **Check for a new version**, which asks GitHub for the latest release number.

## What it stores on your computer

- Settings: `HKEY_CURRENT_USER\Software\DiskPilot`
- Scan history and logs: `%LOCALAPPDATA%\DiskPilot`

If you turned on automatic cleanup or start with Windows, turn them off before you delete the app.

## Common questions

### How do I see what is taking up space on my C drive?

Open **Space analysis**, pick the drive and press **Start scan**. DiskPilot lists the largest folders and files and shows them as a treemap. After a second scan you can also see which folders have grown.

### How do I free up disk space on Windows?

Start with the *Safe* items in **Cleanup**, then check **Duplicate files** and **Installed programs**. If you write software, **Project cleanup** often frees the most space.

### Can I move the npm, pip, Gradle or NuGet cache to another drive?

Yes. Open **Move to another drive**, choose the target drive and press **Move**. The target must be an NTFS drive. Your tools keep working because the old path points to the new location.

### How do I shrink a WSL or Docker virtual disk (VHDX)?

These files do not shrink when you delete data inside them. Run DiskPilot as administrator, open **Project cleanup** and press **Compact**. WSL and Docker Desktop are shut down during the process.

## Build from source

You need Windows and the [.NET SDK](https://dotnet.microsoft.com/download) 6 or later.

```powershell
git clone https://github.com/rezakm/diskpilot.git
cd diskpilot
powershell -ExecutionPolicy Bypass -File .\tools\build.ps1
```

The script creates `dist\DiskPilot.exe` (the portable app) and `dist\DiskPilot-Setup.exe` (the installer).

| Path | Contents |
|---|---|
| `Core/` | Scanning, cleanup, moving folders, duplicates, disk health, scheduling and other logic |
| `Pages/` | The WPF pages |
| `setup/` | The per-user installer |
| `tools/` | Build, signing, icon and translation scripts |
| `linux/` | The Linux edition (.NET 10 and Avalonia) with its own `build.sh` and tests |

To build the Linux packages on Linux, with the .NET SDK 10 and [appimagetool](https://github.com/AppImage/appimagetool/releases):

```bash
cd linux
APPIMAGETOOL=/path/to/appimagetool-x86_64.AppImage ./build.sh
```

## Add a language

1. In **About & feedback**, choose **Create a template file to translate into another language**. This creates `lang\template.txt` next to the app.
2. Copy it and name the copy after the language code, for example `de.txt`.
3. Set `@name` and `@rtl`, and translate the lines that start with `<`.
4. Restart DiskPilot. Anything you have not translated is shown in English.

To build a translation into the app, add it to `tools/strings/` in the same line order as `fa.txt`, run `tools/make-strings.ps1`, and register the language in `Core/Loc.cs`.

## Contributing

Bug reports, ideas and translations are welcome in [Issues](https://github.com/rezakm/diskpilot/issues). Contributions are accepted under the license below.

## License

Copyright (c) 2026 Reza Kane

DiskPilot is free and open-source software under the [GNU General Public License v3.0](LICENSE). You may use, study, change and share it. If you distribute DiskPilot or a modified version, you must keep the copyright and license notices, provide the source code, and use the same license.

The software comes without any warranty.
