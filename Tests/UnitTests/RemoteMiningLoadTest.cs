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
    /// Collecting remote-mined minerals. As in Stars! (the original's transport task, and
    /// FreeStars' CanLoadBy), you may load minerals from an uninhabited planet while one of
    /// your fleets is parked there remote mining it: with the order, with mining robots, and
    /// staying the year. Nova used to refuse every load at a planet you didn't own (a Load
    /// Cargo task there even went down the Invade path), and the Cargo dialog showed nothing
    /// to load.
    /// </summary>
    [TestFixture]
    public class RemoteMiningLoadTest
    {
        private const ushort Me = 1;
        private const ushort Them = 2;
        private const int ThisYear = 2203;
        private static readonly NovaPoint Here = new NovaPoint(100, 100);
        private static readonly NovaPoint There = new NovaPoint(300, 100);

        private EmpireData empire;
        private EmpireData enemy;
        private SimpleServerData server;
        private Star rock;

        [SetUp]
        public void SetUp()
        {
            empire = new EmpireData();
            empire.Id = Me;
            enemy = new EmpireData();
            enemy.Id = Them;

            // As in any game, each knows of the other (scanning a fleet looks it up).
            empire.EmpireReports.Add(enemy.Id, new EmpireIntel(enemy));
            enemy.EmpireReports.Add(empire.Id, new EmpireIntel(empire));

            server = new SimpleServerData();
            server.TurnYear = ThisYear;
            server.AllEmpires.Add(empire.Id, empire);
            server.AllEmpires.Add(enemy.Id, enemy);

            // An uninhabited planet, Here: 100% ironium, 50% boranium, 25% germanium, with
            // minerals already mined onto its surface.
            rock = AddStar("Rock", Here, 100, 50, 25);
            rock.ResourcesOnHand = new Resources(300, 200, 100, 0);
        }

        // ---------------------------------------------------------------------
        // Who may load
        // ---------------------------------------------------------------------

        [Test]
        public void AParkedMinerLetsItsEmpireLoad()
        {
            AddMiner(empire, 1, Here);

            Assert.IsTrue(RemoteMiningTask.MayLoadAt(empire, rock));
        }

        [Test]
        public void AFleetWithoutTheOrderDoesNot()
        {
            MakeFleet(empire, 1, MakeDesign(0x101, rating: 10, cargo: 0), Here, new NoTask());

            Assert.IsFalse(RemoteMiningTask.MayLoadAt(empire, rock), "robots, but no Remote Mining order");
        }

        [Test]
        public void AFleetWithTheOrderButNoRobotsDoesNot()
        {
            MakeFleet(empire, 1, MakeDesign(0x101, rating: 0, cargo: 100), Here, new RemoteMiningTask());

            Assert.IsFalse(RemoteMiningTask.MayLoadAt(empire, rock), "the order, but nothing to mine with");
        }

        /// <summary>
        /// The original lets a fleet load only beside a miner that is there all year.
        /// </summary>
        [Test]
        public void AMinerLeavingThisYearDoesNot()
        {
            Fleet miner = AddMiner(empire, 1, Here);
            miner.Waypoints.Add(new Waypoint { Position = new NovaPoint(There), Destination = "Space", WarpFactor = 6, Task = new NoTask() });

            Assert.IsFalse(RemoteMiningTask.MayLoadAt(empire, rock));
        }

        [Test]
        public void AMinerElsewhereDoesNot()
        {
            AddStar("Far", There, 50, 50, 50);
            AddMiner(empire, 1, There);

            Assert.IsFalse(RemoteMiningTask.MayLoadAt(empire, rock));
        }

        [Test]
        public void AnInhabitedPlanetCannotBeLoadedFrom()
        {
            rock.Owner = Them;
            rock.Colonists = 10000;
            AddMiner(empire, 1, Here);

            Assert.IsFalse(RemoteMiningTask.MayLoadAt(empire, rock));
        }

        [Test]
        public void AnotherEmpiresMinerDoesNotCount()
        {
            AddMiner(enemy, 1, Here);

            Assert.IsFalse(RemoteMiningTask.MayLoadAt(empire, rock), "not for me");
            Assert.IsTrue(RemoteMiningTask.MayLoadAt(enemy, rock), "but for its owner");
        }

        /// <summary>
        /// The client has only its report of a planet it doesn't own.
        /// </summary>
        [Test]
        public void TheRuleReadsAReportToo()
        {
            AddMiner(empire, 1, Here);
            StarIntel report = rock.GenerateReport(ScanLevel.InPlace, ThisYear);

            Assert.IsTrue(RemoteMiningTask.MayLoadAt(empire, report));
        }

        // ---------------------------------------------------------------------
        // The Load Cargo task
        // ---------------------------------------------------------------------

        [Test]
        public void ALoadCargoTaskLoadsMinedMinerals()
        {
            AddMiner(empire, 1, Here);
            Fleet freighter = AddFreighter(empire, 2, Here, Load(ironium: 50, boranium: 30));
            CargoTask task = (CargoTask)freighter.Waypoints[0].Task;

            Assert.IsTrue(task.IsValid(freighter, rock, empire, null), "the order stands");
            task.Perform(freighter, rock, empire, null);

            AssertCargo(Load(ironium: 50, boranium: 30), freighter.Cargo, "aboard");
            Assert.AreEqual(new Resources(250, 170, 100, 0), rock.ResourcesOnHand, "left on the surface");
            Assert.IsTrue(task.Messages.Any(m => m.Text.Contains("has loaded 50 kT of ironium and 30 kT of boranium from Rock")));
        }

        [Test]
        public void ALoadCargoTaskWithNoMinerIsRefused()
        {
            Fleet freighter = AddFreighter(empire, 2, Here, Load(ironium: 50));
            CargoTask task = (CargoTask)freighter.Waypoints[0].Task;

            Assert.IsFalse(task.IsValid(freighter, rock, empire, null));

            Message message = task.Messages.Single();
            Assert.AreEqual(Me, message.Audience);
            StringAssert.Contains("remote mining", message.Text);
        }

        /// <summary>
        /// A Load Cargo task at someone else's planet used to go down the Invade path, so a
        /// freighter carrying colonists attacked the planet it was told to load from.
        /// </summary>
        [Test]
        public void ALoadCargoTaskNeverInvades()
        {
            rock.Owner = Them;
            rock.Colonists = 10000;
            AddMiner(empire, 1, Here);
            Fleet freighter = AddFreighter(empire, 2, Here, Load(ironium: 50));
            freighter.Cargo = Load(colonists: 50);
            CargoTask task = (CargoTask)freighter.Waypoints[0].Task;

            bool valid = task.IsValid(freighter, rock, empire, enemy);

            Assert.IsFalse(valid, "an inhabited planet can't be loaded from");
            Assert.AreEqual(Them, rock.Owner, "still theirs");
            Assert.AreEqual(10000, rock.Colonists, "nobody landed");
            AssertCargo(Load(colonists: 50), freighter.Cargo, "the colonists are still aboard");
        }

        /// <summary>
        /// In a whole turn the freighter loads when it is processed, whether before or after
        /// the miner, and the year's mining lands on the surface afterwards.
        /// </summary>
        [Test]
        public void AFreighterBesideTheMinerLoadsInTheTurn()
        {
            AddMiner(empire, 1, Here);
            Fleet freighter = AddFreighter(empire, 2, Here, Load(ironium: 50, boranium: 30));

            GenerateTurn();

            AssertCargo(Load(ironium: 50, boranium: 30), freighter.Cargo, "aboard");

            // Mined at rating 10: 10 kT of ironium, 5 of boranium, 3 of germanium (2.5 rounded).
            Assert.AreEqual(new Resources(260, 175, 103, 0), rock.ResourcesOnHand);
        }

        // ---------------------------------------------------------------------
        // Seeing what there is to load
        // ---------------------------------------------------------------------

        /// <summary>
        /// Nova shows a planet's surface minerals only to its owner. An empire mining an
        /// uninhabited planet now sees them too, as FreeStars writes them for a player who may
        /// load there. Another of its fleets in orbit, scanned after the miner, mustn't wipe
        /// them (each scan rewrites the whole report).
        /// </summary>
        [Test]
        public void TheMinersEmpireSeesTheSurfaceMinerals()
        {
            AddMiner(empire, 1, Here);
            MakeFleet(empire, 2, MakeDesign(0x102, rating: 0, cargo: 100), Here, new NoTask());

            GenerateTurn();

            Assert.AreEqual(new Resources(310, 205, 103, 0), rock.ResourcesOnHand, "after the year's mining");
            Assert.AreEqual(rock.ResourcesOnHand, empire.StarReports["Rock"].ResourcesOnHand, "what the miner's empire sees");
        }

        [Test]
        public void AnEmpireWithNoMinerThereDoesNot()
        {
            AddMiner(empire, 1, Here);
            MakeFleet(enemy, 2, MakeDesign(0x102, rating: 0, cargo: 100), Here, new NoTask());

            GenerateTurn();

            Assert.IsTrue(enemy.StarReports.ContainsKey("Rock"), "the enemy's fleet in orbit reports the planet");
            Assert.AreEqual(new Resources(), enemy.StarReports["Rock"].ResourcesOnHand, "but not its minerals");
        }

        [Test]
        public void AReportKeepsItsMineralsThroughXml()
        {
            StarIntel report = rock.GenerateReport(ScanLevel.InPlace, ThisYear);
            report.ResourcesOnHand = new Resources(12, 34, 56, 0);

            StarIntel loaded = ThroughXml(report);

            Assert.AreEqual(new Resources(12, 34, 56, 0), loaded.ResourcesOnHand);
        }

        /// <summary>
        /// Reports without minerals write nothing new, so other planets' reports (and older
        /// files) are as they were, and load with none.
        /// </summary>
        [Test]
        public void AReportWithNoMineralsWritesNone()
        {
            StarIntel report = rock.GenerateReport(ScanLevel.InPlace, ThisYear);

            XmlDocument xmldoc = new XmlDocument();
            XmlElement element = report.ToXml(xmldoc);

            Assert.IsNull(element.SelectSingleNode("ResourcesOnHand"));
            Assert.AreEqual(new Resources(), ThroughXml(report).ResourcesOnHand);
        }

        // ---------------------------------------------------------------------
        // The planet panel
        // ---------------------------------------------------------------------

        /// <summary>
        /// The planet panel's mineral bars showed a planet's surface minerals only on your own
        /// planets. On a planet you're mining they show what the year's scan saw, from the
        /// report as the client reads it back from the intel file.
        /// </summary>
        [Test]
        public void ThePlanetPanelShowsTheMinedMinerals()
        {
            AddMiner(empire, 1, Here);

            GenerateTurn();
            empire.StarReports["Rock"] = ThroughXml(empire.StarReports["Rock"]);

            Assert.AreEqual(new Resources(310, 205, 103, 0), RemoteMiningTask.SurfaceMineralsSeen(empire, empire.StarReports["Rock"]));
        }

        [Test]
        public void ThePlanetPanelShowsNoneWithoutAMiner()
        {
            AddMiner(empire, 1, Here);
            MakeFleet(enemy, 2, MakeDesign(0x102, rating: 0, cargo: 100), Here, new NoTask());

            GenerateTurn();

            Assert.AreEqual(new Resources(), RemoteMiningTask.SurfaceMineralsSeen(enemy, enemy.StarReports["Rock"]));
        }

        /// <summary>
        /// Once the miner stops, the next scan of the planet leaves its minerals out, so the
        /// panel doesn't go on showing last year's.
        /// </summary>
        [Test]
        public void WhenMiningStopsThePlanetPanelShowsNone()
        {
            Fleet miner = AddMiner(empire, 1, Here);
            GenerateTurn();
            Assume.That(empire.StarReports["Rock"].ResourcesOnHand, Is.Not.EqualTo(new Resources()));

            miner.Waypoints[0].Task = new NoTask();
            GenerateTurn();

            Assert.AreEqual(new Resources(), RemoteMiningTask.SurfaceMineralsSeen(empire, empire.StarReports["Rock"]));
        }

        /// <summary>
        /// Your own planets show the planet itself, as before, so the bars follow the Cargo
        /// dialog and production during the turn.
        /// </summary>
        [Test]
        public void YourOwnPlanetShowsThePlanetItself()
        {
            rock.Owner = Me;
            rock.Colonists = 10000;
            empire.OwnedStars.Add(rock);
            StarIntel report = SeeRock(empire);
            report.ResourcesOnHand = new Resources(1, 2, 3, 0);

            Assert.AreSame(rock.ResourcesOnHand, RemoteMiningTask.SurfaceMineralsSeen(empire, rock.GenerateReport(ScanLevel.Owned, ThisYear)));
        }

        // ---------------------------------------------------------------------
        // The Cargo dialog's transfer
        // ---------------------------------------------------------------------

        /// <summary>
        /// The client knows the planet only by its report, so the dialog's order is checked
        /// against the report, and takes the minerals from it at once.
        /// </summary>
        [Test]
        public void TheDialogLoadsFromTheReport()
        {
            StarIntel report = SeeRock(empire);
            AddMiner(empire, 1, Here);
            Fleet freighter = AddFreighter(empire, 2, Here, null);

            CargoTransferCommand command = CargoTransferCommand.OrderWithPlanet(new Stack<ICommand>(), empire, freighter, report, Load(ironium: 50, boranium: 30));

            Assert.IsNotNull(command, "the order is given");
            AssertCargo(Load(ironium: 50, boranium: 30), freighter.Cargo, "aboard");
            Assert.AreEqual(new Resources(250, 170, 100, 0), report.ResourcesOnHand, "what the client now sees on the planet");
        }

        /// <summary>
        /// The miner itself may load: Matthew's Meta Morph Miner fleet carries its own
        /// freighters.
        /// </summary>
        [Test]
        public void TheMinerMayLoadItself()
        {
            StarIntel report = SeeRock(empire);
            Fleet miner = MakeFleet(empire, 1, MakeDesign(0x101, rating: 10, cargo: 100), Here, new RemoteMiningTask());

            Assert.IsNotNull(CargoTransferCommand.OrderWithPlanet(new Stack<ICommand>(), empire, miner, report, Load(germanium: 40)));
            AssertCargo(Load(germanium: 40), miner.Cargo, "aboard");
        }

        [Test]
        public void WithoutAMinerTheDialogMovesNothing()
        {
            StarIntel report = SeeRock(empire);
            Fleet freighter = AddFreighter(empire, 2, Here, null);

            Assert.IsNull(CargoTransferCommand.OrderWithPlanet(new Stack<ICommand>(), empire, freighter, report, Load(ironium: 50)));
            AssertCargo(Load(), freighter.Cargo, "nothing aboard");
            Assert.AreEqual(new Resources(300, 200, 100, 0), report.ResourcesOnHand);
        }

        /// <summary>
        /// 60 kT would fit in the 100 kT hold, but the planet has only 50.
        /// </summary>
        [Test]
        public void NoMoreThanThePlanetHas()
        {
            rock.ResourcesOnHand.Germanium = 50;
            StarIntel report = SeeRock(empire);
            AddMiner(empire, 1, Here);
            Fleet freighter = AddFreighter(empire, 2, Here, null);

            Assert.IsNull(CargoTransferCommand.OrderWithPlanet(new Stack<ICommand>(), empire, freighter, report, Load(germanium: 60)));
            Assert.IsNotNull(CargoTransferCommand.OrderWithPlanet(new Stack<ICommand>(), empire, freighter, report, Load(germanium: 50)), "but all 50");
        }

        /// <summary>
        /// Colonists put down on an uninhabited planet would be a colony, which only the
        /// Colonise order makes.
        /// </summary>
        [Test]
        public void NoColonistsComeOrGo()
        {
            StarIntel report = SeeRock(empire);
            AddMiner(empire, 1, Here);
            Fleet freighter = AddFreighter(empire, 2, Here, null);
            freighter.Cargo = Load(colonists: 10);

            Assert.IsNull(CargoTransferCommand.OrderWithPlanet(new Stack<ICommand>(), empire, freighter, report, Load()), "no unloading colonists");
            AssertCargo(Load(colonists: 10), freighter.Cargo, "still aboard");
        }

        [Test]
        public void MineralsMayGoBackDown()
        {
            StarIntel report = SeeRock(empire);
            AddMiner(empire, 1, Here);
            Fleet freighter = AddFreighter(empire, 2, Here, null);
            freighter.Cargo = Load(ironium: 20);

            Assert.IsNotNull(CargoTransferCommand.OrderWithPlanet(new Stack<ICommand>(), empire, freighter, report, Load()));
            Assert.AreEqual(320, report.ResourcesOnHand.Ironium);
        }

        [Test]
        public void NotAtSomeoneElsesPlanet()
        {
            rock.Owner = Them;
            rock.Colonists = 10000;
            StarIntel report = SeeRock(empire);
            AddMiner(empire, 1, Here);
            Fleet freighter = AddFreighter(empire, 2, Here, null);

            Assert.IsNull(CargoTransferCommand.OrderWithPlanet(new Stack<ICommand>(), empire, freighter, report, Load(ironium: 50)));
        }

        /// <summary>
        /// The server takes the minerals off the planet itself, not off its copy of the
        /// empire's report. Applied to the report, the freighter would have loaded minerals
        /// the planet kept.
        /// </summary>
        [Test]
        public void TheServerTakesFromThePlanetItself()
        {
            SeeRock(empire);
            AddMiner(empire, 1, Here);
            Fleet freighter = AddFreighter(empire, 2, Here, null);

            Resources onRock = null;
            Cargo aboard = null;
            GenerateTurnWithOrders(Transfer(freighter, Load(ironium: 50, boranium: 30)), () =>
            {
                onRock = new Resources(rock.ResourcesOnHand);
                aboard = new Cargo(freighter.Cargo);
            });

            AssertCargo(Load(ironium: 50, boranium: 30), aboard, "aboard once the orders are read");
            Assert.AreEqual(new Resources(250, 170, 100, 0), onRock, "taken off the planet");
        }

        /// <summary>
        /// The report can say more than the planet has (another empire mining it may have
        /// taken some first), and the planet decides.
        /// </summary>
        [Test]
        public void TheServerRefusesWhatThePlanetNoLongerHas()
        {
            SeeRock(empire);
            rock.ResourcesOnHand = new Resources(20, 200, 100, 0);
            AddMiner(empire, 1, Here);
            Fleet freighter = AddFreighter(empire, 2, Here, null);

            Resources onRock = null;
            Cargo aboard = null;
            GenerateTurnWithOrders(Transfer(freighter, Load(ironium: 50)), () =>
            {
                onRock = new Resources(rock.ResourcesOnHand);
                aboard = new Cargo(freighter.Cargo);
            });

            AssertCargo(Load(), aboard, "nothing loaded");
            Assert.AreEqual(new Resources(20, 200, 100, 0), onRock, "nothing taken");
        }

        // ---------------------------------------------------------------------
        // Helpers
        // ---------------------------------------------------------------------

        /// <summary>
        /// The empire's report of the rock, with its surface minerals, as the last turn's scan
        /// left it.
        /// </summary>
        private StarIntel SeeRock(EmpireData owner)
        {
            StarIntel report = rock.GenerateReport(ScanLevel.InPlace, ThisYear);
            report.ResourcesOnHand = new Resources(rock.ResourcesOnHand);
            owner.StarReports[report.Name] = report;
            return report;
        }

        private CargoTransferCommand Transfer(Fleet fleet, Cargo toFleet)
        {
            CargoTransferCommand command = new CargoTransferCommand();
            command.FleetKey = fleet.Key;
            command.StarName = rock.Name;
            command.ToFleet = toFleet;
            return command;
        }

        private Fleet AddMiner(EmpireData owner, uint id, NovaPoint at)
        {
            return MakeFleet(owner, id, MakeDesign(0x100 + id, rating: 10, cargo: 0), at, new RemoteMiningTask());
        }

        private Fleet AddFreighter(EmpireData owner, uint id, NovaPoint at, Cargo toLoad)
        {
            IWaypointTask task = new NoTask();
            if (toLoad != null)
            {
                CargoTask load = new CargoTask();
                load.Mode = CargoMode.Load;
                load.Amount = toLoad;
                task = load;
            }

            return MakeFleet(owner, id, MakeDesign(0x100 + id, rating: 0, cargo: 100), at, task);
        }

        private Star AddStar(string name, NovaPoint at, int ironium, int boranium, int germanium)
        {
            Star star = new Star();
            star.Name = name;
            star.Position = new NovaPoint(at);
            star.MineralConcentration = new Resources(ironium, boranium, germanium, 0);
            server.AllStars.Add(star.Key, star);
            return star;
        }

        private Fleet MakeFleet(EmpireData owner, uint id, ShipDesign design, NovaPoint at, IWaypointTask task)
        {
            Fleet fleet = new Fleet("Fleet " + id, (ushort)owner.Id, id, new NovaPoint(at));
            fleet.Composition.Add(design.Key, new ShipToken(design, 1));
            Star star = server.AllStars.Values.FirstOrDefault(s => s.Position == fleet.Position);
            fleet.Waypoints.Add(new Waypoint { Position = new NovaPoint(at), Destination = star != null ? star.Name : "Space", Task = task });
            fleet.InOrbit = star;
            owner.AddOrUpdateFleet(fleet);
            return fleet;
        }

        /// <summary>
        /// A design with robots of one rating (none if 0) and a hold (none if 0).
        /// </summary>
        private static ShipDesign MakeDesign(long key, int rating, int cargo)
        {
            Hull hull = new Hull();
            hull.Modules = new List<HullModule>();
            hull.ArmorStrength = 20;
            hull.FuelCapacity = 200;
            hull.BaseCargo = cargo;

            ShipDesign design = new ShipDesign(key);
            design.Name = rating > 0 ? "Miner" : "Freighter";
            design.Icon = new ShipIcon("Large_Freighter0000.png", null);
            design.Blueprint = new Component();
            design.Blueprint.Name = "Test Hull";
            design.Blueprint.Properties.Add("Hull", hull);

            if (rating > 0)
            {
                Component robot = new Component();
                robot.Name = "Robot " + rating;
                robot.Properties.Add("Mining Robot", new IntegerProperty(rating));
                hull.Modules.Add(new HullModule { ComponentType = "Mining Robot", ComponentMaximum = 1, ComponentCount = 1, AllocatedComponent = robot });
            }

            design.Update();
            return design;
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
            Assert.AreEqual(expected.Ironium, actual.Ironium, what + ": ironium");
            Assert.AreEqual(expected.Boranium, actual.Boranium, what + ": boranium");
            Assert.AreEqual(expected.Germanium, actual.Germanium, what + ": germanium");
            Assert.AreEqual(expected.ColonistsInKilotons, actual.ColonistsInKilotons, what + ": colonists");
        }

        private static StarIntel ThroughXml(StarIntel report)
        {
            XmlDocument xmldoc = new XmlDocument();
            return new StarIntel(report.ToXml(xmldoc));
        }

        private void GenerateTurn()
        {
            new OrdersTurnGenerator(server, null).Generate();
        }

        /// <summary>
        /// A whole turn with one order, read back from XML as the orders file would give it.
        /// </summary>
        private void GenerateTurnWithOrders(ICommand order, Action afterOrders)
        {
            XmlDocument xmldoc = new XmlDocument();
            Stack<ICommand> read = new Stack<ICommand>();
            read.Push(CommandReader.Read(order.ToXml(xmldoc)));
            server.AllCommands[Me] = read;

            new OrdersTurnGenerator(server, afterOrders).Generate();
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
