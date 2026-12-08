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
    /// A ship must scan as far on the server as its scanner circle on the client's star map.
    /// </summary>
    /// <remarks>
    /// Matthew's report: a scout's yellow (penetrating) circle covered Benetnasch, yet the
    /// planet stayed "unexplored". The design reached the server through the orders file,
    /// which names each fitted part but carries none of its properties. The server kept that
    /// copy in memory and built the ships from it, so until the console reloaded the game the
    /// ships had no scanners there. The client's own copy, which draws the circles, had them.
    /// <para>
    /// The rule itself is Stars!'s, as in FreeStars' <c>Game::UpdateSeen</c>: a planet's
    /// details come from a penetrating scanner in range, or from a fleet at the planet. A
    /// normal scanner sees fleets in space, but not planets.
    /// </para>
    /// </remarks>
    [TestFixture]
    public class ScanningTest
    {
        private const ushort Me = 1;
        private const int ThisYear = 2136;
        private const long DesignKey = 0x100000007;

        // Matthew's game, year 2140: his scout at (1227, 208), Benetnasch 33.5 ly away.
        private static readonly NovaPoint ScoutAt = new NovaPoint(1227, 208);
        private static readonly NovaPoint BenetnaschAt = new NovaPoint(1260, 202);

        // 150 ly away: inside the scout's normal range, outside its penetrating range.
        private static readonly NovaPoint FarAt = new NovaPoint(1227, 358);

        private AllComponents allComponents;

        [SetUp]
        public void SetUp()
        {
            allComponents = new AllComponents();
        }

        /// <summary>
        /// The design the server holds after reading the orders has the parts the client's
        /// copy has: its scanners, and its engine too.
        /// </summary>
        [TestCase(CommandMode.Add)]
        [TestCase(CommandMode.Edit)]
        public void ADesignFromTheOrdersHasItsParts(CommandMode mode)
        {
            ShipDesign clients = DesignAScout();
            EmpireData server = new EmpireData();
            server.Id = Me;
            if (mode == CommandMode.Edit)
            {
                ShipDesign old = new ShipDesign(DesignKey);
                old.Blueprint = allComponents.Fetch("Frigate");
                server.Designs.Add(old.Key, old);
            }

            ICommand command = ThroughTheOrdersFile(new DesignCommand(mode, clients));
            Assert.IsTrue(command.IsValid(server), "the server accepts the design");
            command.ApplyToState(server);

            ShipDesign servers = server.Designs[DesignKey];
            Assert.That(clients.ScanRangePenetrating, Is.GreaterThan(0), "the test's scout has a penetrating scanner");
            Assert.AreEqual(clients.ScanRangePenetrating, servers.ScanRangePenetrating, "penetrating range");
            Assert.AreEqual(clients.ScanRangeNormal, servers.ScanRangeNormal, "normal range");
            Assert.IsTrue(servers.CanScan, "the server's copy has a scanner");
            Assert.IsNotNull(servers.Engine, "the server's copy has an engine");
        }

        /// <summary>
        /// Matthew's game: the scout's design is new this turn, and the ship is built from the
        /// server's copy. At the end of the year the scout pen-scans Benetnasch, inside its
        /// yellow circle, but not a planet only its normal scanner reaches.
        /// </summary>
        [Test]
        public void ANewScoutPenScansThePlanetInsideItsCircle()
        {
            SimpleServerData server = new SimpleServerData();
            server.TurnYear = ThisYear;
            EmpireData empire = new EmpireData();
            empire.Id = Me;
            server.AllEmpires.Add(empire.Id, empire);

            Star benetnasch = AddStar(server, "Benetnasch", BenetnaschAt, gravity: 63);
            AddStar(server, "Far", FarAt, gravity: 40);

            ShipDesign clients = DesignAScout();
            Stack<ICommand> orders = new Stack<ICommand>();
            orders.Push(new DesignCommand(CommandMode.Add, clients));
            server.AllCommands[Me] = ThroughTheOrdersFile(orders);

            Fleet scout = null;
            new OrdersTurnGenerator(server, () => scout = BuildShip(empire, empire.Designs[DesignKey])).Generate();

            Assert.AreEqual(clients.ScanRangePenetrating, scout.PenScanRange, "the server scans as far as the map's yellow circle");
            Assert.AreEqual(clients.ScanRangeNormal, scout.ScanRange, "the server scans as far as the map's red circle");

            StarIntel report = empire.StarReports["Benetnasch"];
            Assert.AreEqual(ThisYear + 1, report.Year, "Benetnasch is explored this year");
            Assert.AreEqual(benetnasch.Gravity, report.Gravity, "its environment is known");
            Assert.AreEqual(benetnasch.Colonists, report.Colonists, "its population is known");

            Assert.AreEqual(Global.Unset, empire.StarReports["Far"].Year, "a normal scanner doesn't explore a planet");
        }

        /// <summary>
        /// Reopening a game replays the turn's saved orders on the freshly loaded turn file.
        /// A design added this turn comes back from that XML too, and must keep its parts, or
        /// the client draws no circles for its ships.
        /// </summary>
        [Test]
        public void AReopenedTurnsDesignHasItsParts()
        {
            ShipDesign clients = DesignAScout();
            Stack<ICommand> orders = new Stack<ICommand>();
            orders.Push(new DesignCommand(CommandMode.Add, clients));

            EmpireData reloaded = new EmpireData();
            reloaded.Id = Me;
            Stack<ICommand> restored = CommandStack.FromXml(CommandStack.ToXml(new XmlDocument(), orders));
            CommandStack.Reapply(restored, reloaded, savedThisTurn: true);

            Assert.AreEqual(clients.ScanRangePenetrating, reloaded.Designs[DesignKey].ScanRangePenetrating);
        }

        /// <summary>
        /// A part whose name isn't a component keeps its placeholder, rather than leaving the
        /// slot holding nothing.
        /// </summary>
        [Test]
        public void AnUnknownPartKeepsItsPlaceholder()
        {
            ShipDesign design = DesignAScout();
            HullModule slot = design.Hull.Modules.Find(module => module.ComponentType == "Scanner");
            slot.AllocatedComponent = new Component();
            slot.AllocatedComponent.Name = "No Such Scanner";

            design.LinkComponents(allComponents);

            Assert.AreEqual("No Such Scanner", slot.AllocatedComponent.Name);
        }

        // ---------------------------------------------------------------------

        /// <summary>
        /// The client's design, as the designer makes it from the real components: Matthew's
        /// "Scanner", a Frigate with Ferret Scanners in its scanner and general slots.
        /// </summary>
        private ShipDesign DesignAScout()
        {
            Component frigate = allComponents.Fetch("Frigate");
            Assert.IsNotNull(frigate, "components.xml has the Frigate");

            foreach (HullModule module in ((Hull)frigate.Properties["Hull"]).Modules)
            {
                switch (module.ComponentType)
                {
                    case "Engine":
                        Fit(module, "Trans-Galactic Fuel Scoop");
                        break;
                    case "Scanner":
                    case "General Purpose":
                        Fit(module, "Ferret Scanner");
                        break;
                }
            }

            ShipDesign design = new ShipDesign(DesignKey);
            design.Name = "Scanner";
            design.Owner = Me;
            design.Type = ItemType.Ship;
            design.Blueprint = frigate;
            design.Icon = AllShipIcons.Data.GetIconBySource("Frigate0000.png");
            design.Update();
            return design;
        }

        private void Fit(HullModule module, string componentName)
        {
            module.AllocatedComponent = allComponents.Fetch(componentName);
            Assert.IsNotNull(module.AllocatedComponent, "components.xml has the " + componentName);
            module.ComponentCount = module.ComponentMaximum;
        }

        private static Star AddStar(ServerData server, string name, NovaPoint at, int gravity)
        {
            Star star = new Star();
            star.Name = name;
            star.Position = new NovaPoint(at);
            star.Gravity = gravity;
            star.Radiation = 50;
            star.Temperature = 50;
            star.Colonists = 0;
            server.AllStars.Add(star.Key, star);
            return star;
        }

        /// <summary>
        /// What Manufacture.CreateShips does with the server's copy of the design, but out in
        /// space where the scout has flown to.
        /// </summary>
        private static Fleet BuildShip(EmpireData empire, ShipDesign design)
        {
            Fleet fleet = new Fleet("Scanner #7", Me, 7, new NovaPoint(ScoutAt));
            fleet.Composition.Add(design.Key, new ShipToken(design, 1));
            fleet.Waypoints.Add(new Waypoint { Position = new NovaPoint(ScoutAt), Destination = "Space", Task = new NoTask() });
            empire.AddOrUpdateFleet(fleet);
            return fleet;
        }

        private static ICommand ThroughTheOrdersFile(ICommand command)
        {
            XmlDocument xmldoc = new XmlDocument();
            xmldoc.AppendChild(command.ToXml(xmldoc));
            return CommandReader.Read(xmldoc.DocumentElement);
        }

        /// <summary>
        /// As OrderWriter writes the stack (newest first) and OrderReader reads it back onto
        /// a stack, so the oldest is applied first.
        /// </summary>
        private static Stack<ICommand> ThroughTheOrdersFile(Stack<ICommand> orders)
        {
            XmlDocument xmldoc = new XmlDocument();
            XmlElement xmlelOrders = xmldoc.CreateElement("Orders");
            foreach (ICommand command in orders)
            {
                xmlelOrders.AppendChild(command.ToXml(xmldoc));
            }

            Stack<ICommand> read = new Stack<ICommand>();
            for (XmlNode node = xmlelOrders.FirstChild; node != null; node = node.NextSibling)
            {
                read.Push(CommandReader.Read(node));
            }

            return read;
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
                afterOrders();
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
