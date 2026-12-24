using System;
using System.Collections.Generic;
using System.Linq;
using AddonMirror;
using Xunit;

namespace AddonMirror.Tests
{
    /// <summary>The rules of the Mirror design. The same file in every XrmToolBox tool.</summary>
    public class MirrorTests
    {
        private static readonly Item Sales = new Item("sales", "Sales", "team") { Group = "Europe", People = 41 }, Legal = new Item("legal", "Legal", "team") { Group = "Contoso", People = 6 },
            Megan = new Item("megan", "Megan Bowen", "user") { Group = "Contoso", People = 1 };
        private static readonly Item[] Roles = { new Item("basic", "Basic User", "role"), new Item("case", "Case Escalation", "role"), new Item("gdpr", "GDPR Officer", "role") };

        private static Rows Saved(params (string Who, string What, string[] Parts)[] all)
        {
            var rows = new Rows();
            foreach (var (who, what, parts) in all) rows[who] = rows.Of(who).With(what, parts);
            return rows;
        }

        private static string[] From(params string[] parts) => parts;

        private static MirrorModel Assigner(params (string, string, string[])[] saved)
        {
            var model = new MirrorModel(new AssignerWords(), new Rules { Fresh = (who, what) => new[] { who.Group } }, "Roles", "role",
                new Tab("teams", "Teams", "team") { Items = new[] { Legal, Sales }, PeopleHeader = "People", GroupHeader = "Business unit", Filter = "All business units" },
                new Tab("users", "Users", "user") { Items = new[] { Megan }, GroupHeader = "Business unit", Filter = "All business units" })
            {
                Parts = new PartChoice
                {
                    Title = "Role from business unit", Header = side => "From", NameOf = part => part,
                    Options = what => new[] { "Contoso", "Europe" }.Select(name => new KeyValuePair<string, string>(name, name))
                }
            };
            model.Load(Roles, Saved(saved), keepsChanges: false);
            return model;
        }

        private static string Title(MirrorModel model) => model.Say().PlainTitle;

        private static Line Row(MirrorModel model, Side side, string name) => model.Lines(side).First(line => line.Name == name && line.Kind != LineKind.Heading);

        private static void Tick(MirrorModel model, params Item[] items) => model.Toggle(items);

        [Fact]
        public void TheSentence_SaysWhatWillHappen_AndWhoCanLoseAccess()
        {
            var model = Assigner(("sales", "case", From("Europe")));
            Assert.Equal("Pick a role", Title(model));

            model.Pick(Side.What, new[] { Roles[1] });
            Assert.Equal("Case Escalation is with 1 team", Title(model));
            Tick(model, Legal);
            Tick(model, Megan);
            Assert.Equal("Case Escalation goes to Legal and Megan Bowen", Title(model));
            Assert.Equal("Up to 7 people get it. Nobody loses anything.", model.Say().Detail);
            Tick(model, Sales);
            Assert.Equal("Case Escalation goes to Legal and Megan Bowen and leaves Sales", Title(model));
            Assert.Equal("41 people can lose access. Up to 7 people get a role.", model.Say().Detail);
            Assert.Equal(3, model.Total);

            model.Pick(Side.Who, new[] { Legal });
            Assert.Equal("Legal gets Case Escalation", Title(model));
            Assert.Contains("2 other changes waiting.", model.Say().Detail);
        }

        [Fact]
        public void ATick_NeverMovesItsOwnRow()
        {
            var model = Assigner(("sales", "case", From("Europe")));
            model.Pick(Side.What, new[] { Roles[1] });
            string Names() => string.Join("|", model.Lines(Side.Who).Select(line => line.Name));
            Assert.Equal("Has it|Sales|Does not have it|Legal", Names());
            Tick(model, Legal);
            Tick(model, Sales);
            Assert.Equal("Has it|Sales|Does not have it|Legal", Names());
            Assert.Equal("Legal, will get it", model.Spoken(Side.Who, Row(model, Side.Who, "Legal")));
        }

        [Fact]
        public void ARoleComesBack_FromWhereItWas()
        {
            var model = Assigner(("legal", "case", From("Contoso", "Europe")));
            model.Pick(Side.What, new[] { Roles[1] });
            Tick(model, Legal);
            Assert.Equal(2, model.Total);
            Tick(model, Legal);
            Assert.Equal(0, model.Total);
        }

        [Fact]
        public void WithSeveralPicked_AMixedRowComesBackOnTheThirdClick()
        {
            var model = Assigner(("legal", "case", From("Contoso")));
            model.Pick(Side.What, new[] { Roles[0], Roles[1] });
            Assert.Equal("1 of 2", model.WordOf(model.FactOf(Legal)).Text);
            Tick(model, Legal);
            Assert.Equal(2, model.FactOf(Legal).On);
            Tick(model, Legal);
            Assert.Equal(0, model.FactOf(Legal).On);
            Tick(model, Legal);
            Assert.True(model.Draft.IsEmpty);
        }

        [Fact]
        public void TheBusinessUnit_CanBeChanged_AndTheLastOneTakesTheRole()
        {
            var model = Assigner(("legal", "case", From("Contoso")));
            model.Pick(Side.What, new[] { Roles[1] });
            model.SetPart(Legal, "Europe", true);
            model.SetPart(Legal, "Contoso", false);
            Assert.Equal("Case Escalation changes the business unit for Legal", Title(model));
            Assert.Equal("Europe", model.Cell(Row(model, Side.Who, "Legal"), ColumnKind.Parts));
            model.SetPart(Legal, "Europe", false);
            Assert.Equal("Case Escalation leaves Legal", Title(model));
        }

        [Fact]
        public void NewlyReadRows_KeepTheChanges_AndWhatSomebodyElseDid()
        {
            var model = Assigner(("sales", "case", From("Europe")), ("sales", "gdpr", From("Europe")));
            model.Pick(Side.What, new[] { Roles[1] });
            Tick(model, Sales);
            Tick(model, Legal);
            // Meanwhile somebody has given one role, taken another one, and made one of the changes.
            model.Load(Roles, Saved(("sales", "case", From("Europe", "Contoso")), ("sales", "basic", From("Europe")), ("legal", "case", From("Contoso"))), keepsChanges: true);
            var change = Assert.Single(model.Changes);
            Assert.Equal(("sales", "case", "Europe", false), (change.Who.Id, change.WhatId, change.Part, change.IsAdded));
            Assert.Equal(new[] { "Contoso" }, model.Draft.Wanted("sales").PartsOf("case"));
            Assert.Equal(Roles[1], Assert.Single(model.Picked));

            model.Load(Roles, new Rows(), keepsChanges: false);
            Assert.True(model.Draft.IsEmpty);
            Assert.Null(model.Lead);
        }

        [Fact]
        public void SameRolesAs_TakesTheOwnBusinessUnit()
        {
            var model = Assigner(("sales", "case", From("Europe")), ("sales", "gdpr", From("Contoso", "Europe")), ("legal", "basic", From("Contoso")));
            model.Pick(Side.Who, new[] { Legal });
            model.GiveSame(Sales);
            Assert.Equal(new[] { "Contoso" }, model.Draft.Wanted("legal").PartsOf("case"));
            Assert.Equal(new[] { "Contoso", "Europe" }, model.Draft.Wanted("legal").PartsOf("gdpr"));
            Assert.Equal("Legal gets 2 roles and loses Basic User", Title(model));
            Assert.Equal("Legal gets 2 roles and loses 1 role", string.Concat(model.Say().ShortTitle.Select(run => run.Text)));
        }

        [Fact]
        public void TheSearch_LooksThroughAllColumns_AndNamesComeFirst()
        {
            var model = Assigner(("sales", "case", From("Europe")), ("legal", "gdpr", From("Contoso")));
            model.Pick(Side.What, new[] { Roles[0] });
            model.Find(Side.Who, "gdpr contoso");
            Assert.Equal(Legal, model.Lines(Side.Who).Single(line => line.Kind == LineKind.Tick).Item);
            model.Find(Side.Who, "s");
            Assert.Equal(new[] { Sales, Legal }, model.Lines(Side.Who).Where(line => line.Kind == LineKind.Tick).Select(line => line.Item));
        }

        /* ---- apps, forms and views ---- */

        private static readonly Item Everyone = new Item(ManagerWords.Everyone, ManagerWords.Everyone, "role") { IsFirst = true };
        private static readonly Item App = new Item("app", "Field Service", "app") { Places = new[] { "Field Service" } },
            Site = new Item("site", "Hazardous Site", "form") { Group = "Work Order", Places = new[] { "Field Service", "Quality Desk" } },
            Orders = new Item("orders", "Unscheduled Work Orders", "view") { Group = "Work Order", Places = new[] { "Field Service" } };

        private static MirrorModel Manager(int roles = 3, params (string, string, string[])[] saved)
        {
            MirrorModel model = null;
            model = new MirrorModel(new ManagerWords(), ManagerWords.Rules, "Roles", "role", new Tab("all", "Apps, forms and views", "entry") { Items = new[] { App, Site, Orders }, Filter = "All apps" })
            {
                Tree = new Tree
                {
                    GroupName = "Table", States = ManagerWords.States(),
                    Places = new[] { new KeyValuePair<string, Item>("Field Service", App), new KeyValuePair<string, Item>("Quality Desk", null) }
                },
                WhoScope = new Scope { Label = "All solutions", Has = item => item == Orders }
            };
            model.Problem = () => ManagerWords.Problem(model.Draft, model.AllWho);
            model.Load(new[] { Everyone }.Concat(Enumerable.Range(1, roles).Select(i => new Item("r" + i, "Role " + i, "role"))).ToList(), Saved(saved), keepsChanges: false);
            return model;
        }

        [Fact]
        public void TheTree_ShowsAppTableForm_AndAFormUnderEachApp()
        {
            var model = Manager(3, ("site", "r1", Row_On), ("orders", ManagerWords.Everyone, Row_On));
            model.Pick(Side.What, new[] { model.What[1] });
            string Shape() => string.Join("|", model.Lines(Side.Who).Select(line => line.Level + line.Name));
            Assert.Equal("1Field Service|2Work Order|3Hazardous Site|3Unscheduled Work Orders|1Quality Desk|2Work Order|3Hazardous Site", Shape());
            model.Fold("Field Service");
            Assert.Equal("1Field Service|1Quality Desk|2Work Order|3Hazardous Site", Shape());
            // A search shows what it finds, also where it was folded. A solution narrows it further.
            model.Find(Side.Who, "work order");
            model.WhoScope.Value = "service";
            Assert.Equal("1Field Service|2Work Order|3Unscheduled Work Orders", Shape());
            model.ClearFilters(Side.Who);
            Assert.False(model.IsFiltered(Side.Who));
            model.Filter(state: "Visible to this role");
            Assert.Equal("1Field Service|1Quality Desk|2Work Order|3Hazardous Site", Shape());
        }

        private static string[] Row_On => AddonMirror.Row.On;

        [Fact]
        public void EveryoneAndSingleRoles_ExcludeEachOther()
        {
            var model = Manager(3, ("site", ManagerWords.Everyone, Row_On));
            model.Pick(Side.What, new[] { model.What[1] });
            Tick(model, Site);
            Assert.Equal("Hazardous Site closes for everybody else.", model.Say().Loss);
            Assert.Equal(1, model.Total);
            Assert.Equal("closes for everyone else", model.WordOf(model.FactOf(Site)).Text);
            Tick(model, Site);
            Assert.True(model.Draft.IsEmpty);

            model.Pick(Side.What, new[] { Everyone });
            Tick(model, Site);
            Assert.Equal("Choose at least one role for Hazardous Site.", model.Say().Loss);
            Assert.False(model.IsReady);
        }

        [Theory]
        // Somebody has added a role, opened it to everyone, or closed it.
        [InlineData("r1", "Everyone", "r1 r2", "Everyone")]
        [InlineData("r1", "r1 r3", "Everyone", "Everyone")]
        [InlineData("r1", "r3", "Everyone", "Everyone")]
        [InlineData("Everyone", "r1", "r2", "r2 r1")]
        [InlineData("Everyone", "", "r2", "r2")]
        public void SomebodyElsesChange_NeverLeavesWhatNoTickCouldGive(string saved, string wanted, string next, string expected)
        {
            Row Of(string ids)
            {
                var row = new Row();
                foreach (var id in ids.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries)) row[id] = Row_On;
                return row;
            }
            var draft = new Draft(ManagerWords.Rules, new Rows { ["site"] = Of(saved) });
            draft.Set("site", Of(wanted));
            draft.Rebase(new Rows { ["site"] = Of(next) }, draft.Changes(new[] { Site }));
            Assert.Equal(expected, string.Join(" ", draft.Wanted("site").Keys));
        }

        [Fact]
        public void WithManyRoles_TheCountStandsInFront_AndOnlyTheDifferenceIsSaid()
        {
            var model = Manager(200, Enumerable.Range(1, 120).Select(i => ("site", "r" + i, Row_On)).ToArray());
            model.Pick(Side.What, new[] { model.What[1] });
            Assert.StartsWith("120 roles: Role 1, ", model.Cell(Row(model, Side.Who, "Hazardous Site"), ColumnKind.Also));
            model.Find(Side.Who, "role 77");
            Assert.StartsWith("120 roles: Role 1, Role 10, ", model.Cell(Row(model, Side.Who, "Hazardous Site"), ColumnKind.Also));
            model.ClearFilters();

            model.Pick(Side.Who, new[] { Site });
            Assert.Equal("Hazardous Site is open to 120 roles", Title(model));
            Assert.Equal(120, model.Lines(Side.What).First(line => line.Name == "Can see it").Inside.Count);
            Tick(model, model.What[150]);
            Tick(model, model.What[5]);
            Assert.Equal("Hazardous Site opens to Role 150 and closes for Role 5", Title(model));
            Assert.Equal("120 roles can see it then. This does not protect the data.", model.Say().Detail);
        }
    }
}
