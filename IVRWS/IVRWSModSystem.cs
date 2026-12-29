using System.Numerics;
using System.Transactions;
using System;
using Vintagestory.API.Common;
using Vintagestory.API.Client;
using Vintagestory.API.Config;
using VRry;
using System.Runtime.CompilerServices;
using Vintagestory.API.MathTools;
using IVRWS.Velocity;
namespace IVRWS;

public enum MaterialType //list of current materials 
{
    MAT_GENERIC,
    MAT_SCRAP,
    MAT_STONE,
    MAT_COPPER,
    MAT_TINBRONZE,
    MAT_BIZMUTHBRONZE,
    MAT_BLACKBRONZE,
    MAT_IRON,
    MAT_METIRON,
    MAT_STEEL,
    MAT_GOLD,
    MAT_SILVER
} 

public enum ItemType
{
    ITEM_GENERIC,
    ITEM_STONESPEAR,
    ITEM_METALSPEAR,
    ITEM_FALX,
    ITEM_FELLINGAXE,
    ITEM_SMITHINGHAMMER,
    ITEM_HOE,
    ITEM_SHOVEL,
    ITEM_KNIFE,
    ITEM_AXE,             // any other axe (bearded, battle, bardiche, dane, double, scrap)
    ITEM_SWORD,           // blades other than the falx
    ITEM_CLUB,            // clubs, maces, mauls, warhammers
    ITEM_PICKAXE,
    ITEM_SCYTHE,
    ITEM_SAW,
    ITEM_CHISEL,
    ITEM_CLEAVER,
    ITEM_SHEARS,
    ITEM_PROSPECTINGPICK,

    // Weapons in 1.23.0-pre.3 (item code in the comment)
    ITEM_BEARDEDAXE,          // axe-bearded
    ITEM_BATTLEAXE,           // axe-battle
    ITEM_BARDICHE,            // axe-bardiche
    ITEM_DANEAXE,             // axe-dane
    ITEM_DOUBLEAXE,           // axe-double
    ITEM_SCRAPAXE,            // axe-scrap
    ITEM_ARMINGSWORD,         // blade-arming
    ITEM_FALCHION,            // blade-falchion
    ITEM_GREATSWORD,          // blade-greatsword
    ITEM_KATANA,              // blade-katana
    ITEM_KOPIS,               // blade-kopis
    ITEM_RHOMPHAIA,           // blade-rhomphaia
    ITEM_SABRE,               // blade-sabre
    ITEM_SHORTSWORD,          // blade-short
    ITEM_SIDESWORD,           // blade-sidesword
    ITEM_BLACKGUARDSWORD,     // blade-blackguard
    ITEM_LONGSWORD,           // blade-longsword
    ITEM_FORLORNSWORD,        // blade-forlorn
    ITEM_SCRAPBLADE,          // blade-scrap
    ITEM_GLADIUS,             // blade-gladius
    ITEM_CLAYMORE,            // blade-claymore
    ITEM_MACUAHUITL,          // blade-macuahuitl1/2
    ITEM_SCRAPCLUB,           // club-scrap
    ITEM_SCRAPMACE,           // club-scrapmace
    ITEM_FLANGEDMACE,         // club-flanged
    ITEM_MACE,                // club-mace
    ITEM_MAUL,                // club-maul
    ITEM_STUDDEDCLUB,         // club-studded
    ITEM_WARHAMMER,           // club-warhammer
    ITEM_MORNINGSTAR,         // club-morningstar
    ITEM_SPIKEDCLUB,          // club-spiked
    ITEM_SCRAPSPEAR,          // spear-scrap
    ITEM_BOARSPEAR,           // spear-boar
    ITEM_VOULGE,              // spear-voulge
    ITEM_WARFORK,             // spear-fork
    ITEM_RANSEUR,             // spear-ranseur
    ITEM_DAGGER,              // knife-dagger
    ITEM_STILETTO,            // knife-stiletto
    ITEM_KHANJAR,             // knife-khanjar
    ITEM_BASELARD,            // knife-baselard
    ITEM_BOW,                 // bow-*
    ITEM_SLING,               // sling
    ITEM_SHIELD               // shield-*
} 
public class ItemHandler
{
    public string CurrentItemID = "";
    public ItemType CurrentItemType = ItemType.ITEM_GENERIC; //references the current Item type such as a knife or axe
    public MaterialType CurrentMaterial = MaterialType.MAT_GENERIC; //references the current material e.g copper, bronze etc...
    public float CurrentCharacterStrength = 0.0f; //Player Strength is changed by chosen 
}

public class IVRWSModSystem : ModSystem
{
    public ICoreAPI API;
    public ICoreClientAPI capi;

    private InventoryBase hotbar;
    
    public static VrRyModSystem vr;

    /// <summary>Controller velocity tracking and hand inertia (see Velocity/). Null on the server.</summary>
    public VrFeatures? VrFeatures { get; private set; }

    // ---------------- Hand inertia settings ----------------
    // Change these to tune the inertia. Commands (.vrvel inertia ...) can still adjust them in-game,
    // and ".vrvel inertia defaults" goes back to these values.

    /// <summary>
    /// true: the values below are applied every time the game starts (in-game changes last until restart).
    /// false: settings saved in-game (ModConfig/ivrws-inertia.json) win; the values below are only the starting point.
    /// </summary>
    public const bool InertiaSettingsFromCode = true;

    // ---------------- Chat output ----------------
    /// <summary>Default for IVRWS's own chat messages (held item, "is running"). ".ivrws debug" toggles it in-game and saves the choice.</summary>
    public const bool ChatOutputDefault = false;

    private const string ClientConfigFile = "ivrws-client.json";
    private IVRWSClientConfig clientConfig = new IVRWSClientConfig();

    /// <summary>Whether IVRWS prints its own messages to chat. Command replies are always shown.</summary>
    public bool ChatOutput => clientConfig.ChatOutput;

    /// <summary>Prints an IVRWS message to chat, unless chat output is turned off.</summary>
    private void Chat(string message)
    {
        if (ChatOutput) capi?.ShowChatMessage(message);
    }

    public static readonly InertiaConfig InertiaSettings = new InertiaConfig
    {
        Enabled = true,
        LeftHand = true,
        RightHand = true,
        OnlyWhenHolding = true,          // only lag hands that hold an item

        // Springs: lower Hz = heavier, more lag
        PositionFrequency = 6f,           // Hz
        RotationFrequency = 7f,           // Hz
        HeldItemFrequencyScale = 0.75f,   // frequency multiplier while holding an item

        // Spring strength, %: how hard the item is pulled back (100 = normal, 200 = twice as hard)
        LinearSpringStrength = 100f,      // position
        AngularSpringStrength = 100f,     // rotation

        // Damping: velocity *= exp(-rate * dt), per second
        LinearDampingRate = 50f,
        AngularDampingRate = 60f,

        // Air drag, per metre (0 = off): the faster the hand moves, the further the item trails behind it
        LinearDrag = 2f,
        DragLever = 0.3f,                 // m: grip to the item's weight centre (drag there twists the item back)
        DragTurnStrength = 100f,          // %: how strongly drag rotates the item (0 = off)

        // Wobble reduction, % (0 = no effect, 99 = max). They stack, and apply to position and rotation damping.
        TwoHandWobbleReduction = 60f,     // both hands gripping one item
        LockedGripWobbleReduction = 33f,  // extra when the two-handed grip snaps on
        SpreadWobbleReduction = 67f,      // extra at full hand spacing
        SpreadMin = 0.15f,                // m: spacing where the spread bonus starts
        SpreadMax = 0.7f,                 // m: spacing where it is full
        DampingBlendTime = 0.15f,         // s: how fast damping eases to a new value

        // Limits
        MaxOffset = 0.25f,                // m
        MaxAngleDeg = 60f,                // degrees
    };
    /// <summary>
    /// Sets the live inertia damping for the held item: the type sets the base values, then the material adjusts them.
    /// Called by CheckHeldItem whenever the held item changes. Overrides ".vrvel inertia lindamp/angdamp" until the next change.
    /// </summary>
    void AssignWeight(ItemType Type , MaterialType Material)
    {
        // The config the inertia renderer reads every frame (InertiaSettings is only the starting point).
        InertiaConfig? cfg = VrFeatures?.InertiaConfig;
        if (cfg == null) return; // server side, or VR features not started

      
        switch (Type) //Assign item linear and angular damping rate based on the item type
        {
            case ItemType.ITEM_GENERIC:
            capi.TriggerChatMessage(".vrvel inertia defaults");
            break;

            case ItemType.ITEM_STONESPEAR:
            cfg.AngularDampingRate = 20f;
            cfg.LinearDampingRate = 10f;
            cfg.AngularSpringStrength = 50f;
            cfg.LinearSpringStrength = 50f;
            break;

            case ItemType.ITEM_METALSPEAR:
            cfg.AngularDampingRate = 20f;
            cfg.LinearDampingRate = 13f;
            cfg.AngularSpringStrength = 30f;
            cfg.LinearSpringStrength = 30f;
            break;

            case ItemType.ITEM_FALX:
            cfg.AngularDampingRate = 60f;
            cfg.LinearDampingRate = 50f;
            break;

            case ItemType.ITEM_FELLINGAXE:
            cfg.AngularDampingRate = 60f;
            cfg.LinearDampingRate = 50f;
            break;

            case ItemType.ITEM_SMITHINGHAMMER:
            cfg.AngularDampingRate = 60f;
            cfg.LinearDampingRate = 50f;
            break;

            case ItemType.ITEM_HOE:
            cfg.AngularDampingRate = 60f;
            cfg.LinearDampingRate = 50f;
            break;

            case ItemType.ITEM_SHOVEL:
            cfg.AngularDampingRate = 60f;
            cfg.LinearDampingRate = 50f;
            break;

            case ItemType.ITEM_KNIFE:
            cfg.AngularDampingRate = 60f;
            cfg.LinearDampingRate = 50f;
            break;

            case ItemType.ITEM_AXE:
            cfg.AngularDampingRate = 60f;
            cfg.LinearDampingRate = 50f;
            break;

            case ItemType.ITEM_SWORD:
            cfg.AngularDampingRate = 60f;
            cfg.LinearDampingRate = 50f;
            break;

            case ItemType.ITEM_CLUB:
            cfg.AngularDampingRate = 60f;
            cfg.LinearDampingRate = 50f;
            break;

            case ItemType.ITEM_PICKAXE:
            cfg.AngularDampingRate = 60f;
            cfg.LinearDampingRate = 50f;
            break;

            case ItemType.ITEM_SCYTHE:
            cfg.AngularDampingRate = 60f;
            cfg.LinearDampingRate = 50f;
            break;

            case ItemType.ITEM_SAW:
            cfg.AngularDampingRate = 60f;
            cfg.LinearDampingRate = 50f;
            break;

            case ItemType.ITEM_CHISEL:
            cfg.AngularDampingRate = 60f;
            cfg.LinearDampingRate = 50f;
            break;

            case ItemType.ITEM_CLEAVER:
            cfg.AngularDampingRate = 60f;
            cfg.LinearDampingRate = 50f;
            break;

            case ItemType.ITEM_SHEARS:
            cfg.AngularDampingRate = 60f;
            cfg.LinearDampingRate = 50f;
            break;

            case ItemType.ITEM_PROSPECTINGPICK:
            cfg.AngularDampingRate = 60f;
            cfg.LinearDampingRate = 50f;
            break;

            // ---- 1.23 weapons ----
            case ItemType.ITEM_BEARDEDAXE:
            cfg.AngularDampingRate = 60f;
            cfg.LinearDampingRate = 50f;
            break;

            case ItemType.ITEM_BATTLEAXE:
            cfg.AngularDampingRate = 60f;
            cfg.LinearDampingRate = 50f;
            break;

            case ItemType.ITEM_BARDICHE:
            cfg.AngularDampingRate = 60f;
            cfg.LinearDampingRate = 50f;
            break;

            case ItemType.ITEM_DANEAXE:
            cfg.AngularDampingRate = 60f;
            cfg.LinearDampingRate = 50f;
            break;

            case ItemType.ITEM_DOUBLEAXE:
            cfg.AngularDampingRate = 60f;
            cfg.LinearDampingRate = 50f;
            break;

            case ItemType.ITEM_SCRAPAXE:
            cfg.AngularDampingRate = 60f;
            cfg.LinearDampingRate = 50f;
            break;

            case ItemType.ITEM_ARMINGSWORD:
            cfg.AngularDampingRate = 60f;
            cfg.LinearDampingRate = 50f;
            break;

            case ItemType.ITEM_FALCHION:
            cfg.AngularDampingRate = 60f;
            cfg.LinearDampingRate = 50f;
            break;

            case ItemType.ITEM_GREATSWORD:
            cfg.AngularDampingRate = 60f;
            cfg.LinearDampingRate = 50f;
            break;

            case ItemType.ITEM_KATANA:
            cfg.AngularDampingRate = 60f;
            cfg.LinearDampingRate = 50f;
            break;

            case ItemType.ITEM_KOPIS:
            cfg.AngularDampingRate = 60f;
            cfg.LinearDampingRate = 50f;
            break;

            case ItemType.ITEM_RHOMPHAIA:
            cfg.AngularDampingRate = 60f;
            cfg.LinearDampingRate = 50f;
            break;

            case ItemType.ITEM_SABRE:
            cfg.AngularDampingRate = 60f;
            cfg.LinearDampingRate = 50f;
            break;

            case ItemType.ITEM_SHORTSWORD:
            cfg.AngularDampingRate = 60f;
            cfg.LinearDampingRate = 50f;
            break;

            case ItemType.ITEM_SIDESWORD:
            cfg.AngularDampingRate = 60f;
            cfg.LinearDampingRate = 50f;
            break;

            case ItemType.ITEM_BLACKGUARDSWORD:
            cfg.AngularDampingRate = 60f;
            cfg.LinearDampingRate = 50f;
            break;

            case ItemType.ITEM_LONGSWORD:
            cfg.AngularDampingRate = 60f;
            cfg.LinearDampingRate = 50f;
            break;

            case ItemType.ITEM_FORLORNSWORD:
            cfg.AngularDampingRate = 60f;
            cfg.LinearDampingRate = 50f;
            break;

            case ItemType.ITEM_SCRAPBLADE:
            cfg.AngularDampingRate = 60f;
            cfg.LinearDampingRate = 50f;
            break;

            case ItemType.ITEM_GLADIUS:
            cfg.AngularDampingRate = 60f;
            cfg.LinearDampingRate = 50f;
            break;

            case ItemType.ITEM_CLAYMORE:
            cfg.AngularDampingRate = 60f;
            cfg.LinearDampingRate = 50f;
            break;

            case ItemType.ITEM_MACUAHUITL:
            cfg.AngularDampingRate = 60f;
            cfg.LinearDampingRate = 50f;
            break;

            case ItemType.ITEM_SCRAPCLUB:
            cfg.AngularDampingRate = 60f;
            cfg.LinearDampingRate = 50f;
            break;

            case ItemType.ITEM_SCRAPMACE:
            cfg.AngularDampingRate = 60f;
            cfg.LinearDampingRate = 50f;
            break;

            case ItemType.ITEM_FLANGEDMACE:
            cfg.AngularDampingRate = 60f;
            cfg.LinearDampingRate = 50f;
            break;

            case ItemType.ITEM_MACE:
            cfg.AngularDampingRate = 60f;
            cfg.LinearDampingRate = 50f;
            break;

            case ItemType.ITEM_MAUL:
            cfg.AngularDampingRate = 60f;
            cfg.LinearDampingRate = 50f;
            break;

            case ItemType.ITEM_STUDDEDCLUB:
            cfg.AngularDampingRate = 60f;
            cfg.LinearDampingRate = 50f;
            break;

            case ItemType.ITEM_WARHAMMER:
            cfg.AngularDampingRate = 60f;
            cfg.LinearDampingRate = 50f;
            break;

            case ItemType.ITEM_MORNINGSTAR:
            cfg.AngularDampingRate = 60f;
            cfg.LinearDampingRate = 50f;
            break;

            case ItemType.ITEM_SPIKEDCLUB:
            cfg.AngularDampingRate = 60f;
            cfg.LinearDampingRate = 50f;
            break;

            case ItemType.ITEM_SCRAPSPEAR:
            cfg.AngularDampingRate = 60f;
            cfg.LinearDampingRate = 50f;
            break;

            case ItemType.ITEM_BOARSPEAR:
            cfg.AngularDampingRate = 60f;
            cfg.LinearDampingRate = 50f;
            break;

            case ItemType.ITEM_VOULGE:
            cfg.AngularDampingRate = 60f;
            cfg.LinearDampingRate = 50f;
            break;

            case ItemType.ITEM_WARFORK:
            cfg.AngularDampingRate = 60f;
            cfg.LinearDampingRate = 50f;
            break;

            case ItemType.ITEM_RANSEUR:
            cfg.AngularDampingRate = 60f;
            cfg.LinearDampingRate = 50f;
            break;

            case ItemType.ITEM_DAGGER:
            cfg.AngularDampingRate = 60f;
            cfg.LinearDampingRate = 50f;
            break;

            case ItemType.ITEM_STILETTO:
            cfg.AngularDampingRate = 60f;
            cfg.LinearDampingRate = 50f;
            break;

            case ItemType.ITEM_KHANJAR:
            cfg.AngularDampingRate = 60f;
            cfg.LinearDampingRate = 50f;
            break;

            case ItemType.ITEM_BASELARD:
            cfg.AngularDampingRate = 60f;
            cfg.LinearDampingRate = 50f;
            break;

            case ItemType.ITEM_BOW:
            cfg.AngularDampingRate = 60f;
            cfg.LinearDampingRate = 50f;
            break;

            case ItemType.ITEM_SLING:
            cfg.AngularDampingRate = 60f;
            cfg.LinearDampingRate = 50f;
            break;

            case ItemType.ITEM_SHIELD:
            cfg.AngularDampingRate = 60f;
            cfg.LinearDampingRate = 50f;
            break;

            default:
            capi.TriggerChatMessage(".vrvel inertia defaults");
            break;
        }

        switch (Material) //adjust the type values based on the material
        {
            case MaterialType.MAT_GENERIC:
            cfg.AngularDampingRate = cfg.AngularDampingRate - 0;
            cfg.LinearDampingRate = cfg.LinearDampingRate - 0;
            break;

            case MaterialType.MAT_SCRAP:
            cfg.AngularDampingRate = cfg.AngularDampingRate - 0;
            cfg.LinearDampingRate = cfg.LinearDampingRate - 0;
            break;

            case MaterialType.MAT_STONE:
            cfg.AngularDampingRate = cfg.AngularDampingRate - 0;
            cfg.LinearDampingRate = cfg.LinearDampingRate - 0;
            break;

            case MaterialType.MAT_COPPER:
            cfg.AngularDampingRate = cfg.AngularDampingRate - 0;
            cfg.LinearDampingRate = cfg.LinearDampingRate - 0;
            break;

            case MaterialType.MAT_TINBRONZE:
            cfg.AngularDampingRate = cfg.AngularDampingRate - 0;
            cfg.LinearDampingRate = cfg.LinearDampingRate - 0;
            break;

            case MaterialType.MAT_BIZMUTHBRONZE:
            cfg.AngularDampingRate = cfg.AngularDampingRate - 0;
            cfg.LinearDampingRate = cfg.LinearDampingRate - 0;
            break;

            case MaterialType.MAT_BLACKBRONZE:
            cfg.AngularDampingRate = cfg.AngularDampingRate - 0;
            cfg.LinearDampingRate = cfg.LinearDampingRate - 0;
            break;

            case MaterialType.MAT_IRON:
            cfg.AngularDampingRate = cfg.AngularDampingRate - 0;
            cfg.LinearDampingRate = cfg.LinearDampingRate - 0;
            break;

            case MaterialType.MAT_METIRON:
            cfg.AngularDampingRate = cfg.AngularDampingRate - 0;
            cfg.LinearDampingRate = cfg.LinearDampingRate - 0;
            break;

            case MaterialType.MAT_STEEL:
            cfg.AngularDampingRate = cfg.AngularDampingRate - 0;
            cfg.LinearDampingRate = cfg.LinearDampingRate - 0;
            break;

            case MaterialType.MAT_GOLD:
            cfg.AngularDampingRate = cfg.AngularDampingRate - 0;
            cfg.LinearDampingRate = cfg.LinearDampingRate - 0;
            break;

            case MaterialType.MAT_SILVER:
            cfg.AngularDampingRate = cfg.AngularDampingRate - 0;
            cfg.LinearDampingRate = cfg.LinearDampingRate - 0;
            break;

            default:
            cfg.AngularDampingRate = cfg.AngularDampingRate - 0;
            cfg.LinearDampingRate = cfg.LinearDampingRate - 0;
            break;
        }

        
    }



    public override void Start(ICoreAPI api)
    {
        base.Start(api);
        this.API = api;
   
        
    }

        // Remembers the last item we reported, so we only announce real changes.
        private string lastKey;

        /// <summary>The numeric ID of the item in hand right now, or null if empty.</summary>
        public int? CurrentItemId { get; private set; }

        /// <summary>The stable text code of the item in hand, e.g. "game:axe-flint", or null if empty.</summary>
        public string CurrentItemCode { get; private set; }

        /// <summary>The held item's id, type and material. Type/material are GENERIC when empty or unknown.</summary>
        public ItemHandler HeldItem { get; } = new ItemHandler();

        /// <summary>Kind of item in hand (axe, spear, hammer...), ITEM_GENERIC if empty or not recognised.</summary>
        public ItemType CurrentItemType => HeldItem.CurrentItemType;

        /// <summary>Material of the item in hand, MAT_GENERIC if empty or not recognised.</summary>
        public MaterialType CurrentMaterial => HeldItem.CurrentMaterial;

        /// <summary>Other code (or other mods) can subscribe to this to react to changes.</summary>
        public event Action<ItemStack> HeldItemChanged;

        public override bool ShouldLoad(EnumAppSide side) => side == EnumAppSide.Client;

        public override void StartClientSide(ICoreClientAPI api)
        {
            capi = api;

            // Saved chat on/off (falls back to ChatOutputDefault the first time).
            try { clientConfig = api.LoadModConfig<IVRWSClientConfig>(ClientConfigFile) ?? new IVRWSClientConfig { ChatOutput = ChatOutputDefault }; }
            catch { clientConfig = new IVRWSClientConfig { ChatOutput = ChatOutputDefault }; }
            api.StoreModConfig(clientConfig, ClientConfigFile);
            RegisterChatCommand(api);

            // 1) Player spawn. This fires for EVERY player entity your client sees,
            //    so we check it's actually you before doing anything.
            api.Event.PlayerEntitySpawn += OnPlayerSpawn;

            // 2) You switched to a different hotbar slot.
            api.Event.AfterActiveSlotChanged += OnActiveSlotChanged;

            // 3) Controller velocity tracking + hand inertia (needs VR Story; does nothing without it).
            VrFeatures = new VrFeatures(api, Mod.Logger, InertiaSettings, InertiaSettingsFromCode);
            VrFeatures.Start();


            
        }

 

        /// <summary>".ivrws debug" toggles IVRWS chat messages; ".ivrws debug on|off" sets them.</summary>
        private void RegisterChatCommand(ICoreClientAPI api)
        {
            api.ChatCommands.Create("ivrws")
                .WithDescription("Immersive VR Weight Sim settings")
                .BeginSubCommand("debug")
                    .WithDescription("Turn IVRWS debug chat messages on or off (no argument toggles)")
                    .WithArgs(api.ChatCommands.Parsers.OptionalWord("on|off"))
                    .HandleWith(args =>
                    {
                        string? arg = (args[0] as string)?.ToLowerInvariant();
                        bool on;
                        switch (arg)
                        {
                            case null: case "": case "toggle": on = !clientConfig.ChatOutput; break;
                            case "on": case "true": case "1": on = true; break;
                            case "off": case "false": case "0": on = false; break;
                            default: return TextCommandResult.Error("Use .ivrws debug [on|off]");
                        }
                        clientConfig.ChatOutput = on;
                        api.StoreModConfig(clientConfig, ClientConfigFile);
                        return TextCommandResult.Success("IVRWS debug messages " + (on ? "on." : "off."));
                    })
                .EndSubCommand()
                .BeginSubCommand("export")
                    .WithDescription("Save the held item's current physics settings to <ItemName>_PhysConf.txt")
                    .HandleWith(_ => ExportHeldItemPhysConf());
        }

        /// <summary>
        /// Writes every inertia setting currently in effect (after AssignWeight) for the held item to
        /// VintagestoryData/IVRWS/PhysConf/&lt;ItemName&gt;_PhysConf.txt, and replies with the full path.
        /// </summary>
        private TextCommandResult ExportHeldItemPhysConf()
        {
            ItemStack? stack = capi?.World.Player?.InventoryManager?.ActiveHotbarSlot?.Itemstack;
            if (stack == null) return TextCommandResult.Error("You're not holding anything to export.");

            InertiaConfig? cfg = VrFeatures?.InertiaConfig;
            if (cfg == null) return TextCommandResult.Error("Inertia isn't running (VR Story missing or unsupported), so there's nothing to export.");

            // File name: the item's name with everything but letters, digits, - and _ removed ("Copper falx" -> "Copperfalx").
            string name = stack.GetName() ?? "";
            var clean = new System.Text.StringBuilder();
            foreach (char ch in name)
                if (char.IsLetterOrDigit(ch) || ch == '-' || ch == '_') clean.Append(ch);
            if (clean.Length == 0) clean.Append(stack.Collectible?.Code?.Path?.Replace(" ", "") ?? "UnknownItem");
            string fileName = clean + "_PhysConf.txt";

            var inv = System.Globalization.CultureInfo.InvariantCulture;
            var sb = new System.Text.StringBuilder();
            sb.AppendLine("# IVRWS physics settings for " + name);
            sb.AppendLine("# Exported " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", inv));
            sb.AppendLine("ItemName = " + name);
            sb.AppendLine("ItemCode = " + stack.Collectible?.Code);
            sb.AppendLine("ItemType = " + GetItemType(stack.Collectible));
            sb.AppendLine("Material = " + GetMaterialType(stack.Collectible));
            sb.AppendLine();
            // Every setting in InertiaConfig, so new settings are included automatically.
            foreach (var prop in typeof(InertiaConfig).GetProperties(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance))
            {
                if (!prop.CanRead || prop.GetIndexParameters().Length > 0) continue;
                object? value = prop.GetValue(cfg);
                sb.AppendLine(prop.Name + " = " + Convert.ToString(value, inv));
            }

            try
            {
                string dir = System.IO.Path.Combine(capi!.GetOrCreateDataPath("IVRWS"), "PhysConf");
                System.IO.Directory.CreateDirectory(dir);
                string path = System.IO.Path.Combine(dir, fileName);
                System.IO.File.WriteAllText(path, sb.ToString());
                return TextCommandResult.Success("Exported " + name + " physics settings to " + path);
            }
            catch (Exception e)
            {
                Mod.Logger.Error("IVRWS export failed: {0}", e);
                return TextCommandResult.Error("Couldn't write " + fileName + ": " + e.Message);
            }
        }

        private void OnPlayerSpawn(IClientPlayer player)
        {
            capi.ShowChatMessage("I.V.R.W.S is running. type .ivrw");
            if (player.PlayerUID != capi.World.Player?.PlayerUID) return;

            // 3) Watch the hotbar itself, so we notice when the item in the
            //    current slot changes without you switching slots.
            //    Done here because the inventory only exists once you've spawned.
            if (hotbar == null)
            {
                hotbar = player.InventoryManager.GetOwnInventory(GlobalConstants.hotBarInvClassName) as InventoryBase;
                if (hotbar != null) hotbar.SlotModified += OnHotbarSlotModified;
            }

            lastKey = null; // force a report on every spawn (also after death)
            CheckHeldItem();
            
        }

        private void OnActiveSlotChanged(ActiveSlotChangeEventArgs args)
        {
            CheckHeldItem();
        }

        private void OnHotbarSlotModified(int slotId)
        {
            // Ignore changes to hotbar slots you're not holding.
            if (slotId != capi.World.Player?.InventoryManager?.ActiveHotbarSlotNumber) return;
            CheckHeldItem();
        }

        /// <summary>Reads the held item and reports it if it's different from last time.</summary>
        private void CheckHeldItem()
        {
            ItemStack stack = capi.World.Player?.InventoryManager?.ActiveHotbarSlot?.Itemstack;

            // A short "fingerprint" of the item. Stack size isn't included,
            // so eating one apple out of five doesn't count as a change.
            string key = stack == null ? "empty" : $"{stack.Class}:{stack.Id}";
            if (key == lastKey) return;
            lastKey = key;

            CurrentItemId = stack?.Id;
            CurrentItemCode = stack?.Collectible?.Code?.ToString();

            // Type and material (GENERIC when the hand is empty or the item isn't recognised).
            HeldItem.CurrentItemID = CurrentItemCode ?? "";
            HeldItem.CurrentItemType = GetItemType(stack?.Collectible);
            HeldItem.CurrentMaterial = GetMaterialType(stack?.Collectible);

            Chat(stack == null
                ? "Your hand is empty."
                : $"Holding {stack.GetName()} | code: {CurrentItemCode} | id: {stack.Id} ({stack.Class}) | type: {HeldItem.CurrentItemType} | material: {HeldItem.CurrentMaterial}"); 

            HeldItemChanged?.Invoke(stack);

            // Update the inertia for the new item (an empty hand goes back to the generic values).

            AssignWeight(ItemType.ITEM_GENERIC, MaterialType.MAT_GENERIC); //reset values to default before assigning the item and material values

            AssignWeight(HeldItem.CurrentItemType, HeldItem.CurrentMaterial);
        }

        /// <summary>
        /// Works out what kind of item this is from its code, e.g. "game:axe-felling-copper" -> axe, type "felling".
        /// Anything not recognised (or no item) is ITEM_GENERIC.
        /// </summary>
        public static ItemType GetItemType(CollectibleObject? item)
        {
            if (item?.Code == null) return ItemType.ITEM_GENERIC;

            string kind = item.Code.FirstCodePart();     // "axe", "spear", "blade", "hammer"...
            string type = item.Variant?["type"] ?? "";   // "felling", "falx", "generic"... (empty if none)

            switch (kind)
            {
                case "axe":
                    switch (type)
                    {
                        case "":                                   // stone axes have no type
                        case "felling":   return ItemType.ITEM_FELLINGAXE;
                        case "bearded":   return ItemType.ITEM_BEARDEDAXE;
                        case "battle":    return ItemType.ITEM_BATTLEAXE;
                        case "bardiche":  return ItemType.ITEM_BARDICHE;
                        case "dane":      return ItemType.ITEM_DANEAXE;
                        case "double":    return ItemType.ITEM_DOUBLEAXE;
                        case "scrap":     return ItemType.ITEM_SCRAPAXE;
                        default:          return ItemType.ITEM_AXE;
                    }

                case "spear":
                    switch (type)
                    {
                        case "scrap":     return ItemType.ITEM_SCRAPSPEAR;
                        case "boar":      return ItemType.ITEM_BOARSPEAR;
                        case "voulge":    return ItemType.ITEM_VOULGE;
                        case "fork":      return ItemType.ITEM_WARFORK;
                        case "ranseur":   return ItemType.ITEM_RANSEUR;
                        default:          // "generic" (and anything unknown): stone or metal by material
                            return GetMaterialType(item) == MaterialType.MAT_STONE ? ItemType.ITEM_STONESPEAR : ItemType.ITEM_METALSPEAR;
                    }

                case "blade":
                    switch (type)
                    {
                        case "falx":         return ItemType.ITEM_FALX;
                        case "arming":       return ItemType.ITEM_ARMINGSWORD;
                        case "falchion":     return ItemType.ITEM_FALCHION;
                        case "greatsword":   return ItemType.ITEM_GREATSWORD;
                        case "katana":       return ItemType.ITEM_KATANA;
                        case "kopis":        return ItemType.ITEM_KOPIS;
                        case "rhomphaia":    return ItemType.ITEM_RHOMPHAIA;
                        case "sabre":        return ItemType.ITEM_SABRE;
                        case "short":        return ItemType.ITEM_SHORTSWORD;
                        case "sidesword":    return ItemType.ITEM_SIDESWORD;
                        case "blackguard":   return ItemType.ITEM_BLACKGUARDSWORD;
                        case "longsword":    return ItemType.ITEM_LONGSWORD;
                        case "forlorn":      return ItemType.ITEM_FORLORNSWORD;
                        case "scrap":        return ItemType.ITEM_SCRAPBLADE;
                        case "gladius":      return ItemType.ITEM_GLADIUS;
                        case "claymore":     return ItemType.ITEM_CLAYMORE;
                        case "macuahuitl1":
                        case "macuahuitl2":  return ItemType.ITEM_MACUAHUITL;
                        default:             return ItemType.ITEM_SWORD;
                    }

                case "club":
                    switch (type)
                    {
                        case "scrap":        return ItemType.ITEM_SCRAPCLUB;
                        case "scrapmace":    return ItemType.ITEM_SCRAPMACE;
                        case "flanged":      return ItemType.ITEM_FLANGEDMACE;
                        case "mace":         return ItemType.ITEM_MACE;
                        case "maul":         return ItemType.ITEM_MAUL;
                        case "studded":      return ItemType.ITEM_STUDDEDCLUB;
                        case "warhammer":    return ItemType.ITEM_WARHAMMER;
                        case "morningstar":  return ItemType.ITEM_MORNINGSTAR;
                        case "spiked":       return ItemType.ITEM_SPIKEDCLUB;
                        default:             return ItemType.ITEM_CLUB;     // "generic" wooden club
                    }

                case "knife":
                    switch (type)
                    {
                        case "dagger":       return ItemType.ITEM_DAGGER;
                        case "stiletto":     return ItemType.ITEM_STILETTO;
                        case "khanjar":      return ItemType.ITEM_KHANJAR;
                        case "baselard":     return ItemType.ITEM_BASELARD;
                        default:             return ItemType.ITEM_KNIFE;    // "generic" knife
                    }

                case "bow":             return ItemType.ITEM_BOW;
                case "sling":           return ItemType.ITEM_SLING;
                case "shield":          return ItemType.ITEM_SHIELD;

                case "hammer":          return ItemType.ITEM_SMITHINGHAMMER;
                case "hoe":             return ItemType.ITEM_HOE;
                case "shovel":          return ItemType.ITEM_SHOVEL;
                case "pickaxe":         return ItemType.ITEM_PICKAXE;
                case "scythe":          return ItemType.ITEM_SCYTHE;
                case "saw":             return ItemType.ITEM_SAW;
                case "chisel":          return ItemType.ITEM_CHISEL;
                case "cleaver":         return ItemType.ITEM_CLEAVER;
                case "shears":          return ItemType.ITEM_SHEARS;
                case "prospectingpick": return ItemType.ITEM_PROSPECTINGPICK;
                default:                return ItemType.ITEM_GENERIC;
            }
        }

        private static readonly string[] StoneMaterials =
            { "chert", "granite", "andesite", "basalt", "obsidian", "peridotite", "flint" };

        /// <summary>
        /// Works out the item's material from its "material" or "metal" variant, e.g. "copper", "flint", "bone-chert".
        /// Anything not recognised (or no item) is MAT_GENERIC.
        /// </summary>
        public static MaterialType GetMaterialType(CollectibleObject? item)
        {
            if (item == null) return MaterialType.MAT_GENERIC;

            string material = item.Variant?["material"] ?? item.Variant?["metal"] ?? "";
            switch (material)
            {
                case "scrap":         return MaterialType.MAT_SCRAP;
                case "copper":        return MaterialType.MAT_COPPER;
                case "tinbronze":     return MaterialType.MAT_TINBRONZE;
                case "bismuthbronze": return MaterialType.MAT_BIZMUTHBRONZE;
                case "blackbronze":   return MaterialType.MAT_BLACKBRONZE;
                case "iron":          return MaterialType.MAT_IRON;
                case "meteoriciron":  return MaterialType.MAT_METIRON;
                case "steel":         return MaterialType.MAT_STEEL;
                case "gold":
                case "ornategold":    return MaterialType.MAT_GOLD;
                case "silver":
                case "ornatesilver":  return MaterialType.MAT_SILVER;
            }

            // Stone heads, including bone-handled ones ("bone-chert", "bonechert").
            foreach (string stone in StoneMaterials)
            {
                if (material.EndsWith(stone)) return MaterialType.MAT_STONE;
            }

            return MaterialType.MAT_GENERIC;
        }
            

        // Clean up when you leave the world, so nothing keeps listening afterwards.
        public override void Dispose()
        {
            if (capi != null)
            {
                capi.Event.PlayerEntitySpawn -= OnPlayerSpawn;
                capi.Event.AfterActiveSlotChanged -= OnActiveSlotChanged;
            }
            if (hotbar != null) hotbar.SlotModified -= OnHotbarSlotModified;
            VrFeatures?.Dispose();
        }
}

/// <summary>Client settings saved in ModConfig/ivrws-client.json.</summary>
public class IVRWSClientConfig
{
    public bool ChatOutput = true;
}
