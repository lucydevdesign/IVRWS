using System;
using System.Globalization;
using Vintagestory.API.Client;
using Vintagestory.API.Common;

namespace IVRWS.Velocity
{
    /// <summary>
    /// VR controller velocity tracking, hand inertia, the velocity HUD and the .vrvel commands.
    /// Owned by IVRWSModSystem; started from its StartClientSide.
    /// </summary>
    public sealed class VrFeatures : IDisposable
    {
        private readonly ICoreClientAPI capi;
        private readonly ILogger log;
        private VelocityTracker? tracker;
        private VelocityHud? hud;
        private InertiaRenderer? inertia;
        private InertiaConfig inertiaConfig = new InertiaConfig();
        private InertiaConfig offhandConfig = new InertiaConfig();
        private VrBridge? bridge;
        private const string ConfigFile = "ivrws-inertia.json";

        /// <summary>Latest velocity per hand. Null when VR Story isn't loaded.</summary>
        public HandVelocity? Left => tracker?.Left;
        public HandVelocity? Right => tracker?.Right;

        /// <summary>Current inertia settings (live; changes apply next frame).</summary>
        public InertiaConfig InertiaConfig => inertiaConfig;

        /// <summary>
        /// Puts the live inertia settings back to the ones given in code (IVRWSModSystem.InertiaSettings), straight away.
        /// Not saved to the config file. Used when the held item changes, before its PhysConf json is applied.
        /// </summary>
        public void ResetInertiaToDefaults() => inertiaConfig = codeSettings.Clone();

        /// <summary>
        /// Settings for the item in the offhand slot (live). Set by IVRWSModSystem.AssignWeight when the offhand item changes.
        /// Not saved: they come back from the item's PhysConf files.
        /// </summary>
        public InertiaConfig OffhandInertiaConfig => offhandConfig;

        /// <summary>Puts the offhand settings back to the ones given in code, before the offhand item's PhysConf json is applied.</summary>
        public void ResetOffhandInertiaToDefaults() => offhandConfig = codeSettings.Clone();

        /// <summary>
        /// The settings for the item a VR hand holds: the offhand settings if that hand holds the offhand slot,
        /// otherwise the main-hand settings. Goes by the slot, so it follows VR Story's left-handed mode.
        /// </summary>
        public InertiaConfig GetHandConfig(bool rightHand)
        {
            var offSlot = capi.World?.Player?.Entity?.LeftHandItemSlot;
            return offSlot != null && bridge?.GetHandItemSlot(rightHand) == offSlot ? offhandConfig : inertiaConfig;
        }

        /// <summary>Raised once per frame, on the main thread, after both hands are sampled.</summary>
        public event Action<HandVelocity, HandVelocity>? VelocityUpdated;

        private readonly InertiaConfig codeSettings;
        private readonly bool codeSettingsWin;

        /// <param name="inertiaSettings">Settings written in IVRWSModSystem.cs; also what ".vrvel inertia defaults" restores.</param>
        /// <param name="codeSettingsWin">
        /// true: inertiaSettings are applied at every start, replacing anything saved by commands.
        /// false: the saved ivrws-inertia.json wins; inertiaSettings are used only when there is no saved file.
        /// </param>
        public VrFeatures(ICoreClientAPI api, ILogger logger, InertiaConfig? inertiaSettings = null, bool codeSettingsWin = true)
        {
            capi = api;
            log = logger;
            codeSettings = (inertiaSettings ?? new InertiaConfig()).Clone();
            this.codeSettingsWin = codeSettingsWin;
        }

        /// <summary>Call from StartClientSide. Does nothing (and loads no VR Story types) without VR Story.</summary>
        public void Start()
        {
            // Check before touching any VR Story type, so a missing vr-ry.dll never gets loaded.
            if (!capi.ModLoader.IsModEnabled("vrstory"))
            {
                log.Notification("VR Story not installed; VR velocity tracking disabled.");
                return;
            }
            StartWithVr(capi);
            RegisterCommands(capi);
        }

        private void StartWithVr(ICoreClientAPI api)
        {
            bridge = VrBridge.TryCreate(api, out int apiVersion);
            if (bridge == null)
            {
                log.Warning("VR Story API version {0} not supported (need {1}); tracking disabled.",
                    apiVersion, VrBridge.SupportedApiVersion);
                return;
            }

            tracker = new VelocityTracker(api, bridge);
            tracker.Updated += (l, r) => VelocityUpdated?.Invoke(l, r);
            api.Event.RegisterRenderer(tracker, EnumRenderStage.Before, "ivrws-velocity");

            // Inertia: drawn hands lag behind the controllers via VR Story hand offsets.
            InertiaConfig? saved = null;
            if (!codeSettingsWin)
            {
                try { saved = api.LoadModConfig<InertiaConfig>(ConfigFile); }
                catch { log.Warning("Bad {0}, using the settings from IVRWSModSystem.cs.", ConfigFile); }
            }
            inertiaConfig = saved ?? codeSettings.Clone();
            offhandConfig = codeSettings.Clone();
            api.StoreModConfig(inertiaConfig, ConfigFile);
            bridge.RegisterImmersiveAction(InertiaRenderer.OffsetId, "Hand inertia",
                "Drawn hands and held items lag and swing behind your controllers.", true);
            inertia = new InertiaRenderer(bridge, () => inertiaConfig, GetHandConfig);
            api.Event.RegisterRenderer(inertia, EnumRenderStage.Before, "ivrws-inertia");

            hud = new VelocityHud(api, tracker, inertia);
            log.Notification("VR velocity tracking started.");
        }

        private void RegisterCommands(ICoreClientAPI api)
        {
            var parsers = api.ChatCommands.Parsers;
            var root = api.ChatCommands.Create("vrvel");
            root
                .WithDescription("VR controller velocity tracker")
                .BeginSubCommand("hud")
                    .WithDescription("Show or hide the velocity HUD")
                    .HandleWith(_ => Need(() =>
                    {
                        if (hud!.IsOpened()) { hud.TryClose(); return "HUD hidden."; }
                        hud.TryOpen(); return "HUD shown.";
                    }))
                .EndSubCommand()
                .BeginSubCommand("reset")
                    .WithDescription("Reset peak speeds")
                    .HandleWith(_ => Need(() => { tracker!.ResetPeaks(); return "Peaks reset."; }))
                .EndSubCommand()
                .BeginSubCommand("log")
                    .WithDescription("Start or stop CSV logging of every frame")
                    .HandleWith(_ => Need(() =>
                    {
                        if (tracker!.IsLogging) { tracker.StopLogging(); return "Logging stopped: " + tracker.LogPath; }
                        return "Logging to " + tracker.StartLogging();
                    }))
                .EndSubCommand()
                .BeginSubCommand("haptic")
                    .WithDescription("Buzz when a hand passes this speed in m/s (0 = off)")
                    .WithArgs(parsers.Float("speed"))
                    .HandleWith(args => Need(() =>
                    {
                        tracker!.HapticThreshold = (float)args[0];
                        return tracker.HapticThreshold > 0
                            ? "Haptic tick above " + tracker.HapticThreshold.ToString("F2", CultureInfo.InvariantCulture) + " m/s."
                            : "Haptic tick off.";
                    }))
                .EndSubCommand()
                .BeginSubCommand("print")
                    .WithDescription("Print current and peak speeds to chat")
                    .HandleWith(_ => Need(() =>
                        $"L {Fmt(tracker!.Left)} | R {Fmt(tracker.Right)}"))
                .EndSubCommand();

            RegisterInertiaCommands(root, parsers);
            RegisterOffhandCommands(root, parsers);

            RequireOp(root);
        }

        /// <summary>
        /// Only OPs (players whose role has the controlserver privilege, e.g. admin; always you in
        /// singleplayer) may use the command. Set on the root and every subcommand so none slips through.
        /// Used for .vrvel and .ivrws.
        /// </summary>
        internal static void RequireOp(IChatCommand cmd)
        {
            cmd.RequiresPrivilege(Vintagestory.API.Server.Privilege.controlserver);
            foreach (var sub in cmd.Subcommands) RequireOp(sub);
        }

        /// <summary>One adjustable number: command name, help, range, and how to read/write it.</summary>
        private sealed record NumSetting(string Name, string Help, float Min, float Max,
            System.Func<InertiaConfig, float> Get, Action<InertiaConfig, float> Set, string Unit = "");

        private static readonly NumSetting[] NumSettings =
        {
            new("freq", "Position spring frequency, Hz (lower = heavier, more lag)", 0.2f, 40f,
                c => c.PositionFrequency, (c, v) => c.PositionFrequency = v),
            new("rotfreq", "Rotation spring frequency, Hz", 0.2f, 40f,
                c => c.RotationFrequency, (c, v) => c.RotationFrequency = v),
            new("linspring", "How hard the item is pulled back to your hand, % (100 = normal)", 0f, 1000f,
                c => c.LinearSpringStrength, (c, v) => c.LinearSpringStrength = v, "%"),
            new("angspring", "How hard the item is turned back to your hand's angle, % (100 = normal)", 0f, 1000f,
                c => c.AngularSpringStrength, (c, v) => c.AngularSpringStrength = v, "%"),
            new("lindamp", "Linear damping per second: velocity *= exp(-lindamp * dt). Higher = settles faster, lower = wobbly", 0f, 300f,
                c => c.LinearDampingRate, (c, v) => c.LinearDampingRate = v),
            new("angdamp", "Angular damping per second: angular velocity *= exp(-angdamp * dt)", 0f, 300f,
                c => c.AngularDampingRate, (c, v) => c.AngularDampingRate = v),
            new("drag", "Air drag per metre (0 = off): fast moves make the item trail further behind your hand", 0f, 100f,
                c => c.LinearDrag, (c, v) => c.LinearDrag = v),
            new("draglever", "Distance from grip to the item's weight centre along your hand, m (0 = drag doesn't rotate it)", -2f, 2f,
                c => c.DragLever, (c, v) => c.DragLever = v, " m"),
            new("dragturn", "How strongly drag twists the item against your hand's motion, % (100 = physical)", 0f, 1000f,
                c => c.DragTurnStrength, (c, v) => c.DragTurnStrength = v, "%"),
            new("momentum", "When your hand slows, % of the lost speed that pushes the item on the way it was moving (0 = off)", 0f, 300f,
                c => c.MomentumStrength, (c, v) => c.MomentumStrength = v, "%"),
            new("momentumturn", "How much the momentum push also tips the item the way it was moving, % (100 = physical, 0 = off)", 0f, 1000f,
                c => c.MomentumTurnStrength, (c, v) => c.MomentumTurnStrength = v, "%"),
            new("momentumsmooth", "Seconds of hand movement averaged for momentum (higher = ignores more jitter, pushes later)", 0f, 0.5f,
                c => c.MomentumSmoothing, (c, v) => c.MomentumSmoothing = v, " s"),
            new("twohand", "% smaller max angle (and stronger springs) while gripping with both hands (0-99)", 0f, InertiaRenderer.MaxWobbleReduction,
                c => c.TwoHandWobbleReduction, (c, v) => c.TwoHandWobbleReduction = v, "%"),
            new("locked", "% smaller max angle again when the two-handed grip snaps/locks on (0-99)", 0f, InertiaRenderer.MaxWobbleReduction,
                c => c.LockedGripWobbleReduction, (c, v) => c.LockedGripWobbleReduction = v, "%"),
            new("spreadmin", "Hand spacing (m) below which spacing doesn't shrink the max angle", 0f, 2f,
                c => c.SpreadMin, (c, v) => c.SpreadMin = v),
            new("spreadmax", "Hand spacing (m) at which spacing shrinks the max angle fully", 0f, 2f,
                c => c.SpreadMax, (c, v) => c.SpreadMax = v),
            new("spread", "% smaller max angle at full hand spacing (scales from spreadmin to spreadmax, 0-99)", 0f, InertiaRenderer.MaxWobbleReduction,
                c => c.SpreadWobbleReduction, (c, v) => c.SpreadWobbleReduction = v, "%"),
            new("dampblend", "Seconds the max angle takes to ease to a new grip/spacing value", 0f, 2f,
                c => c.DampingBlendTime, (c, v) => c.DampingBlendTime = v),
            new("held", "Frequency multiplier while holding an item (lower = heavier)", 0.1f, 3f,
                c => c.HeldItemFrequencyScale, (c, v) => c.HeldItemFrequencyScale = v),
            new("maxoffset", "Largest positional lag, metres (VR Story caps offsets at 1 m)", 0f, 1f,
                c => c.MaxOffset, (c, v) => c.MaxOffset = v),
            new("maxangle", "Largest rotational lag, degrees", 0f, 180f,
                c => c.MaxAngleDeg, (c, v) => c.MaxAngleDeg = v),
        };

        private void RegisterInertiaCommands(IChatCommand root, CommandArgumentParsers parsers)
        {
            var cmd = root.BeginSubCommand("inertia")
                .WithDescription("Hand inertia simulation. No argument = show all settings")
                .HandleWith(_ => Need(InertiaStatus));

            foreach (var s in NumSettings)
            {
                var setting = s;
                var defaults = codeSettings;
                cmd.BeginSubCommand(setting.Name)
                    .WithDescription(string.Format(CultureInfo.InvariantCulture, "{0}. Default {1:0.###}, range {2:0.###}-{3:0.###}",
                        setting.Help, setting.Get(defaults), setting.Min, setting.Max))
                    .WithArgs(parsers.Float("value"))
                    .HandleWith(a => Need(() => SetCfg(c => setting.Set(c, Math.Clamp((float)a[0], setting.Min, setting.Max)))))
                    .EndSubCommand();
            }

            cmd.BeginSubCommand("spring")
                    .WithDescription("Set linear and angular spring strength (%) together")
                    .WithArgs(parsers.Float("percent"))
                    .HandleWith(a => Need(() => SetCfg(c => c.LinearSpringStrength = c.AngularSpringStrength = Math.Clamp((float)a[0], 0f, 1000f))))
                .EndSubCommand();
                        cmd.BeginSubCommand("damp")
                    .WithDescription("Set linear and angular damping (per second) together")
                    .WithArgs(parsers.Float("ratio"))
                    .HandleWith(a => Need(() => SetCfg(c => c.LinearDampingRate = c.AngularDampingRate = Math.Clamp((float)a[0], 0f, 300f))))
                .EndSubCommand()
                .BeginSubCommand("toggle")
                    .WithDescription("Turn inertia on or off")
                    .HandleWith(_ => Need(() => SetCfg(c => c.Enabled = !c.Enabled)))
                .EndSubCommand()
                .BeginSubCommand("hands")
                    .WithDescription("Which hands lag: both, left, right")
                    .WithArgs(parsers.WordRange("which", "both", "left", "right"))
                    .HandleWith(a => Need(() => SetCfg(c =>
                    {
                        string w = (string)a[0];
                        c.LeftHand = w != "right";
                        c.RightHand = w != "left";
                    })))
                .EndSubCommand()
                .BeginSubCommand("holding")
                    .WithDescription("Toggle: only lag hands that hold an item")
                    .HandleWith(_ => Need(() => SetCfg(c => c.OnlyWhenHolding = !c.OnlyWhenHolding)))
                .EndSubCommand()
                .BeginSubCommand("defaults")
                    .WithDescription("Restore the inertia settings written in IVRWSModSystem.cs")
                    .HandleWith(_ => Need(() => { inertiaConfig = codeSettings.Clone(); return SetCfg(_ => { }); }))
                .EndSubCommand();
            cmd.EndSubCommand();
        }

        /// <summary>
        /// ".vrvel offhand ...": the same number settings as ".vrvel inertia", for the item in the offhand.
        /// Lasts until the offhand item changes (then its PhysConf files are applied again); ".ivrws export" saves them along with the main hand.
        /// </summary>
        private void RegisterOffhandCommands(IChatCommand root, CommandArgumentParsers parsers)
        {
            var cmd = root.BeginSubCommand("offhand")
                .WithDescription("Inertia settings for the offhand item. No argument = show them")
                .HandleWith(_ => Need(OffhandStatus));

            foreach (var s in NumSettings)
            {
                var setting = s;
                cmd.BeginSubCommand(setting.Name)
                    .WithDescription(string.Format(CultureInfo.InvariantCulture, "Offhand: {0}. Range {1:0.###}-{2:0.###}",
                        setting.Help, setting.Min, setting.Max))
                    .WithArgs(parsers.Float("value"))
                    .HandleWith(a => Need(() => { setting.Set(offhandConfig, Math.Clamp((float)a[0], setting.Min, setting.Max)); return OffhandStatus(); }))
                    .EndSubCommand();
            }

            cmd.BeginSubCommand("spring")
                    .WithDescription("Offhand: set linear and angular spring strength (%) together")
                    .WithArgs(parsers.Float("percent"))
                    .HandleWith(a => Need(() => { offhandConfig.LinearSpringStrength = offhandConfig.AngularSpringStrength = Math.Clamp((float)a[0], 0f, 1000f); return OffhandStatus(); }))
                .EndSubCommand()
                .BeginSubCommand("damp")
                    .WithDescription("Offhand: set linear and angular damping (per second) together")
                    .WithArgs(parsers.Float("ratio"))
                    .HandleWith(a => Need(() => { offhandConfig.LinearDampingRate = offhandConfig.AngularDampingRate = Math.Clamp((float)a[0], 0f, 300f); return OffhandStatus(); }))
                .EndSubCommand()
                .BeginSubCommand("defaults")
                    .WithDescription("Offhand: restore the inertia settings written in IVRWSModSystem.cs")
                    .HandleWith(_ => Need(() => { offhandConfig = codeSettings.Clone(); return OffhandStatus(); }))
                .EndSubCommand();
            cmd.EndSubCommand();
        }

        private string OffhandStatus()
        {
            var sb = new System.Text.StringBuilder("Offhand inertia (on/off, hands and two-handed settings follow .vrvel inertia)");
            foreach (var s in NumSettings)
                sb.AppendFormat(CultureInfo.InvariantCulture, "\n  {0} = {1:0.###}{2}", s.Name, s.Get(offhandConfig), s.Unit);
            return sb.ToString();
        }

        private string SetCfg(Action<InertiaConfig> change)
        {
            change(inertiaConfig);
            capi.StoreModConfig(inertiaConfig, ConfigFile);
            return InertiaStatus();
        }

        private string InertiaStatus()
        {
            var c = inertiaConfig;
            string hands = c.LeftHand && c.RightHand ? "both" : c.LeftHand ? "left" : c.RightHand ? "right" : "none";
            var sb = new System.Text.StringBuilder();
            sb.AppendFormat("Inertia {0}, hands {1}{2}", c.Enabled ? "ON" : "OFF", hands,
                c.OnlyWhenHolding ? " (holding only)" : "");
            foreach (var s in NumSettings)
                sb.AppendFormat(CultureInfo.InvariantCulture, "\n  {0} = {1:0.###}{2}", s.Name, s.Get(c), s.Unit);
            return sb.ToString();
        }

        private static string Fmt(HandVelocity h) => !h.Valid
            ? "not tracked"
            : string.Format(CultureInfo.InvariantCulture, "{0:F2} m/s (peak {1:F2}), {2:F1} rad/s",
                h.Speed, h.PeakSpeed, h.AngularSpeed);

        private TextCommandResult Need(Func<string> action) => tracker == null
            ? TextCommandResult.Error("VR velocity tracking is not running (VR Story missing or unsupported).")
            : TextCommandResult.Success(action());

        public void Dispose()
        {
            if (tracker != null) capi.Event.UnregisterRenderer(tracker, EnumRenderStage.Before);
            if (inertia != null) capi.Event.UnregisterRenderer(inertia, EnumRenderStage.Before);
            inertia?.Dispose();
            tracker?.Dispose();
            hud?.Dispose();
        }
    }
}
