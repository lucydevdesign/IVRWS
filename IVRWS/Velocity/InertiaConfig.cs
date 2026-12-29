namespace IVRWS.Velocity
{
    /// <summary>Saved to ModConfig/ivrws-inertia.json. Every value can be changed with .vrvel inertia.</summary>
    public class InertiaConfig
    {
        public bool Enabled { get; set; } = true;
        public bool LeftHand { get; set; } = true;
        public bool RightHand { get; set; } = true;

        /// <summary>Only lag hands that hold an item (empty hands track 1:1).</summary>
        public bool OnlyWhenHolding { get; set; } = false;

        /// <summary>Position spring natural frequency, Hz. Lower = heavier, more lag.</summary>
        public float PositionFrequency { get; set; } = 6f;

        /// <summary>Rotation spring natural frequency, Hz.</summary>
        public float RotationFrequency { get; set; } = 7f;

        /// <summary>
        /// How hard the hand/item is pulled back to the controller, % (100 = normal).
        /// Multiplies the position spring's stiffness: 200 = pulled back twice as hard, 50 = half as hard.
        /// </summary>
        public float LinearSpringStrength { get; set; } = 100f;

        /// <summary>How hard the item is turned back to the controller's angle, % (100 = normal).</summary>
        public float AngularSpringStrength { get; set; } = 100f;

        /// <summary>
        /// Linear damping per second: each frame velocity *= exp(-LinearDampingRate * dt).
        /// Higher = settles faster with less overshoot; lower = wobblier. Default 50 is close to the old 0.7 ratio at 6 Hz.
        /// </summary>
        public float LinearDampingRate { get; set; } = 50f;

        /// <summary>Angular damping per second: each frame angular velocity *= exp(-AngularDampingRate * dt).</summary>
        public float AngularDampingRate { get; set; } = 60f;

        /// <summary>
        /// Air drag on the held item, per metre (0 = off). Force grows with speed squared: -Drag * |v| * v.
        /// Makes the item trail further behind the hand on fast moves (e.g. thrusting forward), while slow moves barely change.
        /// </summary>
        public float LinearDrag { get; set; } = 2f;

        /// <summary>
        /// Metres from the grip to the item's weight centre, along the hand's forward axis. Drag acting there
        /// twists the item backward against the hand's motion, like its weight pulling on your arm.
        /// Longer = more twist from moving, and the item resists spinning more. 0 = drag doesn't rotate the item.
        /// Use a negative value if the item points the other way.
        /// </summary>
        public float DragLever { get; set; } = 0.3f;

        /// <summary>How strongly drag rotates the item, % (100 = physical for a weight at DragLever, 0 = off).</summary>
        public float DragTurnStrength { get; set; } = 100f;

        /// <summary>
        /// Metres the weight centre sits to the side of the item's length (+ = right of the grip, - = left).
        /// With 0 here and in DragUpOffset, drag can only tip the item; an offset lets drag also roll it around its length,
        /// like an axe head or a flag pulling to one side.
        /// </summary>
        public float DragSideOffset { get; set; } = 0f;

        /// <summary>Metres the weight centre sits above (+) or below (-) the item's length. Also lets drag roll the item.</summary>
        public float DragUpOffset { get; set; } = 0f;

        // ---------- Per-axis rotation (the item's own axes) ----------
        // % of AngularSpringStrength / AngularDampingRate on each axis (100 = the same as the others).
        // Pitch = tip up/down, yaw = tip left/right, roll = twist around the item's length.

        /// <summary>Spring strength for tipping up/down, % of AngularSpringStrength.</summary>
        public float PitchSpringStrength { get; set; } = 100f;

        /// <summary>Spring strength for tipping left/right, % of AngularSpringStrength.</summary>
        public float YawSpringStrength { get; set; } = 100f;

        /// <summary>Spring strength for twisting around the item's length, % of AngularSpringStrength.</summary>
        public float RollSpringStrength { get; set; } = 100f;

        /// <summary>Damping for tipping up/down, % of AngularDampingRate.</summary>
        public float PitchDamping { get; set; } = 100f;

        /// <summary>Damping for tipping left/right, % of AngularDampingRate.</summary>
        public float YawDamping { get; set; } = 100f;

        /// <summary>Damping for twisting around the item's length, % of AngularDampingRate.</summary>
        public float RollDamping { get; set; } = 100f;

        // ---------- Damping modifiers (less wobble when braced with both hands; apply to linear and angular damping) ----------

        // Each of these is a % wobble reduction (0 = no effect, 99 = almost none left).
        // A reduction r multiplies angular damping by 1 / (1 - r), and they stack:
        // 60% then 33% leaves 0.4 * 0.67 = 27% of the wobble.

        /// <summary>% less wobble while both hands grip one item.</summary>
        public float TwoHandWobbleReduction { get; set; } = 60f;

        /// <summary>% less wobble again when the two-handed grip has snapped (locked) on.</summary>
        public float LockedGripWobbleReduction { get; set; } = 33f;

        /// <summary>Hand spacing (metres) at or below which spacing adds no damping.</summary>
        public float SpreadMin { get; set; } = 0.15f;

        /// <summary>Hand spacing (metres) at which spacing adds its full damping.</summary>
        public float SpreadMax { get; set; } = 0.7f;

        /// <summary>
        /// % less wobble at full hand spacing during a two-handed grip. Scales with spacing:
        /// none at SpreadMin, this much at SpreadMax.
        /// </summary>
        public float SpreadWobbleReduction { get; set; } = 67f;

        /// <summary>Seconds the damping takes to ease to a new value when grip or spacing changes (0 = instant).</summary>
        public float DampingBlendTime { get; set; } = 0.15f;

        /// <summary>Holding an item multiplies both frequencies by this (below 1 = held items feel heavier).</summary>
        public float HeldItemFrequencyScale { get; set; } = 0.75f;

        /// <summary>Largest lag the drawn hand may have from the controller, metres.</summary>
        public float MaxOffset { get; set; } = 0.25f;

        /// <summary>Largest rotational lag, degrees.</summary>
        public float MaxAngleDeg { get; set; } = 60f;

        /// <summary>A separate copy, so changing it doesn't change the original.</summary>
        public InertiaConfig Clone() => (InertiaConfig)MemberwiseClone();
    }
}
