using System;
using System.Collections.Generic;
using System.Linq;
using AddonMirror;
using Xunit;

namespace BuMatrixSecurityRoleAssigner.Core.Tests
{
    /// <summary>
    /// Every order of events that is up to five steps long, compared with the shortest description of what should happen.
    /// The same file, apart from its namespace, in the Role Assigner and the Role Manager.
    /// </summary>
    public class SheetTests
    {
        /// <summary>One team "x", and which of the roles a and b it has. Mode: changes are only kept within the same one.</summary>
        private sealed class Data
        {
            public string Mode, Roles, Has;
        }

        private sealed class World
        {
            private readonly Tab _tab = new Tab("teams", "Teams", "team");
            public readonly MirrorModel Model;
            public readonly Sheet<Data> Sheet;

            // What should be there: saved, wanted, and whether an answer would still count.
            private Data _data;
            private string _wanted = "";
            private bool _isAsked;

            public World()
            {
                Model = new MirrorModel(new AssignerWords(), new Rules(), "Roles", "role", _tab);
                Sheet = new Sheet<Data>(Model, data => data.Roles.Select(id => new Item(id.ToString(), id.ToString(), "role")).ToList(), RowsOf,
                    (left, right) => left.Mode == right.Mode, data => _tab.Items = data == null ? new Item[0] : new[] { new Item("x", "X", "team") });
            }

            private static Rows RowsOf(Data data)
            {
                var row = new Row();
                foreach (var id in data.Has) row[id.ToString()] = Row.On;
                return new Rows { ["x"] = row };
            }

            /// <summary>What the user wants to change stays, everything else is as it was read.</summary>
            private string Carry(string has, string roles) => string.Concat("ab".Where(id => roles.Contains(id)
                && (_data.Has.Contains(id) != _wanted.Contains(id) ? _wanted : has).Contains(id)));

            public void Do(string step)
            {
                var parts = step.Split(' ');
                switch (parts[0])
                {
                    case "loaded":
                        var next = new Data { Mode = parts[1], Roles = parts[2], Has = parts[3].Trim('-') };
                        _wanted = _data?.Mode == next.Mode ? Carry(next.Has, next.Roles) : next.Has;
                        _data = next;
                        _isAsked = false;
                        Sheet.Loaded(new Data { Mode = next.Mode, Roles = next.Roles, Has = next.Has });
                        break;
                    case "read":
                        var has = parts[1].Trim('-');
                        if (_data != null)
                        {
                            has = string.Concat(has.Where(id => _data.Roles.Contains(id)));
                            _wanted = Carry(has, _data.Roles);
                            _data = new Data { Mode = _data.Mode, Roles = _data.Roles, Has = has };
                            _isAsked = false;
                        }
                        Sheet.Read(data => data.Has = has);
                        break;
                    case "tick":
                        if (_data == null || !_data.Roles.Contains(parts[1])) break;
                        _wanted = _wanted.Contains(parts[1]) ? _wanted.Replace(parts[1], "") : string.Concat((_wanted + parts[1]).OrderBy(id => id));
                        _isAsked = false;
                        Model.Pick(Side.Who, Model.Tab.Items);
                        Model.Toggle(new[] { Model.WhatOf(parts[1]) });
                        break;
                    case "ask":
                        _isAsked = _data != null && _data.Has != _wanted;
                        Assert.Equal(_isAsked, Sheet.Ask() != null);
                        break;
                    case "close":
                        Assert.Equal(_isAsked, Sheet.Close());
                        _isAsked = false;
                        break;
                    default:
                        _data = null;
                        _wanted = "";
                        _isAsked = false;
                        Sheet.Switched();
                        break;
                }
                Assert.Equal(_data == null, Sheet.Data == null);
                Assert.Equal(_wanted, string.Concat(Model.Draft.Wanted("x").Keys.OrderBy(id => id)));
                Assert.Equal((_data?.Has ?? "") == _wanted, Model.Draft.IsEmpty);
                Assert.Equal(Model.Draft.IsEmpty, Model.Changes.Count == 0);
            }
        }

        private static readonly string[] Steps = { "loaded 1 ab -", "loaded 1 ab a", "loaded 1 a a", "loaded 2 ab b", "read -", "read ab", "tick a", "tick b", "ask", "close", "switched" };

        [Fact]
        public void EveryOrderOfEvents_KeepsTheRules()
        {
            const int length = 5;
            var all = (int)Math.Pow(Steps.Length, length);
            for (var number = 0; number < all; number++)
            {
                var steps = new List<string>();
                for (int i = 0, rest = number; i < length; i++, rest /= Steps.Length) steps.Add(Steps[rest % Steps.Length]);
                // Without a load first nothing else can happen. Those orders are short enough to be in others.
                if (!steps[0].StartsWith("loaded") && steps[0] != "read ab") continue;
                var world = new World();
                try
                {
                    foreach (var step in steps) world.Do(step);
                }
                catch (Exception ex)
                {
                    throw new InvalidOperationException(string.Join(", ", steps), ex);
                }
            }
        }

        [Fact]
        public void WhatWasSettledOtherwise_IsNoChangeAnyMore()
        {
            var world = new World();
            foreach (var step in new[] { "loaded 1 ab -", "tick a", "tick b" }) world.Do(step);

            world.Sheet.Read(data => data.Has = "", change => change.WhatId != "a");

            Assert.Equal("b", Assert.Single(world.Model.Changes).WhatId);
        }
    }
}
