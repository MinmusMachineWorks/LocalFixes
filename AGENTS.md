# AGENTS.md

Instructions for AI coding agents (and humans) working in this repo.

## What this project is

**LocalFixes** is the owner's personal fixes and settings for their KSP 1.12 mod set, packaged so the install can be rebuilt from CKAN:
- `GameData/zz_LocalFixes/`: Module Manager patches (one file per mod or fix, `:LAST[zz_LocalFixes]` or `:FINAL`, `NEEDS[...]` on the mod they patch) and `LocalFixes.dll`;
- `modpack/`: the `LocalFixes-Modpack` metapackage, generated from the play install's CKAN registry.

Read `README.md` first: every patch, the plugin, the modpack and the manual steps.

## Rule #1: keep the docs in sync with the code

**Every change that alters behavior, scope, build, or the mod set must update the docs in the same change.**

| If you… | Update… |
|---|---|
| Add, change or remove a patch | Its header comment (what and why), and the README patches table |
| Change the plugin | The class comment, and the README plugin section |
| Change the mod set in the play install | Regenerate `modpack/` with `tools/modpack.py`, and publish it to KSP-Mods-CKAN (README, "The modpack") |
| Find a step CKAN can't do (a hand-installed mod, an install filter, a per-save setting) | README "Manual steps" |
| Change the build, dependencies, CI, or install layout | README "Building", `ckan/metadata.json`, and "Build" below |

**Also:**
- Comments describe the code as it is, not its history ("was", "used to", "now").
- If you find docs that are already wrong, fix them or flag them.
- **Licensing isn't a constraint.** These are for the owner's own use.
- Patches are edited here and reach the install through a release and CKAN, not by copying into the install.
- Stock's decompiled `Assembly-CSharp` stays local and is never committed.
- The repo is public: no personal names, hosts or paths in committed files (the ssh host is a `tools/modpack.py` argument).

## Repo layout

```
GameData/zz_LocalFixes/       packaging root (Plugins/ and LocalFixes.version are build outputs, gitignored)
  *.cfg                       Module Manager patches, one per mod or fix
src/LocalFixes/               LocalFixes.dll
  RestoreMasterVolume.cs      main menu: re-applies the master volume EVE's audio reset loses
  MechJebPolicy.cs            MechJeb off on crewed vessels, and hides the MechJeb windows in LOCALFIXES_MECHJEB
  ToolbarWrap.cs              Harmony: stock-launcher buttons listed in LOCALFIXES_TOOLBAR_WRAP, moved under ToolbarController
  ScansatDegreeSign.cs        Harmony: puts back the degree signs SCANsat 21.1 compiled as U+FFFD
  DistantObjectNamesUnderWindows.cs  Harmony: no Distant Object flare names while the mouse is over a window
  ShipManifestResize.cs       Harmony: Ship Manifest's windows resize only while the left button drags their handle
  ReturnMilestoneCrew.cs      Harmony: return milestones count as crewed only when the crewed vessel made the trip
  ReStrategiaBodyLists.cs     Harmony: ReStrategia's body requirements list their bodies once instead of re-walking the system per lookup
modpack/                      generated metapackages for KSP-Mods-CKAN (LocalFixes-Modpack, local placeholders)
tools/modpack.py              writes modpack/ from an install's CKAN/registry.json
ckan/metadata.json            CKAN metadata template for the shared release workflow
```

## Build

- **Build:** `dotnet build LocalFixes.sln -c Release`. It fills `GameData/zz_LocalFixes/Plugins/` and `LocalFixes.version` only; nothing is copied into KSP.
- **Machine paths:** `KSPBT_GameRoot` and `KSPBT_ManagedPath` go in the gitignored `Directory.Build.props.user`. The game root needs ToolbarControl (CKAN `ToolbarController`) and Harmony (`GameData/000_Harmony`, CKAN `Harmony2`).
- **CI:** `.github/workflows/release.yml` installs ToolbarController and Harmony2 through CKAN, builds the solution and hands `GameData/` to `MinmusMachineWorks/KSP-Mods-CKAN`'s `release-mod.yml`. A `v*.*.*` tag publishes a release. MinVer derives the version from the tag. CI uses .NET 8, so the solution stays a classic `.sln`.
