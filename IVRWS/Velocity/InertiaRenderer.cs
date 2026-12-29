using System;
using System.Numerics;
using Vintagestory.API.Client;
using Vintagestory.API.MathTools;

namespace IVRWS.Velocity
{
    /// <summary>
    /// Simulates inertia on the drawn hands. Each hand is a damped spring, both for position and
    /// rotation, pulled toward the real controller's grip pose. The lag between the simulated pose
    /// and the controller goes to VR Story as a hand offset every frame.
    ///
    /// Everything runs in room space (metres, Y up), as VR Story's offsets are room-space.
    /// Runs at EnumRenderStage.Before, order 0 (after VR Story writes poses at -200).
    /// </summary>
    internal sealed class InertiaRenderer : IRenderer
    {
        public const string OffsetId = "ivrws-inertia";

        private const float SubStep = 1f / 240f;   // fixed step for stable integration
        private const int MaxSubSteps = 12;

        private readonly VrBridge vr;
        private readonly Func<InertiaConfig> config;
        private readonly HandSim[] hands = { new HandSim(false), new HandSim(true) };

        private readonly Vec3f grip = new Vec3f();
        private readonly float[] gripRot = new float[4];
        private readonly Vec3f push = new Vec3f();
        private readonly Vec3f offset = new Vec3f();
        private readonly float[] turn = new float[4];
        private int recenters = -1;
        private readonly Vec3f otherGrip = new Vec3f();
        private readonly float[] otherRot = new float[4];

        public double RenderOrder => 0;
        public int RenderRange => 0;

        public InertiaRenderer(VrBridge vr, Func<InertiaConfig> config)
        {
            this.vr = vr;
            this.config = config;
        }

        /// <summary>Drawn-hand lag behind the controller, metres (0 when not active).</summary>
        public float GetLag(bool rightHand) => hands[rightHand ? 1 : 0].Lag;

        /// <summary>Current damping multiplier from two-handed grip, lock and spacing. Applies to linear and angular damping.</summary>
        public float AngularDampingMultiplier { get; private set; } = 1f;

        /// <summary>Distance between the two grips, metres (0 when unknown).</summary>
        public float HandSpacing { get; private set; }

        public bool TwoHanded { get; private set; }
        public bool GripLocked { get; private set; }

        public void OnRenderFrame(float dt, EnumRenderStage stage)
        {
            var cfg = config();
            bool recentered = vr.RecenterCount != recenters;
            recenters = vr.RecenterCount;

            UpdateAngularDampingMultiplier(dt, cfg);

            foreach (var h in hands)
            {
                bool active = ShouldSimulate(h.Right, cfg);

                // Not simulating (no pose, grabbed, untracked, inertia off...): drop the offset and reset at once.
                if (!active || !vr.IsVrActive || !vr.TryGetGripRoomPose(h.Right, grip, gripRot))
                {
                    Stop(h);
                    continue;
                }

                var targetPos = new Vector3(grip.X, grip.Y, grip.Z);
                var targetRot = Quaternion.Normalize(new Quaternion(gripRot[0], gripRot[1], gripRot[2], gripRot[3]));

                if (!h.Started)
                {
                    // Starting fresh: spring at the controller, so there's no lag to jump.
                    ResetState(h, targetPos, targetRot);
                    h.Started = true;
                }
                else if (recentered)
                {
                    // The room frame moved: snap so the hand isn't flung.
                    ResetState(h, targetPos, targetRot);
                }

                float freqScale = vr.HasItemInHand(h.Right) ? cfg.HeldItemFrequencyScale : 1f;
                Step(h, targetPos, targetRot, dt, cfg, freqScale, AngularDampingMultiplier);

                // Hand pressed against something: drop the velocity going into the surface (slide, don't bounce).
                if (vr.TryGetContactPush(h.Right, push) && push.Length() > 1e-4f)
                {
                    var n = Vector3.Normalize(new Vector3(push.X, push.Y, push.Z));
                    float into = Vector3.Dot(h.Vel, n);
                    if (into < 0) h.Vel -= n * into;
                }

                // Offset = simulated pose relative to the controller.
                // VR Story draws: position = grip + offset, rotation = turn * grip  =>  turn = sim * grip^-1.
                var d = h.Pos - targetPos;
                h.Lag = d.Length();
                offset.Set(d.X, d.Y, d.Z);

                var t = Quaternion.Normalize(h.Rot * Quaternion.Conjugate(targetRot));
                if (t.W < 0) t = Quaternion.Negate(t); // shortest path
                turn[0] = t.X; turn[1] = t.Y; turn[2] = t.Z; turn[3] = t.W;

                if (!vr.SetHandOffset(OffsetId, h.Right, offset, turn))
                {
                    // Player turned off "hands from mods": start fresh if it comes back.
                    h.Started = false;
                    h.Lag = 0;
                }
            }
        }

        private static void ResetState(HandSim h, Vector3 pos, Quaternion rot)
        {
            h.Pos = pos;
            h.Vel = Vector3.Zero;
            h.Rot = rot;
            h.AngVel = Vector3.Zero;
        }

        private bool ShouldSimulate(bool right, InertiaConfig cfg)
        {
            if (!cfg.Enabled) return false;
            if (right ? !cfg.RightHand : !cfg.LeftHand) return false;
            if (!vr.IsImmersiveActionEnabled(OffsetId)) return false;
            if (!vr.IsHandTracked(right) || vr.IsHandHeldByGrab(right)) return false;
            if (cfg.OnlyWhenHolding && !vr.HasItemInHand(right)) return false;
            return true;
        }

        /// <summary>
        /// Bracing an item with both hands steadies it: a two-handed grip, a snapped (locked) grip and
        /// a wider hand spacing each multiply the angular damping. Eased so the change isn't a jolt.
        /// </summary>
        private void UpdateAngularDampingMultiplier(float dt, InertiaConfig cfg)
        {
            float target = 1f;
            HandSpacing = 0f;
            TwoHanded = vr.IsVrActive && vr.IsTwoHandedGrip();
            GripLocked = TwoHanded && vr.IsTwoHandedGripLocked();

            if (vr.IsVrActive &&
                vr.TryGetGripRoomPose(false, grip, gripRot) &&
                vr.TryGetGripRoomPose(true, otherGrip, otherRot))
            {
                float dx = grip.X - otherGrip.X, dy = grip.Y - otherGrip.Y, dz = grip.Z - otherGrip.Z;
                HandSpacing = MathF.Sqrt(dx * dx + dy * dy + dz * dz);
            }

            if (TwoHanded)
            {
                target *= ReductionToMultiplier(cfg.TwoHandWobbleReduction);
                if (GripLocked) target *= ReductionToMultiplier(cfg.LockedGripWobbleReduction);

                float range = cfg.SpreadMax - cfg.SpreadMin;
                float spread = range > 1e-4f
                    ? Math.Clamp((HandSpacing - cfg.SpreadMin) / range, 0f, 1f)
                    : (HandSpacing >= cfg.SpreadMax ? 1f : 0f);
                target *= ReductionToMultiplier(cfg.SpreadWobbleReduction * spread);
            }

            // Ease toward the target (same exponential form as the damping itself).
            float blend = cfg.DampingBlendTime <= 0 ? 1f : 1f - MathF.Exp(-dt / cfg.DampingBlendTime);
            AngularDampingMultiplier += (target - AngularDampingMultiplier) * blend;
        }

        public const float MaxWobbleReduction = 99f;

        /// <summary>A % wobble reduction as a damping multiplier: 1 / (1 - r). 60% -> 2.5x.</summary>
        public static float ReductionToMultiplier(float percent)
        {
            float r = Math.Clamp(percent, 0f, MaxWobbleReduction) / 100f;
            return 1f / (1f - r);
        }

        /// <summary>Total wobble reduction, %, for the current multiplier.</summary>
        public float WobbleReductionPercent => (1f - 1f / MathF.Max(1f, AngularDampingMultiplier)) * 100f;

        private static void Step(HandSim h, Vector3 targetPos, Quaternion targetRot, float dt, InertiaConfig cfg, float freqScale, float dampScale)
        {
            // Spring stiffness from natural frequency (w = 2*pi*f): k = w^2 (per unit mass).
            float wp = 2f * MathF.PI * MathF.Max(0.1f, cfg.PositionFrequency * freqScale);
            float wr = 2f * MathF.PI * MathF.Max(0.1f, cfg.RotationFrequency * freqScale);
            int steps = Math.Clamp((int)MathF.Ceiling(dt / SubStep), 1, MaxSubSteps);
            float hdt = dt / steps;

            // Spring strength (%) scales stiffness: how hard the item is pulled back.
            // Capped so w*hdt stays below 1.8, where this integrator is stable.
            float kMax = (1.8f / hdt) * (1.8f / hdt);
            float kp = MathF.Min(wp * wp * MathF.Max(0f, cfg.LinearSpringStrength) / 100f, kMax);
            float kr = wr * wr * MathF.Max(0f, cfg.AngularSpringStrength) / 100f;

            // Rotation per axis, in the item's own frame: X = pitch (tip up/down), Y = yaw (tip left/right),
            // Z = roll (twist around the item's length, which points along -Z).
            var krAxis = new Vector3(
                MathF.Min(kr * MathF.Max(0f, cfg.PitchSpringStrength) / 100f, kMax),
                MathF.Min(kr * MathF.Max(0f, cfg.YawSpringStrength) / 100f, kMax),
                MathF.Min(kr * MathF.Max(0f, cfg.RollSpringStrength) / 100f, kMax));

            // Damping as exponential decay: amplitude *= exp(-damping * dt).
            // Frame-rate independent: velocity keeps exp(-damping) of itself per second.
            // dampScale (two-handed grip, lock, spacing) steadies both position and rotation.
            float linDecay = MathF.Exp(-MathF.Max(0f, cfg.LinearDampingRate * dampScale) * hdt);
            float angRate = MathF.Max(0f, cfg.AngularDampingRate * dampScale);
            var angDecay = new Vector3(
                MathF.Exp(-angRate * MathF.Max(0f, cfg.PitchDamping) / 100f * hdt),
                MathF.Exp(-angRate * MathF.Max(0f, cfg.YawDamping) / 100f * hdt),
                MathF.Exp(-angRate * MathF.Max(0f, cfg.RollDamping) / 100f * hdt));

            // Air drag (quadratic): dv/dt = -drag * |v| * v. Opposes the item's motion, so it trails the hand more the faster it moves.
            float drag = MathF.Max(0f, cfg.LinearDrag);

            // Drag torque: the same drag acts on the item's weight centre, DragLever metres out along the grip's
            // forward axis (-Z), plus the side/up offsets. Trailing behind the hand, it twists the item opposite to
            // the way the hand moves. Along the length alone it can only tip the item; a side/up offset lets it roll it too.
            var weightCentre = new Vector3(cfg.DragSideOffset, cfg.DragUpOffset, -cfg.DragLever);   // item frame
            float turnScale = MathF.Max(0f, cfg.DragTurnStrength) / 100f;
            bool dragTurn = drag > 0f && turnScale > 0f && weightCentre.LengthSquared() > 1e-6f;

            for (int i = 0; i < steps; i++)
            {
                // Linear: spring pull (semi-implicit Euler), then exponential damping.
                h.Vel += (targetPos - h.Pos) * (kp * hdt);
                h.Vel *= linDecay;
                if (drag > 0f)
                    h.Vel /= 1f + drag * h.Vel.Length() * hdt;   // implicit form: stable at any speed, never reverses direction
                h.Pos += h.Vel * hdt;

                // Angular: error as a rotation vector (axis * angle) from sim to target, in room axes.
                // Spring and damping are applied per axis in the item's own frame, so pitch, yaw and roll can differ.
                var err = RotationVector(targetRot * Quaternion.Conjugate(h.Rot));
                var toItem = Quaternion.Conjugate(h.Rot);
                var errLocal = Vector3.Transform(err, toItem);
                var angVelLocal = Vector3.Transform(h.AngVel, toItem);
                angVelLocal += errLocal * krAxis * hdt;
                angVelLocal *= angDecay;
                h.AngVel = Vector3.Transform(angVelLocal, h.Rot);
                if (dragTurn) ApplyDragTorque(h, drag, weightCentre, turnScale, hdt);
                h.Rot = Quaternion.Normalize(Exp(h.AngVel * hdt) * h.Rot);
            }

            ClampPosition(h, targetPos, cfg.MaxOffset);
            ClampRotation(h, targetRot, cfg.MaxAngleDeg * MathF.PI / 180f);
        }

        /// <summary>
        /// Quadratic drag on the item's weight centre turned into spin. The centre's velocity is the item's
        /// velocity plus the spin carrying it round (w x r); drag a = -drag*|v|*v there gives torque r x a,
        /// and for a weight on a lever the angular acceleration is (r x a) / |r|^2.
        /// r x a is always at right angles to r: with r along the item's length that only tips it, while a weight
        /// centre off to the side gives a part along the length, which rolls it.
        /// </summary>
        private static void ApplyDragTorque(HandSim h, float drag, Vector3 weightCentre, float turnScale, float hdt)
        {
            var r = Vector3.Transform(weightCentre, h.Rot);   // grip -> weight centre, room space
            var vc = h.Vel + Vector3.Cross(h.AngVel, r);
            float speed = vc.Length();
            if (speed < 1e-5f) return;

            var alpha = Vector3.Cross(r, vc * (-drag * speed)) * (turnScale / r.LengthSquared());
            // Divide by (1 + rate*dt) so fast spins can't overshoot and flip direction (stable at any setting).
            h.AngVel += alpha * (hdt / (1f + drag * speed * turnScale * hdt));
        }

        private static void ClampPosition(HandSim h, Vector3 target, float max)
        {
            var d = h.Pos - target;
            float len = d.Length();
            if (len <= max || len < 1e-6f) return;
            var dir = d / len;
            h.Pos = target + dir * max;
            float away = Vector3.Dot(h.Vel, dir);
            if (away > 0) h.Vel -= dir * away; // stop it pulling further away
        }

        private static void ClampRotation(HandSim h, Quaternion target, float maxAngle)
        {
            var err = RotationVector(target * Quaternion.Conjugate(h.Rot));
            float angle = err.Length();
            if (angle <= maxAngle || angle < 1e-6f) return;
            var axis = err / angle;
            // sim = clampedError^-1 * target
            h.Rot = Quaternion.Normalize(Quaternion.Conjugate(Quaternion.CreateFromAxisAngle(axis, maxAngle)) * target);
            float away = Vector3.Dot(h.AngVel, axis);
            if (away < 0) h.AngVel -= axis * away; // spinning away from the target
        }

        /// <summary>Shortest-path rotation vector (axis * angle) of a unit quaternion.</summary>
        private static Vector3 RotationVector(Quaternion q)
        {
            if (q.W < 0) q = new Quaternion(-q.X, -q.Y, -q.Z, -q.W);
            var v = new Vector3(q.X, q.Y, q.Z);
            float s = v.Length();
            if (s < 1e-7f) return v * 2f;
            float angle = 2f * MathF.Atan2(s, q.W);
            return v * (angle / s);
        }

        /// <summary>Quaternion for a rotation vector.</summary>
        private static Quaternion Exp(Vector3 r)
        {
            float angle = r.Length();
            if (angle < 1e-7f) return Quaternion.Normalize(new Quaternion(r * 0.5f, 1f));
            return Quaternion.CreateFromAxisAngle(r / angle, angle);
        }

        private void Stop(HandSim h)
        {
            if (h.Started) vr.ClearHandOffset(OffsetId, h.Right); // drop now, don't wait for the 0.25 s timeout
            h.Started = false;
            h.Lag = 0;
        }

        public void Dispose()
        {
            foreach (var h in hands) Stop(h);
        }

        private sealed class HandSim
        {
            public readonly bool Right;
            public bool Started;
            public Vector3 Pos, Vel, AngVel;
            public Quaternion Rot = Quaternion.Identity;
            public float Lag;
            public HandSim(bool right) { Right = right; }
        }
    }
}
