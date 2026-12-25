using System;
using System.Collections.Generic;
using Afterfall.Core;
using Afterfall.Domain.Content;
using Afterfall.Domain.Crafting;
using Afterfall.Domain.Events;
using Afterfall.Domain.Items;
using Afterfall.Domain.Technology;

namespace Afterfall.Domain.Story
{
    /// <summary>What one subject's reading taught: written once, when the first book on it is finished.</summary>
    public sealed class JournalEntry
    {
        /// <summary>The readable subject ("husbandry").</summary>
        public string Subject { get; set; } = "";

        /// <summary>The item that was read.</summary>
        public string Book { get; set; } = "";

        /// <summary>Game day it was finished.</summary>
        public int Day { get; set; }

        /// <summary>The recipes it made known, by id.</summary>
        public List<string> Recipes { get; set; } = new List<string>();
    }

    /// <summary>The survivor's journal (saved): what the library has taught so far, in the order it was read.</summary>
    public sealed class JournalState
    {
        public List<JournalEntry> Entries { get; } = new List<JournalEntry>();

        public JournalEntry On(string subject) => Entries.Find(e => e.Subject == subject);
    }

    public sealed class JournalEntryAdded : IGameEvent
    {
        public JournalEntryAdded(JournalEntry entry) => Entry = entry;
        public JournalEntry Entry { get; }
        public override string ToString() => $"JournalEntryAdded {Entry.Subject}";
    }

    /// <summary>
    /// Recipes taught by books (<see cref="RecipeDefinition.TaughtBy"/>): known once any item on that subject has been
    /// read, judged on the technology counters like everything else the survivor has done. The journal keeps where
    /// each method came from (<see cref="RecipeDefinition.Origin"/>).
    /// </summary>
    public static class JournalRules
    {
        /// <summary>Whether the survivor knows the recipe: it needs no book, or a book on its subject has been read.</summary>
        public static bool Knows(RecipeDefinition recipe, ItemCatalog items, TechnologyState progress) =>
            string.IsNullOrEmpty(recipe.TaughtBy) || HasRead(recipe.TaughtBy, items, progress);

        public static bool HasRead(string subject, ItemCatalog items, TechnologyState progress)
        {
            foreach (ItemDefinition d in items.All)
                if (d.Readable != null && d.Readable.Subject == subject && progress.GetProgress(UnlockTrigger.ReadItem, d.Id) > 0) return true;
            return false;
        }

        /// <summary>Whether any item can be read on <paramref name="subject"/>.</summary>
        public static bool IsSubject(string subject, ItemCatalog items)
        {
            foreach (ItemDefinition d in items.All)
                if (d.Readable != null && d.Readable.Subject == subject) return true;
            return false;
        }

        /// <summary>Why an unknown recipe cannot be made ("" when it is known).</summary>
        public static string Unknown(RecipeDefinition recipe, ItemCatalog items, TechnologyState progress) =>
            Knows(recipe, items, progress) ? "" : $"You do not know how. A book on {Words(recipe.TaughtBy)} would show it.";

        /// <summary>
        /// Writes up a finished read: the first book on a subject that teaches recipes adds an entry. Returns it, or null
        /// when the subject teaches nothing or is already written up.
        /// </summary>
        public static JournalEntry Record(JournalState journal, ContentDatabase content, ItemDefinition book, int day)
        {
            string subject = book?.Readable?.Subject;
            if (string.IsNullOrEmpty(subject) || journal.On(subject) != null) return null;
            var entry = new JournalEntry { Subject = subject, Book = book.Id, Day = day };
            foreach (RecipeDefinition r in content.Recipes.Values)
                if (r.TaughtBy == subject) entry.Recipes.Add(r.Id);
            if (entry.Recipes.Count == 0) return null;
            entry.Recipes.Sort(StringComparer.Ordinal);
            journal.Entries.Add(entry);
            return entry;
        }

        /// <summary>Writes up every subject already read that the journal lacks (a save from before the journal).</summary>
        public static void CatchUp(JournalState journal, ContentDatabase content, TechnologyState progress, int day)
        {
            var read = new List<ItemDefinition>();
            foreach (ItemDefinition d in content.Items.All)
                if (d.Readable != null && progress.GetProgress(UnlockTrigger.ReadItem, d.Id) > 0) read.Add(d);
            read.Sort((a, b) => string.CompareOrdinal(a.Id, b.Id));
            foreach (ItemDefinition d in read) Record(journal, content, d, day);
        }

        /// <summary>The entry in words: one line per recipe, "Hide Tent: after the tipi of the Plains peoples."</summary>
        public static List<string> Describe(JournalEntry entry, ContentDatabase content)
        {
            var lines = new List<string>();
            foreach (string id in entry.Recipes)
            {
                RecipeDefinition r = content.Recipe(id);
                if (r == null) continue;
                lines.Add(string.IsNullOrEmpty(r.Origin) ? r.Name : $"{r.Name}: after {r.Origin}.");
            }
            return lines;
        }

        public static string Words(string subject) => (subject ?? "").Replace('_', ' ');
    }
}
