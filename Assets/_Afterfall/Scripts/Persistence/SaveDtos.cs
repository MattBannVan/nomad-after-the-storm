using System.Collections.Generic;
using Afterfall.Core;
using Afterfall.Domain.AI;
using Afterfall.Domain.Crafting;
using Afterfall.Domain.Items;
using Afterfall.Domain.Survival;
using Afterfall.Domain.World;

namespace Afterfall.Persistence
{
    // Plain data transfer objects describing the on-disk save schema. The domain model is
    // mapped to/from these explicitly (WorldStateMapper) so the file format can evolve with
    // versioned migrations independently of runtime classes.

    public sealed class SaveHeader
    {
        public string Slot { get; set; } = "";
        public string SavedAtUtc { get; set; } = "";
        public int Day { get; set; }
        public string TimeOfDay { get; set; } = "";
        public double PlaytimeSeconds { get; set; }
        public string Difficulty { get; set; } = "";
        public int Seed { get; set; }
        public string GameVersion { get; set; } = "";

        /// <summary>"Survival", "Creative" or "Survival · developer tools" (empty in older saves).</summary>
        public string Mode { get; set; } = "";
    }

    public sealed class MapMarkerDto
    {
        public long Id { get; set; }
        public string Name { get; set; } = "";
        public Vec3 Position { get; set; }
        public string Kind { get; set; } = "";
    }

    /// <summary>The player's map annotations. Null in saves made before the map existed.</summary>
    public sealed class NavigationDto
    {
        public List<MapMarkerDto> Markers { get; set; } = new List<MapMarkerDto>();
        public bool HasWaypoint { get; set; }
        public Vec3 Waypoint { get; set; }
        public string WaypointLabel { get; set; } = "";
    }

    public sealed class SlotDto
    {
        public int Index { get; set; }
        public string ItemId { get; set; } = "";
        public int Quantity { get; set; }
        public int Durability { get; set; }

        /// <summary>Per-item data (which lock a key opens); null for ordinary items.</summary>
        public string Tag { get; set; }

        /// <summary>Instance state (age, cooking, fluid, wear, bag contents); null for plain items and in older saves.</summary>
        public ItemStateDto State { get; set; }
    }

    /// <summary>
    /// Saved <see cref="Afterfall.Domain.Items.ItemState"/>. Every field is optional so a plain value costs nothing in
    /// the file and saves made before item state existed load unchanged.
    /// </summary>
    public sealed class ItemStateDto
    {
        /// <summary>Game hour it was made; null when not recorded.</summary>
        public double? Created { get; set; }

        /// <summary>"Cooked" or "Burnt"; null for raw.</summary>
        public string Cook { get; set; }

        public string Fluid { get; set; }
        public int? FluidMl { get; set; }
        public float? Wet { get; set; }
        public float? Dirt { get; set; }

        /// <summary>What a bag holds, by slot.</summary>
        public List<SlotDto> Contents { get; set; }

        public string Name { get; set; }
        public int? Repairs { get; set; }

        /// <summary>Rounds loaded in a firearm or magazine.</summary>
        public int? Rounds { get; set; }

        /// <summary>The magazine inserted in a firearm.</summary>
        public string Magazine { get; set; }

        public bool? Jammed { get; set; }

        /// <summary>Accessories fitted to a firearm.</summary>
        public List<string> Parts { get; set; }

        /// <summary>0..1 of a light's charge or a fire starter's uses spent.</summary>
        public float? Spent { get; set; }

        /// <summary>A light switched on.</summary>
        public bool? On { get; set; }
    }

    public sealed class InventoryDto
    {
        public long Id { get; set; }
        public string Label { get; set; } = "";
        public int Slots { get; set; }
        public float MaxWeight { get; set; }
        public List<SlotDto> Items { get; set; } = new List<SlotDto>();
        public List<ReservationRecord> Reservations { get; set; } = new List<ReservationRecord>();
    }

    public sealed class MachineDto
    {
        public string RecipeId { get; set; } = "";
        public InventoryDto Input { get; set; }
        public InventoryDto Output { get; set; }
        public InventoryDto Fuel { get; set; }
        public float Progress { get; set; }
        public bool CycleActive { get; set; }
        public float FuelBurnRemaining { get; set; }
        public string Status { get; set; } = "";
        public string StatusDetail { get; set; } = "";
        public bool RequestingPower { get; set; }
        public int CompletedCycles { get; set; }
        public double LastCycleCompletedAt { get; set; }
    }

    public sealed class GeneratorDto
    {
        public InventoryDto Fuel { get; set; }
        public double BufferJoules { get; set; }
        public bool Running { get; set; }
        public float OutputWatts { get; set; }
        public string Status { get; set; } = "";
    }

    public sealed class HeaterDto
    {
        public InventoryDto Fuel { get; set; }
        public float BurnRemaining { get; set; }
        public bool Lit { get; set; }
        public string Status { get; set; } = "";
    }

    public sealed class PowerDto
    {
        public bool Powered { get; set; }
        public string Reason { get; set; } = "";
        public float DemandWatts { get; set; }
    }

    public sealed class StructureDto
    {
        public long Id { get; set; }
        public string DefId { get; set; } = "";
        public Vec3 Position { get; set; }
        public float Yaw { get; set; }
        public string State { get; set; } = "";
        public Dictionary<string, int> Delivered { get; set; } = new Dictionary<string, int>();
        public float WorkDone { get; set; }
        public float Health { get; set; }
        public bool PlayerBuilt { get; set; }
        public string PoiId { get; set; } = "";
        public bool Searched { get; set; }
        public bool DoorOpen { get; set; }
        public bool DoorLocked { get; set; }
        public string LockId { get; set; } = "";
        public string Padlock { get; set; } = "";
        public string PadlockCode { get; set; } = "";
        public bool StorageLocked { get; set; }
        public string SeedKey { get; set; } = "";
        public bool Touched { get; set; }
        public string SourceItem { get; set; } = "";
        public int SourceDurability { get; set; } = -1;

        /// <summary>The state of the item it was set up from (a feed bag's servings eaten, a dish's water); null when fresh.</summary>
        public ItemStateDto SourceState { get; set; }
        public string Finish { get; set; } = "";
        public double CheckedHour { get; set; }
        public double FuseAt { get; set; } = -1.0;
        public double ArmedAt { get; set; }
        public double EndsAt { get; set; } = -1.0;
        public int StorageFilter { get; set; }
        public bool Enabled { get; set; } = true;
        public InventoryDto Storage { get; set; }
        public MachineDto Machine { get; set; }
        public GeneratorDto Generator { get; set; }
        public double? BatteryStoredJoules { get; set; }
        public Afterfall.Domain.Farming.CropState Crop { get; set; }
        public HeaterDto Heater { get; set; }
        public PowerDto Power { get; set; }
    }

    public sealed class PlayerDto
    {
        public long Id { get; set; }
        public Vec3 Position { get; set; }
        public float Yaw { get; set; }
        public SurvivalState Vitals { get; set; }
        public InventoryDto Inventory { get; set; }

        /// <summary>What the survivor wears (absent in saves from before clothing could be worn).</summary>
        public InventoryDto Worn { get; set; }
        public List<CraftJob> Crafting { get; set; } = new List<CraftJob>();
        public int SelectedHotbar { get; set; }
        public long SpawnStructureId { get; set; }
        public Vec3 WorldSpawn { get; set; }
        public int Deaths { get; set; }
        public double NextActionTime { get; set; }

        /// <summary>The vehicle the survivor was driving (0 on foot).</summary>
        public long VehicleId { get; set; }

        /// <summary>A read in progress (absent when not reading, and in saves from before reading).</summary>
        public ReadingState Reading { get; set; }
    }

    /// <summary>A head of livestock (<c>AnimalState</c>).</summary>
    public sealed class AnimalDto
    {
        public long Id { get; set; }
        public string Kind { get; set; } = "";
        public string Name { get; set; } = "";
        public string SeedKey { get; set; } = "";
        public Vec3 Position { get; set; }
        public float Yaw { get; set; }
        public Vec3 Home { get; set; }
        public bool Kept { get; set; }
        public bool Led { get; set; }
        public string Leash { get; set; } = "";
        public string BowTie { get; set; } = "";
        public float Fed { get; set; } = 1f;
        public float Watered { get; set; } = 1f;
        public float Fleece { get; set; }
        public double NeglectHours { get; set; }
        public string Activity { get; set; } = "";
        public Vec3 MoveTarget { get; set; }
        public long Target { get; set; }
        public double Until { get; set; }
        public int Steps { get; set; }
    }

    public sealed class VehicleDto
    {
        public long Id { get; set; }
        public string DefId { get; set; } = "";
        public Vec3 Position { get; set; }
        public float Yaw { get; set; }
        public int Paint { get; set; }
        public float Fuel { get; set; }
        public float Engine { get; set; }
        public float Body { get; set; }
        public float Tyres { get; set; }
        public float Battery { get; set; }
        public bool Locked { get; set; }
        public string LockId { get; set; } = "";
        public bool KeyInIgnition { get; set; }
        public bool Hotwired { get; set; }
        public bool WindowBroken { get; set; }
        public bool EngineOn { get; set; }
        public int DoorsOpen { get; set; }
        public bool TrunkOpen { get; set; }
        public bool HoodOpen { get; set; }
        public bool GloveboxOpen { get; set; }
        public bool Known { get; set; }
        public bool Claimed { get; set; }
        public double OdometerMetres { get; set; }
        public bool DebugSpawned { get; set; }
        public string SeedKey { get; set; } = "";
        public InventoryDto Storage { get; set; }

        /// <summary>Null in saves from before gloveboxes (an empty one is made on load).</summary>
        public InventoryDto Glovebox { get; set; }

        /// <summary>Parts fitted in remembered slots (slot → item id); null when none (and in saves from before vehicle parts).</summary>
        public Dictionary<string, string> Fitted { get; set; }

        public bool LightbarOn { get; set; }
        public string Charger { get; set; } = "";
        public long ChargingFrom { get; set; }

        /// <summary>The vehicle this one is hitched behind (0: none), the tow chain item on the hitch and its durability.</summary>
        public long TowedBy { get; set; }
        public string TowChain { get; set; } = "";
        public int TowChainDurability { get; set; }
    }

    public sealed class NodeDto
    {
        public long Id { get; set; }
        public string DefId { get; set; } = "";
        public Vec3 Position { get; set; }
        public float Yaw { get; set; }
        public float Scale { get; set; }
        public int Remaining { get; set; }
        public bool Depleted { get; set; }
        public double RespawnAt { get; set; }
        public string SeedKey { get; set; } = "";

        /// <summary>A fuel pump's litres left (null: never used, or a save from before pumps held fuel).</summary>
        public float? FuelLitres { get; set; }
    }

    public sealed class DropDto
    {
        public long Id { get; set; }
        public Vec3 Position { get; set; }
        public InventoryDto Contents { get; set; }
        public string Label { get; set; } = "";
        public bool IsBelongings { get; set; }
    }

    public sealed class ZombieDto
    {
        public long Id { get; set; }
        public string Archetype { get; set; } = "";
        public Vec3 Position { get; set; }
        public float Yaw { get; set; }
        public float Health { get; set; }
        public ZombieMode Mode { get; set; }
        public Vec3 Home { get; set; }
        public Vec3 MoveTarget { get; set; }
        public Vec3 LastKnownTarget { get; set; }
        public float TimeSinceSeen { get; set; }
        public float DeadTime { get; set; }
        public float AttackCooldown { get; set; }
        public float ModeTime { get; set; }
        public float IdleTimer { get; set; }
    }

    public sealed class ColonistDto
    {
        public long Id { get; set; }
        public string Name { get; set; } = "";
        public bool Recruited { get; set; }
        public Vec3 Position { get; set; }
        public float Yaw { get; set; }
        public SurvivalState Vitals { get; set; }
        public InventoryDto Carry { get; set; }
        public Dictionary<string, float> Skills { get; set; } = new Dictionary<string, float>();
        public Dictionary<string, int> Work { get; set; } = new Dictionary<string, int>();
        public long CurrentJob { get; set; }
        public string Activity { get; set; } = "";
        public string Status { get; set; } = "";
        public long HomeBed { get; set; }
        public Vec3 MoveTarget { get; set; }
        public bool HasMoveTarget { get; set; }
        public float Morale { get; set; }
        public bool Striking { get; set; }
        public List<MoraleMemoryDto> MoraleMemories { get; set; } = new List<MoraleMemoryDto>();
        public double NextAssignAt { get; set; }
        public List<string> RecentFailures { get; set; } = new List<string>();

        /// <summary>Survivors met in the world: their layout key, what they ask for and their story (older saves: empty).</summary>
        public string SeedKey { get; set; } = "";
        public string WantsItem { get; set; } = "";
        public int WantsCount { get; set; }
        public string Story { get; set; } = "";

        /// <summary>A survivor's hideout or a leaving colonist's destination; hours on strike; leaving (older saves: none).</summary>
        public Vec3 Anchor { get; set; }
        public bool Anchored { get; set; }
        public bool HeardOnRadio { get; set; }
        public float MiserableHours { get; set; }
        public bool Leaving { get; set; }
    }

    public sealed class MoraleMemoryDto
    {
        public string Reason { get; set; } = "";
        public float Amount { get; set; }
        public double Until { get; set; }
    }

    public sealed class JobDto
    {
        public long Id { get; set; }
        public string Type { get; set; } = "";
        public int Priority { get; set; }
        public string State { get; set; } = "";
        public long Assignee { get; set; }
        public string Description { get; set; } = "";
        public string FailureReason { get; set; } = "";
        public double CreatedAt { get; set; }
        public long TargetStructure { get; set; }
        public long SourceInventory { get; set; }
        public long DestinationInventory { get; set; }
        public string ItemId { get; set; } = "";
        public int Quantity { get; set; }
        public string Stage { get; set; } = "";
        public long SourceToken { get; set; }
        public long DestinationToken { get; set; }
        public bool DeliverToBlueprint { get; set; }
        public string Farm { get; set; } = "";
        public long TargetNode { get; set; }
        public float Progress { get; set; }
        public int Harvests { get; set; }
        public long Patient { get; set; }
    }

    public sealed class WorkZoneDto
    {
        public long Id { get; set; }
        public Vec3 Center { get; set; }
        public float Radius { get; set; }
        public string Gather { get; set; } = "";
    }

    public sealed class JournalEntryDto
    {
        public string Subject { get; set; } = "";
        public string Book { get; set; } = "";
        public int Day { get; set; }
        public List<string> Recipes { get; set; } = new List<string>();
    }

    public sealed class WorldDto
    {
        public int Seed { get; set; }
        public GameSettings Settings { get; set; }
        public double ElapsedSeconds { get; set; }
        public double DayLengthSeconds { get; set; }
        public double StartTimeOfDay { get; set; }
        public long NextId { get; set; }
        public ulong RngState { get; set; }
        // Per-system random streams; 0 (saves written before they were stored) keeps the seeded start.
        public ulong SessionRngState { get; set; }
        public ulong ZombieRngState { get; set; }
        public ulong ThreatRngState { get; set; }
        public ulong FarmRngState { get; set; }
        public ulong WeatherRngState { get; set; }
        public Dictionary<string, double> TickPhases { get; set; }
        public double ColonyNextPlanAt { get; set; }
        public int PadlocksFitted { get; set; }
        public PlayerDto Player { get; set; }
        public List<StructureDto> Structures { get; set; } = new List<StructureDto>();
        public List<long[]> PowerLinks { get; set; } = new List<long[]>();
        public List<NodeDto> Nodes { get; set; } = new List<NodeDto>();
        public List<DropDto> Drops { get; set; } = new List<DropDto>();
        public List<ZombieDto> Zombies { get; set; } = new List<ZombieDto>();
        public List<ColonistDto> Colonists { get; set; } = new List<ColonistDto>();
        public List<JobDto> Jobs { get; set; } = new List<JobDto>();
        public List<WorkZoneDto> WorkZones { get; set; } = new List<WorkZoneDto>();
        public List<string> UnlockedTechs { get; set; } = new List<string>();
        public Dictionary<string, int> TechProgress { get; set; } = new Dictionary<string, int>();

        /// <summary>Index of the story chapter being played (saves from before the story start it at the first).</summary>
        public int StoryChapter { get; set; }
        public bool StoryAnnounced { get; set; }

        /// <summary>The journal's entries in the order they were written (absent in saves from before the journal).</summary>
        public List<JournalEntryDto> Journal { get; set; } = new List<JournalEntryDto>();

        /// <summary>Explored cells as a base64 bitset.</summary>
        public string ExploredCells { get; set; } = "";

        /// <summary>Chunks of a chunked world that have been seeded (see WorldState.SeededChunks).</summary>
        public List<long> SeededChunks { get; set; } = new List<long>();

        /// <summary>Seeded chunks whose untouched fittings are dropped (see WorldState.DormantChunks).</summary>
        public List<long> DormantChunks { get; set; } = new List<long>();

        /// <summary>Seeded floors of city buildings (see WorldState.SeededFloors).</summary>
        public List<string> SeededFloors { get; set; } = new List<string>();

        public List<string> DiscoveredPois { get; set; } = new List<string>();
        public ThreatState Threat { get; set; }

        /// <summary>Null in saves made before weather existed: the weather then starts afresh.</summary>
        public Afterfall.Domain.Weather.WeatherState Weather { get; set; }

        public PlaythroughMetrics Metrics { get; set; }

        public NavigationDto Navigation { get; set; }

        public List<VehicleDto> Vehicles { get; set; } = new List<VehicleDto>();

        /// <summary>Livestock (null in saves made before there was any: the world's are seeded on load).</summary>
        public List<AnimalDto> Animals { get; set; } = new List<AnimalDto>();
    }

    public sealed class SaveFile
    {
        public int SchemaVersion { get; set; }
        public SaveHeader Header { get; set; }
        public WorldDto World { get; set; }
    }
}
