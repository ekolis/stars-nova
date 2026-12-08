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
    using System.Xml;

    using Nova.Common;
    using Nova.Common.Commands;
    using Nova.Common.Components;
    using Nova.Common.DataStructures;
    using Nova.Common.Waypoints;
    using Nova.Server;

    using NUnit.Framework;

    /// <summary>
    /// Cargo moved in the client's cargo dialogs (planet and ship, or ship and ship) must
    /// still be aboard after the turn is generated.
    /// </summary>
    /// <remarks>
    /// Each test builds two copies of the same start-of-turn world: the client's, which the
    /// dialogs change at once, and the server's, which learns of it only from the orders
    /// file. A turn is generated from those orders, and the server's fleets go back to the
    /// client through the fleet's XML, as in the intel file.
    /// </remarks>
    [TestFixture]
    public class CargoTransferTest
    {
        private const ushort Me = 1;
        private const string HomeName = "Home";
        private const string AwayName = "Away";
        private static readonly NovaPoint HomeAt = new NovaPoint(100, 100);

        // 200 ly away: a year at warp 6 (36 ly) leaves the fleet in deep space.
        private static readonly NovaPoint AwayAt = new NovaPoint(100, 300);

        private World client;
        private World server;
        private Stack<ICommand> orders;

        [SetUp]
        public void SetUp()
        {
            client = new World();
            server = new World();
            orders = new Stack<ICommand>();
        }

        // ---------------------------------------------------------------------
        // Planet and ship (the Cargo button on the fleet or planet panel)
        // ---------------------------------------------------------------------

        /// <summary>
        /// Matthew's report: route the freighter, load it, generate the turn. The freighter
        /// set off, but empty.
        /// </summary>
        [Test]
        public void LoadedAfterSettingTheRouteLeavesLoaded()
        {
            SetRoute(client.Freighter, AwayAt, AwayName);
            CargoDialog(client.Freighter, Load(ironium: 40, germanium: 20, colonists: 30));

            Generate();

            Assert.AreNotEqual(HomeAt, server.Freighter.Position, "on its way");
            AssertCargo(Load(ironium: 40, germanium: 20, colonists: 30), server.Freighter.Cargo, "aboard on the server");
            AssertCargo(Load(ironium: 40, germanium: 20, colonists: 30), ThroughIntel(server.Freighter).Cargo, "and in the intel");
        }

        [Test]
        public void LoadedBeforeSettingTheRouteLeavesLoaded()
        {
            CargoDialog(client.Freighter, Load(ironium: 40, germanium: 20, colonists: 30));
            SetRoute(client.Freighter, AwayAt, AwayName);

            Generate();

            Assert.AreNotEqual(HomeAt, server.Freighter.Position, "on its way");
            AssertCargo(Load(ironium: 40, germanium: 20, colonists: 30), server.Freighter.Cargo, "aboard on the server");
            AssertCargo(Load(ironium: 40, germanium: 20, colonists: 30), ThroughIntel(server.Freighter).Cargo, "and in the intel");
        }

        /// <summary>
        /// What leaves the ship lands on the planet, and what the ship takes leaves it, before
        /// the year's mining, growth and production.
        /// </summary>
        [Test]
        public void ThePlanetGivesAndTakesWhenTheOrdersAreRead()
        {
            client.Freighter.Cargo = Load(boranium: 25, colonists: 10);
            server.Freighter.Cargo = Load(boranium: 25, colonists: 10);
            SetRoute(client.Freighter, AwayAt, AwayName);

            CargoDialog(client.Freighter, Load(ironium: 40, boranium: 5, colonists: 30));

            int ironium = 0, boranium = 0, colonists = 0;
            Generate(() =>
            {
                ironium = server.Home.ResourcesOnHand.Ironium;
                boranium = server.Home.ResourcesOnHand.Boranium;
                colonists = server.Home.Colonists;
            });

            Assert.AreEqual(World.HomeIronium - 40, ironium, "ironium taken");
            Assert.AreEqual(World.HomeBoranium + 20, boranium, "boranium left");
            Assert.AreEqual(World.HomeColonists - (20 * Global.ColonistsPerKiloton), colonists, "colonists taken");
            AssertCargo(Load(ironium: 40, boranium: 5, colonists: 30), server.Freighter.Cargo, "aboard on the server");
        }

        [Test]
        public void UnloadedCargoStaysOnThePlanet()
        {
            client.Freighter.Cargo = Load(ironium: 60, colonists: 20);
            server.Freighter.Cargo = Load(ironium: 60, colonists: 20);
            SetRoute(client.Freighter, AwayAt, AwayName);

            CargoDialog(client.Freighter, Load(ironium: 10));

            int ironium = 0, colonists = 0;
            Generate(() =>
            {
                ironium = server.Home.ResourcesOnHand.Ironium;
                colonists = server.Home.Colonists;
            });

            Assert.AreEqual(World.HomeIronium + 50, ironium);
            Assert.AreEqual(World.HomeColonists + (20 * Global.ColonistsPerKiloton), colonists);
            AssertCargo(Load(ironium: 10), server.Freighter.Cargo, "what's left aboard");
        }

        // ---------------------------------------------------------------------
        // Ship and ship (the cargo transfer button on the fleet panel)
        // ---------------------------------------------------------------------

        [Test]
        public void ShipToShipTransferIsKept()
        {
            // The tanker carries 30 I, 20 B, 10 G, 40 kT colonists and 150 mg of fuel.
            SetRoute(client.Freighter, AwayAt, AwayName);

            TransferDialog(client.Freighter, client.Tanker, Load(ironium: 30, colonists: 25), fuelAfter: 120);

            Generate();

            Assert.AreNotEqual(HomeAt, server.Freighter.Position, "on its way");
            AssertCargo(Load(ironium: 30, colonists: 25), server.Freighter.Cargo, "the freighter's, on the server");
            AssertCargo(Load(boranium: 20, germanium: 10, colonists: 15), server.Tanker.Cargo, "the tanker's, on the server");
            Assert.AreEqual(120, server.Freighter.FuelAvailable, 1e-9, "the freighter's fuel");
            Assert.AreEqual(80, server.Tanker.FuelAvailable, 1e-9, "the tanker's fuel");
            AssertCargo(Load(ironium: 30, colonists: 25), ThroughIntel(server.Freighter).Cargo, "the freighter's, in the intel");
            AssertCargo(Load(boranium: 20, germanium: 10, colonists: 15), ThroughIntel(server.Tanker).Cargo, "the tanker's, in the intel");
        }

        [Test]
        public void ShipToShipTransferBackIsKept()
        {
            client.Freighter.Cargo = Load(germanium: 70);
            server.Freighter.Cargo = Load(germanium: 70);

            // Everything of the tanker's onto the freighter, 30 G the other way.
            TransferDialog(client.Freighter, client.Tanker, Load(ironium: 30, boranium: 20, germanium: 50), fuelAfter: 100);

            Generate();

            AssertCargo(Load(ironium: 30, boranium: 20, germanium: 50), server.Freighter.Cargo, "the freighter's");
            AssertCargo(Load(germanium: 30, colonists: 40), server.Tanker.Cargo, "the tanker's");
        }

        // ---------------------------------------------------------------------
        // The order itself
        // ---------------------------------------------------------------------

        [Test]
        public void TheClientShowsAPlanetTransferAtOnce()
        {
            CargoTransferCommand command = CargoDialog(client.Freighter, Load(ironium: 40, colonists: 30));

            Assert.IsNotNull(command);
            Assert.AreSame(command, orders.Peek(), "and it goes with the orders");
            AssertCargo(Load(ironium: 40, colonists: 30), client.Freighter.Cargo, "the freighter");
            Assert.AreEqual(World.HomeIronium - 40, client.Home.ResourcesOnHand.Ironium);
            Assert.AreEqual(World.HomeColonists - (30 * Global.ColonistsPerKiloton), client.Home.Colonists);
        }

        [Test]
        public void TheClientShowsAShipTransferAtOnce()
        {
            TransferDialog(client.Freighter, client.Tanker, Load(germanium: 10, colonists: 40), fuelAfter: 70);

            AssertCargo(Load(germanium: 10, colonists: 40), client.Freighter.Cargo, "the freighter");
            AssertCargo(Load(ironium: 30, boranium: 20), client.Tanker.Cargo, "the tanker");
            Assert.AreEqual(70, client.Freighter.FuelAvailable, 1e-9);
            Assert.AreEqual(130, client.Tanker.FuelAvailable, 1e-9);
        }

        [Test]
        public void NothingMovedGivesNoOrder()
        {
            Assert.IsNull(CargoDialog(client.Freighter, Load()));
            Assert.IsNull(TransferDialog(client.Freighter, client.Tanker, Load(), fuelAfter: 50));
            Assert.AreEqual(0, orders.Count);
        }

        [Test]
        public void TheOrderReadsBackAsWritten()
        {
            client.Freighter.Cargo = Load(boranium: 25);
            CargoTransferCommand planet = CargoDialog(client.Freighter, Load(ironium: 40, boranium: 5));
            CargoTransferCommand ships = TransferDialog(client.Freighter, client.Tanker, Load(ironium: 30, boranium: 5, germanium: 10), fuelAfter: 20);

            CargoTransferCommand planetRead = SaveAndLoad(planet);
            Assert.AreEqual(client.Freighter.Key, planetRead.FleetKey);
            Assert.AreEqual(HomeName, planetRead.StarName);
            Assert.AreEqual(0, planetRead.OtherFleetKey);
            AssertCargo(Load(ironium: 40, boranium: -20), planetRead.ToFleet, "a planet order");
            Assert.AreEqual(0, planetRead.FuelToFleet);

            CargoTransferCommand shipsRead = SaveAndLoad(ships);
            Assert.AreEqual(client.Freighter.Key, shipsRead.FleetKey);
            Assert.IsNull(shipsRead.StarName);
            Assert.AreEqual(client.Tanker.Key, shipsRead.OtherFleetKey);
            AssertCargo(Load(ironium: -10, germanium: 10), shipsRead.ToFleet, "a fleet order");
            Assert.AreEqual(-30, shipsRead.FuelToFleet);
        }

        [Test]
        public void CantTakeMoreThanThePlanetHas()
        {
            client.Home.ResourcesOnHand.Germanium = 15;

            Assert.IsNull(CargoDialog(client.Freighter, Load(germanium: 16)));
            AssertCargo(Load(), client.Freighter.Cargo, "nothing moved");
            Assert.AreEqual(15, client.Home.ResourcesOnHand.Germanium);
        }

        [Test]
        public void CantOverfillTheHold()
        {
            // The tanker's 100 kT hold is full already.
            client.Freighter.Cargo = Load(ironium: 90);

            Assert.IsNull(CargoDialog(client.Freighter, Load(ironium: 60, boranium: 41)), "from the planet");
            Assert.IsNull(TransferDialog(client.Freighter, client.Tanker, Load(ironium: 90, boranium: 11), fuelAfter: 50), "from the tanker");
            Assert.IsNull(TransferDialog(client.Freighter, client.Tanker, Load(ironium: 89), fuelAfter: 50), "to the tanker");
            Assert.AreEqual(0, orders.Count);
            AssertCargo(Load(ironium: 90), client.Freighter.Cargo, "nothing moved");
        }

        [Test]
        public void AnOverfullHoldCanStillUnload()
        {
            client.Freighter.Cargo = Load(ironium: 120);

            Assert.IsNotNull(CargoDialog(client.Freighter, Load(ironium: 110)));
            AssertCargo(Load(ironium: 110), client.Freighter.Cargo, "unloaded");
        }

        [Test]
        public void OnlyAtTheEmpiresOwnPlanet()
        {
            client.Empire.OwnedStars.Remove(client.Home);

            Assert.IsNull(CargoDialog(client.Freighter, Load(ironium: 10)));
        }

        [Test]
        public void OnlyWithAFleetInTheSamePlace()
        {
            client.Tanker.Position = new NovaPoint(101, 100);

            Assert.IsNull(TransferDialog(client.Freighter, client.Tanker, Load(ironium: 10), fuelAfter: 50));
        }

        /// <summary>
        /// Two full holds swap their loads. Done one commodity at a time, the first move would
        /// find the other hold full.
        /// </summary>
        [Test]
        public void FullHoldsSwapInOneGo()
        {
            client.Freighter.Cargo = Load(ironium: 100);
            client.Tanker.Cargo = Load(boranium: 100);

            Assert.IsNotNull(TransferDialog(client.Freighter, client.Tanker, Load(boranium: 100), fuelAfter: 50));
            AssertCargo(Load(boranium: 100), client.Freighter.Cargo, "the freighter");
            AssertCargo(Load(ironium: 100), client.Tanker.Cargo, "the tanker");
        }

        /// <summary>
        /// The dialog counts whole mg of fuel, from the fleet's fuel rounded down. Fuel that
        /// won't fit stays where it was, and none is made or lost.
        /// </summary>
        [Test]
        public void FuelIsKeptToWhatFits()
        {
            client.Freighter.FuelAvailable = 199.5;

            // The dialog showed 199 of 200; the player filled it to 200.
            TransferDialog(client.Freighter, client.Tanker, Load(), fuelAfter: 200);

            Assert.AreEqual(200, client.Freighter.FuelAvailable, 1e-9);
            Assert.AreEqual(149.5, client.Tanker.FuelAvailable, 1e-9);
        }

        /// <summary>
        /// Reopening a game reloads the turn file (the start of the turn) and applies the turn's
        /// orders again. The transfer is redone there too; the old waypoint orders only put
        /// the waypoints back, not the cargo.
        /// </summary>
        [Test]
        public void AReopenedTurnRedoesTheTransfer()
        {
            CargoDialog(client.Freighter, Load(ironium: 40));
            TransferDialog(client.Tanker, client.Freighter, Load(boranium: 20, germanium: 10, colonists: 40), fuelAfter: 150);

            // The server's world stands in for the reloaded turn file.
            Stack<ICommand> restored = CommandStack.FromXml(CommandStack.ToXml(new XmlDocument(), orders));
            CommandStack.Reapply(restored, server.Empire, savedThisTurn: true);

            Assert.AreEqual(2, restored.Count, "both orders still to send");
            AssertCargo(Load(ironium: 70), server.Freighter.Cargo, "the freighter");
            AssertCargo(Load(boranium: 20, germanium: 10, colonists: 40), server.Tanker.Cargo, "the tanker");
            Assert.AreEqual(World.HomeIronium - 40, server.Home.ResourcesOnHand.Ironium);
        }

        // ---------------------------------------------------------------------

        private static CargoTransferCommand SaveAndLoad(ICommand command)
        {
            XmlDocument xmldoc = new XmlDocument();
            xmldoc.AppendChild(command.ToXml(xmldoc));
            return (CargoTransferCommand)CommandReader.Read(xmldoc.DocumentElement);
        }

        /// <summary>
        /// What CargoDialog's OK button does.
        /// </summary>
        private CargoTransferCommand CargoDialog(Fleet fleet, Cargo fleetCargoAfter)
        {
            return CargoTransferCommand.OrderWithPlanet(orders, client.Empire, fleet, fleet.InOrbit as Star, fleetCargoAfter);
        }

        /// <summary>
        /// What the fleet panel does when CargoTransferDialog closes with OK.
        /// </summary>
        private CargoTransferCommand TransferDialog(Fleet fleet, Fleet other, Cargo fleetCargoAfter, int fuelAfter)
        {
            return CargoTransferCommand.OrderBetweenFleets(orders, client.Empire, fleet, other, fleetCargoAfter, fuelAfter);
        }

        /// <summary>
        /// Shift-click on the star map: add a waypoint at the end of the route, at warp 6.
        /// </summary>
        private void SetRoute(Fleet fleet, NovaPoint to, string name)
        {
            Waypoint waypoint = new Waypoint { Position = new NovaPoint(to), Destination = name, WarpFactor = 6, Task = new NoTask() };
            WaypointCommand command = new WaypointCommand(CommandMode.Add, waypoint, fleet.Key);
            orders.Push(command);
            if (command.IsValid(client.Empire))
            {
                command.ApplyToState(client.Empire);
            }
        }

        /// <summary>
        /// Send the client's orders through the orders file, as OrderWriter writes it and
        /// OrderReader reads it, and generate the turn on the server's world.
        /// </summary>
        /// <param name="afterOrders">Called once the orders are applied, before anything moves.</param>
        private void Generate(Action afterOrders = null)
        {
            // OrderWriter: the stack's order, newest first.
            XmlDocument xmldoc = new XmlDocument();
            XmlElement xmlelOrders = xmldoc.CreateElement("Orders");
            foreach (ICommand command in orders)
            {
                xmlelOrders.AppendChild(command.ToXml(xmldoc));
            }

            // OrderReader: each onto a stack in turn, so the oldest is applied first.
            Stack<ICommand> read = new Stack<ICommand>();
            for (XmlNode node = xmlelOrders.FirstChild; node != null; node = node.NextSibling)
            {
                ICommand command = CommandReader.Read(node);
                Assert.IsNotNull(command, "the server knows the order " + node.OuterXml);
                read.Push(command);
            }

            server.Server.AllCommands[Me] = read;
            new OrdersTurnGenerator(server.Server, afterOrders).Generate();
        }

        /// <summary>
        /// The fleet as its owner gets it back in the intel file.
        /// </summary>
        private static Fleet ThroughIntel(Fleet fleet)
        {
            XmlDocument xmldoc = new XmlDocument();
            return new Fleet(fleet.ToXml(xmldoc));
        }

        private static Cargo Load(int ironium = 0, int boranium = 0, int germanium = 0, int colonists = 0)
        {
            Cargo cargo = new Cargo();
            cargo.Ironium = ironium;
            cargo.Boranium = boranium;
            cargo.Germanium = germanium;
            cargo.ColonistsInKilotons = colonists;
            return cargo;
        }

        private static void AssertCargo(Cargo expected, Cargo actual, string what)
        {
            string text = string.Format(
                "{0}: expected {1} I, {2} B, {3} G, {4} kT colonists but was {5} I, {6} B, {7} G, {8} kT",
                what,
                expected.Ironium,
                expected.Boranium,
                expected.Germanium,
                expected.ColonistsInKilotons,
                actual.Ironium,
                actual.Boranium,
                actual.Germanium,
                actual.ColonistsInKilotons);

            Assert.IsTrue(
                expected.Ironium == actual.Ironium &&
                expected.Boranium == actual.Boranium &&
                expected.Germanium == actual.Germanium &&
                expected.ColonistsInKilotons == actual.ColonistsInKilotons,
                text);
        }

        /// <summary>
        /// One empire's start of turn: its home planet, and two of its fleets there.
        /// </summary>
        private class World
        {
            public const int HomeIronium = 500;
            public const int HomeBoranium = 400;
            public const int HomeGermanium = 300;
            public const int HomeColonists = 100000;

            public World()
            {
                Server = new SimpleServerData();
                Empire = new EmpireData();
                Empire.Id = Me;
                Server.AllEmpires.Add(Empire.Id, Empire);

                Home = new Star();
                Home.Name = HomeName;
                Home.Position = new NovaPoint(HomeAt);
                Home.Owner = Me;
                Home.ResourcesOnHand.Ironium = HomeIronium;
                Home.ResourcesOnHand.Boranium = HomeBoranium;
                Home.ResourcesOnHand.Germanium = HomeGermanium;
                Home.Colonists = HomeColonists;

                // Enough for the year's planet update to run on it: mining divides by the
                // concentrations, and with a bare test race's research costs of 0 every tech
                // level is free, so research would level up for ever.
                Home.ThisRace = Empire.Race;
                Home.MineralConcentration.Ironium = 50;
                Home.MineralConcentration.Boranium = 50;
                Home.MineralConcentration.Germanium = 50;
                foreach (TechLevel.ResearchField field in Enum.GetValues(typeof(TechLevel.ResearchField)))
                {
                    Empire.Race.ResearchCosts[field] = 100;
                }

                Server.AllStars.Add(Home.Key, Home);
                Empire.OwnedStars.Add(Home);

                Star away = new Star();
                away.Name = AwayName;
                away.Position = new NovaPoint(AwayAt);
                Server.AllStars.Add(away.Key, away);

                ShipDesign design = MakeFreighterDesign(1);
                Freighter = MakeFleet("Freighter", 1, design);
                Freighter.FuelAvailable = 50;
                Tanker = MakeFleet("Tanker", 2, design);
                Tanker.Cargo = Load(ironium: 30, boranium: 20, germanium: 10, colonists: 40);
                Tanker.FuelAvailable = 150;
            }

            public ServerData Server { get; private set; }

            public EmpireData Empire { get; private set; }

            public Star Home { get; private set; }

            public Fleet Freighter { get; private set; }

            public Fleet Tanker { get; private set; }

            private Fleet MakeFleet(string name, uint id, ShipDesign design)
            {
                Fleet fleet = new Fleet(name, Me, id, new NovaPoint(HomeAt));
                fleet.Composition.Add(design.Key, new ShipToken(design, 1));
                fleet.Waypoints.Add(new Waypoint { Position = new NovaPoint(HomeAt), Destination = HomeName, Task = new NoTask() });
                fleet.InOrbit = Home;
                Empire.AddOrUpdateFleet(fleet);
                return fleet;
            }

            /// <summary>
            /// 100 kT of cargo and 200 mg of fuel a ship, and no engine (so no fuel used).
            /// </summary>
            private static ShipDesign MakeFreighterDesign(long key)
            {
                Hull hull = new Hull();
                hull.Modules = new List<HullModule>();
                hull.ArmorStrength = 20;
                hull.BaseCargo = 100;
                hull.FuelCapacity = 200;

                ShipDesign design = new ShipDesign(key);
                design.Name = "Freighter";
                design.Blueprint = new Component();
                design.Blueprint.Properties.Add("Hull", hull);
                design.Update();
                return design;
            }
        }

        /// <summary>
        /// A whole turn without the files: orders come from ServerData.AllCommands.
        /// </summary>
        private class OrdersTurnGenerator : TurnGenerator
        {
            private readonly Action afterOrders;

            public OrdersTurnGenerator(ServerData serverState, Action afterOrders) : base(serverState)
            {
                this.afterOrders = afterOrders;
            }

            protected override void ParseCommands()
            {
                base.ParseCommands();
                if (afterOrders != null)
                {
                    afterOrders();
                }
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
