# Nightflow Build System

Build scripts for the browser version (WebGL 2), Windows standalone builds and installers.

## Versioning

The game version is defined in the `VERSION` file at the project root. This single source of truth is used by:
- Build scripts (build.ps1)
- Installer (installer.iss)
- GitHub Actions CI/CD

## Prerequisites

- **Unity 2023 LTS** (or compatible version with DOTS 1.0+ and Entities package)
- **Windows 10/11 (64-bit)**
- **PowerShell 5.0+** (included with Windows 10/11)
- **Inno Setup 6** (optional, for creating installer)

### Required Unity Packages
- Entities 1.0+
- Unity.Burst
- Unity.Collections
- Unity.Mathematics
- URP (Universal Render Pipeline)

### Installing Inno Setup

Download and install from: https://jrsoftware.org/isdl.php

## Quick Start

### Build Game Only

```batch
build.bat
```

### Build Game + Create Installer

```batch
build.bat --installer
```

Or using PowerShell directly:

```powershell
.\build.ps1 -CreateInstaller
```

## Build Options

### Using build.bat

| Option | Short | Description |
|--------|-------|-------------|
| `--installer` | `-i` | Create installer after build |
| `--clean` | `-c` | Clean previous build before building |
| `--unity <path>` | | Specify Unity editor path |

### Using build.ps1 (PowerShell)

```powershell
.\build.ps1 [-UnityPath <path>] [-BuildTarget <target>] [-Configuration <config>] [-CleanBuild] [-CreateInstaller]
```

| Parameter | Default | Description |
|-----------|---------|-------------|
| `-UnityPath` | Auto-detect | Path to Unity.exe |
| `-BuildTarget` | Win64 | Build target platform |
| `-Configuration` | Release | Build configuration |
| `-CleanBuild` | false | Clean previous build |
| `-CreateInstaller` | false | Create installer after build |

## Output

### Build Output

```
Build/
└── Windows/
    ├── Nightflow.exe        # Main executable
    ├── Nightflow_Data/      # Game data
    ├── *.dll                # Runtime libraries
    └── build.log            # Build log
```

### Installer Output

```
Installer/
└── Nightflow_Setup_<version>.exe
```

## Browser Build (WebGL 2)

Runs in current versions of Chrome, Edge, Firefox and Safari: on computers with a keyboard or a gamepad, on phones and tablets with buttons on the screen. The touch controls have been played on a real phone. Their present arrangement, with both arrows under one thumb, has so far only been tested with emulated phones in Chromium. If the game stutters on a phone, a lower *QUALITY* in its display settings helps.

**Prerequisites:** Unity 2022.3 LTS with the **WebGL Build Support** module and an activated licence. No Unity project is needed: the script generates one in `.webgl-project/` from `src/`, `build/webgl/Packages/manifest.json` and the page template in `build/webgl/WebGLTemplates/`, then creates the scene, configs and URP settings itself (`src/Editor/NightflowWebGLBuild.cs`).

Linux and macOS:

```bash
build/build-webgl.sh
```

Windows:

```powershell
.\build\build-webgl.ps1
```

| Option (`.sh`) | Option (`.ps1`) | Description |
|--------|--------|-------------|
| `--unity <path>` | `-UnityPath <path>` | Unity editor to use (or set `UNITY_PATH`) |
| `--output <folder>` | `-Output <folder>` | Output folder, default `dist/webgl` |
| `--development` | `-Development` | Uncompressed build with full error messages |
| `--test` | | Run the EditMode tests instead of building. Unity has no graphics device then and skips most of `ShaderTests`; the Test Runner in the editor runs them too |

The first build takes a long time because Unity imports the packages and compiles C# to WebAssembly. Later builds reuse `.webgl-project/Library`.

Browsers do not load the game from `file://`. To play a finished build on your own computer, serve the folder and open http://localhost:8080:

```bash
python3 -m http.server 8080 -d dist/webgl
```

Any static host works; no special response headers are needed. Saves and settings are stored in the browser, per site.

### What differs in the browser

- Escape leaves full screen, so **P** pauses. Backspace goes back in menus
- There is no Quit entry, no resolution, full-screen or V-Sync setting (the page has a full-screen button for the mouse, phones start in full screen where the browser allows it, and a browser always waits for the screen), and no steering-wheel force feedback
- Gamepads vibrate where the browser supports it (Chrome, Edge, Safari)
- Sound starts after the first click or key press, and stops while the tab is hidden

## Project Architecture

The build compiles a Unity DOTS project with the following structure:

| Directory | Contents |
|-----------|----------|
| `src/Components/` | 21 ECS component files (60+ types) |
| `src/Systems/` | 70+ ECS systems |
| `src/Tags/` | Entity tag components |
| `src/Buffers/` | Dynamic buffer elements |
| `src/Input/` | Input management and wheel support |
| `src/Rendering/` | Screen-space reflections and wireframe systems |
| `src/Audio/` | Mix, sound bank and the synthesizer for every sound (`Synth/`) |
| `src/Config/` | Game configuration |

Total: **195 C# source files**, plus tests and editor scripts

## Customizing the Installer

Edit `installer.iss` to customize. Note that custom icons and license files are not included in the repository by default — you need to create them.

### Adding a License Agreement

Create a `LICENSE.txt` in the project root, then add to `installer.iss`:

```iss
[Setup]
LicenseFile=..\LICENSE.txt
```

### Adding Custom Icon

Create an `.ico` file (e.g., at `Assets/Icons/game.ico`), then add to `installer.iss`:

```iss
[Setup]
SetupIconFile=..\Assets\Icons\game.ico
UninstallDisplayIcon={app}\{#MyAppExeName}
```

## Troubleshooting

### Unity Not Found

Specify Unity path explicitly:

```batch
build.bat --unity "C:\Program Files\Unity\Hub\Editor\2023.2.0f1\Editor\Unity.exe"
```

### Build Fails

1. Check `Build\Windows\build.log` for errors
2. Ensure all scenes are added to Build Settings in Unity
3. Verify Entities package is properly installed
4. Confirm URP is configured correctly

### Unity DOTS Issues

- **Burst compilation errors:** Ensure no managed types (strings, classes) are used in `[BurstCompile]` systems. Check for `ref` vs value type mismatches.
- **Entity query failures:** Verify components are registered and that `RequireForUpdate<T>()` is called in `OnCreate` for singleton dependencies.
- **NativeContainer leaks:** Check that all `EntityCommandBuffer` and `NativeList` allocations are disposed, preferably in try-finally blocks.

### Installer Fails

1. Ensure Inno Setup 6 is installed at default path
2. Verify build completed successfully first
3. Check that all files exist in `Build\Windows\`

## CI/CD with GitHub Actions

The project includes a GitHub Actions workflow (`.github/workflows/build.yml`) that:

1. **On every push/PR**: Builds the game and uploads artifacts
2. **On version tags**: Creates installer and GitHub Release

### Setting Up GitHub Actions

Add these secrets to your repository (Settings -> Secrets -> Actions):

| Secret | Description |
|--------|-------------|
| `UNITY_LICENSE` | Unity license file content |
| `UNITY_EMAIL` | Unity account email |
| `UNITY_PASSWORD` | Unity account password |

See [GameCI documentation](https://game.ci/docs/github/activation) for Unity license activation.

### Creating a Release

1. Update version in `VERSION` file:
   ```
   2.0.0
   ```

2. Commit the change:
   ```bash
   git add VERSION
   git commit -m "Bump version to 2.0.0"
   ```

3. Create and push a version tag:
   ```bash
   git tag v2.0.0
   git push origin main v2.0.0
   ```

4. GitHub Actions will automatically:
   - Build the game
   - Create the installer
   - Publish a GitHub Release with both files

### Manual Builds

For local CI-style builds:

```powershell
# Headless build for CI
powershell -ExecutionPolicy Bypass -File build.ps1 -CleanBuild -CreateInstaller
exit $LASTEXITCODE
```
