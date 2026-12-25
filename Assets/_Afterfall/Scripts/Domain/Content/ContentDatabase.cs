using System;
using System.Collections.Generic;
using Afterfall.Core;
using Afterfall.Domain.AI;
using Afterfall.Domain.Construction;
using Afterfall.Domain.Crafting;
using Afterfall.Domain.Items;
using Afterfall.Domain.Survival;
using Afterfall.Domain.Technology;
using Afterfall.Domain.World;

namespace Afterfall.Domain.Content
{
    public sealed class LootEntry
    {
        public string ItemId { get; set; } = "";
        public int Min { get; set; } = 1;
        public int Max { get; set; } = 1;
        public float Chance { get; set; } = 1f;
    }

    /// <summary>Independent-roll loot table used to fill world containers at world creation.</summary>
    public sealed class LootTable
    {
        public string Id { get; set; } = "";
        public List<LootEntry> Entries { get; set; } = new List<LootEntry>();

        public List<ItemAmount> Roll(DeterministicRandom rng, float abundance)
        {
            var result = new List<ItemAmount>();
            foreach (LootEntry e in Entries)
            {
                // Guaranteed entries (chance >= 1) are never removed by low abundance.
                float chance = e.Chance >= 1f ? 1f : Math.Min(1f, e.Chance * abundance);
                if (!rng.Chance(chance)) continue;
                int qty = rng.Range(e.Min, e.Max + 1);
                if (e.Chance < 1f || abundance > 1f) qty = Math.Max(1, (int)Math.Round(qty * abundance));
                if (qty > 0) result.Add(new ItemAmount(e.ItemId, qty));
            }
            return result;
        }
    }

    /// <summary>All static game content, loaded from data files. Immutable after loading.</summary>
    public sealed class ContentDatabase
    {
        public ItemCatalog Items { get; } = new ItemCatalog();
        public Dictionary<string, RecipeDefinition> Recipes { get; } = new Dictionary<string, RecipeDefinition>(StringComparer.Ordinal);
        public Dictionary<string, BuildingDefinition> Buildings { get; } = new Dictionary<string, BuildingDefinition>(StringComparer.Ordinal);
        public Dictionary<string, TechDefinition> Techs { get; } = new Dictionary<string, TechDefinition>(StringComparer.Ordinal);
        public Dictionary<string, ResourceNodeDefinition> ResourceNodes { get; } = new Dictionary<string, ResourceNodeDefinition>(StringComparer.Ordinal);
        public Dictionary<string, LootTable> LootTables { get; } = new Dictionary<string, LootTable>(StringComparer.Ordinal);
        public Dictionary<string, ZombieArchetype> Archetypes { get; } = new Dictionary<string, ZombieArchetype>(StringComparer.Ordinal);
        public Dictionary<string, Afterfall.Domain.Vehicles.VehicleDefinition> Vehicles { get; } = new Dictionary<string, Afterfall.Domain.Vehicles.VehicleDefinition>(StringComparer.Ordinal);

        public Afterfall.Domain.Vehicles.VehicleDefinition Vehicle(string id) => id != null && Vehicles.TryGetValue(id, out var v) ? v : null;
        public SurvivalConfig Survival { get; set; } = new SurvivalConfig();

        /// <summary>Fluids that vessels hold (<c>fluids.json</c>).</summary>
        public Dictionary<string, FluidDefinition> Fluids { get; } = new Dictionary<string, FluidDefinition>(StringComparer.Ordinal);

        public FluidDefinition Fluid(string id) => id != null && Fluids.TryGetValue(id, out FluidDefinition f) ? f : null;
        public void AddFluid(FluidDefinition f) => AddUnique(Fluids, f.Id, f, "fluid");

        public RecipeDefinition Recipe(string id) => id != null && Recipes.TryGetValue(id, out RecipeDefinition r) ? r : null;
        public BuildingDefinition Building(string id) => id != null && Buildings.TryGetValue(id, out BuildingDefinition b) ? b : null;
        public ResourceNodeDefinition Node(string id) => id != null && ResourceNodes.TryGetValue(id, out ResourceNodeDefinition n) ? n : null;

        public ZombieArchetype Archetype(string id)
        {
            if (id != null && Archetypes.TryGetValue(id, out ZombieArchetype a)) return a;
            if (!Archetypes.TryGetValue("wanderer", out a))
            {
                a = ZombieArchetype.Wanderer();
                Archetypes["wanderer"] = a;
            }
            return a;
        }

        public List<RecipeDefinition> RecipesForStation(string station)
        {
            var list = new List<RecipeDefinition>();
            foreach (RecipeDefinition r in Recipes.Values)
                if (string.Equals(r.Station ?? "", station ?? "", StringComparison.Ordinal)) list.Add(r);
            list.Sort((a, b) => string.CompareOrdinal(a.Id, b.Id));
            return list;
        }

        public void AddRecipe(RecipeDefinition r) => AddUnique(Recipes, r.Id, r, "recipe");
        public void AddBuilding(BuildingDefinition b) => AddUnique(Buildings, b.Id, b, "building");
        public void AddTech(TechDefinition t) => AddUnique(Techs, t.Id, t, "technology");

        /// <summary>The story's chapters in the order they are played (story.json).</summary>
        public List<Afterfall.Domain.Story.ChapterDefinition> Story { get; } = new List<Afterfall.Domain.Story.ChapterDefinition>();
        public void AddNode(ResourceNodeDefinition n) => AddUnique(ResourceNodes, n.Id, n, "resource node");
        public void AddLootTable(LootTable l) => AddUnique(LootTables, l.Id, l, "loot table");

        private static void AddUnique<T>(Dictionary<string, T> dict, string id, T value, string kind)
        {
            if (string.IsNullOrWhiteSpace(id)) throw new ArgumentException($"A {kind} has an empty id.");
            if (dict.ContainsKey(id)) throw new ArgumentException($"Duplicate {kind} id '{id}'.");
            dict.Add(id, value);
        }
    }

    /// <summary>Static checks that every content reference resolves; run by tests and the editor validator.</summary>
    public static class ContentValidator
    {
        public static List<string> Validate(ContentDatabase db)
        {
            var errors = new List<string>();
            var stations = new HashSet<string>(StringComparer.Ordinal);
            foreach (BuildingDefinition b in db.Buildings.Values)
            {
                if (!string.IsNullOrEmpty(b.CraftingStation)) stations.Add(b.CraftingStation);
                if (b.Machine != null && !string.IsNullOrEmpty(b.Machine.Station)) stations.Add(b.Machine.Station);
            }

            foreach (ItemDefinition i in db.Items.All)
            {
                if (i.MaxStack < 1) errors.Add($"Item {i.Id}: MaxStack must be >= 1.");
                if (i.Weight < 0) errors.Add($"Item {i.Id}: negative weight.");
                if (i.HasDurability && i.MaxStack != 1) errors.Add($"Item {i.Id}: durable items must have MaxStack 1.");
                if (i.Consumable != null && !string.IsNullOrEmpty(i.Consumable.Returns) && !db.Items.Contains(i.Consumable.Returns))
                    errors.Add($"Item {i.Id}: returns unknown item '{i.Consumable.Returns}'.");
            }

            // What some item can do, and which stations are machines (they run recipes on their own, with no tools).
            var actions = new HashSet<string>(StringComparer.Ordinal);
            foreach (ItemDefinition i in db.Items.All)
            {
                if (i.Tool == null) continue;
                string own = ToolStats.ActionOf(i.Tool.Type);
                if (own.Length > 0) actions.Add(own);
                if (i.Tool.Actions != null) actions.UnionWith(i.Tool.Actions);
            }
            var machines = new HashSet<string>(StringComparer.Ordinal);
            foreach (BuildingDefinition b in db.Buildings.Values)
                if (b.Machine != null && !string.IsNullOrEmpty(b.Machine.Station)) machines.Add(b.Machine.Station);

            foreach (RecipeDefinition r in db.Recipes.Values)
            {
                if (r.Outputs.Count == 0) errors.Add($"Recipe {r.Id}: has no outputs.");
                if (r.NeedsTools)
                {
                    if (machines.Contains(r.Station ?? "")) errors.Add($"Recipe {r.Id}: a machine recipe cannot need tools.");
                    foreach (string req in r.Tools)
                    {
                        string[] alts = ToolActions.Alternatives(req);
                        if (alts.Length == 0) errors.Add($"Recipe {r.Id}: an empty tool requirement.");
                        else if (Array.TrueForAll(alts, a => !actions.Contains(a))) errors.Add($"Recipe {r.Id}: no item can {req}.");
                    }
                }
                if (r.Duration <= 0) errors.Add($"Recipe {r.Id}: duration must be positive.");
                CheckAmounts(db, errors, $"Recipe {r.Id} input", r.Inputs);
                CheckAmounts(db, errors, $"Recipe {r.Id} output", r.Outputs);
                foreach (ItemAmount o in r.Outputs)
                    if (db.Items.TryGet(o.ItemId, out ItemDefinition made) && !DeviceRules.CanBeMade(made))
                        errors.Add($"Recipe {r.Id}: makes the device '{o.ItemId}'; only noise and smoke devices outside the explosive family are made.");
                if (!string.IsNullOrEmpty(r.Station) && !stations.Contains(r.Station)) errors.Add($"Recipe {r.Id}: no building provides station '{r.Station}'.");
                CheckTech(db, errors, $"Recipe {r.Id}", r.RequiredTech);
                if (!string.IsNullOrEmpty(r.TaughtBy) && !Afterfall.Domain.Story.JournalRules.IsSubject(r.TaughtBy, db.Items))
                    errors.Add($"Recipe {r.Id}: no book covers '{r.TaughtBy}'.");
            }

            foreach (BuildingDefinition b in db.Buildings.Values)
            {
                // A tilled plot costs no materials, only the work of a tool.
                if (b.Buildable && b.Cost.Count == 0 && !b.NeedsTool) errors.Add($"Building {b.Id}: buildable but has no cost.");
                if (b.ToolActions != null)
                    foreach (string a in b.ToolActions)
                        if (string.IsNullOrEmpty(a)) errors.Add($"Building {b.Id}: an empty tool action.");
                if (b.BuildSeconds <= 0) errors.Add($"Building {b.Id}: BuildSeconds must be positive.");
                if (b.MaxHealth <= 0) errors.Add($"Building {b.Id}: MaxHealth must be positive.");
                CheckAmounts(db, errors, $"Building {b.Id} cost", b.Cost);
                CheckTech(db, errors, $"Building {b.Id}", b.RequiredTech);
                if (b.Farm != null && (!db.Items.Contains(b.Farm.SeedItem) || !db.Items.Contains(b.Farm.CropItem)))
                    errors.Add($"Building {b.Id}: farm references unknown seed or crop item.");
                if (b.Machine != null && db.RecipesForStation(b.Machine.Station).Count == 0)
                    errors.Add($"Building {b.Id}: machine station '{b.Machine.Station}' has no recipes.");
                if (b.Heater != null && (b.Heater.FuelSlots < 1 || b.Heater.BurnTimeMultiplier <= 0f || b.Heater.Radius <= 0f))
                    errors.Add($"Building {b.Id}: a heater needs fuel slots, a positive burn time multiplier and a positive radius.");
                if (b.LightningRod != null && b.LightningRod.Radius <= 0f) errors.Add($"Building {b.Id}: a lightning rod needs a positive radius.");
            }

            foreach (TechDefinition t in db.Techs.Values)
            {
                foreach (string pre in t.Prerequisites ?? Array.Empty<string>())
                    if (!db.Techs.ContainsKey(pre)) errors.Add($"Tech {t.Id}: unknown prerequisite '{pre}'.");
                foreach (UnlockCondition c in t.Conditions)
                {
                    if (c.Trigger == UnlockTrigger.AcquireItem || c.Trigger == UnlockTrigger.CraftItem)
                    {
                        if (!db.Items.Contains(c.Target)) errors.Add($"Tech {t.Id}: condition references unknown item '{c.Target}'.");
                    }
                    else if (c.Trigger == UnlockTrigger.BuildStructure && !db.Buildings.ContainsKey(c.Target))
                    {
                        errors.Add($"Tech {t.Id}: condition references unknown building '{c.Target}'.");
                    }
                }
            }

            CheckStory(db, errors);

            foreach (ResourceNodeDefinition n in db.ResourceNodes.Values)
            {
                if (n.Harvests <= 0) errors.Add($"Node {n.Id}: Harvests must be positive.");
                foreach (ResourceYield y in n.Yields)
                {
                    if (!db.Items.Contains(y.ItemId)) errors.Add($"Node {n.Id}: yields unknown item '{y.ItemId}'.");
                    if (y.Min > y.Max) errors.Add($"Node {n.Id}: yield {y.ItemId} has Min > Max.");
                }
            }

            foreach (LootTable l in db.LootTables.Values)
                foreach (LootEntry e in l.Entries)
                    if (!db.Items.Contains(e.ItemId)) errors.Add($"Loot table {l.Id}: unknown item '{e.ItemId}'.");

            CatalogValidator.Validate(db, errors);
            return errors;
        }

        private static void CheckAmounts(ContentDatabase db, List<string> errors, string context, List<ItemAmount> amounts)
        {
            foreach (ItemAmount a in amounts)
            {
                if (!db.Items.Contains(a.ItemId)) errors.Add($"{context}: unknown item '{a.ItemId}'.");
                if (a.Quantity <= 0) errors.Add($"{context}: non-positive quantity for '{a.ItemId}'.");
            }
        }

        private static void CheckStory(ContentDatabase db, List<string> errors)
        {
            var chapters = new HashSet<string>(StringComparer.Ordinal);
            var objectives = new HashSet<string>(StringComparer.Ordinal);
            float previous = 0f;
            foreach (Afterfall.Domain.Story.ChapterDefinition ch in db.Story)
            {
                if (string.IsNullOrWhiteSpace(ch.Id) || !chapters.Add(ch.Id)) errors.Add($"Story chapter '{ch.Id}': the id is empty or used twice.");
                if (ch.Objectives.Count == 0) errors.Add($"Story chapter {ch.Id}: has no objectives.");
                if (ch.Difficulty <= 0f || ch.Difficulty < previous) errors.Add($"Story chapter {ch.Id}: difficulty must be positive and never lower than the chapter before.");
                previous = ch.Difficulty;
                foreach (Afterfall.Domain.Story.StoryObjective o in ch.Objectives)
                {
                    string context = $"Story objective {ch.Id}/{o.Id}";
                    if (string.IsNullOrWhiteSpace(o.Id) || !objectives.Add(o.Id)) errors.Add($"{context}: the id is empty or used twice.");
                    if (string.IsNullOrWhiteSpace(o.Description)) errors.Add($"{context}: needs a description.");
                    if (o.Count < 1) errors.Add($"{context}: count must be at least 1.");
                    string[] targets = o.Targets;
                    if (targets.Length == 0) errors.Add($"{context}: needs a target.");
                    // The backpack scan records an item once, the first time it is carried.
                    if (o.Trigger == UnlockTrigger.AcquireItem && o.Count > targets.Length) errors.Add($"{context}: each item is acquired once, so count cannot exceed the number of targets.");
                    if (o.Trigger == UnlockTrigger.Start) errors.Add($"{context}: Start is not something the survivor does.");
                    foreach (string target in targets)
                    {
                        if (o.Trigger == UnlockTrigger.BuildStructure)
                        {
                            if (!db.Buildings.ContainsKey(target)) errors.Add($"{context}: unknown building '{target}'.");
                        }
                        else if (o.Trigger == UnlockTrigger.DiscoverPoi || o.Trigger == UnlockTrigger.Start) continue;
                        else if (!db.Items.Contains(target)) errors.Add($"{context}: unknown item '{target}'.");
                        else if (o.Trigger == UnlockTrigger.ReadItem && db.Items.Get(target).Readable == null) errors.Add($"{context}: '{target}' cannot be read.");
                    }
                }
            }
        }

        private static void CheckTech(ContentDatabase db, List<string> errors, string context, string tech)
        {
            if (!string.IsNullOrEmpty(tech) && !db.Techs.ContainsKey(tech)) errors.Add($"{context}: unknown technology '{tech}'.");
        }
    }
}
