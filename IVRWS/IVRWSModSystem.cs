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
    MAT_STEEL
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
    ITEM_KNIFE
} 
public class ItemHandler
{

    public string CurrentItemID = "";
    public ItemType CurrentItemType = ItemType.ITEM_GENERIC; //references the current Item type such as a knife or axe
    public MaterialType CurrentMaterial = MaterialType.MAT_GENERIC; //references the current material e.g copper, bronze etc...
    public Vec3f CurrentLinearVelocity = Vec3f.Zero; // how fast the controller is moving laterally
    public Vec3f CurrentAngularVelocity = Vec3f.Zero; // how fast the controller is rotating
    public Vec3f AngularInertia = Vec3f.Zero; // value for introducing angular inertia
    public Vec3f LinearInertia = Vec3f.Zero; // value for introducing linear inertia
    public float CurrentCharacterStrength = 0.0f; //Player Strength is changed by chosen 
    public float MaterialWeight = 0.0f; //weight in kg
    public float ItemTypeWeight = 0.0f; //weight in kg
    public float TotalWeight = 0.0f; //total weight of held Item

    /*
    Current balance describes how top heavy an Item is. This value directly affects how much angular velocity affects the said Item by mitigating 
    how much it affects the player the higher this value is, for example 
    */ 
    public float CurrentBalance = 0.0f;
}
public class IVRWSModSystem : ModSystem
{
    public ICoreAPI API;
    public ICoreClientAPI capi;

    private InventoryBase hotbar;
    
    public static VrRyModSystem vr;

    /// <summary>Controller velocity tracking and hand inertia (see Velocity/). Null on the server.</summary>
    public VrFeatures? VrFeatures { get; private set; }
    void AssignWeight(string ItemId,ItemHandler Item)
    {
        switch(ItemId)//assign Item's type and material based on it's current.
        {
            default:
            Item.CurrentItemType = ItemType.ITEM_GENERIC;
            Item.CurrentMaterial = MaterialType.MAT_GENERIC;
            
            break;
        }
        switch (Item.CurrentItemType) //assign Item type weight and balance based on its assigned Item type
        {
            case ItemType.ITEM_GENERIC:

            Item.ItemTypeWeight = 0.500f;
            Item.CurrentBalance = 80.0f;

            break;
        }
    
        switch (Item.CurrentMaterial)
        {
            case MaterialType.MAT_GENERIC:

            Item.MaterialWeight = 0.500f;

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

        /// <summary>Other code (or other mods) can subscribe to this to react to changes.</summary>
        public event Action<ItemStack> HeldItemChanged;

        public override bool ShouldLoad(EnumAppSide side) => side == EnumAppSide.Client;

        public override void StartClientSide(ICoreClientAPI api)
        {
            capi = api;

            // 1) Player spawn. This fires for EVERY player entity your client sees,
            //    so we check it's actually you before doing anything.
            api.Event.PlayerEntitySpawn += OnPlayerSpawn;

            // 2) You switched to a different hotbar slot.
            api.Event.AfterActiveSlotChanged += OnActiveSlotChanged;

            // 3) Controller velocity tracking + hand inertia (needs VR Story; does nothing without it).
            VrFeatures = new VrFeatures(api, Mod.Logger);
            VrFeatures.Start();


            
        }

 

        private void OnPlayerSpawn(IClientPlayer player)
        {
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
            capi.ShowChatMessage("I.V.R.W.S is running.");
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

            capi.ShowChatMessage(stack == null
                ? "Your hand is empty."
                : $"Holding {stack.GetName()} | code: {CurrentItemCode} | id: {stack.Id} ({stack.Class})"); 

            HeldItemChanged?.Invoke(stack);

            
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
