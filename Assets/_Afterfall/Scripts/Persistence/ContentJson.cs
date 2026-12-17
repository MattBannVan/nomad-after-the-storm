using System;
using System.Collections.Generic;
using Afterfall.Domain.AI;
using Afterfall.Domain.Construction;
using Afterfall.Domain.Content;
using Afterfall.Domain.Crafting;
using Afterfall.Domain.Items;
using Afterfall.Domain.Technology;
using Afterfall.Domain.World;
using Newtonsoft.Json;

namespace Afterfall.Persistence
{
    /// <summary>Raw JSON text of each content file (items.json, recipes.json, ...).</summary>
    public sealed class ContentSources
    {
        public string Items { get; set; }
        public string Recipes { get; set; }
        public string Buildings { get; set; }
        public string Technologies { get; set; }
        public string ResourceNodes { get; set; }
        public string LootTables { get; set; }
        public string Archetypes { get; set; }
        public string Vehicles { get; set; }
        public string Fluids { get; set; }
        public string Story { get; set; }

        /// <summary>The item catalog packs (<c>Items/&lt;pack&gt;.json</c>, listed in <c>item_packs.json</c>) by pack name.</summary>
        public List<KeyValuePair<string, string>> ItemPacks { get; set; } = new List<KeyValuePair<string, string>>();

        /// <summary>The recipe packs (<c>Recipes/&lt;pack&gt;.json</c>, listed in <c>recipe_packs.json</c>) by pack name.</summary>
        public List<KeyValuePair<string, string>> RecipePacks { get; set; } = new List<KeyValuePair<string, string>>();
    }

    /// <summary>
    /// Loads content definitions from JSON. Unknown fields are errors so typos in data files
    /// are caught immediately rather than silently ignored.
    /// </summary>
    public static class ContentJson
    {
        private static readonly JsonSerializerSettings Settings = JsonDefaults.Create(true);

        public static ContentDatabase Load(ContentSources src)
        {
            var db = new ContentDatabase();
            foreach (ItemDefinition i in Parse<ItemDefinition>(src.Items, "items")) db.Items.Add(i);
            foreach (KeyValuePair<string, string> pack in src.ItemPacks ?? new List<KeyValuePair<string, string>>())
                foreach (ItemDefinition i in Parse<ItemDefinition>(pack.Value, "Items/" + pack.Key)) db.Items.Add(i);
            foreach (FluidDefinition f in Parse<FluidDefinition>(src.Fluids, "fluids")) db.AddFluid(f);
            foreach (RecipeDefinition r in Parse<RecipeDefinition>(src.Recipes, "recipes")) db.AddRecipe(r);
            foreach (KeyValuePair<string, string> pack in src.RecipePacks ?? new List<KeyValuePair<string, string>>())
                foreach (RecipeDefinition r in Parse<RecipeDefinition>(pack.Value, "Recipes/" + pack.Key))
                {
                    r.Pack = pack.Key;
                    db.AddRecipe(r);
                }
            foreach (BuildingDefinition b in Parse<BuildingDefinition>(src.Buildings, "buildings")) db.AddBuilding(b);
            foreach (TechDefinition t in Parse<TechDefinition>(src.Technologies, "technologies")) db.AddTech(t);
            db.Story.AddRange(Parse<Afterfall.Domain.Story.ChapterDefinition>(src.Story, "story"));
            foreach (ResourceNodeDefinition n in Parse<ResourceNodeDefinition>(src.ResourceNodes, "resource_nodes")) db.AddNode(n);
            foreach (LootTable l in Parse<LootTable>(src.LootTables, "loot_tables")) db.AddLootTable(l);
            foreach (ZombieArchetype a in Parse<ZombieArchetype>(src.Archetypes, "archetypes")) db.Archetypes[a.Id] = a;
            foreach (Afterfall.Domain.Vehicles.VehicleDefinition v in Parse<Afterfall.Domain.Vehicles.VehicleDefinition>(src.Vehicles, "vehicles")) db.Vehicles[v.Id] = v;
            return db;
        }

        private static List<T> Parse<T>(string json, string file)
        {
            if (string.IsNullOrWhiteSpace(json)) return new List<T>();
            try
            {
                return JsonConvert.DeserializeObject<List<T>>(json, Settings) ?? new List<T>();
            }
            catch (JsonException ex)
            {
                throw new FormatException($"Content file '{file}.json' is invalid: {ex.Message}", ex);
            }
        }

        public static readonly string[] FileNames =
        {
            "items", "recipes", "buildings", "technologies", "resource_nodes", "loot_tables", "archetypes", "vehicles", "fluids", "story", "item_packs", "recipe_packs"
        };

        /// <summary>Folder (under Content) of the item catalog packs.</summary>
        public const string ItemPackFolder = "Items";

        /// <summary>Folder (under Content) of the recipe packs.</summary>
        public const string RecipePackFolder = "Recipes";

        /// <summary>
        /// Builds sources from a lookup function (file name without extension, relative to Content, "/"-separated
        /// → text, or null when missing).
        /// </summary>
        public static ContentSources FromLookup(Func<string, string> read)
        {
            return new ContentSources
            {
                ItemPacks = Packs(read, "item_packs", ItemPackFolder),
                RecipePacks = Packs(read, "recipe_packs", RecipePackFolder),
                Fluids = read("fluids"),
                Items = read("items"),
                Recipes = read("recipes"),
                Buildings = read("buildings"),
                Technologies = read("technologies"),
                ResourceNodes = read("resource_nodes"),
                LootTables = read("loot_tables"),
                Archetypes = read("archetypes"),
                Vehicles = read("vehicles"),
                Story = read("story")
            };
        }

        /// <summary>The packs a manifest lists (<paramref name="manifestName"/>.json), each read from <paramref name="folder"/>.</summary>
        private static List<KeyValuePair<string, string>> Packs(Func<string, string> read, string manifestName, string folder)
        {
            var packs = new List<KeyValuePair<string, string>>();
            string manifest = read(manifestName);
            if (string.IsNullOrWhiteSpace(manifest)) return packs;
            List<string> names;
            try
            {
                names = JsonConvert.DeserializeObject<List<string>>(manifest, Settings) ?? new List<string>();
            }
            catch (JsonException ex)
            {
                throw new FormatException($"Content file '{manifestName}.json' is invalid: {ex.Message}", ex);
            }
            foreach (string name in names)
            {
                string text = read(folder + "/" + name);
                if (text == null) throw new FormatException($"Pack '{name}' is listed in {manifestName}.json but {folder}/{name}.json is missing.");
                packs.Add(new KeyValuePair<string, string>(name, text));
            }
            return packs;
        }
    }
}
