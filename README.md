# BAT&HTA2EXE

Turn batch scripts and HTA apps into clean, standalone Windows executables.

BAT&HTA2EXE is a small desktop tool that embeds a `.bat`, `.cmd`, `.hta`, `.html`, or `.htm` file into a native `.exe`. It runs entirely on your PC, needs no installer or account, and produces a single executable you can copy anywhere.

![BAT&HTA2EXE app](docs/app.png)

## Highlights

- **Batch to EXE** — package `.bat` and `.cmd` scripts, with optional console output and administrator elevation.
- **HTA to EXE** — package HTA apps with a frameless window: no title bar, no border, no system menu.
- **One small executable** — the source is embedded in a tiny C# launcher; no extra files to ship.
- **Custom icon and metadata** — set the output name, icon, publisher, product name, and version.
- **Recent builds** — keep a local history of your last 24 executables.
- **Drag and drop** — drop a supported file on the window, pass it as a command-line argument, or browse for it.
- **Private by design** — everything is compiled locally. No uploads, accounts, telemetry, or cloud.
- **Lightweight UI** — a modern, simple interface built with WebView2.
- **Dark and light themes** — switch whenever you like.

## Frameless HTA output

Converted HTAs open with only your HTML visible. The launcher removes the caption, border, resize frame, minimize/maximize buttons, and system menu, and it places the HTA application tag where `mshta` honours it.

![Frameless HTA output](docs/hta.png)

Frameless output is enabled by default for HTA sources and can be turned off in the options panel.

## Requirements

**To run BAT&HTA2EXE**

- Windows 10 or Windows 11 (64-bit)
- [Microsoft Edge WebView2 Runtime](https://developer.microsoft.com/microsoft-edge/webview2/) — already present on Windows 11 and most up-to-date Windows 10 systems
- .NET Framework 4.x — included with Windows 10 and 11

**To run generated executables**

- .NET Framework 4.x — included with Windows 10 and 11
- Batch output uses the built-in `cmd.exe`
- HTA output uses the built-in `mshta.exe` and the installed Internet Explorer/Trident engine
- No separate runtime, installer, or dependency bundle is required

## Download

Grab the latest executable from the [Releases](https://github.com/arvinokavindrasubagus-svg/BAT-HTA2EXE/releases) page, or use the copy in [`dist/BAT&HTA2EXE.exe`](dist/BAT&HTA2EXE.exe).

The download is a portable executable. Run it directly; there is nothing to install.

## Usage

1. Open BAT&HTA2EXE.
2. Choose **Batch script** or **HTA app**.
3. Drop your source file anywhere on the window, click the drop zone, or drag a file onto the app icon. You can also press `Ctrl` + `O`. The picker lists every supported source type and switches to the matching tab automatically.
4. Pick an output name and destination folder.
5. Optionally choose an icon and adjust metadata.
6. Click **Build executable** or press `Ctrl` + `Enter`.
7. When the build finishes, use **Open folder** or **Run** to check the result.

You can also launch the app with a source file:

```powershell
.\BAT&HTA2EXE.exe .\hello.bat
```

### Options

| Option | Applies to | Description |
| --- | --- | --- |
| Output name | All | Name of the generated `.exe`. |
| Destination | All | Folder where the executable is written. Defaults to the source folder. |
| Icon | All | Optional `.ico` file for the generated executable. |
| Run as administrator | All | Adds a `requireAdministrator` manifest so Windows asks for elevation at launch. |
| Show console window | Batch | Keeps the command window visible while the script runs. |
| Frameless window | HTA | Removes the title bar, borders, and system menu from the HTA window. |
| Publisher | All | Company name written into the executable metadata. |
| Product name | All | Product name written into the executable metadata. |
| Version | All | File and assembly version, for example `1.2.0.0`. |

### Keyboard shortcuts

| Shortcut | Action |
| --- | --- |
| `Ctrl` + `O` | Choose a source file |
| `Ctrl` + `Enter` | Build the executable |
| `1` / `2` / `3` | Switch between Convert, Recent, and About |

## How it works

1. **Read the source.** The selected file is read and embedded into a generated C# launcher.
2. **Prepare HTA content.** For HTA builds, the window chrome is stripped and a compatible document mode is selected. VBScript-based HTAs use `IE=10`; JavaScript-only HTAs use the newest available engine.
3. **Compile locally.** The Windows C# compiler (`csc.exe`) turns the launcher into a single executable. Nothing leaves your machine.
4. **Run and clean up.** At launch, the executable writes its embedded payload next to itself (or to the temp folder if that is not writable), runs it, and deletes it when the app exits.

Batch executables forward command-line arguments to the script and use the executable's folder as the working directory. HTA executables launch `mshta.exe` with the embedded HTA and use the executable's folder as the working directory.

## Tips and limitations

- **Keep HTAs self-contained.** Inline images, styles, and scripts, or ship external assets next to the executable. The generated exe embeds only the HTA file itself.
- **SmartScreen may warn.** Locally compiled executables are unsigned, so Windows may show a SmartScreen prompt. That is normal for unsigned binaries. Code-sign the output if you distribute it widely.
- **The payload is embedded, not encrypted.** Treat the generated executable as a convenient package, not as copy protection.
- **Internet Explorer engine.** HTA output depends on the Trident engine that ships with Windows. Modern Chromium-only web features will not work inside an HTA.
- **Batch antivirus false positives.** Some security tools flag self-extracting launchers. The generated launcher only writes and starts the script you supplied.

## Build from source

Clone the repository and run the build script:

```powershell
git clone https://github.com/arvinokavindrasubagus-svg/BAT-HTA2EXE.git
cd BAT-HTA2EXE
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\build.ps1
```

The executable is written to `dist\BAT&HTA2EXE.exe`. The script also copies `LICENSE` to `dist\LICENSE.txt`.

Build requirements:

- Windows 10 or Windows 11
- .NET Framework 4.x with `csc.exe`
- PowerShell 5.1 or later
- Internet access on the first build to download the WebView2 SDK into `.build\`

Useful commands:

```powershell
npm run build          # release build
npm run build:debug    # debug build with full symbols
npm run icon           # regenerate assets\app.ico and assets\script.ico
npm run start          # run the built executable
```

## Project structure

```text
BAT&HTA2EXE/
├─ assets/             App and generated-script icons
├─ dist/               Built executable and shipped license
├─ docs/               Screenshots used in this README
├─ scripts/
│  ├─ build.ps1        Main build: metadata, compiler, resources
│  └─ make-icon.ps1    Icon generator
├─ src/
│  ├─ Program.cs       Startup, embedded resource extraction
│  ├─ MainForm.cs      Window shell, WebView2 host, native commands
│  ├─ Converter.cs     Batch/HTA packaging and frameless chrome removal
│  ├─ BuildInfo.cs     Generated build metadata
│  ├─ AssemblyInfo.cs  Generated assembly metadata
│  └─ app.manifest     DPI awareness and execution level
├─ tests/              Sample batch and HTA inputs
├─ tools/              Helper utilities for building and screenshots
├─ ui/                 App interface (HTML, CSS, JavaScript)
├─ LICENSE
├─ package.json
└─ README.md
```

## License

MIT License. Copyright (c) 2026 Arvino Kavindra Subagus.

See [LICENSE](LICENSE) for the full text.

## Author

**Arvino Kavindra Subagus**

- GitHub: [@arvinokavindrasubagus-svg](https://github.com/arvinokavindrasubagus-svg)
- Repository: [BAT-HTA2EXE](https://github.com/arvinokavindrasubagus-svg/BAT-HTA2EXE)

---

Made for Windows. Built with .NET Framework and WebView2.
