using System;
using System.Collections.Generic;
using Afterfall.Core;
using Afterfall.Domain.AI;
using Afterfall.Domain.Colony;
using Afterfall.Domain.Construction;
using Afterfall.Domain.Items;
using Afterfall.Domain.Technology;
using Afterfall.Domain.Weather;

namespace Afterfall.Domain.World
{
    /// <summary>An electrical cable between two structures.</summary>
    public struct PowerLink
    {
        public EntityId A;
        public EntityId B;

        public PowerLink(EntityId a, EntityId b)
        {
            // Normalised order so (a,b) and (b,a) are the same link.
            if (a.Value <= b.Value)
            {
                A = a;
                B = b;
            }
            else
            {
                A = b;
                B = a;
            }
        }

        public bool Involves(EntityId id) => A == id || B == id;
        public EntityId Other(EntityId id) => A == id ? B : A;
    }

    public sealed class ThreatState
    {
        /// <summary>Accumulated attention from noise, light and industry (decays over time).</summary>
        public float Heat { get; set; }

        public int LastNightWarnedDay { get; set; }
        public double LastHeatWarningAt { get; set; } = -1e9;
        public int SpawnedTotal { get; set; }

        /// <summary>Simulation time at which an announced group arrives (negative = none pending).</summary>
        public double PendingRaidAt { get; set; } = -1;

        public Vec3 PendingRaidOrigin { get; set; }
        public double LastRaidAt { get; set; } = -1e9;
        public double LastSpawnAt { get; set; } = -1e9;
    }

    /// <summary>Playtest metrics tracked in the save (time to first construction, etc.).</summary>
    public sealed class PlaythroughMetrics
    {
        public double FirstConstructionAt { get; set; } = -1;
        public double FirstMachineOutputAt { get; set; } = -1;
        public double FirstPoweredOutputAt { get; set; } = -1;
        public int ItemsCrafted { get; set; }
        public int StructuresBuilt { get; set; }
        public int ZombiesKilled { get; set; }
        public int Deaths { get; set; }
        public int Saves { get; set; }
    }

    /// <summary>
    /// The complete authoritative state of a running game. Everything that must survive
    /// save/load lives here (or is regenerated deterministically from <see cref="Seed"/>).
    /// </summary>
    public sealed class WorldState
    {
        private readonly Dictionary<EntityId, Inventory> _inventories = new Dictionary<EntityId, Inventory>();
        private readonly Dictionary<EntityId, EntityId> _inventoryOwner = new Dictionary<EntityId, EntityId>();

        public WorldState(int seed, GameSettings settings, SimulationClock clock, IdAllocator ids, float worldSize = WorldLayout.WorldSize)
        {
            Seed = seed;
            Settings = settings;
            Clock = clock;
            Ids = ids;
            Rng = new DeterministicRandom((ulong)(uint)seed * 2654435761UL + 1);
            SessionRng = new DeterministicRandom((ulong)(uint)seed ^ 0x5DEECE66DUL);
            ZombieRng = new DeterministicRandom((ulong)(uint)seed ^ 0xA5A5A5A5UL);
            ThreatRng = new DeterministicRandom((ulong)(uint)seed * 31UL + 7UL);
            FarmRng = new DeterministicRandom((ulong)(uint)seed * 977UL + 13UL);
            WeatherRng = new DeterministicRandom((ulong)(uint)seed * 6364136223846793005UL + 1442695040888963407UL);
            Exploration = new ExplorationState(worldSize);
        }

        public int Seed { get; }
        public GameSettings Settings { get; }
        public SimulationClock Clock { get; }
        public IdAllocator Ids { get; }
        public DeterministicRandom Rng { get; }

        // Independent random streams for each system. They live here, not in the systems, so a
        // save resumes every sequence exactly where it stopped.
        /// <summary>Player actions: harvest yields and loot.</summary>
        public DeterministicRandom SessionRng { get; }
        /// <summary>Infected behaviour: wandering, idling and spawn variation.</summary>
        public DeterministicRandom ZombieRng { get; }
        /// <summary>Threat director: spawn points, archetypes and raids.</summary>
        public DeterministicRandom ThreatRng { get; }
        /// <summary>Farming: crop yields and returned seed.</summary>
        public DeterministicRandom FarmRng { get; }
        /// <summary>Weather: fronts, cold snaps and lightning.</summary>
        public DeterministicRandom WeatherRng { get; }

        /// <summary>Each simulation system's progress toward its next fixed-rate tick, by system name (saved).</summary>
        public Dictionary<string, double> TickPhases { get; } = new Dictionary<string, double>(StringComparer.Ordinal);

        /// <summary>Simulation time of the colony's next job-planning pass (saved for the same reason as the tick phases).</summary>
        public double ColonyNextPlanAt { get; set; }

        /// <summary>Padlocks fitted so far: each new one's lock is named after the count ("padlock 3").</summary>
        public int PadlocksFitted { get; set; }

        public PlayerState Player { get; set; }
        public Dictionary<EntityId, Structure> Structures { get; } = new Dictionary<EntityId, Structure>();
        public List<PowerLink> PowerLinks { get; } = new List<PowerLink>();
        public Dictionary<EntityId, ResourceNodeState> ResourceNodes { get; } = new Dictionary<EntityId, ResourceNodeState>();
        public Dictionary<EntityId, WorldDrop> Drops { get; } = new Dictionary<EntityId, WorldDrop>();
        public Dictionary<EntityId, ZombieState> Zombies { get; } = new Dictionary<EntityId, ZombieState>();
        public Dictionary<EntityId, ColonistState> Colonists { get; } = new Dictionary<EntityId, ColonistState>();
        public Dictionary<EntityId, Job> Jobs { get; } = new Dictionary<EntityId, Job>();

        /// <summary>Vehicles in the world (abandoned, claimed or spawned).</summary>
        public Dictionary<EntityId, Afterfall.Domain.Vehicles.VehicleState> Vehicles { get; } = new Dictionary<EntityId, Afterfall.Domain.Vehicles.VehicleState>();

        /// <summary>Livestock: strays grazing where the world put them, and the settlement's own.</summary>
        public Dictionary<EntityId, Afterfall.Domain.Animals.AnimalState> Animals { get; } = new Dictionary<EntityId, Afterfall.Domain.Animals.AnimalState>();

        /// <summary>Areas marked in the strategic view where colonists gather resources.</summary>
        public Dictionary<EntityId, WorkZone> WorkZones { get; } = new Dictionary<EntityId, WorkZone>();
        public TechnologyState Tech { get; } = new TechnologyState();
        public Afterfall.Domain.Story.StoryState Story { get; } = new Afterfall.Domain.Story.StoryState();
        public Afterfall.Domain.Story.JournalState Journal { get; } = new Afterfall.Domain.Story.JournalState();
        public ExplorationState Exploration { get; }
        public ThreatState Threat { get; } = new ThreatState();
        public WeatherState Weather { get; } = new WeatherState();
        public PlaythroughMetrics Metrics { get; } = new PlaythroughMetrics();

        /// <summary>The player's map markers, bookmarks and waypoint.</summary>
        public MapNavigation Navigation { get; } = new MapNavigation();

        /// <summary>Static world layout regenerated from the seed (not persisted).</summary>
        public WorldLayout Layout { get; set; }

        /// <summary>Incremented whenever structures, drops or nodes are added/removed (view resync).</summary>
        public int Version { get; private set; }

        /// <summary>Incremented whenever power topology may have changed.</summary>
        public int PowerTopologyVersion { get; private set; }

        public void MarkChanged() => Version++;
        public void MarkPowerTopologyChanged() => PowerTopologyVersion++;

        // ------------------------------------------------------------------ inventory registry

        public void RegisterInventory(Inventory inventory, EntityId owner)
        {
            if (inventory == null) return;
            _inventories[inventory.Id] = inventory;
            _inventoryOwner[inventory.Id] = owner;
            Ids.EnsureAbove(inventory.Id);
            inventory.Changed -= OnInventoryChanged;
            inventory.Changed += OnInventoryChanged;
        }

        /// <summary>A seeded structure's contents changed: it is the player's now and is always saved.</summary>
        private void OnInventoryChanged(Inventory inventory)
        {
            if (_inventoryOwner.TryGetValue(inventory.Id, out EntityId owner) && Structures.TryGetValue(owner, out Structure s) && !string.IsNullOrEmpty(s.SeedKey))
                s.Touched = true;
        }

        public void UnregisterInventory(Inventory inventory)
        {
            if (inventory == null) return;
            inventory.Changed -= OnInventoryChanged;
            _inventories.Remove(inventory.Id);
            _inventoryOwner.Remove(inventory.Id);
        }

        public Inventory FindInventory(EntityId id) => _inventories.TryGetValue(id, out Inventory inv) ? inv : null;

        /// <summary>Owner entity (structure, drop or player marker) of an inventory.</summary>
        public EntityId OwnerOf(EntityId inventoryId) => _inventoryOwner.TryGetValue(inventoryId, out EntityId o) ? o : EntityId.None;

        public IEnumerable<Inventory> AllInventories => _inventories.Values;

        // ------------------------------------------------------------------ entity management

        /// <summary>Structures and resource nodes by position (see <see cref="StructuresNear"/>).</summary>
        public SpatialGrid StructureGrid { get; } = new SpatialGrid();
        public SpatialGrid NodeGrid { get; } = new SpatialGrid();

        /// <summary>Chunks of a chunked world whose containers, fixtures, vehicles and infected have been created (saved).</summary>
        public HashSet<long> SeededChunks { get; } = new HashSet<long>();

        /// <summary>
        /// Seeded chunks whose containers and fittings, all untouched, were dropped far from everyone;
        /// they are made again from the layout (identically: loot rolls per key) when someone comes back.
        /// </summary>
        public HashSet<long> DormantChunks { get; } = new HashSet<long>();

        /// <summary>
        /// Floors of the city's buildings whose doors and furniture are in the world ("planId:f12"),
        /// seeded when someone comes near; untouched floors are dropped again far away (see CityInteriors).
        /// </summary>
        public HashSet<string> SeededFloors { get; } = new HashSet<string>(StringComparer.Ordinal);

        private readonly Dictionary<string, EntityId> _structureKeys = new Dictionary<string, EntityId>(StringComparer.Ordinal);

        /// <summary>True when a structure generated from this seed key is in the world.</summary>
        public bool HasStructureKey(string key) => _structureKeys.ContainsKey(key);

        private readonly Dictionary<string, EntityId> _nodeKeys = new Dictionary<string, EntityId>(StringComparer.Ordinal);

        public bool HasNodeKey(string key) => _nodeKeys.ContainsKey(key);

        /// <summary>The live node generated from a seed key, if it is in the world.</summary>
        public bool TryGetNodeByKey(string key, out ResourceNodeState node)
        {
            node = null;
            return _nodeKeys.TryGetValue(key, out EntityId id) && ResourceNodes.TryGetValue(id, out node);
        }

        private readonly List<EntityId> _near = new List<EntityId>();
        private readonly List<Structure> _nearStructures = new List<Structure>();

        /// <summary>Structures whose position is within <paramref name="radius"/> (plus a cell) of a point. The list is reused.</summary>
        public List<Structure> StructuresNear(Vec3 p, float radius)
        {
            StructureGrid.Query(p, radius, _near);
            _nearStructures.Clear();
            foreach (EntityId id in _near)
                if (Structures.TryGetValue(id, out Structure s)) _nearStructures.Add(s);
            return _nearStructures;
        }

        public void AddStructure(Structure s)
        {
            if (Structures.TryGetValue(s.Id, out Structure old)) StructureGrid.Remove(old.Id, old.Position);
            Structures[s.Id] = s;
            StructureGrid.Add(s.Id, s.Position);
            if (!string.IsNullOrEmpty(s.SeedKey)) _structureKeys[s.SeedKey] = s.Id;
            _sortedStructureIds = null;
            Ids.EnsureAbove(s.Id);
            RegisterStructureInventories(s);
            if (s.Power != null) MarkPowerTopologyChanged();
            MarkChanged();
        }

        public void RegisterStructureInventories(Structure s)
        {
            RegisterInventory(s.Storage, s.Id);
            if (s.Machine != null)
            {
                RegisterInventory(s.Machine.Input, s.Id);
                RegisterInventory(s.Machine.Output, s.Id);
                RegisterInventory(s.Machine.Fuel, s.Id);
            }
            if (s.Generator != null) RegisterInventory(s.Generator.Fuel, s.Id);
            if (s.Heater != null) RegisterInventory(s.Heater.Fuel, s.Id);
        }

        public void RemoveStructure(EntityId id)
        {
            if (!Structures.TryGetValue(id, out Structure s)) return;
            UnregisterInventory(s.Storage);
            if (s.Machine != null)
            {
                UnregisterInventory(s.Machine.Input);
                UnregisterInventory(s.Machine.Output);
                UnregisterInventory(s.Machine.Fuel);
            }
            if (s.Generator != null) UnregisterInventory(s.Generator.Fuel);
            if (s.Heater != null) UnregisterInventory(s.Heater.Fuel);
            Structures.Remove(id);
            StructureGrid.Remove(id, s.Position);
            if (!string.IsNullOrEmpty(s.SeedKey) && _structureKeys.TryGetValue(s.SeedKey, out EntityId keyed) && keyed == id) _structureKeys.Remove(s.SeedKey);
            _sortedStructureIds = null;
            int removed = PowerLinks.RemoveAll(l => l.Involves(id));
            if (s.Power != null || removed > 0) MarkPowerTopologyChanged();
            if (Player != null && Player.SpawnStructureId == id) Player.SpawnStructureId = EntityId.None;
            MarkChanged();
        }

        public void AddDrop(WorldDrop drop)
        {
            Drops[drop.Id] = drop;
            Ids.EnsureAbove(drop.Id);
            RegisterInventory(drop.Contents, drop.Id);
            MarkChanged();
        }

        public void RemoveDrop(EntityId id)
        {
            if (!Drops.TryGetValue(id, out WorldDrop d)) return;
            UnregisterInventory(d.Contents);
            Drops.Remove(id);
            MarkChanged();
        }

        public void AddColonist(ColonistState c)
        {
            Colonists[c.Id] = c;
            Ids.EnsureAbove(c.Id);
            RegisterInventory(c.Carry, c.Id);
            MarkChanged();
        }

        public void AddVehicle(Afterfall.Domain.Vehicles.VehicleState v)
        {
            Vehicles[v.Id] = v;
            Ids.EnsureAbove(v.Id);
            RegisterInventory(v.Storage, v.Id);
            if (v.Glovebox != null) RegisterInventory(v.Glovebox, v.Id);
            MarkChanged();
        }

        public void AddAnimal(Afterfall.Domain.Animals.AnimalState a)
        {
            Animals[a.Id] = a;
            Ids.EnsureAbove(a.Id);
            MarkChanged();
        }

        public void RemoveVehicle(EntityId id)
        {
            if (!Vehicles.TryGetValue(id, out var v)) return;
            UnregisterInventory(v.Storage);
            if (v.Glovebox != null) UnregisterInventory(v.Glovebox);
            // Whatever it was in a tow with is let go (the chain is the caller's to drop).
            if (v.TowedBy.IsValid && Vehicles.TryGetValue(v.TowedBy, out var tower)) tower.Towing = EntityId.None;
            if (v.Towing.IsValid && Vehicles.TryGetValue(v.Towing, out var towed))
            {
                towed.TowedBy = EntityId.None;
                towed.TowChain = "";
                towed.TowChainDurability = 0;
            }
            Vehicles.Remove(id);
            if (Player != null && Player.VehicleId == id) Player.VehicleId = EntityId.None;
            MarkChanged();
        }

        public void AddNode(ResourceNodeState node)
        {
            if (ResourceNodes.TryGetValue(node.Id, out ResourceNodeState old)) NodeGrid.Remove(old.Id, old.Position);
            ResourceNodes[node.Id] = node;
            NodeGrid.Add(node.Id, node.Position);
            if (!string.IsNullOrEmpty(node.SeedKey)) _nodeKeys[node.SeedKey] = node.Id;
            Ids.EnsureAbove(node.Id);
            MarkChanged();
        }

        /// <summary>Removes a node (chunked worlds drop untouched nodes far from the survivor).</summary>
        public void RemoveNode(EntityId id)
        {
            if (!ResourceNodes.TryGetValue(id, out ResourceNodeState n)) return;
            ResourceNodes.Remove(id);
            NodeGrid.Remove(id, n.Position);
            if (!string.IsNullOrEmpty(n.SeedKey)) _nodeKeys.Remove(n.SeedKey);
            MarkChanged();
        }

        public bool HasPowerLink(EntityId a, EntityId b)
        {
            var key = new PowerLink(a, b);
            foreach (PowerLink l in PowerLinks)
                if (l.A == key.A && l.B == key.B) return true;
            return false;
        }

        private List<EntityId> _sortedStructureIds;

        /// <summary>
        /// Sorted structure ids for deterministic iteration. Cached and replaced (never mutated)
        /// when structures are added or removed, so callers may safely add/remove while iterating;
        /// they must look ids up with TryGetValue if they remove structures mid-loop.
        /// </summary>
        public IReadOnlyList<EntityId> SortedStructureIds()
        {
            if (_sortedStructureIds == null)
            {
                var ids = new List<EntityId>(Structures.Keys);
                ids.Sort();
                _sortedStructureIds = ids;
            }
            return _sortedStructureIds;
        }
    }
}
