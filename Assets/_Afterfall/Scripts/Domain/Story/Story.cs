using System;
using System.Collections.Generic;
using Afterfall.Core;
using Afterfall.Domain.Events;
using Afterfall.Domain.Technology;

namespace Afterfall.Domain.Story
{
    /// <summary>One thing the survivor must do; the same triggers and counters as technology conditions.</summary>
    public sealed class StoryObjective
    {
        public string Id { get; set; } = "";
        public string Description { get; set; } = "";
        public UnlockTrigger Trigger { get; set; }

        /// <summary>What it is done to; "hunting_knife|kitchen_knife" accepts any of them, counted together.</summary>
        public string Target { get; set; } = "";
        public int Count { get; set; } = 1;

        public string[] Targets => (Target ?? "").Split(new[] { '|' }, StringSplitOptions.RemoveEmptyEntries);
    }

    /// <summary>A chapter of the story (story.json): objectives to finish before the next chapter opens.</summary>
    public sealed class ChapterDefinition
    {
        public string Id { get; set; } = "";
        public string Name { get; set; } = "";
        public string Description { get; set; } = "";

        /// <summary>How hard the world pushes back during this chapter; 1 is the base game. Never falls from one chapter to the next.</summary>
        public float Difficulty { get; set; } = 1f;

        public List<StoryObjective> Objectives { get; set; } = new List<StoryObjective>();
    }

    /// <summary>Saved story progress: the chapter being played. Objective progress is read from the technology counters.</summary>
    public sealed class StoryState
    {
        /// <summary>Index of the active chapter; the number of chapters once the story is finished.</summary>
        public int Chapter { get; set; }

        /// <summary>Whether the opening of the active chapter has been announced (false only in a new game).</summary>
        public bool Announced { get; set; }
    }

    public readonly struct ObjectiveProgress
    {
        public ObjectiveProgress(StoryObjective objective, int have)
        {
            Objective = objective;
            Have = Math.Min(have, objective.Count);
        }

        public StoryObjective Objective { get; }
        public int Have { get; }
        public bool Done => Have >= Objective.Count;
    }

    /// <summary>
    /// Advances the story. Only the active chapter is judged; what was done earlier still counts toward it, so
    /// a survivor who already carries rope does not have to find it twice.
    /// </summary>
    public sealed class StoryService
    {
        private readonly IReadOnlyList<ChapterDefinition> _chapters;
        private readonly TechnologyState _progress;
        private readonly EventBus _bus;
        private readonly HashSet<string> _reported = new HashSet<string>(StringComparer.Ordinal);

        public StoryService(IReadOnlyList<ChapterDefinition> chapters, StoryState state, TechnologyState progress, EventBus bus)
        {
            _chapters = chapters;
            State = state;
            _progress = progress;
            _bus = bus;
            // Objectives already met when a game is loaded were reported before it was saved.
            foreach (ObjectiveProgress o in Objectives())
                if (o.Done) _reported.Add(o.Objective.Id);
        }

        public StoryState State { get; }
        public bool Completed => State.Chapter >= _chapters.Count;
        public ChapterDefinition Active => Completed ? null : _chapters[State.Chapter];

        /// <summary>The active chapter's difficulty; the last chapter's once the story is finished, 1 without a story.</summary>
        public float Difficulty => _chapters.Count == 0 ? 1f : _chapters[Math.Min(State.Chapter, _chapters.Count - 1)].Difficulty;

        /// <summary>The active chapter's objectives with their progress, in order (empty once the story is finished).</summary>
        public List<ObjectiveProgress> Objectives()
        {
            var list = new List<ObjectiveProgress>();
            if (Completed) return list;
            foreach (StoryObjective o in Active.Objectives)
            {
                int have = 0;
                foreach (string target in o.Targets) have += _progress.GetProgress(o.Trigger, target);
                list.Add(new ObjectiveProgress(o, have));
            }
            return list;
        }

        /// <summary>Reports newly met objectives and opens the next chapter when every objective of this one is met.</summary>
        public void Evaluate()
        {
            while (!Completed)
            {
                ChapterDefinition chapter = Active;
                if (!State.Announced)
                {
                    State.Announced = true;
                    _bus?.Publish(new ChapterStarted(chapter.Id, chapter.Name, State.Chapter));
                    _bus?.Publish(new Notification($"Chapter {State.Chapter + 1}: {chapter.Name}", Severity.Info));
                }
                bool all = true;
                foreach (ObjectiveProgress o in Objectives())
                {
                    if (!o.Done)
                    {
                        all = false;
                        continue;
                    }
                    if (!_reported.Add(o.Objective.Id)) continue;
                    _bus?.Publish(new ObjectiveCompleted(chapter.Id, o.Objective.Id));
                    _bus?.Publish(new Notification($"Done: {o.Objective.Description}", Severity.Success));
                }
                if (!all) return;
                State.Chapter++;
                State.Announced = false;
                _reported.Clear();
                if (!Completed) continue;
                _bus?.Publish(new StoryCompleted());
                _bus?.Publish(new Notification("The colony can live on the move. The story is told; the land is yours.", Severity.Success));
            }
        }
    }
}
