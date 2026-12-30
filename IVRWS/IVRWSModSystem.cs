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
    ITEM_SHIELD,              // shield-*

    // Other held items
    ITEM_TORCH,               // torch-* (crude, basic, cloth; lit, extinct, burned out)
    ITEM_FISHINGPOLE          // fishingpole-simple-* (bamboo, wood)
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

        // Momentum: when your hand slows or stops, the item carries on the way it was moving
        MomentumStrength = 25f,           // %: of the speed your hand lost, passed on to the item (0 = off)
        MomentumTurnStrength = 100f,      // %: how much that push also tips the item the way it was moving (0 = off)
        MomentumSmoothing = 0.03f,        // s: hand movement averaged to ignore tracking jitter

        // Two-handed grip: % smaller max angle and stronger springs (60% = 0.4x angle, 2.5x spring). They stack; damping isn't changed.
        TwoHandWobbleReduction = 60f,     // both hands gripping one item
        LockedGripWobbleReduction = 33f,  // extra when the two-handed grip snaps on
        SpreadWobbleReduction = 67f,      // extra at full hand spacing
        SpreadMin = 0.15f,                // m: spacing where the spread bonus starts
        SpreadMax = 0.7f,                 // m: spacing where it is full
        DampingBlendTime = 0.15f,         // s: how fast the max angle eases to a new value

        // Limits
        MaxOffset = 0.25f,                // m
        MaxAngleDeg = 60f,                // degrees
    };
    /// <summary>
    /// Sets the live inertia settings for the held item. Every time the held item changes, the settings go back to the
    /// defaults in InertiaSettings above, then the item TYPE's PhysConf/Types/&lt;ItemType&gt;_PhysConf.json is applied,
    /// then the MATERIAL's multipliers (PhysConf/Materials/&lt;Material&gt;_Material.json, or GetMaterialMods if it has no file).
    /// The two are separate, so e.g. every metal spear shares one type file and every copper item shares one material file.
    /// Returns a chat message, or null if neither file was found.
    /// </summary>
    /// <param name="offhand">true: set the offhand item's settings (VrFeatures.OffhandInertiaConfig) instead of the main hand's.
    /// Both hands read the same files, so a dagger feels the same in either hand.</param>
    string? AssignWeight(ItemStack? stack, bool offhand = false)
    {
        if (VrFeatures?.InertiaConfig == null) return null; // server side, or VR features not started

        // Start from the defaults, so nothing from the previous item is left over.
        if (offhand) VrFeatures.ResetOffhandInertiaToDefaults();
        else VrFeatures.ResetInertiaToDefaults();
        InertiaConfig cfg = offhand ? VrFeatures.OffhandInertiaConfig : VrFeatures.InertiaConfig;
        if (stack == null) { SetMaterialMods(offhand, new MaterialMods()); return null; }

        // Then the item type's settings.
        string? typeMsg = ApplyItemTypePhysConf(GetItemType(stack.Collectible), cfg);

        // Then the material: multiplies drag, both damping rates and both spring strengths.
        MaterialType material = GetMaterialType(stack.Collectible);
        var mods = LoadMaterialMods(material, out string? matMsg);
        SetMaterialMods(offhand, mods);
        mods.ApplyTo(cfg);
        if (matMsg == null && !mods.IsNone) matMsg = "Material " + material + ": " + mods;

        return typeMsg == null ? matMsg : matMsg == null ? typeMsg : typeMsg + " | " + matMsg;
    }

    /// <summary>The material multipliers in effect for the main-hand item (set by AssignWeight).</summary>
    public MaterialMods CurrentMaterialMods { get; private set; } = new MaterialMods();

    /// <summary>The material multipliers in effect for the offhand item (set by AssignWeight).</summary>
    public MaterialMods OffhandMaterialMods { get; private set; } = new MaterialMods();

    private void SetMaterialMods(bool offhand, MaterialMods mods)
    {
        if (offhand) OffhandMaterialMods = mods;
        else CurrentMaterialMods = mods;
    }

    /// <summary>
    /// How each material changes the held item's physics. Each value multiplies the setting:
    /// 1 = no change, 1.5 = 50% more, 0.5 = half. Drag = LinearDrag, LinearDamping = LinearDampingRate,
    /// AngularDamping = AngularDampingRate, LinearSpring/AngularSpring = the spring strengths.
    /// </summary>
    public static MaterialMods GetMaterialMods(MaterialType material)
    {
        var mod = new MaterialMods();
        switch (material) //adjust drag, damping and springs based on the material
        {
            case MaterialType.MAT_GENERIC:
            mod.Drag = 1f;
            mod.LinearDamping = 1f;
            mod.AngularDamping = 1f;
            mod.LinearSpring = 1f;
            mod.AngularSpring = 1f;
            break;

            case MaterialType.MAT_SCRAP:
            mod.Drag = 1f;
            mod.LinearDamping = 1f;
            mod.AngularDamping = 1f;
            mod.LinearSpring = 1f;
            mod.AngularSpring = 1f;
            break;

            case MaterialType.MAT_STONE:
            mod.Drag = 1f;
            mod.LinearDamping = 1f;
            mod.AngularDamping = 1f;
            mod.LinearSpring = 1f;
            mod.AngularSpring = 1f;
            break;

            case MaterialType.MAT_COPPER:
            mod.Drag = 1f;
            mod.LinearDamping = 1f;
            mod.AngularDamping = 1f;
            mod.LinearSpring = 1f;
            mod.AngularSpring = 1f;
            break;

            case MaterialType.MAT_TINBRONZE:
            mod.Drag = 1f;
            mod.LinearDamping = 1f;
            mod.AngularDamping = 1f;
            mod.LinearSpring = 1f;
            mod.AngularSpring = 1f;
            break;

            case MaterialType.MAT_BIZMUTHBRONZE:
            mod.Drag = 1f;
            mod.LinearDamping = 1f;
            mod.AngularDamping = 1f;
            mod.LinearSpring = 1f;
            mod.AngularSpring = 1f;
            break;

            case MaterialType.MAT_BLACKBRONZE:
            mod.Drag = 1f;
            mod.LinearDamping = 1f;
            mod.AngularDamping = 1f;
            mod.LinearSpring = 1f;
            mod.AngularSpring = 1f;
            break;

            case MaterialType.MAT_IRON:
            mod.Drag = 1f;
            mod.LinearDamping = 1f;
            mod.AngularDamping = 1f;
            mod.LinearSpring = 1f;
            mod.AngularSpring = 1f;
            break;

            case MaterialType.MAT_METIRON:
            mod.Drag = 1f;
            mod.LinearDamping = 1f;
            mod.AngularDamping = 1f;
            mod.LinearSpring = 1f;
            mod.AngularSpring = 1f;
            break;

            case MaterialType.MAT_STEEL:
            mod.Drag = 1f;
            mod.LinearDamping = 1f;
            mod.AngularDamping = 1f;
            mod.LinearSpring = 1f;
            mod.AngularSpring = 1f;
            break;

            case MaterialType.MAT_GOLD:
            mod.Drag = 1f;
            mod.LinearDamping = 1f;
            mod.AngularDamping = 1f;
            mod.LinearSpring = 1f;
            mod.AngularSpring = 1f;
            break;

            case MaterialType.MAT_SILVER:
            mod.Drag = 1f;
            mod.LinearDamping = 1f;
            mod.AngularDamping = 1f;
            mod.LinearSpring = 1f;
            mod.AngularSpring = 1f;
            break;

            default:
            break;
        }
        return mod;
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

 

        /// <summary>".ivrws debug" toggles IVRWS chat messages; ".ivrws debug on|off" sets them. All .ivrws commands are OP only.</summary>
        private void RegisterChatCommand(ICoreClientAPI api)
        {
            var root = api.ChatCommands.Create("ivrws");
            root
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
                    .WithDescription("Save the main-hand and offhand items' settings to PhysConf/Types/<ItemType>_PhysConf.json and their material multipliers to PhysConf/Materials/<Material>_Material.json")
                    .HandleWith(_ => ExportBothHandsPhysConf())
                .EndSubCommand()
                .BeginSubCommand("load")
                    .WithDescription("Reset to defaults and apply the held item's type and material files again (e.g. after editing them)")
                    .HandleWith(_ => LoadHeldItemPhysConfCommand())
                .EndSubCommand();

            VrFeatures.RequireOp(root);   // OP only, like .vrvel
        }

        // ---------------- Physics files (VintagestoryData/IVRWS/PhysConf) ----------------
        // Item type and material are kept apart:
        //   PhysConf/Types/<ItemType>_PhysConf.json     every inertia setting for that item type (e.g. ITEM_METALSPEAR)
        //   PhysConf/Materials/<Material>_Material.json the material's multipliers for drag, both dampings and both springs
        // A file there wins over the default of the same name built into the mod (the project's PhysConfDefaults folder).

        private const string TypesFolder = "Types";
        private const string MaterialsFolder = "Materials";

        private static readonly System.Reflection.PropertyInfo[] PhysConfProps =
            Array.FindAll(typeof(InertiaConfig).GetProperties(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance),
                p => p.CanRead && p.CanWrite && p.GetIndexParameters().Length == 0);

        private static readonly System.Reflection.FieldInfo[] MaterialFields =
            typeof(MaterialMods).GetFields(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance);

        private static readonly System.Text.Json.JsonDocumentOptions JsonReadOptions =
            new System.Text.Json.JsonDocumentOptions { AllowTrailingCommas = true, CommentHandling = System.Text.Json.JsonCommentHandling.Skip };

        /// <summary>PhysConf/&lt;folder&gt; in the game's data folder (created if missing).</summary>
        private string PhysConfDir(string folder)
        {
            string dir = System.IO.Path.Combine(capi.GetOrCreateDataPath("IVRWS"), "PhysConf", folder);
            System.IO.Directory.CreateDirectory(dir);
            return dir;
        }

        public static string TypeFileName(ItemType type) => type + "_PhysConf.json";
        public static string MaterialFileName(MaterialType material) => material + "_Material.json";

        /// <summary>
        /// Reads PhysConf/&lt;folder&gt;/&lt;fileName&gt;: your own file wins, otherwise the built-in default, otherwise null.
        /// <paramref name="source"/> says where it came from (the full path, or "built-in default ...").
        /// </summary>
        private string? ReadPhysConfFile(string folder, string fileName, out string source)
        {
            string path = System.IO.Path.Combine(PhysConfDir(folder), fileName);
            if (System.IO.File.Exists(path))
            {
                source = path;
                return System.IO.File.ReadAllText(path);
            }

            using var stream = typeof(IVRWSModSystem).Assembly.GetManifestResourceStream("PhysConfDefaults/" + folder + "/" + fileName);
            if (stream != null)
            {
                source = "built-in default " + folder + "/" + fileName;
                using var reader = new System.IO.StreamReader(stream);
                return reader.ReadToEnd();
            }

            source = path;
            return null;
        }

        /// <summary>The object under <paramref name="section"/>, or the whole file if it has no such section.</summary>
        private static System.Text.Json.JsonElement SectionOrRoot(System.Text.Json.JsonElement root, string section) =>
            root.ValueKind == System.Text.Json.JsonValueKind.Object && root.TryGetProperty(section, out var inner) ? inner : root;

        /// <summary>
        /// Applies the item type's Types/&lt;ItemType&gt;_PhysConf.json to the live inertia config. Only the settings listed in the
        /// file change, so you can delete lines to keep the defaults for them. Returns a short message, or null when there's no file.
        /// </summary>
        private string? ApplyItemTypePhysConf(ItemType type, InertiaConfig cfg)
        {
            if (capi == null) return null;

            string? json = ReadPhysConfFile(TypesFolder, TypeFileName(type), out string path);
            if (json == null) return null;

            try
            {
                using var doc = System.Text.Json.JsonDocument.Parse(json, JsonReadOptions);
                var settings = SectionOrRoot(doc.RootElement, "Settings");
                if (settings.ValueKind != System.Text.Json.JsonValueKind.Object) return "Ignored " + path + ": no settings in it.";

                int applied = 0;
                var skipped = new System.Collections.Generic.List<string>();
                foreach (var entry in settings.EnumerateObject())
                {
                    var prop = Array.Find(PhysConfProps, p => string.Equals(p.Name, entry.Name, StringComparison.OrdinalIgnoreCase));
                    if (prop == null) { skipped.Add(entry.Name); continue; }

                    var v = entry.Value;
                    if (prop.PropertyType == typeof(bool) && (v.ValueKind == System.Text.Json.JsonValueKind.True || v.ValueKind == System.Text.Json.JsonValueKind.False))
                        prop.SetValue(cfg, v.GetBoolean());
                    else if (prop.PropertyType == typeof(float) && v.ValueKind == System.Text.Json.JsonValueKind.Number && v.TryGetSingle(out float f) && float.IsFinite(f))
                        prop.SetValue(cfg, f);
                    else { skipped.Add(entry.Name); continue; }
                    applied++;
                }

                if (skipped.Count > 0) Mod.Logger.Warning("IVRWS: {0}: skipped unknown or invalid settings: {1}", path, string.Join(", ", skipped));
                return "Type " + type + ": applied " + applied + " settings from " + path + (skipped.Count > 0 ? " (skipped: " + string.Join(", ", skipped) + ")" : "");
            }
            catch (Exception e)
            {
                Mod.Logger.Warning("IVRWS: couldn't read {0}: {1}", path, e.Message);
                return "Couldn't read " + path + ": " + e.Message;
            }
        }

        /// <summary>
        /// The material's multipliers: starts from GetMaterialMods (the values in code), then any values in its
        /// Materials/&lt;Material&gt;_Material.json replace them. <paramref name="message"/> is null when there's no file.
        /// </summary>
        private MaterialMods LoadMaterialMods(MaterialType material, out string? message)
        {
            var mods = GetMaterialMods(material);
            message = null;
            if (capi == null) return mods;

            string? json = ReadPhysConfFile(MaterialsFolder, MaterialFileName(material), out string path);
            if (json == null) return mods;

            try
            {
                using var doc = System.Text.Json.JsonDocument.Parse(json, JsonReadOptions);
                var values = SectionOrRoot(doc.RootElement, "Multipliers");
                if (values.ValueKind != System.Text.Json.JsonValueKind.Object) { message = "Ignored " + path + ": no multipliers in it."; return mods; }

                var skipped = new System.Collections.Generic.List<string>();
                foreach (var entry in values.EnumerateObject())
                {
                    var field = Array.Find(MaterialFields, f => string.Equals(f.Name, entry.Name, StringComparison.OrdinalIgnoreCase));
                    if (field != null && entry.Value.ValueKind == System.Text.Json.JsonValueKind.Number
                        && entry.Value.TryGetSingle(out float f) && float.IsFinite(f) && f >= 0f)
                        field.SetValue(mods, f);
                    else
                        skipped.Add(entry.Name);
                }

                if (skipped.Count > 0) Mod.Logger.Warning("IVRWS: {0}: skipped unknown or invalid multipliers: {1}", path, string.Join(", ", skipped));
                message = "Material " + material + " from " + path + ": " + mods + (skipped.Count > 0 ? " (skipped: " + string.Join(", ", skipped) + ")" : "");
            }
            catch (Exception e)
            {
                Mod.Logger.Warning("IVRWS: couldn't read {0}: {1}", path, e.Message);
                message = "Couldn't read " + path + ": " + e.Message;
            }
            return mods;
        }

        private static void WriteJson(string path, object value) =>
            System.IO.File.WriteAllText(path, System.Text.Json.JsonSerializer.Serialize(value,
                new System.Text.Json.JsonSerializerOptions { WriteIndented = true }));

        /// <summary>
        /// Saves the held item's physics as two files and replies with both paths:
        /// its item type's settings (without the material multipliers) and its material's multipliers.
        /// </summary>
        /// <summary>
        /// ".ivrws export": exports the main-hand item and the offhand item. An empty hand is skipped.
        /// If both hands hold the same type or material they share a file; the main hand is written last, so it wins.
        /// </summary>
        private TextCommandResult ExportBothHandsPhysConf()
        {
            bool hasMain = HandStack(false) != null, hasOff = HandStack(true) != null;
            if (!hasMain && !hasOff) return TextCommandResult.Error("Both hands are empty, so there's nothing to export.");

            var off = hasOff ? ExportHeldItemPhysConf(true) : null;
            var main = hasMain ? ExportHeldItemPhysConf(false) : null;

            var parts = new System.Collections.Generic.List<string>();
            if (main != null) parts.Add(main.StatusMessage);
            if (off != null) parts.Add(off.StatusMessage);
            if (hasMain && hasOff)
            {
                var m = HandStack(false)!.Collectible; var o = HandStack(true)!.Collectible;
                if (GetItemType(m) == GetItemType(o)) parts.Add("Both hands are " + GetItemType(m) + ", so they share that file (main hand's settings kept).");
                if (GetMaterialType(m) == GetMaterialType(o)) parts.Add("Both hands are " + GetMaterialType(m) + ", so they share that file (main hand's multipliers kept).");
            }
            string msg = string.Join("\n", parts);

            bool failed = (main != null && main.Status == EnumCommandStatus.Error) || (off != null && off.Status == EnumCommandStatus.Error);
            return failed ? TextCommandResult.Error(msg) : TextCommandResult.Success(msg);
        }

        /// <param name="offhand">Export the offhand item instead. It goes to the same files as the main hand would use for it.</param>
        private TextCommandResult ExportHeldItemPhysConf(bool offhand = false)
        {
            ItemStack? stack = HandStack(offhand);
            if (stack == null) return TextCommandResult.Error(offhand ? "Your offhand is empty, so there's nothing to export." : "You're not holding anything to export.");

            InertiaConfig? cfg = offhand ? VrFeatures?.OffhandInertiaConfig : VrFeatures?.InertiaConfig;
            MaterialMods mods = offhand ? OffhandMaterialMods : CurrentMaterialMods;
            if (cfg == null) return TextCommandResult.Error("Inertia isn't running (VR Story missing or unsupported), so there's nothing to export.");

            ItemType type = GetItemType(stack.Collectible);
            MaterialType material = GetMaterialType(stack.Collectible);
            string exported = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture);

            // Every setting in InertiaConfig, so new settings are included automatically.
            // Saved without the material multipliers: those go in the material file and are applied again on load.
            var unscaled = cfg.Clone();
            mods.RemoveFrom(unscaled);
            var settings = new System.Collections.Generic.Dictionary<string, object?>();
            foreach (var prop in PhysConfProps) settings[prop.Name] = prop.GetValue(unscaled);

            var multipliers = new System.Collections.Generic.Dictionary<string, object?>();
            foreach (var field in MaterialFields) multipliers[field.Name] = field.GetValue(mods);

            try
            {
                string typePath = System.IO.Path.Combine(PhysConfDir(TypesFolder), TypeFileName(type));
                WriteJson(typePath, new System.Collections.Generic.Dictionary<string, object?>
                {
                    ["ItemType"] = type.ToString(),
                    ["ExportedFrom"] = stack.GetName() + " (" + stack.Collectible?.Code + ")",
                    ["Exported"] = exported,
                    ["Settings"] = settings,
                });

                string matPath = System.IO.Path.Combine(PhysConfDir(MaterialsFolder), MaterialFileName(material));
                WriteJson(matPath, new System.Collections.Generic.Dictionary<string, object?>
                {
                    ["Material"] = material.ToString(),
                    ["ExportedFrom"] = stack.GetName() + " (" + stack.Collectible?.Code + ")",
                    ["Exported"] = exported,
                    ["Multipliers"] = multipliers,
                });

                string warn = type == ItemType.ITEM_GENERIC ? " (this item has no detected type, so the type file applies to every unrecognised item)" : "";
                return TextCommandResult.Success((offhand ? "Offhand: exported " : "Exported ") + type + " settings to " + typePath + warn + " and " + material + " multipliers to " + matPath);
            }
            catch (Exception e)
            {
                Mod.Logger.Error("IVRWS export failed: {0}", e);
                return TextCommandResult.Error("Couldn't write the PhysConf files: " + e.Message);
            }
        }

        /// <summary>The item in the main hand (active hotbar slot) or the offhand slot.</summary>
        private ItemStack? HandStack(bool offhand) => offhand
            ? capi?.World.Player?.Entity?.LeftHandItemSlot?.Itemstack
            : capi?.World.Player?.InventoryManager?.ActiveHotbarSlot?.Itemstack;

        private TextCommandResult LoadHeldItemPhysConfCommand(bool offhand = false)
        {
            ItemStack? stack = HandStack(offhand);
            if (stack == null) return TextCommandResult.Error(offhand ? "Your offhand is empty." : "You're not holding anything.");
            if (VrFeatures?.InertiaConfig == null) return TextCommandResult.Error("Inertia isn't running (VR Story missing or unsupported).");

            // Same as switching to the item: defaults, then its type file, then its material.
            string? msg = AssignWeight(stack, offhand);
            if (offhand && msg != null) msg = "Offhand: " + msg;
            if (msg == null)
            {
                ItemType type = GetItemType(stack.Collectible);
                MaterialType material = GetMaterialType(stack.Collectible);
                return TextCommandResult.Error("No files for " + stack.GetName() + ". Expected " + System.IO.Path.Combine(PhysConfDir(TypesFolder), TypeFileName(type))
                    + " or " + System.IO.Path.Combine(PhysConfDir(MaterialsFolder), MaterialFileName(material)) + " (make them with .ivrws export).");
            }
            return msg.Contains("Couldn't") || msg.Contains("Ignored") ? TextCommandResult.Error(msg) : TextCommandResult.Success(msg);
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

            // The offhand slot has no change event of its own, so check it a few times a second.
            lastOffhandKey = null;
            if (offhandWatcher == 0) offhandWatcher = capi.Event.RegisterGameTickListener(_ => CheckOffhandItem(), 200);
            CheckOffhandItem();
            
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

        private string? lastOffhandKey;
        private long offhandWatcher;

        /// <summary>Reads the offhand item and, if it changed, gives the offhand that item's inertia settings.</summary>
        private void CheckOffhandItem()
        {
            ItemStack? stack = HandStack(true);
            string key = stack == null ? "empty" : $"{stack.Class}:{stack.Id}";
            if (key == lastOffhandKey) return;
            lastOffhandKey = key;

            Chat(stack == null
                ? "Your offhand is empty."
                : $"Offhand: {stack.GetName()} | type: {GetItemType(stack.Collectible)} | material: {GetMaterialType(stack.Collectible)}");

            string? physConf = AssignWeight(stack, true);
            if (physConf != null) Chat("Offhand: " + physConf);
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

            // Defaults, then the item's exported PhysConf json (if it has one).
            string? physConf = AssignWeight(stack);
            if (physConf != null) Chat(physConf);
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
                case "torch":           return ItemType.ITEM_TORCH;   // the torch block (not "torchholder")
                case "fishingpole":     return ItemType.ITEM_FISHINGPOLE;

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
                if (offhandWatcher != 0) capi.Event.UnregisterGameTickListener(offhandWatcher);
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

/// <summary>Multipliers a material applies to the held item's physics (1 = no change). See IVRWSModSystem.GetMaterialMods.</summary>
public class MaterialMods
{
    public float Drag = 1f;
    public float LinearDamping = 1f;
    public float AngularDamping = 1f;
    public float LinearSpring = 1f;
    public float AngularSpring = 1f;

    public bool IsNone => Drag == 1f && LinearDamping == 1f && AngularDamping == 1f && LinearSpring == 1f && AngularSpring == 1f;

    public void ApplyTo(InertiaConfig cfg)
    {
        cfg.LinearDrag *= Drag;
        cfg.LinearDampingRate *= LinearDamping;
        cfg.AngularDampingRate *= AngularDamping;
        cfg.LinearSpringStrength *= LinearSpring;
        cfg.AngularSpringStrength *= AngularSpring;
    }

    /// <summary>Undoes ApplyTo (a multiplier of 0 or less can't be undone, so that value is left as is).</summary>
    public void RemoveFrom(InertiaConfig cfg)
    {
        if (Drag > 0f) cfg.LinearDrag /= Drag;
        if (LinearDamping > 0f) cfg.LinearDampingRate /= LinearDamping;
        if (AngularDamping > 0f) cfg.AngularDampingRate /= AngularDamping;
        if (LinearSpring > 0f) cfg.LinearSpringStrength /= LinearSpring;
        if (AngularSpring > 0f) cfg.AngularSpringStrength /= AngularSpring;
    }

    public override string ToString() => string.Format(System.Globalization.CultureInfo.InvariantCulture,
        "drag x{0:0.##}, lindamp x{1:0.##}, angdamp x{2:0.##}, linspring x{3:0.##}, angspring x{4:0.##}",
        Drag, LinearDamping, AngularDamping, LinearSpring, AngularSpring);
}
