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
        /// Linear damping per second: each frame velocity *= exp(-LinearDampingRate * dt).
        /// Higher = settles faster with less overshoot; lower = wobblier. Default 50 is close to the old 0.7 ratio at 6 Hz.
        /// </summary>
        public float LinearDampingRate { get; set; } = 50f;

        /// <summary>Angular damping per second: each frame angular velocity *= exp(-AngularDampingRate * dt).</summary>
        public float AngularDampingRate { get; set; } = 60f;

        /// <summary>Holding an item multiplies both frequencies by this (below 1 = held items feel heavier).</summary>
        public float HeldItemFrequencyScale { get; set; } = 0.75f;

        /// <summary>Largest lag the drawn hand may have from the controller, metres.</summary>
        public float MaxOffset { get; set; } = 0.25f;

        /// <summary>Largest rotational lag, degrees.</summary>
        public float MaxAngleDeg { get; set; } = 60f;

        /// <summary>
        /// Seconds the lag takes to fade out once a hand stops being simulated (grab, untracked,
        /// inertia turned off) before the spring resets. 0 = reset at once.
        /// </summary>
        public float ResetDelay { get; set; } = 0.3f;

        /// <summary>Seconds the lag takes to fade back in when a hand starts being simulated again.</summary>
        public float FadeInTime { get; set; } = 0.2f;

        /// <summary>A frame longer than this many seconds (a hitch or loading pause) snaps the spring.</summary>
        public float SnapFrameTime { get; set; } = 0.1f;
    }
}
