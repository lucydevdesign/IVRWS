using Vintagestory.API.Common;
using Vintagestory.API.Client;
using Vintagestory.API.MathTools;
using VRry;

namespace IVRWS.Velocity
{
    /// <summary>
    /// The only class that touches VR Story types. Its methods take and return
    /// vanilla types, so vr-ry.dll is loaded only when this class is first used
    /// (after we have checked that VR Story is enabled).
    /// </summary>
    internal sealed class VrBridge
    {
        public const int SupportedApiVersion = 1;

        private readonly VrRyModSystem vr;

        private VrBridge(VrRyModSystem vr) { this.vr = vr; }

        /// <summary>Returns null when VR Story is missing or its API version is unsupported.</summary>
        public static VrBridge? TryCreate(ICoreClientAPI capi, out int foundApiVersion)
        {
            foundApiVersion = 0;
            var sys = capi.ModLoader.GetModSystem<VrRyModSystem>();
            if (sys == null) return null;
            foundApiVersion = sys.VrApiVersion;
            return foundApiVersion == SupportedApiVersion ? new VrBridge(sys) : null;
        }

        public bool IsVrActive => vr.IsVrActive;
        public float WorldScale => vr.VrWorldScale;
        public int RecenterCount => vr.VrRecenterCount;

        public bool IsHandTracked(bool rightHand) => vr.IsVrHandTracked(rightHand);

        /// <summary>Linear m/s and angular (axis * rad/s), in room axes.</summary>
        public bool TryGetRoomVelocity(bool rightHand, Vec3f linear, Vec3f angular)
            => vr.TryGetVrHandRoomVelocity(rightHand, linear, angular);

        /// <summary>Linear blocks/s (turned with the player, scaled by world scale) and angular.</summary>
        public bool TryGetWorldVelocity(bool rightHand, Vec3f linear, Vec3f angular)
            => vr.TryGetVrHandWorldVelocity(rightHand, linear, angular);

        public bool TryGetGripWorldPosition(bool rightHand, Vec3d position, float[] rotationXyzw)
            => vr.TryGetVrGripWorldPose(rightHand, position, rotationXyzw);

        public bool TriggerHaptic(bool rightHand, float seconds, float amplitude)
            => vr.TriggerVrHapticPulse(rightHand, seconds, amplitude, 0f);

        // ---------- Drawn-hand offsets (used by the inertia sim) ----------

        public bool TryGetGripRoomPose(bool rightHand, Vec3f position, float[] rotationXyzw)
            => vr.TryGetVrGripRoomPose(rightHand, position, rotationXyzw);

        /// <summary>Offset in room metres added to the grip; rotation applied on top of the grip's, room axes.</summary>
        public bool SetHandOffset(string modId, bool rightHand, Vec3f positionOffset, float[]? rotationXyzw)
            => vr.SetVrHandOffset(modId, rightHand, positionOffset, rotationXyzw);

        public bool ClearHandOffset(string modId, bool rightHand) => vr.ClearVrHandOffset(modId, rightHand);

        public bool TryGetContactPush(bool rightHand, Vec3f push) => vr.TryGetVrHandContactPush(rightHand, push);

        public bool IsHandHeldByGrab(bool rightHand) => vr.IsVrHandHeldByGrab(rightHand);

        /// <summary>Both hands hold one item.</summary>
        public bool IsTwoHandedGrip() => vr.IsVrTwoHandedGrip();

        /// <summary>The two-handed grip has snapped/locked onto the item.</summary>
        public bool IsTwoHandedGripLocked() => vr.IsVrTwoHandedGripLocked();

        public bool HasItemInHand(bool rightHand) => vr.GetVrHandItemSlot(rightHand)?.Itemstack != null;

        /// <summary>The inventory slot whose item this VR hand holds (the hotbar slot or the offhand slot), or null.</summary>
        public ItemSlot? GetHandItemSlot(bool rightHand) => vr.GetVrHandItemSlot(rightHand);

        public bool RegisterImmersiveAction(string id, string label, string description, bool defaultOn)
            => vr.RegisterVrImmersiveAction(id, label, description, defaultOn);

        public bool IsImmersiveActionEnabled(string id) => vr.IsVrImmersiveActionEnabled(id);
    }
}
