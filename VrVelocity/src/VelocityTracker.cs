using System;
using System.Globalization;
using System.IO;
using Vintagestory.API.Client;
using Vintagestory.API.MathTools;

namespace VrVelocity
{
    /// <summary>
    /// Samples both controllers every frame. Registered at EnumRenderStage.Before with
    /// RenderOrder above -200, so it runs after VR Story writes this frame's poses.
    /// </summary>
    internal sealed class VelocityTracker : IRenderer
    {
        // Seconds-scale smoothing constant for the displayed speed.
        private const float SmoothingTime = 0.08f;

        private readonly ICoreClientAPI capi;
        private readonly VrBridge vr;
        private readonly Vec3f scratchAngular = new Vec3f();

        private StreamWriter? csv;
        private double elapsed;

        public HandVelocity Left { get; } = new HandVelocity(false);
        public HandVelocity Right { get; } = new HandVelocity(true);

        /// <summary>Raised after both hands are sampled, once per frame.</summary>
        public event Action<HandVelocity, HandVelocity>? Updated;

        /// <summary>Speed in m/s above which a short haptic tick plays (0 = off).</summary>
        public float HapticThreshold { get; set; }

        public bool IsLogging => csv != null;
        public string? LogPath { get; private set; }

        public double RenderOrder => 0; // > -200: sees this frame's poses
        public int RenderRange => 0;

        private int lastRecenter = -1;
        private readonly bool[] wasAboveThreshold = new bool[2];

        public VelocityTracker(ICoreClientAPI capi, VrBridge vr)
        {
            this.capi = capi;
            this.vr = vr;
        }

        public void OnRenderFrame(float deltaTime, EnumRenderStage stage)
        {
            elapsed += deltaTime;

            if (!vr.IsVrActive)
            {
                Left.Invalidate();
                Right.Invalidate();
                return;
            }

            // A recenter moves the room frame, so frame-to-frame acceleration would spike.
            int recenter = vr.RecenterCount;
            if (recenter != lastRecenter)
            {
                lastRecenter = recenter;
                Left.HasPrev = Right.HasPrev = false;
            }

            Vec3d bodyMotion = GetBodyMotionBlocksPerSecond();

            Sample(Left, deltaTime, bodyMotion);
            Sample(Right, deltaTime, bodyMotion);

            WriteCsvRow();
            Updated?.Invoke(Left, Right);
        }

        private void Sample(HandVelocity h, float dt, Vec3d bodyMotion)
        {
            if (!vr.TryGetRoomVelocity(h.RightHand, h.RoomLinear, h.Angular))
            {
                h.Invalidate();
                return;
            }

            if (vr.TryGetWorldVelocity(h.RightHand, h.WorldLinear, scratchAngular))
            {
                h.AbsoluteWorldLinear.Set(
                    h.WorldLinear.X + bodyMotion.X,
                    h.WorldLinear.Y + bodyMotion.Y,
                    h.WorldLinear.Z + bodyMotion.Z);
            }

            h.Valid = true;
            h.Speed = h.RoomLinear.Length();
            h.AngularSpeed = h.Angular.Length();

            float alpha = dt <= 0 ? 1f : 1f - (float)Math.Exp(-dt / SmoothingTime);
            h.SmoothedSpeed += (h.Speed - h.SmoothedSpeed) * alpha;

            if (h.HasPrev && dt > 0)
            {
                float dx = h.RoomLinear.X - h.PrevRoomLinear.X;
                float dy = h.RoomLinear.Y - h.PrevRoomLinear.Y;
                float dz = h.RoomLinear.Z - h.PrevRoomLinear.Z;
                h.Acceleration = (float)Math.Sqrt(dx * dx + dy * dy + dz * dz) / dt;
            }
            else
            {
                h.Acceleration = 0;
            }
            h.PrevRoomLinear.Set(h.RoomLinear.X, h.RoomLinear.Y, h.RoomLinear.Z);
            h.HasPrev = true;

            if (h.Speed > h.PeakSpeed) h.PeakSpeed = h.Speed;
            if (h.AngularSpeed > h.PeakAngularSpeed) h.PeakAngularSpeed = h.AngularSpeed;

            // Optional haptic tick when a hand crosses the speed threshold.
            int i = h.RightHand ? 1 : 0;
            bool above = HapticThreshold > 0 && h.Speed >= HapticThreshold;
            if (above && !wasAboveThreshold[i]) vr.TriggerHaptic(h.RightHand, 0.03f, 0.6f);
            wasAboveThreshold[i] = above;
        }

        private Vec3d GetBodyMotionBlocksPerSecond()
        {
            var entity = capi.World?.Player?.Entity;
            if (entity == null) return new Vec3d();
            // Pos.Motion is blocks per tick at 60 ticks/s (as in VR Story's throw example).
            var m = entity.Pos.Motion;
            return new Vec3d(m.X * 60, m.Y * 60, m.Z * 60);
        }

        public void ResetPeaks()
        {
            Left.ResetPeaks();
            Right.ResetPeaks();
        }

        // ---------- CSV logging ----------

        public string StartLogging()
        {
            StopLogging();
            string dir = capi.GetOrCreateDataPath("VrVelocity");
            string file = "velocity_" + DateTime.Now.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture) + ".csv";
            LogPath = Path.Combine(dir, file);
            csv = new StreamWriter(LogPath, false);
            csv.WriteLine("time_s,hand,valid,vx,vy,vz,speed_ms,wx,wy,wz,angular_rads,accel_ms2,abs_wx,abs_wy,abs_wz");
            elapsed = 0;
            return LogPath;
        }

        public void StopLogging()
        {
            csv?.Flush();
            csv?.Dispose();
            csv = null;
        }

        private void WriteCsvRow()
        {
            if (csv == null) return;
            WriteHand(Left, "L");
            WriteHand(Right, "R");
        }

        private void WriteHand(HandVelocity h, string tag)
        {
            var c = CultureInfo.InvariantCulture;
            csv!.WriteLine(string.Join(",",
                elapsed.ToString("F4", c), tag, h.Valid ? "1" : "0",
                h.RoomLinear.X.ToString("F4", c), h.RoomLinear.Y.ToString("F4", c), h.RoomLinear.Z.ToString("F4", c),
                h.Speed.ToString("F4", c),
                h.Angular.X.ToString("F4", c), h.Angular.Y.ToString("F4", c), h.Angular.Z.ToString("F4", c),
                h.AngularSpeed.ToString("F4", c), h.Acceleration.ToString("F3", c),
                h.AbsoluteWorldLinear.X.ToString("F4", c), h.AbsoluteWorldLinear.Y.ToString("F4", c), h.AbsoluteWorldLinear.Z.ToString("F4", c)));
        }

        public void Dispose() => StopLogging();
    }
}
