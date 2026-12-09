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
    using System;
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
    /// The fleet panel's Waypoint Task box: each choice becomes that task at the selected
    /// waypoint, as an order that reaches the server, and a colony ship told to colonise takes
    /// its planet. (The box used to sit below the bottom of the panel, wired to nothing.)
    /// </summary>
    [TestFixture]
    public class WaypointTaskTest
    {
        private const ushort Me = 1;
        private static readonly NovaPoint Here = new NovaPoint(10, 10);
        private static readonly NovaPoint Mars = new NovaPoint(40, 10);

        private EmpireData empire;
        private Stack<ICommand> commands;
        private Fleet ark;

        [SetUp]
        public void SetUp()
        {
            empire = new EmpireData();
            empire.Id = Me;
            commands = new Stack<ICommand>();

            // Ark is Here, heading for Mars at warp 5.
            ark = MakeFleet("Ark", 1, MakeDesign(1, false));
            ark.Waypoints.Add(new Waypoint { Position = new NovaPoint(Mars), Destination = "Mars", WarpFactor = 5, Task = new NoTask() });
        }

        /// <summary>
        /// The box's choices, as FleetDetail.Designer.cs lists them. The names come back from
        /// the task, so the box can show the choice again. "Lay Mines" and "Unload Cargo" used
        /// to load as no task: LoadTask dropped the result of taking out the space.
        /// </summary>
        [TestCase("None", typeof(NoTask))]
        [TestCase("Colonise", typeof(ColoniseTask))]
        [TestCase("Invade", typeof(InvadeTask))]
        [TestCase("Scrap", typeof(ScrapTask))]
        [TestCase("Unload Cargo", typeof(CargoTask))]
        [TestCase("Lay Mines", typeof(LayMinesTask))]
        public void EachChoiceInTheBoxIsThatTask(string choice, Type taskType)
        {
            IWaypointTask task = new Waypoint().LoadTask(choice, null);

            Assert.IsInstanceOf(taskType, task);
            Assert.AreEqual(choice, task.Name);
        }

        [Test]
        public void ChoosingATaskGivesThatWaypointAnOrder()
        {
            WaypointEdit.SetTask(commands, empire, ark, 1, "Colonise");

            Waypoint waypoint = ark.Waypoints[1];
            Assert.IsInstanceOf<ColoniseTask>(waypoint.Task);
            Assert.AreEqual("Mars", waypoint.Destination, "still going to Mars");
            Assert.AreEqual(Mars.X, waypoint.Position.X);
            Assert.AreEqual(5, waypoint.WarpFactor, "at the same speed");

            WaypointCommand order = (WaypointCommand)commands.Single();
            Assert.AreEqual(CommandMode.Edit, order.Mode);
            Assert.AreEqual(ark.Key, order.FleetKey);
            Assert.AreEqual(1, order.Index);
        }

        /// <summary>
        /// The orders file is how the server hears of it.
        /// </summary>
        [TestCase("Colonise")]
        [TestCase("Invade")]
        [TestCase("Scrap")]
        [TestCase("Unload Cargo")]
        [TestCase("Lay Mines")]
        public void TheOrderReachesTheServer(string choice)
        {
            WaypointEdit.SetTask(commands, empire, ark, 1, choice);

            XmlElement saved = CommandStack.ToXml(new XmlDocument(), commands);
            WaypointCommand order = (WaypointCommand)CommandStack.FromXml(saved).Single();

            Assert.AreEqual(choice, order.Waypoint.Task.Name);
            Assert.AreEqual(ark.Key, order.FleetKey);
            Assert.AreEqual(1, order.Index);
        }

        [Test]
        public void ChangingYourMindLeavesOneOrder()
        {
            WaypointEdit.SetTask(commands, empire, ark, 1, "Colonise");
            WaypointEdit.SetTask(commands, empire, ark, 1, "Scrap");
            WaypointEdit.SetWarp(commands, empire, ark, 1, 7);

            WaypointCommand order = (WaypointCommand)commands.Single();
            Assert.IsInstanceOf<ScrapTask>(order.Waypoint.Task, "a speed change keeps the task");
            Assert.AreEqual(7, order.Waypoint.WarpFactor);
        }

        /// <summary>
        /// Tidying away superseded orders used to match on the destination, not the fleet: a
        /// second fleet's speed change to the same star threw away the first fleet's order.
        /// </summary>
        [Test]
        public void AnotherFleetsOrderForTheSameStarIsKept()
        {
            Fleet escort = MakeFleet("Escort", 2, MakeDesign(2, false));
            escort.Waypoints.Add(new Waypoint { Position = new NovaPoint(Mars), Destination = "Mars", WarpFactor = 5, Task = new NoTask() });

            WaypointEdit.SetTask(commands, empire, ark, 1, "Colonise");
            WaypointEdit.SetWarp(commands, empire, escort, 1, 9);

            Assert.AreEqual(2, commands.Count);
            Assert.IsTrue(commands.OfType<WaypointCommand>().Any(c => c.FleetKey == ark.Key && c.Waypoint.Task is ColoniseTask));
        }

        [Test]
        public void OrdersForTwoWaypointsOfOneFleetAreBothKept()
        {
            ark.Waypoints.Add(new Waypoint { Position = new NovaPoint(70, 10), Destination = "Venus", WarpFactor = 5, Task = new NoTask() });

            WaypointEdit.SetTask(commands, empire, ark, 1, "Colonise");
            WaypointEdit.SetTask(commands, empire, ark, 2, "Scrap");

            Assert.AreEqual(2, commands.Count);
            Assert.IsInstanceOf<ColoniseTask>(ark.Waypoints[1].Task);
            Assert.IsInstanceOf<ScrapTask>(ark.Waypoints[2].Task);
        }

        [Test]
        public void UnloadCargoUnloadsEverythingAboard()
        {
            Star mars = MakeStar("Mars", Me, 5000);
            ark.InOrbit = mars;
            ark.Cargo.Ironium = 30;
            ark.Cargo.ColonistsInKilotons = 20;

            IWaypointTask unload = new Waypoint().LoadTask("Unload Cargo", null);
            Assert.IsTrue(unload.IsValid(ark, mars, empire, empire));
            unload.Perform(ark, mars, empire, empire);

            Assert.AreEqual(0, ark.Cargo.Mass);
            Assert.AreEqual(30, mars.ResourcesOnHand.Ironium);
            Assert.AreEqual(7000, mars.Colonists);
            Assert.AreEqual((int)Me, unload.Messages.Single().Audience, "only the owner hears of it");
        }

        /// <summary>
        /// The "has loaded cargo" message had no audience, and 0 means every player, so
        /// everyone heard of each load.
        /// </summary>
        [Test]
        public void OnlyTheOwnerHearsOfALoad()
        {
            Star mars = MakeStar("Mars", Me, 5000);
            ark.InOrbit = mars;
            CargoTask load = new CargoTask();
            load.Mode = CargoMode.Load;
            load.Amount.ColonistsInKilotons = 20;

            Assert.IsTrue(load.IsValid(ark, mars, empire, empire));
            load.Perform(ark, mars, empire, empire);

            Assert.AreEqual(20, ark.Cargo.ColonistsInKilotons);
            Assert.AreEqual(3000, mars.Colonists);
            Assert.AreEqual((int)Me, load.Messages.Single().Audience, "only the owner hears of it");
        }

        [Test]
        public void AnUnloadOfSetAmountsUnloadsJustThose()
        {
            Star mars = MakeStar("Mars", Me, 5000);
            ark.InOrbit = mars;
            ark.Cargo.Ironium = 30;
            ark.Cargo.ColonistsInKilotons = 20;

            CargoTask unload = new CargoTask();
            unload.Amount.Ironium = 10;
            unload.Perform(ark, mars, empire, empire);

            Assert.AreEqual(20, ark.Cargo.Ironium);
            Assert.AreEqual(20, ark.Cargo.ColonistsInKilotons);
            Assert.AreEqual(10, mars.ResourcesOnHand.Ironium);
        }

        /// <summary>
        /// The whole way: Colonise chosen for the colony ship's waypoint over an empty planet,
        /// then a turn.
        /// </summary>
        [Test]
        public void AColonyShipToldToColoniseTakesThePlanet()
        {
            ServerData server = new SimpleServerData();
            server.AllEmpires.Add(empire.Id, empire);

            Star mars = MakeStar("Mars", Global.Nobody, 0);
            mars.Position = new NovaPoint(Mars);
            server.AllStars.Add(mars.Key, mars);

            // Once it's ours, the planet update mines it, and mining divides by these.
            mars.MineralConcentration.Ironium = 50;
            mars.MineralConcentration.Boranium = 50;
            mars.MineralConcentration.Germanium = 50;

            // It also researches with Mars's output, and with no research costs (a bare test
            // race's) every tech level is free, so research would level up for ever.
            foreach (TechLevel.ResearchField field in Enum.GetValues(typeof(TechLevel.ResearchField)))
            {
                empire.Race.ResearchCosts[field] = 100;
            }
            empire.StarReports.Add(mars.Name, new StarIntel(mars, ScanLevel.None, 0));

            Fleet colonyShip = MakeFleet("Mayflower", 3, MakeDesign(3, true));
            colonyShip.Position = new NovaPoint(Mars);
            colonyShip.Waypoints[0] = new Waypoint { Position = new NovaPoint(Mars), Destination = "Mars", Task = new NoTask() };
            colonyShip.InOrbit = mars;
            colonyShip.Cargo.ColonistsInKilotons = 25;

            WaypointEdit.SetTask(commands, empire, colonyShip, 0, "Colonise");
            new SimpleTurnGenerator(server).Generate();

            Assert.AreEqual((int)Me, (int)mars.Owner);
            Assert.Greater(mars.Colonists, 0);
            Assert.IsFalse(empire.OwnedFleets.ContainsKey(colonyShip.Key), "the colony ship is used up");
        }

        private Fleet MakeFleet(string name, uint id, ShipDesign design)
        {
            Fleet fleet = new Fleet(name, Me, id, new NovaPoint(Here));
            fleet.Composition.Add(design.Key, new ShipToken(design, 1));
            fleet.Waypoints.Add(new Waypoint { Position = new NovaPoint(Here), Destination = "Here", Task = new NoTask() });
            empire.AddOrUpdateFleet(fleet);
            return fleet;
        }

        private static Star MakeStar(string name, ushort owner, int colonists)
        {
            Star star = new Star();
            star.Name = name;
            star.Position = new NovaPoint(Here);
            star.Owner = owner;
            star.Colonists = colonists;
            return star;
        }

        private static ShipDesign MakeDesign(long key, bool colonyModule)
        {
            // 100 kT of cargo; a colony ship also carries a colonisation module.
            Hull hull = new Hull();
            hull.Modules = new List<HullModule>();
            hull.ArmorStrength = 20;
            hull.BaseCargo = 100;
            hull.FuelCapacity = 200;

            if (colonyModule)
            {
                Component pod = new Component();
                pod.Properties.Add("Colonizer", new Colonizer());
                HullModule module = new HullModule();
                module.AllocatedComponent = pod;
                module.ComponentCount = 1;
                hull.Modules.Add(module);
            }

            ShipDesign design = new ShipDesign(key);
            design.Name = colonyModule ? "Colony Ship" : "Freighter";
            design.Blueprint = new Component();
            design.Blueprint.Properties.Add("Hull", hull);
            design.Update();
            return design;
        }
    }
}
