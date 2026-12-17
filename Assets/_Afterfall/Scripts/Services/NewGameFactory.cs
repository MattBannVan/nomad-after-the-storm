using System;
using Afterfall.Core;
using Afterfall.Domain.Construction;
using Afterfall.Domain.Content;
using Afterfall.Domain.Items;
using Afterfall.Domain.World;

namespace Afterfall.Services
{
    /// <summary>Creates a fresh world: terrain layout, resource nodes, looted containers, player and initial infected.</summary>
    public static class NewGameFactory
    {
        public static GameSession Create(ContentDatabase content, int seed, GameSettings settings)
        {
            settings = settings ?? GameSettings.FromPreset(DifficultyPreset.Survival);
            if (settings.WorldVersion >= 3) settings.BasinParcelRevision = WorldGenerator.CurrentBasinParcelRevision;
            WorldLayout layout = WorldGenerator.Generate(seed, settings.WorldVersion, settings.BasinParcelRevision);
            var world = new WorldState(seed, settings, new SimulationClock(settings.DayLengthMinutes * 60.0), new IdAllocator(), layout.Size);
            ItemClock.Now = world.Clock.GameHours; // loot placed below is dated in this game's time
            world.Layout = layout;

            var player = new PlayerState
            {
                Id = world.Ids.Allocate(),
                Position = world.Layout.PlayerSpawn,
                WorldSpawn = world.Layout.PlayerSpawn
            };
            player.Inventory = new Inventory(world.Ids.Allocate(), content.Items, PlayerState.BackpackSlots, PlayerState.CarryMaxKg, null, "Backpack");
            world.Player = player;
            world.RegisterInventory(player.Inventory, player.Id);

            foreach (NodeSeed n in world.Layout.Nodes)
            {
                ResourceNodeDefinition def = content.Node(n.DefId);
                if (def == null) continue;
                world.AddNode(new ResourceNodeState
                {
                    Id = world.Ids.Allocate(),
                    DefId = n.DefId,
                    Position = n.Position,
                    Yaw = n.Yaw,
                    Scale = n.Scale,
                    RemainingHarvests = def.Harvests
                });
            }

            int index = 0;
            foreach (ContainerSeed c in world.Layout.Containers)
            {
                BuildingDefinition def = content.Building(c.DefId);
                if (def == null) continue;
                Structure s = StructureFactory.Create(world, def, c.Position, c.Yaw, StructureState.Complete);
                s.PlayerBuilt = false;
                s.PoiId = c.PoiId;
                StructureFactory.InitializeComponents(world, content, s);
                if (s.Storage != null && content.LootTables.TryGetValue(c.LootTable, out LootTable table))
                {
                    var rng = DeterministicRandom.Derive(seed, "loot:" + index);
                    foreach (ItemAmount a in table.Roll(rng, settings.LootAbundance)) s.Storage.AddUpTo(a.ItemId, a.Quantity);
                    CatalogLoot.Fill(content, s.Storage, c.LootTable, seed, index.ToString(System.Globalization.CultureInfo.InvariantCulture), settings.LootAbundance);
                }
                world.AddStructure(s);
                index++;
            }

            // The cold campfire at the start camp is a real one: add logs and light it. It starts put out, so
            // colonists do not keep feeding it the settlement's wood until the player lights it.
            BuildingDefinition campfire = content.Building("campfire");
            foreach (PropPlacement prop in world.Layout.Props)
            {
                if (prop.Kind != "firepit" || campfire == null) continue;
                Structure fire = StructureFactory.Create(world, campfire, prop.Position, prop.Yaw, StructureState.Complete);
                fire.Enabled = false;
                StructureFactory.InitializeComponents(world, content, fire);
                world.AddStructure(fire);
            }

            WorldSeeding.EnsureFixtures(world, content);

            var session = new GameSession(content, world);
            session.Tech.Evaluate();
            session.Story.Evaluate();

            foreach (SurvivorSeed sv in world.Layout.Survivors) Afterfall.Domain.Colony.ColonySystem.NewSurvivor(world, content, sv);

            // Initial infected population around points of interest, never near the start.
            var zr = DeterministicRandom.Derive(seed, "initial_zombies");
            foreach (Vec3 p in world.Layout.ZombieSpawnPoints)
            {
                if (Vec3.DistanceXZ(p, player.Position) < 70f) continue;
                if (!zr.Chance(Math.Min(1f, 0.55f * settings.EnemyDensity))) continue;
                session.Zombies.Spawn(p, "wanderer", zr);
            }
            // What the survivor wears gets its id last, so every id seeded before it (and the streams keyed by
            // them, such as survivors' errands) stays as it was before clothing could be worn.
            player.Worn = new Inventory(world.Ids.Allocate(), content.Items, PlayerState.WornSlots, 0f, null, "Worn");
            world.RegisterInventory(player.Worn, player.Id);
            // Livestock came after clothing, so their ids follow everything seeded before them.
            WorldSeeding.EnsureAnimals(world);
            world.Exploration.Reveal(player.Position, GameSession.RevealRadius);
            return session;
        }
    }
}
