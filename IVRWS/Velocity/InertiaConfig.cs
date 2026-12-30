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
        /// Momentum, % (0 = off): when your hand slows down or stops, the item is pushed on in the direction it was
        /// moving by this much of the speed your hand lost, so it carries on a little before the spring pulls it back.
        /// </summary>
        public float MomentumStrength { get; set; } = 25f;

        /// <summary>
        /// How much the momentum push also rotates the item the way it was moving, % (100 = physical for a weight at
        /// DragLever, 0 = no rotation). E.g. stopping a swing tips the item's end on past your hand.
        /// </summary>
        public float MomentumTurnStrength { get; set; } = 100f;

        /// <summary>Seconds of hand movement averaged to tell the hand slowing from tracking jitter (higher = smoother, later push).</summary>
        public float MomentumSmoothing { get; set; } = 0.03f;

        // ---------- Two-handed grip (the item can tilt less far when braced with both hands) ----------

        // Each of these is a % reduction of MaxAngleDeg (0 = no effect, 99 = almost no tilt left), and makes both springs
        // stronger by the same factor (60% smaller angle = 2.5x spring). Damping isn't changed.
        // A reduction r multiplies the max angle by (1 - r), and they stack:
        // 60% then 33% leaves 0.4 * 0.67 = 27% of the max angle (60 degrees becomes 16).

        /// <summary>% smaller max angle while both hands grip one item.</summary>
        public float TwoHandWobbleReduction { get; set; } = 60f;

        /// <summary>% smaller max angle again when the two-handed grip has snapped (locked) on.</summary>
        public float LockedGripWobbleReduction { get; set; } = 33f;

        /// <summary>Hand spacing (metres) at or below which spacing doesn't shrink the max angle.</summary>
        public float SpreadMin { get; set; } = 0.15f;

        /// <summary>Hand spacing (metres) at which spacing shrinks the max angle fully.</summary>
        public float SpreadMax { get; set; } = 0.7f;

        /// <summary>
        /// % smaller max angle at full hand spacing during a two-handed grip. Scales with spacing:
        /// none at SpreadMin, this much at SpreadMax.
        /// </summary>
        public float SpreadWobbleReduction { get; set; } = 67f;

        /// <summary>Seconds the max angle takes to ease to a new value when grip or spacing changes (0 = instant).</summary>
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
