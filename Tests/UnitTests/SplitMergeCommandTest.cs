#region Copyright Notice
// ============================================================================
// Copyright (C) 2026 The Stars-Nova Project
//
// This file is part of Stars! Nova.
// See <http://sourceforge.net/projects/stars-nova/>.
//
// This program is free software; you can redistribute it and/or modify
// it under the terms of the GNU General Public License version 2 as
// published by the Free Software Foundation.
//
// This program is distributed in the hope that it will be useful,
// but WITHOUT ANY WARRANTY; without even the implied warranty of
// MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the
// GNU General Public License for more details.
//
// You should have received a copy of the GNU General Public License
// along with this program.  If not, see <http://www.gnu.org/licenses/>
// ===========================================================================
#endregion

namespace Nova.Tests.UnitTests
{
    using System.Collections.Generic;
    using System.Linq;
    using System.Xml;

    using Nova.Common;
    using Nova.Common.Commands;
    using Nova.Common.Components;
    using Nova.Common.DataStructures;
    using Nova.Common.Waypoints;
    using Nova.Server;

    using NUnit.Framework;

    /// <summary>
    /// Splits and merges happen at once: a SplitMergeCommand, applied by the client when the
    /// dialog closes and by the server as it reads orders, before any fleet moves. Also the
    /// saved-game side: reopening a game must keep the turn's orders.
    /// </summary>
    [TestFixture]
    public class SplitMergeCommandTest
    {
        private const ushort Me = 1;
        private static readonly NovaPoint Home = new NovaPoint(10, 10);

        private ShipDesign colonyShip;
        private EmpireData empire;
        private Fleet left;
        private Fleet right;

        [SetUp]
        public void SetUp()
        {
            colonyShip = MakeDesign(1);
            empire = new EmpireData();
            empire.Id = Me;
            left = MakeFleet("Left", 1, 1);
            right = MakeFleet("Right", 2, 3);
        }

        [Test]
        public void MergeHappensAtOnce()
        {
            SplitMergeCommand merge = Merge(leftCount: 2, rightCount: 2);

            Assert.IsTrue(merge.IsValid(empire));
            merge.ApplyToState(empire);

            Assert.AreEqual(2, left.Composition[colonyShip.Key].Quantity);
            Assert.AreEqual(2, right.Composition[colonyShip.Key].Quantity);
        }

        [Test]
        public void AnEmptiedFleetIsRemovedAtOnce()
        {
            Merge(leftCount: 0, rightCount: 4).ApplyToState(empire);

            Assert.IsFalse(empire.OwnedFleets.ContainsKey(left.Key));
            Assert.IsFalse(empire.FleetReports.ContainsKey(left.Key));
            Assert.AreEqual(4, empire.OwnedFleets[right.Key].Composition[colonyShip.Key].Quantity);
        }

        [Test]
        public void SplitMakesTheFleetItNames()
        {
            long newKey = KeyFor(Me, 10);
            SplitMergeCommand split = Split(right, keep: 2, newKey: newKey);

            Assert.IsTrue(split.IsValid(empire));
            split.ApplyToState(empire);

            Fleet made = empire.OwnedFleets[newKey];
            Assert.AreEqual(1, made.Composition[colonyShip.Key].Quantity);
            Assert.AreEqual(20, made.Composition[colonyShip.Key].Armor, 1e-9);
            Assert.AreEqual(Home, made.Position);
            Assert.AreEqual(2, right.Composition[colonyShip.Key].Quantity);
            Assert.AreEqual(KeyFor(Me, 11), empire.GetNextFleetKey(), "the fleet counter should move past the new key");
        }

        [Test]
        public void SplitIsRefusedWithAnotherEmpiresKey()
        {
            Assert.IsFalse(Split(right, keep: 2, newKey: KeyFor(2, 10)).IsValid(empire));
        }

        [Test]
        public void SplitIsRefusedWithAKeyInUse()
        {
            Assert.IsFalse(Split(right, keep: 2, newKey: left.Key).IsValid(empire));
        }

        [Test]
        public void MergeIsRefusedIfTheShipsDoNotAddUp()
        {
            Assert.IsFalse(Merge(leftCount: 3, rightCount: 3).IsValid(empire));
        }

        /// <summary>
        /// The order reaches the server (and a saved game) as XML.
        /// </summary>
        [Test]
        public void SplitSurvivesSavingAndLoading()
        {
            long newKey = KeyFor(Me, 10);
            ICommand loaded = SaveAndLoad(Split(right, keep: 2, newKey: newKey));

            Assert.IsInstanceOf<SplitMergeCommand>(loaded);
            Assert.AreEqual(right.Key, ((SplitMergeCommand)loaded).FleetKey);
            Assert.AreEqual(newKey, ((SplitMergeCommand)loaded).NewFleetKey);

            Assert.IsTrue(loaded.IsValid(empire));
            loaded.ApplyToState(empire);
            Assert.AreEqual(1, empire.OwnedFleets[newKey].Composition[colonyShip.Key].Quantity);
        }

        [Test]
        public void MergeSurvivesSavingAndLoading()
        {
            ICommand loaded = SaveAndLoad(Merge(leftCount: 2, rightCount: 2));

            Assert.IsTrue(loaded.IsValid(empire));
            loaded.ApplyToState(empire);
            Assert.AreEqual(2, left.Composition[colonyShip.Key].Quantity);
            Assert.AreEqual(2, right.Composition[colonyShip.Key].Quantity);
        }

        [Test]
        public void UnknownCommandTypeReadsAsNull()
        {
            XmlDocument xmldoc = new XmlDocument();
            xmldoc.LoadXml("<Command Type=\"NoSuchThing\" />");
            Assert.IsNull(CommandReader.Read(xmldoc.DocumentElement));
        }

        /// <summary>
        /// On the server: a split's new fleet exists as soon as the order is read, so a later
        /// order for it in the same turn (here a rename) works. As a waypoint task the split
        /// only happened during fleet movement, after every order had been checked, and an
        /// order for the new fleet was dropped.
        /// </summary>
        [Test]
        public void ServerSplitsBeforeLaterOrdersAndMovement()
        {
            ServerData server = MakeServer();
            long newKey = KeyFor(Me, 10);

            // ParseCommands pops the stack, so the first order goes on last.
            Stack<ICommand> orders = new Stack<ICommand>();
            orders.Push(new RenameFleetCommand(new Fleet(newKey), "Scouts"));
            orders.Push(Split(right, keep: 2, newKey: newKey));
            server.AllCommands[Me] = orders;

            new OrdersTurnGenerator(server).Generate();

            Fleet made = server.IterateAllFleets().Single(f => f.Key == newKey);
            Assert.AreEqual("Scouts", made.Name);
            Assert.AreEqual(1, made.Composition[colonyShip.Key].Quantity);
            Assert.AreEqual(2, right.Composition[colonyShip.Key].Quantity);
        }

        [Test]
        public void ServerMergeRemovesTheEmptiedFleet()
        {
            ServerData server = MakeServer();
            Stack<ICommand> orders = new Stack<ICommand>();
            orders.Push(Merge(leftCount: 4, rightCount: 0));
            server.AllCommands[Me] = orders;

            new OrdersTurnGenerator(server).Generate();

            Assert.IsFalse(server.IterateAllFleets().Any(f => f.Key == right.Key));
            Assert.AreEqual(4, left.Composition[colonyShip.Key].Quantity);
        }

        /// <summary>
        /// A waypoint split (orders saved before this change still make them) parks its new
        /// fleet in TemporaryFleets until the end-of-turn cleanup. The list was never emptied,
        /// so a split fleet later destroyed or merged away came back at every cleanup.
        /// </summary>
        [Test]
        public void ServerForgetsParkedFleetsOnceTheyAreOut()
        {
            ServerData server = MakeServer();
            Fleet parked = empire.MakeNewFleet(right, KeyFor(Me, 10));
            parked.Composition.Add(colonyShip.Key, new ShipToken(colonyShip, 1));
            empire.TemporaryFleets.Add(parked);

            server.CleanupFleets();
            Assert.IsTrue(empire.OwnedFleets.ContainsKey(parked.Key), "out of limbo");

            parked.Composition.Clear();
            server.CleanupFleets();

            Assert.IsFalse(empire.OwnedFleets.ContainsKey(parked.Key), "and gone for good once empty");
        }

        /// <summary>
        /// Reopening a game used to restore Research orders only; the rest of the turn's
        /// orders were never sent.
        /// </summary>
        [Test]
        public void SavedGameRestoresEveryOrderInOrder()
        {
            Stack<ICommand> saved = new Stack<ICommand>();
            saved.Push(new RenameFleetCommand(left, "First"));
            saved.Push(Merge(leftCount: 2, rightCount: 2));
            saved.Push(new RenameFleetCommand(left, "Last"));

            XmlDocument xmldoc = new XmlDocument();
            Stack<ICommand> restored = CommandStack.FromXml(CommandStack.ToXml(xmldoc, saved));

            Assert.AreEqual(3, restored.Count);
            Assert.AreEqual("Last", ((RenameFleetCommand)restored.Pop()).NewName);
            Assert.IsInstanceOf<SplitMergeCommand>(restored.Pop());
            Assert.AreEqual("First", ((RenameFleetCommand)restored.Pop()).NewName);
        }

        /// <summary>
        /// The reloaded turn starts from the turn file; this turn's orders are applied again
        /// so the client shows (and sends) what the player did before closing the game.
        /// </summary>
        [Test]
        public void ReopenedTurnReappliesItsOrders()
        {
            Stack<ICommand> commands = new Stack<ICommand>();
            commands.Push(Merge(leftCount: 4, rightCount: 0));
            commands.Push(new RenameFleetCommand(left, "Armada"));

            CommandStack.Reapply(commands, empire, savedThisTurn: true);

            Assert.AreEqual(4, left.Composition[colonyShip.Key].Quantity);
            Assert.AreEqual("Armada", left.Name);
            Assert.IsFalse(empire.OwnedFleets.ContainsKey(right.Key));
            Assert.AreEqual(2, commands.Count, "the orders are still there to send");
            Assert.IsInstanceOf<RenameFleetCommand>(commands.Peek(), "and still newest first");
        }

        [Test]
        public void OrdersFromAnEarlierTurnAreNotReapplied()
        {
            Stack<ICommand> commands = new Stack<ICommand>();
            commands.Push(Merge(leftCount: 4, rightCount: 0));

            CommandStack.Reapply(commands, empire, savedThisTurn: false);

            Assert.AreEqual(0, commands.Count);
            Assert.AreEqual(1, left.Composition[colonyShip.Key].Quantity);
            Assert.IsTrue(empire.OwnedFleets.ContainsKey(right.Key));
        }

        private SplitMergeCommand Merge(int leftCount, int rightCount)
        {
            SplitMergeTask task = new SplitMergeTask(Composition(leftCount), Composition(rightCount), right.Key);
            return new SplitMergeCommand(left.Key, task);
        }

        private SplitMergeCommand Split(Fleet fleet, int keep, long newKey)
        {
            int total = fleet.Composition[colonyShip.Key].Quantity;
            SplitMergeTask task = new SplitMergeTask(Composition(keep), Composition(total - keep));
            return new SplitMergeCommand(fleet.Key, task, newKey);
        }

        private Dictionary<long, ShipToken> Composition(int count)
        {
            Dictionary<long, ShipToken> composition = new Dictionary<long, ShipToken>();
            composition.Add(colonyShip.Key, new ShipToken(colonyShip, count));
            return composition;
        }

        private static ICommand SaveAndLoad(ICommand command)
        {
            XmlDocument xmldoc = new XmlDocument();
            xmldoc.AppendChild(command.ToXml(xmldoc));
            return CommandReader.Read(xmldoc.DocumentElement);
        }

        private static long KeyFor(ushort owner, uint id)
        {
            return ((long)owner << 32) | id;
        }

        private ServerData MakeServer()
        {
            ServerData server = new SimpleServerData();
            Star star = new Star();
            star.Name = "Home";
            star.Position = new NovaPoint(Home);
            server.AllStars.Add(star.Key, star);
            server.AllEmpires.Add(empire.Id, empire);
            return server;
        }

        private Fleet MakeFleet(string name, uint id, int ships)
        {
            Fleet fleet = new Fleet(name, Me, id, new NovaPoint(Home));
            fleet.Composition.Add(colonyShip.Key, new ShipToken(colonyShip, ships));
            fleet.Waypoints.Add(new Waypoint { Position = new NovaPoint(Home), Destination = "Home", Task = new NoTask() });
            empire.AddOrUpdateFleet(fleet);
            return fleet;
        }

        private static ShipDesign MakeDesign(long key)
        {
            // 20 armor, 100 kT cargo, 200 mg fuel per ship.
            Hull hull = new Hull();
            hull.Modules = new List<HullModule>();
            hull.ArmorStrength = 20;
            hull.BaseCargo = 100;
            hull.FuelCapacity = 200;

            ShipDesign design = new ShipDesign(key);
            design.Blueprint = new Component();
            design.Blueprint.Properties.Add("Hull", hull);
            design.Update();
            return design;
        }

        /// <summary>
        /// A whole turn without the files: orders come from ServerData.AllCommands.
        /// </summary>
        private class OrdersTurnGenerator : TurnGenerator
        {
            public OrdersTurnGenerator(ServerData serverState) : base(serverState)
            {
            }

            protected override void BackupTurn()
            {
            }

            protected override void ReadOrders()
            {
            }

            protected override void WriteIntel()
            {
            }

            protected override void CleanupOrders()
            {
            }
        }
    }
}
