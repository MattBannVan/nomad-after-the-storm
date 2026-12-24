using System.Collections.Generic;
using Afterfall.Core;
using Afterfall.Domain.AI;
using Afterfall.Domain.Construction;
using Afterfall.Domain.Content;
using Afterfall.Domain.Crafting;
using Afterfall.Domain.Items;
using Afterfall.Domain.World;
using Afterfall.Persistence;
using Afterfall.Services;
using NUnit.Framework;

namespace Afterfall.Tests
{
    /// <summary>The registry's made objects that existing rules carry: the alarm line, the smudge pot and the rope corral panel.</summary>
    public class NomadKitTests
    {
        private const string AlarmLine = "nomad_alarm_line", SmudgePot = "nomad_smudge_pot", CorralPanel = "nomad_rope_corral";

        private static GameSession Alone()
        {
            GameSession s = TestSupport.NewSession(4343);
            s.Threats.SpawningEnabled = false;
            foreach (EntityId id in new List<EntityId>(s.World.Zombies.Keys)) s.World.Zombies.Remove(id);
            return s;
        }

        private static Structure SetDown(GameSession s, string id, Vec3 at)
        {
            s.Player.Inventory.ClearAll();
            Assert.IsTrue(s.Player.Inventory.TryAdd(id, 1), id);
            OpResult r = s.Construction.PlaceFromItem(s.Player.Inventory, 0, at, 0f, null, out Structure placed);
            Assert.IsTrue(r.Ok, r.Message);
            return placed;
        }

        [Test]
        public void TheThree_AreMadeByHand_FromWhatTheRegistryNames()
        {
            ContentDatabase db = TestSupport.Content;
            var expected = new Dictionary<string, string[]>
            {
                { AlarmLine, new[] { "twine", "bell" } },
                { SmudgePot, new[] { "kettle", "charcoal" } },
                { CorralPanel, new[] { "rope", "stake" } }
            };
            foreach (KeyValuePair<string, string[]> kv in expected)
            {
                RecipeDefinition r = db.Recipe("nomad_" + kv.Key.Substring("nomad_".Length));
                Assert.IsNotNull(r, kv.Key + " has a recipe emitted by the registry");
                Assert.AreEqual("nomad_registry", r.Pack);
                Assert.IsTrue(r.IsHandRecipe, kv.Key + " is made in the field");
                Assert.AreEqual(kv.Key, r.Outputs[0].ItemId);
                var inputs = r.Inputs.ConvertAll(i => i.ItemId);
                CollectionAssert.AreEquivalent(kv.Value, inputs);
            }
            Assert.IsEmpty(ContentValidator.Validate(db));
        }

        [Test]
        public void AnAlarmLine_RingsWhenTheInfectedCrossIt_ThenResetsAndRingsAgain()
        {
            GameSession s = Alone();
            Structure line = SetDown(s, AlarmLine, s.Player.Position + new Vec3(0f, 0f, 8f));
            int rang = 0;
            s.Events.Subscribe<DeviceWentOff>(e => { if (e.ItemId == AlarmLine && e.Effect == DeviceRules.Noise) rang++; });
            float seconds = s.Content.Items.Get(AlarmLine).Device.Seconds;

            s.Player.Position = line.Position + new Vec3(1f, 0f, 0f);
            TestSupport.Run(s, DeviceRules.ArmSeconds + 2.0, 0.1);
            Assert.AreEqual(0, rang, "the survivor stepping over it does not ring it");
            s.Player.Position = line.Position + new Vec3(0f, 0f, -8f);

            ZombieState first = s.Zombies.Spawn(line.Position + new Vec3(1.5f, 0f, 0f), "wanderer", new DeterministicRandom(7));
            TestSupport.Run(s, 1.0, 0.1);
            Assert.AreEqual(1, rang);

            s.World.Zombies.Remove(first.Id);
            TestSupport.Run(s, seconds + 1.0, 0.1);
            Assert.IsTrue(s.World.Structures.ContainsKey(line.Id), "a line of cans is not spent by ringing");
            Assert.Less(line.EndsAt, 0.0);
            Assert.Less(line.FuseAt, 0.0);
            Assert.Greater(line.ArmedAt, s.Now, "it settles before it can ring again");

            TestSupport.Run(s, DeviceRules.ArmSeconds + 0.5, 0.1);
            ZombieState second = s.Zombies.Spawn(line.Position + new Vec3(1.5f, 0f, 0f), "wanderer", new DeterministicRandom(8));
            TestSupport.Run(s, 1.0, 0.1);
            Assert.AreEqual(2, rang, "the next one to cross it rings it again");
            s.World.Zombies.Remove(second.Id);
            TestSupport.Run(s, seconds + 1.0, 0.1);
            Assert.IsTrue(s.Construction.PackUp(line, s.Player.Inventory).Ok, "quiet again, it is taken down to string elsewhere");
            Assert.AreEqual(1, s.Player.Inventory.Count(AlarmLine));
        }

        [Test]
        public void AResetAlarmLine_IsSaved_SoItStillWaitsAfterALoad()
        {
            GameSession s = Alone();
            Structure line = SetDown(s, AlarmLine, s.Player.Position + new Vec3(0f, 0f, 8f));
            TestSupport.Run(s, DeviceRules.ArmSeconds + 0.5, 0.1);
            ZombieState z = s.Zombies.Spawn(line.Position + new Vec3(1.5f, 0f, 0f), "wanderer", new DeterministicRandom(7));
            TestSupport.Run(s, 1.0, 0.1);
            s.World.Zombies.Remove(z.Id);
            TestSupport.Run(s, s.Content.Items.Get(AlarmLine).Device.Seconds + DeviceRules.ArmSeconds + 1.0, 0.1);
            Assert.Less(line.EndsAt, 0.0, "it has rung and reset");

            WorldState back = SaveSerializer.Deserialize(SaveSerializer.Serialize(s.World, "kit", 0), s.Content, null);
            var loaded = new GameSession(s.Content, back);
            Structure again = back.Structures[line.Id];
            Assert.AreEqual(line.ArmedAt, again.ArmedAt, 1e-6);
            int rang = 0;
            loaded.Events.Subscribe<DeviceWentOff>(e => rang++);
            loaded.Threats.SpawningEnabled = false;
            loaded.Zombies.Spawn(again.Position + new Vec3(1.5f, 0f, 0f), "wanderer", new DeterministicRandom(8));
            TestSupport.Run(loaded, 1.0, 0.1);
            Assert.AreEqual(1, rang);
        }

        [Test]
        public void ASmudgePot_SmokesOnceItCatches_BurnsOut_AndIsPickedUpToUseAgain()
        {
            GameSession s = Alone();
            Structure pot = SetDown(s, SmudgePot, s.Player.Position + new Vec3(0f, 0f, 12f));
            DeviceStats d = s.Content.Items.Get(SmudgePot).Device;
            Assert.IsFalse(s.Devices.SmokeAt(pot.Position), "it takes a moment to catch");

            TestSupport.Run(s, d.Fuse + 1.0, 0.1);
            Assert.IsTrue(s.Devices.SmokeAt(pot.Position + new Vec3(d.Radius * 0.5f, 0f, 0f)));
            Assert.IsFalse(s.Devices.SmokeAt(pot.Position + new Vec3(d.Radius + 1f, 0f, 0f)));
            Assert.IsTrue(s.Devices.Obscures(pot.Position + new Vec3(0f, 0f, 1f), pot.Position + new Vec3(0f, 0f, -1f)), "the infected cannot see through it");

            TestSupport.Run(s, d.Seconds + 1.0, 0.25);
            Assert.IsFalse(s.Devices.SmokeAt(pot.Position), "the charcoal burns out");
            Assert.IsTrue(s.World.Structures.ContainsKey(pot.Id), "the pot is still there");
            Assert.IsTrue(s.Construction.PackUp(pot, s.Player.Inventory).Ok);
            Assert.AreEqual(1, s.Player.Inventory.Count(SmudgePot));
        }

        [Test]
        public void ARopeCorralPanel_IsSetUpAsABarrier_AndPacksUpAgain()
        {
            GameSession s = Alone();
            Structure panel = SetDown(s, CorralPanel, s.Player.Position + new Vec3(0f, 0f, 4f));
            BuildingDefinition def = s.Content.Building(panel.DefId);
            Assert.AreEqual("rope_fence", def.Id);
            Assert.IsTrue(def.BlocksMovement, "it stands in the way");
            Assert.IsTrue(def.IsDefensive, "the infected must break it to pass");
            Assert.AreEqual(0f, def.Thorns, "rope does not cut");
            Assert.AreEqual(0, s.Player.Inventory.Count(CorralPanel));
            Assert.IsTrue(s.Construction.PackUp(panel, s.Player.Inventory).Ok);
            Assert.AreEqual(1, s.Player.Inventory.Count(CorralPanel));
        }

        [Test]
        public void Validation_KeepsDangerousDevicesFoundOnly_AndResettingToHarmlessSensors()
        {
            ContentDatabase db = ContentJson.Load(ContentJson.FromLookup(TestSupport.ReadContent));
            db.AddRecipe(new RecipeDefinition { Id = "make_pipe_bomb", Name = "x", Inputs = { new ItemAmount("scrap_metal", 1) }, Outputs = { new ItemAmount("pipe_bomb", 1) } });
            db.AddRecipe(new RecipeDefinition { Id = "make_noise_trap", Name = "x", Inputs = { new ItemAmount("scrap_metal", 1) }, Outputs = { new ItemAmount("noise_trap", 1) } });
            db.Items.Get("pipe_bomb_sensor").Device.Resets = true;
            db.Items.Get("alarm_clock").Device.Resets = true;
            string errors = string.Join("\n", ContentValidator.Validate(db));
            StringAssert.Contains("Recipe make_pipe_bomb", errors);
            StringAssert.Contains("Recipe make_noise_trap", errors, "the explosive family stays found, whatever it does");
            StringAssert.Contains("pipe_bomb_sensor: only a sensor that makes noise or smoke can reset", errors);
            StringAssert.Contains("alarm_clock: only a sensor that makes noise or smoke can reset", errors);
        }
    }
}
