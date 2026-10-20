namespace Bavi.MotionPatcher
{
    /// <summary>
    /// The animator parameters the Motion Patcher works with. VRChat writes its built-in GestureLeft/Right and their
    /// weights from the controllers every frame, and an animation can only drive floats, so a motion's FX clip carries
    /// the gestures as these floats instead (plus <see cref="Playing"/> = 1 for its whole length), and the avatar's
    /// gesture logic is patched at build to follow them (<see cref="BaviMotionPatcher"/>).
    /// </summary>
    public static class BaviMotionParameters
    {
        public const string Prefix = "Bavi/Motion/";

        // What a motion's FX clip animates.
        public const string GestureLeft = Prefix + "GestureLeft";
        public const string GestureRight = Prefix + "GestureRight";
        public const string GestureLeftWeight = Prefix + "GestureLeftWeight";
        public const string GestureRightWeight = Prefix + "GestureRightWeight";
        /// <summary>1 while a motion drives the gestures (its FX clip animates it), else 0.</summary>
        public const string Playing = Prefix + "Playing";

        // What the menu sets (synced).
        /// <summary>The motion that plays: 0 = none, 1..8 = that one (an int, 8 bits).</summary>
        public const string Slot = Prefix + "Slot";
        /// <summary>The Height dial (a float, 8 bits; 0.5 = as recorded).</summary>
        public const string Height = Prefix + "Height";

        // Inside the build only (local, never synced).
        /// <summary>
        /// What the patched gesture logic reads: the real gesture, or the recorded one while <see cref="Playing"/> is on.
        /// </summary>
        public const string GestureLeftMix = Prefix + "GestureLeftMix";
        public const string GestureRightMix = Prefix + "GestureRightMix";
        public const string GestureLeftWeightMix = Prefix + "GestureLeftWeightMix";
        public const string GestureRightWeightMix = Prefix + "GestureRightWeightMix";
        /// <summary>Always 1 (never animated): the weight of every child of the patch's direct blend trees.</summary>
        public const string One = Prefix + "One";
        /// <summary>Animated while the Action layer fades out after a motion.</summary>
        public const string Fade = Prefix + "Fade";
    }
}
