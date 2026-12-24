using System;
using System.Collections.Generic;
using System.Linq;
using AddonMirror;
using Xunit;

namespace AddonMirror.Tests
{
    /// <summary>
    /// The model of the Mirror design in every order of a few events, and in long random ones. What has to hold after each
    /// of them is in <see cref="BrokenRule"/>. What holds for any number of roles is proved in formal/proofs.py. The same
    /// file in every XrmToolBox tool.
    /// </summary>
    public class MirrorStateTests
    {
        private static readonly string[] On = Row.On;

        private static Rows Saved(params (string Who, string What, string[] Parts)[] all)
        {
            var rows = new Rows();
            foreach (var (who, what, parts) in all) rows[who] = rows.Of(who).With(what, parts);
            return rows;
        }

        private sealed class Step
        {
            public Step(string name, Action<MirrorModel> run)
            {
                Name = name;
                Run = run;
            }

            public string Name { get; }

            public Action<MirrorModel> Run { get; }

            public override string ToString() => Name;
        }

        /* ---- a small Role Assigner, and a small Role Manager ---- */

        private static readonly Item Basic = new Item("basic", "Basic User", "role"), Case = new Item("case", "Case Escalation", "role");
        private static readonly Item Sales = new Item("sales", "Sales", "team") { Group = "Europe", People = 41 }, Legal = new Item("legal", "Legal", "team") { Group = "Contoso", People = 6 },
            Megan = new Item("megan", "Megan Bowen", "user") { Group = "Contoso", People = 1 };

        private static MirrorModel Assigner()
        {
            var model = new MirrorModel(new AssignerWords(), new Rules { Fresh = (who, what) => new[] { who.Group } }, "Roles", "role",
                new Tab("teams", "Teams", "team") { Items = new[] { Legal, Sales }, PeopleHeader = "People", GroupHeader = "Business unit" },
                new Tab("users", "Users", "user") { Items = new[] { Megan }, GroupHeader = "Business unit" })
            {
                Parts = new PartChoice
                {
                    Title = "Role from business unit", Header = side => "From", NameOf = part => part,
                    Options = what => new[] { "Contoso", "Europe" }.Select(name => new KeyValuePair<string, string>(name, name))
                }
            };
            Read(model, new[] { Basic, Case }, new[] { Legal, Sales }, First, keepsChanges: false);
            return model;
        }

        // A role that is not in the list, because it could not be read.
        private static readonly Rows First = Saved(("sales", "case", new[] { "Europe" }), ("sales", "hidden", new[] { "Europe" }), ("legal", "hidden", new[] { "Contoso" })),
            Second = Saved(("sales", "basic", new[] { "Europe" }), ("legal", "case", new[] { "Contoso", "Europe" }));

        private static void Read(MirrorModel model, Item[] roles, Item[] teams, Rows saved, bool keepsChanges)
        {
            model.Tabs[0].Items = teams;
            model.Load(roles, saved, keepsChanges);
        }

        private static readonly Step[] AssignerSteps = Picks(Basic, Case).Concat(new[]
        {
            new Step("the same as Sales", model => { if (model.Lead == Side.Who && !model.IsPicked(Sales)) model.GiveSame(Sales); }),
            new Step("from Europe", model => PartOf(model, "Europe")),
            new Step("from Contoso", model => PartOf(model, "Contoso")),
            new Step("sort by number", model => model.Sort(ColumnKind.Holders)),
            new Step("sort by unit", model => model.Sort(ColumnKind.Parts)),
            new Step("filter Europe", model => { if (model.Groups().Contains("Europe")) model.Filter(group: "Europe"); }),
            new Step("teams", model => model.SwitchTab(model.Tabs[0])),
            new Step("users", model => model.SwitchTab(model.Tabs[1])),
            new Step("show Megan", model => model.Show(Side.Who, Megan)),
            new Step("read others", model => Read(model, new[] { Basic, Case }, new[] { Legal, Sales }, Second, keepsChanges: true)),
            new Step("read less", model => Read(model, new[] { Case }, new[] { Legal }, Second, keepsChanges: true)),
            new Step("another environment", model => Read(model, new[] { Basic, Case }, new[] { Legal, Sales }, First, keepsChanges: false))
        }).ToArray();

        private static readonly Item Everyone = new Item(ManagerWords.Everyone, ManagerWords.Everyone, "role") { IsFirst = true };
        private static readonly Item App = new Item("app", "Field Service", "app") { Places = new[] { "Field Service" } },
            Site = new Item("site", "Hazardous Site", "form") { Group = "Work Order", Places = new[] { "Field Service", "Quality Desk" } },
            Orders = new Item("orders", "Unscheduled Work Orders", "view") { Group = "Work Order", Places = new[] { "Field Service" } },
            // It has no place in the tree.
            Lost = new Item("lost", "Lost Form", "form") { Group = "Work Order", Places = new[] { "Old App" } };

        private static MirrorModel Manager()
        {
            var model = new MirrorModel(new ManagerWords(), ManagerWords.Rules, "Roles", "role", new Tab("all", "Apps, forms and views", "entry") { Items = new[] { App, Site, Orders, Lost } })
            {
                Tree = new Tree
                {
                    GroupName = "Table", States = ManagerWords.States(),
                    Places = new[] { new KeyValuePair<string, Item>("Field Service", App), new KeyValuePair<string, Item>("Quality Desk", null) }
                },
                WhoScope = new Scope { Label = "All solutions", Has = item => item == Orders, Options = new[] { new KeyValuePair<string, string>("service", "Service") } }
            };
            model.Problem = () => ManagerWords.Problem(model.Draft, model.AllWho);
            model.Load(new[] { Everyone, Basic, Case }, FirstForms, keepsChanges: false);
            return model;
        }

        private static readonly Rows FirstForms = Saved(("app", "basic", On), ("site", ManagerWords.Everyone, On), ("orders", "basic", On), ("orders", "case", On)),
            SecondForms = Saved(("app", "case", On), ("site", "basic", On), ("orders", ManagerWords.Everyone, On));

        private static readonly Step[] ManagerSteps = Picks(Everyone, Basic, Case).Concat(new[]
        {
            new Step("only what has changes", model => model.Filter(state: "Has changes")),
            new Step("only what it sees", model => model.Filter(state: "Visible to this role")),
            new Step("only forms", model => model.Filter(kind: "form")),
            new Step("only one app", model => model.Filter(group: "Quality Desk")),
            new Step("only one solution", model => model.WhoScope.Value = "service"),
            new Step("fold", model => model.Fold("Field Service/Work Order")),
            new Step("fold all", model => model.FoldAll()),
            new Step("show a form", model => model.Show(Side.Who, Site)),
            new Step("read others", model => model.Load(new[] { Everyone, Basic, Case }, SecondForms, keepsChanges: true)),
            new Step("read less", model => model.Load(new[] { Everyone, Case }, SecondForms, keepsChanges: true)),
            new Step("another environment", model => model.Load(new[] { Everyone, Basic, Case }, FirstForms, keepsChanges: false))
        }).ToArray();

        /// <summary>What every tool has.</summary>
        private static IEnumerable<Step> Picks(params Item[] roles) => roles.Select(role => new Step("pick " + role, model => model.Pick(Side.What, new[] { role }, role))).Concat(new[]
        {
            new Step("pick all roles", model => model.Pick(Side.What, model.What, model.What.Last())),
            new Step("pick the first row", model => model.Pick(Side.Who, model.Tab.Items.Take(1))),
            new Step("pick all rows", model => model.Pick(Side.Who, model.Tab.Items)),
            new Step("pick nothing", model => model.Pick(Side.What, new Item[0])),
            new Step("tick the first", model => Tick(model, 0)),
            new Step("tick the second", model => Tick(model, 1)),
            new Step("tick all", model => { if (Ticks(model).Count > 0) model.ToggleAll(Ticks(model)); }),
            new Step("search", model => { if (model.Lead != null) model.Find(MirrorModel.Other(model.Lead.Value), "s"); }),
            new Step("clear", model => model.ClearFilters(Side.Who)),
            new Step("discard", model => model.Discard())
        });

        private static List<Item> Ticks(MirrorModel model) =>
            model.Lead == null ? new List<Item>() : model.Lines(MirrorModel.Other(model.Lead.Value)).Where(line => line.Kind == LineKind.Tick).Select(line => line.Item).Distinct().ToList();

        private static void Tick(MirrorModel model, int index)
        {
            var all = Ticks(model);
            if (index < all.Count) model.Toggle(new[] { all[index] });
        }

        private static void PartOf(MirrorModel model, string part)
        {
            var item = Ticks(model).FirstOrDefault(one => model.FactOf(one).On > 0);
            if (item != null) model.SetPart(item, part, !model.PartsFor(item).First(one => one.Id == part).IsOn);
        }

        /* ---- what always holds ---- */

        private static string Order(MirrorModel model) => string.Join("|", new[] { Side.What, Side.Who }.SelectMany(model.Lines).Select(line => line.Level + line.Name));

        private static string RowText(Row row) => string.Join(",", row.Select(pair => pair.Key + string.Concat(pair.Value.OrderBy(part => part, StringComparer.Ordinal))).OrderBy(text => text, StringComparer.Ordinal));

        private static string WantedText(MirrorModel model) => string.Join(";", model.AllWho.Select(item => item.Id + ":" + RowText(model.Draft.Wanted(item.Id))));

        /// <summary>Everything that decides what comes next.</summary>
        private static string KeyOf(MirrorModel model) => string.Join("/", model.Lead, string.Join(",", model.Picked), model.Tab.Id, model.FindOf(Side.What) + "," + model.FindOf(Side.Who), model.GroupFilter + "," + model.KindFilter + "," + model.StateFilter + "," + model.WhoScope?.Value,
            model.SortedBy + "," + model.IsSortedDown, model.IsAnyFolded, Order(model), WantedText(model), string.Join(";", model.AllWho.Select(item => RowText(model.Draft.Saved.Of(item.Id)))), string.Join(",", model.What));

        /// <summary>The first rule that does not hold, or null.</summary>
        private static string BrokenRule(MirrorModel model)
        {
            var who = model.AllWho.ToList();
            if (model.Lead == null != (model.Picked.Count == 0)) return "a side leads exactly if something is picked";
            if (model.Lead != null && !model.Picked.All(model.Source(model.Lead.Value).Contains)) return "what is picked is in the list";
            if (model.Lead == Side.What && model.Picked.Count > 1 && model.Picked.Contains(Everyone)) return "Everyone is picked alone";
            if (model.StateFilter.Length > 0 && model.Lead != Side.What) return "only a role has a filter by state";
            if (model.GroupFilter.Length > 0 && !model.Groups().Contains(model.GroupFilter)) return "a filter is one that is offered";
            if (model.Draft.IsEmpty != (model.Total == 0)) return "there are changes exactly if there is something to review";
            if (model.IsReady && who.Any(item => model.Tree != null && model.Draft.IsChanged(item.Id) && model.Draft.Wanted(item.Id).Count == 0)) return "nothing is left without a role";
            foreach (var item in who)
            {
                var row = model.Draft.Wanted(item.Id);
                if (row.ContainsKey(ManagerWords.Everyone) && row.Count > 1) return "Everyone stands beside no role";
                if (row.Any(pair => pair.Value.Length == 0 || pair.Value.Distinct().Count() < pair.Value.Length)) return "every role comes from somewhere, and from there once";
                if (model.Draft.IsChanged(item.Id) && row.IsSame(model.Draft.Saved.Of(item.Id))) return "a row that is as saved is not a change";
                // Nobody could see or take back what happens to a role that is not in the list. Everyone takes the place of all of them.
                if (!row.ContainsKey(ManagerWords.Everyone) && model.Draft.Saved.Of(item.Id).Any(pair => model.WhatOf(pair.Key) == null && !(row.PartsOf(pair.Key)?.SequenceEqual(pair.Value) ?? false)) && model.Tree == null) return "a role that can't be seen stays";
            }
            var says = model.Say();
            if (model.Lead != null)
            {
                var other = MirrorModel.Other(model.Lead.Value);
                var facts = (other == Side.Who ? who : model.What.ToList()).Select(model.FactOf).ToList();
                foreach (var fact in facts)
                    if (fact.On - fact.Plus + fact.Less != fact.Before.Count(parts => parts != null)) return "the numbers of a row add up";
                // What is opened to everyone loses its single roles, but nobody loses it.
                var isLoss = model.Lead == Side.What ? facts.Any(fact => fact.Less > 0)
                    : model.Picked.Any(item => !model.Draft.Wanted(item.Id).ContainsKey(ManagerWords.Everyone) && model.Draft.Saved.Of(item.Id).Keys.Any(id => !model.Draft.Wanted(item.Id).ContainsKey(id)));
                foreach (var title in new[] { says.Title, says.ShortTitle })
                    if (isLoss && says.Loss.Length == 0 && title.All(run => run.Tint != Tint.Loss)) return "the sentence says that somebody loses something: " + says.PlainTitle;
                if (Ticks(model).Contains(Lost)) return "only what has a place in the tree can be ticked";
            }
            return null;
        }

        /// <summary>What a step may not do. Null if it did not.</summary>
        private static string BrokenStep(MirrorModel model, Step step)
        {
            var (order, wanted, state) = (Order(model), WantedText(model), model.StateFilter);
            var hadChanges = !model.Draft.IsEmpty;
            step.Run(model);
            if (step.Name.StartsWith("tick") || step.Name.StartsWith("from"))
            {
                // Only the filter for what has changes can lose a row by a tick.
                if (state != "Has changes" && Order(model) != order) return "a tick moves no row";
            }
            else if (!(step.Name.StartsWith("read") || step.Name.StartsWith("the same") || step.Name == "discard" || step.Name == "another environment") && WantedText(model) != wanted) return "only a tick changes what is wanted";
            if (step.Name == "read others" && !hadChanges && !model.Draft.IsEmpty) return "reading alone changes nothing";
            if ((step.Name == "discard" || step.Name == "another environment") && !model.Draft.IsEmpty) return "nothing is left of the changes";
            if (step.Name.StartsWith("show") && (model.Lead != Side.Who || model.Picked.Count != 1 || !model.Lines(Side.Who).Any(line => line.Item == model.Picked[0]))) return "what was asked for can be seen";
            return BrokenRule(model);
        }

        private static (int States, string Broken) Explore(Func<MirrorModel> start, Step[] steps, int depth)
        {
            var seen = new HashSet<string> { KeyOf(start()) };
            var paths = new List<Step[]> { new Step[0] };
            for (var level = 0; level < depth; level++)
            {
                var next = new List<Step[]>();
                foreach (var path in paths)
                foreach (var step in steps)
                {
                    var model = start();
                    foreach (var each in path) each.Run(model);
                    var broken = BrokenStep(model, step);
                    if (broken != null) return (seen.Count, $"{broken}, after: {string.Join(", ", path.Concat(new[] { step }))}");
                    if (seen.Add(KeyOf(model))) next.Add(path.Concat(new[] { step }).ToArray());
                }
                paths = next;
            }
            return (seen.Count, null);
        }

        private static string Walk(Func<MirrorModel> start, Step[] steps, int seed, int length)
        {
            var random = new Random(seed);
            var model = start();
            var path = new List<Step>();
            for (var i = 0; i < length; i++)
            {
                path.Add(steps[random.Next(steps.Length)]);
                var broken = BrokenStep(model, path.Last());
                if (broken != null) return $"{broken}, seed {seed}, after: {string.Join(", ", path.Skip(path.Count - 8))}";
            }
            return null;
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void InEveryOrderOfEvents_TheRulesHold(bool isManager)
        {
            var (states, broken) = Explore(isManager ? Manager : (Func<MirrorModel>)Assigner, isManager ? ManagerSteps : AssignerSteps, isManager ? 3 : 4);
            Assert.True(broken == null, broken);
            Assert.True(states > 500, $"only {states} states");
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void InLongRandomOrders_TheRulesHold(bool isManager)
        {
            for (var seed = 1; seed <= 25; seed++)
            {
                var broken = Walk(isManager ? Manager : (Func<MirrorModel>)Assigner, isManager ? ManagerSteps : AssignerSteps, seed, 200);
                Assert.True(broken == null, broken);
            }
        }

        /* ---- the same rules as in Power Platform ToolBox ---- */

        [Fact]
        public void ChangesAreCarriedOver_AsInPowerPlatformToolBox()
        {
            // Every row of the roles a and b, each from business unit 1, 2, both or not at all, in the order of rules.all.test.ts.
            var parts = new[] { new string[0], new[] { "1" }, new[] { "2" }, new[] { "1", "2" } };
            var all = parts.SelectMany(a => parts.Select(b => new Row().With("a", a).With("b", b))).ToList();
            var who = new Item("t", "t", "team");
            var hash = 0x811c9dc5;
            foreach (var saved in all)
            foreach (var wanted in all)
            foreach (var next in all)
            {
                var draft = new Draft(new Rules(), new Rows { ["t"] = saved });
                draft.Set("t", wanted);
                draft.Rebase(new Rows { ["t"] = next }, draft.Changes(new[] { who }));
                foreach (var letter in RowText(draft.Wanted("t")) + "\n") hash = unchecked((hash ^ letter) * 0x01000193);
            }
            Assert.Equal("9bfede35", hash.ToString("x"));
        }
    }
}
