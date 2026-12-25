using System;
using System.Collections.Generic;
using Afterfall.Core;
using Afterfall.Domain.AI;
using Afterfall.Domain.Colony;
using Afterfall.Domain.Construction;
using Afterfall.Domain.Content;
using Afterfall.Domain.Industry;
using Afterfall.Domain.Items;
using Afterfall.Domain.Power;
using Afterfall.Domain.Weather;
using Afterfall.Domain.World;

namespace Afterfall.Persistence
{
    /// <summary>Explicit, field-by-field mapping between the runtime world and the save schema.</summary>
    public static class WorldStateMapper
    {
        // ================================================================== to DTO

        public static WorldDto ToDto(WorldState w)
        {
            var dto = new WorldDto
            {
                Seed = w.Seed,
                Settings = w.Settings,
                ElapsedSeconds = w.Clock.ElapsedSeconds,
                DayLengthSeconds = w.Clock.DayLengthSeconds,
                StartTimeOfDay = w.Clock.StartTimeOfDay,
                NextId = w.Ids.NextValue,
                RngState = w.Rng.State,
                SessionRngState = w.SessionRng.State,
                ZombieRngState = w.ZombieRng.State,
                ThreatRngState = w.ThreatRng.State,
                FarmRngState = w.FarmRng.State,
                WeatherRngState = w.WeatherRng.State,
                TickPhases = new Dictionary<string, double>(w.TickPhases),
                ColonyNextPlanAt = w.ColonyNextPlanAt,
                PadlocksFitted = w.PadlocksFitted,
                Player = ToDto(w.Player),
                Threat = w.Threat,
                Weather = w.Weather,
                Metrics = w.Metrics,
                ExploredCells = PackBits(w.Exploration.Revealed)
            };
            foreach (EntityId id in w.SortedStructureIds()) dto.Structures.Add(ToDto(w.Structures[id]));
            foreach (PowerLink l in w.PowerLinks) dto.PowerLinks.Add(new[] { l.A.Value, l.B.Value });
            foreach (ResourceNodeState n in Sorted(w.ResourceNodes))
            {
                // A keyed node nobody has touched is remade from the layout when its chunk is near again.
                if (!string.IsNullOrEmpty(n.SeedKey) && !n.Touched && !n.Depleted) continue;
                dto.Nodes.Add(new NodeDto { Id = n.Id.Value, DefId = n.DefId, Position = n.Position, Yaw = n.Yaw, Scale = n.Scale, Remaining = n.RemainingHarvests, Depleted = n.Depleted, RespawnAt = n.RespawnAt, SeedKey = n.SeedKey ?? "", FuelLitres = n.FuelLitres >= 0f ? n.FuelLitres : (float?)null });
            }
            dto.SeededChunks.AddRange(w.SeededChunks);
            dto.SeededChunks.Sort();
            dto.DormantChunks.AddRange(w.DormantChunks);
            dto.DormantChunks.Sort();
            dto.SeededFloors.AddRange(w.SeededFloors);
            dto.SeededFloors.Sort(StringComparer.Ordinal);
            foreach (WorldDrop d in Sorted(w.Drops))
                dto.Drops.Add(new DropDto { Id = d.Id.Value, Position = d.Position, Contents = ToDto(d.Contents), Label = d.Label, IsBelongings = d.IsBelongings });
            foreach (ZombieState z in Sorted(w.Zombies))
            {
                dto.Zombies.Add(new ZombieDto
                {
                    Id = z.Id.Value, Archetype = z.Archetype, Position = z.Position, Yaw = z.Yaw, Health = z.Health, Mode = z.Mode,
                    Home = z.Home, MoveTarget = z.MoveTarget, LastKnownTarget = z.LastKnownTarget, TimeSinceSeen = z.TimeSinceSeen, DeadTime = z.DeadTime,
                    AttackCooldown = z.AttackCooldown, ModeTime = z.ModeTime, IdleTimer = z.IdleTimer
                });
            }
            foreach (ColonistState c in Sorted(w.Colonists))
            {
                var cd = new ColonistDto
                {
                    Id = c.Id.Value, Name = c.Name, Recruited = c.Recruited, Position = c.Position, Yaw = c.Yaw, Vitals = c.Vitals, Carry = ToDto(c.Carry),
                    CurrentJob = c.CurrentJob.Value, Activity = c.Activity.ToString(), Status = c.Status, HomeBed = c.HomeBed.Value,
                    MoveTarget = c.MoveTarget, HasMoveTarget = c.HasMoveTarget, Morale = c.Morale, NextAssignAt = c.NextAssignAt, RecentFailures = new List<string>(c.RecentFailures),
                    Striking = c.Striking, SeedKey = c.SeedKey, WantsItem = c.WantsItem, WantsCount = c.WantsCount, Story = c.Story,
                    Anchor = c.Anchor, Anchored = c.Anchored, MiserableHours = c.MiserableHours, Leaving = c.Leaving, HeardOnRadio = c.HeardOnRadio
                };
                foreach (MoraleMemory m in c.MoraleMemories) cd.MoraleMemories.Add(new MoraleMemoryDto { Reason = m.Reason, Amount = m.Amount, Until = m.Until });
                foreach (KeyValuePair<JobType, float> kv in c.Skills) cd.Skills[kv.Key.ToString()] = kv.Value;
                foreach (KeyValuePair<JobType, int> kv in c.Work.Priorities) cd.Work[kv.Key.ToString()] = kv.Value;
                dto.Colonists.Add(cd);
            }
            foreach (Job j in Sorted(w.Jobs))
            {
                dto.Jobs.Add(new JobDto
                {
                    Id = j.Id.Value, Type = j.Type.ToString(), Priority = j.Priority, State = j.State.ToString(), Assignee = j.AssigneeId.Value,
                    Description = j.Description, FailureReason = j.FailureReason, CreatedAt = j.CreatedAt, TargetStructure = j.TargetStructure.Value,
                    SourceInventory = j.SourceInventory.Value, DestinationInventory = j.DestinationInventory.Value, ItemId = j.ItemId, Quantity = j.Quantity,
                    Stage = j.Stage.ToString(), SourceToken = j.SourceToken.Id, DestinationToken = j.DestinationToken.Id, DeliverToBlueprint = j.DeliverToBlueprint,
                    Farm = j.Farm.ToString(), TargetNode = j.TargetNode.Value, Progress = j.Progress, Harvests = j.Harvests, Patient = j.Patient.Value
                });
            }
            foreach (WorkZone z in Sorted(w.WorkZones))
                dto.WorkZones.Add(new WorkZoneDto { Id = z.Id.Value, Center = z.Center, Radius = z.Radius, Gather = z.Gather.ToString() });
            dto.UnlockedTechs.AddRange(w.Tech.Unlocked);
            dto.UnlockedTechs.Sort(StringComparer.Ordinal);
            foreach (KeyValuePair<string, int> kv in w.Tech.Progress) dto.TechProgress[kv.Key] = kv.Value;
            dto.StoryChapter = w.Story.Chapter;
            dto.StoryAnnounced = w.Story.Announced;
            foreach (Afterfall.Domain.Story.JournalEntry e in w.Journal.Entries)
                dto.Journal.Add(new JournalEntryDto { Subject = e.Subject, Book = e.Book, Day = e.Day, Recipes = new List<string>(e.Recipes) });
            dto.DiscoveredPois.AddRange(w.Exploration.DiscoveredPois);
            dto.DiscoveredPois.Sort(StringComparer.Ordinal);
            foreach (Afterfall.Domain.Vehicles.VehicleState v in Sorted(w.Vehicles))
            {
                dto.Vehicles.Add(new VehicleDto
                {
                    Id = v.Id.Value, DefId = v.DefId, Position = v.Position, Yaw = v.Yaw, Paint = v.Paint, Fuel = v.Fuel,
                    Engine = v.Engine, Body = v.Body, Tyres = v.Tyres, Battery = v.Battery, Locked = v.Locked, LockId = v.LockId,
                    KeyInIgnition = v.KeyInIgnition, Hotwired = v.Hotwired, WindowBroken = v.WindowBroken, EngineOn = v.EngineOn,
                    DoorsOpen = v.DoorsOpen, TrunkOpen = v.TrunkOpen, HoodOpen = v.HoodOpen, GloveboxOpen = v.GloveboxOpen, Known = v.Known, Claimed = v.Claimed, OdometerMetres = v.OdometerMetres,
                    DebugSpawned = v.DebugSpawned, SeedKey = v.SeedKey, Storage = ToDto(v.Storage), Glovebox = v.Glovebox != null ? ToDto(v.Glovebox) : null,
                    Fitted = v.Fitted != null && v.Fitted.Count > 0 ? new Dictionary<string, string>(v.Fitted, StringComparer.Ordinal) : null,
                    LightbarOn = v.LightbarOn, Charger = v.Charger ?? "", ChargingFrom = v.ChargingFrom.Value,
                    TowedBy = v.TowedBy.Value, TowChain = v.TowChain ?? "", TowChainDurability = v.TowChainDurability
                });
            }
            foreach (Afterfall.Domain.Animals.AnimalState a in Sorted(w.Animals))
                dto.Animals.Add(new AnimalDto
                {
                    Id = a.Id.Value, Kind = a.Kind, Name = a.Name, SeedKey = a.SeedKey, Position = a.Position, Yaw = a.Yaw, Home = a.Home, Kept = a.Kept, Led = a.Led,
                    Leash = a.Leash, BowTie = a.BowTie, Fed = a.Fed, Watered = a.Watered, Fleece = a.Fleece, NeglectHours = a.NeglectHours,
                    Activity = a.Activity.ToString(), MoveTarget = a.MoveTarget, Target = a.Target.Value, Until = a.Until, Steps = a.Steps
                });
            MapNavigation nav = w.Navigation;
            dto.Navigation = new NavigationDto { HasWaypoint = nav.HasWaypoint, Waypoint = nav.Waypoint, WaypointLabel = nav.WaypointLabel };
            foreach (MapMarker m in nav.Markers)
                dto.Navigation.Markers.Add(new MapMarkerDto { Id = m.Id.Value, Name = m.Name, Position = m.Position, Kind = m.Kind.ToString() });
            return dto;
        }

        private static PlayerDto ToDto(PlayerState p)
        {
            if (p == null) return null;
            return new PlayerDto
            {
                Id = p.Id.Value,
                Position = p.Position,
                Yaw = p.Yaw,
                Vitals = p.Vitals,
                Inventory = ToDto(p.Inventory),
                Worn = p.Worn == null ? null : ToDto(p.Worn),
                Reading = p.Reading == null ? null : new ReadingState { ItemId = p.Reading.ItemId, Minutes = p.Reading.Minutes },
                Crafting = new List<Domain.Crafting.CraftJob>(p.Crafting.Jobs),
                SelectedHotbar = p.SelectedHotbar,
                SpawnStructureId = p.SpawnStructureId.Value,
                WorldSpawn = p.WorldSpawn,
                Deaths = p.Deaths,
                NextActionTime = p.NextActionTime,
                VehicleId = p.VehicleId.Value
            };
        }

        private static StructureDto ToDto(Structure s)
        {
            var dto = new StructureDto
            {
                Id = s.Id.Value,
                DefId = s.DefId,
                Position = s.Position,
                Yaw = s.Yaw,
                State = s.State.ToString(),
                WorkDone = s.WorkDone,
                Health = s.Health,
                PlayerBuilt = s.PlayerBuilt,
                PoiId = s.PoiId,
                Searched = s.Searched,
                DoorOpen = s.DoorOpen,
                DoorLocked = s.DoorLocked,
                LockId = s.LockId,
                Padlock = s.Padlock ?? "",
                PadlockCode = s.PadlockCode ?? "",
                StorageLocked = s.StorageLocked,
                SeedKey = s.SeedKey,
                Touched = s.Touched,
                SourceItem = s.SourceItem ?? "",
                SourceDurability = s.SourceDurability,
                SourceState = ToDto(s.SourceState),
                Finish = s.Finish ?? "",
                CheckedHour = s.CheckedHour,
                FuseAt = s.FuseAt,
                ArmedAt = s.ArmedAt,
                EndsAt = s.EndsAt,
                StorageFilter = s.StorageFilter,
                Enabled = s.Enabled,
                Storage = ToDto(s.Storage)
            };
            foreach (KeyValuePair<string, int> kv in s.Delivered) dto.Delivered[kv.Key] = kv.Value;
            if (s.Machine != null)
            {
                MachineState m = s.Machine;
                dto.Machine = new MachineDto
                {
                    RecipeId = m.RecipeId, Input = ToDto(m.Input), Output = ToDto(m.Output), Fuel = ToDto(m.Fuel), Progress = m.Progress,
                    CycleActive = m.CycleActive, FuelBurnRemaining = m.FuelBurnRemaining, Status = m.Status.ToString(), StatusDetail = m.StatusDetail,
                    RequestingPower = m.RequestingPower, CompletedCycles = m.CompletedCycles, LastCycleCompletedAt = m.LastCycleCompletedAt
                };
            }
            if (s.Generator != null)
            {
                dto.Generator = new GeneratorDto
                {
                    Fuel = ToDto(s.Generator.Fuel), BufferJoules = s.Generator.BufferJoules, Running = s.Generator.Running,
                    OutputWatts = s.Generator.OutputWatts, Status = s.Generator.Status
                };
            }
            if (s.Battery != null) dto.BatteryStoredJoules = s.Battery.StoredJoules;
            if (s.Crop != null)
                dto.Crop = new Afterfall.Domain.Farming.CropState
                {
                    SeedId = s.Crop.SeedId, Growth = s.Crop.Growth, Water = s.Crop.Water, Irrigated = s.Crop.Irrigated,
                    Fertilized = s.Crop.Fertilized, Protected = s.Crop.Protected, Mulched = s.Crop.Mulched, LastSeedId = s.Crop.LastSeedId
                };
            if (s.Heater != null) dto.Heater = new HeaterDto { Fuel = ToDto(s.Heater.Fuel), BurnRemaining = s.Heater.BurnRemaining, Lit = s.Heater.Lit, Status = s.Heater.Status };
            if (s.Power != null) dto.Power = new PowerDto { Powered = s.Power.Powered, Reason = s.Power.Reason, DemandWatts = s.Power.DemandWatts };
            return dto;
        }

        public static InventoryDto ToDto(Inventory inv)
        {
            if (inv == null) return null;
            var dto = new InventoryDto { Id = inv.Id.Value, Label = inv.Label, Slots = inv.SlotCount, MaxWeight = inv.MaxWeight };
            for (int i = 0; i < inv.SlotCount; i++)
            {
                ItemStack st = inv.GetSlot(i);
                if (!st.IsEmpty) dto.Items.Add(ToSlotDto(i, st));
            }
            foreach (ReservationRecord r in inv.Reservations)
                dto.Reservations.Add(new ReservationRecord { Id = r.Id, Kind = r.Kind, ItemId = r.ItemId, Quantity = r.Quantity });
            dto.Reservations.Sort((a, b) => a.Id.CompareTo(b.Id));
            return dto;
        }

        // ================================================================== from DTO

        public static WorldState FromDto(WorldDto dto, ContentDatabase content, List<string> warnings)
        {
            var clock = new SimulationClock(dto.DayLengthSeconds, dto.ElapsedSeconds, dto.StartTimeOfDay);
            GameSettings settings = dto.Settings ?? GameSettings.FromPreset(DifficultyPreset.Survival);
            WorldLayout layout = WorldGenerator.Generate(dto.Seed, settings.WorldVersion, settings.BasinParcelRevision);
            var w = new WorldState(dto.Seed, settings, clock, new IdAllocator(dto.NextId), layout.Size);
            w.Rng.State = dto.RngState;
            if (dto.SessionRngState != 0) w.SessionRng.State = dto.SessionRngState;
            if (dto.ZombieRngState != 0) w.ZombieRng.State = dto.ZombieRngState;
            if (dto.ThreatRngState != 0) w.ThreatRng.State = dto.ThreatRngState;
            if (dto.FarmRngState != 0) w.FarmRng.State = dto.FarmRngState;
            if (dto.WeatherRngState != 0) w.WeatherRng.State = dto.WeatherRngState;
            foreach (KeyValuePair<string, double> kv in dto.TickPhases ?? new Dictionary<string, double>()) w.TickPhases[kv.Key] = kv.Value;
            w.ColonyNextPlanAt = dto.ColonyNextPlanAt;
            w.PadlocksFitted = dto.PadlocksFitted;
            w.Layout = layout;

            if (dto.Player != null)
            {
                PlayerDto pd = dto.Player;
                var p = new PlayerState
                {
                    Id = new EntityId(pd.Id),
                    Position = pd.Position,
                    Yaw = pd.Yaw,
                    Vitals = pd.Vitals ?? new Domain.Survival.SurvivalState(),
                    SelectedHotbar = pd.SelectedHotbar,
                    SpawnStructureId = new EntityId(pd.SpawnStructureId),
                    WorldSpawn = pd.WorldSpawn,
                    Deaths = pd.Deaths,
                    NextActionTime = pd.NextActionTime,
                    VehicleId = new EntityId(pd.VehicleId)
                };
                p.Inventory = FromDto(pd.Inventory, content, null, warnings) ?? new Inventory(w.Ids.Allocate(), content.Items, PlayerState.BackpackSlots, PlayerState.CarryMaxKg, null, "Backpack");
                foreach (var job in pd.Crafting ?? new List<Domain.Crafting.CraftJob>())
                {
                    if (content.Recipe(job.RecipeId) != null) p.Crafting.Jobs.Add(job);
                    else warnings?.Add($"Dropped crafting job for unknown recipe '{job.RecipeId}'.");
                }
                w.Player = p;
                w.Ids.EnsureAbove(p.Id);
                w.RegisterInventory(p.Inventory, p.Id);
                p.Worn = pd.Worn == null ? null : FromDto(pd.Worn, content, null, warnings);
                if (p.Worn != null) w.RegisterInventory(p.Worn, p.Id);
                // A read of an item the content no longer has is dropped rather than kept dangling.
                p.Reading = pd.Reading != null && content.Items.Contains(pd.Reading.ItemId)
                    ? new ReadingState { ItemId = pd.Reading.ItemId, Minutes = Math.Max(0f, pd.Reading.Minutes) } : null;
            }

            foreach (StructureDto sd in dto.Structures)
            {
                BuildingDefinition def = content.Building(sd.DefId);
                if (def == null)
                {
                    warnings?.Add($"Skipped structure {sd.Id}: unknown building '{sd.DefId}'.");
                    continue;
                }
                var s = new Structure
                {
                    Id = new EntityId(sd.Id),
                    DefId = sd.DefId,
                    Position = sd.Position,
                    Yaw = sd.Yaw,
                    State = Enum.TryParse(sd.State, out StructureState st) ? st : StructureState.Blueprint,
                    WorkDone = sd.WorkDone,
                    Health = sd.Health,
                    PlayerBuilt = sd.PlayerBuilt,
                    PoiId = sd.PoiId ?? "",
                    Searched = sd.Searched,
                    DoorOpen = sd.DoorOpen,
                    DoorLocked = sd.DoorLocked,
                    LockId = sd.LockId ?? "",
                    Padlock = sd.Padlock ?? "",
                    PadlockCode = sd.PadlockCode ?? "",
                    StorageLocked = sd.StorageLocked,
                    SeedKey = sd.SeedKey ?? "",
                    Touched = sd.Touched,
                    SourceItem = sd.SourceItem ?? "",
                    SourceDurability = sd.SourceDurability,
                    SourceState = FromDto(sd.SourceState, content, warnings, "a structure's " + (sd.SourceItem ?? "item"), 0),
                    Finish = sd.Finish ?? "",
                    CheckedHour = sd.CheckedHour,
                    FuseAt = sd.FuseAt,
                    ArmedAt = sd.ArmedAt,
                    EndsAt = sd.EndsAt,
                    StorageFilter = sd.StorageFilter,
                    Enabled = sd.Enabled
                };
                foreach (KeyValuePair<string, int> kv in sd.Delivered ?? new Dictionary<string, int>())
                    if (content.Items.Contains(kv.Key) && kv.Value > 0) s.Delivered[kv.Key] = kv.Value;

                if (s.IsComplete)
                {
                    var ids = new Dictionary<string, long>
                    {
                        ["storage"] = sd.Storage?.Id ?? 0,
                        ["input"] = sd.Machine?.Input?.Id ?? 0,
                        ["output"] = sd.Machine?.Output?.Id ?? 0,
                        ["fuel"] = sd.Machine?.Fuel?.Id ?? 0,
                        ["generator_fuel"] = sd.Generator?.Fuel?.Id ?? 0,
                        ["heater_fuel"] = sd.Heater?.Fuel?.Id ?? 0
                    };
                    StructureFactory.InitializeComponents(content, s, role => ids.TryGetValue(role, out long v) && v > 0 ? new EntityId(v) : w.Ids.Allocate());
                    Fill(s.Storage, sd.Storage, content, warnings);
                    if (s.Machine != null && sd.Machine != null)
                    {
                        MachineDto md = sd.Machine;
                        Fill(s.Machine.Input, md.Input, content, warnings);
                        Fill(s.Machine.Output, md.Output, content, warnings);
                        Fill(s.Machine.Fuel, md.Fuel, content, warnings);
                        s.Machine.RecipeId = content.Recipe(md.RecipeId) != null ? md.RecipeId : "";
                        s.Machine.Progress = md.Progress;
                        s.Machine.CycleActive = md.CycleActive && s.Machine.RecipeId.Length > 0;
                        s.Machine.FuelBurnRemaining = md.FuelBurnRemaining;
                        s.Machine.Status = Enum.TryParse(md.Status, out MachineStatus ms) ? ms : MachineStatus.Idle;
                        s.Machine.StatusDetail = md.StatusDetail ?? "";
                        s.Machine.RequestingPower = md.RequestingPower;
                        s.Machine.CompletedCycles = md.CompletedCycles;
                        s.Machine.LastCycleCompletedAt = md.LastCycleCompletedAt;
                    }
                    if (s.Generator != null && sd.Generator != null)
                    {
                        Fill(s.Generator.Fuel, sd.Generator.Fuel, content, warnings);
                        s.Generator.BufferJoules = sd.Generator.BufferJoules;
                        s.Generator.Running = sd.Generator.Running;
                        s.Generator.OutputWatts = sd.Generator.OutputWatts;
                        s.Generator.Status = sd.Generator.Status ?? "";
                    }
                    if (s.Battery != null && sd.BatteryStoredJoules.HasValue) s.Battery.StoredJoules = sd.BatteryStoredJoules.Value;
                    if (s.Crop != null && sd.Crop != null)
                    {
                        s.Crop.SeedId = content.Items.Contains(sd.Crop.SeedId) ? sd.Crop.SeedId : "";
                        s.Crop.Growth = sd.Crop.Growth;
                        s.Crop.Water = sd.Crop.Water;
                        s.Crop.Irrigated = sd.Crop.Irrigated;
                        s.Crop.Fertilized = sd.Crop.Fertilized;
                        s.Crop.Protected = sd.Crop.Protected;
                        s.Crop.Mulched = sd.Crop.Mulched;
                        s.Crop.LastSeedId = content.Items.Contains(sd.Crop.LastSeedId ?? "") ? sd.Crop.LastSeedId : "";
                        if (string.IsNullOrEmpty(s.Crop.LastSeedId)) s.Crop.LastSeedId = s.Crop.SeedId;
                    }
                    if (s.Heater != null && sd.Heater != null)
                    {
                        Fill(s.Heater.Fuel, sd.Heater.Fuel, content, warnings);
                        s.Heater.BurnRemaining = Math.Max(0f, sd.Heater.BurnRemaining);
                        s.Heater.Lit = sd.Heater.Lit;
                        s.Heater.Status = sd.Heater.Status ?? "";
                    }
                    if (s.Power != null && sd.Power != null)
                    {
                        s.Power.Powered = sd.Power.Powered;
                        s.Power.Reason = sd.Power.Reason ?? "";
                        s.Power.DemandWatts = sd.Power.DemandWatts;
                    }
                }
                w.AddStructure(s);
            }

            foreach (long[] link in dto.PowerLinks)
            {
                if (link == null || link.Length != 2) continue;
                var a = new EntityId(link[0]);
                var b = new EntityId(link[1]);
                if (w.Structures.ContainsKey(a) && w.Structures.ContainsKey(b) && !w.HasPowerLink(a, b)) w.PowerLinks.Add(new PowerLink(a, b));
            }
            w.MarkPowerTopologyChanged();

            foreach (NodeDto nd in dto.Nodes)
            {
                if (content.Node(nd.DefId) == null)
                {
                    warnings?.Add($"Skipped node {nd.Id}: unknown definition '{nd.DefId}'.");
                    continue;
                }
                w.AddNode(new ResourceNodeState
                {
                    Id = new EntityId(nd.Id), DefId = nd.DefId, Position = nd.Position, Yaw = nd.Yaw, Scale = nd.Scale, RemainingHarvests = nd.Remaining, Depleted = nd.Depleted, RespawnAt = nd.RespawnAt,
                    SeedKey = nd.SeedKey ?? "", Touched = !string.IsNullOrEmpty(nd.SeedKey), FuelLitres = nd.FuelLitres ?? -1f
                });
            }

            foreach (DropDto dd in dto.Drops)
            {
                Inventory inv = FromDto(dd.Contents, content, null, warnings);
                if (inv == null) continue;
                w.AddDrop(new WorldDrop { Id = new EntityId(dd.Id), Position = dd.Position, Contents = inv, Label = dd.Label ?? "", IsBelongings = dd.IsBelongings });
            }

            foreach (ZombieDto zd in dto.Zombies)
            {
                var z = new ZombieState
                {
                    Id = new EntityId(zd.Id), Archetype = zd.Archetype, Position = zd.Position, Yaw = zd.Yaw, Health = zd.Health, Mode = zd.Mode,
                    Home = zd.Home, MoveTarget = zd.MoveTarget, LastKnownTarget = zd.LastKnownTarget, TimeSinceSeen = zd.TimeSinceSeen, DeadTime = zd.DeadTime,
                    AttackCooldown = zd.AttackCooldown, ModeTime = zd.ModeTime, IdleTimer = zd.IdleTimer
                };
                w.Zombies[z.Id] = z;
                w.Ids.EnsureAbove(z.Id);
            }

            foreach (ColonistDto cd in dto.Colonists ?? new List<ColonistDto>())
            {
                var c = new ColonistState
                {
                    Id = new EntityId(cd.Id), Name = cd.Name ?? "", Recruited = cd.Recruited, Position = cd.Position, Yaw = cd.Yaw,
                    Vitals = cd.Vitals ?? new Domain.Survival.SurvivalState(), CurrentJob = new EntityId(cd.CurrentJob),
                    Activity = Enum.TryParse(cd.Activity, out ColonistActivity act) ? act : ColonistActivity.Idle, Status = cd.Status ?? "",
                    HomeBed = new EntityId(cd.HomeBed), MoveTarget = cd.MoveTarget, HasMoveTarget = cd.HasMoveTarget, Morale = cd.Morale, NextAssignAt = cd.NextAssignAt,
                    Striking = cd.Striking, SeedKey = cd.SeedKey ?? "", WantsItem = cd.WantsItem ?? "", WantsCount = cd.WantsCount, Story = cd.Story ?? "",
                    Anchor = cd.Anchor, Anchored = cd.Anchored, MiserableHours = cd.MiserableHours, Leaving = cd.Leaving, HeardOnRadio = cd.HeardOnRadio
                };
                foreach (MoraleMemoryDto m in cd.MoraleMemories ?? new List<MoraleMemoryDto>())
                    c.MoraleMemories.Add(new MoraleMemory { Reason = m.Reason ?? "", Amount = m.Amount, Until = m.Until });
                c.Carry = FromDto(cd.Carry, content, null, warnings) ?? new Inventory(w.Ids.Allocate(), content.Items, ColonySystem.CarrySlots, ColonySystem.CarryKg, null, c.Name + "'s pack");
                foreach (KeyValuePair<string, float> kv in cd.Skills ?? new Dictionary<string, float>())
                    if (Enum.TryParse(kv.Key, out JobType jt)) c.Skills[jt] = kv.Value;
                foreach (KeyValuePair<string, int> kv in cd.Work ?? new Dictionary<string, int>())
                    if (Enum.TryParse(kv.Key, out JobType jt)) c.Work.Priorities[jt] = kv.Value;
                c.RecentFailures.AddRange(cd.RecentFailures ?? new List<string>());
                w.AddColonist(c);
            }
            foreach (JobDto jd in dto.Jobs ?? new List<JobDto>())
            {
                if (!Enum.TryParse(jd.Type, out JobType type)) continue;
                var j = new Job
                {
                    Id = new EntityId(jd.Id), Type = type, Priority = jd.Priority, State = Enum.TryParse(jd.State, out JobState js) ? js : JobState.Failed,
                    AssigneeId = new EntityId(jd.Assignee), Description = jd.Description ?? "", FailureReason = jd.FailureReason ?? "", CreatedAt = jd.CreatedAt,
                    TargetStructure = new EntityId(jd.TargetStructure), SourceInventory = new EntityId(jd.SourceInventory), DestinationInventory = new EntityId(jd.DestinationInventory),
                    ItemId = jd.ItemId ?? "", Quantity = jd.Quantity, Stage = Enum.TryParse(jd.Stage, out HaulStage hs) ? hs : HaulStage.ToSource,
                    SourceToken = jd.SourceToken > 0 ? new ReservationToken(new EntityId(jd.SourceInventory), jd.SourceToken) : default,
                    DestinationToken = jd.DestinationToken > 0 ? new ReservationToken(new EntityId(jd.DestinationInventory), jd.DestinationToken) : default,
                    DeliverToBlueprint = jd.DeliverToBlueprint,
                    Farm = Enum.TryParse(jd.Farm, out FarmAction fa) ? fa : FarmAction.Plant,
                    TargetNode = new EntityId(jd.TargetNode), Progress = jd.Progress, Harvests = jd.Harvests, Patient = new EntityId(jd.Patient)
                };
                w.Jobs[j.Id] = j;
                w.Ids.EnsureAbove(j.Id);
            }

            foreach (WorkZoneDto zd in dto.WorkZones ?? new List<WorkZoneDto>())
            {
                var z = new WorkZone
                {
                    Id = new EntityId(zd.Id), Center = zd.Center,
                    Radius = Math.Max(WorkZone.MinRadius, Math.Min(WorkZone.MaxRadius, zd.Radius)),
                    Gather = Enum.TryParse(zd.Gather, out GatherKinds gk) ? gk : GatherKinds.All
                };
                w.WorkZones[z.Id] = z;
                w.Ids.EnsureAbove(z.Id);
            }

            foreach (string t in dto.UnlockedTechs) w.Tech.Unlocked.Add(t);
            foreach (KeyValuePair<string, int> kv in dto.TechProgress) w.Tech.Progress[kv.Key] = kv.Value;
            w.Story.Chapter = Math.Max(0, dto.StoryChapter);
            w.Story.Announced = dto.StoryAnnounced;
            foreach (JournalEntryDto e in dto.Journal ?? new List<JournalEntryDto>())
            {
                if (string.IsNullOrEmpty(e.Subject) || w.Journal.On(e.Subject) != null) continue;
                var entry = new Afterfall.Domain.Story.JournalEntry { Subject = e.Subject, Book = e.Book ?? "", Day = e.Day };
                foreach (string id in e.Recipes ?? new List<string>())
                    if (content.Recipes.ContainsKey(id)) entry.Recipes.Add(id);
                w.Journal.Entries.Add(entry);
            }
            UnpackBits(dto.ExploredCells, w.Exploration.Revealed);
            foreach (long chunk in dto.SeededChunks ?? new List<long>()) w.SeededChunks.Add(chunk);
            foreach (long chunk in dto.DormantChunks ?? new List<long>()) w.DormantChunks.Add(chunk);
            foreach (string floor in dto.SeededFloors ?? new List<string>()) w.SeededFloors.Add(floor);
            foreach (string poi in dto.DiscoveredPois) w.Exploration.DiscoveredPois.Add(poi);
            if (dto.Threat != null) CopyThreat(dto.Threat, w.Threat);
            if (dto.Weather != null) CopyWeather(dto.Weather, w.Weather);
            if (dto.Metrics != null) CopyMetrics(dto.Metrics, w.Metrics);
            foreach (VehicleDto vd in dto.Vehicles ?? new List<VehicleDto>())
            {
                if (content.Vehicle(vd.DefId) == null)
                {
                    warnings?.Add($"Removed a vehicle of unknown type '{vd.DefId}'.");
                    continue;
                }
                var v = new Afterfall.Domain.Vehicles.VehicleState
                {
                    Id = new EntityId(vd.Id), DefId = vd.DefId, Position = vd.Position, Yaw = vd.Yaw, Paint = vd.Paint, Fuel = vd.Fuel,
                    Engine = vd.Engine, Body = vd.Body, Tyres = vd.Tyres, Battery = vd.Battery, Locked = vd.Locked, LockId = vd.LockId ?? "",
                    KeyInIgnition = vd.KeyInIgnition, Hotwired = vd.Hotwired, WindowBroken = vd.WindowBroken, EngineOn = vd.EngineOn,
                    DoorsOpen = vd.DoorsOpen, TrunkOpen = vd.TrunkOpen, HoodOpen = vd.HoodOpen, GloveboxOpen = vd.GloveboxOpen, Known = vd.Known, Claimed = vd.Claimed, OdometerMetres = vd.OdometerMetres,
                    DebugSpawned = vd.DebugSpawned, SeedKey = vd.SeedKey ?? "",
                    LightbarOn = vd.LightbarOn, Charger = vd.Charger ?? "", ChargingFrom = new EntityId(vd.ChargingFrom),
                    TowedBy = new EntityId(vd.TowedBy), TowChain = vd.TowChain ?? "", TowChainDurability = vd.TowChainDurability
                };
                // Parts that are no longer in the catalogue drop out (the vehicle's own part is back).
                foreach (KeyValuePair<string, string> kv in vd.Fitted ?? new Dictionary<string, string>())
                {
                    if (content.Items.TryGet(kv.Value, out ItemDefinition fittedPart) && fittedPart.VehicleFit != null) v.Fitted[kv.Key] = kv.Value;
                    else warnings?.Add($"A vehicle's fitted '{kv.Value}' is no longer a vehicle part.");
                }
                if (!v.Fitted.ContainsKey(Afterfall.Domain.Vehicles.VehicleFitRules.Lightbar)) v.LightbarOn = false;
                var vdef = content.Vehicle(vd.DefId);
                v.Storage = FromDto(vd.Storage, content, null, warnings) ?? new Inventory(w.Ids.Allocate(), content.Items, vdef.StorageSlots, vdef.StorageMaxWeight, null, vdef.Name + " trunk");
                // Saves from before gloveboxes get an empty one (with a fresh id above every saved one).
                if (vdef.HasGlovebox)
                    v.Glovebox = FromDto(vd.Glovebox, content, InventoryFilter.Small(vdef.GloveboxItemWeight), warnings)
                        ?? new Inventory(w.Ids.Allocate(), content.Items, vdef.GloveboxSlots, vdef.GloveboxMaxWeight, InventoryFilter.Small(vdef.GloveboxItemWeight), vdef.Name + " glovebox");
                Afterfall.Domain.Vehicles.VehicleFitRules.ApplyCapacities(v, vdef, content.Items);
                w.AddVehicle(v);
            }
            if (w.Player != null && w.Player.InVehicle && !w.Vehicles.ContainsKey(w.Player.VehicleId)) w.Player.VehicleId = EntityId.None;
            foreach (AnimalDto ad in dto.Animals ?? new List<AnimalDto>())
            {
                if (Afterfall.Domain.Animals.AnimalKinds.Get(ad.Kind) == null)
                {
                    warnings?.Add($"Removed an animal of unknown kind '{ad.Kind}'.");
                    continue;
                }
                var a = new Afterfall.Domain.Animals.AnimalState
                {
                    Id = new EntityId(ad.Id), Kind = ad.Kind, Name = ad.Name ?? "", SeedKey = ad.SeedKey ?? "", Position = ad.Position, Yaw = ad.Yaw,
                    Home = ad.Home, Kept = ad.Kept, Led = ad.Led, Leash = KnownItem(content, ad.Leash, "leash", warnings), BowTie = KnownItem(content, ad.BowTie, "bow tie", warnings),
                    Fed = ad.Fed, Watered = ad.Watered, Fleece = ad.Fleece, NeglectHours = ad.NeglectHours,
                    Activity = Enum.TryParse(ad.Activity, out Afterfall.Domain.Animals.AnimalActivity act) ? act : Afterfall.Domain.Animals.AnimalActivity.Grazing,
                    MoveTarget = ad.MoveTarget, Target = new EntityId(ad.Target), Until = ad.Until, Steps = ad.Steps
                };
                w.AddAnimal(a);
            }
            // The tower's side of each tow is rebuilt from the towed vehicle's; a tow to a vehicle that is gone is let go.
            foreach (var v in w.Vehicles.Values)
            {
                if (!v.TowedBy.IsValid) continue;
                if (w.Vehicles.TryGetValue(v.TowedBy, out var tower) && tower != v && !tower.Towing.IsValid && !tower.TowedBy.IsValid) tower.Towing = v.Id;
                else
                {
                    // Its chain is put in its trunk.
                    warnings?.Add("A towed vehicle's tower is missing: the tow is let go.");
                    if (!string.IsNullOrEmpty(v.TowChain) && content.Items.TryGet(v.TowChain, out _))
                        v.Storage.TryAdd(v.TowChain, 1, v.TowChainDurability > 0 ? v.TowChainDurability : -1);
                    v.TowedBy = EntityId.None;
                    v.TowChain = "";
                    v.TowChainDurability = 0;
                }
            }
            if (dto.Navigation != null)
            {
                var markers = new List<MapMarker>();
                foreach (MapMarkerDto md in dto.Navigation.Markers ?? new List<MapMarkerDto>())
                {
                    var m = new MapMarker
                    {
                        Id = new EntityId(md.Id), Name = md.Name ?? "", Position = md.Position,
                        Kind = Enum.TryParse(md.Kind, out MarkerKind kind) ? kind : MarkerKind.Custom
                    };
                    markers.Add(m);
                    w.Ids.EnsureAbove(m.Id);
                }
                w.Navigation.Restore(markers, dto.Navigation.HasWaypoint, dto.Navigation.Waypoint, dto.Navigation.WaypointLabel);
            }
            return w;
        }

        public static Inventory FromDto(InventoryDto dto, ContentDatabase content, InventoryFilter filter, List<string> warnings)
        {
            if (dto == null || dto.Slots <= 0) return null;
            var inv = new Inventory(new EntityId(dto.Id), content.Items, dto.Slots, dto.MaxWeight, filter, dto.Label ?? "");
            Fill(inv, dto, content, warnings);
            return inv;
        }

        private static void Fill(Inventory inv, InventoryDto dto, ContentDatabase content, List<string> warnings)
        {
            if (inv == null || dto == null) return;
            foreach (SlotDto s in dto.Items)
            {
                if (s.Index < 0 || s.Index >= inv.SlotCount)
                {
                    warnings?.Add($"Inventory {dto.Id}: slot {s.Index} out of range; item {s.ItemId} x{s.Quantity} moved to a free slot.");
                    int free = inv.FirstEmptySlot();
                    if (free < 0) continue;
                    s.Index = free;
                }
                if (!content.Items.TryGet(s.ItemId, out ItemDefinition def))
                {
                    warnings?.Add($"Inventory {dto.Id}: unknown item '{s.ItemId}' removed.");
                    continue;
                }
                int qty = Math.Max(0, Math.Min(s.Quantity, def.HasDurability ? 1 : def.MaxStack));
                if (qty != s.Quantity) warnings?.Add($"Inventory {dto.Id}: clamped {s.ItemId} from {s.Quantity} to {qty}.");
                if (qty > 0) inv.SetSlotRaw(s.Index, new ItemStack(s.ItemId, qty, s.Durability, s.Tag, FromDto(s.State, content, warnings, $"Inventory {dto.Id} slot {s.Index}", 0)));
            }
            RestoreReservations(inv, dto, content, warnings);
        }

        private static SlotDto ToSlotDto(int index, ItemStack st) =>
            new SlotDto { Index = index, ItemId = st.ItemId, Quantity = st.Quantity, Durability = st.Durability, Tag = st.Tag, State = ToDto(st.State) };

        public static ItemStateDto ToDto(ItemState s)
        {
            if (s == null || s.IsDefault) return null;
            var dto = new ItemStateDto
            {
                Created = s.HasCreated ? s.Created : (double?)null,
                Cook = s.Cook == CookState.Raw ? null : s.Cook.ToString(),
                Fluid = s.Fluid,
                FluidMl = s.HasFluid ? s.FluidMl : (int?)null,
                Wet = s.Wet > 0f ? s.Wet : (float?)null,
                Dirt = s.Dirt > 0f ? s.Dirt : (float?)null,
                Name = s.Name,
                Repairs = s.Repairs > 0 ? s.Repairs : (int?)null,
                Rounds = s.Rounds > 0 ? s.Rounds : (int?)null,
                Magazine = s.Magazine,
                Jammed = s.Jammed ? true : (bool?)null,
                Parts = s.Parts != null ? new List<string>(s.Parts) : null,
                Spent = s.Spent > 0f ? s.Spent : (float?)null,
                On = s.On ? true : (bool?)null
            };
            if (s.HasContents)
            {
                dto.Contents = new List<SlotDto>();
                for (int i = 0; i < s.Contents.Count; i++)
                    if (!s.Contents[i].IsEmpty) dto.Contents.Add(ToSlotDto(i, s.Contents[i]));
            }
            return dto;
        }

        /// <summary>
        /// Restores an item's state. Unknown fluids and items inside a bag are dropped with a warning (content can
        /// change between versions); bags nest at most <see cref="MaxContentDepth"/> deep.
        /// </summary>
        public static ItemState FromDto(ItemStateDto dto, ContentDatabase content, List<string> warnings, string where, int depth)
        {
            if (dto == null) return null;
            CookState cook = CookState.Raw;
            if (!string.IsNullOrEmpty(dto.Cook) && !Enum.TryParse(dto.Cook, out cook))
            {
                warnings?.Add($"{where}: unknown cooking state '{dto.Cook}' treated as raw.");
                cook = CookState.Raw;
            }
            string fluid = dto.Fluid;
            if (!string.IsNullOrEmpty(fluid) && !content.Fluids.ContainsKey(fluid))
            {
                warnings?.Add($"{where}: unknown fluid '{fluid}' emptied out.");
                fluid = null;
            }
            List<ItemStack> contents = null;
            if (dto.Contents != null && dto.Contents.Count > 0)
            {
                if (depth >= MaxContentDepth)
                {
                    warnings?.Add($"{where}: containers nested too deep; inner contents removed.");
                }
                else
                {
                    int size = 0;
                    foreach (SlotDto c in dto.Contents) size = Math.Max(size, c.Index + 1);
                    var slots = new ItemStack[Math.Min(size, MaxContentSlots)];
                    foreach (SlotDto c in dto.Contents)
                    {
                        if (c.Index < 0 || c.Index >= slots.Length || !slots[c.Index].IsEmpty)
                        {
                            warnings?.Add($"{where}: bag slot {c.Index} invalid; {c.ItemId} x{c.Quantity} removed.");
                            continue;
                        }
                        if (!content.Items.TryGet(c.ItemId, out ItemDefinition def))
                        {
                            warnings?.Add($"{where}: unknown item '{c.ItemId}' in a bag removed.");
                            continue;
                        }
                        int qty = Math.Max(0, Math.Min(c.Quantity, def.HasDurability ? 1 : def.MaxStack));
                        if (qty > 0) slots[c.Index] = new ItemStack(c.ItemId, qty, c.Durability, c.Tag, FromDto(c.State, content, warnings, where + "/bag", depth + 1));
                    }
                    contents = new List<ItemStack>(slots);
                }
            }
            // A magazine or accessory that no longer exists is dropped (with its rounds), like unknown items elsewhere.
            string magazine = dto.Magazine;
            int rounds = dto.Rounds ?? 0;
            if (!string.IsNullOrEmpty(magazine) && !content.Items.TryGet(magazine, out _))
            {
                warnings?.Add($"{where}: unknown magazine '{magazine}' and its {rounds} rounds removed.");
                magazine = null;
                rounds = 0;
            }
            List<string> parts = null;
            if (dto.Parts != null)
            {
                parts = new List<string>();
                foreach (string p in dto.Parts)
                {
                    if (!string.IsNullOrEmpty(p) && content.Items.TryGet(p, out _)) parts.Add(p);
                    else warnings?.Add($"{where}: unknown accessory '{p}' removed.");
                }
            }
            return ItemState.Normalize(new ItemState(dto.Created ?? double.NaN, cook, fluid, fluid == null ? 0 : dto.FluidMl ?? 0,
                dto.Wet ?? 0f, dto.Dirt ?? 0f, contents, dto.Name, dto.Repairs ?? 0, rounds, magazine, dto.Jammed ?? false, parts, dto.Spent ?? 0f, dto.On ?? false));
        }

        /// <summary>Bags inside bags: a bag may hold a bag, but that one's contents are its last level.</summary>
        public const int MaxContentDepth = 2;

        private const int MaxContentSlots = 256;

        /// <summary>
        /// Restores reservations that still make sense for the restored contents. A content update can
        /// remove an item or lower its stack size after a save was made; keeping those reservations
        /// would fail validation and lock the player out of the save (and its backup). Dropped
        /// reservations are reported; the jobs holding them fail cleanly on their next step
        /// (they check HasReservation) and are planned again.
        /// </summary>
        private static void RestoreReservations(Inventory inv, InventoryDto dto, ContentDatabase content, List<string> warnings)
        {
            var records = new List<ReservationRecord>(dto.Reservations ?? new List<ReservationRecord>());
            records.Sort((a, b) => (a?.Id ?? 0).CompareTo(b?.Id ?? 0));
            var outgoing = new Dictionary<string, int>();
            foreach (ReservationRecord r in records)
            {
                if (r != null) inv.SkipReservationId(r.Id);
                if (r == null || r.Quantity <= 0 || string.IsNullOrEmpty(r.ItemId) || !content.Items.TryGet(r.ItemId, out _))
                {
                    warnings?.Add($"Inventory {dto.Id}: dropped a reservation for unknown or empty item '{r?.ItemId}'.");
                    continue;
                }
                if (r.Kind == ReservationKind.Outgoing)
                {
                    outgoing.TryGetValue(r.ItemId, out int already);
                    if (already + r.Quantity > inv.Count(r.ItemId))
                    {
                        warnings?.Add($"Inventory {dto.Id}: dropped a reservation of {r.Quantity} {r.ItemId}; only {inv.Count(r.ItemId) - already} unreserved remain.");
                        continue;
                    }
                    outgoing[r.ItemId] = already + r.Quantity;
                }
                inv.RestoreReservation(new ReservationRecord { Id = r.Id, Kind = r.Kind, ItemId = r.ItemId, Quantity = r.Quantity });
            }
        }

        // ================================================================== helpers

        /// <summary>An item id an animal wears, or "" (with a warning) when the catalogue no longer has it.</summary>
        private static string KnownItem(ContentDatabase content, string id, string what, List<string> warnings)
        {
            if (string.IsNullOrEmpty(id)) return "";
            if (content.Items.TryGet(id, out _)) return id;
            warnings?.Add($"An animal's {what} '{id}' is no longer in the catalogue.");
            return "";
        }

        private static List<T> Sorted<T>(Dictionary<EntityId, T> dict)
        {
            var keys = new List<EntityId>(dict.Keys);
            keys.Sort();
            var list = new List<T>(keys.Count);
            foreach (EntityId k in keys) list.Add(dict[k]);
            return list;
        }

        public static string PackBits(bool[] bits)
        {
            var bytes = new byte[(bits.Length + 7) / 8];
            for (int i = 0; i < bits.Length; i++)
                if (bits[i]) bytes[i >> 3] |= (byte)(1 << (i & 7));
            return Convert.ToBase64String(bytes);
        }

        public static void UnpackBits(string packed, bool[] into)
        {
            if (string.IsNullOrEmpty(packed)) return;
            byte[] bytes = Convert.FromBase64String(packed);
            for (int i = 0; i < into.Length && (i >> 3) < bytes.Length; i++)
                into[i] = (bytes[i >> 3] & (1 << (i & 7))) != 0;
        }

        private static void CopyThreat(ThreatState from, ThreatState to)
        {
            to.Heat = from.Heat;
            to.LastNightWarnedDay = from.LastNightWarnedDay;
            to.LastHeatWarningAt = from.LastHeatWarningAt;
            to.SpawnedTotal = from.SpawnedTotal;
            to.PendingRaidAt = from.PendingRaidAt;
            to.PendingRaidOrigin = from.PendingRaidOrigin;
            to.LastRaidAt = from.LastRaidAt;
            to.LastSpawnAt = from.LastSpawnAt;
        }

        private static void CopyWeather(WeatherState from, WeatherState to)
        {
            to.Kind = from.Kind;
            to.PreviousKind = from.PreviousKind;
            to.StartedAt = from.StartedAt;
            to.EndsAt = from.EndsAt;
            to.NextKind = from.NextKind;
            to.ColdSnapStartAt = from.ColdSnapStartAt;
            to.ColdSnapEndAt = from.ColdSnapEndAt;
            to.StormWarnedFor = from.StormWarnedFor;
            to.ColdSnapWarnedFor = from.ColdSnapWarnedFor;
            to.ColdSnapAnnounced = from.ColdSnapAnnounced;
            to.NextStrikeAt = from.NextStrikeAt;
            to.Strikes = from.Strikes;
        }

        private static void CopyMetrics(PlaythroughMetrics from, PlaythroughMetrics to)
        {
            to.FirstConstructionAt = from.FirstConstructionAt;
            to.FirstMachineOutputAt = from.FirstMachineOutputAt;
            to.FirstPoweredOutputAt = from.FirstPoweredOutputAt;
            to.ItemsCrafted = from.ItemsCrafted;
            to.StructuresBuilt = from.StructuresBuilt;
            to.ZombiesKilled = from.ZombiesKilled;
            to.Deaths = from.Deaths;
            to.Saves = from.Saves;
        }
    }
}
