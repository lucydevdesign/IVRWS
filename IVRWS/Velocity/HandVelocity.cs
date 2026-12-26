using Vintagestory.API.MathTools;

namespace IVRWS.Velocity
{
    /// <summary>Latest velocity reading for one controller. Read it on the client main thread.</summary>
    public sealed class HandVelocity
    {
        public bool RightHand { get; }

        /// <summary>False when VR Story gave no data this frame (untracked, no session...). Not the same as "at rest".</summary>
        public bool Valid { get; internal set; }

        /// <summary>Controller velocity relative to the play space, m/s, room axes (Y up, -Z forward).</summary>
        public Vec3f RoomLinear { get; } = new Vec3f();

        /// <summary>Angular velocity, axis * rad/s, room axes.</summary>
        public Vec3f Angular { get; } = new Vec3f();

        /// <summary>Hand velocity in world axes, blocks/s, excluding body movement.</summary>
        public Vec3f WorldLinear { get; } = new Vec3f();

        /// <summary>World velocity including the player's walking/riding motion, blocks/s.</summary>
        public Vec3d AbsoluteWorldLinear { get; } = new Vec3d();

        /// <summary>Speed in m/s, room frame.</summary>
        public float Speed { get; internal set; }

        /// <summary>Exponentially smoothed speed, m/s (less jittery for display).</summary>
        public float SmoothedSpeed { get; internal set; }

        /// <summary>Angular speed in rad/s.</summary>
        public float AngularSpeed { get; internal set; }

        /// <summary>Linear acceleration magnitude in m/s², derived from frame-to-frame change.</summary>
        public float Acceleration { get; internal set; }

        /// <summary>Highest speed since the last reset, m/s.</summary>
        public float PeakSpeed { get; internal set; }

        /// <summary>Highest angular speed since the last reset, rad/s.</summary>
        public float PeakAngularSpeed { get; internal set; }

        internal readonly Vec3f PrevRoomLinear = new Vec3f();
        internal bool HasPrev;

        public HandVelocity(bool rightHand) { RightHand = rightHand; }

        internal void ResetPeaks()
        {
            PeakSpeed = 0;
            PeakAngularSpeed = 0;
        }

        internal void Invalidate()
        {
            Valid = false;
            HasPrev = false;
            Speed = SmoothedSpeed = AngularSpeed = Acceleration = 0;
        }
    }
}
