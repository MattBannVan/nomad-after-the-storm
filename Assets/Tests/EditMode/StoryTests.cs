using System.Collections.Generic;
using Afterfall.Core;
using Afterfall.Domain.Content;
using Afterfall.Domain.Events;
using Afterfall.Domain.Story;
using Afterfall.Domain.Technology;
using Afterfall.Domain.World;
using Afterfall.Persistence;
using Afterfall.Services;
using NUnit.Framework;

namespace Afterfall.Tests
{
    /// <summary>The story: chapters of objectives judged on the technology counters (docs/CONTENT_PIPELINE.md).</summary>
    public class StoryTests
    {
        private static GameSession Session()
        {
            GameSession s = TestSupport.NewSession(41);
            s.Threats.SpawningEnabled = false;
            s.Player.Inventory.ClearAll();
            return s;
        }

        private static void Finish(GameSession s, ChapterDefinition chapter)
        {
            foreach (StoryObjective o in chapter.Objectives) s.Tech.Record(o.Trigger, o.Targets[0], o.Count);
        }

        [Test]
        public void ShippedStory_IsValid_AndGetsHarderChapterByChapter()
        {
            ContentDatabase db = TestSupport.Content;
            var errors = ContentValidator.Validate(db).FindAll(e => e.StartsWith("Story"));
            Assert.IsEmpty(errors, string.Join("\n", errors));
            Assert.AreEqual(6, db.Story.Count);
            Assert.AreEqual(1f, db.Story[0].Difficulty, "the first chapter is the base game");
            Assert.Greater(db.Story[db.Story.Count - 1].Difficulty, db.Story[0].Difficulty);
        }

        [Test]
        public void Validation_RejectsUnknownTargets_FallingDifficulty_AndImpossibleCounts()
        {
            var db = ContentJson.Load(ContentJson.FromLookup(TestSupport.ReadContent));
            db.Story.Clear();
            db.Story.Add(new ChapterDefinition { Id = "a", Difficulty = 2f, Objectives = { new StoryObjective { Id = "x", Description = "x", Trigger = UnlockTrigger.AcquireItem, Target = "no_such_item" } } });
            db.Story.Add(new ChapterDefinition { Id = "b", Difficulty = 1f, Objectives = { new StoryObjective { Id = "y", Description = "y", Trigger = UnlockTrigger.AcquireItem, Target = "rope", Count = 2 } } });
            string errors = string.Join("\n", ContentValidator.Validate(db));
            StringAssert.Contains("unknown item 'no_such_item'", errors);
            StringAssert.Contains("never lower than the chapter before", errors);
            StringAssert.Contains("acquired once", errors);
        }

        [Test]
        public void NewGame_OpensTheFirstChapter_AndOnlyItsObjectivesAreJudged()
        {
            GameSession s = Session();
            var done = new List<string>();
            s.Events.Subscribe<ObjectiveCompleted>(e => done.Add(e.ObjectiveId));
            Assert.AreEqual("quiet_city", s.Story.Active.Id);
            Assert.IsTrue(s.World.Story.Announced);

            // Work that belongs to a later chapter is remembered but not reported yet.
            s.Tech.Record(UnlockTrigger.ReadItem, "book_foraging");
            Assert.IsEmpty(done);
            Assert.AreEqual(0, s.World.Story.Chapter);

            s.Tech.Record(UnlockTrigger.AcquireItem, "canteen");
            CollectionAssert.AreEqual(new[] { "city_water" }, done, "any of an objective's alternatives completes it");
            ObjectiveProgress water = s.Story.Objectives().Find(o => o.Objective.Id == "city_water");
            Assert.IsTrue(water.Done);
        }

        [Test]
        public void Chapters_AdvanceInOrder_CarryEarlierWork_AndRaiseDifficulty()
        {
            GameSession s = Session();
            var started = new List<string>();
            bool completed = false;
            s.Events.Subscribe<ChapterStarted>(e => started.Add(e.ChapterId));
            s.Events.Subscribe<StoryCompleted>(e => completed = true);
            s.Tech.Record(UnlockTrigger.ReadItem, "book_foraging");

            Finish(s, s.Content.Story[0]);
            Assert.AreEqual("library", s.Story.Active.Id);
            Assert.IsTrue(s.Story.Objectives().Find(o => o.Objective.Id == "read_foraging").Done, "the book read during chapter one counts");
            Assert.AreEqual(s.Content.Story[1].Difficulty, s.Story.Difficulty);

            for (int i = 1; i < s.Content.Story.Count; i++) Finish(s, s.Content.Story[i]);
            CollectionAssert.AreEqual(new[] { "library", "old_tools", "water_shelter", "herd", "youngest_oldest" }, started);
            Assert.IsTrue(completed);
            Assert.IsTrue(s.Story.Completed);
            Assert.IsNull(s.Story.Active);
            Assert.AreEqual(2f, s.Story.Difficulty, "the last chapter's difficulty stays once the story is told");
        }

        [Test]
        public void Difficulty_ScalesTheStandingPopulation_AndLeavesChapterOneAsTheBaseGame()
        {
            GameSession s = TestSupport.NewSession(41);
            s.Threats.Tick(2.0);
            int baseTarget = s.Threats.TargetPopulation;
            s.Threats.Difficulty = null;
            s.Threats.Tick(2.0);
            Assert.AreEqual(baseTarget, s.Threats.TargetPopulation, "chapter one changes nothing");

            s.Threats.Difficulty = () => 2f;
            s.Threats.Tick(2.0);
            Assert.Greater(s.Threats.TargetPopulation, baseTarget);
        }

        [Test]
        public void SaveAndLoad_KeepTheChapter_AndDoNotRepeatWhatWasReported()
        {
            GameSession s = Session();
            Finish(s, s.Content.Story[0]);
            s.Tech.Record(UnlockTrigger.ReadItem, "book_trapping");

            WorldState loaded = SaveSerializer.Deserialize(SaveSerializer.Serialize(s.World, "story", 0), s.Content, null);
            var again = new GameSession(s.Content, loaded);
            var events = new List<IGameEvent>();
            again.Events.Subscribe<ObjectiveCompleted>(e => events.Add(e));
            again.Events.Subscribe<ChapterStarted>(e => events.Add(e));
            Assert.AreEqual("library", again.Story.Active.Id);
            again.Story.Evaluate();
            Assert.IsEmpty(events, "the chapter and the finished objective were announced before the save");

            again.Tech.Record(UnlockTrigger.ReadItem, "book_foraging");
            Assert.AreEqual(1, events.Count);
        }

        [Test]
        public void ASaveFromBeforeTheStory_StartsAtTheFirstChapter_AndCatchesUpOnWhatWasAlreadyDone()
        {
            GameSession s = Session();
            Finish(s, s.Content.Story[0]);
            WorldDto dto = WorldStateMapper.ToDto(s.World);
            Assert.AreEqual(1, dto.StoryChapter);
            // A save written before the story has neither field; JSON leaves them at their defaults.
            dto.StoryChapter = 0;
            dto.StoryAnnounced = false;

            var loaded = new GameSession(s.Content, WorldStateMapper.FromDto(dto, s.Content, null));
            Assert.AreEqual("quiet_city", loaded.Story.Active.Id);
            loaded.Update(0.05);
            Assert.AreEqual("library", loaded.Story.Active.Id);
        }
    }
}
