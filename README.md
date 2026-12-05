# 🎮 ModKit

[![License: MIT](https://img.shields.io/badge/License-MIT-yellow.svg)](LICENSE)
[![.NET 8.0](https://img.shields.io/badge/.NET-8.0-blue)](https://dotnet.microsoft.com/download/dotnet/8.0)
[![Build Status](https://img.shields.io/badge/build-passing-brightgreen)](https://github.com/your-org/modkit/actions)

> Open Source Game Mod Manager — Simple, free, and local-first game mod management for Windows.

## 🌟 Overview

ModKit is a modern, open-source game mod manager built with [.NET 8 WPF](https://dotnet.microsoft.com/download/dotnet/8.0). Manage your mods cleanly with staging, smart deployment, conflict resolution, and automatic backups — all while keeping full control over your game files.

> **No internet required.** Mods are installed locally from `.zip` archives you provide. ModKit never uploads anything to the cloud.

---

## ✨ Features (v0.5.4)

### Core System
- ✅ Smart game detection via folder + `.exe` scanning with characteristic file analysis
- ✅ Staging area — mods open into `<game_folder>/.modkit/staging/<mod>/`, the original game is untouched until you deploy
- ✅ Deploy/Purge flow — hardlink when possible (zero space cost on same drive), fallback to copy. Undo at any step, no permanent changes.
- ✅ Priority & conflict resolution — mods sorted by priority number; conflicts are visible and solved from a single UI window

### Smart Placement Engine
- ✅ **Wrapper stripping** (`MyMod-1.2/Data/...` → `Data/...`)
- ✅ **Missing parent folder resolution** (`Meshes/...` → `Data/Meshes/...`)
- ✅ **Extension-based routing** (`.esp` → `Data`, `.dll` → `Data/SKSE/Plugins`)
- ✅ Auto-skip for `readme*`, `screenshots*`, and other common mod manager artifacts
- ✅ Confidence score shown for every decision

### Mod Scanner & Profiles
- ✅ **Preinstalled mods detection** — finds already-installed mods inside your game folder, including Vortex deployments (`vortex.deployment.json`)
- ✅ **Game profiles** in `src/ModKit/profiles/*.json` — each profile defines how to detect and install a specific game
- ✅ **Install plans preview** — see exactly where every file will go before you confirm

### User-Friendly UI
- ✅ Dark-themed WPF desktop app with drag-and-drop mod installation
- ✅ Game detection with manual override if needed
- ✅ Conflict resolution window showing all overlapping files and priority adjustments
- ✅ Settings for hardlink mode, auto-scan folders, profile management

---

## 🚀 Quick Start (Developer Build)

1. **Build:** Double-click `publish.bat` (requires [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0)).  
   It produces `publish/modkit.exe`.

2. **Launch:** Run `modkit.exe`, or build from source with:
   ```bash
   dotnet run --project src\ModKit\ModKit.csproj
   ```

3. **Install mods** via the WPF GUI — drag `.zip` files into the app, deploy to your game folder, and play!

---

## 🛠️ How It Works

### Staging + Deploy/Purge Flow

```
1. You drop a mod.zip into ModKit
   ↓
2. ModKit extracts it → .modkit/staging/<game>/<mod>/
   (your game folder is completely untouched at this step)
   ↓
3. Smart placement engine analyzes the zip structure + your profile rules:
     • Strips wrapper folders (e.g. MyMod-1.2/)
     • Fills missing parent directories from known paths
     • Routes files by extension (.esp → Data, .dll → SKSE/Plugins)
   ↓
4. You review the install plan in the UI — see where each file goes
   ↓
5. You click "Deploy" → hardlink (if same drive & desired) or copy into game folder
   ↓
6. Conflicts are shown; you adjust priorities and re-deploy if needed
   ↓
7. When done, "Purge" removes deployed files from the game folder
     (and optionally restores originals from .modkit/originals/)
```

### Priority & Conflict Resolution

- Each mod is assigned a priority number — **larger numbers win** on conflicts.
- The UI shows all conflicting files side-by-side with their source mods and priorities.
- Adjust priorities or exclude specific files, then re-deploy to apply the new order.

---

## 📁 Game Profile Example

Add a JSON profile in `src/ModKit/profiles/`:

```json
{
  "name": "Skyrim Special Edition",
  "exe": ["SkyrimSE.exe"],
  "files": [
    "Data/update.esm",
    "Data/DLC1.esm"
  ],
  "rootOffset": ".",
  "modFolder": "Data",
  "note": "Requires Creation Club to be removed first",
  "rules": [
    { "ext": [".esp", ".esm"], "target": "Data" },
    { "ext": [".dll"], "target": "Data/SKSE/Plugins" },
    { "ext": [".nif", "*.meta.nif", "*.dds"], "target": "Data/Meshes" }
  ]
}
```

> **Note:** `files` in the profile defines where ModKit looks for your game — these are not mod files themselves, but indicators of where to search.

---

## 📁 Project Structure

```
ModKit-WPF-v0_5_4/
├── src/ModKit/
│   ├── Core/          # Game detection, profile loading, staging engine
│   ├── Styles/        # WPF XAML styles and themes
│   ├── profiles/      # Game-specific JSON profiles
│   └── ModKit.csproj  # Project file
├── installer/         # Inno Setup project for distribution builds
├── publish.bat        # Build script → produces publish/modkit.exe
├── CHANGELOG.md       # Version history
└── LICENSE            # MIT License
```

---

## 🧠 Design & Architecture

ModKit follows a **staging-based mod manager** architecture similar to tools like Vortex and Mod Organizer 2:

- **Staging** — mods are extracted into an isolated folder tree mirroring the game's expected layout. No files touch your actual game until you explicitly deploy.
- **Smart placement** — the engine inspects zip structure against known file paths, stripping wrappers and resolving missing parents automatically.
- **Deploy/Purge** — hardlinks (same-drive, zero space) or copies are written to the game folder. Purge reverses this cleanly.
- **Conflict resolution** — priorities control which mod wins when two mods want the same file; the UI makes this explicit and adjustable.

> This is a **homegrown C# WPF implementation**, not a fork of existing managers. Profiles are our own JSON format, and the logic is ours from scratch.

---

## 🖥️ Screenshot Gallery

### Main Window
<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/modkit-main-window-dark.png">
  <source media="(prefers-color-scheme: light)" srcset="docs/modkit-main-window-light.png">
  <img alt="ModKit main window showing the game selection, mod list, and install plan preview. Dark theme with a modern WPF UI layout." width="800" />
</picture>

### Staging & Deploy Flow Diagram
<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/staging-deploy-flow-dark.png">
  <source media="(prefers-color-scheme: light)" srcset="docs/staging-deploy-flow-light.png">
  <img alt="Diagram showing the full mod installation pipeline from zip drop into staging, through smart placement analysis, to deployment with hardlink/copy options and conflict resolution." width="800" />
</picture>

### Usage Flow (User Journey)
<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/usage-flow-dark.png">
  <source media="(prefers-color-scheme: light)" srcset="docs/usage-flow-light.png">
  <img alt="Step-by-step user journey from game detection through mod installation, priority adjustment, and deployment. Includes icons for each step." width="800" />
</picture>

---

## 🛠️ Build & Development

### Requirements

- [.NET 8.0 SDK](https://dotnet.microsoft.com/download/dotnet/8.0)
- Windows (WPF target)

### Building from Source

```bash
# Windows PowerShell
publish.bat

# Or manually:
dotnet build src\ModKit\ModKit.csproj -c Release
dotnet run --project src\ModKit\ModKit.csproj
```

### Adding a New Game Profile

1. Create a JSON file in `src/ModKit/profiles/`:

   ```json
   {
     "name": "YourGame",
     "exe": ["yourgame.exe"],
     "files": ["Data/main.esm"],
     "rootOffset": ".",
     "modFolder": "Mods"
   }
   ```

2. Add extension-based rules:

   ```json
   "rules": [
     { "ext": [".esp", ".esm"], "target": "Data" },
     { "ext": [".dll"], "target": "Data/SKSE/Plugins" }
   ]
   ```

3. Restart the app to pick up new profiles automatically.

---

## 🎯 Planned Roadmap

- [x] Staging + deploy/purge, priority & conflict resolution
- [x] Smart placement with wrapper stripping and extension routing
- [x] Preinstalled mods detection (Vortex manifests)
- [ ] `modkit scan` CLI — auto-detect installed games from Steam libraries
- [ ] Import/Revert — detect externally modified files in the game folder and offer to import them as a new mod or revert them back
- [ ] Populated profile library (community-sourced, unverified by default)
- [ ] Option-based mod support (`--select`) and FOMOD parsing
- [ ] Drag-and-drop UI improvements
- [ ] Mod store website with accounts, uploads, and community browsing

---

## 📄 License

**MIT License.** See [LICENSE](LICENSE).

ModKit is free software: you can redistribute it and/or modify it under the terms of the MIT License.