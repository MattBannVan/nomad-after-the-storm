using System.Collections.Generic;
using Afterfall.Core;
using Afterfall.Domain.AI;
using Afterfall.Domain.Construction;
using Afterfall.Domain.Items;
using Afterfall.Domain.World;
using Afterfall.Persistence;
using Afterfall.Services;
using Newtonsoft.Json;
using NUnit.Framework;

namespace Afterfall.Tests.EditMode
{
    public sealed class DeviceTests
    {
        /// <summary>A session with no infected about but one wanderer at <paramref name="offset"/> from the survivor.</summary>
        private static GameSession Alone(Vec3 offset, out ZombieState z, float yaw = 0f)
        {
            GameSession s = TestSupport.NewSession(4343);
            s.Threats.SpawningEnabled = false;
            foreach (EntityId id in new List<EntityId>(s.World.Zombies.Keys)) s.World.Zombies.Remove(id);
            z = s.Zombies.Spawn(s.Player.Position + offset, "wanderer", new DeterministicRandom(7));
            z.Yaw = yaw;
            return s;
        }

        private static int Hold(GameSession s, params string[] ids)
        {
            s.Player.Inventory.ClearAll();
            foreach (string id in ids) Assert.IsTrue(s.Player.Inventory.TryAdd(id, 1), id);
            return Slot(s, ids[0]);
        }

        private static int Slot(GameSession s, string id)
        {
            for (int i = 0; i < s.Player.Inventory.SlotCount; i++)
                if (s.Player.Inventory.GetSlot(i).ItemId == id) return i;
            return -1;
        }

        private static List<Structure> Devices(GameSession s)
        {
            var list = new List<Structure>();
            foreach (Structure st in s.World.Structures.Values)
                if (st.DefId == DeviceRules.PlacedDevice) list.Add(st);
            return list;
        }

        private static Structure SetDown(GameSession s, string id, Vec3 at)
        {
            int slot = Hold(s, id);
            OpResult r = s.Construction.PlaceFromItem(s.Player.Inventory, slot, at, 0f, null, out Structure dev);
            Assert.IsTrue(r.Ok, r.Message);
            return dev;
        }

        [Test]
        public void AThrownPipeBomb_GoesOffAfterItsFuse_AndKillsTheInfectedNearIt()
        {
            GameSession s = Alone(new Vec3(0f, 0f, 15f), out ZombieState z);
            DeviceStats bomb = s.Content.Items.Get("pipe_bomb").Device;
            Assert.AreEqual(DeviceRules.Blast, bomb.Effect);
            Assert.AreEqual(DeviceRules.Timer, bomb.Trigger);
            int slot = Hold(s, "pipe_bomb");
            float health = s.Player.Vitals.Health;
            Vec3 landing = z.Position + new Vec3(0.5f, 0f, 0f);
            OpResult r = s.ThrowItem(slot, landing, EntityId.None);
            Assert.IsTrue(r.Ok, r.Message);
            Assert.AreEqual(0, s.Player.Inventory.Count("pipe_bomb"), "it left the hand");
            List<Structure> live = Devices(s);
            Assert.AreEqual(1, live.Count, "it lies where it landed");
            Assert.AreEqual(s.Now + bomb.Fuse, live[0].FuseAt, 0.01, "its fuse is lit");
            TestSupport.Run(s, bomb.Fuse - 1.0, 0.1);
            Assert.IsFalse(z.IsDead, "nothing yet: the fuse is still burning");
            TestSupport.Run(s, 1.5, 0.1);
            Assert.IsTrue(z.IsDead, "the blast killed the infected beside it");
            Assert.AreEqual(health, s.Player.Vitals.Health, 0.01f, "15 m away, the survivor is out of its reach");
            TestSupport.Run(s, 1.0, 0.1);
            Assert.AreEqual(0, Devices(s).Count, "a blast is over at once: nothing is left of it");
        }

        [Test]
        public void ABlastTooClose_HurtsTheSurvivor()
        {
            GameSession s = Alone(new Vec3(0f, 0f, 40f), out _);
            int slot = Hold(s, "pipe_bomb");
            float health = s.Player.Vitals.Health;
            Assert.IsTrue(s.ThrowItem(slot, s.Player.Position + new Vec3(3f, 0f, 0f), EntityId.None).Ok);
            TestSupport.Run(s, 5.0, 0.1);
            Assert.Less(s.Player.Vitals.Health, health - 10f, "three metres from a pipe bomb is too close");
        }

        [Test]
        public void ASensorDevice_ArmsAndWaitsForTheInfected_NotTheSurvivor()
        {
            GameSession s = Alone(new Vec3(0f, 0f, 40f), out ZombieState z);
            Structure dev = SetDown(s, "pipe_bomb_sensor", s.Player.Position + new Vec3(0f, 0f, 6f));
            Assert.AreEqual(s.Now + DeviceRules.ArmSeconds, dev.ArmedAt, 0.01, "it arms a few seconds after it is set down");
            s.Player.Position = dev.Position + new Vec3(1f, 0f, 0f);
            TestSupport.Run(s, DeviceRules.ArmSeconds + 2.0, 0.1);
            Assert.IsTrue(s.World.Structures.ContainsKey(dev.Id), "the survivor standing by it does not set it off");
            Assert.Less(dev.FuseAt, 0.0);
            s.Player.Position = dev.Position + new Vec3(30f, 0f, 0f);
            z.Position = dev.Position + new Vec3(1.5f, 0f, 0f);
            TestSupport.Run(s, 1.0, 0.1);
            Assert.IsTrue(z.IsDead, "one of the infected walked onto it");
            Assert.IsFalse(s.World.Structures.ContainsKey(dev.Id), "and it is spent");
        }

        [Test]
        public void ARemoteDevice_GoesOffOnTheRadioTrigger_WithinItsRange()
        {
            GameSession s = Alone(new Vec3(0f, 0f, 60f), out _);
            Structure dev = SetDown(s, "noise_trap_remote", s.Player.Position + new Vec3(0f, 0f, 8f));
            Hold(s, "fishing_rod", DeviceRules.RadioTrigger);
            int trigger = Slot(s, DeviceRules.RadioTrigger);
            OpResult notTrigger = s.SetOffDevices(Slot(s, "fishing_rod"));
            Assert.IsFalse(notTrigger.Ok);
            StringAssert.Contains("radio trigger", notTrigger.Message);
            TestSupport.Run(s, DeviceRules.ArmSeconds + 1.0, 0.1);
            Assert.Less(dev.FuseAt, 0.0, "a remote device waits for its trigger");
            s.Player.Position = dev.Position + new Vec3(DeviceRules.RemoteRange + 10f, 0f, 0f);
            OpResult far = s.SetOffDevices(trigger);
            Assert.IsFalse(far.Ok, "out of the trigger's range");
            StringAssert.Contains($"{DeviceRules.RemoteRange:0} m", far.Message);
            s.Player.Position = dev.Position + new Vec3(20f, 0f, 0f);
            s.Player.NextActionTime = 0;
            OpResult click = s.SetOffDevices(trigger);
            Assert.IsTrue(click.Ok, click.Message);
            TestSupport.Run(s, 0.3, 0.1);
            Assert.GreaterOrEqual(dev.EndsAt, 0.0, "it went off");
            bool heard = false;
            foreach (NoiseEvent e in s.Zombies.Noise.Events) heard |= e.Source == "device" && Vec3.DistanceXZ(e.Position, dev.Position) < 0.1f;
            Assert.IsTrue(heard, "its racket is a noise the infected hear");
        }

        [Test]
        public void Smoke_HidesTheSurvivor_FromTheInfected()
        {
            // At noon, an infected 6 m away facing the survivor sees them; behind a smoke bomb's cloud another does not.
            GameSession s = Alone(new Vec3(0f, 0f, 6f), out ZombieState z, 180f);
            s.World.Clock.Advance((0.5 - s.World.Clock.TimeOfDay01) * s.World.Clock.DayLengthSeconds);
            Assert.IsFalse(s.Devices.Obscures(z.Position, s.Player.Position), "no smoke yet");
            TestSupport.Run(s, 1.0, 0.1);
            Assert.AreEqual(ZombieMode.Chase, z.Mode, "in the open it sees the survivor and comes");
            s.World.Zombies.Remove(z.Id);
            int slot = Hold(s, "smoke_bomb");
            Assert.IsTrue(s.ThrowItem(slot, s.Player.Position + new Vec3(0f, 0f, 3f), EntityId.None).Ok);
            DeviceStats smoke = s.Content.Items.Get("smoke_bomb").Device;
            TestSupport.Run(s, smoke.Fuse + 0.5, 0.1);
            Structure dev = Devices(s)[0];
            Assert.GreaterOrEqual(dev.EndsAt, 0.0, "the smoke is pouring out");
            Assert.IsTrue(s.Devices.Obscures(s.Player.Position + new Vec3(0f, 0f, 6f), s.Player.Position), "the infected cannot see through it");
            Assert.IsFalse(s.Devices.Obscures(s.Player.Position + new Vec3(40f, 0f, 0f), s.Player.Position + new Vec3(40f, 0f, 10f)), "far from the smoke, sight is clear");
            ZombieState watcher = s.Zombies.Spawn(s.Player.Position + new Vec3(0f, 0f, 6f), "wanderer", new DeterministicRandom(7));
            watcher.Yaw = 180f;
            TestSupport.Run(s, 1.0, 0.1);
            Assert.AreNotEqual(ZombieMode.Chase, watcher.Mode, "facing the survivor through the smoke, it does not see them");
            TestSupport.Run(s, smoke.Seconds, 0.25);
            Assert.AreEqual(0, Devices(s).Count, "the smoke clears after its time");
        }

        [Test]
        public void AFireBottle_BurnsWhereItBreaks_ThenGoesOut()
        {
            GameSession s = Alone(new Vec3(0f, 0f, 12f), out ZombieState z);
            DeviceStats fire = s.Content.Items.Get("molotov").Device;
            Assert.AreEqual(DeviceRules.Fire, fire.Effect);
            Assert.AreEqual(0f, fire.Fuse, "a fire bottle breaks where it lands");
            int slot = Hold(s, "molotov");
            float before = z.Health;
            Assert.IsTrue(s.ThrowItem(slot, z.Position, EntityId.None).Ok);
            TestSupport.Run(s, 2.0, 0.1);
            Assert.Less(z.Health, before, "the infected in the flames burn");
            TestSupport.Run(s, fire.Seconds + 1.0, 0.25);
            Assert.AreEqual(0, Devices(s).Count, "the fire burns out");
        }

        [Test]
        public void ASetDevice_IsSaved_WithItsArmingTime_AndCanBePickedUpUntilItGoes()
        {
            GameSession s = Alone(new Vec3(0f, 0f, 60f), out _);
            Structure dev = SetDown(s, "smoke_bomb_sensor", s.Player.Position + new Vec3(0f, 0f, 5f));
            WorldDto dto = WorldStateMapper.ToDto(s.World);
            string json = JsonConvert.SerializeObject(dto, JsonDefaults.Create(false));
            WorldState back = WorldStateMapper.FromDto(JsonConvert.DeserializeObject<WorldDto>(json, JsonDefaults.Create(false)), s.Content, new List<string>());
            Structure again = back.Structures[dev.Id];
            Assert.AreEqual("smoke_bomb_sensor", again.SourceItem);
            Assert.AreEqual(dev.ArmedAt, again.ArmedAt, 1e-6);
            Assert.AreEqual(dev.FuseAt, again.FuseAt, 1e-6);
            Assert.AreEqual(dev.EndsAt, again.EndsAt, 1e-6);
            Assert.IsTrue(s.Construction.PackUp(dev, s.Player.Inventory).Ok, "set down but not gone off, it can be picked up again");
            Assert.AreEqual(1, s.Player.Inventory.Count("smoke_bomb_sensor"));
            int slot = Slot(s, "smoke_bomb_sensor");
            s.ThrowItem(slot, s.Player.Position, EntityId.None);
            Assert.AreEqual(1, s.Player.Inventory.Count("smoke_bomb_sensor"), "a sensor device is set down, not thrown");
        }

        [Test]
        public void DevicesThatBlastOrBurn_AndTheExplosiveFamily_AreFound_NeverMade()
        {
            foreach (ItemDefinition d in TestSupport.Content.Items.All)
            {
                if (d.Device == null) continue;
                Assert.Contains(d.Device.Effect, DeviceRules.Effects, d.Id);
                Assert.Contains(d.Device.Trigger, DeviceRules.Triggers, d.Id);
                // A line of cans or a smouldering pot is harmless and may be made (DeviceRules.CanBeMade).
                if (d.Family != "explosive" && DeviceRules.IsHarmless(d.Device)) continue;
                foreach (var r in TestSupport.Content.Recipes.Values)
                    foreach (var o in r.Outputs)
                        Assert.AreNotEqual(d.Id, o.ItemId, $"{r.Id} makes a device");
            }
            Assert.IsNotNull(TestSupport.Content.Items.Get("gun_powder"), "gunpowder stays a found material");
        }
    }
}
