using System;
using System.Collections.Generic;
using Afterfall.Domain.Construction;
using Afterfall.Domain.Content;

namespace Afterfall.Domain.Items
{
    /// <summary>The item taxonomy (docs/items/ITEM_SYSTEM.md): families, rarities and their loot weights.</summary>
    public static class ItemFamilies
    {
        /// <summary>Every family an item may belong to, in the order the creative browser lists them.</summary>
        public static readonly string[] All =
        {
            "household", "food", "drink", "cookware", "tool", "melee_weapon", "clothing", "armor", "accessory", "bag",
            "medical", "firearm", "weapon_part", "ammunition", "explosive", "farming", "animal_product", "fishing_hunting",
            "camping", "light_fire", "vehicle_part", "construction_material", "industrial_material", "electronics",
            "literature", "security", "furniture", "salvage", "resource"
        };

        public static readonly string[] Rarities = { "common", "uncommon", "rare", "very_rare" };

        private static readonly HashSet<string> FamilySet = new HashSet<string>(All, StringComparer.Ordinal);

        public static bool IsFamily(string f) => f != null && FamilySet.Contains(f);

        /// <summary>The capability names the creative browser filters by.</summary>
        public static readonly string[] CapabilityNames = { "food", "drink", "medicine", "tool", "weapon", "wearable", "container", "readable", "fuel", "farming" };

        /// <summary>Whether an item has a capability of <see cref="CapabilityNames"/>.</summary>
        public static bool HasCapability(ItemDefinition d, string capability)
        {
            switch (capability)
            {
                case "food": return d.Food != null;
                case "drink": return d.Fluid != null;
                case "medicine": return d.Consumable != null && d.Food == null;
                case "tool": return d.Tool != null && (d.Tool.GatherPower > 0f || (d.Tool.Actions != null && d.Tool.Actions.Length > 0));
                case "weapon": return d.Tool != null && d.Tool.Damage > 0f;
                case "wearable": return d.Wear != null;
                case "container": return d.Container != null;
                case "readable": return d.Readable != null;
                case "fuel": return d.BurnSeconds > 0f || d.EnergyKJ > 0f;
                case "farming": return d.Seed != null || d.Garden != null;
                default: return false;
            }
        }

        /// <summary>The capabilities an item has, for display ("food, fuel").</summary>
        public static List<string> CapabilitiesOf(ItemDefinition d)
        {
            var list = new List<string>();
            foreach (string c in CapabilityNames)
                if (HasCapability(d, c)) list.Add(c);
            return list;
        }

        /// <summary>Multiplier on an item's loot weight from its rarity.</summary>
        public static float RarityWeight(string rarity)
        {
            switch (rarity)
            {
                case "uncommon": return 0.4f;
                case "rare": return 0.12f;
                case "very_rare": return 0.03f;
                default: return 1f;
            }
        }
    }

    /// <summary>
    /// Checks the item catalog's capabilities against their rules: one-per-slot items never stack, values stay in
    /// range, every reference (fluids, returned items, loot contexts, technologies, recipes) exists. Called by
    /// <see cref="ContentValidator"/>.
    /// </summary>
    public static class CatalogValidator
    {
        public static void Validate(ContentDatabase db, List<string> errors)
        {
            foreach (FluidDefinition f in db.Fluids.Values)
            {
                if (string.IsNullOrEmpty(f.Name)) errors.Add($"Fluid {f.Id}: has no name.");
                if (!string.IsNullOrEmpty(f.BoilsTo) && !db.Fluids.ContainsKey(f.BoilsTo)) errors.Add($"Fluid {f.Id}: boils to unknown fluid '{f.BoilsTo}'.");
                if (f.Sickness < 0f || f.Sickness > 1f) errors.Add($"Fluid {f.Id}: sickness must be 0..1.");
            }

            foreach (ItemDefinition i in db.Items.All)
            {
                string who = "Item " + i.Id;
                if (string.IsNullOrEmpty(i.Name)) errors.Add($"{who}: has no name.");
                if (!string.IsNullOrEmpty(i.Family) && !ItemFamilies.IsFamily(i.Family)) errors.Add($"{who}: unknown family '{i.Family}'.");
                if (Array.IndexOf(ItemFamilies.Rarities, i.Rarity ?? "") < 0) errors.Add($"{who}: unknown rarity '{i.Rarity}'.");
                if (i.Food != null) CheckFood(db, i, who, errors);
                if (i.Fluid != null) CheckFluid(db, i, who, errors);
                if (i.Wear != null) CheckWear(i, who, errors);
                if (i.Container != null) CheckContainer(i, who, errors);
                if (i.Readable != null) CheckReadable(db, i, who, errors);
                if (i.Firearm != null || i.Magazine != null || i.Attachment != null) CheckFirearm(db, i, who, errors);
                if (i.Light != null || i.FireStarter != null) CheckLight(db, i, who, errors);
                if (i.Seed != null || i.Garden != null) CheckGarden(db, i, who, errors);
                if (i.Animal != null) CheckAnimal(i, who, errors);
                CheckUses(db, i, who, errors);
                if (i.Salvage != null)
                    foreach (ItemAmount a in i.Salvage)
                    {
                        if (!db.Items.Contains(a.ItemId)) errors.Add($"{who}: breaks down into unknown item '{a.ItemId}'.");
                        else if (a.ItemId == i.Id) errors.Add($"{who}: breaks down into itself.");
                        if (a.Quantity < 1) errors.Add($"{who}: salvage amounts must be at least 1.");
                    }
                if (i.Tool != null)
                {
                    if (i.Tool.Damage < 0f || i.Tool.Range <= 0f || i.Tool.Cooldown <= 0f) errors.Add($"{who}: tool needs non-negative damage and positive range and cooldown.");
                    if (i.Tool.Knockback < 0f || i.Tool.CritChance < 0f || i.Tool.CritChance > 1f) errors.Add($"{who}: knockback must be ≥ 0 and crit chance 0..1.");
                    if (i.Tool.Charges < 0) errors.Add($"{who}: a battery tool's charges must be ≥ 0.");
                    if (i.Tool.Charges > 0 && (string.IsNullOrEmpty(i.Tool.Recharge) || !db.Items.Contains(i.Tool.Recharge)))
                        errors.Add($"{who}: a battery tool needs a known item to recharge it, not '{i.Tool.Recharge}'.");
                    if (i.Tool.Charges > 0 && i.HasDurability) errors.Add($"{who}: a battery tool runs flat rather than wearing out.");
                }
                if (i.Loot != null)
                    foreach (ItemLoot l in i.Loot)
                    {
                        if (!db.LootTables.ContainsKey(l.In ?? "")) errors.Add($"{who}: loot context '{l.In}' is not a loot table.");
                        if (l.Weight <= 0f || l.Min < 1 || l.Max < l.Min) errors.Add($"{who}: loot in '{l.In}' needs a positive weight and 1 ≤ min ≤ max.");
                        if (l.Max > i.MaxStack) errors.Add($"{who}: loot in '{l.In}' can roll more than one stack.");
                    }
                if (i.Art != null && string.IsNullOrEmpty(i.Art.Shape)) errors.Add($"{who}: art has no shape.");
            }
        }

        private static void CheckFood(ContentDatabase db, ItemDefinition i, string who, List<string> errors)
        {
            FoodStats f = i.Food;
            if (i.Consumable != null) errors.Add($"{who}: food and consumable effects cannot both be set.");
            if (f.FreshHours < 0f || f.RottenHours < 0f) errors.Add($"{who}: negative spoil times.");
            if (f.RottenHours > 0f && f.RottenHours < f.FreshHours) errors.Add($"{who}: rots before it goes stale.");
            if (f.EffectiveHunger < 0f) errors.Add($"{who}: food cannot make you hungrier.");
            if (f.CookMinutes <= 0f) errors.Add($"{who}: cooking time must be positive.");
            if (!string.IsNullOrEmpty(f.Returns) && !db.Items.Contains(f.Returns)) errors.Add($"{who}: returns unknown item '{f.Returns}'.");
            if (f.UnsafeRaw && !f.Cookable) errors.Add($"{who}: unsafe raw but cannot be cooked.");
        }

        private static void CheckFluid(ContentDatabase db, ItemDefinition i, string who, List<string> errors)
        {
            FluidContainerStats f = i.Fluid;
            if (i.MaxStack != 1) errors.Add($"{who}: fluid containers hold their own contents and must have MaxStack 1.");
            if (f.CapacityMl <= 0 || f.SipMl <= 0) errors.Add($"{who}: capacity and sip must be positive.");
            if (i.Consumable != null || i.Food != null) errors.Add($"{who}: a vessel's effect comes from its fluid, not consumable or food stats.");
            if (!string.IsNullOrEmpty(f.StartsWith))
            {
                FluidDefinition start = db.Fluid(f.StartsWith);
                if (start == null) errors.Add($"{who}: starts with unknown fluid '{f.StartsWith}'.");
                else if (!f.AcceptsGroup(start.Group)) errors.Add($"{who}: starts with {f.StartsWith}, which it cannot hold.");
                if (f.StartsMl > f.CapacityMl) errors.Add($"{who}: starts with more than it holds.");
            }
        }

        private static void CheckWear(ItemDefinition i, string who, List<string> errors)
        {
            WearableStats w = i.Wear;
            if (i.MaxStack != 1) errors.Add($"{who}: wearables must have MaxStack 1.");
            if (w.Slot == EquipSlot.None) errors.Add($"{who}: wearable has no slot.");
            if (w.Scratch < 0f || w.Scratch > 100f || w.Bite < 0f || w.Bite > 100f) errors.Add($"{who}: protection must be 0..100 %.");
            if (w.Wind < 0f || w.Wind > 1f || w.Water < 0f || w.Water > 1f) errors.Add($"{who}: wind and water resistance must be 0..1.");
            if (w.Mobility <= 0.3f || w.Mobility > 1.2f) errors.Add($"{who}: mobility multiplier out of range.");
            if (w.Insulation < -5f || w.Insulation > 40f) errors.Add($"{who}: insulation out of range.");
        }

        private static void CheckContainer(ItemDefinition i, string who, List<string> errors)
        {
            ContainerStats c = i.Container;
            if (i.MaxStack != 1) errors.Add($"{who}: bags hold their own contents and must have MaxStack 1.");
            if (c.Slots < 1 || c.Slots > 64) errors.Add($"{who}: bag slots must be 1..64.");
            if (c.MaxWeight <= 0f) errors.Add($"{who}: bag needs a positive weight limit.");
            if (c.WeightReduction < 0f || c.WeightReduction > 0.9f) errors.Add($"{who}: weight reduction must be 0..0.9.");
            if (i.Fluid != null || i.Food != null) errors.Add($"{who}: a bag cannot also be a vessel or food.");
        }

        private static void CheckFirearm(ContentDatabase db, ItemDefinition i, string who, List<string> errors)
        {
            if (i.MaxStack != 1) errors.Add($"{who}: firearms, magazines and accessories carry their own state and must have MaxStack 1.");
            if (i.Firearm != null)
            {
                FirearmStats f = i.Firearm;
                if (!db.Items.TryGet(f.Ammo ?? "", out ItemDefinition ammo)) errors.Add($"{who}: fires unknown ammunition '{f.Ammo}'.");
                else if (!ammo.IsStackable) errors.Add($"{who}: its ammunition '{f.Ammo}' must stack.");
                if (!string.IsNullOrEmpty(f.Magazine))
                {
                    if (!db.Items.TryGet(f.Magazine, out ItemDefinition mag) || mag.Magazine == null) errors.Add($"{who}: takes unknown magazine '{f.Magazine}'.");
                    else if (mag.Magazine.Ammo != f.Ammo) errors.Add($"{who}: its magazine holds {mag.Magazine.Ammo}, not {f.Ammo}.");
                }
                else if (f.Capacity < 1) errors.Add($"{who}: a firearm without a magazine needs a capacity of at least 1.");
                if (f.Damage <= 0f || f.Range <= 0f || f.Cooldown <= 0f || f.ReloadSeconds <= 0f) errors.Add($"{who}: firearm damage, range, cooldown and reload time must be positive.");
                if (f.Accuracy <= 0f || f.Accuracy > 1f || f.JamChance < 0f || f.JamChance > 1f) errors.Add($"{who}: accuracy must be 0..1 (above 0) and jam chance 0..1.");
                if (f.Pellets < 1 || f.Noise < 0f) errors.Add($"{who}: at least one pellet and no negative noise.");
                if (!i.HasDurability) errors.Add($"{who}: a firearm needs a condition (durability).");
            }
            if (i.Magazine != null)
            {
                if (!db.Items.Contains(i.Magazine.Ammo ?? "")) errors.Add($"{who}: magazine holds unknown ammunition '{i.Magazine.Ammo}'.");
                if (i.Magazine.Capacity < 1) errors.Add($"{who}: magazine capacity must be at least 1.");
            }
            if (i.Attachment != null)
            {
                AttachmentStats a = i.Attachment;
                if (string.IsNullOrEmpty(a.Slot)) errors.Add($"{who}: accessory has no slot.");
                if (a.Cooldown <= 0f || a.Reload <= 0f || a.LightRadius < 0f) errors.Add($"{who}: accessory multipliers must be positive and its light radius not negative.");
                bool fitsOne = false;
                foreach (ItemDefinition g in db.Items.All)
                    if (g.Firearm != null && FirearmRules.Fits(g, i, out _)) { fitsOne = true; break; }
                if (!fitsOne) errors.Add($"{who}: fits no firearm in the catalogue.");
            }
        }

        private static void CheckLight(ContentDatabase db, ItemDefinition i, string who, List<string> errors)
        {
            if (i.MaxStack != 1) errors.Add($"{who}: lights and fire starters keep their own charge and must have MaxStack 1.");
            if (i.Light != null)
            {
                LightStats l = i.Light;
                if (l.Radius <= 0f || l.Hours <= 0f) errors.Add($"{who}: a light needs a positive radius and duration.");
                if (l.Power != "battery" && l.Power != "fuel" && l.Power != "flame") errors.Add($"{who}: unknown light power '{l.Power}'.");
                if (!string.IsNullOrEmpty(l.Refill) && !db.Items.Contains(l.Refill)) errors.Add($"{who}: refilled with unknown item '{l.Refill}'.");
                if (l.BurnsAway && !string.IsNullOrEmpty(l.Refill)) errors.Add($"{who}: a light that burns away cannot be refilled.");
            }
            if (i.FireStarter != null)
            {
                FireStarterStats f = i.FireStarter;
                if (f.Uses < 1 || f.Reliability <= 0f || f.Reliability > 1f) errors.Add($"{who}: a fire starter needs at least one use and a reliability in 0..1.");
                if (!string.IsNullOrEmpty(f.Refill) && !db.Items.Contains(f.Refill)) errors.Add($"{who}: refilled with unknown item '{f.Refill}'.");
            }
        }

        private static void CheckGarden(ContentDatabase db, ItemDefinition i, string who, List<string> errors)
        {
            if (i.Seed != null)
            {
                SeedStats d = i.Seed;
                if (!db.Items.Contains(d.Crop)) errors.Add($"{who}: grows unknown crop '{d.Crop}'.");
                if (d.GrowSeconds <= 0f) errors.Add($"{who}: a seed needs a positive growing time.");
                if (d.YieldMin < 1 || d.YieldMax < d.YieldMin || d.SeedReturnMin < 0 || d.SeedReturnMax < d.SeedReturnMin)
                    errors.Add($"{who}: a seed's yield and seed return must be ranges with at least one crop.");
                if (Array.IndexOf(SeedForms, d.Form ?? "") < 0) errors.Add($"{who}: unknown crop form '{d.Form}'.");
            }
            if (i.Garden != null)
            {
                GardenStats g = i.Garden;
                if (g.Effect != GardenStats.Fertilize && g.Effect != GardenStats.Protect && g.Effect != GardenStats.Mulch) errors.Add($"{who}: unknown garden effect '{g.Effect}'.");
                if (g.Uses < 1) errors.Add($"{who}: a garden item needs at least one use.");
                if (g.Uses > 1 && i.MaxStack != 1) errors.Add($"{who}: a sprayer that empties keeps its own charge and must have MaxStack 1.");
                if (!string.IsNullOrEmpty(g.Empty) && !db.Items.Contains(g.Empty)) errors.Add($"{who}: leaves unknown item '{g.Empty}'.");
            }
        }

        /// <summary>
        /// What an item is for at the settlement and in the field: comfort, furniture, tackle, traps and what is set up from the
        /// backpack, wall finishes, vehicle parts, first aid, radios, devices, purifiers, cameras, extinguishers, whistles and
        /// locks. Run for every item.
        /// </summary>
        private static void CheckUses(ContentDatabase db, ItemDefinition i, string who, List<string> errors)
        {
            if (i.Comfort != null && ComfortStats.KindOf(i.Comfort.Kind) == null) errors.Add($"{who}: unknown comfort kind '{i.Comfort.Kind}'.");
            if (i.Furniture != null)
            {
                FurnitureStats f = i.Furniture;
                if (Array.IndexOf(FurnitureRules.Kinds, f.Kind) < 0) errors.Add($"{who}: unknown furniture kind '{f.Kind}'.");
                if (f.Width <= 0f || f.Depth <= 0f || f.Height <= 0f || f.Width > FurnitureRules.MaxSize || f.Depth > FurnitureRules.MaxSize || f.Height > FurnitureRules.MaxSize)
                    errors.Add($"{who}: a piece of furniture needs a real size (up to {FurnitureRules.MaxSize:0} m).");
                if (f.Mount != FurnitureRules.Floor && f.Mount != FurnitureRules.Wall) errors.Add($"{who}: furniture stands on the floor or hangs on a wall, not '{f.Mount}'.");
                if (i.Deploys != FurnitureRules.BuildingOf(f)) errors.Add($"{who}: this piece of furniture becomes '{FurnitureRules.BuildingOf(f)}'.");
                if (FurnitureRules.OnWall(f) && f.Depth > FurnitureRules.WallDepthMax) errors.Add($"{who}: a piece hung on a wall is at most {FurnitureRules.WallDepthMax:0.00} m deep.");
                if (i.Comfort != null) errors.Add($"{who}: furniture cheers a settlement where it stands, so it has no comfort in store.");
                if (i.MaxStack != 1) errors.Add($"{who}: furniture is carried one piece at a time.");
                if (f.Kind == FurnitureRules.Storage && (f.Slots < 1 || f.Slots > FurnitureRules.MaxSlots))
                    errors.Add($"{who}: a storage piece holds 1 to {FurnitureRules.MaxSlots} stacks.");
                if (f.Kind != FurnitureRules.Storage && f.Slots != 0) errors.Add($"{who}: only a storage piece holds stacks.");
                if (f.Kind == FurnitureRules.Lamp && (Array.IndexOf(FurnitureRules.LampKinds, f.Lamp ?? "") < 0 || FurnitureRules.OnWall(f)))
                    errors.Add($"{who}: a lamp stands on the floor and is a {string.Join(", ", FurnitureRules.LampKinds)} lamp.");
                if (f.Kind != FurnitureRules.Lamp && !string.IsNullOrEmpty(f.Lamp)) errors.Add($"{who}: only a lamp has a lamp kind.");
                if (!string.IsNullOrEmpty(f.Cold) && (f.Kind != FurnitureRules.Storage || Array.IndexOf(FurnitureRules.ColdKinds, f.Cold) < 0 || FurnitureRules.OnWall(f)))
                    errors.Add($"{who}: only storage that stands on the floor keeps things cold, as a {string.Join(" or a ", FurnitureRules.ColdKinds)}.");
                if (f.Kind == FurnitureRules.Cooker && (Array.IndexOf(FurnitureRules.CookerKinds, f.Cooker ?? "") < 0 || FurnitureRules.OnWall(f)))
                    errors.Add($"{who}: a cooker stands on the floor and is a {string.Join(" or a ", FurnitureRules.CookerKinds)} one.");
                if (f.Kind != FurnitureRules.Cooker && !string.IsNullOrEmpty(f.Cooker)) errors.Add($"{who}: only a cooker has a cooker size.");
                if (f.Kind == FurnitureRules.Fire && (Array.IndexOf(FurnitureRules.FireKinds, f.Fire ?? "") < 0 || FurnitureRules.OnWall(f)))
                    errors.Add($"{who}: a fire stands on the floor and is a {string.Join(", ", FurnitureRules.FireKinds)}.");
                if (f.Kind != FurnitureRules.Fire && !string.IsNullOrEmpty(f.Fire)) errors.Add($"{who}: only a fire has a fire kind.");
                if (f.Kind == FurnitureRules.Bed && (FurnitureRules.OnWall(f) || Math.Max(f.Width, f.Depth) < FurnitureRules.BedLength || f.Rest < 0f || f.Rest > FurnitureRules.MaxRest))
                    errors.Add($"{who}: a bed stands on the floor, at least {FurnitureRules.BedLength:0.0} m long, and rests its sleeper 0 to {FurnitureRules.MaxRest:0}.");
                if (f.Kind != FurnitureRules.Bed && f.Rest != 0f) errors.Add($"{who}: only a bed rests its sleeper.");
                if (f.Kind == FurnitureRules.Machine && (FurnitureRules.OnWall(f) || Array.IndexOf(FurnitureRules.MachineStations, f.Station ?? "") < 0))
                    errors.Add($"{who}: a workshop machine stands on the floor and is a {string.Join(", ", FurnitureRules.MachineStations)}.");
                if (f.Kind != FurnitureRules.Machine && !string.IsNullOrEmpty(f.Station)) errors.Add($"{who}: only a workshop machine has a station.");
                if (i.Weight > Afterfall.Domain.World.PlayerState.CarryMaxKg)
                    errors.Add($"{who}: furniture is carried to where it stands, so it weighs at most {Afterfall.Domain.World.PlayerState.CarryMaxKg:0} kg.");
            }
            if (i.Tackle != null)
            {
                if (Array.IndexOf(TackleStats.Roles, i.Tackle.Role) < 0) errors.Add($"{who}: unknown tackle role '{i.Tackle.Role}'.");
                if (i.Tackle.Bonus < 0f || i.Tackle.Bonus > 0.5f) errors.Add($"{who}: a tackle bonus must be 0..0.5.");
                if (i.Tackle.LossChance < 0f || i.Tackle.LossChance > 1f) errors.Add($"{who}: a tackle loss chance must be 0..1.");
            }
            if (i.Trap != null)
            {
                if (i.Trap.Catches.Length == 0) errors.Add($"{who}: a trap must catch something.");
                foreach (string c in i.Trap.Catches)
                    if (!db.Items.Contains(c)) errors.Add($"{who}: catches unknown item '{c}'.");
                if (i.Trap.Hours < 1f) errors.Add($"{who}: a trap needs at least an hour per catch.");
                CheckSetUp(db, i, i.Trap.Sets, who, errors);
            }
            if (i.Camp != null) CheckSetUp(db, i, i.Camp.Pitches, who, errors);
            if (!string.IsNullOrEmpty(i.Deploys))
            {
                CheckSetUp(db, i, i.Deploys, who, errors);
                BuildingDefinition b = db.Building(i.Deploys);
                bool animal = b != null && (b.Id == Afterfall.Domain.Animals.LivestockRules.Feeder || b.Id == Afterfall.Domain.Animals.LivestockRules.WaterDish);
                bool known = b == null || b.IsDefensive || b.Generator != null || FurnitureRules.IsFurniture(b.Id) || b.Id == DeviceRules.PlacedDevice || animal;
                if (!known) errors.Add($"{who}: a set-up structure '{i.Deploys}' must be a barricade, a generator, a piece of furniture, a device or a feeder.");
            }
            if (i.WallFinish != null) CheckWallFinish(db, i, who, errors);
            if (i.VehicleFit != null) CheckVehicleFit(db, i, who, errors);
            if (i.FirstAid != null) CheckFirstAid(i, who, errors);
            if (i.Radio != null) CheckRadio(db, i, who, errors);
            if (i.Device != null)
            {
                if (Array.IndexOf(DeviceRules.Effects, i.Device.Effect) < 0 || Array.IndexOf(DeviceRules.Triggers, i.Device.Trigger) < 0)
                    errors.Add($"{who}: a device goes off as {string.Join("/", DeviceRules.Effects)} on {string.Join("/", DeviceRules.Triggers)}, not '{i.Device.Effect}' on '{i.Device.Trigger}'.");
                if (i.Device.Radius <= 0f || i.Device.Seconds < 0f || i.Device.Fuse < 0f)
                    errors.Add($"{who}: a device needs a radius, and its seconds and fuse cannot be negative.");
                if (i.Device.Resets && !DeviceRules.CanReset(i.Device))
                    errors.Add($"{who}: only a sensor that makes noise or smoke can reset.");
                if (!DeviceRules.IsThrown(i.Device) && i.Deploys != DeviceRules.PlacedDevice)
                    errors.Add($"{who}: a sensor or remote device is set down as '{DeviceRules.PlacedDevice}'.");
            }
            if (i.Purifier != null && (i.Purifier.Uses < 1 || i.Purifier.Ml < 100))
                errors.Add($"{who}: water purification tablets need at least one tablet treating at least 100 ml.");
            if (i.Mask != null)
            {
                if (i.Mask.Filters == null || i.Mask.Filters.Count == 0 || i.Mask.Seconds < 30f)
                    errors.Add($"{who}: a smoke mask takes at least one filter, each lasting at least 30 s of smoke.");
                else
                    foreach (string f in i.Mask.Filters)
                        if (!db.Items.Contains(f)) errors.Add($"{who}: its mask filter '{f}' is not an item.");
                if (i.Wear == null || i.Wear.Slot != EquipSlot.Face) errors.Add($"{who}: a smoke mask is worn on the face.");
            }
            if (i.Camera != null && (i.Camera.Shots < 1 || (!string.IsNullOrEmpty(i.Camera.Film) && !db.Items.Contains(i.Camera.Film))))
                errors.Add($"{who}: a camera takes at least one photograph to a roll, and loads film that is an item.");
            if (i.Extinguisher != null && (i.Extinguisher.Bursts < 1 || i.Extinguisher.Range < ExtinguisherRules.MinRange || i.Extinguisher.Range > ExtinguisherRules.MaxRange || !i.HasDurability))
                errors.Add($"{who}: a fire extinguisher needs at least one burst, a range of {ExtinguisherRules.MinRange:0}–{ExtinguisherRules.MaxRange:0} m and a condition to spend.");
            if (i.Whistle != null && (i.Whistle.Radius < WhistleRules.MinRadius || i.Whistle.Radius > WhistleRules.MaxRadius))
                errors.Add($"{who}: a whistle's blast must carry {WhistleRules.MinRadius:0}–{WhistleRules.MaxRadius:0} m, not {i.Whistle.Radius:0}.");
            if (i.Padlock != null && i.Padlock.Kind != LockRules.Keyed && i.Padlock.Kind != LockRules.Combination)
                errors.Add($"{who}: unknown padlock kind '{i.Padlock.Kind}'.");
            if (i.Latch != null && (i.Latch.Chance <= 0f || i.Latch.Chance > 1f)) errors.Add($"{who}: a latch chance must be above 0 and at most 1.");
            if (i.Key != null && i.Padlock != null) errors.Add($"{who}: an item cannot be both a key and a padlock.");
        }

        private static void CheckRadio(ContentDatabase db, ItemDefinition i, string who, List<string> errors)
        {
            RadioStats r = i.Radio;
            if (r.Kind != RadioRules.Broadcast && r.Kind != RadioRules.Ham && r.Kind != RadioRules.Walkie) errors.Add($"{who}: unknown radio kind '{r.Kind}'.");
            if ((r.Kind == RadioRules.Ham || r.Kind == RadioRules.Walkie) && r.Range <= 0f) errors.Add($"{who}: a ham radio or walkie-talkie needs a range.");
            if (r.Power == RadioRules.OwnBatteries)
            {
                if (r.Hours <= 0f) errors.Add($"{who}: a battery radio needs hours of play.");
                if (string.IsNullOrEmpty(r.Refill) || !db.Items.Contains(r.Refill)) errors.Add($"{who}: a battery radio needs its batteries as a refill item.");
            }
            else if (r.Power != RadioRules.CarBattery) errors.Add($"{who}: unknown radio power '{r.Power}'.");
            else if (!db.Items.Contains(RadioRules.CarBatteryItem)) errors.Add($"{who}: runs off a car battery, but there is no '{RadioRules.CarBatteryItem}' item.");
            if (i.MaxStack != 1) errors.Add($"{who}: a radio must have MaxStack 1.");
        }

        /// <summary>The first-aid acts a supply can have, and what it may be limited to.</summary>
        public static readonly string[] FirstAidActs = { "dress", "disinfect", "antibiotic", "stitch", "splint" };
        public static readonly string[] FirstAidFits = { "", "small", "hand" };

        /// <summary>A first-aid supply names a known act and limit, with no negative strength.</summary>
        private static void CheckFirstAid(ItemDefinition i, string who, List<string> errors)
        {
            Afterfall.Domain.Survival.FirstAidStats f = i.FirstAid;
            if (Array.IndexOf(FirstAidActs, f.Act ?? "") < 0) errors.Add($"{who}: unknown first-aid act '{f.Act}'.");
            if (Array.IndexOf(FirstAidFits, f.Fits ?? "") < 0) errors.Add($"{who}: unknown first-aid limit '{f.Fits}'.");
            if (f.Strength < 0f) errors.Add($"{who}: a first-aid strength must not be negative.");
            if (f.Act == "antibiotic" && f.Strength <= 0f) errors.Add($"{who}: an antibiotic must clear some infection.");
        }

        /// <summary>The vehicle part slots a part can go in, and what a vehicle may be asked to have for it.</summary>
        public static readonly string[] VehicleSlots = { "tyre", "brakes", "suspension", "muffler", "tank", "trunk", "seat", "door", "lid", "hood", "window",
                                                         "windshield", "glovebox", "lightbar", "ornament" };
        public static readonly string[] VehicleFits = { "", "doors", "rear_doors", "roof", "hood", "cargo", "lid", "glovebox" };

        /// <summary>A vehicle part names a known slot and fit, changes something, and needs only tools some item has.</summary>
        private static void CheckVehicleFit(ContentDatabase db, ItemDefinition i, string who, List<string> errors)
        {
            Afterfall.Domain.Vehicles.VehicleFitStats f = i.VehicleFit;
            if (Array.IndexOf(VehicleSlots, f.Slot ?? "") < 0) errors.Add($"{who}: unknown vehicle part slot '{f.Slot}'.");
            if (Array.IndexOf(VehicleFits, f.Fits ?? "") < 0) errors.Add($"{who}: unknown vehicle requirement '{f.Fits}'.");
            if (f.Factor < 0f || f.Body < 0f || f.Tyres < 0f) errors.Add($"{who}: a vehicle part's figures must not be negative.");
            if (f.Factor <= 0f && f.Body <= 0f && f.Tyres <= 0f && !f.Mends && !Afterfall.Domain.Vehicles.VehicleFitRules.Remembered(f.Slot ?? ""))
                errors.Add($"{who}: a vehicle part must change something.");
            foreach (string req in f.Tools ?? Array.Empty<string>())
            {
                bool toolExists = false;
                foreach (ItemDefinition d in db.Items.All) toolExists |= ToolActions.Satisfies(d, req);
                if (!toolExists) errors.Add($"{who}: no tool can '{req}' to fit it.");
            }
        }

        /// <summary>A wall finish names a known finish (or is a paste that leaves something), a tool some item has, and pastes that exist.</summary>
        private static void CheckWallFinish(ContentDatabase db, ItemDefinition i, string who, List<string> errors)
        {
            WallFinishStats f = i.WallFinish;
            if (string.IsNullOrEmpty(f.Finish))
            {
                if (string.IsNullOrEmpty(f.Leaves)) errors.Add($"{who}: a paste with no finish must say what it leaves.");
            }
            else if (!WallFinishRules.Finishes.ContainsKey(f.Finish)) errors.Add($"{who}: unknown wall finish '{f.Finish}'.");
            if (!string.IsNullOrEmpty(f.Tool))
            {
                bool toolExists = false;
                foreach (ItemDefinition d in db.Items.All) toolExists |= d.Tool != null && d.Tool.Can(f.Tool);
                if (!toolExists) errors.Add($"{who}: no tool can '{f.Tool}' for its wall finish.");
            }
            foreach (string w in ToolActions.Alternatives(f.With))
            {
                ItemDefinition paste = db.Items.Get(w);
                if (paste == null) errors.Add($"{who}: its wall finish uses unknown item '{w}'.");
                else if (paste.WallFinish == null || WallFinishRules.IsFinish(paste)) errors.Add($"{who}: '{w}' is not a paste.");
            }
            if (!string.IsNullOrEmpty(f.Leaves) && db.Items.Get(f.Leaves) == null) errors.Add($"{who}: its wall finish leaves unknown item '{f.Leaves}'.");
        }

        /// <summary>An item set up as a structure (a bed, a tent, a trap) names one placed from items, and is one per slot.</summary>
        /// <summary>Animal supplies (<see cref="AnimalSupplyStats"/>): feed and water dishes are set down as their stations.</summary>
        private static void CheckAnimal(ItemDefinition i, string who, List<string> errors)
        {
            AnimalSupplyStats a = i.Animal;
            switch (a.Use)
            {
                case AnimalSupplyStats.Feed:
                    if (a.Servings < 1) errors.Add($"{who}: feed needs at least one serving.");
                    if (i.Deploys != Afterfall.Domain.Animals.LivestockRules.Feeder) errors.Add($"{who}: feed is set down as '{Afterfall.Domain.Animals.LivestockRules.Feeder}'.");
                    break;
                case AnimalSupplyStats.Water:
                    if (i.Fluid == null || !i.Fluid.AcceptsGroup("water") || i.Fluid.CapacityMl < Afterfall.Domain.Animals.LivestockRules.DrinkMl)
                        errors.Add($"{who}: a water dish must hold at least one drink of water.");
                    if (i.Deploys != Afterfall.Domain.Animals.LivestockRules.WaterDish) errors.Add($"{who}: a water dish is set down as '{Afterfall.Domain.Animals.LivestockRules.WaterDish}'.");
                    break;
                case AnimalSupplyStats.Leash:
                case AnimalSupplyStats.Dress:
                    if (!string.IsNullOrEmpty(i.Deploys)) errors.Add($"{who}: a leash or a bow tie is not set down.");
                    break;
                default:
                    errors.Add($"{who}: unknown animal supply use '{a.Use}'.");
                    break;
            }
        }

        private static void CheckSetUp(ContentDatabase db, ItemDefinition i, string building, string who, List<string> errors)
        {
            BuildingDefinition b = string.IsNullOrEmpty(building) ? null : db.Building(building);
            if (b == null) errors.Add($"{who}: sets up unknown structure '{building}'.");
            else if (!b.FromItem) errors.Add($"{who}: sets up '{building}', which is not placed from an item.");
            else if (i.Trap != null && b.Storage == null) errors.Add($"{who}: a trap's structure '{building}' needs storage for the bait and the catch.");
            else if (i.Camp != null && !b.IsBed) errors.Add($"{who}: camping gear's structure '{building}' must be a bed.");
            if (i.MaxStack != 1) errors.Add($"{who}: an item set up as a structure must have MaxStack 1.");
        }

        /// <summary>How a growing plant can look (<see cref="SeedStats.Form"/>).</summary>
        public static readonly string[] SeedForms = { "leafy", "grain", "tall", "vine", "flower" };

        private static void CheckReadable(ContentDatabase db, ItemDefinition i, string who, List<string> errors)
        {
            ReadableStats r = i.Readable;
            if (r.Minutes <= 0f) errors.Add($"{who}: reading time must be positive.");
            if (!string.IsNullOrEmpty(r.Teaches) && !db.Techs.ContainsKey(r.Teaches)) errors.Add($"{who}: teaches unknown technology '{r.Teaches}'.");
            foreach (string rec in r.Recipes ?? Array.Empty<string>())
                if (!db.Recipes.ContainsKey(rec)) errors.Add($"{who}: teaches unknown recipe '{rec}'.");
        }
    }
}
