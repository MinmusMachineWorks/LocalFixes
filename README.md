# LocalFixes

My personal fixes and settings for my KSP 1.12 mod set, so the install can be rebuilt from CKAN:

- **LocalFixes** (CKAN `LocalFixes`): Module Manager patches and a small plugin, installed to
  `GameData/zz_LocalFixes`.
- **The modpack** (CKAN `LocalFixes-Modpack`): a metapackage that depends on every mod in the set,
  and on LocalFixes.

Both come from [MinmusMachineWorks/KSP-Mods-CKAN](https://github.com/MinmusMachineWorks/KSP-Mods-CKAN),
not the main CKAN index. What CKAN can't do is under [Manual steps](#manual-steps).

## Rebuilding the install

1. Install KSP 1.12.5 with both DLCs, and add it to CKAN as an instance.
2. In CKAN, add the KSP-Mods-CKAN repository:
   `ckan repo add MinmusMachineWorks https://github.com/MinmusMachineWorks/KSP-Mods-CKAN/archive/main.tar.gz`
   and MechJeb's dev-build repository (the set runs MechJeb's dev builds, `MechJeb2-dev`, for the new UI):
   `ckan repo add MechJeb2-dev https://github.com/MuMech/MechJeb2/releases/download/ckan-dev-repo/MechJeb2-dev-ckan-repo.tar.gz`
3. Let CKAN install DishNet's and LightLag's testing releases (they're `testing` until 1.0, and CKAN
   only offers `stable` ones by default), or the modpack won't resolve:
   `ckan stability set --instance <name> --mod DishNet testing`, and the same for `LightLag`.
   `MechJeb2-dev`'s builds carry no release status, so they need nothing.
4. Install `LocalFixes-Modpack`. With the CLI:
   `ckan install --instance <name> --headless --no-recommends LocalFixes-Modpack`
5. Do the [manual steps](#manual-steps).

## Patches (`GameData/zz_LocalFixes/`)

Each file's header comment says what it changes and why.

| File | What it does |
|---|---|
| `CTT_PartPlacements.cfg` | Community Tech Tree nodes for parts their mods' CTT patches miss: WOLF on advLogistics, the MKS Tundra processors and KonFabricator, PAL parts on offworldManufacturing, and the USI, MOARStationScience and SSPX experiments on the empty science nodes. |
| `EVE_CloudQuality.cfg` | Volumetric clouds quality: x9 temporal upscaling, no clouds in reflection probes, no map-view fade. |
| `MechJeb.cfg` | Settings for the plugin's MechJebPolicy (below): MechJeb off on crewed vessels, and the MechJeb windows to hide. |
| `MPE_BoulderTextures.cfg` | Adds the missing " [Diffuse]" to MPE's Minmus-style boulder textures. |
| `PBC_ContractPack_Off.cfg` | Turns off Probes Before Crew's contract pack, which pays twice for the same firsts as Career Evolution. PBC's lower milestone rewards stay. |
| `Parallax_Performance.cfg` | Parallax performance settings chosen in game. |
| `ReStrategia_PilotFocusTourism.cfg` | Sets Pilot Focus's contracts to stock surveys and all of Tourism Overhaul's. Tourism Overhaul's own patch leaves only its Hotels group. Does nothing once that patch is fixed. |
| `ReStrategia_StrategiaPass.cfg` | Registers the `Strategia` Module Manager pass ReStrategia 2.0.0 lacks, so `:NEEDS[Strategia]` patches (Tourism Overhaul's) apply. Delete it once a ReStrategia release adds it. |
| `Scatterer_Performance.cfg` | Scatterer trims for fps: godray steps, shadow resolution and distance, ocean extras. |
| `TUFX_BlackrackDefaults.cfg` | The Blackrack_TUFX profile in every scene. |
| `TextureReplacer_ClassSuits.cfg` | The ClassSuits block USI Kolonization Class Suits Redux lacks, so TextureReplacer gives suits out by class. |
| `ToolbarWrap.cfg` | The stock-launcher buttons ToolbarWrap (below) puts under ToolbarController, and the ones it leaves alone and why. |
| `USI_Exploration_PBCScience.cfg` | USI Exploration Pack experiments on the Probes Before Crew scale: 1/3 of USI's science values, and one result per body (not per biome) in high orbit. |

## Plugin (`src/LocalFixes/`, `LocalFixes.dll`)

- **RestoreMasterVolume:** Blackrack's EVE calls `AudioSettings.Reset` while the game loads (to raise
  the real-voice count), which loses the master volume, so the menu music ignores a master volume
  of 0. This re-applies `MASTER_VOLUME` at the main menu, unconditionally: `AudioListener.volume`
  still reads back the old value after the reset, so it can't tell whether the fix is needed.
- **ToolbarWrap:** many mods (the visuals mods, USI, FAR, Ship Manifest and others; the list
  is `ToolbarWrap.cfg`) put their buttons straight on the stock app launcher, so ToolbarController
  can't manage them. Each button listed in `LOCALFIXES_TOOLBAR_WRAP` (assembly, display name, icon
  path; for a mod with several buttons, the `type` that adds it or its on-click `callback`) is
  registered with ToolbarController. Then the mod's own button is hidden (`VisibleInScenes = NEVER`;
  nothing is destroyed) and a ToolbarControl stand-in calls the mod's click, hover and right-click
  callbacks and follows the hidden button's state. A Harmony postfix on `AddModApplication` catches
  buttons whenever they're added, including ones a mod re-adds on a vessel switch; buttons a mod
  keeps for the whole game (Final Frontier, FAR) get their scenes back on each scene change and
  are wrapped again in the next scene. Not wrapped:
  buttons whose menus are placed at the button (Kerbal Engineer, SCANsat's flight hover menu), and
  the few listed at the top of `ToolbarWrap.cfg`. A button that swaps its icon shows the config's
  one instead. Needs ToolbarController and Harmony.

- **MechJebPolicy** (settings in `MechJeb.cfg`, does nothing without MechJeb):
  - **Crew lockout:** MechJeb is off on any vessel that a non-tourist kerbal in a command part
    (crewed pod or cockpit) can fly, so it's a probe's computer only; adding a probe core to a
    crewed ship doesn't get around it. Tourists, and crew in cabins or labs, don't count. A Harmony
    prefix makes MechJeb's `GetMasterMechJeb` return null for that vessel, which is how MechJeb
    behaves when its parts are switched off from the part menu: no windows or menu, and an engaged
    autopilot stops steering until the crew leaves.
  - **Hidden windows:** each `hideWindow` MechJeb window is closed and left out of MechJeb's menu
    (`DisplayModule.Hidden` on MechJeb 2.15, as its career unlocks do; on 2.16's new UI, a postfix on
    `DisplayModule.ShowInMenu`), in flight and in the editor. The
    modules still load, so the autopilots that use them keep working. Kept: SmartASS, Maneuver
    Planner, Rendezvous and Docking autopilots, Landing, Ascent, Rover and waypoints, Settings, and on
    2.16 the window shortcuts. 2.16's Hoverslam window is hidden: LightLagMechJeb doesn't delay it yet.
  - Needs Harmony; MechJeb is reached by reflection, so LocalFixes loads without it.
- **ScansatDegreeSign:** SCANsat 21.1's sources store `°` as a Windows-1252 byte, so its DLL has
  U+FFFD (drawn as a box) wherever a degree sign belongs: the part tooltip's FOV and the maps'
  latitude and longitude. At startup, before parts are compiled, a Harmony transpiler swaps
  U+FFFD for `°` in the string literals of just the SCANsat methods that have one. On a SCANsat
  without the bug (the 22.x builds) nothing matches and nothing is patched. Needs Harmony.
- **DistantObjectNamesUnderWindows:** in flight, Distant Object shows the name of the flare
  under the mouse with an IMGUI label, which is drawn over every window, so pointing at a window
  over a distant body or vessel put its name on top. A Harmony prefix skips DOE's mouseover check
  while the mouse is over a uGUI object or an IMGUI window (rects recorded from `GUI.DoWindow` and
  `GUI.DoModalWindow`). The Alt + right-drag "all names" mode still works. Needs Harmony.
- **ShipManifestResize:** Ship Manifest's windows start resizing on a press of any mouse button
  over their corner handle and stop only on a `MouseUp` event; while resizing, all mouse movement
  resizes, so a camera drag (right button) could reshape the Transfer window. A Harmony prefix on
  `SMAddon.OnGUI` ends any resize (Ship Manifest's own `GuiUtils.ResetResize`) while the left
  button isn't held. Does nothing without Ship Manifest. Needs Harmony.
- **ReturnMilestoneCrew:** stock's "return from orbit / flyby / surface" milestones set their
  crewed flag for any crewed vessel landing on the home world, before checking that it made the
  trip, so a crewed suborbital hop followed by a probe back from orbit saves Kerbin's Return From
  Orbit as crewed. ReStrategia's Kerbin and Mun programs then lock, and Tourism Overhaul's tourist
  contracts open. A Harmony prefix and postfix on `CelestialBodyReturn.OnVesselSituationChange`
  put the flags back unless the vessel's trip log has the flyby, orbit or landing the milestone
  is about. A save already affected needs its `completed` changed to `completedUnmanned` by hand
  (README "Manual steps"). Needs Harmony.
- **ReStrategiaBodyLists:** ReStrategia's body requirements (reached, landed, returned from, en
  route, researched) keep their bodies as a LINQ query that re-walks the whole system on every
  lookup, once per body. With OPM and MPE one check took about 530 ms, and ReStrategia re-checks
  every strategy at the Space Center, so with Administration at level 2 (where the planetary
  programs and probes get past their facility requirement) the Space Center froze for half of every
  0.6 s and opening Administration took 18 s. A Harmony postfix on `OnLoadFromConfig` evaluates the
  query once into a list. Does nothing without ReStrategia. Needs Harmony.

## The modpack (`modpack/`)

`tools/modpack.py` writes it from an install's CKAN registry:

- `modpack/LocalFixes-Modpack.ckan` depends on every mod installed by hand (not auto-installed as a
  dependency), at least at its installed version, and on LocalFixes. Its version is the time it was
  generated.
- `modpack/BlackrackVolumetrics-Manual.ckan` (and any other local metapackage in the install) is
  copied as it is, so the modpack's dependency on it resolves.

To update it after changing the mod set:

1. `python3 tools/modpack.py --host <ssh host>` (or `--registry <copy of CKAN/registry.json>`).
   `--install` is the KSP folder on the host; the default is my Playthrough install.
2. Commit the result here.
3. Copy `modpack/*.ckan` into KSP-Mods-CKAN as `<identifier>/<identifier>-<version>.ckan`, and
   commit and push there.

## Manual steps

What CKAN doesn't install or set:

- **Volumetric clouds:** blackrack's Patreon build of EVE and Scatterer, and its configs,
  copied into GameData by hand: `EnvironmentalVisualEnhancements`, `Scatterer`,
  `StockScattererConfigs`, `StockVolumetricClouds`, `OPM_MPE_Volumetrics_V5` and
  `Blackrack_TUFX.cfg`. The `BlackrackVolumetrics-Manual` placeholder (a dependency of the modpack)
  provides Scatterer and EVE and installs no files, so CKAN doesn't install its own versions over them.
- **CKAN install filters** (instance settings), for files CKAN would otherwise reinstall on every update:
  - `MPE/Patches/Parallax/`: MPE's own Parallax patches, which OuterParallax-MPE replaces.
  - `zFinal_FilterExtensions/zzz_RemoteTechAddMissingModuleSPUPassive.cfg`: Filter Extensions
    Default Config's RemoteTech patch. It applies under DishNet and adds omnis and remote control to
    hundreds of parts (DishNet's DESIGN §13).
- **Per save** (each new career):
  - Difficulty: science 80%, funds 100%, reputation 100%, bypass entry purchase off, CommNet and
    Require Signal for Control on, Allow other launch sites on, extra ground stations off.
    DishNet's tab at its defaults; LightLag's signal estimates on.
  - TextureReplacer: "Personalise suits" on in its window (off in a new save).
  - Better Time Warp: "hide dropdown button in flight" on its difficulty tab (the dropdown sits
    over the stock telemetry icons).
- **A save hit by the return-milestone bug** (ReturnMilestoneCrew above fixes new saves only): if
  a body's `ReturnFromOrbit` (or `ReturnFromFlyBy`, `ReturnFromSurface`) under `ProgressTracking`
  in `persistent.sfs` says `completed = <time>` but no crew made that trip, change it to
  `completedUnmanned = <time>`, with the game closed or at the main menu.

## Building

- `dotnet build LocalFixes.sln -c Release` builds `GameData/zz_LocalFixes/Plugins/LocalFixes.dll`
  and `GameData/zz_LocalFixes/LocalFixes.version` (KSP-AVC).
  Nothing is copied into KSP: the install gets LocalFixes through CKAN.
- `KSPBT_GameRoot` and `KSPBT_ManagedPath` go in the gitignored `Directory.Build.props.user`. The
  game root needs ToolbarControl (`GameData/001_ToolbarControl`, CKAN `ToolbarController`) and
  Harmony (`GameData/000_Harmony`, CKAN `Harmony2`).
- CI (`.github/workflows/release.yml`) builds on every push. A `v*.*.*` tag publishes a GitHub
  release and the `.ckan` to KSP-Mods-CKAN, through its shared `release-mod.yml`. MinVer derives
  the version from the tag.
