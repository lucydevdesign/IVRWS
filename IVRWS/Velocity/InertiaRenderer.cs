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
        private readonly Func<InertiaConfig> config;              // main hand: also the on/off, hands and two-handed settings
        private readonly Func<bool, InertiaConfig> handConfig;    // the settings for the item each hand holds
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

        /// <param name="config">Main-hand settings. Inertia on/off, which hands lag and the two-handed wobble reduction come from these.</param>
        /// <param name="handConfig">Settings for the item a hand holds (true = right hand): the main or the offhand item's.</param>
        public InertiaRenderer(VrBridge vr, Func<InertiaConfig> config, Func<bool, InertiaConfig>? handConfig = null)
        {
            this.vr = vr;
            this.config = config;
            this.handConfig = handConfig ?? (_ => config());
        }

        /// <summary>Drawn-hand lag behind the controller, metres (0 when not active).</summary>
        public float GetLag(bool rightHand) => hands[rightHand ? 1 : 0].Lag;

        /// <summary>
        /// Current max-angle multiplier from two-handed grip, lock and spacing (1 = one hand, smaller = the item can tilt
        /// less far from your hands). Scales MaxAngleDeg, and both springs by its inverse; damping is not changed.
        /// </summary>
        public float MaxAngleScale { get; private set; } = 1f;

        /// <summary>Distance between the two grips, metres (0 when unknown).</summary>
        public float HandSpacing { get; private set; }

        public bool TwoHanded { get; private set; }
        public bool GripLocked { get; private set; }

        public void OnRenderFrame(float dt, EnumRenderStage stage)
        {
            var cfg = config();
            bool recentered = vr.RecenterCount != recenters;
            recenters = vr.RecenterCount;

            UpdateMaxAngleScale(dt, cfg);

            foreach (var h in hands)
            {
                var hcfg = handConfig(h.Right);   // this hand's item: main hand or offhand settings
                bool active = ShouldSimulate(h.Right, cfg, hcfg);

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

                ApplyMomentum(h, targetPos, dt, hcfg);

                float freqScale = vr.HasItemInHand(h.Right) ? hcfg.HeldItemFrequencyScale : 1f;
                Step(h, targetPos, targetRot, dt, hcfg, freqScale, MaxAngleScale);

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
            h.PrevTarget = pos;
            h.HandVel = Vector3.Zero;
        }

        /// <summary>
        /// Momentum: when the hand slows down, the item is pushed on the way the hand was going, by MomentumStrength %
        /// of the speed the hand lost, so it carries on a little before the spring pulls it back. The push acts at the
        /// weight centre (DragLever out along the item), so it also tips the item the way it was moving.
        /// Only slowing along the direction of travel counts; speeding up or turning adds nothing.
        /// </summary>
        private static void ApplyMomentum(HandSim h, Vector3 targetPos, float dt, InertiaConfig cfg)
        {
            if (dt <= 1e-5f) return;

            // Hand velocity from the controller's movement, averaged over MomentumSmoothing so jitter doesn't count as slowing.
            var raw = (targetPos - h.PrevTarget) / dt;
            h.PrevTarget = targetPos;
            float blend = cfg.MomentumSmoothing <= 0f ? 1f : 1f - MathF.Exp(-dt / cfg.MomentumSmoothing);
            var before = h.HandVel;
            h.HandVel += (raw - before) * blend;

            float strength = MathF.Max(0f, cfg.MomentumStrength) / 100f;
            float speedBefore = before.Length();
            if (strength <= 0f || speedBefore < 1e-4f) return;

            var dir = before / speedBefore;
            float lost = speedBefore - Vector3.Dot(h.HandVel, dir);   // speed lost along the way it was going
            if (lost <= 0f) return;

            var push = dir * (lost * strength);   // velocity change, m/s
            h.Vel += push;

            // The same push at the weight centre turns the item: angular velocity change (r x dv) / |r|^2.
            float turnScale = MathF.Max(0f, cfg.MomentumTurnStrength) / 100f;
            float lever = cfg.DragLever;
            if (turnScale <= 0f || MathF.Abs(lever) < 1e-3f) return;
            var r = Vector3.Transform(-Vector3.UnitZ, h.Rot) * lever;   // grip -> weight centre, room space
            h.AngVel += Vector3.Cross(r, push) * (turnScale / (lever * lever));
        }

        private bool ShouldSimulate(bool right, InertiaConfig cfg, InertiaConfig hcfg)
        {
            if (!cfg.Enabled) return false;
            if (right ? !cfg.RightHand : !cfg.LeftHand) return false;
            if (!vr.IsImmersiveActionEnabled(OffsetId)) return false;
            if (!vr.IsHandTracked(right) || vr.IsHandHeldByGrab(right)) return false;
            if (hcfg.OnlyWhenHolding && !vr.HasItemInHand(right)) return false;
            return true;
        }

        /// <summary>
        /// Bracing an item with both hands steadies it: a two-handed grip, a snapped (locked) grip and
        /// a wider hand spacing each shrink how far the item may tilt from your hands (MaxAngleDeg).
        /// Eased over DampingBlendTime so the limit closes in smoothly instead of snapping the item straight.
        /// </summary>
        private void UpdateMaxAngleScale(float dt, InertiaConfig cfg)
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
                target *= ReductionToScale(cfg.TwoHandWobbleReduction);
                if (GripLocked) target *= ReductionToScale(cfg.LockedGripWobbleReduction);

                float range = cfg.SpreadMax - cfg.SpreadMin;
                float spread = range > 1e-4f
                    ? Math.Clamp((HandSpacing - cfg.SpreadMin) / range, 0f, 1f)
                    : (HandSpacing >= cfg.SpreadMax ? 1f : 0f);
                target *= ReductionToScale(cfg.SpreadWobbleReduction * spread);
            }

            // Ease toward the target.
            float blend = cfg.DampingBlendTime <= 0 ? 1f : 1f - MathF.Exp(-dt / cfg.DampingBlendTime);
            MaxAngleScale += (target - MaxAngleScale) * blend;
        }

        public const float MaxWobbleReduction = 99f;

        /// <summary>A % reduction as a max-angle multiplier: 1 - r. 60% -> 0.4 (60 degrees becomes 24).</summary>
        public static float ReductionToScale(float percent)
        {
            float r = Math.Clamp(percent, 0f, MaxWobbleReduction) / 100f;
            return 1f - r;
        }

        /// <summary>Total max-angle reduction, %, right now.</summary>
        public float WobbleReductionPercent => (1f - Math.Clamp(MaxAngleScale, 0f, 1f)) * 100f;

        private static void Step(HandSim h, Vector3 targetPos, Quaternion targetRot, float dt, InertiaConfig cfg, float freqScale, float maxAngleScale)
        {
            // Spring stiffness from natural frequency (w = 2*pi*f): k = w^2 (per unit mass).
            float wp = 2f * MathF.PI * MathF.Max(0.1f, cfg.PositionFrequency * freqScale);
            float wr = 2f * MathF.PI * MathF.Max(0.1f, cfg.RotationFrequency * freqScale);
            int steps = Math.Clamp((int)MathF.Ceiling(dt / SubStep), 1, MaxSubSteps);
            float hdt = dt / steps;

            // Spring strength (%) scales stiffness: how hard the item is pulled back.
            // Capped so w*hdt stays below 1.8, where this integrator is stable.
            float kMax = (1.8f / hdt) * (1.8f / hdt);
            // Two-handed grip also stiffens both springs by the inverse of the max-angle cut (60% smaller angle -> 2.5x spring).
            float springScale = 1f / MathF.Max(0.01f, maxAngleScale);
            float kp = MathF.Min(wp * wp * MathF.Max(0f, cfg.LinearSpringStrength) / 100f * springScale, kMax);
            float kr = MathF.Min(wr * wr * MathF.Max(0f, cfg.AngularSpringStrength) / 100f * springScale, kMax);

            // Damping as exponential decay: amplitude *= exp(-damping * dt).
            // Frame-rate independent: velocity keeps exp(-damping) of itself per second.
            float linDecay = MathF.Exp(-MathF.Max(0f, cfg.LinearDampingRate) * hdt);
            float angDecay = MathF.Exp(-MathF.Max(0f, cfg.AngularDampingRate) * hdt);

            // Air drag (quadratic): dv/dt = -drag * |v| * v. Opposes the item's motion, so it trails the hand more the faster it moves.
            float drag = MathF.Max(0f, cfg.LinearDrag);

            // Drag torque: the same drag acts on the item's weight centre, DragLever metres out along the grip's
            // forward axis (-Z). Trailing behind the hand, it twists the item opposite to the way the hand moves.
            float lever = cfg.DragLever;
            float turnScale = MathF.Max(0f, cfg.DragTurnStrength) / 100f;
            bool dragTurn = drag > 0f && turnScale > 0f && MathF.Abs(lever) > 1e-3f;

            for (int i = 0; i < steps; i++)
            {
                // Linear: spring pull (semi-implicit Euler), then exponential damping.
                h.Vel += (targetPos - h.Pos) * (kp * hdt);
                h.Vel *= linDecay;
                if (drag > 0f)
                    h.Vel /= 1f + drag * h.Vel.Length() * hdt;   // implicit form: stable at any speed, never reverses direction
                h.Pos += h.Vel * hdt;

                // Angular: error as a rotation vector (axis * angle) from sim to target, in room axes.
                var err = RotationVector(targetRot * Quaternion.Conjugate(h.Rot));
                h.AngVel += err * (kr * hdt);
                h.AngVel *= angDecay;
                if (dragTurn) ApplyDragTorque(h, drag, lever, turnScale, hdt);
                h.Rot = Quaternion.Normalize(Exp(h.AngVel * hdt) * h.Rot);
            }

            ClampPosition(h, targetPos, cfg.MaxOffset);
            // Two-handed grip, lock and spacing shrink the max angle (maxAngleScale).
            ClampRotation(h, targetRot, cfg.MaxAngleDeg * maxAngleScale * MathF.PI / 180f);
        }

        /// <summary>
        /// Quadratic drag on the item's weight centre turned into spin. The centre's velocity is the item's
        /// velocity plus the spin carrying it round (w x r); drag a = -drag*|v|*v there gives torque r x a,
        /// and for a weight on a lever the angular acceleration is (r x a) / |r|^2.
        /// </summary>
        private static void ApplyDragTorque(HandSim h, float drag, float lever, float turnScale, float hdt)
        {
            var r = Vector3.Transform(-Vector3.UnitZ, h.Rot) * lever;   // grip -> weight centre, room space
            var vc = h.Vel + Vector3.Cross(h.AngVel, r);
            float speed = vc.Length();
            if (speed < 1e-5f) return;

            var alpha = Vector3.Cross(r, vc * (-drag * speed)) * (turnScale / (lever * lever));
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
            public Vector3 PrevTarget, HandVel;   // controller position last frame, averaged controller velocity
            public Quaternion Rot = Quaternion.Identity;
            public float Lag;
            public HandSim(bool right) { Right = right; }
        }
    }
}
