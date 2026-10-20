# Changelog

All notable changes to Bavi Motion Patcher. The format follows [Keep a Changelog](https://keepachangelog.com/en/1.1.0/)
and versions follow [Semantic Versioning](https://semver.org/): a new major version when parameter names, layer names
or the component's fields change in a way that breaks existing avatars or clips.

## [1.0.1] - 2026-10-20

### Fixed

- Two compiler warnings when the package is first imported (CS8600 and CS8602 in `BaviGesturePatcher.cs`). Nothing
  changes in what it builds.

### Changed

- The package is listed as a tool (`"type": "tool"`) in VCC and on the listing page.

## [1.0.0] - 2026-10-20

### Added

- **Bavi Motion Patcher** component (*Add Component > Bavi > Bavi Motion Patcher*) and prefab (Hierarchy right-click >
  *Bavi > Bavi Motion Patcher*).
- Up to 8 motions on the expressions menu (FX clip and / or humanoid body clip each), chosen by one synced int
  (`Bavi/Motion/Slot`, 8 bits); FX and Action layers at weight 0 while nothing plays.
- Height dial (`Bavi/Motion/Height`, 8 bits): raises or lowers the playing body with a VRChat parent constraint on
  the Armature, only while a motion plays.
- Gesture patch: a motion's `Bavi/Motion/Gesture*` curves drive the avatar's own FX gesture logic (basic 2-layer,
  ComboGesture, FaceEmo), in one direct blend tree layer.
- NDMF pass early in the Optimizing phase (after Modular Avatar and VRCFury, before Avatar Optimizer).
- Inspector: FX layers that read gestures, warnings, the last build's result, the package version.
- MIT license; releases on GitHub (VPM zip and .unitypackage) and in the Bavi VCC listing.
