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
    using System.Xml;

    using Nova.Common;
    using Nova.Common.Components;
    using Nova.Common.DataStructures;
    using Nova.Common.Waypoints;

    using NUnit.Framework;

    /// <summary>
    /// Fleet splits and merges, as ordered from the Split/Merge Fleet dialog. The same
    /// SplitMergeTask runs in the client (to preview the result) and on the server.
    /// </summary>
    [TestFixture]
    public class SplitMergeTaskTest
    {
        private const ushort Me = 1;

        // Each ship: 20 armor, 100 kT cargo, 200 mg fuel.
        private ShipDesign colonyShip;
        private EmpireData empire;
        private Fleet left;
        private Fleet right;

        [SetUp]
        public void SetUp()
        {
            colonyShip = MakeDesign(1, armor: 20, cargo: 100, fuel: 200);
            empire = new EmpireData();
            empire.Id = Me;

            left = MakeFleet("Left", 1, new NovaPoint(10, 10), 1);
            right = MakeFleet("Right", 2, new NovaPoint(10, 10), 3);
        }

        /// <summary>
        /// The bug: a merge always moved every ship into the ordering fleet, whatever was
        /// chosen in the dialog.
        /// </summary>
        [Test]
        public void PartialMergeMovesOnlyTheChosenShips()
        {
            SplitMergeTask task = MergeOrder(leftCount: 2, rightCount: 2);

            Assert.IsTrue(task.IsValid(left, right, empire, empire));
            task.Perform(left, right, empire, empire);

            Assert.AreEqual(2, left.Composition[colonyShip.Key].Quantity);
            Assert.AreEqual(2, right.Composition[colonyShip.Key].Quantity);
        }

        [Test]
        public void MergeCanMoveEveryShipToTheOtherFleet()
        {
            SplitMergeTask task = MergeOrder(leftCount: 0, rightCount: 4);

            Assert.IsTrue(task.IsValid(left, right, empire, empire));
            task.Perform(left, right, empire, empire);

            Assert.AreEqual(0, left.Composition.Count, "the ordering fleet should be empty (the server then removes it)");
            Assert.AreEqual(4, right.Composition[colonyShip.Key].Quantity);
        }

        /// <summary>
        /// The order reaches the server as XML; merges used to save only the other
        /// fleet's key, so the server could not know which ships to move.
        /// </summary>
        [Test]
        public void PartialMergeSurvivesSavingAndLoading()
        {
            SplitMergeTask loaded = SaveAndLoad(MergeOrder(leftCount: 2, rightCount: 2));

            Assert.AreEqual(right.Key, loaded.OtherFleetKey);
            Assert.IsTrue(loaded.IsValid(left, right, empire, empire));
            loaded.Perform(left, right, empire, empire);

            Assert.AreEqual(2, left.Composition[colonyShip.Key].Quantity);
            Assert.AreEqual(2, right.Composition[colonyShip.Key].Quantity);
        }

        /// <summary>
        /// Orders saved before this change carry no compositions. They must still work:
        /// everything goes into the ordering fleet, as before.
        /// </summary>
        [Test]
        public void OldMergeOrderStillMergesEverything()
        {
            XmlDocument xmldoc = new XmlDocument();
            xmldoc.LoadXml("<SplitMergeTask><RightKey>" + right.Key.ToString("X") + "</RightKey></SplitMergeTask>");
            SplitMergeTask old = new SplitMergeTask(xmldoc.DocumentElement);

            Assert.IsTrue(old.IsValid(left, right, empire, empire));
            old.Perform(left, right, empire, empire);

            Assert.AreEqual(4, left.Composition[colonyShip.Key].Quantity);
            Assert.AreEqual(0, right.Composition.Count);
        }

        [Test]
        public void MergeIsRefusedIfTheShipsHaveChanged()
        {
            // Asks for 5 ships between two fleets that have 4 (one was lost, say).
            SplitMergeTask task = MergeOrder(leftCount: 2, rightCount: 3);

            Assert.IsFalse(task.IsValid(left, right, empire, empire), "a merge must never make or lose ships");
            Assert.AreEqual(1, task.Messages.Count, "the player should be told why");
        }

        [Test]
        public void MergeIsRefusedIfTheFleetsAreApart()
        {
            right.Position = new NovaPoint(50, 50);
            SplitMergeTask task = MergeOrder(leftCount: 2, rightCount: 2);

            Assert.IsFalse(task.IsValid(left, right, empire, empire));
            Assert.AreEqual(1, task.Messages.Count);
        }

        [Test]
        public void MergeWithAFleetThatIsGoneDoesNothing()
        {
            SplitMergeTask task = MergeOrder(leftCount: 2, rightCount: 2);
            empire.OwnedFleets.Remove(right);

            Assert.IsFalse(task.IsValid(left, right, empire, empire));
            Assert.IsFalse(task.Perform(left, right, empire, empire));
            Assert.AreEqual(1, left.Composition[colonyShip.Key].Quantity);
            Assert.AreEqual(0, empire.TemporaryFleets.Count, "it used to fall through to the split code and make an empty fleet");
        }

        /// <summary>
        /// A token's Armor is the whole stack's; ships that move take their share.
        /// They used to arrive with no armor at all (shown as 100% damaged).
        /// </summary>
        [Test]
        public void MovedShipsKeepTheirArmor()
        {
            SplitMergeTask task = MergeOrder(leftCount: 2, rightCount: 2);
            task.Perform(left, right, empire, empire);

            Assert.AreEqual(40, left.Composition[colonyShip.Key].Armor, 1e-9);
            Assert.AreEqual(40, right.Composition[colonyShip.Key].Armor, 1e-9);
        }

        [Test]
        public void SplitKeepsArmorWithTheShips()
        {
            Fleet four = MakeFleet("Four", 3, new NovaPoint(10, 10), 4);
            SplitMergeTask task = new SplitMergeTask(Composition(3), Composition(1));

            Assert.IsTrue(task.IsValid(four, null, empire, empire));
            task.Perform(four, null, empire, empire);

            Assert.AreEqual(1, empire.TemporaryFleets.Count);
            Fleet split = empire.TemporaryFleets[0];
            Assert.AreEqual(3, four.Composition[colonyShip.Key].Quantity);
            Assert.AreEqual(60, four.Composition[colonyShip.Key].Armor, 1e-9);
            Assert.AreEqual(1, split.Composition[colonyShip.Key].Quantity);
            Assert.AreEqual(20, split.Composition[colonyShip.Key].Armor, 1e-9, "split-off ships used to have no armor");
        }

        [Test]
        public void CargoAndFuelThatNoLongerFitMoveWithTheShips()
        {
            // Two ships between them: 200 kT of cargo space, 400 mg of fuel space, all full.
            Fleet full = MakeFleet("Full", 4, new NovaPoint(10, 10), 2);
            full.Cargo.ColonistsInKilotons = 200;
            full.FuelAvailable = 400;
            right.Composition.Clear();
            right.Composition.Add(colonyShip.Key, new ShipToken(colonyShip, 1));

            // Move one of Full's ships to Right.
            SplitMergeTask task = new SplitMergeTask(Composition(1), Composition(2), right.Key);
            Assert.IsTrue(task.IsValid(full, right, empire, empire));
            task.Perform(full, right, empire, empire);

            Assert.AreEqual(100, full.Cargo.ColonistsInKilotons, "Full only has room for 100 kT now");
            Assert.AreEqual(100, right.Cargo.ColonistsInKilotons);
            Assert.AreEqual(200, full.FuelAvailable, 1e-9);
            Assert.AreEqual(200, right.FuelAvailable, 1e-9);
        }

        private SplitMergeTask MergeOrder(int leftCount, int rightCount)
        {
            return new SplitMergeTask(Composition(leftCount), Composition(rightCount), right.Key);
        }

        private Dictionary<long, ShipToken> Composition(int count)
        {
            // As the dialog builds it: every design present, even with 0 ships.
            Dictionary<long, ShipToken> composition = new Dictionary<long, ShipToken>();
            composition.Add(colonyShip.Key, new ShipToken(colonyShip, count));
            return composition;
        }

        private static SplitMergeTask SaveAndLoad(SplitMergeTask task)
        {
            XmlDocument xmldoc = new XmlDocument();
            xmldoc.AppendChild(task.ToXml(xmldoc));
            return new SplitMergeTask(xmldoc.DocumentElement);
        }

        private Fleet MakeFleet(string name, uint id, NovaPoint position, int ships)
        {
            Fleet fleet = new Fleet(name, Me, id, position);
            fleet.Composition.Add(colonyShip.Key, new ShipToken(colonyShip, ships));
            fleet.Waypoints.Add(new Waypoint { Position = position, Destination = name, Task = new NoTask() });
            empire.OwnedFleets.Add(fleet);
            return fleet;
        }

        private static ShipDesign MakeDesign(long key, int armor, int cargo, int fuel)
        {
            Hull hull = new Hull();
            hull.Modules = new List<HullModule>();
            hull.ArmorStrength = armor;
            hull.BaseCargo = cargo;
            hull.FuelCapacity = fuel;

            ShipDesign design = new ShipDesign(key);
            design.Blueprint = new Component();
            design.Blueprint.Properties.Add("Hull", hull);
            design.Update();
            return design;
        }
    }
}
