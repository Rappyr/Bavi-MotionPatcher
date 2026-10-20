# Bavi Motion Patcher

Patch motions into a VRChat avatar's controllers and expressions menu, and let a motion's recorded gestures drive its own
gesture expressions. Non-destructive: everything happens when the avatar is built (upload, or entering Play mode), on
NDMF's copies; your controllers, menus and parameters are never changed.

Requires the VRChat Avatars SDK and NDMF (Modular Avatar brings NDMF). Works next to Modular Avatar, VRCFury, FaceEmo,
ComboGesture, GoGoLoco and Avatar Optimizer.

## Install

* **VRChat Creator Companion (recommended)**: add the Bavi listing once — open https://rappyr.github.io/Bavi-VPM/ and
  press *Add to VCC* (or *Settings > Packages > Add Repository*:
  `https://rappyr.github.io/Bavi-VPM/index.json`) — then add *Bavi Motion Patcher* to your project in VCC. Updates show
  up there too.
* **Manually**: download `com.bavi.motion-patcher-<version>.zip` from the
  [releases](https://github.com/Rappyr/Bavi-MotionPatcher/releases) and unzip it into your project's `Packages` folder as
  `Packages/com.bavi.motion-patcher`, or import the `.unitypackage`. Install NDMF (or Modular Avatar) too.

## Use

1. Right-click your avatar in the Hierarchy > *Bavi > Bavi Motion Patcher* (adds the prefab under it), or *Add
   Component > Bavi > Bavi Motion Patcher* on any object of the avatar.
2. Add up to 8 **motions**: a name, an **FX clip** (face, objects, gestures) and / or a **body clip** (humanoid).
3. Upload, or enter Play mode (Gesture Manager / Av3Emulator) to try it. In the expressions menu: *Motions* > a toggle
   per motion, and *Height*.

The inspector shows which FX layers read gestures, warnings, the last build's result and the package version.

## What the build adds

* **Motions**: one synced int, `Bavi/Motion/Slot` (8 bits): 0 = nothing, 1..8 = that motion. Picking another
  cross-fades.
  * FX layer *Bavi Motion*: the FX clips; weight 0 while nothing plays (it never touches the face otherwise).
  * Action layer *Bavi Motion*: the body clips, with tracking handed to the animation (eyes and mouth stay VRChat's);
    also weight 0 while nothing plays, so it never covers GoGoLoco, emotes or AFK.
  * A *Motions* sub menu on the expressions menu's top level (if there is room; otherwise the parameters are still
    there for a Modular Avatar menu of your own).
* **Height dial** (optional): a synced float, `Bavi/Motion/Height` (8 bits, the middle = as recorded, ±1 m by default),
  to lay a motion on a couch or sit it on a chair or a prop. It moves a VRChat parent constraint's source; the
  constraint sits on the Armature (the hips' parent) and runs after the Animator, so the whole pose moves, for
  everyone, and only while a motion plays. For where and which way a motion plays, stand and face there before
  starting it: it plays relative to you.
* **Gesture patch** (optional): one FX layer, *Bavi Gesture Input* (a Write Defaults on direct blend tree, no
  transitions), outputs `Bavi/Motion/GestureLeftMix` = the real `GestureLeft`, or `Bavi/Motion/GestureLeft` while
  `Bavi/Motion/Playing` is on (same for the right hand and both weights). Everything in the avatar's FX that reads a
  gesture reads the mix instead: Any State, entry, exit and sub-state-machine transitions (`== k` becomes the range
  k±0.5, `!= k` two transitions), blend tree parameters and motion time / speed (FaceEmo's and ComboGesture's analog
  fist). With nothing playing it selects exactly what it did before. Only the mix reads the real gestures afterwards,
  so they are declared as floats in FX (VRChat converts built-in parameters to the type a controller declares).
  Runs early in NDMF's Optimizing phase, so it sees the final FX after Modular Avatar and VRCFury merged theirs, and
  before Avatar Optimizer (which merges the layer into its own when there are no motions).

Synced cost: 8 bits for the motions, 8 for the Height dial. Everything else is local: every client plays the same
clips from the synced slot, so everyone sees the same thing.

## Making motion clips

Any humanoid clip works as a body clip. For gestures, the FX clip animates these floats (all under `Bavi/Motion/`):

| Parameter | Value |
|---|---|
| `Playing` | 1 for the whole clip |
| `GestureLeft`, `GestureRight` | 0–7, VRChat's gesture numbers (stepped) |
| `GestureLeftWeight`, `GestureRightWeight` | 0–1 (the fist's trigger) |

VRChat writes its own `GestureLeft/Right` every frame and an animation can only drive floats, which is why the
gestures travel under these names. If you play such a clip in a layer of your own instead, make sure
`Bavi/Motion/Playing` returns to 0 when it stops.

## Limits

* Only FX is patched: VRChat doesn't pass animated parameters between playable layers, so the Gesture layer (hand
  poses) isn't; a body clip's own finger muscles pose the hands.
* The Height dial needs an Armature object above the hips.
* GoGoLoco's own height radial (`Go/Float`) is its fly / float feature (it lifts the whole player on a collider,
  upwards only, and drives its own Action states), so it isn't used; it still works next to this.

## License

MIT, see [LICENSE.md](LICENSE.md).
