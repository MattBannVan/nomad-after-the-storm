using System;
using System.Collections.Generic;
using System.IO;
using Afterfall.Core;
using Afterfall.Domain.AI;
using Afterfall.Domain.Animals;
using Afterfall.Domain.Colony;
using Afterfall.Domain.Construction;
using Afterfall.Domain.Content;
using Afterfall.Domain.Crafting;
using Afterfall.Domain.Events;
using Afterfall.Domain.Items;
using Afterfall.Domain.Power;
using Afterfall.Domain.Survival;
using Afterfall.Domain.Technology;
using Afterfall.Domain.Vehicles;
using Afterfall.Domain.Weather;
using Afterfall.Domain.World;
using Afterfall.Persistence;
using Afterfall.Services;
using Newtonsoft.Json;
using NUnit.Framework;

namespace Afterfall.Tests
{
    /// <summary>
    /// The catalogue sweep (docs/items/ITEM_SYSTEM.md, "Statuses"): every item goes into an inventory and out again,
    /// is saved and loaded with its state, has each capability it carries used through the game's own commands and
    /// rules, and has the ways a player can come by it listed. With the environment variable
    /// <c>AFTERFALL_ITEM_EVIDENCE</c> set to a file path the per-item results are written there as JSON for
    /// <c>tools/item-catalog/catalog.py report</c>.
    /// </summary>
    public class CatalogSweepTests
    {
        private const int Seed = 4242;

        /// <summary>What the sweep found for one item (the evidence file's per-item record).</summary>
        public sealed class ItemEvidence
        {
            public bool Registered;
            public bool Inventory;
            public bool Save;
            public bool Integrated;
            public List<string> Capabilities = new List<string>();
            public List<string> Sources = new List<string>();
            public List<string> UsedBy = new List<string>();
            public List<string> Errors = new List<string>();
        }

        [Test]
        public void EveryItem_SurvivesInventoryAndSave_ItsCapabilitiesWork_AndItCanBeFound()
        {
            ContentDatabase db = TestSupport.Content;
            var results = new SortedDictionary<string, ItemEvidence>(StringComparer.Ordinal);
            var validation = ContentValidator.Validate(db);
            Dictionary<string, List<string>> sources = Sources(db);
            Dictionary<string, List<string>> usedBy = UsedBy(db);

            GameSession s = TestSupport.NewSession(Seed);
            // Car keys come with cars: in the glovebox of the world's seeded cars (WorldSeeding).
            foreach (VehicleState v in s.World.Vehicles.Values)
                for (int i = 0; v.Glovebox != null && i < v.Glovebox.SlotCount; i++)
                {
                    string id = v.Glovebox.GetSlot(i).ItemId;
                    if (string.IsNullOrEmpty(id) || !db.Items.TryGet(id, out ItemDefinition kd) || kd.Key == null) continue;
                    if (!sources.TryGetValue(id, out List<string> ks)) sources[id] = ks = new List<string>();
                    if (!ks.Contains("glovebox")) ks.Add("glovebox");
                }
            // Jerrycans come with cars too, in the trunk (WorldSeeding); a filled one comes from a pump (checked below).
            foreach (VehicleState v in s.World.Vehicles.Values)
                for (int i = 0; v.Storage != null && i < v.Storage.SlotCount; i++)
                {
                    string id = v.Storage.GetSlot(i).ItemId;
                    if (!FuelRules.IsJerrycan(id)) continue;
                    if (!sources.TryGetValue(id, out List<string> ts)) sources[id] = ts = new List<string>();
                    if (!ts.Contains("trunk")) ts.Add("trunk");
                }
            Structure campfire = TestSupport.Build(s.World, "campfire", s.Player.Position + new Vec3(6f, 0f, 0f));
            ZombieState dummy = null;
            Dictionary<string, ItemDefinition> gunFor = GunsByAmmo(db);
            Dictionary<string, List<ItemDefinition>> refilled = RefilledBy(db);
            Dictionary<string, List<ItemDefinition>> masksFor = MasksByFilter(db);
            s.World.Tech.Unlocked.Add("agriculture");
            Structure bed = TestSupport.Build(s.World, "planter_bed", s.Player.Position + new Vec3(-6f, 0f, 0f));
            ItemDefinition grain = null;
            foreach (ItemDefinition d in db.Items.All)
                if (d.Seed != null && d.Seed.Reap && (grain == null || string.CompareOrdinal(d.Id, grain.Id) < 0)) grain = d;
            // A craft corner away from the rest: a workbench, a crate for heavy tools and a fire to work metal at.
            var shop = new CraftCorner(s, db, s.Player.Position + new Vec3(0f, 0f, 20f));
            // A settlement of one colonist and a crate, to see what a comfort in store does for morale.
            var home = new ComfortHome();
            // A wall on a foundation, to paint, paper and plaster.
            var walls = new FinishCorner(s, db, s.Player.Position + new Vec3(-20f, 0f, 0f));
            // One vehicle of each kind beside a fuelled generator, for parts, jacks, pumps and the charger.
            var bay = new VehicleBay(s, db, s.Player.Position + new Vec3(20f, 0f, -20f));
            var locks = new Locksmith(s, db);
            // A survivor out in the world, a settlement with a colonist and a crate, for every radio.
            var radios = new RadioRoom(s, db);
            // Wounds made on the survivor and treated with every supply and instrument.
            var clinic = new Clinic(s, db);
            // A settlement with a colonist, a crate and a sheep to lead home, feed, water, dress and shear.
            var pasture = new Pasture();

            foreach (ItemDefinition def in db.Items.All)
            {
                var e = new ItemEvidence();
                results[def.Id] = e;
                foreach (string err in validation)
                    if (err.StartsWith("Item " + def.Id + ":", StringComparison.Ordinal)) e.Errors.Add(err);
                e.Registered = e.Errors.Count == 0;
                if (sources.TryGetValue(def.Id, out List<string> src)) e.Sources.AddRange(src);
                e.Integrated = e.Sources.Count > 0;
                if (usedBy.TryGetValue(def.Id, out List<string> uses)) e.UsedBy.AddRange(uses);

                Check(e, "inventory", () => InventoryRoundTrip(db, def), ok => e.Inventory = ok);
                Check(e, "save", () => SaveRoundTrip(db, def), ok => e.Save = ok);

                if (def.Food != null) Capability(e, "food", () => Eat(s, def));
                if (def.Fluid != null) Capability(e, "fluid", () => Drink(s, db, def));
                if (def.Consumable != null && def.Food == null && def.Fluid == null) Capability(e, "consumable", () => Consume(s, def));
                if (def.Tool != null && def.Tool.Damage > 0f) Capability(e, "melee", () => Swing(s, def, ref dummy));
                if (def.Tool != null && def.Tool.GatherPower > 0f && HasNodeFor(db, def.Tool.Type)) Capability(e, "harvest", () => Harvest(s, db, def));
                if (def.Tool != null && def.Tool.Type == ToolType.Hammer) e.Capabilities.Add("hammer");
                if (def.BurnSeconds > 0f) Capability(e, "fuel", () => Fuel(campfire, def));
                if (def.IsSalvageable) Capability(e, "salvage", () => BreakDown(s, def));
                if (def.Wear != null) Capability(e, "wear", () => WearIt(s, def));
                if (def.Readable != null) Capability(e, "readable", () => ReadIt(s, def));
                if (def.Container != null) Capability(e, "container", () => CarryIn(s, db, def));
                if (def.Firearm != null) Capability(e, "firearm", () => Shoot(s, db, def, ref dummy));
                if (gunFor.TryGetValue(def.Id, out ItemDefinition takesIt)) Capability(e, "ammo", () => ShootWith(s, db, def, takesIt, ref dummy));
                if (def.Attachment != null) Capability(e, "attachment", () => FitIt(s, db, def));
                if (def.Light != null) Capability(e, "light", () => LightIt(s, db, def));
                if (def.FireStarter != null) Capability(e, "fire_start", () => LightCampfire(s, campfire, def));
                if (def.Seed != null) Capability(e, "farming", () => PlantIt(s, bed, def));
                if (def.Garden != null) Capability(e, "farming", () => TreatIt(s, bed, def));
                if (def.Tool != null && def.Tool.Can("till")) Capability(e, "till", () => TillWith(s, def));
                if (def.Tool != null && def.Tool.Can("dig")) Capability(e, "dig", () => TillWith(s, def));
                if (def.Tool != null && def.Tool.Can("reap")) Capability(e, "reap", () => ReapWith(s, bed, def, grain));
                if (def.Tool != null)
                    foreach (string action in shop.ActionsOf(def)) Capability(e, action, () => shop.CraftWith(def, action));
                if (SharpenRules.IsSharpener(def))
                {
                    string ok = SharpenWith(s, db, def);
                    foreach (string action in new[] { "sharpen", "file" })
                        if (def.Tool.Can(action)) Capability(e, action, () => ok);
                }
                if (def.Comfort != null) Capability(e, "comfort", () => home.Keep(def));
                if (def.Tool != null && def.Tool.Can("open_can")) Capability(e, "open_can", () => OpenTinWith(s, db, def));
                if (def.Tackle != null) Capability(e, "fishing", () => FishWith(s, db, def));
                if (def.Trap != null) Capability(e, "trapping", () => TrapWith(s, db, def));
                if (def.Camp != null) Capability(e, CampRules.IsTent(def) ? "camp" : "sleep", () => CampWith(s, db, def));
                if (def.HasTag(CompassRules.Tag)) Capability(e, "navigation", () => CompassWith(s, db, def));
                if (!string.IsNullOrEmpty(def.Deploys) && def.Device == null && def.Furniture == null && def.Animal == null) Capability(e, "deploy", () => DeployWith(s, db, def));
                if (def.Animal != null) Capability(e, "animals", () => pasture.Use(def));
                if (def.Tool != null && def.Tool.Can(LivestockRules.ShearAction)) Capability(e, LivestockRules.ShearAction, () => pasture.ShearWith(def));
                if (def.Furniture != null) Capability(e, "furniture", () => home.Furnish(def));
                if (def.Device != null || def.Id == DeviceRules.RadioTrigger) Capability(e, "device", () => DeviceWith(s, def));
                if (WallFinishRules.IsFinish(def)) Capability(e, "finish", () => walls.FinishWith(def));
                if (def.Tool != null)
                    foreach (string action in FinishCorner.Actions)
                        if (def.Tool.Can(action)) Capability(e, action, () => walls.FinishUsing(def, action));
                if (VehicleFitRules.IsPart(def)) Capability(e, "vehicle_part", () => bay.FitIt(def));
                if (def.Tool != null && def.Tool.Can("lift")) Capability(e, "lift", () => bay.LiftWith(def));
                if (def.Tool != null && def.Tool.Can(VehicleFitRules.InflateAction)) Capability(e, VehicleFitRules.InflateAction, () => bay.PumpWith(def));
                if (def.Id == VehicleFitRules.ChargerItem) Capability(e, "charge", () => bay.ChargeWith(def));
                if (LockRules.IsPadlock(def) || def.Key != null || LockRules.IsLatchSlip(def)) Capability(e, "lock", () => locks.Use(def));
                if (def.Tool != null && def.Tool.Can(LockRules.CutAction)) Capability(e, LockRules.CutAction, () => locks.CutWith(def));
                if (RadioRules.IsRadio(def)) Capability(e, "radio", () => radios.Use(def));
                if (def.Whistle != null) Capability(e, "whistle", () => BlowWith(s, def));
                if (def.Purifier != null) Capability(e, "purify", () => PurifyWith(s, db, def));
                if (def.Extinguisher != null) Capability(e, "extinguish", () => ExtinguishWith(s, campfire, def));
                if (def.Camera != null) Capability(e, "camera", () => Photograph(s, def));
                if (UmbrellaRules.IsUmbrella(def)) Capability(e, "umbrella", () => UnderUmbrella(s, db, def));
                if (MaskRules.IsMask(def)) Capability(e, "mask", () => BreatheIn(s, def));
                if (masksFor.TryGetValue(def.Id, out List<ItemDefinition> masks))
                    foreach (ItemDefinition mask in masks)
                        if (!e.Capabilities.Contains("filter")) Capability(e, "filter", () => FitInto(s, def, mask));
                if (def.Id == RadioRules.CarBatteryItem) Capability(e, "battery_swap", () => bay.SwapIn(def));
                if (def.Tool != null && def.Tool.Can(FuelService.SiphonAction)) Capability(e, FuelService.SiphonAction, () => bay.SiphonWith(def));
                if (def.Tool != null && def.Tool.Can(FuelService.PourAction)) Capability(e, FuelService.PourAction, () => bay.PourWith(def));
                if (def.Tool != null && def.Tool.Can(TowRules.Action)) Capability(e, TowRules.Action, () => bay.TowWith(def));
                if (def.Id == FuelRules.Jerrycan)
                {
                    Capability(e, "fuel", () => bay.FillAndPour());
                    if (e.Capabilities.Contains("fuel") && !e.Sources.Contains("pump"))
                    {
                        e.Sources.Add("pump");
                        e.Integrated = true;
                    }
                }
                if (def.FirstAid != null) Capability(e, "first_aid", () => clinic.TreatWith(def));
                if (def.Tool != null)
                    foreach (string action in Clinic.Actions)
                        if (def.Tool.Can(action)) Capability(e, action, () => clinic.Use(def, action));
                if (refilled.TryGetValue(def.Id, out List<ItemDefinition> refills))
                    foreach (ItemDefinition target in refills)
                    {
                        string name = target.Camera != null ? "camera" : target.Light != null ? "light" : "fire_start";
                        if (!e.Capabilities.Contains(name)) Capability(e, name, () => RefillWith(s, def, target));
                    }
                if (e.UsedBy.Count > 0) e.Capabilities.Add("material");
            }
            // Wool is shorn off sheep (the sweep's pasture proves it with every pair of shears).
            foreach (AnimalKind kind in AnimalKinds.All)
                if (!string.IsNullOrEmpty(kind.WoolItem) && results.TryGetValue(kind.WoolItem, out ItemEvidence we) && !we.Sources.Contains("animal:" + kind.Id))
                {
                    we.Sources.Add("animal:" + kind.Id);
                    we.Integrated = true;
                }
            foreach (string key in locks.KeysGiven)
                if (results.TryGetValue(key, out ItemEvidence ke) && !ke.Sources.Contains("padlock"))
                {
                    ke.Sources.Add("padlock");
                    ke.Integrated = true;
                }

            string path = Environment.GetEnvironmentVariable("AFTERFALL_ITEM_EVIDENCE");
            if (!string.IsNullOrEmpty(path))
            {
                var doc = new Dictionary<string, object> { { "generatedBy", "CatalogSweepTests" }, { "items", results } };
                File.WriteAllText(path, JsonConvert.SerializeObject(doc, Formatting.Indented, new JsonSerializerSettings { ContractResolver = new Newtonsoft.Json.Serialization.CamelCasePropertyNamesContractResolver() }));
            }

            var failures = new List<string>();
            foreach (KeyValuePair<string, ItemEvidence> kv in results)
                foreach (string err in kv.Value.Errors)
                    failures.Add(kv.Key + ": " + err);
            if (failures.Count > 0)
                Assert.Fail($"{failures.Count} problems in the catalogue sweep, for example:\n" + string.Join("\n", failures.GetRange(0, Math.Min(40, failures.Count))));
            Assert.Greater(results.Count, 1000, "the whole catalogue was swept");
        }

        [Test]
        public void CatalogLoot_IsDeterministic_AndAddsToWorldContainers()
        {
            ContentDatabase db = TestSupport.Content;
            CatalogLoot loot = CatalogLoot.Of(db);
            Assert.Greater(loot.PoolSize("kitchen"), 50, "the kitchen pool holds catalogue items");
            Assert.AreEqual(0, loot.PoolSize("start_cache"), "the start cache is left alone");
            var a = loot.Roll("kitchen", DeterministicRandom.Derive(9, "loot2:x"), 1f);
            var b = loot.Roll("kitchen", DeterministicRandom.Derive(9, "loot2:x"), 1f);
            Assert.AreEqual(a.Count, b.Count);
            for (int i = 0; i < a.Count; i++)
            {
                Assert.AreEqual(a[i].ItemId, b[i].ItemId);
                Assert.AreEqual(a[i].Quantity, b[i].Quantity);
            }

            int found = 0, rolls = 0;
            for (int i = 0; i < 200; i++)
            {
                var r = loot.Roll("kitchen", DeterministicRandom.Derive(9, "loot2:" + i), 1f);
                rolls += r.Count;
                foreach (ItemAmount x in r)
                {
                    Assert.IsTrue(db.Items.Contains(x.ItemId));
                    Assert.GreaterOrEqual(x.Quantity, 1);
                }
                if (r.Count > 0) found++;
            }
            Assert.Greater(found, 100, "most kitchen containers get something from the catalogue");
            Assert.LessOrEqual(rolls, 200 * CatalogLoot.MaxPicks);
            Assert.AreEqual(0, loot.Roll("kitchen", DeterministicRandom.Derive(9, "loot2:0"), 0f).Count, "no abundance, no catalogue loot");
        }

        [Test]
        public void BreakingDown_GivesTheMaterials_AllOrNothing_AndNeverEmptiesABag()
        {
            ContentDatabase db = ContentJson.Load(ContentJson.FromLookup(TestSupport.ReadContent));
            db.Items.Add(new ItemDefinition { Id = "t_shirt", Name = "Shirt", MaxStack = 1, Weight = 0.3f, Salvage = new List<ItemAmount> { new ItemAmount("cloth", 2) } });
            db.Items.Add(new ItemDefinition { Id = "t_radio", Name = "Radio", MaxStack = 1, Weight = 1f, Salvage = new List<ItemAmount> { new ItemAmount("copper_wire", 1), new ItemAmount("circuit_board", 1) } });
            db.Items.Add(new ItemDefinition { Id = "t_sack", Name = "Sack", MaxStack = 1, Weight = 0.3f, Container = new ContainerStats { Slots = 2, MaxWeight = 5 }, Salvage = new List<ItemAmount> { new ItemAmount("cloth", 1) } });
            var inv = new Inventory(new EntityId(9100), db.Items, 3, 0f, null, "Test");

            Assert.IsTrue(inv.TryAdd("t_shirt", 1));
            OpResult r = SalvageRules.BreakDown(inv, 0, db.Items);
            Assert.IsTrue(r.Ok, r.Message);
            Assert.AreEqual(0, inv.Count("t_shirt"));
            Assert.AreEqual(2, inv.Count("cloth"));

            Assert.IsFalse(SalvageRules.BreakDown(inv, 0, db.Items).Ok, "cloth itself does not break down");

            // Two slots taken (cloth, radio) and one free: wire and board need two, so nothing happens.
            Assert.IsTrue(inv.TryAdd("t_radio", 1));
            Assert.IsTrue(inv.TryAdd("stone", 1));
            int radio = -1;
            for (int i = 0; i < inv.SlotCount; i++) if (inv.GetSlot(i).ItemId == "t_radio") radio = i;
            OpResult full = SalvageRules.BreakDown(inv, radio, db.Items);
            Assert.IsFalse(full.Ok);
            Assert.AreEqual("inventory_full", full.Code);
            Assert.AreEqual(1, inv.Count("t_radio"), "the radio is kept when its parts do not fit");
            Assert.AreEqual(0, inv.Count("copper_wire"));

            var bagInv = new Inventory(new EntityId(9101), db.Items, 4, 0f, null, "Test");
            ItemState packed = ItemState.Default.WithContents(new[] { new ItemStack("stone", 2) });
            Assert.IsTrue(bagInv.TryAdd("t_sack", 1, -1, packed));
            OpResult bag = SalvageRules.BreakDown(bagInv, 0, db.Items);
            Assert.IsFalse(bag.Ok, "a bag with things in it is not torn up");
            Assert.AreEqual(1, bagInv.Count("t_sack"));
        }

        // ------------------------------------------------------------------ the checks

        private static void Check(ItemEvidence e, string what, Func<string> check, Action<bool> set)
        {
            string problem;
            try { problem = check(); }
            catch (Exception ex) { problem = ex.GetType().Name + ": " + ex.Message; }
            set(problem == null);
            if (problem != null) e.Errors.Add(what + ": " + problem);
        }

        private static void Capability(ItemEvidence e, string name, Func<string> check) =>
            Check(e, name, check, ok => { if (ok) e.Capabilities.Add(name); });

        private static string InventoryRoundTrip(ContentDatabase db, ItemDefinition def)
        {
            var inv = new Inventory(new EntityId(9001), db.Items, 6, 0f, null, "Sweep");
            int q = Math.Max(1, Math.Min(3, def.MaxStack));
            ItemState state = NewItems.StateOf(def);
            if (!inv.TryAdd(def.Id, q, -1, state)) return $"could not add {q}";
            if (inv.Count(def.Id) != q) return $"holds {inv.Count(def.Id)} after adding {q}";
            int removed = 0;
            for (int i = 0; i < inv.SlotCount; i++)
            {
                ItemStack st = inv.GetSlot(i);
                if (!st.IsEmpty) removed += inv.TakeFromSlot(i, st.Quantity).Quantity;
            }
            if (removed != q || inv.Count(def.Id) != 0) return $"removed {removed} of {q}";
            return null;
        }

        private static string SaveRoundTrip(ContentDatabase db, ItemDefinition def)
        {
            var inv = new Inventory(new EntityId(9002), db.Items, 4, 0f, null, "Sweep");
            if (!inv.TryAdd(def.Id, 1, -1, NewItems.StateOf(def))) return "could not add";
            string json = JsonConvert.SerializeObject(WorldStateMapper.ToDto(inv), JsonDefaults.Create(false));
            var warnings = new List<string>();
            Inventory back = WorldStateMapper.FromDto(JsonConvert.DeserializeObject<InventoryDto>(json, JsonDefaults.Create(false)), db, null, warnings);
            if (warnings.Count > 0) return "load warned: " + warnings[0];
            ItemStack a = inv.GetSlot(0), b = back.GetSlot(0);
            if (a.ItemId != b.ItemId || a.Quantity != b.Quantity || a.Durability != b.Durability) return "stack changed in the save";
            if (ItemState.StackKey(a.State) != ItemState.StackKey(b.State)) return "state changed in the save";
            return null;
        }

        /// <summary>Puts one of the item in the first hotbar slot of a player with an empty inventory and fresh vitals.</summary>
        private static int Give(GameSession s, ItemDefinition def)
        {
            s.Player.Inventory.ClearAll();
            s.Player.Vitals.Health = 80f;
            s.Player.Vitals.Hunger = 30f;
            s.Player.Vitals.Thirst = 30f;
            s.Player.Vitals.Stamina = 100f;
            s.Player.NextActionTime = 0;
            if (!s.Player.Inventory.TryAdd(def.Id, 1, -1, NewItems.StateOf(def))) return -1;
            for (int i = 0; i < s.Player.Inventory.SlotCount; i++)
                if (s.Player.Inventory.GetSlot(i).ItemId == def.Id) return i;
            return -1;
        }

        private static string Eat(GameSession s, ItemDefinition def)
        {
            int slot = Give(s, def);
            if (slot < 0) return "could not give it to the player";
            if (def.Food.Sealed)
            {
                // A sealed tin waits for an opener.
                if (s.UseItem(slot).Ok || s.Player.Inventory.Count(def.Id) != 1) return "a sealed tin was eaten without an opener";
                if (!s.Player.Inventory.TryAdd("tin_opener", 1)) return "could not hold a tin opener";
            }
            float hunger = s.Player.Vitals.Hunger;
            OpResult r = s.UseItem(slot);
            if (!r.Ok) return "eating refused: " + r.Message;
            if (s.Player.Inventory.Count(def.Id) != 0) return "still in the inventory after eating";
            if (def.Food.Calories > 0 && s.Player.Vitals.Hunger <= hunger) return "eating did not feed";
            if (!string.IsNullOrEmpty(def.Food.Returns) && s.Player.Inventory.Count(def.Food.Returns) == 0 && s.World.Drops.Count == 0)
                return "the leftover " + def.Food.Returns + " went missing";
            return null;
        }

        /// <summary>A sealed tin with this opener in the bag: refused without it, eaten with it, and the opener kept.</summary>
        private static string OpenTinWith(GameSession s, ContentDatabase db, ItemDefinition opener)
        {
            ItemDefinition tin = null;
            foreach (ItemDefinition d in db.Items.All)
                if (d.Food != null && d.Food.Sealed && (tin == null || string.CompareOrdinal(d.Id, tin.Id) < 0)) tin = d;
            if (tin == null) return "no sealed tin in the catalogue";
            int slot = Give(s, tin);
            if (slot < 0) return "could not hold the tin";
            if (s.UseItem(slot).Ok) return "the tin was eaten without an opener";
            if (!s.Player.Inventory.TryAdd(opener.Id, 1, -1, NewItems.StateOf(opener))) return "could not hold the opener";
            OpResult r = s.UseItem(slot);
            if (!r.Ok) return "refused with the opener: " + r.Message;
            if (s.Player.Inventory.Count(tin.Id) != 0) return "the tin was not eaten";
            if (s.Player.Inventory.Count(opener.Id) != 1) return "the opener was used up";
            return null;
        }

        private static int SlotHolding(Inventory inv, string id)
        {
            for (int i = 0; i < inv.SlotCount; i++)
                if (!inv.GetSlot(i).IsEmpty && inv.GetSlot(i).ItemId == id) return i;
            return -1;
        }

        /// <summary>Fish in the inventory, leaving out <paramref name="except"/> (bait that is also a fish).</summary>
        private static int Caught(Inventory inv, string except)
        {
            int n = 0;
            for (int i = 0; i < inv.SlotCount; i++)
            {
                ItemStack st = inv.GetSlot(i);
                if (!st.IsEmpty && st.ItemId != except && inv.Catalog.Get(st.ItemId).HasTag(FishingRules.CatchTag)) n += st.Quantity;
            }
            return n;
        }

        /// <summary>
        /// Casts from the lake's edge with this tackle (with a plain rod, and a hook unless it is a hook or a lure, where it is
        /// not a rod or a net) until a fish bites. A rod with nothing on its line is refused; bait is used one per cast.
        /// </summary>
        private static string FishWith(GameSession s, ContentDatabase db, ItemDefinition def)
        {
            bool caster = FishingRules.IsRodOrNet(def);
            ItemDefinition rod = caster ? def : db.Items.Get("fishing_rod");
            if (rod == null || rod.Tackle == null) return "no fishing rod in the catalogue";
            if (Give(s, rod) < 0) return "could not hold the rod";
            Inventory bag = s.Player.Inventory;
            if (!caster && !bag.TryAdd(def.Id, 1, -1, NewItems.StateOf(def))) return "could not hold it";
            Vec3 home = s.Player.Position;
            try
            {
                WorldLayout l = s.World.Layout;
                float r = 0f;
                while (r < l.LakeRadius * 3f && l.IsWater(l.LakeCenter.X + r, l.LakeCenter.Z)) r += 0.5f;
                s.Player.Position = l.Ground(l.LakeCenter.X + r + 1f, l.LakeCenter.Z);
                bool line = def.Tackle.Role == "hook" || def.Tackle.Role == "lure";
                bool bait = def.Tackle.Role == "bait";
                if (rod.Tackle.Role == "rod" && !line)
                {
                    if (s.CanFish(SlotHolding(bag, rod.Id)).Ok) return "a rod could be cast with nothing on its line";
                    if (!bag.TryAdd("fishing_hook", 1)) return "could not hold a hook";
                }
                for (int cast = 0; cast < 60; cast++)
                {
                    s.World.Clock.Advance(7.0);
                    if (!caster && bag.Count(def.Id) == 0)
                    {
                        if (!bait && !line) return "the tackle was used up";
                        bag.TryAdd(def.Id, 1, -1, NewItems.StateOf(def));
                    }
                    if (!line && rod.Tackle.Role == "rod" && bag.Count("fishing_hook") == 0) bag.TryAdd("fishing_hook", 1);
                    int slot = SlotHolding(bag, rod.Id);
                    if (slot < 0) return "the rod broke";
                    int baitBefore = bag.Count(def.Id), before = Caught(bag, def.Id);
                    OpResult c = s.Fish(slot);
                    if (!c.Ok) return "the cast was refused: " + c.Message;
                    if (bait && !def.HasTag(FishingRules.CatchTag) && bag.Count(def.Id) != baitBefore - 1) return "a cast did not use one bait";
                    if (Caught(bag, def.Id) > before) return null;
                }
                return "nothing bit in 60 casts";
            }
            finally
            {
                s.Player.Position = home;
            }
        }

        /// <summary>Sets the trap, baits it with a carrot, lets days pass until it catches, and packs it up with the catch.</summary>
        private static string TrapWith(GameSession s, ContentDatabase db, ItemDefinition def)
        {
            int slot = Give(s, def);
            if (slot < 0) return "could not hold it";
            Inventory bag = s.Player.Inventory;
            OpResult set = s.PlaceFromItem(slot, s.Player.Position + new Vec3(2f, 0f, -3f), 0f, new PlacementProbe(), out Structure trap);
            if (!set.Ok || trap == null) return "could not set it: " + set.Message;
            if (bag.Count(def.Id) != 0) return "it stayed in the backpack";
            if (trap.Storage == null || !trap.Storage.TryAdd("carrots", 1)) return "could not bait it";
            string caught = null;
            for (int i = 0; i < 4 && caught == null; i++) caught = TrapRules.Check(s.World, db, trap, trap.CheckedHour + 96.0);
            if (caught == null) return "caught nothing in sixteen baited days";
            if (trap.Storage.Count("carrots") != 0) return "the catch left the bait";
            OpResult packed = s.Construction.PackUp(trap, bag);
            if (!packed.Ok) return "packing up was refused: " + packed.Message;
            if (bag.Count(def.Id) != 1 || bag.Count(caught) != 1) return "packing up did not give back the trap and its catch";
            if (s.World.Structures.ContainsKey(trap.Id)) return "the trap was left standing";
            return null;
        }

        /// <summary>Lays out or pitches it: a bed (a respawn point), dry inside if a tent; packed up, it comes back as it was.</summary>
        private static string CampWith(GameSession s, ContentDatabase db, ItemDefinition def)
        {
            int slot = Give(s, def);
            if (slot < 0) return "could not hold it";
            Inventory bag = s.Player.Inventory;
            int durability = bag.GetSlot(slot).Durability;
            OpResult r = s.PlaceFromItem(slot, s.Player.Position + new Vec3(-2f, 0f, -3f), 0f, new PlacementProbe(), out Structure st);
            if (!r.Ok || st == null) return "could not set it up: " + r.Message;
            if (db.Building(st.DefId)?.IsBed != true) return "it is not a bed";
            if (CampRules.IsTent(def) && !Climate.IsSheltered(s.World, db, st.Position + new Vec3(0f, 0.5f, 0f))) return "it is not dry inside";
            EntityId spawn = s.Player.SpawnStructureId;
            OpResult rest = s.SetSpawnPoint(st.Id);
            s.Player.SpawnStructureId = spawn;
            if (!rest.Ok) return "it is no respawn point: " + rest.Message;
            OpResult packed = s.Construction.PackUp(st, bag);
            if (!packed.Ok) return "packing up was refused: " + packed.Message;
            int back = SlotHolding(bag, def.Id);
            if (back < 0) return "it did not come back";
            if (def.HasDurability && bag.GetSlot(back).Durability != durability) return "it came back with different wear";
            return null;
        }

        /// <summary>Blows the whistle: a noise at the survivor, as far as the item says, that the infected go to.</summary>
        private static string BlowWith(GameSession s, ItemDefinition def)
        {
            int slot = Give(s, def);
            if (slot < 0) return "could not hold it";
            s.Player.NextActionTime = 0;
            s.Player.Vitals.Stamina = 100f;
            s.Zombies.Noise.Expire(double.MaxValue);
            OpResult r = s.BlowWhistle(slot);
            if (!r.Ok) return "it would not blow: " + r.Message;
            foreach (NoiseEvent n in s.Zombies.Noise.Events)
                if (n.Source == WhistleRules.NoiseSource && Math.Abs(n.Radius - def.Whistle.Radius) < 0.01f && Vec3.DistanceXZ(n.Position, s.Player.Position) < 0.1f)
                    return null;
            return "no blast the infected could hear";
        }

        /// <summary>Takes a photograph: a print is carried and a shot is gone from the roll.</summary>
        private static string Photograph(GameSession s, ItemDefinition def)
        {
            int slot = Give(s, def);
            if (slot < 0) return "could not hold it";
            Inventory bag = s.Player.Inventory;
            int prints = bag.Count(CameraRules.Photo);
            s.Player.NextActionTime = 0;
            OpResult r = s.TakePhoto(slot);
            if (!r.Ok) return "no photograph: " + r.Message;
            if (bag.Count(CameraRules.Photo) != prints + 1) return "no print to keep";
            if (CameraRules.ShotsLeft(def, bag.GetSlot(slot)) != def.Camera.Shots - 1) return "the shot was not spent";
            bag.TryRemove(CameraRules.Photo, 1);
            return null;
        }

        /// <summary>Holds the umbrella in a shower: the rain's chill is kept off as by a waterproof coat.</summary>
        private static string UnderUmbrella(GameSession s, ContentDatabase db, ItemDefinition def)
        {
            int slot = Give(s, def);
            if (slot < 0) return "could not hold it";
            Inventory none = new Inventory(EntityId.None, db.Items, 1);
            float bare = WearRules.FeltTemperature(5f, none, db.Items, 0.6f, 0f, false);
            float under = WearRules.FeltTemperature(5f, none, db.Items, 0.6f, 0f, false, UmbrellaRules.Held(s.Player.Inventory, db.Items, slot));
            return under > bare ? null : "it kept no rain off";
        }

        /// <summary>The smoke masks each filter fits, by filter id.</summary>
        private static Dictionary<string, List<ItemDefinition>> MasksByFilter(ContentDatabase db)
        {
            var map = new Dictionary<string, List<ItemDefinition>>();
            foreach (ItemDefinition d in db.Items.All)
                if (MaskRules.IsMask(d))
                    foreach (string f in d.Mask.Filters)
                    {
                        if (!map.TryGetValue(f, out List<ItemDefinition> list)) map[f] = list = new List<ItemDefinition>();
                        list.Add(d);
                    }
            return map;
        }

        /// <summary>
        /// Wears the mask by a smoke bomb gone off at the survivor's feet: with a fresh filter they breathe clean (no stamina
        /// lost) and the filter is used; clogged, the smoke takes their stamina. The smoke and the mask are taken away after.
        /// </summary>
        private static string BreatheIn(GameSession s, ItemDefinition def)
        {
            Inventory bag = s.Player.Inventory;
            bag.ClearAll();
            s.Worn.ClearAll();
            Structure smoke = null;
            try
            {
                if (!bag.TryAdd(def.Id, 1)) return "could not hold it";
                OpResult worn = s.Wear(SlotHolding(bag, def.Id));
                if (!worn.Ok) return "it could not be worn: " + worn.Message;
                if (!bag.TryAdd("smoke_bomb", 1)) return "could not hold a smoke bomb";
                s.Player.NextActionTime = 0;
                Vec3 at = s.Player.Position + new Vec3(1f, 0f, 0f);
                OpResult thrown = s.ThrowItem(SlotHolding(bag, "smoke_bomb"), at, EntityId.None);
                if (!thrown.Ok) return "a smoke bomb would not throw: " + thrown.Message;
                foreach (Structure st in s.World.Structures.Values)
                    if (st.DefId == DeviceRules.PlacedDevice && st.SourceItem == "smoke_bomb" && Vec3.DistanceXZ(st.Position, at) < 0.5f) smoke = st;
                if (smoke == null) return "the smoke bomb did not land";
                for (int i = 0; i < 40 && smoke.EndsAt < 0.0; i++) TestSupport.Run(s, 0.1, 0.1);
                if (!s.Devices.SmokeAt(s.Player.Position)) return "the survivor is not in the smoke";
                SurvivalState v = s.Player.Vitals;
                v.Stamina = v.MaxStamina;
                TestSupport.Run(s, 3.0, 0.1);
                int mask = MaskRules.WornMask(s.Worn, s.Content.Items, out bool working);
                if (mask < 0 || !working || !s.BreathingFiltered) return "with a fresh filter it did not keep the smoke out";
                if (v.Stamina < v.MaxStamina - 0.5f) return $"masked, the smoke still took stamina ({v.Stamina:0.0} left)";
                if (MaskRules.FilterLeft(s.Worn.GetSlot(mask)) >= 1f) return "its filter was not used";
                // Clogged, it keeps nothing out.
                ItemStack on = s.Worn.GetSlot(mask);
                s.Worn.SetSlotRaw(mask, on.WithState((on.State ?? ItemState.Default).WithSpent(1f)));
                TestSupport.Run(s, 3.0, 0.1);
                if (s.BreathingFiltered || v.Stamina > v.MaxStamina - MaskRules.StaminaPerSecond * 2f)
                    return $"clogged, it still kept the smoke out ({v.Stamina:0.0} stamina left)";
                return null;
            }
            finally
            {
                if (smoke != null) s.World.RemoveStructure(smoke.Id);
                s.Worn.ClearAll();
                bag.ClearAll();
                s.Player.Vitals.Stamina = s.Player.Vitals.MaxStamina;
                s.Player.Vitals.Health = s.Player.Vitals.MaxHealth;
            }
        }

        /// <summary>
        /// Fits <paramref name="filter"/> into a clogged <paramref name="mask"/> in the backpack: refused with no filter
        /// carried, then the mask's filter is fresh and the filter used up.
        /// </summary>
        private static string FitInto(GameSession s, ItemDefinition filter, ItemDefinition mask)
        {
            Inventory bag = s.Player.Inventory;
            bag.ClearAll();
            if (!bag.TryAdd(mask.Id, 1)) return "could not hold the mask";
            int slot = SlotHolding(bag, mask.Id);
            bag.SetSlotRaw(slot, bag.GetSlot(slot).WithState(ItemState.Default.WithSpent(1f)));
            if (s.FitFilter(slot).Ok) return "a filter was fitted with none carried";
            if (!bag.TryAdd(filter.Id, 1)) return "could not hold it";
            OpResult r = s.FitFilter(slot);
            if (!r.Ok) return $"it would not go in the {mask.Name}: " + r.Message;
            if (bag.Count(filter.Id) != 0 || MaskRules.FilterLeft(bag.GetSlot(slot)) < 1f) return "the mask's filter is not fresh, or the filter was not used";
            bag.ClearAll();
            return null;
        }

        /// <summary>Sprays the burning campfire in front of the survivor: it goes out, and a burst is spent.</summary>
        private static string ExtinguishWith(GameSession s, Structure campfire, ItemDefinition def)
        {
            int slot = Give(s, def);
            if (slot < 0) return "could not hold it";
            campfire.Heater.Fuel.ClearAll();
            campfire.Heater.Fuel.TryAdd("wood", 2);
            campfire.Enabled = true;
            s.Player.Position = campfire.Position + new Vec3(-2f, 0f, 0f);
            s.Player.Yaw = 90f;
            int before = s.Player.Inventory.GetSlot(slot).Durability;
            s.Player.NextActionTime = 0;
            OpResult r = s.Extinguish(slot);
            bool burning = campfire.Enabled;
            campfire.Enabled = false;
            if (!r.Ok) return "it put nothing out: " + r.Message;
            if (burning) return "the campfire is still burning";
            ItemStack st = s.Player.Inventory.GetSlot(slot);
            if (st.ItemId == def.Id && st.Durability >= before) return "the burst used nothing";
            return null;
        }

        /// <summary>Treats a bottle of lake water with the tablets: it becomes safe water and a tablet is used.</summary>
        private static string PurifyWith(GameSession s, ContentDatabase db, ItemDefinition def)
        {
            int slot = Give(s, def);
            if (slot < 0) return "could not hold it";
            string vessel = null;
            foreach (ItemDefinition d in db.Items.All)
                if (d.Fluid != null && d.Tool == null && d.Fluid.AcceptsGroup("water") && d.Fluid.CapacityMl <= def.Purifier.Ml && (vessel == null || string.CompareOrdinal(d.Id, vessel) < 0)) vessel = d.Id;
            if (vessel == null) return "no vessel small enough for one tablet";
            Inventory bag = s.Player.Inventory;
            if (!bag.TryAdd(vessel, 1, -1, ItemState.Default.WithFluid("water_untreated", db.Items.Get(vessel).Fluid.CapacityMl))) return "no room for a bottle";
            int bottle = SlotHolding(bag, vessel);
            int before = PurifyRules.UsesLeft(bag.GetSlot(slot), def);
            s.Player.NextActionTime = 0;
            OpResult r = s.UseItem(slot);
            if (!r.Ok) return "it would not treat the water: " + r.Message;
            if (FluidRules.FluidOf(bag.GetSlot(bottle)) != "water") return "the water is still untreated";
            int after = SlotHolding(bag, def.Id) < 0 ? 0 : PurifyRules.UsesLeft(bag.GetSlot(SlotHolding(bag, def.Id)), def);
            bag.ClearAll();
            return after == before - 1 ? null : $"it used {before - after} tablets for one bottle";
        }

        /// <summary>
        /// A device thrown (its fuse) or set down (an infected walking onto a sensor, a radio trigger for a remote one), and
        /// what it does when it goes off: a blast or fire hurts an infected held beside it, smoke hides, a racket is heard;
        /// then it is spent. The radio trigger sets off a remote device.
        /// </summary>
        private static string DeviceWith(GameSession s, ItemDefinition def)
        {
            ItemDefinition dev = def.Device != null ? def : s.Content.Items.Get("noise_trap_remote");
            DeviceStats d = dev.Device;
            int slot = Give(s, dev);
            if (slot < 0) return "could not hold it";
            Inventory bag = s.Player.Inventory;
            Vec3 at = s.Player.Position + new Vec3(0f, 0f, 9f);
            // Only the infected this check places: any other drawn here by an earlier device's racket goes.
            foreach (ZombieState other in new List<ZombieState>(s.World.Zombies.Values))
                if (Vec3.DistanceXZ(other.Position, at) < 60f) s.World.Zombies.Remove(other.Id);
            ZombieState z = s.Zombies.Spawn(at + new Vec3(40f, 0f, 0f), "wanderer", new DeterministicRandom(11));
            try
            {
                Structure placed;
                if (DeviceRules.IsThrown(d))
                {
                    OpResult r = s.ThrowItem(slot, at, EntityId.None);
                    if (!r.Ok) return "it would not throw: " + r.Message;
                    placed = null;
                    foreach (Structure st in s.World.Structures.Values)
                        if (st.DefId == DeviceRules.PlacedDevice && st.SourceItem == dev.Id && Vec3.DistanceXZ(st.Position, at) < 0.5f) placed = st;
                    if (placed == null) return "it did not land as a device";
                    if (placed.FuseAt < 0.0) return "its fuse was not lit";
                }
                else
                {
                    OpResult r = s.PlaceFromItem(slot, at, 0f, new PlacementProbe(), out placed);
                    if (!r.Ok || placed == null) return "could not set it down: " + r.Message;
                    if (SlotHolding(bag, dev.Id) >= 0) return "it was set down and still carried";
                    if (d.Trigger == DeviceRules.Clock)
                    {
                        if (placed.FuseAt < 0.0) return "the alarm was not set as it was set down";
                    }
                    else
                    {
                        TestSupport.Run(s, DeviceRules.ArmSeconds + 0.5, 0.1);
                        if (placed.FuseAt >= 0.0 || placed.EndsAt >= 0.0) return "it went off by itself";
                    }
                    if (d.Trigger == DeviceRules.Remote)
                    {
                        if (!bag.TryAdd(DeviceRules.RadioTrigger, 1)) return "no room for the radio trigger";
                        s.Player.NextActionTime = 0;
                        OpResult click = s.SetOffDevices(SlotHolding(bag, DeviceRules.RadioTrigger));
                        if (!click.Ok) return "the radio trigger did not set it off: " + click.Message;
                    }
                }
                // An infected held beside it until it goes off.
                float health = z.Health;
                for (double t = 0; t < d.Fuse + 1.0 && placed.EndsAt < 0.0; t += 0.1)
                {
                    z.Position = placed.Position + new Vec3(0.6f, 0f, 0f);
                    TestSupport.Run(s, 0.1, 0.1);
                }
                if (placed.EndsAt < 0.0) return d.Trigger == DeviceRules.Sensor ? "an infected beside it did not set it off" : "it never went off";
                switch (d.Effect)
                {
                    case DeviceRules.Blast:
                        if (!(z.Health < health)) return "the blast did not hurt the infected beside it";
                        break;
                    case DeviceRules.Fire:
                        z.Position = placed.Position + new Vec3(0.6f, 0f, 0f);
                        TestSupport.Run(s, 1.0, 0.1);
                        if (!(z.Health < health)) return "the flames did not burn the infected in them";
                        break;
                    case DeviceRules.Smoke:
                        if (!s.Devices.Obscures(placed.Position + new Vec3(0f, 0f, 2f), placed.Position - new Vec3(0f, 0f, 2f))) return "its smoke hides nothing";
                        break;
                    default:
                        bool heard = false;
                        foreach (NoiseEvent n in s.Zombies.Noise.Events) heard |= n.Source == "device" && Vec3.DistanceXZ(n.Position, placed.Position) < 0.5f && n.Radius >= d.Radius - 0.01f;
                        if (!heard) return "its racket was not heard";
                        break;
                }
                TestSupport.Run(s, d.Seconds + 1.0, 0.25);
                if (d.Trigger == DeviceRules.Clock || d.Resets)
                {
                    if (!s.World.Structures.ContainsKey(placed.Id) || placed.EndsAt >= 0.0) return "it did not stop and wait";
                    s.Player.Position = placed.Position + new Vec3(1f, 0f, 0f);
                    OpResult up = s.Demolish(placed.Id);
                    if (!up.Ok || SlotHolding(bag, dev.Id) < 0) return "it could not be picked up to set again: " + up.Message;
                    return null;
                }
                if (s.World.Structures.ContainsKey(placed.Id)) return "it was never spent";
                return null;
            }
            finally
            {
                s.World.Zombies.Remove(z.Id);
                bag.ClearAll();
                s.Player.Vitals.Health = 80f;
            }
        }

        private static string DeployWith(GameSession s, ContentDatabase db, ItemDefinition def)
        {
            int slot = Give(s, def);
            if (slot < 0) return "could not hold it";
            Inventory bag = s.Player.Inventory;
            OpResult r = s.PlaceFromItem(slot, s.Player.Position + new Vec3(-2f, 0f, -3f), 0f, new PlacementProbe(), out Structure st);
            if (!r.Ok || st == null) return "could not set it up: " + r.Message;
            BuildingDefinition b = db.Building(st.DefId);
            if (SlotHolding(bag, def.Id) >= 0) return "it was set up and still carried";
            if (b?.Generator != null)
            {
                // A generator set up from the backpack joins a power network and gives its watts once it has fuel.
                if (!st.Generator.Fuel.TryAdd("fuel_can", 1)) return "it takes no fuel";
                st.Enabled = true;
                TestSupport.Run(s, 1.0, 0.25);
                PowerNetworkInfo net = s.Power.NetworkOf(st.Id);
                if (net == null || net.CapacityWatts < b.Generator.CapacityWatts - 1f) return "it gives no power: " + st.Generator.Status;
            }
            else
            {
                if (b == null || !b.IsDefensive || !b.BlocksMovement) return "it does not stand in the way of the infected";
                float health = st.Health;
                s.Construction.Damage(st, 5f, "the infected");
                if (st.Health >= health) return "it took no damage";
            }
            OpResult packed = s.Construction.PackUp(st, bag);
            if (!packed.Ok) return "packing up was refused: " + packed.Message;
            if (SlotHolding(bag, def.Id) < 0) return "it did not come back";
            return null;
        }

        private static string Drink(GameSession s, ContentDatabase db, ItemDefinition def)
        {
            int slot = Give(s, def);
            if (slot < 0) return "could not give it to the player";
            if (FluidRules.Contents(s.Player.Inventory.GetSlot(slot)) == 0)
            {
                FluidDefinition fill = null;
                if (db.Fluids.TryGetValue("water", out FluidDefinition water) && FluidRules.CanHold(def, water)) fill = water;
                else
                    foreach (FluidDefinition f in db.Fluids.Values)
                        if (FluidRules.CanHold(def, f)) { fill = f; break; }
                if (fill == null) return "holds no fluid at all";
                OpResult filled = FluidRules.Fill(s.Player.Inventory, slot, fill, db.Fluids);
                if (!filled.Ok) return "filling refused: " + filled.Message;
                if (!fill.Drinkable) return null;
            }
            ItemStack st = s.Player.Inventory.GetSlot(slot);
            FluidDefinition inside = db.Fluid(FluidRules.FluidOf(st));
            if (inside == null || !inside.Drinkable) return null;
            int before = FluidRules.Contents(st);
            OpResult r = s.UseItem(slot);
            if (!r.Ok) return "drinking refused: " + r.Message;
            if (FluidRules.Contents(s.Player.Inventory.GetSlot(slot)) >= before) return "drinking left it as full";
            return null;
        }

        private static string Consume(GameSession s, ItemDefinition def)
        {
            int slot = Give(s, def);
            if (slot < 0) return "could not give it to the player";
            OpResult r = s.UseItem(slot);
            if (!r.Ok) return "using it refused: " + r.Message;
            if (s.Player.Inventory.Count(def.Id) != 0) return "still in the inventory after use";
            return null;
        }

        private static string Swing(GameSession s, ItemDefinition def, ref ZombieState dummy)
        {
            int slot = Give(s, def);
            if (slot < 0) return "could not give it to the player";
            OpResult eq = s.UseItem(slot);
            if (!eq.Ok) return "equipping refused: " + eq.Message;
            if (s.EquippedItem?.Id != def.Id) return "not held after equipping";
            if (dummy == null || dummy.IsDead || !s.World.Zombies.ContainsKey(dummy.Id))
                dummy = s.Zombies.Spawn(s.Player.Position + new Vec3(0.8f, 0f, 0f), "wanderer", DeterministicRandom.Derive(Seed, "sweep:" + def.Id));
            dummy.Position = s.Player.Position + new Vec3(0.8f, 0f, 0f);
            dummy.Health = 10000f;
            OpResult r = s.MeleeAttack(new[] { dummy.Id });
            if (!r.Ok) return "swing refused: " + r.Message;
            if (dummy.Health >= 10000f) return "the blow did no damage";
            return null;
        }

        private static bool HasNodeFor(ContentDatabase db, ToolType type)
        {
            foreach (ResourceNodeDefinition n in db.ResourceNodes.Values)
                if (n.RequiredTool == type || n.PreferredTool == type) return true;
            return false;
        }

        private static string Harvest(GameSession s, ContentDatabase db, ItemDefinition def)
        {
            ResourceNodeState node = null;
            foreach (ResourceNodeState n in s.World.ResourceNodes.Values)
            {
                ResourceNodeDefinition nd = db.Node(n.DefId);
                if (nd == null || (nd.RequiredTool != def.Tool.Type && nd.PreferredTool != def.Tool.Type) || nd.Yields.Count == 0) continue;
                if (node == null || n.Id.Value < node.Id.Value) node = n;
            }
            if (node == null) return "no node in the world takes this tool";
            int slot = Give(s, def);
            if (slot < 0) return "could not give it to the player";
            if (!s.UseItem(slot).Ok) return "equipping refused";
            node.Depleted = false;
            node.RemainingHarvests = Math.Max(2, node.RemainingHarvests);
            s.Player.Position = node.Position;
            var got = new List<ItemAmount>();
            OpResult r = s.Harvest(node.Id, got);
            if (!r.Ok) return "harvest refused: " + r.Message;
            return null;
        }

        private static string WearIt(GameSession s, ItemDefinition def)
        {
            s.Worn.ClearAll();
            int slot = Give(s, def);
            if (slot < 0) return "could not give it to the player";
            float warmth = WearRules.Insulation(s.Worn, s.Content.Items), guard = WearRules.Protection(s.Worn, s.Content.Items);
            OpResult r = s.UseItem(slot);
            if (!r.Ok) return "putting it on refused: " + r.Message;
            if (s.Player.Inventory.Count(def.Id) != 0 || s.Worn.Count(def.Id) != 1) return "not moved from the backpack to the worn items";
            if (def.Wear.Insulation > 0.01f && WearRules.Insulation(s.Worn, s.Content.Items) <= warmth) return "wearing it is no warmer";
            if (def.Wear.Scratch + def.Wear.Bite > 1f && (def.Wear.Covers?.Length ?? 0) > 0 && WearRules.Protection(s.Worn, s.Content.Items) <= guard)
                return "wearing it protects nothing";
            int worn = WearRules.WornIndex(s.Worn, s.Content.Items, def.Wear.Slot);
            if (worn < 0) return "not found in its slot";
            OpResult off = s.TakeOff(worn);
            if (!off.Ok) return "taking it off refused: " + off.Message;
            if (s.Player.Inventory.Count(def.Id) != 1) return "not back in the backpack after taking it off";
            return null;
        }

        private static string ReadIt(GameSession s, ItemDefinition def)
        {
            int slot = Give(s, def);
            if (slot < 0) return "could not give it to the player";
            s.Player.Reading = null;
            s.Player.Activity = default;
            int before = s.World.Tech.GetProgress(UnlockTrigger.ReadItem, def.Id);
            OpResult r = s.UseItem(slot);
            if (!r.Ok) return "reading refused: " + r.Message;
            if (s.Player.Reading == null || s.Player.Reading.ItemId != def.Id) return "not reading it";
            double hour = s.World.Clock.SecondsPerGameHour;
            ItemDefinition done = ReadingRules.Tick(s.Player, s.Content.Items, def.Readable.Minutes / 120.0 * hour, hour, out string stopped);
            if (done != null || stopped != null) return "finished or stopped halfway through";
            done = ReadingRules.Tick(s.Player, s.Content.Items, def.Readable.Minutes / 60.0 * hour, hour, out stopped);
            if (done != def) return "not finished after its reading time" + (stopped != null ? ": " + stopped : "");
            string teaches = def.Readable.Teaches;
            bool canLearn = !string.IsNullOrEmpty(teaches) && s.Content.Techs.TryGetValue(teaches, out TechDefinition tech)
                && Array.TrueForAll(tech.Prerequisites ?? Array.Empty<string>(), s.World.Tech.Unlocked.Contains);
            ReadingRules.Finish(done, s.Tech);
            if (s.World.Tech.GetProgress(UnlockTrigger.ReadItem, def.Id) != before + 1) return "the read was not remembered";
            if (canLearn && !s.World.Tech.IsUnlocked(teaches)) return $"a finished manual did not teach {teaches}";
            return null;
        }

        private static string CarryIn(GameSession s, ContentDatabase db, ItemDefinition def)
        {
            int bag = Give(s, def);
            if (bag < 0) return "could not give it to the player";
            const string probe = "nails";
            s.Player.Inventory.TryAdd(probe, 20);
            int from = -1;
            for (int i = 0; i < s.Player.Inventory.SlotCount; i++) if (s.Player.Inventory.GetSlot(i).ItemId == probe) from = i;
            float before = s.Player.Inventory.TotalWeight;
            OpResult put = s.PutInBag(bag, from);
            if (!put.Ok) return "putting nails in refused: " + put.Message;
            ItemStack full = s.Player.Inventory.GetSlot(bag);
            if (s.Player.Inventory.Count(probe) != 0 || BagRules.Contents(full).Count != 1) return "the nails did not go into the bag";
            if (def.Container.WeightReduction > 0.01f && s.Player.Inventory.TotalWeight >= before - 1e-5f) return "carrying them in the bag is no lighter";

            // What a bag holds is saved with it.
            var inv = new Inventory(new EntityId(9003), db.Items, 2, 0f, null, "Sweep");
            inv.TryAddStack(full);
            var warnings = new List<string>();
            string json = JsonConvert.SerializeObject(WorldStateMapper.ToDto(inv), JsonDefaults.Create(false));
            Inventory back = WorldStateMapper.FromDto(JsonConvert.DeserializeObject<InventoryDto>(json, JsonDefaults.Create(false)), db, null, warnings);
            IReadOnlyList<ItemStack> saved = BagRules.Contents(back.GetSlot(0));
            if (saved.Count != 1 || saved[0].ItemId != probe || saved[0].Quantity != 20) return "the contents changed in the save";

            OpResult take = s.TakeOutOfBag(bag, 0);
            if (!take.Ok) return "taking out refused: " + take.Message;
            if (s.Player.Inventory.Count(probe) != 20 || BagRules.Contents(s.Player.Inventory.GetSlot(bag)).Count != 0) return "not everything came back out";
            return null;
        }

        private static string BreakDown(GameSession s, ItemDefinition def)
        {
            int slot = Give(s, def);
            if (slot < 0) return "could not give it to the player";
            OpResult r = s.BreakDown(slot);
            if (!r.Ok) return "breaking down refused: " + r.Message;
            if (s.Player.Inventory.Count(def.Id) != 0) return "still in the inventory after breaking it down";
            foreach (ItemAmount a in def.Salvage)
                if (s.Player.Inventory.Count(a.ItemId) < a.Quantity) return $"the {a.Quantity} {a.ItemId} it breaks into went missing";
            return null;
        }

        private static string Fuel(Structure campfire, ItemDefinition def)
        {
            // A campfire is a heater: its fuel store only takes what burns (InventoryFilter.Burnable).
            Inventory fuel = campfire.Heater?.Fuel;
            if (fuel == null) return "the campfire has no fuel store";
            fuel.ClearAll();
            if (!fuel.TryAdd(def.Id, 1, -1, NewItems.StateOf(def))) return "the campfire will not take it as fuel";
            return null;
        }

        // ------------------------------------------------------------------ firearms, lights and fire

        /// <summary>For each round and magazine, the first firearm that takes it.</summary>
        private static Dictionary<string, ItemDefinition> GunsByAmmo(ContentDatabase db)
        {
            var map = new Dictionary<string, ItemDefinition>(StringComparer.Ordinal);
            foreach (ItemDefinition d in db.Items.All)
            {
                if (d.Firearm == null) continue;
                if (!string.IsNullOrEmpty(d.Firearm.Ammo) && !map.ContainsKey(d.Firearm.Ammo)) map[d.Firearm.Ammo] = d;
                if (!string.IsNullOrEmpty(d.Firearm.Magazine) && !map.ContainsKey(d.Firearm.Magazine)) map[d.Firearm.Magazine] = d;
            }
            return map;
        }

        /// <summary>For each refill item, the lights (first) and fire starters it refills.</summary>
        private static Dictionary<string, List<ItemDefinition>> RefilledBy(ContentDatabase db)
        {
            var map = new Dictionary<string, List<ItemDefinition>>(StringComparer.Ordinal);
            foreach (ItemDefinition d in db.Items.All)
            {
                string refill = d.Light?.Refill ?? d.FireStarter?.Refill ?? d.Camera?.Film;
                if (string.IsNullOrEmpty(refill)) continue;
                if (!map.TryGetValue(refill, out List<ItemDefinition> list)) map[refill] = list = new List<ItemDefinition>();
                if (d.Light != null) list.Insert(0, d);
                else list.Add(d);
            }
            return map;
        }

        /// <summary>Loads the firearm from loose rounds (and an empty magazine), shoots a dummy until it is hit, then unloads it.</summary>
        private static string Shoot(GameSession s, ContentDatabase db, ItemDefinition gun, ref ZombieState dummy)
        {
            int slot = Give(s, gun);
            if (slot < 0) return "could not give it to the player";
            if (!s.UseItem(slot).Ok) return "equipping refused";
            if (s.HeldFirearm != gun) return "not held as a firearm";
            FirearmStats f = gun.Firearm;
            Inventory inv = s.Player.Inventory;
            int load = f.Capacity;
            if (FirearmRules.UsesMagazine(gun))
            {
                ItemDefinition mag = db.Items.Get(f.Magazine);
                if (!inv.TryAdd(mag.Id, 1, -1, NewItems.StateOf(mag))) return "could not give it its magazine";
                load = mag.Magazine.Capacity;
            }
            int carried = load + 5;
            if (!inv.TryAdd(f.Ammo, carried)) return "could not give it its rounds";
            OpResult r = s.Reload();
            if (!r.Ok) return "loading refused: " + r.Message;
            int inGun = FirearmRules.Rounds(inv.GetSlot(slot));
            if (inGun <= 0) return "nothing loaded";
            if (inv.Count(f.Ammo) + inGun != carried) return "rounds appeared or vanished while loading";

            if (dummy == null || dummy.IsDead || !s.World.Zombies.ContainsKey(dummy.Id))
                dummy = s.Zombies.Spawn(s.Player.Position + new Vec3(4f, 0f, 0f), "wanderer", DeterministicRandom.Derive(Seed, "sweep:" + gun.Id));
            dummy.Position = s.Player.Position + new Vec3(4f, 0f, 0f);
            dummy.Health = 10000f;
            int fired = 0;
            for (int i = 0; i < 20 && dummy.Health >= 10000f; i++)
            {
                s.Player.NextActionTime = 0;
                r = s.Fire(new[] { dummy.Id });
                if (r.Ok) fired++;
                else if (r.Code == "jammed")
                {
                    // Clearing a jam is a reload, once the jammed trigger pull is over.
                    s.Player.NextActionTime = 0;
                    OpResult cleared = s.Reload();
                    if (!cleared.Ok) return "clearing a jam refused: " + cleared.Message;
                }
                else return "shot refused: " + r.Message;
            }
            if (dummy.Health >= 10000f) return "twenty shots at 4 m and no hit";
            if (FirearmRules.Rounds(inv.GetSlot(slot)) != inGun - fired) return "a shot did not use one round";

            s.Player.NextActionTime = 0;
            if (FirearmRules.Rounds(inv.GetSlot(slot)) == 0 && FirearmRules.InsertedMagazine(inv.GetSlot(slot)) == null)
            {
                // The shots emptied it (a two-round shotgun that missed first): load it again, so unloading is still tried.
                r = s.Reload();
                if (!r.Ok) return "reloading refused: " + r.Message;
                s.Player.NextActionTime = 0;
            }
            r = s.Unload(slot);
            if (!r.Ok) return "unloading refused: " + r.Message;
            ItemStack after = inv.GetSlot(slot);
            if (FirearmRules.Rounds(after) != 0 || FirearmRules.InsertedMagazine(after) != null) return "still loaded after unloading";
            int back = inv.Count(f.Ammo);
            for (int i = 0; i < inv.SlotCount; i++)
            {
                ItemStack st = inv.GetSlot(i);
                if (!st.IsEmpty && st.ItemId == f.Magazine) back += FirearmRules.Rounds(st);
            }
            if (back != carried - fired) return $"unloading gave back {back} rounds of {carried - fired}";
            return null;
        }

        /// <summary>A round or magazine: a magazine is filled on its own first; then the firearm that takes it is loaded and fired.</summary>
        private static string ShootWith(GameSession s, ContentDatabase db, ItemDefinition ammo, ItemDefinition gun, ref ZombieState dummy)
        {
            if (ammo.Magazine != null)
            {
                int slot = Give(s, ammo);
                if (slot < 0) return "could not give it to the player";
                s.Player.Inventory.TryAdd(ammo.Magazine.Ammo, ammo.Magazine.Capacity + 3);
                OpResult r = s.Reload(slot);
                if (!r.Ok) return "filling the magazine refused: " + r.Message;
                if (FirearmRules.Rounds(s.Player.Inventory.GetSlot(slot)) != ammo.Magazine.Capacity) return "the magazine was not filled";
            }
            string shot = Shoot(s, db, gun, ref dummy);
            return shot == null ? null : $"in the {gun.Id}: {shot}";
        }

        /// <summary>Fits the accessory to a firearm it fits, checks it changes the firearm, and takes it off again.</summary>
        private static string FitIt(GameSession s, ContentDatabase db, ItemDefinition part)
        {
            ItemDefinition gun = null;
            foreach (ItemDefinition d in db.Items.All)
                if (d.Firearm != null && FirearmRules.Fits(d, part, out _)) { gun = d; break; }
            if (gun == null) return "fits no firearm";
            int gunSlot = Give(s, gun);
            if (gunSlot < 0) return "could not give the firearm";
            Inventory inv = s.Player.Inventory;
            inv.TryAdd(part.Id, 1, -1, NewItems.StateOf(part));
            int partSlot = -1;
            for (int i = 0; i < inv.SlotCount; i++) if (inv.GetSlot(i).ItemId == part.Id) partSlot = i;
            ShotStats before = FirearmRules.Stats(gun, inv.GetSlot(gunSlot), db.Items);
            OpResult r = s.Attach(gunSlot, partSlot);
            if (!r.Ok) return "fitting refused: " + r.Message;
            ShotStats with = FirearmRules.Stats(gun, inv.GetSlot(gunSlot), db.Items);
            if (inv.Count(part.Id) != 0 || FirearmRules.Parts(inv.GetSlot(gunSlot)).Count != 1) return "not moved onto the firearm";
            if (with.Range == before.Range && with.Accuracy == before.Accuracy && with.Cooldown == before.Cooldown
                && with.ReloadSeconds == before.ReloadSeconds && with.LightRadius == before.LightRadius) return "fitting it changes nothing";
            r = s.Detach(gunSlot, 0);
            if (!r.Ok) return "taking it off refused: " + r.Message;
            if (inv.Count(part.Id) != 1 || FirearmRules.Parts(inv.GetSlot(gunSlot)).Count != 0) return "not back in the backpack";
            return null;
        }

        /// <summary>Switches the light on (with matches if it needs a flame), checks it lights, drains it, and refills it.</summary>
        private static string LightIt(GameSession s, ContentDatabase db, ItemDefinition def)
        {
            int slot = Give(s, def);
            if (slot < 0) return "could not give it to the player";
            Inventory inv = s.Player.Inventory;
            if (def.Light.NeedsFlame) inv.TryAdd("matchbox", 1, -1, NewItems.StateOf(db.Items.Get("matchbox")));
            OpResult r = default;
            for (int i = 0; i < 10 && !LightRules.IsOn(inv.GetSlot(slot)); i++) r = s.ToggleLight(slot);
            if (!LightRules.IsOn(inv.GetSlot(slot))) return "switching on refused: " + r.Message;
            if (s.LightRadius < def.Light.Radius) return "carrying it lit lights nothing";
            var notes = new List<string>();
            LightRules.Tick(inv, db.Items, def.Light.Hours * 0.5, notes);
            float spent = LightRules.Spent(inv.GetSlot(slot));
            if (spent < 0.45f || spent > 0.55f) return $"half its hours left it {spent:0.00} spent";
            LightRules.Tick(inv, db.Items, def.Light.Hours * 0.6, notes);
            if (def.Light.BurnsAway)
                return inv.Count(def.Id) == 0 && notes.Count == 1 ? null : "did not burn away";
            if (LightRules.IsOn(inv.GetSlot(slot)) || notes.Count != 1) return "did not go out when spent";
            if (s.LightRadius > 0f) return "still lights when spent";
            if (string.IsNullOrEmpty(def.Light.Refill)) return null;
            inv.TryAdd(def.Light.Refill, 1, -1, NewItems.StateOf(db.Items.Get(def.Light.Refill)));
            r = s.Refill(slot);
            if (!r.Ok) return "refilling refused: " + r.Message;
            if (LightRules.Spent(inv.GetSlot(slot)) != 0f || inv.Count(def.Light.Refill) != 0) return "refilling did not use the refill or fill it";
            return null;
        }

        /// <summary>Lights the fuelled, put-out campfire with the fire starter, trying again if the flame goes out.</summary>
        private static string LightCampfire(GameSession s, Structure campfire, ItemDefinition def)
        {
            int slot = Give(s, def);
            if (slot < 0) return "could not give it to the player";
            campfire.Heater.Fuel.ClearAll();
            campfire.Heater.Fuel.TryAdd("wood", 2);
            campfire.Enabled = false;
            s.Player.Position = campfire.Position + new Vec3(1.5f, 0f, 0f);
            int uses = FireStartRules.UsesLeft(def, s.Player.Inventory.GetSlot(slot));
            OpResult r = default;
            for (int i = 0; i < 10 && !campfire.Enabled; i++)
            {
                s.Player.NextActionTime = 0;
                r = s.LightFire(campfire.Id, slot);
                if (!r.Ok && r.Code != "did_not_catch") return "lighting refused: " + r.Message;
            }
            bool lit = campfire.Enabled;
            campfire.Enabled = false;
            if (!lit) return "ten tries and the fire never caught: " + r.Message;
            ItemStack st = s.Player.Inventory.GetSlot(slot);
            if (st.ItemId == def.Id && FireStartRules.UsesLeft(def, st) >= uses) return "lighting it used nothing";
            return null;
        }

        private static void EmptyPlot(GameSession s, Structure plot)
        {
            plot.Crop.SeedId = "";
            plot.Crop.Growth = 0f;
            plot.Crop.Water = 100f;
            plot.Crop.Fertilized = false;
            plot.Crop.Protected = false;
            plot.Crop.Mulched = false;
            plot.Crop.LastSeedId = "";
            s.Player.Position = plot.Position + new Vec3(1.2f, 0f, 0f);
        }

        /// <summary>Plants the seed from the inventory in an empty, watered bed, sees it grow, ripens it and harvests the crop it names.</summary>
        private static string PlantIt(GameSession s, Structure plot, ItemDefinition def)
        {
            int slot = Give(s, def);
            if (slot < 0) return "could not give it to the player";
            EmptyPlot(s, plot);
            OpResult r = s.UseOnPlot(slot);
            if (!r.Ok) return "planting refused: " + r.Message;
            if (plot.Crop.SeedId != def.Id) return "the bed holds '" + plot.Crop.SeedId + "'";
            s.Farming.Tick(5.0);
            if (plot.Crop.Growth <= 0f) return "a watered seed did not grow";
            plot.Crop.Growth = 1f;
            s.Player.Inventory.ClearAll();
            r = s.HarvestCrop(plot.Id);
            if (!r.Ok) return "harvest refused: " + r.Message;
            if (s.Player.Inventory.Count(def.Seed.Crop) < 1) return "the harvest gave no " + def.Seed.Crop;
            if (plot.Crop.Planted) return "the bed was not emptied by the harvest";
            return null;
        }

        /// <summary>Puts fertiliser, mulch or a spray on the bed from the inventory and checks what it does and what is left of it.</summary>
        private static string TreatIt(GameSession s, Structure plot, ItemDefinition def)
        {
            int slot = Give(s, def);
            if (slot < 0) return "could not give it to the player";
            EmptyPlot(s, plot);
            string seed = s.Content.Building(plot.DefId).Farm.SeedItem;
            bool spray = def.Garden.Effect == GardenStats.Protect, mulch = def.Garden.Effect == GardenStats.Mulch;
            if (spray) plot.Crop.SeedId = seed;
            OpResult r = s.UseOnPlot(slot);
            if (!r.Ok) return "treating refused: " + r.Message;
            if (spray ? !plot.Crop.Protected : mulch ? !plot.Crop.Mulched : !plot.Crop.Fertilized) return "the bed was not treated";
            int left = s.Player.Inventory.Count(def.Id);
            if (def.Garden.Uses > 1 && left != 1) return $"a {def.Garden.Uses}-use item is gone after one use";
            if (def.Garden.Uses == 1 && left != 0) return "a single-use item was not used up";
            if (def.Garden.Uses == 1 && !string.IsNullOrEmpty(def.Garden.Empty) && s.Player.Inventory.Count(def.Garden.Empty) != 1) return "its empty was not left";
            plot.Crop.SeedId = seed;
            plot.Crop.Growth = 0f;
            plot.Crop.Water = 100f;
            s.Farming.Tick(10.0);
            float growth = plot.Crop.Growth;
            FarmSpec farm = s.Content.Building(plot.DefId).Farm;
            float plain = 10f / farm.GrowSeconds;
            if (!spray && !mulch && growth < plain * 1.4f) return $"fertilised growth {growth:0.0000} is not faster than {plain:0.0000}";
            if (mulch)
            {
                // A pump's irrigation keeps a plot wet whatever covers it; the bed is away from one.
                float dried = 100f - plot.Crop.Water, bare = farm.WaterPerSecond * 10f;
                if (plot.Crop.Irrigated) return "the bed is irrigated, so mulch could not be seen to keep it moist";
                if (dried <= 0f || dried > bare * 0.6f) return $"mulched soil dried by {dried:0.00} in 10 s, against {bare:0.00} bare";
                plot.Crop.Growth = 1f;
                s.Player.Inventory.ClearAll();
                if (!s.HarvestCrop(plot.Id).Ok) return "the mulched crop could not be harvested";
                if (plot.Crop.Mulched) return "the mulch outlasted the harvest";
            }
            if (spray)
            {
                plot.Crop.Growth = 1f;
                s.Player.Inventory.ClearAll();
                if (!s.HarvestCrop(plot.Id).Ok) return "the sprayed crop could not be harvested";
                if (s.Player.Inventory.Count(s.Content.Building(plot.DefId).Farm.CropItem) < s.Content.Building(plot.DefId).Farm.YieldMin + 1) return "the sprayed crop gave no more than an unsprayed one can";
            }
            return null;
        }

        /// <summary>Breaks ground for a tilled plot with nothing but the tool: the plot is finished and the tool worn.</summary>
        private static string TillWith(GameSession s, ItemDefinition def)
        {
            int slot = Give(s, def);
            if (slot < 0) return "could not give it to the player";
            int durability = s.Player.Inventory.GetSlot(slot).Durability;
            Vec3 at = s.Player.Position + new Vec3(0f, 0f, 2f);
            OpResult placed = s.PlaceBlueprint("tilled_plot", at, 0f, new PlacementProbe { Distance = 3f }, out Structure plot);
            if (!placed.Ok) return "placing refused: " + placed.Message;
            string problem = null;
            for (int i = 0; i < 40 && !plot.IsComplete && problem == null; i++)
            {
                OpResult r = s.BuildStep(plot.Id, 0.5f);
                if (!r.Ok) problem = "breaking ground refused: " + r.Message;
            }
            if (problem == null && (!plot.IsComplete || plot.Crop == null)) problem = "the plot was not finished";
            if (problem == null && def.HasDurability && s.Player.Inventory.Count(def.Id) == 1 && s.Player.Inventory.GetSlot(slot).Durability >= durability) problem = "the tool was not worn";
            s.World.RemoveStructure(plot.Id);
            return problem;
        }

        /// <summary>Harvests a ripe grain crop with the tool: the full harvest, and the tool worn.</summary>
        private static string ReapWith(GameSession s, Structure plot, ItemDefinition def, ItemDefinition grain)
        {
            if (grain == null) return "no grain seed in the catalogue";
            int slot = Give(s, def);
            if (slot < 0) return "could not give it to the player";
            int durability = s.Player.Inventory.GetSlot(slot).Durability;
            EmptyPlot(s, plot);
            plot.Crop.SeedId = grain.Id;
            plot.Crop.Growth = 1f;
            OpResult r = s.HarvestCrop(plot.Id);
            if (!r.Ok) return "harvest refused: " + r.Message;
            if (!r.Message.Contains(def.Name)) return "harvested by hand: " + r.Message;
            if (s.Player.Inventory.Count(grain.Seed.Crop) < grain.Seed.YieldMin) return "less than a full harvest";
            if (def.HasDurability && s.Player.Inventory.Count(def.Id) == 1 && s.Player.Inventory.GetSlot(slot).Durability >= durability) return "the tool was not worn";
            return null;
        }

        /// <summary>
        /// Crafts, with a tool, a recipe that names the tool's action: refused without it (when nothing else given meets
        /// it), then made with it, the tool kept and worn. Heavy tools (anvils) wait in a crate by the bench.
        /// </summary>
        /// <summary>
        /// A settlement of one colonist and a crate in a session of its own, for every radio: a broadcast set must bring the
        /// forecast, a ham radio must reach a survivor within its range, a walkie-talkie must bring the colonist's call.
        /// </summary>
        private sealed class RadioRoom
        {
            private readonly GameSession _s;
            private readonly ContentDatabase _db;
            private readonly Structure _crate;
            private readonly ColonistState _c;
            private readonly List<string> _calls = new List<string>();

            public RadioRoom(GameSession unused, ContentDatabase db)
            {
                _db = db;
                _s = TestSupport.NewSession(7171);
                _s.Threats.SpawningEnabled = false;
                foreach (EntityId id in new List<EntityId>(_s.World.Zombies.Keys)) _s.World.Zombies.Remove(id);
                Vec3 p = _s.Player.Position;
                TestSupport.Build(_s.World, "bed", new Vec3(p.X - 3, p.Y, p.Z));
                _crate = TestSupport.Build(_s.World, "storage_crate", new Vec3(p.X + 3, p.Y, p.Z));
                foreach (ColonistState c in _s.World.Colonists.Values)
                    if (_c == null && !c.Recruited) _c = c;
                _c.Position = new Vec3(p.X + 1, p.Y, p.Z + 1);
                OpResult joined = _s.Recruit(_c.Id);
                if (!joined.Ok) throw new InvalidOperationException("the sweep's colonist would not join: " + joined.Message);
                _s.Events.Subscribe<Notification>(n => { if (n.Message.Contains("(walkie)")) _calls.Add(n.Message); });
            }

            /// <summary>Switches the radio on (with a car battery when it runs off one) and does its kind's work.</summary>
            public string Use(ItemDefinition radio)
            {
                Inventory bag = _s.Player.Inventory;
                bag.ClearAll();
                _crate.Storage.ClearAll();
                _s.Player.NextActionTime = 0;
                try
                {
                    if (!bag.TryAdd(radio.Id, 1, -1, NewItems.StateOf(radio))) return "could not hold it";
                    int slot = SlotHolding(bag, radio.Id);
                    if (radio.Radio.Power == RadioRules.CarBattery)
                    {
                        if (_s.ToggleRadio(slot).Ok) return "it came on without a car battery";
                        if (!bag.TryAdd(RadioRules.CarBatteryItem, 1)) return "could not hold a car battery";
                    }
                    OpResult on = _s.ToggleRadio(slot);
                    if (!on.Ok) return "it would not switch on: " + on.Message;
                    switch (radio.Radio.Kind)
                    {
                        case RadioRules.Ham: return Call(radio, slot);
                        case RadioRules.Walkie: return Walkie(radio);
                        default: return _s.Forecast().ByRadio ? null : "the broadcast did not come through";
                    }
                }
                finally
                {
                    bag.ClearAll();
                    _crate.Storage.ClearAll();
                }
            }

            private string Call(ItemDefinition radio, int slot)
            {
                if (!_s.Forecast().ByRadio) return "a ham radio did not hear the broadcast";
                ColonistState far = _s.Colony.CreateSurvivor("Sweep Listener", _s.Player.Position + new Vec3(radio.Radio.Range * 0.8f, 0f, 0f), null);
                try
                {
                    OpResult r = _s.CallOnRadio(slot);
                    if (!r.Ok) return "the call was refused: " + r.Message;
                    bool marked = _s.World.Navigation.Markers.Exists(m => m.Name == "Survivor: " + far.Name);
                    if (!far.HeardOnRadio || !marked) return "the survivor within its range was not heard: " + r.Message;
                    return null;
                }
                finally
                {
                    _s.World.Colonists.Remove(far.Id);
                    foreach (Afterfall.Domain.World.MapMarker m in new List<Afterfall.Domain.World.MapMarker>(_s.World.Navigation.Markers))
                        _s.World.Navigation.RemoveMarker(m.Id);
                }
            }

            private string Walkie(ItemDefinition radio)
            {
                // A new game hour: the colonist may call again.
                _s.World.Clock.Advance(2 * _s.World.Clock.SecondsPerGameHour);
                _calls.Clear();
                if (!_crate.Storage.TryAdd(radio.Id, 1, -1, NewItems.StateOf(radio))) return "the settlement's set does not fit in the crate";
                ZombieState z = _s.Zombies.Spawn(_c.Position + new Vec3(5f, 0f, 0f), "wanderer", new DeterministicRandom(9));
                try
                {
                    _s.TickRadios(1.1);
                    return _calls.Count == 1 && _calls[0].Contains(_c.Name) ? null : "the colonist's call did not come through";
                }
                finally
                {
                    _s.World.Zombies.Remove(z.Id);
                }
            }
        }

        /// <summary>
        /// A settlement of one colonist and a crate with a sheep: a leash leads it home from out in the world and keeps it there;
        /// feed and a water dish set down feed and water it; a bow tie makes it a prize the colonist is proud of; shears take its
        /// fleece off as wool.
        /// </summary>
        private sealed class Pasture
        {
            private readonly GameSession _s;
            private readonly Structure _crate;
            private readonly ColonistState _c;
            private readonly AnimalState _sheep;

            public Pasture()
            {
                _s = TestSupport.NewSession(7171);
                _s.Threats.SpawningEnabled = false;
                foreach (EntityId id in new List<EntityId>(_s.World.Zombies.Keys)) _s.World.Zombies.Remove(id);
                Vec3 p = _s.Player.Position;
                TestSupport.Build(_s.World, "bed", new Vec3(p.X - 3, p.Y, p.Z));
                _crate = TestSupport.Build(_s.World, "storage_crate", new Vec3(p.X + 3, p.Y, p.Z));
                foreach (ColonistState c in _s.World.Colonists.Values)
                {
                    _c = c;
                    break;
                }
                _c.Position = new Vec3(p.X + 1, p.Y, p.Z + 1);
                OpResult joined = _s.Recruit(_c.Id);
                if (!joined.Ok) throw new InvalidOperationException("the sweep's colonist would not join: " + joined.Message);
                _sheep = LivestockRules.NewAnimal(_s.World, new AnimalSeed { Key = "sweep_sheep", Position = new Vec3(p.X + 4, p.Y, p.Z + 4) });
            }

            /// <summary>The sheep kept at the settlement beside the survivor, fed, watered and bare.</summary>
            private void Home()
            {
                Vec3 p = _crate.Position + new Vec3(1f, 0f, 3f);
                _s.Player.Position = p;
                _sheep.Position = _sheep.Home = _sheep.MoveTarget = p + new Vec3(1.5f, 0f, 0f);
                _sheep.Kept = true;
                _sheep.Led = false;
                _sheep.Leash = "";
                _sheep.BowTie = "";
                _sheep.Fed = _sheep.Watered = 1f;
                _sheep.Activity = AnimalActivity.Grazing;
                _sheep.Until = _s.World.Clock.ElapsedSeconds + 600.0;
                _s.Player.Inventory.ClearAll();
                _s.Player.NextActionTime = 0;
            }

            private int Give(ItemDefinition def)
            {
                if (!_s.Player.Inventory.TryAdd(def.Id, 1, -1, NewItems.StateOf(def))) return -1;
                return SlotHolding(_s.Player.Inventory, def.Id);
            }

            public string Use(ItemDefinition def)
            {
                Home();
                switch (def.Animal.Use)
                {
                    case AnimalSupplyStats.Feed: return Feed(def);
                    case AnimalSupplyStats.Water: return Water(def);
                    case AnimalSupplyStats.Leash: return Lead(def);
                    case AnimalSupplyStats.Dress: return Dress(def);
                    default: return $"unknown animal use '{def.Animal.Use}'";
                }
            }

            /// <summary>Set down by the pen, the feed feeds a hungry sheep a serving; packed up, the rest comes back.</summary>
            private string Feed(ItemDefinition def)
            {
                int slot = Give(def);
                if (slot < 0) return "could not hold it";
                OpResult set = _s.PlaceFromItem(slot, _s.Player.Position + new Vec3(-2f, 0f, 1f), 0f, new PlacementProbe(), out Structure feeder);
                if (!set.Ok || feeder == null) return "could not set it down: " + set.Message;
                int before = LivestockRules.Left(_s.Content, feeder);
                if (before != def.Animal.Servings) return $"set down with {before} feeds, not {def.Animal.Servings}";
                _sheep.Fed = 0.2f;
                _sheep.Until = 0.0;
                TestSupport.Run(_s, 30.0, 0.1);
                if (_sheep.Fed < 0.9f) return $"the hungry sheep did not eat from it ({_sheep.Activity}, {Vec3.DistanceXZ(_sheep.Position, feeder.Position):0.0} m away)";
                if (LivestockRules.Left(_s.Content, feeder) != before - 1) return "eating did not use a feed";
                OpResult packed = _s.Construction.PackUp(feeder, _s.Player.Inventory);
                if (!packed.Ok) return "packing up was refused: " + packed.Message;
                int back = SlotHolding(_s.Player.Inventory, def.Id);
                if (back < 0) return "it did not come back";
                if (LightRules.Spent(_s.Player.Inventory.GetSlot(back)) <= 0f) return "it came back full";
                return null;
            }

            /// <summary>Set down empty and filled from a bottle of water, the dish waters a thirsty sheep.</summary>
            private string Water(ItemDefinition def)
            {
                int slot = Give(def);
                if (slot < 0) return "could not hold it";
                OpResult set = _s.PlaceFromItem(slot, _s.Player.Position + new Vec3(-2f, 0f, 1f), 0f, new PlacementProbe(), out Structure dish);
                if (!set.Ok || dish == null) return "could not set it down: " + set.Message;
                if (_s.FillWaterDish(dish.Id).Ok) return "it was filled with no water carried";
                _s.Player.Inventory.TryAdd(LivestockRules.BottledWater, 2);
                OpResult poured = _s.FillWaterDish(dish.Id);
                if (!poured.Ok) return "water would not go in: " + poured.Message;
                _s.FillWaterDish(dish.Id);
                int before = LivestockRules.Left(_s.Content, dish);
                if (before < LivestockRules.DrinkMl) return $"only {before} ml in it after two bottles";
                _sheep.Watered = 0.2f;
                _sheep.Until = 0.0;
                TestSupport.Run(_s, 30.0, 0.1);
                if (_sheep.Watered < 0.9f) return $"the thirsty sheep did not drink from it ({_sheep.Activity})";
                if (LivestockRules.Left(_s.Content, dish) != before - LivestockRules.DrinkMl) return "drinking left the water as it was";
                return _s.Construction.PackUp(dish, _s.Player.Inventory).Ok ? null : "it would not pack up";
            }

            /// <summary>A sheep out in the world is led home on the leash, following the survivor, and let go there it is kept.</summary>
            private string Lead(ItemDefinition def)
            {
                Vec3 away = _crate.Position + new Vec3(45f, 0f, 0f);
                _sheep.Kept = false;
                _sheep.Position = _sheep.Home = _sheep.MoveTarget = away;
                _s.Player.Position = away + new Vec3(-2f, 0f, 0f);
                if (_s.LeadAnimal(_sheep.Id).Ok) return "led without a leash";
                if (Give(def) < 0) return "could not hold it";
                OpResult led = _s.LeadAnimal(_sheep.Id);
                if (!led.Ok) return "it would not clip on: " + led.Message;
                if (_s.Player.Inventory.Count(def.Id) != 0) return "the leash stayed in the backpack";
                // Walk home at a walk; the sheep keeps up.
                for (int i = 0; i < 40; i++)
                {
                    _s.Player.Position += new Vec3(-1f, 0f, 0f);
                    TestSupport.Run(_s, 0.5, 0.1);
                    if (!_sheep.Led) return $"the lead slipped {i} m along the way";
                }
                if (Vec3.DistanceXZ(_sheep.Position, _s.Player.Position) > 4f) return $"the sheep did not follow ({Vec3.DistanceXZ(_sheep.Position, _s.Player.Position):0.0} m behind)";
                OpResult go = _s.LetAnimalGo(_sheep.Id);
                if (!go.Ok) return "it would not let go: " + go.Message;
                if (!_sheep.Kept) return "let go at the settlement it is not kept";
                return _s.Player.Inventory.Count(def.Id) == 1 ? null : "the leash did not come back";
            }

            /// <summary>Tied on a kept sheep, the bow tie makes the colonist proud of a prize animal; untied, it comes back.</summary>
            private string Dress(ItemDefinition def)
            {
                ComfortKind prize = ComfortStats.KindOf(LivestockRules.Comforts.PrizeAnimal);
                TestSupport.Run(_s, ColonySystem.MoraleInterval * 1.5, 0.25);
                if (Reason(prize.Reason)) return "a prize animal with no bow tie";
                if (!Reason(ComfortStats.KindOf(LivestockRules.Comforts.Animals).Reason)) return "a kept sheep is no comfort";
                int slot = Give(def);
                if (slot < 0) return "could not hold it";
                _s.Player.Position = _sheep.Position + new Vec3(1f, 0f, 0f);
                OpResult tied = _s.DressAnimal(_sheep.Id, slot);
                if (!tied.Ok) return "it would not tie on: " + tied.Message;
                TestSupport.Run(_s, ColonySystem.MoraleInterval * 1.5, 0.25);
                bool proud = Reason(prize.Reason);
                _s.Player.Position = _sheep.Position + new Vec3(1f, 0f, 0f);
                OpResult untied = _s.UndressAnimal(_sheep.Id);
                if (!proud) return "a sheep in a bow tie is no prize: " + string.Join(", ", _c.MoraleReasons.ConvertAll(m => m.Reason));
                if (!untied.Ok || _s.Player.Inventory.Count(def.Id) != 1) return "it did not come back untied";
                return null;
            }

            private bool Reason(string reason)
            {
                foreach ((string r, float _) in _c.MoraleReasons)
                    if (r == reason) return true;
                return false;
            }

            /// <summary>The shears take a grown fleece off as wool (an electric pair spends a charge, hand shears wear).</summary>
            public string ShearWith(ItemDefinition def)
            {
                Home();
                _sheep.Fleece = 1f;
                if (_s.ShearAnimal(_sheep.Id).Ok) return "sheared without shears";
                int slot = Give(def);
                if (slot < 0) return "could not hold them";
                ItemStack before = _s.Player.Inventory.GetSlot(slot);
                _s.Player.Position = _sheep.Position + new Vec3(1f, 0f, 0f);
                OpResult r = _s.ShearAnimal(_sheep.Id);
                if (!r.Ok) return "shearing refused: " + r.Message;
                AnimalKind kind = LivestockRules.KindOf(_sheep);
                int wool = _s.Player.Inventory.Count(kind.WoolItem);
                int expect = kind.WoolYield + (def.Tool.Charges > 0 ? 1 : 0);
                if (wool != expect) return $"{wool} wool from a full fleece, not {expect}";
                if (_sheep.Fleece > 0f) return "the fleece is still on";
                ItemStack after = _s.Player.Inventory.GetSlot(slot);
                if (def.Tool.Charges > 0 && LightRules.Spent(after) <= LightRules.Spent(before)) return "the electric shears spent no charge";
                if (def.Tool.Charges == 0 && def.HasDurability && after.Durability >= before.Durability) return "the shears did not wear";
                if (_s.ShearAnimal(_sheep.Id).Ok) return "a shorn sheep was sheared again";
                return null;
            }
        }

        private sealed class ComfortHome
        {
            private readonly GameSession _s;
            private readonly Structure _crate;
            private readonly ColonistState _c;

            public ComfortHome()
            {
                _s = TestSupport.NewSession(7070);
                _s.Threats.SpawningEnabled = false;
                foreach (EntityId id in new List<EntityId>(_s.World.Zombies.Keys)) _s.World.Zombies.Remove(id);
                Vec3 p = _s.Player.Position;
                TestSupport.Build(_s.World, "bed", new Vec3(p.X - 3, p.Y, p.Z));
                _crate = TestSupport.Build(_s.World, "storage_crate", new Vec3(p.X + 3, p.Y, p.Z));
                foreach (ColonistState c in _s.World.Colonists.Values)
                {
                    _c = c;
                    break;
                }
                _c.Position = new Vec3(p.X + 1, p.Y, p.Z + 1);
                OpResult joined = _s.Recruit(_c.Id);
                if (!joined.Ok) throw new InvalidOperationException("the sweep's colonist would not join: " + joined.Message);
            }

            private bool Cheered(ComfortKind k)
            {
                foreach ((string reason, float points) in _c.MoraleReasons)
                    if (reason == k.Reason && Math.Abs(points - k.Points) < 0.01f) return true;
                return false;
            }

            /// <summary>Keeps the item in the settlement's crate: the colonist must name its kind among their reasons, and not before.</summary>
            public string Keep(ItemDefinition def)
            {
                ComfortKind kind = ComfortStats.KindOf(def.Comfort.Kind);
                if (kind == null) return $"unknown comfort kind '{def.Comfort.Kind}'";
                _crate.Storage.ClearAll();
                Power(false);
                TestSupport.Run(_s, ColonySystem.MoraleInterval * 1.5, 0.25);
                if (Cheered(kind)) return $"'{kind.Reason}' with nothing in store";
                if (!_crate.Storage.TryAdd(def.Id, 1, -1, NewItems.StateOf(def))) return "does not fit in the crate";
                // A kind that is no use without another (films without a screen) gets the other's first item too.
                if (kind.Needs.Length > 0 && !_crate.Storage.TryAdd(FirstOfKind(kind.Needs), 1)) return $"no room for something of '{kind.Needs}'";
                if (kind.Powered)
                {
                    // Screens and players are no comfort without power; a fuelled generator gives it.
                    TestSupport.Run(_s, ColonySystem.MoraleInterval * 1.5, 0.25);
                    if (Cheered(kind)) return $"'{kind.Reason}' without power";
                    Power(true);
                }
                TestSupport.Run(_s, ColonySystem.MoraleInterval * 1.5, 0.25);
                bool ok = Cheered(kind);
                string why = string.Join(", ", _c.MoraleReasons.ConvertAll(m => $"{m.Reason} {m.Points:+0;-0}"));
                _crate.Storage.ClearAll();
                Power(false);
                return ok ? null : $"kept in the crate, the colonist's reasons are {why}, not '{kind.Reason}'";
            }

            /// <summary>
            /// Sets the piece down beside the settlement's crate: the colonist must name its kind among their reasons while it
            /// stands there, and not while it is only stored in the crate; then it packs up whole again.
            /// </summary>
            /// <summary>
            /// A raised bed set down is a plot: a seed potato planted and watered grows, the bed will not be packed up while it
            /// does, and ripe, it is harvested for its potatoes.
            /// </summary>
            private string Grows(Structure st, Inventory bag)
            {
                if (st.Crop == null || _s.Content.Building(st.DefId).Farm == null) return "set down, it is no plot to grow a crop in";
                Vec3 was = _s.Player.Position;
                _s.Player.Position = st.Position + new Vec3(0f, 0f, 1.2f);
                try
                {
                    bag.ClearAll();
                    bag.TryAdd("seed_potato", 1);
                    bag.TryAdd("water_bottle", 1);
                    OpResult plant = _s.PlantCrop(st.Id);
                    if (!plant.Ok) return "a seed would not go in: " + plant.Message;
                    OpResult water = _s.WaterCrop(st.Id);
                    if (!water.Ok) return "it could not be watered: " + water.Message;
                    if (_s.Construction.PackUp(st, bag).Ok) return "it was packed up with a crop growing in it";
                    _s.Farming.Tick(60.0);
                    if (st.Crop.Growth <= 0f) return "watered, nothing grew in it";
                    st.Crop.Growth = 1f;
                    OpResult harvest = _s.HarvestCrop(st.Id);
                    if (!harvest.Ok || bag.Count("potato") == 0) return "the harvest gave nothing: " + harvest.Message;
                    bag.ClearAll();
                    return null;
                }
                finally
                {
                    _s.Player.Position = was;
                }
            }

            public string Furnish(ItemDefinition def)
            {
                bool fixture = FurnitureRules.ComfortOf(def.Furniture) == null;
                ComfortKind kind = ComfortStats.KindOf(FurnitureRules.ComfortOf(def.Furniture));
                if (kind == null && !fixture) return $"no comfort kind for furniture '{def.Furniture.Kind}'";
                bool store = def.Furniture.Kind == FurnitureRules.Storage;
                bool lamp = def.Furniture.Kind == FurnitureRules.Lamp;
                Power(false);
                _crate.Storage.ClearAll();
                if (!_crate.Storage.TryAdd(def.Id, 1)) return "does not fit in the crate";
                TestSupport.Run(_s, ColonySystem.MoraleInterval * 1.5, 0.25);
                if (kind != null && Cheered(kind)) return $"'{kind.Reason}' with it only stored in the crate";
                _crate.Storage.ClearAll();
                Inventory bag = _s.Player.Inventory;
                bag.ClearAll();
                if (!bag.TryAdd(def.Id, 1)) return "could not carry it";
                int slot = -1;
                for (int i = 0; i < bag.SlotCount && slot < 0; i++)
                    if (bag.GetSlot(i).ItemId == def.Id) slot = i;
                bool hangs = FurnitureRules.OnWall(def.Furniture);
                Vec3 at = _crate.Position + new Vec3(0f, hangs ? 1.2f : 0f, 4f);
                // A piece that hangs needs a wall: aimed at open air it is refused, and nothing leaves the backpack.
                if (hangs && (_s.PlaceFromItem(slot, at, 0f, new PlacementProbe(), out _).Ok || bag.Count(def.Id) != 1)) return "it was hung on thin air";
                OpResult set = _s.PlaceFromItem(slot, at, 0f, new PlacementProbe { OnWall = hangs }, out Structure st);
                if (!set.Ok || st == null) return "could not set it down: " + set.Message;
                if (st.DefId != FurnitureRules.BuildingOf(def.Furniture)) return $"it became '{st.DefId}'";
                if (lamp && (st.Power == null || _s.Content.Building(st.DefId).Light == null)) return "set down, it is no light on the grid";
                CoolerSpec cooler = _s.Content.Building(st.DefId).Cooler;
                if (!string.IsNullOrEmpty(def.Furniture.Cold) && (st.Power == null || cooler == null)) return "set down, it is no cold store on the grid";
                bool plumbed = kind != null && kind.Needs == ComfortStats.RunningWater;
                // A comfort that needs another (a stage needs an instrument to play) is tried without it, then with a thing that
                // gives it in the crate.
                ItemDefinition partner = null;
                if (kind != null && !plumbed && !string.IsNullOrEmpty(kind.Needs))
                    foreach (ItemDefinition other in _s.Content.Items.All)
                        if (other.Comfort != null && other.Comfort.Kind == kind.Needs)
                        {
                            partner = other;
                            break;
                        }
                if (kind != null && !plumbed && !string.IsNullOrEmpty(kind.Needs) && partner == null) return $"nothing gives '{kind.Needs}', which it needs";
                if (kind != null && (kind.Powered || plumbed))
                {
                    // Lamplight is no comfort without power, a washroom none without running water; a fuelled generator,
                    // and a water pump on it, give them.
                    TestSupport.Run(_s, ColonySystem.MoraleInterval * 1.5, 0.25);
                    if (Cheered(kind)) return $"'{kind.Reason}' without power or running water";
                    Power(true);
                    if (plumbed)
                    {
                        TestSupport.Run(_s, ColonySystem.MoraleInterval * 1.5, 0.25);
                        if (Cheered(kind)) return $"'{kind.Reason}' without running water";
                        string water = Water(true);
                        if (water != null) return water;
                    }
                }
                if (partner != null)
                {
                    TestSupport.Run(_s, ColonySystem.MoraleInterval * 1.5, 0.25);
                    if (Cheered(kind)) return $"'{kind.Reason}' without '{kind.Needs}'";
                    if (!_crate.Storage.TryAdd(partner.Id, 1)) return $"{partner.Id} does not fit in the crate";
                }
                TestSupport.Run(_s, ColonySystem.MoraleInterval * 1.5, 0.25);
                bool ok = fixture || Cheered(kind);
                string why = string.Join(", ", _c.MoraleReasons.ConvertAll(m => $"{m.Reason} {m.Points:+0;-0}"));
                _crate.Storage.ClearAll();
                Water(false);
                Power(false);
                BuildingDefinition built = _s.Content.Building(st.DefId);
                if (def.Furniture.Kind == FurnitureRules.Cooker)
                {
                    string cooks = Cooks(st, built.Cooker);
                    if (cooks != null) return cooks;
                }
                if (def.Furniture.Kind == FurnitureRules.Fire)
                {
                    string burns = Burns(st, built);
                    if (burns != null) return burns;
                }
                if (def.Furniture.Kind == FurnitureRules.Bed)
                {
                    string sleeps = Sleeps(st, def);
                    if (sleeps != null) return sleeps;
                }
                if (def.Furniture.Kind == FurnitureRules.Machine)
                {
                    string works = Works(st, built);
                    if (works != null) return works;
                }
                if (def.Furniture.Kind == FurnitureRules.Planter)
                {
                    string grows = Grows(st, bag);
                    if (grows != null) return grows;
                }
                if (store)
                {
                    // A store holds what it says and is the settlement's; it will not come up with anything in it.
                    if (st.Storage == null || st.Storage.SlotCount != def.Furniture.Slots) return $"it holds {st.Storage?.SlotCount ?? 0} stacks, not {def.Furniture.Slots}";
                    if (st.IsGear) return "it is the survivor's gear, not the settlement's storage";
                    if (cooler != null)
                    {
                        string cold = Chills(st, cooler);
                        if (cold != null) return cold;
                    }
                    st.Storage.ClearAll();
                    if (!st.Storage.TryAdd("stone", 1)) return "nothing could be put in it";
                    if (_s.Construction.PackUp(st, bag).Ok) return "it was packed up with a stone in it";
                    st.Storage.ClearAll();
                }
                OpResult packed = _s.Construction.PackUp(st, bag);
                if (!packed.Ok) return "packing up was refused: " + packed.Message;
                if (bag.Count(def.Id) != 1) return "it did not come back whole";
                bag.ClearAll();
                return ok ? null : $"set down by the crate, the colonist's reasons are {why}, not '{kind?.Reason}'";
            }

            /// <summary>
            /// A bed set down is a bed: the survivor resting on it makes it their respawn point, and the colonist who sleeps in
            /// it counts its rest. The respawn point and the colonist's own bed are put back.
            /// </summary>
            private string Sleeps(Structure st, ItemDefinition def)
            {
                if (_s.Content.Building(st.DefId)?.IsBed != true) return "set down, it is no bed";
                Vec3 was = _s.Player.Position;
                EntityId spawn = _s.Player.SpawnStructureId, home = _c.HomeBed;
                try
                {
                    _s.Player.Position = st.Position + new Vec3(1f, 0f, 0f);
                    OpResult rest = _s.SetSpawnPoint(st.Id);
                    if (!rest.Ok || _s.Player.SpawnStructureId != st.Id) return "it is no respawn point: " + rest.Message;
                    _c.HomeBed = st.Id;
                    TestSupport.Run(_s, ColonySystem.MoraleInterval * 1.5, 0.25);
                    bool rested = _c.MoraleReasons.Exists(m => m.Reason == "a proper bed to sleep in" && Math.Abs(m.Points - def.Furniture.Rest) < 0.01f);
                    if (def.Furniture.Rest > 0f && !rested)
                        return "sleeping in it, the colonist's reasons are " + string.Join(", ", _c.MoraleReasons.ConvertAll(m => $"{m.Reason} {m.Points:+0;-0}"));
                    return null;
                }
                finally
                {
                    _s.Player.Position = was;
                    _s.Player.SpawnStructureId = spawn;
                    _c.HomeBed = home;
                }
            }

            /// <summary>
            /// A cold store wired to a running generator of its own keeps bread: four hours on, the bread has aged only the
            /// share the cold does not take off. The generator is taken away again, and the store is left empty.
            /// </summary>
            private string Chills(Structure st, CoolerSpec cooler)
            {
                Structure gen = TestSupport.Build(_s.World, "generator", st.Position + new Vec3(2.5f, 0f, 0f));
                try
                {
                    gen.Generator.Fuel.TryAdd("fuel_can", 1);
                    OpResult wired = _s.ConnectPower(st.Id, gen.Id);
                    if (!wired.Ok && !_s.World.HasPowerLink(st.Id, gen.Id)) return "it could not be wired to a generator: " + wired.Message;
                    TestSupport.Run(_s, 1.0, 0.25);
                    if (!ColdStorage.IsCold(_s.Content, st)) return "with a generator running it is not cold: " + st.Power.Reason;
                    if (Math.Abs(st.Power.DemandWatts - cooler.PowerWatts) > 1e-3f) return $"it draws {st.Power.DemandWatts:0} W, not {cooler.PowerWatts:0} W";
                    st.Storage.ClearAll();
                    if (!st.Storage.TryAdd("bread", 1)) return "bread could not be put in it";
                    SimulationClock clock = _s.World.Clock;
                    clock.Advance(clock.SecondsPerGameHour * 4.0);
                    TestSupport.Run(_s, 1.0, 0.25);
                    ItemState state = null;
                    for (int i = 0; i < st.Storage.SlotCount; i++)
                        if (st.Storage.GetSlot(i).ItemId == "bread") state = st.Storage.GetSlot(i).State;
                    double age = FoodRules.AgeHours(state, clock.GameHours), most = 4.0 * (1.0 - cooler.Keep) + 0.2;
                    if (state == null || age > most) return $"bread in it aged {age:0.00} h in four hours, more than {most:0.00} h";
                    return null;
                }
                finally
                {
                    st.Storage.ClearAll();
                    _s.World.RemoveStructure(gen.Id);
                }
            }

            /// <summary>
            /// A cooker wired to a running generator of its own cooks what a fire cooks while the survivor stands at it, drawing
            /// its watts, and draws nothing once they walk away. The generator is taken away again.
            /// </summary>
            private string Cooks(Structure st, CookerSpec cooker)
            {
                if (cooker == null || st.Power == null) return "set down, it is no cooker on the grid";
                Structure gen = TestSupport.Build(_s.World, "generator", st.Position + new Vec3(2.5f, 0f, 0f));
                Vec3 was = _s.Player.Position;
                Inventory bag = _s.Player.Inventory;
                try
                {
                    gen.Generator.Fuel.TryAdd("fuel_can", 1);
                    OpResult wired = _s.ConnectPower(st.Id, gen.Id);
                    if (!wired.Ok && !_s.World.HasPowerLink(st.Id, gen.Id)) return "it could not be wired to a generator: " + wired.Message;
                    bag.TryAdd("potato", 1);
                    _s.Player.Position = st.Position + new Vec3(0f, 0f, 1.5f);
                    TestSupport.Run(_s, 1.0, 0.25);
                    if (!st.Power.Powered) return "with a generator running and the survivor at it, it has no power: " + st.Power.Reason;
                    if (Math.Abs(st.Power.DemandWatts - cooker.PowerWatts) > 1e-3f) return $"it draws {st.Power.DemandWatts:0} W, not {cooker.PowerWatts:0} W";
                    CraftCheck bake = _s.CheckRecipe("bake_potato");
                    if (!bake.CanCraft) return "powered, it bakes no potato: " + bake.Reason;
                    _s.Player.Position = st.Position + new Vec3(0f, 0f, 30f);
                    TestSupport.Run(_s, 1.0, 0.25);
                    if (st.Power.Powered || st.Power.DemandWatts > 0f) return $"with nobody at it, it still draws {st.Power.DemandWatts:0} W";
                    return null;
                }
                finally
                {
                    _s.Player.Position = was;
                    bag.TryRemove("potato", bag.Count("potato"));
                    _s.World.RemoveStructure(gen.Id);
                }
            }

            /// <summary>
            /// A workshop machine wired to a generator of its own does its work only while the generator runs: a forge, given a
            /// furnace recipe, its inputs and charcoal, smelts only while its blower has power; with the survivor at it, a bench
            /// grinder sharpens a dull blade without a whetstone, a key cutting machine copies a key without a file and a concrete
            /// mixer can mix three buckets, each drawing its watts. The generator is taken away again.
            /// </summary>
            private string Works(Structure st, BuildingDefinition b)
            {
                if (st.Power == null || (b.Machine == null && b.Cooker == null)) return "set down, it is no machine on the grid";
                Structure gen = TestSupport.Build(_s.World, "generator", st.Position + new Vec3(2.5f, 0f, 0f));
                Vec3 was = _s.Player.Position;
                Inventory bag = _s.Player.Inventory;
                try
                {
                    OpResult wired = _s.ConnectPower(st.Id, gen.Id);
                    if (!wired.Ok && !_s.World.HasPowerLink(st.Id, gen.Id)) return "it could not be wired to a generator: " + wired.Message;
                    _s.Player.Position = st.Position + new Vec3(0f, 0f, 1.5f);
                    if (b.Machine != null) return Smelts(st, b, gen);
                    string station = b.CraftingStation;
                    TestSupport.Run(_s, 1.0, 0.25);
                    if (st.Power.Powered) return "it has power with the generator empty";
                    string idle = Use(station, false);
                    if (idle != null) return idle;
                    gen.Generator.Fuel.TryAdd("fuel_can", 1);
                    TestSupport.Run(_s, 1.0, 0.25);
                    if (!st.Power.Powered) return "with a generator running and the survivor at it, it has no power: " + st.Power.Reason;
                    if (Math.Abs(st.Power.DemandWatts - b.Cooker.PowerWatts) > 1e-3f) return $"it draws {st.Power.DemandWatts:0} W, not {b.Cooker.PowerWatts:0} W";
                    return Use(station, true);
                }
                finally
                {
                    _s.Player.Position = was;
                    _s.Player.NextActionTime = 0;
                    bag.ClearAll();
                    if (st.Machine != null)
                    {
                        st.Machine.Input.ClearAll();
                        st.Machine.Output.ClearAll();
                        st.Machine.Fuel?.ClearAll();
                    }
                    _s.World.RemoveStructure(gen.Id);
                }
            }

            /// <summary>The forge's work: a furnace recipe made only once the generator feeding its blower runs.</summary>
            private string Smelts(Structure st, BuildingDefinition b, Structure gen)
            {
                RecipeDefinition recipe = null;
                foreach (RecipeDefinition r in _s.Content.Recipes.Values)
                    if (r.Station == b.Machine.Station && string.IsNullOrEmpty(r.RequiredTech) && r.Inputs.Count <= b.Machine.InputSlots
                        && r.Outputs.Count <= b.Machine.OutputSlots && (recipe == null || string.CompareOrdinal(r.Id, recipe.Id) < 0)) recipe = r;
                if (recipe == null) return $"no '{b.Machine.Station}' recipe it could make";
                OpResult set = _s.SetMachineRecipe(st.Id, recipe.Id);
                if (!set.Ok) return "it would not take a recipe: " + set.Message;
                foreach (ItemAmount a in recipe.Inputs)
                    if (!st.Machine.Input.TryAdd(a.ItemId, a.Quantity)) return $"it would not take {a.ItemId}";
                if (st.Machine.Fuel == null || !st.Machine.Fuel.TryAdd("charcoal", 2)) return "it takes no charcoal";
                // Counted by finished cycles: the settlement's colonists haul a finished product away to storage.
                string made = recipe.Outputs[0].ItemId;
                int cycles = st.Machine.CompletedCycles;
                TestSupport.Run(_s, recipe.Duration + 5.0, 0.25);
                if (st.Machine.CompletedCycles > cycles) return "it smelted with no power for its blower";
                gen.Generator.Fuel.TryAdd("fuel_can", 1);
                TestSupport.Run(_s, recipe.Duration + 5.0, 0.25);
                if (st.Machine.CompletedCycles == cycles) return $"with fuel and power it made no {made}: {st.Machine.StatusDetail}";
                return null;
            }

            /// <summary>
            /// The work a hand-worked machine does for the survivor at it: refused without power (<paramref name="powered"/>
            /// false), done with it. Null when that is so.
            /// </summary>
            private string Use(string station, bool powered)
            {
                Inventory bag = _s.Player.Inventory;
                bag.ClearAll();
                _s.Player.NextActionTime = 0;
                switch (station)
                {
                    case FurnitureRules.GrinderStation:
                    {
                        ItemDefinition blade = null;
                        foreach (ItemDefinition d in _s.Content.Items.All)
                            if (SharpenRules.IsEdged(d) && (blade == null || string.CompareOrdinal(d.Id, blade.Id) < 0)) blade = d;
                        if (blade == null || !bag.TryAdd(blade.Id, 1, blade.MaxDurability / 4)) return "could not hold a dull blade";
                        OpResult r = _s.Sharpen(SlotHolding(bag, blade.Id));
                        if (r.Ok != powered) return powered ? "powered, it sharpened nothing: " + r.Message : "it sharpened a blade without power";
                        return null;
                    }
                    case FurnitureRules.KeyCutterStation:
                    {
                        if (!bag.TryAdd("key_blank", 1) || !bag.TryAddStack(new ItemStack(DoorRules.KeyItem, 1, 0, "sweep cutter"))) return "could not hold a key and a blank";
                        OpResult r = _s.CopyKey(SlotHolding(bag, DoorRules.KeyItem));
                        if (r.Ok != powered) return powered ? "powered, it cut no copy: " + r.Message : "it cut a key without power";
                        if (powered && (bag.Count(DoorRules.KeyItem) != 2 || bag.Count("key_blank") != 0)) return "no copy was cut from the blank";
                        return null;
                    }
                    case FurnitureRules.MixerStation:
                    {
                        RecipeDefinition mix = null;
                        foreach (RecipeDefinition r in _s.Content.Recipes.Values)
                            if (r.Station == station && (mix == null || string.CompareOrdinal(r.Id, mix.Id) < 0)) mix = r;
                        if (mix == null) return "nothing is mixed in it";
                        foreach (ItemAmount a in mix.Inputs)
                            if (!bag.TryAdd(a.ItemId, a.Quantity)) return $"could not hold {a.ItemId}";
                        CraftCheck c = _s.CheckRecipe(mix.Id);
                        if (c.CanCraft != powered) return powered ? "powered, it mixes nothing: " + c.Reason : "it mixes without power";
                        return null;
                    }
                    default:
                        return $"no work for the station '{station}'";
                }
            }

            /// <summary>
            /// A fire set down is laid unlit; fed with a log and lit with matches, it burns, warms the ground about it and cooks;
            /// burning, it will not pack up, and it can be put out.
            /// </summary>
            private string Burns(Structure st, BuildingDefinition b)
            {
                if (b.Heater == null || st.Heater == null || b.CraftingStation != "campfire") return "set down, it is no fire to cook at";
                if (st.Enabled) return "it was set down burning";
                Vec3 was = _s.Player.Position;
                Inventory bag = _s.Player.Inventory;
                try
                {
                    if (!st.Heater.Fuel.TryAdd("wood", 1)) return "it takes no logs";
                    bag.TryAdd("potato", 1);
                    bag.TryAdd("matches", 1, -1, NewItems.StateOf(_s.Content.Items.Get("matches")));
                    _s.Player.Position = st.Position + new Vec3(0f, 0f, 1.5f);
                    OpResult lit = default;
                    for (int i = 0; i < 10 && !st.Enabled; i++)
                    {
                        _s.Player.NextActionTime = 0;
                        lit = _s.LightFire(st.Id);
                    }
                    if (!st.Enabled) return "it could not be lit: " + lit.Message;
                    TestSupport.Run(_s, 1.0, 0.25);
                    if (!st.Heater.Lit) return "lit, it does not burn: " + st.Heater.Status;
                    if (Climate.HeatAt(st, b, st.Position + new Vec3(b.Heater.Radius * 0.4f, 0f, 0f)) <= 0f) return "burning, it warms nobody";
                    CraftCheck bake = _s.CheckRecipe("bake_potato");
                    if (!bake.CanCraft) return "burning, it bakes no potato: " + bake.Reason;
                    if (_s.Construction.PackUp(st, bag).Ok) return "it was packed up burning";
                    if (!_s.ToggleEnabled(st.Id).Ok || st.Enabled) return "it could not be put out";
                    return null;
                }
                finally
                {
                    _s.Player.Position = was;
                    bag.TryRemove("potato", bag.Count("potato"));
                    bag.TryRemove("matches", bag.Count("matches"));
                }
            }

            private Structure _pump;

            /// <summary>Builds (once) a water pump by the settlement on its generator's grid and switches it on, or off.</summary>
            private string Water(bool on)
            {
                if (_pump == null)
                {
                    if (!on) return null;
                    _pump = TestSupport.Build(_s.World, "water_pump", _crate.Position + new Vec3(6f, 0f, 3f));
                    OpResult wired = _s.ConnectPower(_pump.Id, _generator.Id);
                    if (!wired.Ok && !_s.World.HasPowerLink(_pump.Id, _generator.Id)) return "the water pump could not be wired to the generator: " + wired.Message;
                }
                _pump.Enabled = on;
                return null;
            }

            private Structure _generator;

            /// <summary>Builds (once) a generator by the settlement and fuels it, or empties it.</summary>
            private void Power(bool on)
            {
                if (_generator == null)
                {
                    if (!on) return;
                    _generator = TestSupport.Build(_s.World, "generator", _crate.Position + new Vec3(6f, 0f, 0f));
                }
                _generator.Generator.Fuel.ClearAll();
                _generator.Generator.BufferJoules = 0;
                if (on) _generator.Generator.Fuel.TryAdd("fuel_can", 2);
                _generator.Enabled = on;
            }

            private static string FirstOfKind(string kind)
            {
                string best = null;
                foreach (ItemDefinition d in TestSupport.Content.Items.All)
                    if (d.Comfort?.Kind == kind && (best == null || string.CompareOrdinal(d.Id, best) < 0)) best = d.Id;
                return best;
            }
        }

        private sealed class CraftCorner
        {
            // Actions proven elsewhere (gathering, building, sharpening): crafting is not their evidence.
            private static readonly HashSet<string> OtherEvidence = new HashSet<string>(StringComparer.Ordinal) { "hammer", "cut", "chop", "mine", "sharpen", "file", "till", "dig", "reap", "paint", "plaster", "lift", "inflate" };
            private readonly GameSession _s;
            private readonly ContentDatabase _db;
            private readonly Vec3 _spot;
            private readonly Structure _crate, _fire;
            private readonly Dictionary<string, RecipeDefinition> _recipeFor = new Dictionary<string, RecipeDefinition>(StringComparer.Ordinal);
            private readonly List<ItemDefinition> _tools = new List<ItemDefinition>();

            public CraftCorner(GameSession s, ContentDatabase db, Vec3 spot)
            {
                _s = s;
                _db = db;
                _spot = spot;
                TestSupport.Build(s.World, "workbench", spot + new Vec3(2f, 0f, 0f));
                _crate = TestSupport.Build(s.World, "storage_crate", spot + new Vec3(-2f, 0f, 0f));
                _fire = TestSupport.Build(s.World, "campfire", spot + new Vec3(0f, 0f, 2.5f));
                foreach (ItemDefinition d in db.Items.All)
                    if (d.Tool != null) _tools.Add(d);
                _tools.Sort((a, b) => string.CompareOrdinal(a.Id, b.Id));
                // For each action, the simplest recipe that names it: fewest tools, then fewest and lightest ingredients.
                var recipes = new List<RecipeDefinition>(db.Recipes.Values);
                recipes.Sort((a, b) => string.CompareOrdinal(a.Id, b.Id));
                foreach (RecipeDefinition r in recipes)
                {
                    if (!r.NeedsTools) continue;
                    foreach (string req in r.Tools)
                        foreach (string a in ToolActions.Alternatives(req))
                        {
                            if (OtherEvidence.Contains(a)) continue;
                            if (!_recipeFor.TryGetValue(a, out RecipeDefinition had) || Cost(r) < Cost(had)) _recipeFor[a] = r;
                        }
                }
            }

            private float Cost(RecipeDefinition r)
            {
                float kg = 0f;
                foreach (ItemAmount i in r.Inputs) kg += (_db.Items.TryGet(i.ItemId, out ItemDefinition d) ? d.Weight : 1f) * i.Quantity;
                return r.Tools.Count * 100f + r.Inputs.Count * 10f + kg;
            }

            /// <summary>The crafting actions this tool is proven by.</summary>
            public IEnumerable<string> ActionsOf(ItemDefinition def)
            {
                foreach (string a in _recipeFor.Keys)
                    if (def.Tool.Can(a)) yield return a;
            }

            private Inventory Home(ItemDefinition d) => d.Weight > 20f ? _crate.Storage : _s.Player.Inventory;

            /// <summary>Crafts at the corner, then puts the player back where they stood (other checks aim from there).</summary>
            public string CraftWith(ItemDefinition def, string action)
            {
                Vec3 stood = _s.Player.Position;
                try
                {
                    return CraftAtCorner(def, action);
                }
                finally
                {
                    _s.Player.Position = stood;
                }
            }

            private string CraftAtCorner(ItemDefinition def, string action)
            {
                RecipeDefinition r = _recipeFor[action];
                Inventory bag = _s.Player.Inventory;
                bag.ClearAll();
                _crate.Storage.ClearAll();
                _s.Player.Position = _spot;
                _s.Player.Crafting.Jobs.Clear();
                if (!string.IsNullOrEmpty(r.RequiredTech)) _s.World.Tech.Unlocked.Add(r.RequiredTech);
                _fire.Heater.Fuel.ClearAll();
                _fire.Heater.Fuel.TryAdd("wood", 2);
                _fire.Enabled = true;
                _fire.Heater.Lit = true;
                string mine = null;
                foreach (string req in r.Tools)
                    if (Array.IndexOf(ToolActions.Alternatives(req), action) >= 0) mine = req;
                // The other tools first (any that also meets this requirement is avoided), then the ingredients.
                var given = new List<ItemDefinition>();
                foreach (string req in r.Tools)
                {
                    if (req == mine) continue;
                    ItemDefinition other = _tools.Find(t => ToolActions.Satisfies(t, req) && !ToolActions.Satisfies(t, mine)) ?? _tools.Find(t => ToolActions.Satisfies(t, req));
                    if (other == null) return $"nothing meets {req}";
                    if (!Home(other).TryAdd(other.Id, 1, -1, NewItems.StateOf(other))) return $"could not hold {other.Id}";
                    given.Add(other);
                }
                foreach (ItemAmount i in r.Inputs)
                    if (!bag.TryAdd(i.ItemId, i.Quantity)) return $"could not hold {i.Quantity} {i.ItemId}";
                CraftCheck without = _s.CheckRecipe(r.Id);
                if (!given.Exists(g => ToolActions.Satisfies(g, mine)) && !without.MissingTools.Contains(mine))
                    return $"{r.Id} could be made without {ToolActions.Describe(mine)}";
                Inventory home = Home(def);
                if (!home.TryAdd(def.Id, 1, -1, NewItems.StateOf(def))) return "could not hold the tool";
                int slot = -1;
                for (int i = 0; i < home.SlotCount && slot < 0; i++)
                    if (home.GetSlot(i).ItemId == def.Id) slot = i;
                int durability = home.GetSlot(slot).Durability;
                ToolRef used = ToolActions.Find(mine, _s.ToolSources());
                if (used.ItemId != def.Id) return $"{used.ItemId} was taken for {mine} instead";
                OpResult q = _s.Craft(r.Id);
                if (!q.Ok) return $"{r.Id} refused: {q.Message}";
                if (def.HasDurability && home.Count(def.Id) == 1 && home.GetSlot(slot).Durability >= durability) return "the tool was not worn";
                if (home.Count(def.Id) == 0 && !def.HasDurability) return "the tool was used up";
                RecipeDefinition done = _s.Player.Crafting.Tick(r.Duration + 1f, bag, _db.Recipes);
                if (done != r) return $"{r.Id} did not finish";
                foreach (ItemAmount o in r.Outputs)
                    if (bag.Count(o.ItemId) + _crate.Storage.Count(o.ItemId) < o.Quantity) return $"{r.Id} did not make {o.ItemId}";
                return null;
            }
        }

        /// <summary>Carries the compass: the heading reads to the degree with it and not at all without it.</summary>
        private static string CompassWith(GameSession s, ContentDatabase db, ItemDefinition def)
        {
            s.Player.Inventory.ClearAll();
            if (CompassRules.Reading(s.Player.Inventory, db.Items, 47f).Length > 0) return "a heading without a compass";
            if (Give(s, def) < 0) return "could not give it to the player";
            string read = CompassRules.Reading(s.Player.Inventory, db.Items, 407f);
            return read == "Heading 047\u00B0 NE" ? null : $"read \"{read}\"";
        }

        /// <summary>Sharpens a dull edged blade with the whetstone or file: the blade comes back and the sharpener wears.</summary>
        private static string SharpenWith(GameSession s, ContentDatabase db, ItemDefinition def)
        {
            ItemDefinition blade = null;
            foreach (ItemDefinition d in db.Items.All)
                if (SharpenRules.IsEdged(d) && !SharpenRules.IsSharpener(d) && (blade == null || string.CompareOrdinal(d.Id, blade.Id) < 0)) blade = d;
            if (blade == null) return "nothing in the catalogue has an edge";
            int slot = Give(s, def);
            if (slot < 0) return "could not give it to the player";
            if (!s.Player.Inventory.TryAdd(blade.Id, 1)) return "could not hold the blade";
            int b = -1;
            for (int i = 0; i < s.Player.Inventory.SlotCount && b < 0; i++)
                if (s.Player.Inventory.GetSlot(i).ItemId == blade.Id) b = i;
            s.Player.Inventory.Wear(b, blade.MaxDurability / 2);
            int dull = s.Player.Inventory.GetSlot(b).Durability, wear = s.Player.Inventory.GetSlot(slot).Durability;
            OpResult r = s.Sharpen(b);
            if (!r.Ok) return "sharpening refused: " + r.Message;
            if (s.Player.Inventory.GetSlot(b).Durability <= dull) return "the blade did not come back";
            if (def.HasDurability && s.Player.Inventory.Count(def.Id) == 1 && s.Player.Inventory.GetSlot(slot).Durability >= wear) return "the sharpener was not worn";
            return null;
        }

        /// <summary>Refills a spent light or fire starter with the refill item.</summary>
        private static string RefillWith(GameSession s, ItemDefinition refill, ItemDefinition target)
        {
            int slot = Give(s, target);
            if (slot < 0) return "could not give the " + target.Id;
            Inventory inv = s.Player.Inventory;
            ItemStack st = inv.GetSlot(slot);
            inv.SetSlotRaw(slot, st.WithState((st.State ?? ItemState.Default).WithSpent(1f)));
            inv.TryAdd(refill.Id, 1, -1, NewItems.StateOf(refill));
            OpResult r = s.Refill(slot);
            if (!r.Ok) return $"refilling the {target.Id} refused: " + r.Message;
            if (inv.Count(refill.Id) != 0 || LightRules.Spent(inv.GetSlot(slot)) != 0f) return $"the {target.Id} was not refilled";
            return null;
        }

        // ------------------------------------------------------------------ where items come from and where they go

        /// <summary>
        /// The ways each item can be come by in play: the loot tables of containers that world generation places
        /// (in the valley and the region), catalogue loot of those contexts, recipes, resource nodes, and what is
        /// left after eating or using something that can itself be had.
        /// </summary>
        private static Dictionary<string, List<string>> Sources(ContentDatabase db)
        {
            var src = new Dictionary<string, List<string>>(StringComparer.Ordinal);
            void Add(string item, string how)
            {
                if (string.IsNullOrEmpty(item)) return;
                if (!src.TryGetValue(item, out List<string> l)) src[item] = l = new List<string>();
                if (!l.Contains(how)) l.Add(how);
            }

            var tables = new SortedSet<string>(StringComparer.Ordinal);
            foreach (int version in new[] { 1, 2 })
            {
                WorldLayout layout = WorldGenerator.Generate(Seed, version);
                foreach (ContainerSeed c in layout.Containers) if (!string.IsNullOrEmpty(c.LootTable)) tables.Add(c.LootTable);
                foreach (FixtureSeed f in layout.Fixtures) if (!string.IsNullOrEmpty(f.LootTable)) tables.Add(f.LootTable);
            }
            CatalogLoot loot = CatalogLoot.Of(db);
            foreach (string t in tables)
            {
                if (db.LootTables.TryGetValue(t, out LootTable table))
                    foreach (LootEntry le in table.Entries) Add(le.ItemId, "table:" + t);
                foreach (string id in loot.ItemsIn(t)) Add(id, "loot:" + t);
            }
            foreach (ResourceNodeDefinition n in db.ResourceNodes.Values)
                foreach (ResourceYield y in n.Yields) Add(y.ItemId, "node:" + n.Id);

            // Then, until nothing new turns up: what recipes make from things that can be had (every input
            // obtainable), leftovers (an empty can after eating) and what things that can be had break down into.
            var recipes = new List<RecipeDefinition>(db.Recipes.Values);
            recipes.Sort((a, b) => string.CompareOrdinal(a.Id, b.Id));
            Dictionary<string, List<string>> providers = ToolProviders(db);
            bool grew = true;
            while (grew)
            {
                grew = false;
                foreach (RecipeDefinition r in recipes)
                {
                    if (!r.Inputs.TrueForAll(a => src.ContainsKey(a.ItemId)) || !ToolsObtainable(r, src, providers)) continue;
                    foreach (ItemAmount o in r.Outputs)
                    {
                        if (src.ContainsKey(o.ItemId) && src[o.ItemId].Contains("recipe:" + r.Id)) continue;
                        grew |= !src.ContainsKey(o.ItemId);
                        Add(o.ItemId, "recipe:" + r.Id);
                    }
                }
                foreach (ItemDefinition d in db.Items.All)
                {
                    if (!src.ContainsKey(d.Id)) continue;
                    foreach (string left in new[] { d.Food?.Returns, d.Consumable?.Returns })
                    {
                        if (string.IsNullOrEmpty(left) || src.ContainsKey(left)) continue;
                        Add(left, "left_by:" + d.Id);
                        grew = true;
                    }
                    if (d.Salvage == null) continue;
                    foreach (ItemAmount a in d.Salvage)
                    {
                        if (src.ContainsKey(a.ItemId)) continue;
                        Add(a.ItemId, "salvage:" + d.Id);
                        grew = true;
                    }
                }
                // Crops grown from seeds that can be had.
                foreach (BuildingDefinition b in db.Buildings.Values)
                {
                    if (b.Farm == null || !src.ContainsKey(b.Farm.SeedItem) || src.ContainsKey(b.Farm.CropItem)) continue;
                    Add(b.Farm.CropItem, "farm:" + b.Id);
                    grew = true;
                }
                foreach (ItemDefinition d in db.Items.All)
                {
                    if (d.Seed == null || !src.ContainsKey(d.Id) || src.ContainsKey(d.Seed.Crop)) continue;
                    Add(d.Seed.Crop, "grown:" + d.Id);
                    grew = true;
                }
            }
            return src;
        }

        /// <summary>The items that meet each tool requirement any recipe names.</summary>
        private static Dictionary<string, List<string>> ToolProviders(ContentDatabase db)
        {
            var map = new Dictionary<string, List<string>>(StringComparer.Ordinal);
            foreach (RecipeDefinition r in db.Recipes.Values)
            {
                if (!r.NeedsTools) continue;
                foreach (string req in r.Tools)
                {
                    if (map.ContainsKey(req)) continue;
                    var ids = new List<string>();
                    foreach (ItemDefinition d in db.Items.All)
                        if (ToolActions.Satisfies(d, req)) ids.Add(d.Id);
                    map[req] = ids;
                }
            }
            return map;
        }

        /// <summary>Whether each tool a recipe names is met by some item that can be obtained.</summary>
        private static bool ToolsObtainable(RecipeDefinition r, Dictionary<string, List<string>> src, Dictionary<string, List<string>> providers)
        {
            if (!r.NeedsTools) return true;
            foreach (string req in r.Tools)
                if (!providers.TryGetValue(req, out List<string> ids) || !ids.Exists(src.ContainsKey)) return false;
            return true;
        }

        /// <summary>Recipes whose inputs and tools can all be obtained in play (<see cref="Sources"/>), the rest listed.</summary>
        internal static List<string> UnreachableRecipes(ContentDatabase db)
        {
            Dictionary<string, List<string>> src = Sources(db);
            Dictionary<string, List<string>> providers = ToolProviders(db);
            var missing = new List<string>();
            foreach (RecipeDefinition r in db.Recipes.Values)
            {
                if (!ToolsObtainable(r, src, providers)) missing.Add(r.Id + " (needs a tool: " + string.Join(", ", r.Tools) + ")");
                var lacking = r.Inputs.FindAll(a => !src.ContainsKey(a.ItemId)).ConvertAll(a => a.ItemId);
                if (lacking.Count > 0) missing.Add(r.Id + " (needs " + string.Join(", ", lacking) + ")");
            }
            missing.Sort(StringComparer.Ordinal);
            return missing;
        }

        /// <summary>The catalogue's buildings (<c>BuildingDefinition.Pack</c>) whose cost or seed holds something that cannot be obtained.</summary>
        internal static List<string> UnbuildableCatalogueBuildings(ContentDatabase db)
        {
            Dictionary<string, List<string>> src = Sources(db);
            var missing = new List<string>();
            foreach (BuildingDefinition b in db.Buildings.Values)
            {
                if (string.IsNullOrEmpty(b.Pack)) continue;
                var lacking = b.Cost.FindAll(a => !src.ContainsKey(a.ItemId)).ConvertAll(a => a.ItemId);
                if (b.Farm != null && !src.ContainsKey(b.Farm.SeedItem)) lacking.Add(b.Farm.SeedItem);
                if (lacking.Count > 0) missing.Add(b.Id + " (needs " + string.Join(", ", lacking) + ")");
            }
            missing.Sort(StringComparer.Ordinal);
            return missing;
        }

        /// <summary>
        /// A wall on a foundation, away from the rest, to put every finish on and to finish with every brush and trowel:
        /// the wall is stripped before each.
        /// </summary>
        private sealed class FinishCorner
        {
            /// <summary>The tool actions that put a finish on a wall.</summary>
            public static readonly string[] Actions = { "paint", "plaster" };

            private readonly GameSession _s;
            private readonly ContentDatabase _db;
            private readonly Structure _wall;

            public FinishCorner(GameSession s, ContentDatabase db, Vec3 at)
            {
                _s = s;
                _db = db;
                TestSupport.Build(s.World, "foundation", at);
                BuildingDefinition f = db.Building("foundation");
                _wall = TestSupport.Build(s.World, "wall", new Vec3(at.X, at.Y + f.SizeY, at.Z + f.SizeX * 0.5f));
            }

            /// <summary>Puts <paramref name="def"/>'s finish on the wall, with a tool and paste from the shelf if it needs them.</summary>
            public string FinishWith(ItemDefinition def)
            {
                WallFinishStats f = def.WallFinish;
                Inventory bag = _s.Player.Inventory;
                bag.ClearAll();
                if (!string.IsNullOrEmpty(f.Tool))
                {
                    ItemDefinition tool = FirstTool(f.Tool);
                    if (tool == null) return "no tool can " + f.Tool;
                    bag.TryAdd(tool.Id, 1);
                }
                if (!string.IsNullOrEmpty(f.With) && !bag.TryAdd(ToolActions.Alternatives(f.With)[0], 1)) return "could not hold " + f.With;
                return Apply(def, f);
            }

            /// <summary>Finishes the wall with <paramref name="tool"/> doing <paramref name="action"/>, and checks it wore.</summary>
            public string FinishUsing(ItemDefinition tool, string action)
            {
                ItemDefinition material = null;
                foreach (ItemDefinition d in _db.Items.All)
                    if (WallFinishRules.IsFinish(d) && d.WallFinish.Tool == action && (material == null || string.CompareOrdinal(d.Id, material.Id) < 0)) material = d;
                if (material == null) return "nothing is put on a wall with " + action;
                Inventory bag = _s.Player.Inventory;
                bag.ClearAll();
                if (!bag.TryAdd(tool.Id, 1)) return "could not hold the tool";
                if (!string.IsNullOrEmpty(material.WallFinish.With) && !bag.TryAdd(ToolActions.Alternatives(material.WallFinish.With)[0], 1)) return "could not hold the paste";
                int slot = SlotHolding(bag, tool.Id);
                int before = bag.GetSlot(slot).Durability;
                string err = Apply(material, material.WallFinish);
                if (err != null) return err;
                slot = SlotHolding(bag, tool.Id);
                if (slot >= 0 && tool.MaxDurability > 0 && bag.GetSlot(slot).Durability >= before) return "the tool did not wear";
                return null;
            }

            private string Apply(ItemDefinition def, WallFinishStats f)
            {
                Vec3 was = _s.Player.Position;
                try
                {
                    return ApplyHere(def, f);
                }
                finally
                {
                    _s.Player.Position = was;
                }
            }

            private string ApplyHere(ItemDefinition def, WallFinishStats f)
            {
                Inventory bag = _s.Player.Inventory;
                _wall.Finish = "";
                _wall.Health = _db.Building(_wall.DefId).MaxHealth * 0.5f;
                if (!bag.TryAdd(def.Id, 1, -1, NewItems.StateOf(def))) return "could not hold it";
                // A metre inside the room, in front of the wall.
                _s.Player.Position = new Vec3(_wall.Position.X, _wall.Position.Y, _wall.Position.Z - 1f);
                _s.Player.NextActionTime = 0;
                OpResult r = _s.FinishWall(_wall.Id, SlotHolding(bag, def.Id));
                if (!r.Ok) return "finishing was refused: " + r.Message;
                if (_wall.Finish != f.Finish) return $"the wall shows '{_wall.Finish}', not '{f.Finish}'";
                if (bag.Count(def.Id) != 0) return "it was not used up";
                if (!string.IsNullOrEmpty(f.With) && bag.Count(ToolActions.Alternatives(f.With)[0]) != 0) return "the paste was not used up";
                if (!string.IsNullOrEmpty(f.Leaves) && bag.Count(f.Leaves) != 1) return "nothing was left of it";
                if (f.Mends && _wall.Health < _db.Building(_wall.DefId).MaxHealth) return "the cracks were not filled";
                bag.ClearAll();
                return null;
            }

            private ItemDefinition FirstTool(string action)
            {
                ItemDefinition best = null;
                foreach (ItemDefinition d in _db.Items.All)
                    if (d.Tool != null && d.Tool.Can(action) && (best == null || string.CompareOrdinal(d.Id, best.Id) < 0)) best = d;
                return best;
            }
        }

        /// <summary>What each item is used for besides its own capabilities: recipe inputs and building costs.</summary>
        private static Dictionary<string, List<string>> UsedBy(ContentDatabase db)
        {
            var used = new Dictionary<string, List<string>>(StringComparer.Ordinal);
            void Add(string item, string how)
            {
                if (!used.TryGetValue(item, out List<string> l)) used[item] = l = new List<string>();
                if (!l.Contains(how)) l.Add(how);
            }
            foreach (RecipeDefinition r in db.Recipes.Values)
                foreach (ItemAmount i in r.Inputs) Add(i.ItemId, "recipe:" + r.Id);
            foreach (BuildingDefinition b in db.Buildings.Values)
                foreach (ItemAmount i in b.Cost) Add(i.ItemId, "build:" + b.Id);
            return used;
        }

        /// <summary>
        /// One vehicle of each kind beside a fuelled generator: every vehicle part is fitted to a vehicle it suits (made to
        /// need it first), every jack lifts one for a wheel, every foot pump pumps its tyres and the charger charges its battery.
        /// </summary>
        private sealed class VehicleBay
        {
            /// <summary>The tool actions proven at a vehicle.</summary>
            public static readonly string[] Actions = { "lift", VehicleFitRules.InflateAction };

            private readonly GameSession _s;
            private readonly ContentDatabase _db;
            private readonly List<VehicleState> _vehicles = new List<VehicleState>();

            public VehicleBay(GameSession s, ContentDatabase db, Vec3 at)
            {
                _s = s;
                _db = db;
                var defs = new List<VehicleDefinition>(db.Vehicles.Values);
                defs.Sort((a, b) => string.CompareOrdinal(a.Id, b.Id));
                for (int i = 0; i < defs.Count; i++)
                {
                    VehicleState v = VehicleService.Create(s.World, db, defs[i], at + new Vec3(i * 7f, 0f, 0f), 0f);
                    s.World.AddVehicle(v);
                    _vehicles.Add(v);
                }
                Structure gen = TestSupport.Build(s.World, "generator", at + new Vec3(0f, 0f, -5f));
                gen.Generator.Fuel.TryAdd("fuel_can", 3);
            }

            /// <summary>Fits <paramref name="part"/> to the first vehicle it suits, with the first tool for each of its requirements.</summary>
            public string FitIt(ItemDefinition part)
            {
                VehicleFitStats f = part.VehicleFit;
                VehicleState v = Suited(f);
                if (v == null) return "no vehicle takes it";
                Inventory bag = _s.Player.Inventory;
                bag.ClearAll();
                foreach (string req in f.Tools ?? Array.Empty<string>())
                {
                    ItemDefinition tool = FirstTool(req);
                    if (tool == null) return "no tool can " + req;
                    if (bag.Count(tool.Id) == 0 && !bag.TryAdd(tool.Id, 1)) return "could not hold " + tool.Id;
                }
                return Fit(v, part, f);
            }

            /// <summary>Changes a wheel with <paramref name="jack"/> and the first wrench, and checks the jack wore.</summary>
            public string LiftWith(ItemDefinition jack)
            {
                ItemDefinition wheel = null;
                foreach (ItemDefinition d in _db.Items.All)
                    if (VehicleFitRules.IsPart(d) && d.VehicleFit.Slot == "tyre" && (wheel == null || string.CompareOrdinal(d.Id, wheel.Id) < 0)) wheel = d;
                if (wheel == null) return "there is no wheel to change";
                Inventory bag = _s.Player.Inventory;
                bag.ClearAll();
                if (!bag.TryAdd(jack.Id, 1)) return "could not hold the jack";
                foreach (string req in wheel.VehicleFit.Tools)
                {
                    if (ToolActions.Satisfies(jack, req)) continue;
                    ItemDefinition tool = FirstTool(req);
                    if (tool == null || !bag.TryAdd(tool.Id, 1)) return "no tool can " + req;
                }
                if (!ToolActions.Satisfies(jack, "lift")) return "it does not lift";
                int before = bag.GetSlot(SlotHolding(bag, jack.Id)).Durability;
                string err = Fit(Suited(wheel.VehicleFit), wheel, wheel.VehicleFit);
                if (err != null) return err;
                int slot = SlotHolding(bag, jack.Id);
                if (slot >= 0 && jack.MaxDurability > 0 && bag.GetSlot(slot).Durability >= before) return "the jack did not wear";
                return null;
            }

            /// <summary>Pumps soft tyres with <paramref name="pump"/>.</summary>
            public string PumpWith(ItemDefinition pump)
            {
                VehicleState v = _vehicles[0];
                Inventory bag = _s.Player.Inventory;
                bag.ClearAll();
                if (!bag.TryAdd(pump.Id, 1)) return "could not hold the pump";
                Ready(v);
                v.Tyres = 30f;
                OpResult r = _s.Vehicles.PumpTyres(v.Id);
                if (!r.Ok) return "pumping was refused: " + r.Message;
                if (v.Tyres <= 30f) return "the tyres did not come up";
                bag.ClearAll();
                return null;
            }

            /// <summary>Swaps the car battery <paramref name="battery"/> into a car under its open hood; the old one comes out.</summary>
            public string SwapIn(ItemDefinition battery)
            {
                VehicleState v = null;
                foreach (VehicleState c in _vehicles)
                    if (v == null && _db.Vehicle(c.DefId).HasHood) v = c;
                if (v == null) return "no vehicle has a hood";
                Inventory bag = _s.Player.Inventory;
                bag.ClearAll();
                if (!bag.TryAdd(battery.Id, 1)) return "could not hold it";
                Ready(v);
                v.Battery = 10f;
                v.HoodOpen = true;
                OpResult r = _s.Vehicles.Repair(v.Id, VehicleComponent.Battery);
                if (!r.Ok) return "the swap was refused: " + r.Message;
                if (v.Battery < 99f) return "the car did not take the battery's charge";
                int old = SlotHolding(bag, battery.Id);
                if (old < 0 || RadioRules.Charge(bag.GetSlot(old)) > 10.5f) return "the old battery did not come out with its charge";
                bag.ClearAll();
                v.HoodOpen = false;
                return null;
            }

            /// <summary>Siphons a car's tank into a jerrycan with <paramref name="hose"/>, and checks nothing flows without it.</summary>
            public string SiphonWith(ItemDefinition hose)
            {
                VehicleState v = _vehicles[0];
                Inventory bag = _s.Player.Inventory;
                bag.ClearAll();
                Ready(v);
                v.Fuel = 10f;
                _s.Player.Position = VehicleRules.FillerPosition(v, _db.Vehicle(v.DefId));
                if (!bag.TryAdd(FuelRules.JerrycanEmpty, 1)) return "could not hold a jerrycan";
                int can = SlotHolding(bag, FuelRules.JerrycanEmpty);
                if (_s.Fuel.Problem(FuelEnd.Vehicle(v.Id), FuelEnd.Can(can)).Length == 0) return "a tank could be siphoned without a hose";
                if (!bag.TryAdd(hose.Id, 1, -1, NewItems.StateOf(hose))) return "could not hold it";
                string problem = _s.Fuel.Problem(FuelEnd.Vehicle(v.Id), FuelEnd.Can(can));
                if (problem.Length > 0) return "siphoning was refused: " + problem;
                if (!_s.Fuel.Start(FuelEnd.Vehicle(v.Id), FuelEnd.Can(can)).Ok) return "siphoning would not start";
                TestSupport.Run(_s, 3.0, 0.25);
                _s.Fuel.Stop();
                if (v.Fuel >= 10f || FuelRules.CanLitres(bag.GetSlot(can)) <= 0f) return "no fuel came out of the tank";
                bag.ClearAll();
                return null;
            }

            /// <summary>Clips <paramref name="charger"/> to a flat-ish battery by the generator, lets it charge a little, and unclips it.</summary>
            /// <summary>
            /// Fills an empty jerrycan at the world's first fuel pump and pours it into a car's empty tank: a can carries fuel
            /// from a pump to a car parked out of its hose's reach.
            /// </summary>
            public string FillAndPour()
            {
                ResourceNodeState pump = null;
                foreach (ResourceNodeState n in _s.World.ResourceNodes.Values)
                    if (pump == null && n.DefId == FuelRules.PumpNode) pump = n;
                if (pump == null) return "the world has no fuel pump";
                Inventory bag = _s.Player.Inventory;
                Vec3 was = _s.Player.Position;
                bag.ClearAll();
                try
                {
                    if (!bag.TryAdd(FuelRules.JerrycanEmpty, 1)) return "could not hold an empty jerrycan";
                    int can = SlotHolding(bag, FuelRules.JerrycanEmpty);
                    _s.Player.Position = pump.Position + new Vec3(1f, 0f, 0f);
                    OpResult fill = _s.Fuel.Start(FuelEnd.Pump(pump.Id), FuelEnd.Can(can));
                    if (!fill.Ok) return "it could not be filled at a pump: " + fill.Message;
                    TestSupport.Run(_s, 4.0, 0.25);
                    _s.Fuel.Stop();
                    ItemStack filled = bag.GetSlot(can);
                    if (filled.ItemId != FuelRules.Jerrycan || FuelRules.CanLitres(filled) <= 0f) return "the can took no fuel at the pump";

                    VehicleState v = _vehicles[0];
                    Ready(v);
                    v.Fuel = 0f;
                    _s.Player.Position = VehicleRules.FillerPosition(v, _db.Vehicle(v.DefId));
                    OpResult pour = _s.Fuel.Start(FuelEnd.Can(can), FuelEnd.Vehicle(v.Id));
                    if (!pour.Ok) return "it would not pour into a tank: " + pour.Message;
                    if (_s.Fuel.ThroughFunnel) return "it poured through a funnel nobody carried";
                    TestSupport.Run(_s, 2.0, 0.25);
                    _s.Fuel.Stop();
                    if (v.Fuel <= 0f) return "no fuel went into the tank";
                    return null;
                }
                finally
                {
                    _s.Fuel.Stop();
                    _s.Player.Position = was;
                    bag.ClearAll();
                }
            }

            /// <summary>
            /// Pours a full jerrycan into a tank for two seconds without <paramref name="funnel"/> and two with it carried, and
            /// checks it ran faster through the funnel.
            /// </summary>
            public string PourWith(ItemDefinition funnel)
            {
                VehicleState v = _vehicles[0];
                Inventory bag = _s.Player.Inventory;
                bag.ClearAll();
                Ready(v);
                _s.Player.Position = VehicleRules.FillerPosition(v, _db.Vehicle(v.DefId));
                if (!bag.TryAdd(FuelRules.Jerrycan, 1, FuelRules.CanCapacityDl(bag.Catalog))) return "could not hold a full jerrycan";
                int can = SlotHolding(bag, FuelRules.Jerrycan);
                float[] poured = new float[2];
                for (int pass = 0; pass < 2; pass++)
                {
                    if (pass == 1 && !bag.TryAdd(funnel.Id, 1, -1, NewItems.StateOf(funnel))) return "could not hold it";
                    v.Fuel = 0f;
                    OpResult r = _s.Fuel.Start(FuelEnd.Can(can), FuelEnd.Vehicle(v.Id));
                    if (!r.Ok) return "a can would not pour: " + r.Message;
                    if (_s.Fuel.ThroughFunnel != (pass == 1)) return pass == 1 ? "the pour did not go through it" : "a can poured through a funnel nobody carried";
                    TestSupport.Run(_s, 2.0, 0.25);
                    _s.Fuel.Stop();
                    poured[pass] = v.Fuel;
                }
                bag.ClearAll();
                v.Fuel = 0f;
                if (poured[0] <= 0f || poured[1] < poured[0] * 1.6f)
                    return $"through it {poured[1]:0.0} L poured in two seconds, against {poured[0]:0.0} L without it";
                return null;
            }

            public string ChargeWith(ItemDefinition charger)
            {
                VehicleState v = _vehicles[0];
                Inventory bag = _s.Player.Inventory;
                bag.ClearAll();
                if (!bag.TryAdd(charger.Id, 1)) return "could not hold the charger";
                Ready(v);
                v.Battery = 40f;
                v.HoodOpen = true;
                // The network must have been balanced once to know it has power.
                TestSupport.Run(_s, 1.0, 0.25);
                OpResult r = _s.Vehicles.ClipCharger(v.Id);
                if (!r.Ok) return "clipping on was refused: " + r.Message;
                TestSupport.Run(_s, 3.0, 0.25);
                if (v.Battery <= 40f) return "the battery did not charge";
                OpResult off = _s.Vehicles.UnclipCharger(v.Id);
                if (!off.Ok || bag.Count(charger.Id) != 1) return "the charger did not come back: " + off.Message;
                bag.ClearAll();
                return null;
            }

            private VehicleState Suited(VehicleFitStats f)
            {
                foreach (VehicleState v in _vehicles)
                    if (VehicleFitRules.Suits(_db.Vehicle(v.DefId), f).Length == 0) return v;
                return null;
            }

            /// <summary>Puts the vehicle back as found and stands the survivor beside it.</summary>
            /// <summary>
            /// Hitches the sedan behind the pickup with <paramref name="chain"/> (refused without it), drives the pickup 12 m and
            /// checks the sedan followed on a taut chain, then unhitches it and gets the chain back, worn.
            /// </summary>
            public string TowWith(ItemDefinition chain)
            {
                VehicleState tower = _vehicles.Find(x => x.DefId == "pickup") ?? _vehicles[0];
                VehicleState towed = _vehicles.Find(x => x.DefId == "sedan") ?? _vehicles[_vehicles.Count - 1];
                VehicleDefinition td = _db.Vehicle(tower.DefId), dd = _db.Vehicle(towed.DefId);
                Vec3 towerWas = tower.Position, towedWas = towed.Position;
                float towerYaw = tower.Yaw, towedYaw = towed.Yaw;
                Inventory bag = _s.Player.Inventory;
                bag.ClearAll();
                try
                {
                    Ready(tower);
                    Ready(towed);
                    tower.Yaw = towed.Yaw = 0f;
                    towed.Position = tower.Position - new Vec3(0f, 0f, td.SizeZ * 0.5f + 2f + dd.SizeZ * 0.5f);
                    _s.Player.Position = towed.Position + new Vec3(1.8f, 0f, 0f);
                    if (_s.Vehicles.Hitch(towed.Id).Code != "no_chain") return "a car was hitched with no chain";
                    if (!bag.TryAdd(chain.Id, 1)) return "could not hold it";
                    OpResult r = _s.Vehicles.Hitch(towed.Id);
                    if (!r.Ok) return "it would not hitch: " + r.Message;
                    if (bag.Count(chain.Id) != 0) return "the chain stayed in the backpack";
                    Vec3 from = towed.Position;
                    for (int i = 0; i < 24; i++)
                        _s.Vehicles.ReportDriving(tower.Id, tower.Position + new Vec3(0f, 0f, 0.5f), 0f, 0.5f, 0.5f, 0.05, 6f);
                    float gap = TowRules.Gap(towed, dd, tower, td), pulled = Vec3.DistanceXZ(from, towed.Position);
                    if (Math.Abs(gap - TowRules.ChainLength) > 0.01f || pulled < 10f) return $"the towed car came {pulled:0.0} m of 11 behind 12 m of driving, its chain {gap:0.0} m";
                    _s.Player.Position = towed.Position + new Vec3(1.8f, 0f, 0f);
                    r = _s.Vehicles.Unhitch(towed.Id);
                    if (!r.Ok) return "unhitching was refused: " + r.Message;
                    int back = SlotHolding(bag, chain.Id);
                    if (back < 0) return "the chain did not come back";
                    if (chain.HasDurability && bag.GetSlot(back).Durability >= chain.MaxDurability) return "the chain did not wear";
                    return null;
                }
                finally
                {
                    if (towed.TowedBy.IsValid) TowRules.Unhitch(towed, tower, bag);
                    tower.Position = towerWas;
                    towed.Position = towedWas;
                    tower.Yaw = towerYaw;
                    towed.Yaw = towedYaw;
                    bag.ClearAll();
                }
            }

            private void Ready(VehicleState v)
            {
                v.EngineOn = false;
                v.LightbarOn = false;
                v.Locked = false;
                v.Charger = "";
                v.ChargingFrom = EntityId.None;
                _s.Power.Unplug(v.Id);
                v.Fitted.Clear();
                v.Storage.ClearAll();
                v.Glovebox?.ClearAll();
                VehicleFitRules.ApplyCapacities(v, _db.Vehicle(v.DefId), _db.Items);
                _s.Player.VehicleId = EntityId.None;
                _s.Player.Position = v.Position + new Vec3(_db.Vehicle(v.DefId).SizeX * 0.5f + 1f, 0f, 0f);
                _s.Player.NextActionTime = 0;
            }

            /// <summary>Makes the vehicle need the part, fits it, and checks what it changed.</summary>
            private string Fit(VehicleState v, ItemDefinition part, VehicleFitStats f)
            {
                VehicleDefinition def = _db.Vehicle(v.DefId);
                Ready(v);
                v.Tyres = 10f;
                v.Body = 40f;
                v.WindowBroken = f.Mends;
                v.Fuel = 0f;
                Inventory bag = _s.Player.Inventory;
                if (!bag.TryAdd(part.Id, 1, -1, NewItems.StateOf(part))) return "could not hold it";
                OpResult r = _s.Vehicles.FitPart(v.Id, SlotHolding(bag, part.Id));
                if (!r.Ok) return "fitting was refused: " + r.Message;
                if (bag.Count(part.Id) != 0) return "the part did not go on";
                if (f.Tyres > 0f && v.Tyres <= 10f) return "the tyres did not change";
                if (f.Body > 0f && v.Body <= 40f) return "the body did not change";
                if (f.Mends && v.WindowBroken) return "the window was not mended";
                if (VehicleFitRules.Remembered(f.Slot))
                {
                    if (!v.Fitted.TryGetValue(f.Slot, out string fitted) || fitted != part.Id) return "the vehicle does not remember it";
                    float factor = f.Factor > 0f ? f.Factor : 1f;
                    if (f.Slot == VehicleFitRules.Tank && Math.Abs(VehicleFitRules.FuelCapacity(v, def, _db.Items) - def.FuelCapacity * factor) > 1e-3f) return "the tank did not change";
                    if (f.Slot == VehicleFitRules.Trunk && Math.Abs(v.Storage.MaxWeight - def.StorageMaxWeight * factor) > 1e-3f) return "the cargo did not change";
                    if (f.Slot == VehicleFitRules.GloveboxSlot && Math.Abs(v.Glovebox.MaxWeight - def.GloveboxMaxWeight * factor) > 1e-3f) return "the glovebox did not change";
                    if (f.Slot == VehicleFitRules.Ornament && !v.Claimed) return "the ornament did not claim it";
                    if (f.Slot == VehicleFitRules.Lightbar && !_s.Vehicles.SetLightbar(v.Id, true).Ok) return "the light bar would not switch on";
                }
                Ready(v);
                bag.ClearAll();
                return null;
            }

            private ItemDefinition FirstTool(string requirement)
            {
                ItemDefinition best = null;
                foreach (ItemDefinition d in _db.Items.All)
                    if (ToolActions.Satisfies(d, requirement) && (best == null || string.CompareOrdinal(d.Id, best.Id) < 0)) best = d;
                return best;
            }
        }

        /// <summary>
        /// First aid on the survivor: for every supply and instrument, a wound it treats is made (glass for tweezers, a
        /// dirty dressing for scissors, a showing infection for a scalpel, a broken hand or leg for a splint), the item
        /// treats it through the game's command, and what it changed is checked. The wounds are cleared after each.
        /// </summary>
        private sealed class Clinic
        {
            /// <summary>The instrument actions proven here.</summary>
            public static readonly string[] Actions = WoundRules.InstrumentActs;

            private readonly GameSession _s;
            private readonly ContentDatabase _db;

            public Clinic(GameSession s, ContentDatabase db)
            {
                _s = s;
                _db = db;
            }

            /// <summary>Treats a wound made for it with the supply <paramref name="def"/> (a dressing, disinfectant, antibiotic, needle or splint).</summary>
            public string TreatWith(ItemDefinition def) => Treat(def, def.FirstAid.Act);

            /// <summary>Treats a wound made for it with the instrument <paramref name="def"/> by <paramref name="act"/>.</summary>
            public string Use(ItemDefinition def, string act) => Treat(def, act);

            /// <summary>Treats, then leaves the survivor unhurt with an empty backpack whatever happened (other checks follow).</summary>
            private string Treat(ItemDefinition def, string act)
            {
                SurvivalState v = _s.Player.Vitals;
                string err = TreatOnce(def, act);
                v.Wounds.Clear();
                v.Sickness = 0f;
                v.Health = v.MaxHealth;
                _s.Player.Inventory.ClearAll();
                return err;
            }

            private string TreatOnce(ItemDefinition def, string act)
            {
                SurvivalState v = _s.Player.Vitals;
                Inventory bag = _s.Player.Inventory;
                bag.ClearAll();
                v.Wounds.Clear();
                v.Health = v.MaxHealth;
                v.Sickness = 0f;
                if (!bag.TryAdd(def.Id, 1, -1, NewItems.StateOf(def))) return "could not hold it";
                Wound w = Make(act, def.FirstAid);
                // Stitching takes a needle and something to hold it with.
                if (act == WoundRules.Stitch && !Hold(WoundRules.Suture)) return "no tool can suture";
                if (act == WoundRules.Suture && !HoldNeedle()) return "there is no suture needle";
                int slot = SlotHolding(bag, def.Id);
                int wearBefore = def.HasDurability ? bag.GetSlot(slot).Durability : 0;
                OpResult r = _s.TreatWound(0, slot);
                if (!r.Ok) return "treating was refused: " + r.Message;
                string err = Changed(w, act);
                if (err != null) return err;
                if (def.FirstAid != null && bag.Count(def.Id) != 0) return "the supply was not used";
                if (def.FirstAid == null && def.HasDurability)
                {
                    int now = SlotHolding(bag, def.Id);
                    if (now >= 0 && bag.GetSlot(now).Durability >= wearBefore) return "the instrument did not wear";
                }
                return null;
            }

            /// <summary>A wound <paramref name="act"/> treats, in the state it needs.</summary>
            private Wound Make(string act, FirstAidStats supply)
            {
                SurvivalState v = _s.Player.Vitals;
                switch (act)
                {
                    case WoundRules.Dress:
                        return WoundRules.Inflict(v, WoundKind.Cut, "left forearm");
                    case WoundRules.Disinfect:
                    {
                        Wound w = WoundRules.Inflict(v, WoundKind.Cut, "left forearm");
                        w.Infection = 5f;
                        return w;
                    }
                    case WoundRules.Antibiotic:
                    case WoundRules.Lance:
                    {
                        Wound w = WoundRules.Inflict(v, WoundKind.Cut, "left calf");
                        w.Bleeding = false;
                        w.Infection = 50f;
                        return w;
                    }
                    case WoundRules.Stitch:
                    case WoundRules.Suture:
                        return WoundRules.Inflict(v, WoundKind.Deep, "right forearm");
                    case WoundRules.Splint:
                        return WoundRules.Inflict(v, WoundKind.Fracture, supply != null && supply.Fits == "hand" ? "right hand" : "left leg");
                    case WoundRules.Extract:
                        return WoundRules.Inflict(v, WoundKind.Shard, "right hand");
                    case WoundRules.CutDressing:
                    {
                        Wound w = WoundRules.Inflict(v, WoundKind.Cut, "left shoulder");
                        w.Bleeding = false;
                        w.Dressed = true;
                        w.DressingHours = WoundRules.DressingLifeHours + 1f;
                        return w;
                    }
                    default:
                    {
                        Wound w = WoundRules.Inflict(v, WoundKind.Cut, "left forearm");
                        w.Infection = 8f;
                        return w;
                    }
                }
            }

            private static string Changed(Wound w, string act)
            {
                switch (act)
                {
                    case WoundRules.Dress: return w.Dressed && !w.Bleeding ? null : "the wound was not dressed";
                    case WoundRules.Disinfect: return w.CleanHours > 0f && w.Infection < 5f ? null : "the wound was not cleaned";
                    case WoundRules.Antibiotic: return w.Infection < 50f ? null : "the infection did not ease";
                    case WoundRules.Lance: return w.Infection < 50f && w.Bleeding ? null : "the infection was not drained";
                    case WoundRules.Stitch:
                    case WoundRules.Suture: return w.Stitched && !w.Bleeding ? null : "the wound was not stitched";
                    case WoundRules.Splint: return w.Splinted ? null : "the bone was not splinted";
                    case WoundRules.Extract: return !w.Embedded ? null : "the glass did not come out";
                    case WoundRules.Examine: return w.ExaminedHours > 0f ? null : "the wound was not examined";
                    case WoundRules.CutDressing: return !w.Dressed ? null : "the dressing did not come off";
                    default: return "unknown act " + act;
                }
            }

            private bool Hold(string requirement)
            {
                ItemDefinition best = null;
                foreach (ItemDefinition d in _db.Items.All)
                    if (ToolActions.Satisfies(d, requirement) && (best == null || string.CompareOrdinal(d.Id, best.Id) < 0)) best = d;
                return best != null && _s.Player.Inventory.TryAdd(best.Id, 1, -1, NewItems.StateOf(best));
            }

            private bool HoldNeedle()
            {
                foreach (ItemDefinition d in _db.Items.All)
                    if (d.FirstAid != null && d.FirstAid.Act == WoundRules.Stitch)
                        return _s.Player.Inventory.TryAdd(d.Id, 1, -1, NewItems.StateOf(d));
                return false;
            }
        }

        /// <summary>
        /// Locks, away from the other fixtures: every padlock goes on a crate, is locked, opened with its key or code and
        /// taken off; every key opens a door labelled for it; every key blank is cut into a copy with a file; every card
        /// slips a door's latch (tried until it gives, a fresh card when one bends); bolt cutters cut a padlock off. The
        /// survivor goes back where they stood, with an empty backpack, after each.
        /// </summary>
        private sealed class Locksmith
        {
            private readonly GameSession _s;
            private readonly ContentDatabase _db;
            private readonly Vec3 _at;
            private readonly Structure _crate, _door;

            /// <summary>The keys keyed padlocks gave as they were fitted.</summary>
            public readonly HashSet<string> KeysGiven = new HashSet<string>(StringComparer.Ordinal);

            public Locksmith(GameSession s, ContentDatabase db)
            {
                _s = s;
                _db = db;
                _at = s.Player.Position + new Vec3(-30f, 0f, 24f);
                _crate = TestSupport.Build(s.World, "storage_crate", _at + new Vec3(1.4f, 0f, 0f));
                _door = TestSupport.Build(s.World, "door_interior", _at + new Vec3(0f, 0f, 1.3f));
                _door.PlayerBuilt = false;
            }

            /// <summary>Puts a padlock, a key, a key blank or a card to its use.</summary>
            public string Use(ItemDefinition def) => Away(() =>
                LockRules.IsPadlock(def) ? Padlock(def) : LockRules.IsBlank(def) ? Copy(def) : LockRules.IsKey(def) ? Open(def) : Slip(def));

            /// <summary>Cuts a padlock off the crate with <paramref name="cutters"/>, and checks they wore.</summary>
            public string CutWith(ItemDefinition cutters) => Away(() =>
            {
                Inventory bag = _s.Player.Inventory;
                string padlock = FirstPadlock();
                if (padlock == null) return "there is no padlock to cut";
                if (!bag.TryAdd(padlock, 1)) return "could not hold the padlock";
                Rest();
                OpResult r = _s.FitPadlock(_crate.Id, Slot(bag, padlock));
                if (!r.Ok) return "the padlock did not go on: " + r.Message;
                bag.ClearAll();
                if (!bag.TryAdd(cutters.Id, 1, -1, NewItems.StateOf(cutters))) return "could not hold the cutters";
                int slot = Slot(bag, cutters.Id);
                int before = bag.GetSlot(slot).Durability;
                Rest();
                r = _s.BreakPadlock(_crate.Id, slot);
                if (!r.Ok) return "cutting was refused: " + r.Message;
                if (LockRules.Padlocked(_crate) || _crate.StorageLocked) return "the padlock is still on";
                if (cutters.HasDurability && (Slot(bag, cutters.Id) < 0 ? 0 : bag.GetSlot(Slot(bag, cutters.Id)).Durability) >= before) return "the cutters did not wear";
                return null;
            });

            private string Padlock(ItemDefinition def)
            {
                Inventory bag = _s.Player.Inventory;
                if (!bag.TryAdd(def.Id, 1)) return "could not hold it";
                Rest();
                OpResult r = _s.FitPadlock(_crate.Id, Slot(bag, def.Id));
                if (!r.Ok) return "fitting was refused: " + r.Message;
                if (_crate.Padlock != def.Id || !_crate.StorageLocked) return "the crate is not padlocked";
                bool keyed = def.Padlock.Kind == LockRules.Keyed;
                if (keyed != LockRules.HasKey(bag, _db.Items, _crate.LockId)) return keyed ? "its key did not come with it" : "a combination came with a key";
                for (int i = 0; keyed && i < bag.SlotCount; i++)
                    if (bag.GetSlot(i).ItemId is string k && _db.Items.TryGet(k, out ItemDefinition kd) && kd.Key != null) KeysGiven.Add(k);
                if (keyed == LockRules.ColonistsMayUse(_crate)) return keyed ? "the settlement can still use the crate" : "the settlement does not know the code";
                if (!_s.CanAccess(_crate.Storage.Id, out string why)) return "its owner could not open it: " + why;
                Rest();
                if (!_s.SetPadlock(_crate.Id, false).Ok || _crate.StorageLocked) return "it would not unlock";
                Rest();
                r = _s.TakeOffPadlock(_crate.Id);
                if (!r.Ok) return "it would not come off: " + r.Message;
                if (bag.Count(def.Id) != 1 || LockRules.Padlocked(_crate)) return "the padlock did not come back";
                return null;
            }

            private string Open(ItemDefinition key)
            {
                Inventory bag = _s.Player.Inventory;
                if (!bag.TryAddStack(new ItemStack(key.Id, 1, 0, "sweep lock"))) return "could not hold it";
                _door.LockId = "sweep lock";
                _door.DoorOpen = false;
                _door.DoorLocked = true;
                OpResult r = DoorRules.Toggle(_door, _db.Building(_door.DefId), bag);
                if (!r.Ok || _door.DoorLocked || !_door.DoorOpen) return "it did not open the door labelled for it: " + r.Message;
                return null;
            }

            private string Copy(ItemDefinition blank)
            {
                Inventory bag = _s.Player.Inventory;
                ItemDefinition file = null;
                foreach (ItemDefinition d in _db.Items.All)
                    if (ToolActions.Satisfies(d, LockRules.CopyAction) && (file == null || string.CompareOrdinal(d.Id, file.Id) < 0)) file = d;
                if (file == null) return "no tool can file";
                if (!bag.TryAdd(blank.Id, 1) || !bag.TryAdd(file.Id, 1, -1, NewItems.StateOf(file))) return "could not hold the blank and a file";
                if (!bag.TryAddStack(new ItemStack(DoorRules.KeyItem, 1, 0, "sweep lock"))) return "could not hold a key";
                Rest();
                OpResult r = _s.CopyKey(Slot(bag, DoorRules.KeyItem));
                if (!r.Ok) return "copying was refused: " + r.Message;
                int keys = 0;
                for (int i = 0; i < bag.SlotCount; i++)
                    if (bag.GetSlot(i).Tag == "sweep lock") keys += bag.GetSlot(i).Quantity;
                if (keys != 2 || bag.Count(blank.Id) != 0) return "no copy was cut from the blank";
                return null;
            }

            private string Slip(ItemDefinition card)
            {
                Inventory bag = _s.Player.Inventory;
                _door.LockId = "sweep lock";
                _door.DoorOpen = false;
                _door.DoorLocked = true;
                for (int i = 0; i < 60 && _door.DoorLocked; i++)
                {
                    if (Slot(bag, card.Id) < 0 && !bag.TryAdd(card.Id, 1, -1, NewItems.StateOf(card))) return "could not hold it";
                    Rest();
                    _s.SlipLatch(_door.Id, Slot(bag, card.Id));
                }
                return _door.DoorLocked ? "sixty tries never slipped the latch" : null;
            }

            private string FirstPadlock()
            {
                string best = null;
                foreach (ItemDefinition d in _db.Items.All)
                    if (LockRules.IsPadlock(d) && d.Padlock.Kind == LockRules.Keyed && (best == null || string.CompareOrdinal(d.Id, best) < 0)) best = d.Id;
                return best;
            }

            /// <summary>Runs <paramref name="act"/> standing by the crate and the door, then leaves everything as it was.</summary>
            private string Away(Func<string> act)
            {
                Vec3 was = _s.Player.Position;
                _s.Player.Position = _at;
                _s.Player.Inventory.ClearAll();
                try
                {
                    return act();
                }
                finally
                {
                    _s.Player.Inventory.ClearAll();
                    _crate.Padlock = "";
                    _crate.PadlockCode = "";
                    _crate.LockId = "";
                    _crate.StorageLocked = false;
                    _door.LockId = "";
                    _door.DoorLocked = false;
                    _door.DoorOpen = false;
                    _s.Player.Position = was;
                    _s.Player.NextActionTime = 0;
                }
            }

            private void Rest() => _s.Player.NextActionTime = 0;

            private static int Slot(Inventory bag, string id)
            {
                for (int i = 0; i < bag.SlotCount; i++)
                    if (bag.GetSlot(i).ItemId == id) return i;
                return -1;
            }
        }
    }
}
