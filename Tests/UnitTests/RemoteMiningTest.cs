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
    using System.IO;
    using System.Linq;
    using System.Xml;

    using Nova.Common;
    using Nova.Common.Commands;
    using Nova.Common.Components;
    using Nova.Common.DataStructures;
    using Nova.Common.Waypoints;
    using Nova.Server;
    using Nova.Server.TurnSteps;

    using NUnit.Framework;

    /// <summary>
    /// The Remote Mining order, by the Stars! rules (see RemoteMiningTask and
    /// RemoteMiningStep). A fleet with mining robots, parked all year at an uninhabited
    /// planet, mines each mineral at its robots' rating times the planet's concentration,
    /// puts what it mines on the planet's surface, and wears the concentrations down. Nova
    /// had no such order before.
    /// </summary>
    [TestFixture]
    public class RemoteMiningTest
    {
        private const ushort Me = 1;
        private const ushort Them = 2;
        private static readonly NovaPoint Here = new NovaPoint(100, 100);

        private EmpireData empire;
        private EmpireData enemy;
        private ServerData server;
        private Star rock;

        [SetUp]
        public void SetUp()
        {
            empire = new EmpireData();
            empire.Id = Me;
            enemy = new EmpireData();
            enemy.Id = Them;

            server = new SimpleServerData();
            server.AllEmpires.Add(empire.Id, empire);
            server.AllEmpires.Add(enemy.Id, enemy);

            // An uninhabited planet, Here: 100% ironium, 50% boranium, 25% germanium.
            rock = AddStar("Rock", Here, 100, 50, 25);
        }

        // ---------------------------------------------------------------------
        // How much a year
        // ---------------------------------------------------------------------

        /// <summary>
        /// A Robo-Miner is rated 12: it mines 12 kT of a mineral at 100% concentration, and
        /// that share of 12 at a lower one.
        /// </summary>
        [Test]
        public void OneRobotMinesItsRatingTimesTheConcentration()
        {
            Fleet fleet = MakeFleet(empire, 1, MakeMiner(1, 12), 1, Here, new RemoteMiningTask());

            Resources mined = MineOneYear(fleet);

            Assert.AreEqual(12, mined.Ironium, "100% of 12");
            Assert.AreEqual(6, mined.Boranium, "50% of 12");
            Assert.AreEqual(3, mined.Germanium, "25% of 12");
        }

        /// <summary>
        /// Every robot on every ship counts: 2 robots of 12 on each of 3 ships, plus one robot
        /// of 18 on each of 2 ships, is 108; at 50% that's 54 kT.
        /// </summary>
        [Test]
        public void EveryRobotOnEveryShipCounts()
        {
            Fleet fleet = MakeFleet(empire, 1, MakeMiner(1, 12, robots: 2), 3, Here, new RemoteMiningTask());
            ShipDesign maxi = MakeMiner(2, 18);
            fleet.Composition.Add(maxi.Key, new ShipToken(maxi, 2));

            Assert.AreEqual(108, fleet.MiningRate);
            Resources mined = MineOneYear(fleet);

            Assert.AreEqual(108, mined.Ironium);
            Assert.AreEqual(54, mined.Boranium);
            Assert.AreEqual(27, mined.Germanium);
        }

        /// <summary>
        /// Stars! caps a fleet's mining at 4000, however many robots it carries.
        /// </summary>
        [Test]
        public void AFleetMinesAtMostAsMuchAs4000Robots()
        {
            Fleet fleet = MakeFleet(empire, 1, MakeMiner(1, 25), 200, Here, new RemoteMiningTask());
            Assert.AreEqual(5000, fleet.MiningRate, "the fleet carries 5000");

            Resources mined = MineOneYear(fleet);

            Assert.AreEqual(4000, mined.Ironium);
            Assert.AreEqual(2000, mined.Boranium);
        }

        /// <summary>
        /// Part kilotons round to the nearest whole one (FreeStars; Stars! rounds them by
        /// chance, which comes to the same on average).
        /// </summary>
        [TestCase(5, 13, 1, Description = "0.65 kT")]
        [TestCase(4, 12, 0, Description = "0.48 kT")]
        [TestCase(10, 15, 2, Description = "1.5 kT")]
        public void PartKilotonsRoundToTheNearest(int rating, int concentration, int kilotons)
        {
            rock.MineralConcentration.Ironium = concentration;
            Fleet fleet = MakeFleet(empire, 1, MakeMiner(1, rating), 1, Here, new RemoteMiningTask());

            Assert.AreEqual(kilotons, MineOneYear(fleet).Ironium);
        }

        /// <summary>
        /// Remote mining doesn't use the race's mine efficiency (Stars! mines remotely at 10 kT
        /// per 10 mines for everyone), and Advanced Remote Mining doesn't change the rate: it
        /// gives the extra hulls and robots, nothing more.
        /// </summary>
        [Test]
        public void TheRaceDoesNotChangeTheRate()
        {
            empire.Race.MineProductionRate = 25;
            empire.Race.Traits.Add("ARM");
            Fleet fleet = MakeFleet(empire, 1, MakeMiner(1, 12), 1, Here, new RemoteMiningTask());

            Assert.AreEqual(12, MineOneYear(fleet).Ironium);
        }

        /// <summary>
        /// The robots in components.xml, at their Stars! ratings. The Orbital Adjuster sits in
        /// the same slots but mines nothing.
        /// </summary>
        [TestCase("Robo-Midget Miner", 5)]
        [TestCase("Robo-Mini Miner", 4)]
        [TestCase("Robo-Miner", 12)]
        [TestCase("Robo-Maxi Miner", 18)]
        [TestCase("Robo-Super Miner", 27)]
        [TestCase("Robo-Ultra Miner", 25)]
        [TestCase("Orbital Adjuster", 0)]
        public void TheRealRobotsMineAtTheirRatings(string robot, int rating)
        {
            ShipDesign design = DesignFromComponents("Midget Miner", "Robot Test", robot, null);

            Assert.AreEqual(2 * rating, design.MiningRate, "a Midget Miner carries two");
        }

        /// <summary>
        /// Matthew's "Meta Morph Miner": 17 Robo-Maxi Miners, 306 a ship.
        /// </summary>
        [Test]
        public void TheMetaMorphMinerMines306()
        {
            ShipDesign design = DesignFromComponents("Meta Morph", "Meta Morph Miner", "Robo-Maxi Miner", "Trans-Galactic Super Scoop");

            Assert.AreEqual(306, design.MiningRate);
        }

        // ---------------------------------------------------------------------
        // Wearing the concentrations down
        // ---------------------------------------------------------------------

        /// <summary>
        /// As in Stars! (and the note in Star.Mine): a concentration loses a point for every
        /// 12500 / concentration kT mined. The divisor stops at 100 above, counts as 25 from
        /// 24% down to 5%, and as 10 below that.
        /// </summary>
        [TestCase(120, 125)]
        [TestCase(100, 125)]
        [TestCase(99, 126)]
        [TestCase(50, 250)]
        [TestCase(25, 500)]
        [TestCase(24, 500)]
        [TestCase(5, 500)]
        [TestCase(4, 1250)]
        [TestCase(2, 1250)]
        public void APointOfConcentrationTakes12500OverItKilotons(int concentration, int kilotons)
        {
            Assert.AreEqual(kilotons, Star.KilotonsPerConcentrationPoint(concentration));
        }

        [Test]
        public void MiningAPointsWorthLowersTheConcentration()
        {
            rock.MineralConcentration.Ironium = 100;

            rock.MineRemotely(125);

            Assert.AreEqual(99, rock.MineralConcentration.Ironium);
            Assert.AreEqual(0, rock.DepletionProgress.Ironium);
        }

        /// <summary>
        /// Small years add up: Nova's planet mines drop what falls short of a point each year,
        /// so a fleet mining under 125 kT a year would never wear a planet down.
        /// </summary>
        [Test]
        public void SmallYearsAddUpToAPoint()
        {
            rock.MineralConcentration.Ironium = 100;

            rock.MineRemotely(50);
            rock.MineRemotely(50);
            Assert.AreEqual(100, rock.MineralConcentration.Ironium, "100 kT of the 125");
            Assert.AreEqual(100, rock.DepletionProgress.Ironium);

            rock.MineRemotely(50);
            Assert.AreEqual(99, rock.MineralConcentration.Ironium);
            Assert.AreEqual(25, rock.DepletionProgress.Ironium, "the rest carries over");
        }

        /// <summary>
        /// A big year can take several points, each dearer than the last: 125 kT at 100%, then
        /// 126 at 99%.
        /// </summary>
        [Test]
        public void ABigYearTakesSeveralPoints()
        {
            rock.MineralConcentration.Ironium = 100;

            rock.MineRemotely(251);

            Assert.AreEqual(98, rock.MineralConcentration.Ironium);
            Assert.AreEqual(0, rock.DepletionProgress.Ironium);
        }

        /// <summary>
        /// The kilotons mined in a year come from the concentration it started at.
        /// </summary>
        [Test]
        public void TheYearsMiningUsesTheConcentrationItStartedAt()
        {
            rock.MineralConcentration.Ironium = 100;

            Resources mined = rock.MineRemotely(251);

            Assert.AreEqual(251, mined.Ironium);
        }

        [Test]
        public void AConcentrationNeverFallsBelowOne()
        {
            rock.MineralConcentration.Ironium = 2;

            rock.MineRemotely(100000); // 2000 kT at 2%, past the 1250 for a point
            rock.MineRemotely(100000);

            Assert.AreEqual(1, rock.MineralConcentration.Ironium);
            Assert.AreEqual(0, rock.DepletionProgress.Ironium);
        }

        [Test]
        public void EachMineralWearsDownOnItsOwn()
        {
            rock.MineralConcentration = new Resources(100, 50, 25, 0);

            rock.MineRemotely(250);

            Assert.AreEqual(99, rock.MineralConcentration.Ironium, "250 kT: 125 for the first point, 125 of the 126 for the next");
            Assert.AreEqual(125, rock.DepletionProgress.Ironium);
            Assert.AreEqual(50, rock.MineralConcentration.Boranium, "125 kT of the 250 needed");
            Assert.AreEqual(125, rock.DepletionProgress.Boranium);
            Assert.AreEqual(25, rock.MineralConcentration.Germanium, "63 kT of the 500 needed");
            Assert.AreEqual(63, rock.DepletionProgress.Germanium, "62.5 kT mined rounds to 63");
        }

        // ---------------------------------------------------------------------
        // Where the minerals go
        // ---------------------------------------------------------------------

        [Test]
        public void TheMineralsLandOnThePlanetsSurface()
        {
            rock.ResourcesOnHand = new Resources(1, 2, 3, 0);
            Fleet fleet = MakeFleet(empire, 1, MakeMiner(1, 12), 1, Here, new RemoteMiningTask());

            MineOneYear(fleet);

            Assert.AreEqual(13, rock.ResourcesOnHand.Ironium);
            Assert.AreEqual(8, rock.ResourcesOnHand.Boranium);
            Assert.AreEqual(6, rock.ResourcesOnHand.Germanium);
            Assert.AreEqual(0, fleet.Cargo.Ironium, "not into the fleet's hold");
        }

        [Test]
        public void TheOwnerHearsWhatWasMined()
        {
            Fleet fleet = MakeFleet(empire, 1, MakeMiner(1, 12), 1, Here, new RemoteMiningTask());

            MineOneYear(fleet);

            Message message = server.AllMessages.Single();
            Assert.AreEqual((int)Me, message.Audience);
            Assert.AreEqual(RemoteMiningStep.MessageType, message.Type);
            StringAssert.Contains("12 kT of ironium, 6 kT of boranium and 3 kT of germanium", message.Text);
            StringAssert.Contains("Rock", message.Text);
        }

        /// <summary>
        /// Two fleets at one planet both mine, the second at what the first left.
        /// </summary>
        [Test]
        public void TwoFleetsBothMine()
        {
            MakeFleet(empire, 1, MakeMiner(1, 12), 1, Here, new RemoteMiningTask());
            MakeFleet(enemy, 2, MakeMiner(2, 12), 1, Here, new RemoteMiningTask());

            RemoteMiningStep step = new RemoteMiningStep();
            step.NoteStartPositions(server);
            step.Process(server);

            Assert.AreEqual(24, rock.ResourcesOnHand.Ironium);
            Assert.AreEqual(2, server.AllMessages.Count);
        }

        // ---------------------------------------------------------------------
        // Who may mine, and where
        // ---------------------------------------------------------------------

        [Test]
        public void AnUninhabitedPlanetTakesTheOrder()
        {
            Fleet fleet = MakeFleet(empire, 1, MakeMiner(1, 12), 1, Here, new NoTask());
            RemoteMiningTask task = new RemoteMiningTask();

            Assert.IsTrue(task.IsValid(fleet, rock, empire, null));
            Assert.IsEmpty(task.Messages);
        }

        [Test]
        public void AnInhabitedPlanetRefusesTheOrder()
        {
            rock.Owner = Them;
            Fleet fleet = MakeFleet(empire, 1, MakeMiner(1, 12), 1, Here, new NoTask());
            RemoteMiningTask task = new RemoteMiningTask();

            Assert.IsFalse(task.IsValid(fleet, rock, empire, enemy));

            Message message = task.Messages.Single();
            Assert.AreEqual((int)Me, message.Audience);
            StringAssert.Contains("inhabited", message.Text);
        }

        [Test]
        public void YourOwnPlanetRefusesTheOrder()
        {
            rock.Owner = Me;
            Fleet fleet = MakeFleet(empire, 1, MakeMiner(1, 12), 1, Here, new NoTask());

            Assert.IsFalse(new RemoteMiningTask().IsValid(fleet, rock, empire, empire));
        }

        /// <summary>
        /// An Alternate Reality race has no planet mines, so its miners may work its own
        /// planets (Stars! and FreeStars both allow it). Never another empire's.
        /// </summary>
        [Test]
        public void AnAlternateRealityRaceMinesItsOwnPlanets()
        {
            empire.Race.Traits.SetPrimary("AR");
            rock.Owner = Me;
            Fleet fleet = MakeFleet(empire, 1, MakeMiner(1, 12), 1, Here, new RemoteMiningTask());

            Assert.IsTrue(new RemoteMiningTask().IsValid(fleet, rock, empire, empire));
            Assert.AreEqual(12, MineOneYear(fleet).Ironium);

            rock.Owner = Them;
            Assert.IsFalse(new RemoteMiningTask().IsValid(fleet, rock, empire, enemy), "not someone else's");
        }

        [Test]
        public void AFleetWithNoMiningRobotsRefusesTheOrder()
        {
            Fleet fleet = MakeFleet(empire, 1, MakeMiner(1, 0), 1, Here, new NoTask());
            RemoteMiningTask task = new RemoteMiningTask();

            Assert.IsFalse(task.IsValid(fleet, rock, empire, null));
            StringAssert.Contains("mining robots", task.Messages.Single().Text);
        }

        [Test]
        public void DeepSpaceRefusesTheOrder()
        {
            NovaPoint nowhere = new NovaPoint(500, 500);
            Fleet fleet = MakeFleet(empire, 1, MakeMiner(1, 12), 1, nowhere, new NoTask());
            RemoteMiningTask task = new RemoteMiningTask();

            Assert.IsFalse(task.IsValid(fleet, null, empire, null));
            StringAssert.Contains("deep space", task.Messages.Single().Text);
        }

        /// <summary>
        /// The order is checked again when mining comes round, after fleets have moved and
        /// colonised: a planet taken this year isn't mined, and the order is cancelled.
        /// </summary>
        [Test]
        public void APlanetInhabitedSinceTheOrderIsNotMined()
        {
            Fleet fleet = MakeFleet(empire, 1, MakeMiner(1, 12), 1, Here, new RemoteMiningTask());
            RemoteMiningStep step = new RemoteMiningStep();
            step.NoteStartPositions(server);
            rock.Owner = Them; // colonised during the year

            step.Process(server);

            Assert.AreEqual(0, rock.ResourcesOnHand.Ironium);
            Assert.AreEqual(100, rock.MineralConcentration.Ironium);
            Assert.IsInstanceOf<NoTask>(fleet.Waypoints[0].Task, "the order is cancelled");
            StringAssert.Contains("inhabited", server.AllMessages.Single().Text);
        }

        [Test]
        public void AFleetThatMovedThisYearMinesNothing()
        {
            Fleet fleet = MakeFleet(empire, 1, MakeMiner(1, 12), 1, new NovaPoint(90, 100), new RemoteMiningTask());
            RemoteMiningStep step = new RemoteMiningStep();
            step.NoteStartPositions(server);
            fleet.Position = new NovaPoint(Here);
            fleet.InOrbit = rock;

            step.Process(server);

            Assert.AreEqual(0, rock.ResourcesOnHand.Ironium);
            Assert.IsInstanceOf<RemoteMiningTask>(fleet.Waypoints[0].Task, "the order waits");
        }

        [Test]
        public void AFleetWithoutTheOrderMinesNothing()
        {
            MakeFleet(empire, 1, MakeMiner(1, 12), 1, Here, new NoTask());

            Assert.AreEqual(0, MineOneYear(null).Ironium);
            Assert.AreEqual(0, rock.ResourcesOnHand.Ironium);
        }

        // ---------------------------------------------------------------------
        // Whole turns: the order stands from year to year
        // ---------------------------------------------------------------------

        /// <summary>
        /// The whole way, as a player does it: Remote Mining chosen for the waypoint the fleet
        /// sits on, then turns. It mines every year it stays, and the order stays with it (Lay
        /// Mines used to go back to None the next turn: e2f7950).
        /// </summary>
        [Test]
        public void RemoteMiningWhereTheFleetIsMinesEveryYearItStays()
        {
            AddStar("Far Away", new NovaPoint(900, 900), 50, 50, 50);
            Fleet fleet = MakeFleet(empire, 1, MakeMiner(1, 12), 1, Here, new NoTask());

            WaypointEdit.SetTask(new Stack<ICommand>(), empire, fleet, 0, "Remote Mining");
            List<Message> messages = GenerateTurn();

            Assert.AreEqual(12, rock.ResourcesOnHand.Ironium);
            Assert.IsInstanceOf<RemoteMiningTask>(fleet.Waypoints[0].Task, "the order stands");
            Assert.AreEqual(1, messages.Count(m => m.Type == RemoteMiningStep.MessageType));

            GenerateTurn();

            Assert.AreEqual(24, rock.ResourcesOnHand.Ironium);
            Assert.AreEqual(12, rock.ResourcesOnHand.Boranium);
            Assert.AreEqual(24, rock.DepletionProgress.Ironium, "24 kT towards the next point");
            Assert.IsInstanceOf<RemoteMiningTask>(fleet.Waypoints[0].Task, "the order still stands");
        }

        /// <summary>
        /// A fleet that arrives with the order has moved that year, so it mines from the next.
        /// </summary>
        [Test]
        public void AFleetArrivingWithTheOrderMinesFromTheNextYear()
        {
            AddStar("Far Away", new NovaPoint(900, 900), 50, 50, 50);
            Fleet fleet = MakeFleet(empire, 1, MakeMiner(1, 12), 1, new NovaPoint(80, 100), new NoTask());
            fleet.Waypoints.Add(new Waypoint { Position = new NovaPoint(Here), Destination = "Rock", WarpFactor = 5, Task = new RemoteMiningTask() });

            GenerateTurn();

            Assert.AreEqual(Here, fleet.Position, "arrived");
            Assert.AreEqual(0, rock.ResourcesOnHand.Ironium);
            Assert.IsInstanceOf<RemoteMiningTask>(fleet.Waypoints[0].Task, "the order waits at the waypoint");

            GenerateTurn();

            Assert.AreEqual(12, rock.ResourcesOnHand.Ironium);
        }

        /// <summary>
        /// An order that can't be carried out is cancelled, with a message, as Stars! does.
        /// </summary>
        [Test]
        public void ARefusedOrderIsCancelled()
        {
            AddStar("Far Away", new NovaPoint(900, 900), 50, 50, 50);
            Fleet fleet = MakeFleet(empire, 1, MakeMiner(1, 0), 1, Here, new NoTask());

            WaypointEdit.SetTask(new Stack<ICommand>(), empire, fleet, 0, "Remote Mining");
            List<Message> messages = GenerateTurn();

            Assert.IsInstanceOf<NoTask>(fleet.Waypoints[0].Task);
            Assert.AreEqual(0, rock.ResourcesOnHand.Ironium);
            Assert.IsTrue(messages.Any(m => m.Audience == Me && m.Text.Contains("mining robots")));
        }

        /// <summary>
        /// A miner designed during play reaches the server through the orders file, which
        /// names each part but carries none of its properties. Lay Mines was cancelled every
        /// turn for that reason until the design's parts were linked (f821b76, e2f7950).
        /// </summary>
        [Test]
        public void AMinerDesignedDuringPlayMines()
        {
            AddStar("Far Away", new NovaPoint(900, 900), 50, 50, 50);
            ShipDesign clients = DesignFromComponents("Mini Miner", "Rock Eater", "Robo-Miner", null);
            Assert.AreEqual(24, clients.MiningRate, "the client's copy: two Robo-Miners");

            // What ParseCommands does with the design order read from the orders file.
            ICommand order = ThroughTheOrdersFile(new DesignCommand(CommandMode.Add, clients));
            Assert.IsTrue(order.IsValid(empire), "the server accepts the design");
            order.ApplyToState(empire);

            // What Manufacture does: ships are built from the server's copy.
            Fleet fleet = MakeFleet(empire, 14, empire.Designs[clients.Key], 1, Here, new NoTask());
            WaypointEdit.SetTask(new Stack<ICommand>(), empire, fleet, 0, "Remote Mining");

            GenerateTurn();

            Assert.IsInstanceOf<RemoteMiningTask>(fleet.Waypoints[0].Task, "the order stands, not cancelled");
            Assert.AreEqual(24, rock.ResourcesOnHand.Ironium);
        }

        // ---------------------------------------------------------------------
        // The Waypoint Task box, the orders file and saved games
        // ---------------------------------------------------------------------

        /// <summary>
        /// "Remote Mining" in the fleet panel's box (FleetDetail.Designer.cs) is this task, and
        /// the task's name brings the box back to it.
        /// </summary>
        [Test]
        public void TheBoxsRemoteMiningIsThisTask()
        {
            IWaypointTask task = new Waypoint().LoadTask("Remote Mining", null);

            Assert.IsInstanceOf<RemoteMiningTask>(task);
            Assert.AreEqual("Remote Mining", task.Name);
        }

        [Test]
        public void TheOrderReachesTheServer()
        {
            Fleet fleet = MakeFleet(empire, 1, MakeMiner(1, 12), 1, Here, new NoTask());
            Stack<ICommand> commands = new Stack<ICommand>();
            WaypointEdit.SetTask(commands, empire, fleet, 0, "Remote Mining");

            XmlElement saved = CommandStack.ToXml(new XmlDocument(), commands);
            WaypointCommand order = (WaypointCommand)CommandStack.FromXml(saved).Single();

            Assert.IsInstanceOf<RemoteMiningTask>(order.Waypoint.Task);
            Assert.AreEqual(fleet.Key, order.FleetKey);
            Assert.AreEqual(0, order.Index);
        }

        /// <summary>
        /// Reopening a turn replays its orders on the empire loaded from the turn file.
        /// </summary>
        [Test]
        public void AReopenedTurnKeepsTheOrder()
        {
            Fleet fleet = MakeFleet(empire, 1, MakeMiner(1, 12), 1, Here, new NoTask());
            Stack<ICommand> commands = new Stack<ICommand>();
            WaypointEdit.SetTask(commands, empire, fleet, 0, "Remote Mining");
            Stack<ICommand> reloaded = CommandStack.FromXml(CommandStack.ToXml(new XmlDocument(), commands));

            fleet.Waypoints[0].Task = new NoTask(); // as the turn file has it
            CommandStack.Reapply(reloaded, empire, savedThisTurn: true);

            Assert.IsInstanceOf<RemoteMiningTask>(fleet.Waypoints[0].Task);
            Assert.AreEqual(1, reloaded.Count, "and the order is still there to send");
        }

        [Test]
        public void AWaypointSavesTheOrder()
        {
            Waypoint waypoint = new Waypoint { Position = new NovaPoint(Here), Destination = "Rock", WarpFactor = 5, Task = new RemoteMiningTask() };
            XmlDocument xmldoc = new XmlDocument();

            Waypoint loaded = new Waypoint(waypoint.ToXml(xmldoc));

            Assert.IsInstanceOf<RemoteMiningTask>(loaded.Task);
        }

        [Test]
        public void AStarSavesHowFarItsConcentrationsAreWornDown()
        {
            rock.DepletionProgress = new Resources(12, 34, 56, 0);
            XmlDocument xmldoc = new XmlDocument();

            Star loaded = new Star(rock.ToXml(xmldoc));

            Assert.AreEqual(12, loaded.DepletionProgress.Ironium);
            Assert.AreEqual(34, loaded.DepletionProgress.Boranium);
            Assert.AreEqual(56, loaded.DepletionProgress.Germanium);
        }

        /// <summary>
        /// A star saved before remote mining has no progress element and loads with none.
        /// </summary>
        [Test]
        public void AnOlderStarLoadsWithNoProgress()
        {
            XmlDocument xmldoc = new XmlDocument();
            XmlElement saved = rock.ToXml(xmldoc);
            foreach (XmlNode node in saved.SelectNodes("DepletionProgress"))
            {
                saved.RemoveChild(node);
            }

            Star loaded = new Star(saved);

            Assert.AreEqual(0, loaded.DepletionProgress.Ironium);
        }

        /// <summary>
        /// The server's save, as the console writes it at the end of a turn and reads it when
        /// the game is opened again.
        /// </summary>
        [Test]
        public void TheServerSaveKeepsTheOrderAndTheWear()
        {
            ShipDesign design = MakeMiner(((long)Me << 32) | 1, 12);
            empire.Designs.Add(design.Key, design);
            Fleet fleet = MakeFleet(empire, 1, design, 1, Here, new RemoteMiningTask());
            fleet.InOrbit = null; // loading links it through the empire's star reports, which this test has none of
            rock.DepletionProgress.Ironium = 77;
            server.GameFolder = Path.GetTempPath();
            server.StatePathName = Path.GetTempFileName();
            try
            {
                server.ToXml();
                XmlDocument xmldoc = new XmlDocument();
                xmldoc.Load(server.StatePathName);

                ServerData loaded = new ServerData(xmldoc);

                Fleet loadedFleet = loaded.AllEmpires[Me].OwnedFleets[fleet.Key];
                Assert.IsInstanceOf<RemoteMiningTask>(loadedFleet.Waypoints[0].Task);
                Assert.AreEqual(77, loaded.AllStars["Rock"].DepletionProgress.Ironium);
            }
            finally
            {
                File.Delete(server.StatePathName);
            }
        }

        // ---------------------------------------------------------------------

        /// <summary>
        /// Run the mining step once, over a year in which nothing moved. Returns what the
        /// given fleet's planet gained (all of it, if fleet is null).
        /// </summary>
        private Resources MineOneYear(Fleet fleet)
        {
            Resources before = new Resources(rock.ResourcesOnHand);
            RemoteMiningStep step = new RemoteMiningStep();
            step.NoteStartPositions(server);
            step.Process(server);
            return rock.ResourcesOnHand - before;
        }

        /// <summary>
        /// Generate a whole turn, keeping its messages (Generate clears them once the intel is
        /// written).
        /// </summary>
        private List<Message> GenerateTurn()
        {
            MessageKeepingTurnGenerator generator = new MessageKeepingTurnGenerator(server);
            generator.Generate();
            return generator.Messages;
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

        private Fleet MakeFleet(EmpireData owner, uint id, ShipDesign design, int ships, NovaPoint at, IWaypointTask task)
        {
            Fleet fleet = new Fleet("Miner " + id, (ushort)owner.Id, id, new NovaPoint(at));
            fleet.Composition.Add(design.Key, new ShipToken(design, ships));
            Star star = server.AllStars.Values.FirstOrDefault(s => s.Position == fleet.Position);
            fleet.Waypoints.Add(new Waypoint { Position = new NovaPoint(at), Destination = star != null ? star.Name : "Space", Task = task });
            fleet.InOrbit = star;
            owner.AddOrUpdateFleet(fleet);
            return fleet;
        }

        /// <summary>
        /// A design carrying robots of one rating (none if the rating is 0).
        /// </summary>
        private static ShipDesign MakeMiner(long key, int rating, int robots = 1)
        {
            Hull hull = new Hull();
            hull.Modules = new List<HullModule>();
            hull.ArmorStrength = 20;
            hull.FuelCapacity = 200;

            ShipDesign design = new ShipDesign(key);
            design.Name = "Miner";
            design.Icon = new ShipIcon("Large_Freighter0000.png", null); // saving a design writes its icon
            design.Blueprint = new Component();
            design.Blueprint.Name = "Test Miner Hull"; // loading looks hulls up by name
            design.Blueprint.Properties.Add("Hull", hull);

            if (rating > 0)
            {
                Component robot = new Component();
                robot.Name = "Robot " + rating;
                robot.Properties.Add("Mining Robot", new IntegerProperty(rating));
                hull.Modules.Add(new HullModule { ComponentType = "Mining Robot", ComponentMaximum = robots, ComponentCount = robots, AllocatedComponent = robot });
            }

            design.Update();
            return design;
        }

        /// <summary>
        /// A design as the ship designer makes it from components.xml: every slot that takes
        /// a robot gets the robot, every engine slot the engine (if one is named), each slot
        /// filled up.
        /// </summary>
        private static ShipDesign DesignFromComponents(string hullName, string designName, string robot, string engine)
        {
            // A copy: the loaded components are shared by every test.
            AllComponents allComponents = new AllComponents();
            Assert.IsNotNull(allComponents.Fetch(hullName), "components.xml has the " + hullName);
            Component hull = new Component(allComponents.Fetch(hullName));

            foreach (HullModule module in ((Hull)hull.Properties["Hull"]).Modules)
            {
                string part = null;
                switch (module.ComponentType)
                {
                    case "Mining Robot":
                    case "General Purpose":
                        part = robot;
                        break;
                    case "Engine":
                        part = engine;
                        break;
                }

                if (part != null)
                {
                    module.AllocatedComponent = allComponents.Fetch(part);
                    Assert.IsNotNull(module.AllocatedComponent, "components.xml has the " + part);
                    module.ComponentCount = module.ComponentMaximum;
                }
            }

            ShipDesign design = new ShipDesign(0x10000000C);
            design.Name = designName;
            design.Owner = Me;
            design.Type = ItemType.Ship;
            design.Blueprint = hull;
            design.Icon = new ShipIcon("Large_Freighter0000.png", null);
            design.Update();
            return design;
        }

        /// <summary>
        /// An order written to XML, as the client's orders file holds it, and read back.
        /// </summary>
        private static ICommand ThroughTheOrdersFile(ICommand command)
        {
            XmlDocument xmldoc = new XmlDocument();
            xmldoc.AppendChild(command.ToXml(xmldoc));
            return CommandReader.Read(xmldoc.DocumentElement);
        }

        /// <summary>
        /// A whole turn that keeps the year's messages, which Generate otherwise clears once
        /// the intel is written.
        /// </summary>
        private class MessageKeepingTurnGenerator : SimpleTurnGenerator
        {
            private readonly ServerData state;

            public MessageKeepingTurnGenerator(ServerData serverState) : base(serverState)
            {
                state = serverState;
                Messages = new List<Message>();
            }

            public List<Message> Messages { get; private set; }

            protected override void WriteIntel()
            {
                Messages.AddRange(state.AllMessages);
            }
        }
    }
}
