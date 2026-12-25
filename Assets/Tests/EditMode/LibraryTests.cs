using System.Collections.Generic;
using Afterfall.Core;
using Afterfall.Domain.Content;
using Afterfall.Domain.Crafting;
using Afterfall.Domain.Events;
using Afterfall.Domain.Items;
using Afterfall.Domain.Story;
using Afterfall.Domain.Technology;
using Afterfall.Domain.World;
using Afterfall.Persistence;
using Afterfall.Services;
using NUnit.Framework;

namespace Afterfall.Tests
{
    /// <summary>What the library teaches: registry recipes known only once a book on their subject is read, and the journal of where each came from.</summary>
    public class LibraryTests
    {
        private const string HideTent = "nomad_hide_tent", Torch = "nomad_torch";

        private static GameSession Session()
        {
            GameSession s = TestSupport.NewSession(37);
            s.Threats.SpawningEnabled = false;
            s.Player.Inventory.ClearAll();
            foreach (EntityId id in new List<EntityId>(s.World.Zombies.Keys)) s.World.Zombies.Remove(id);
            return s;
        }

        private static void ReadThrough(GameSession s, string book)
        {
            s.Player.Inventory.ClearAll();
            Assert.IsTrue(s.Player.Inventory.TryAdd(book, 1), book);
            Assert.IsTrue(s.Read(0).Ok);
            double hour = s.World.Clock.SecondsPerGameHour;
            TestSupport.Run(s, s.Content.Items.Get(book).Readable.Minutes / 60.0 * hour + 1.0, 0.25);
            Assert.IsNull(s.Player.Reading, "the read is finished");
        }

        [Test]
        public void ARegistryRecipe_IsNotKnown_UntilABookOnItsSubjectIsRead()
        {
            GameSession s = Session();
            RecipeDefinition tent = s.Content.Recipe(HideTent);
            Assert.AreEqual("husbandry", tent.TaughtBy);
            Assert.IsFalse(s.KnowsRecipe(HideTent));
            CraftCheck before = s.CheckRecipe(HideTent);
            Assert.IsTrue(before.Locked);
            StringAssert.Contains("husbandry", before.Reason, "the reason names what to read");
            Assert.IsFalse(s.Craft(HideTent).Ok);

            s.Tech.Record(UnlockTrigger.ReadItem, "book_trapping");
            Assert.IsFalse(s.KnowsRecipe(HideTent), "a book on something else does not teach it");

            s.Tech.Record(UnlockTrigger.ReadItem, "book_husbandry_set");
            Assert.IsTrue(s.KnowsRecipe(HideTent), "any volume on the subject will do");
            Assert.IsFalse(s.CheckRecipe(HideTent).Locked);
        }

        [Test]
        public void RecipesWithoutABook_AreKnownFromTheStart()
        {
            GameSession s = Session();
            Assert.AreEqual("", s.Content.Recipe(Torch).TaughtBy);
            Assert.IsTrue(s.KnowsRecipe(Torch));
            foreach (RecipeDefinition r in s.Content.Recipes.Values)
                if (r.Pack != "nomad_registry") Assert.AreEqual("", r.TaughtBy, r.Id + ": only registry recipes are taught by books");
        }

        [Test]
        public void FinishingABook_WritesTheJournal_WithWhereEachMethodCameFrom_Once()
        {
            GameSession s = Session();
            var added = new List<JournalEntryAdded>();
            s.Events.Subscribe<JournalEntryAdded>(added.Add);
            Assert.IsEmpty(s.World.Journal.Entries);

            ReadThrough(s, "book_husbandry");
            Assert.AreEqual(1, s.World.Journal.Entries.Count);
            JournalEntry entry = s.World.Journal.Entries[0];
            Assert.AreEqual("husbandry", entry.Subject);
            Assert.AreEqual("book_husbandry", entry.Book);
            Assert.AreEqual(s.World.Clock.Day, entry.Day);
            CollectionAssert.Contains(entry.Recipes, HideTent);
            Assert.AreEqual(1, added.Count);

            List<string> lines = JournalRules.Describe(entry, s.Content);
            string tent = lines.Find(l => l.StartsWith("Hide Tent"));
            Assert.IsNotNull(tent);
            StringAssert.Contains("tipi", tent, "the journal says whose method it was");

            ReadThrough(s, "book_husbandry");
            ReadThrough(s, "book_husbandry_set");
            Assert.AreEqual(1, s.World.Journal.Entries.Count, "a subject is written up once");
        }

        [Test]
        public void ABookThatTeachesNoRecipe_LeavesTheJournalAlone()
        {
            GameSession s = Session();
            ReadThrough(s, "book_aiming");
            Assert.IsEmpty(s.World.Journal.Entries);
        }

        [Test]
        public void TheJournal_IsSaved_AndASaveFromBeforeIt_IsWrittenUpFromTheBooksAlreadyRead()
        {
            GameSession s = Session();
            ReadThrough(s, "book_husbandry");
            WorldState back = SaveSerializer.Deserialize(SaveSerializer.Serialize(s.World, "library", 0), s.Content, null);
            Assert.AreEqual(1, back.Journal.Entries.Count);
            Assert.AreEqual("book_husbandry", back.Journal.Entries[0].Book);
            CollectionAssert.AreEqual(s.World.Journal.Entries[0].Recipes, back.Journal.Entries[0].Recipes);

            WorldDto old = WorldStateMapper.ToDto(s.World);
            old.Journal.Clear();
            var loaded = new GameSession(s.Content, WorldStateMapper.FromDto(old, s.Content, null));
            Assert.AreEqual(1, loaded.World.Journal.Entries.Count, "the book was read before the journal existed");
            Assert.AreEqual("husbandry", loaded.World.Journal.Entries[0].Subject);
        }

        [Test]
        public void Validation_RejectsARecipeTaughtByASubjectNoBookCovers()
        {
            ContentDatabase db = ContentJson.Load(ContentJson.FromLookup(TestSupport.ReadContent));
            db.Recipe(HideTent).TaughtBy = "alchemy";
            StringAssert.Contains("Recipe nomad_hide_tent: no book covers 'alchemy'", string.Join("\n", ContentValidator.Validate(db)));
        }

        [Test]
        public void TheStory_CanStillBeFinished_EveryCraftObjectiveIsTaughtByABookAnEarlierChapterAsksFor()
        {
            ContentDatabase db = TestSupport.Content;
            var read = new HashSet<string>();
            foreach (ChapterDefinition ch in db.Story)
            {
                foreach (StoryObjective o in ch.Objectives)
                {
                    if (o.Trigger != UnlockTrigger.CraftItem) continue;
                    bool reachable = false;
                    foreach (RecipeDefinition r in db.Recipes.Values)
                    {
                        if (!r.Outputs.Exists(x => System.Array.IndexOf(o.Targets, x.ItemId) >= 0)) continue;
                        reachable |= string.IsNullOrEmpty(r.TaughtBy) || read.Contains(r.TaughtBy);
                    }
                    Assert.IsTrue(reachable, $"{ch.Id}/{o.Id}: nothing read so far teaches it");
                }
                // A chapter's reading objectives count from the next chapter on only when every alternative is on one subject.
                foreach (StoryObjective o in ch.Objectives)
                {
                    if (o.Trigger != UnlockTrigger.ReadItem) continue;
                    var subjects = new HashSet<string>();
                    foreach (string t in o.Targets) subjects.Add(db.Items.Get(t).Readable.Subject);
                    if (subjects.Count == 1) read.UnionWith(subjects);
                }
            }
        }
    }
}
