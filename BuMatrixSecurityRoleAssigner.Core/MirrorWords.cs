using System;
using System.Collections.Generic;
using System.Linq;

namespace AddonMirror
{
    public enum Tint
    {
        Plain,
        Gain,
        Loss
    }

    /// <summary>A piece of the sentence in one colour.</summary>
    public sealed class Run
    {
        public Run(string text, Tint tint = Tint.Plain)
        {
            Text = text;
            Tint = tint;
        }

        public string Text { get; }

        public Tint Tint { get; }
    }

    /// <summary>What the sentence is about.</summary>
    public sealed class Said
    {
        public Side Side { get; set; }

        public IReadOnlyList<Item> Picked { get; set; }

        /// <summary>Every row of the other side, also of the tab that isn't open.</summary>
        public IReadOnlyList<Fact> Facts { get; set; }

        /// <summary>Only of what is picked.</summary>
        public IReadOnlyList<Change> Changes { get; set; }

        public Draft Draft { get; set; }

        public Func<string, Item> WhatOf { get; set; }
    }

    /// <summary>
    /// What a tool says. Verbs are pairs, for one and for several that are picked: "goes to", "go to". The same file in
    /// every XrmToolBox tool, and the same words as in ui/words.tsx. Change them in the design, not here.
    /// </summary>
    public abstract class Words
    {
        public abstract string StartTitle { get; }

        public abstract string StartText { get; }

        public abstract string Nobody { get; }

        public abstract (string One, string Many) Plus(Side picked);

        public abstract (string One, string Many) Less(Side picked);

        public abstract string RowPlus(Side picked);

        public abstract string RowLess(Side picked);

        public virtual string RowMoved => "";

        /// <summary>The group of a row in the list, by what is saved.</summary>
        public abstract string GroupOf(Side picked, Fact fact);

        /// <summary>The end of the sentence while nothing changes: "is with 1 team".</summary>
        public abstract string Idle(Said said);

        /// <summary>The line below: who gains and who loses. A loss is written in red, in front.</summary>
        public abstract (string Loss, string Text) Detail(Said said);

        /// <summary>Another headline than "[picked] [verb] [ticked]", or null.</summary>
        public virtual List<Run> Title(Said said) => null;

        /// <summary>Another word in a row than <see cref="RowPlus"/> and <see cref="RowLess"/>, or null.</summary>
        public virtual Run RowWord(Fact fact, Side side, IReadOnlyList<Item> picked, Draft draft) => null;

        /// <summary>Head of the column that lists what else a row has, by the side that has the ticks.</summary>
        public abstract string Also(Side ticked);

        /// <summary>Head of the last column of a list to pick from: who has it, or how many it has.</summary>
        public abstract string Counts(Side side);

        /// <summary>
        /// What a row has to do with the picked ones, such as the same business unit. Those come first, with that in the head of
        /// their group, and empty is for all others. Null: no such groups.
        /// </summary>
        public virtual string Near(Item item, Side picked, IReadOnlyList<Item> all) => null;

        /// <summary>Head of the group of the others.</summary>
        public virtual string Others => "";

        /// <summary>Who loses something by these changes, such as "112 people can lose access", or empty. They are not on screen.</summary>
        public virtual string Loss(IReadOnlyList<Change> changes, Draft draft) => "";

        /// <summary>What a team or form says about itself while it is picked from.</summary>
        public virtual string Holds(Item item, Row row, string oneWhat) => Text.Plural(row.Count, oneWhat);
    }

    /// <summary>Counting and listing.</summary>
    public static class Text
    {
        public static string Many(string one) => one == "person" ? "people" : one.EndsWith("ry") ? one.Substring(0, one.Length - 1) + "ies" : one + "s";

        public static string Plural(int count, string one) => $"{count:N0} {(count == 1 ? one : Many(one))}";

        public static string Listed(IReadOnlyCollection<string> parts) =>
            parts.Count < 2 ? string.Concat(parts) : string.Join(", ", parts.Take(parts.Count - 1)) + " and " + parts.Last();

        /// <summary>For a list that can be long: "A, B, C and 11 more".</summary>
        public static string Few(IReadOnlyCollection<string> parts, int limit = 5) =>
            parts.Count > limit + 1 ? $"{string.Join(", ", parts.Take(limit))} and {parts.Count - limit:N0} more" : Listed(parts);

        public static string Capital(string text) => text.Length == 0 ? text : char.ToUpper(text[0]) + text.Substring(1);

        /// <summary>"3 teams and Megan Bowen". Counts only: also a single one is counted instead of named.</summary>
        public static string Tally(IEnumerable<Item> items, bool countsOnly = false, string more = "") =>
            Listed(items.GroupBy(item => item.One).Select(own => own.Count() == 1 && !countsOnly
                ? own.First().FullName
                : $"{own.Count():N0} {(own.Count() == 1 ? own.Key : more + Many(own.Key))}").ToList());

        /// <summary>
        /// "9 people", or who it is if the number is not known. "Up to": somebody can be in two teams, or in a team and stand
        /// for themselves.
        /// </summary>
        public static string Heads(IReadOnlyCollection<Item> items)
        {
            if (items.Any(item => item.People == null)) return Tally(items);
            var isExact = items.Count < 2 || items.All(item => item.One == "user");
            return (isExact ? "" : "Up to ") + Plural(items.Sum(item => item.People.Value), "person");
        }

        internal static bool IsOne(IReadOnlyCollection<Item> items) =>
            items.All(item => item.People != null) ? items.Sum(item => item.People.Value) == 1 : items.Count == 1;
    }

    /// <summary>Role Assigner: security roles for teams and users.</summary>
    public sealed class AssignerWords : Words
    {
        public override string StartTitle => "Pick a role";

        public override string StartText => "Then tick the teams and users that should have it. You can also start with one of them. Nothing is written before you review it.";

        public override string Nobody => "nobody";

        public override (string, string) Plus(Side picked) => picked == Side.What ? ("goes to", "go to") : ("gets", "get");

        public override (string, string) Less(Side picked) => picked == Side.What ? ("leaves", "leave") : ("loses", "lose");

        public override string RowPlus(Side picked) => "will get it";

        public override string RowLess(Side picked) => "will lose it";

        public override string RowMoved => "unit changes";

        public override string GroupOf(Side picked, Fact fact) =>
            picked == Side.What ? (fact.Was ? "Has it" : "Does not have it") : fact.Was ? "Assigned" : "Not assigned";

        public override string Also(Side ticked) => ticked == Side.Who ? "Other roles" : "Others with it";

        public override string Counts(Side side) => side == Side.What ? "Given to" : "Roles";

        public override string Near(Item item, Side picked, IReadOnlyList<Item> all)
        {
            string UnitOf(Item one, bool isRole) => isRole ? one.From : one.Group;
            var first = UnitOf(all[0], picked == Side.What);
            var own = UnitOf(item, picked == Side.Who);
            if (first.Length == 0 || own.Length == 0 || all.Any(one => UnitOf(one, picked == Side.What) != first)) return null;
            return own == first ? first : "";
        }

        public override string Others => "other business units";

        public override string Loss(IReadOnlyList<Change> changes, Draft draft)
        {
            var losing = changes.Where(change => !change.IsAdded).Select(change => change.Who).Distinct().ToList();
            return losing.Count > 0 ? $"{Text.Heads(losing)} can lose access" : "";
        }

        public override string Idle(Said said)
        {
            var isMany = said.Picked.Count > 1;
            var on = said.Facts.Where(fact => fact.On > 0).Select(fact => fact.Item).ToList();
            if (said.Side == Side.What) return $"{(isMany ? "are" : "is")} with {(on.Count == 0 ? "nobody yet" : Text.Tally(on, countsOnly: true))}";
            return $"{(isMany ? "have" : "has")} {(on.Count == 0 ? "no roles yet" : Text.Plural(on.Count, isMany ? "different role" : "role"))}";
        }

        public override (string, string) Detail(Said said)
        {
            List<Item> Of(bool isAdded) => said.Changes.Where(change => change.IsAdded == isAdded).Select(change => change.Who).Distinct().ToList();
            var gain = Of(true);
            var loss = Of(false);
            var get = $"{Text.Heads(gain)} {(Text.IsOne(gain) ? "gets" : "get")}";
            if (loss.Count > 0) return ("", $"{Text.Heads(loss)} can lose access.{(gain.Count > 0 ? $" {get} a role." : "")}");
            if (gain.Count > 0) return ("", $"{get} {(said.Picked.Count > 1 ? "a role" : said.Side == Side.What ? "it" : "more")}. Nobody loses anything.");
            return ("", said.Side == Side.What ? "Tick who should have it, untick who should not." : "Tick a role to give it, untick it to take it away.");
        }
    }

    /// <summary>Role Manager: who sees apps, forms, views and dashboards.</summary>
    public sealed class ManagerWords : Words
    {
        /// <summary>The id of the first row in the list of roles: no restriction.</summary>
        public const string Everyone = "Everyone";

        /// <summary>Everyone and single roles exclude each other. Without any role left it is as open as it was before.</summary>
        public static readonly Rules Rules = new Rules
        {
            Tick = (row, saved, what, isOn, who) =>
            {
                // To take away what isn't there must not touch anything else.
                if (!isOn && !row.ContainsKey(what.Id)) return row;
                var wasOpen = saved.ContainsKey(Everyone);
                if (what.Id == Everyone) return isOn ? new Row { [Everyone] = Row.On } : wasOpen ? new Row() : saved;
                var next = isOn ? row.With(Everyone, null).With(what.Id, Row.On) : row.With(what.Id, null);
                return next.Count == 0 && wasOpen ? saved : next;
            },
            // Nobody is shut out who was let in meanwhile, and nobody new is needed beside everyone.
            Settle = (row, added) => row.ContainsKey(Everyone) ? new Row { [Everyone] = Row.On } : row,
            IsApart = (left, right) => left.Id == Everyone || right.Id == Everyone,
            Count = changes => 1
        };

        /// <summary>The filters of the tree. All but the last look at what is saved, so that a tick never hides its own row.</summary>
        public static Dictionary<string, Func<Item, IReadOnlyList<Item>, Draft, bool>> States()
        {
            bool Has(Item item, IReadOnlyList<Item> picked, Draft draft) => picked.Any(role => draft.Saved.Of(item.Id).ContainsKey(role.Id));
            bool IsOpen(Item item, Draft draft) => draft.Saved.Of(item.Id).ContainsKey(Everyone);
            return new Dictionary<string, Func<Item, IReadOnlyList<Item>, Draft, bool>>
            {
                ["Visible to this role"] = (item, picked, draft) => IsOpen(item, draft) || Has(item, picked, draft),
                ["Chosen for this role"] = Has,
                ["Open to everyone"] = (item, picked, draft) => IsOpen(item, draft),
                ["Hidden from this role"] = (item, picked, draft) => !IsOpen(item, draft) && !Has(item, picked, draft),
                ["Has changes"] = (item, picked, draft) => draft.IsChanged(item.Id)
            };
        }

        /// <summary>Those left without any role have to be decided before the review.</summary>
        public static string Problem(Draft draft, IEnumerable<Item> who)
        {
            if (draft.IsEmpty) return null;
            var first = who.FirstOrDefault(item => draft.IsChanged(item.Id) && draft.Wanted(item.Id).Count == 0);
            return first == null ? null : $"Choose at least one role for {first.Name}.";
        }

        public override string StartTitle => "Pick a role";

        public override string StartText => "Then tick the apps, forms, views and dashboards it should see. You can also start with one of them. Nothing is written before you review it.";

        public override string Nobody => "nothing";

        public override (string, string) Plus(Side picked) => picked == Side.What ? ("is added to", "are added to") : ("opens to", "open to");

        public override (string, string) Less(Side picked) => picked == Side.What ? ("is removed from", "are removed from") : ("closes for", "close for");

        public override string RowPlus(Side picked) => picked == Side.What ? "will be shown" : "will see it";

        public override string RowLess(Side picked) => picked == Side.What ? "will be hidden" : "will no longer see it";

        public override string GroupOf(Side picked, Fact fact) => picked == Side.What ? "" : fact.Was ? "Can see it" : "Not chosen";

        public override string Also(Side ticked) => ticked == Side.Who ? "Shown to" : "Also sees";

        public override string Counts(Side side) => side == Side.What ? "Can see" : "Open to";

        /// <summary>Those that were open to everyone and will not be.</summary>
        private static List<Item> Closing(IEnumerable<Change> changes, Draft draft) => changes.Select(change => change.Who).Distinct()
            .Where(item => draft.Saved.Of(item.Id).ContainsKey(Everyone) && !draft.Wanted(item.Id).ContainsKey(Everyone)).ToList();

        public override string Loss(IReadOnlyList<Change> changes, Draft draft)
        {
            var closed = Closing(changes, draft);
            return closed.Count > 0 ? $"{Text.Tally(closed)} {(closed.Count == 1 ? "closes" : "close")} for everybody else" : "";
        }

        public override string Holds(Item item, Row row, string oneWhat) => $"{item.One}, {(row.ContainsKey(Everyone) ? "everyone" : Text.Plural(row.Count, "role"))}";

        public override Run RowWord(Fact fact, Side side, IReadOnlyList<Item> picked, Draft draft)
        {
            var closes = new Run("closes for everyone else", Tint.Loss);
            if ((side == Side.What ? picked[0].Id : fact.Item.Id) == Everyone)
                return fact.Plus > 0 ? new Run("opens to everyone", Tint.Gain) : fact.Less > 0 ? closes : null;
            if (side != Side.What || !draft.Saved.Of(fact.Item.Id).ContainsKey(Everyone)) return null;
            // Without a tick, but visible.
            return fact.Plus > 0 ? closes : fact.On == 0 ? new Run("open to everyone" + (fact.Item.Remark.Length > 0 ? ", " + fact.Item.Remark : ""), fact.Item.Mark.Length > 0 ? Tint.Loss : Tint.Plain) : null;
        }

        private static string OpenTo(Row row, Func<string, Item> whatOf) =>
            row.ContainsKey(Everyone) ? "everyone"
            : row.Count == 0 ? "nobody"
            : row.Count > 3 ? Text.Plural(row.Count, "role")
            : Text.Listed(row.Keys.Select(id => whatOf(id)?.FullName ?? "an unknown role").OrderBy(name => name, StringComparer.CurrentCultureIgnoreCase).ToList());

        /// <summary>With many roles only the difference says anything: "opens to Basic User".</summary>
        private static bool SaysDifference(Said said) =>
            said.Picked.Any(item => said.Draft.Wanted(item.Id).Count > 3 && !said.Draft.Saved.Of(item.Id).ContainsKey(Everyone));

        public override List<Run> Title(Said said)
        {
            if (said.Side == Side.What || said.Changes.Count == 0 || SaysDifference(said)) return null;
            var texts = said.Picked.Select(item => OpenTo(said.Draft.Wanted(item.Id), said.WhatOf)).Distinct().ToList();
            var subject = said.Picked.Count > 1 ? Text.Plural(said.Picked.Count, "entry") : said.Picked[0].Name;
            return new List<Run>
            {
                new Run($"{subject} will be open {(texts.Count == 1 && texts[0] != "everyone" ? "only " : "")}to "),
                new Run(texts.Count > 1 ? "different roles" : texts[0], Tint.Gain)
            };
        }

        public override string Idle(Said said)
        {
            if (said.Side == Side.What)
            {
                var on = Text.Tally(said.Facts.Where(fact => fact.On > 0).Select(fact => fact.Item), countsOnly: true);
                return $"{(said.Picked[0].Id == Everyone ? "can see" : said.Picked.Count > 1 ? "are chosen for" : "is chosen for")} {(on.Length > 0 ? on : "nothing yet")}";
            }
            return said.Picked.Count > 1 ? "are open to different roles" : "is open to " + OpenTo(said.Draft.Wanted(said.Picked[0].Id), said.WhatOf);
        }

        public override (string, string) Detail(Said said)
        {
            var closed = Closing(said.Changes, said.Draft);
            // The headline says for whom it is open then, but not who loses it.
            var gone = said.Side == Side.Who && closed.Count == 0 && !SaysDifference(said)
                ? said.Changes.Where(change => !change.IsAdded && !said.Draft.Wanted(change.Who.Id).ContainsKey(Everyone)).Select(change => said.WhatOf(change.WhatId)?.FullName ?? "An unknown role").Distinct().ToList()
                : new List<string>();
            if (gone.Count > 0) return ($"{Text.Few(gone, 2)} will no longer see {(said.Picked.Count > 1 ? "some of them" : "it")}.", "This does not protect the data.");
            var after = said.Side == Side.Who && said.Picked.Count == 1 && said.Changes.Count > 0 ? said.Draft.Wanted(said.Picked[0].Id).Count : 0;
            if (closed.Count == 0 && after > 3) return ("", $"{Text.Plural(after, "role")} can see it then. This does not protect the data.");
            return closed.Count > 0
                ? ($"{Text.Tally(closed)} {(closed.Count == 1 ? "closes" : "close")} for everybody else.", $"Today everyone can see {(closed.Count == 1 ? "it" : "them")}.")
                : ("", "This decides what people see. It does not protect the data.");
        }
    }
}
