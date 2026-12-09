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
    /// The Lay Mines order lays mines, by the Stars! rules (see MineLayingStep and
    /// MinefieldDecayStep): a year's mines from a fleet that stays put, into its owner's own
    /// field of that kind or a new one, and every field decays once a year. The order used
    /// to do nothing at all.
    /// </summary>
    [TestFixture]
    public class MineLayingTest
    {
        private const ushort Me = 1;
        private const ushort Them = 2;
        private static readonly NovaPoint Here = new NovaPoint(100, 100);

        private EmpireData empire;
        private EmpireData enemy;
        private ServerData server;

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
        }

        // ---------------------------------------------------------------------
        // How many mines a year
        // ---------------------------------------------------------------------

        [Test]
        public void AFleetLaysEachShipsRateTimesItsShips()
        {
            Fleet fleet = MakeFleet(empire, 1, MakeLayer(1, MineType.Standard, 40), 3, Here, new LayMinesTask());

            Assert.AreEqual(120, fleet.MinesLaidPerYear(MineType.Standard));
            Assert.AreEqual(0, fleet.MinesLaidPerYear(MineType.Heavy));
            Assert.AreEqual(0, fleet.MinesLaidPerYear(MineType.SpeedTrap));
        }

        /// <summary>
        /// The mine-layer hulls carry a "Mine Layer Efficiency" of 2. It used to be ignored.
        /// </summary>
        [Test]
        public void AMineLayerHullDoublesTheRate()
        {
            ShipDesign design = MakeLayer(1, MineType.Standard, 40, 2.0);
            Fleet fleet = MakeFleet(empire, 1, design, 2, Here, new LayMinesTask());

            Assert.AreEqual(80, design.MinesLaidPerYear(MineType.Standard));
            Assert.AreEqual(80, design.MineCount);
            Assert.AreEqual(160, fleet.MinesLaidPerYear(MineType.Standard));
        }

        /// <summary>
        /// The order checks the fleet can lay mines. It used to count standard mines only, so a
        /// fleet of heavy layers had its order cancelled.
        /// </summary>
        [Test]
        public void HeavyLayersCanTakeTheOrder()
        {
            Fleet fleet = MakeFleet(empire, 1, MakeLayer(1, MineType.Heavy, 50), 1, Here, new LayMinesTask());

            Assert.AreEqual(50, fleet.NumberOfMines);
            Assert.IsTrue(new LayMinesTask().IsValid(fleet, null, empire, null));
        }

        [Test]
        public void AFleetWithNoLayersCannotTakeTheOrder()
        {
            Fleet fleet = MakeFleet(empire, 1, MakeLayer(1, MineType.Standard, 0), 1, Here, new LayMinesTask());
            LayMinesTask order = new LayMinesTask();

            Assert.IsFalse(order.IsValid(fleet, null, empire, null));
            Assert.AreEqual((int)Me, order.Messages.Single().Audience);
        }

        // ---------------------------------------------------------------------
        // Laying
        // ---------------------------------------------------------------------

        [Test]
        public void AFleetThatStaysPutLaysANewField()
        {
            Fleet fleet = MakeFleet(empire, 1, MakeLayer(1, MineType.Standard, 40), 2, Here, new LayMinesTask());

            MineLayingStep step = new MineLayingStep();
            step.NoteStartPositions(server);
            step.Process(server);

            Minefield field = server.AllMinefields.Values.Single();
            Assert.AreEqual(80, field.NumberOfMines);
            Assert.AreEqual((int)Me, (int)field.Owner);
            Assert.AreEqual(1u, field.Id);
            Assert.AreEqual(field.Key, server.AllMinefields.Keys.Single(), "filed under its own key");
            Assert.AreEqual(Here, field.Position);
            Assert.AreEqual(MineType.Standard, field.MineType);
            Assert.AreEqual(4, field.SafeSpeed, "the layer's safe speed");
            Assert.AreEqual(ItemType.Minefield, field.Type);

            Message message = server.AllMessages.Single();
            Assert.AreEqual((int)Me, message.Audience);
            Assert.AreEqual(MineLayingStep.MessageType, message.Type);
            Assert.AreEqual("Layer 1 has laid 80 standard mines, starting a new minefield.", message.Text);
        }

        /// <summary>
        /// Only a fleet that ends the year where it started lays mines: one that arrives lays
        /// from the next year on.
        /// </summary>
        [Test]
        public void AFleetThatMovedThisYearLaysNothing()
        {
            Fleet fleet = MakeFleet(empire, 1, MakeLayer(1, MineType.Standard, 40), 2, Here, new LayMinesTask());

            MineLayingStep step = new MineLayingStep();
            step.NoteStartPositions(server);
            fleet.Position = new NovaPoint(130, 100);
            fleet.Waypoints[0].Position = new NovaPoint(fleet.Position);
            step.Process(server);

            Assert.IsEmpty(server.AllMinefields);
        }

        [Test]
        public void AFleetWithoutTheOrderLaysNothing()
        {
            MakeFleet(empire, 1, MakeLayer(1, MineType.Standard, 40), 2, Here, new NoTask());

            MineLayingStep step = new MineLayingStep();
            step.NoteStartPositions(server);
            step.Process(server);

            Assert.IsEmpty(server.AllMinefields);
        }

        /// <summary>
        /// Mines laid inside your own field join it, and its centre moves towards the layer by
        /// the new mines' share: 100 of 500 mines laid 10 ly east moves it 2 ly east.
        /// </summary>
        [Test]
        public void MinesLaidInsideYourFieldJoinItAndPullItsCentre()
        {
            Minefield field = AddField(Me, 1, Here, 400, MineType.Standard);
            Fleet fleet = MakeFleet(empire, 1, MakeLayer(1, MineType.Standard, 100), 1, new NovaPoint(110, 100), new LayMinesTask());

            Message message = MineLayingStep.Lay(server.AllMinefields, fleet, MineType.Standard, 100);

            Assert.AreSame(field, server.AllMinefields.Values.Single());
            Assert.AreEqual(500, field.NumberOfMines);
            Assert.AreEqual(new NovaPoint(102, 100), field.Position);
            Assert.AreEqual("Layer 1 has laid 100 standard mines, adding to a minefield that now holds 500.", message.Text);
        }

        [Test]
        public void MinesLaidOutsideYourFieldStartAnother()
        {
            Minefield old = AddField(Me, 1, Here, 100, MineType.Standard); // radius 10
            Fleet fleet = MakeFleet(empire, 1, MakeLayer(1, MineType.Standard, 50), 1, new NovaPoint(120, 100), new LayMinesTask());

            MineLayingStep.Lay(server.AllMinefields, fleet, MineType.Standard, 50);

            Assert.AreEqual(2, server.AllMinefields.Count);
            Assert.AreEqual(100, old.NumberOfMines);
            Minefield added = server.AllMinefields.Values.Single(f => f != old);
            Assert.AreEqual(2u, added.Id);
            Assert.AreEqual(new NovaPoint(120, 100), added.Position);
            Assert.AreEqual(50, added.NumberOfMines);
        }

        [Test]
        public void AnotherEmpiresFieldIsNeverJoined()
        {
            Minefield theirs = AddField(Them, 1, Here, 400, MineType.Standard);
            Fleet fleet = MakeFleet(empire, 1, MakeLayer(1, MineType.Standard, 40), 1, Here, new LayMinesTask());

            MineLayingStep.Lay(server.AllMinefields, fleet, MineType.Standard, 40);

            Assert.AreEqual(400, theirs.NumberOfMines);
            Minefield mine = server.AllMinefields.Values.Single(f => f.Owner == Me);
            Assert.AreEqual(40, mine.NumberOfMines);
            Assert.AreEqual(1u, mine.Id, "Ids are counted per empire");
            Assert.AreNotEqual(theirs.Key, mine.Key);
        }

        [Test]
        public void EachKindOfMineHasItsOwnField()
        {
            Minefield standard = AddField(Me, 1, Here, 400, MineType.Standard);
            Fleet fleet = MakeFleet(empire, 1, MakeLayer(1, MineType.Heavy, 50), 1, Here, new LayMinesTask());

            MineLayingStep step = new MineLayingStep();
            step.NoteStartPositions(server);
            step.Process(server);

            Assert.AreEqual(400, standard.NumberOfMines);
            Minefield heavy = server.AllMinefields.Values.Single(f => f.MineType == MineType.Heavy);
            Assert.AreEqual(50, heavy.NumberOfMines);
            Assert.AreEqual(6, heavy.SafeSpeed, "the heavy layer's safe speed");
        }

        [TestCase(400, 20)]
        [TestCase(440, 20)]
        [TestCase(441, 21)]
        public void RadiusIsTheSquareRootOfTheMines(int mines, int radius)
        {
            Minefield field = new Minefield();
            field.NumberOfMines = mines;

            Assert.AreEqual(radius, field.Radius);
        }

        [Test]
        public void AFieldReachesExactlyItsRadius()
        {
            Minefield field = AddField(Me, 1, Here, 400, MineType.Standard);

            Assert.IsTrue(field.Contains(new NovaPoint(120, 100)));
            Assert.IsTrue(field.Contains(new NovaPoint(112, 116)), "12-16-20 triangle");
            Assert.IsFalse(field.Contains(new NovaPoint(121, 100)));
        }

        // ---------------------------------------------------------------------
        // Decay
        // ---------------------------------------------------------------------

        [TestCase(1000, 0, 980, Description = "2% a year")]
        [TestCase(1000, 2, 900, Description = "and 4% more for each planet inside")]
        [TestCase(1000, 20, 500, Description = "but never more than half")]
        [TestCase(100, 0, 90, Description = "and never fewer than 10")]
        [TestCase(8, 0, 0, Description = "down to none")]
        public void AFieldDecays(int mines, int planetsInside, int left)
        {
            Minefield field = new Minefield();
            field.NumberOfMines = mines;

            field.Decay(planetsInside);

            Assert.AreEqual(left, field.NumberOfMines);
        }

        [Test]
        public void DecayCountsThePlanetsInsideTheField()
        {
            Minefield field = AddField(Me, 1, Here, 1000, MineType.Standard); // radius 31.6
            AddStar("Inside", new NovaPoint(110, 100));
            AddStar("Edge", new NovaPoint(130, 100));
            AddStar("Outside", new NovaPoint(140, 100));

            new MinefieldDecayStep().Process(server);

            Assert.AreEqual(900, field.NumberOfMines, "2% + 2 x 4%");
        }

        [Test]
        public void AFieldThatRunsOutIsRemoved()
        {
            AddField(Me, 1, Here, 10, MineType.Standard);
            Minefield big = AddField(Me, 2, new NovaPoint(300, 300), 1000, MineType.Standard);

            new MinefieldDecayStep().Process(server);

            Assert.AreSame(big, server.AllMinefields.Values.Single());
        }

        // ---------------------------------------------------------------------
        // Whole turns
        // ---------------------------------------------------------------------

        /// <summary>
        /// The whole way, as a player does it: Lay Mines chosen for the waypoint the fleet sits
        /// on, then turns. Each year it lays 80 mines, and then the field decays (here by the
        /// minimum of 10). The order stays, so it lays again the next year.
        /// </summary>
        [Test]
        public void LayMinesWhereTheFleetIsLaysEveryYearItStays()
        {
            AddStar("Far Away", new NovaPoint(900, 900));
            Fleet fleet = MakeFleet(empire, 1, MakeLayer(1, MineType.Standard, 40), 2, Here, new NoTask());

            WaypointEdit.SetTask(new Stack<ICommand>(), empire, fleet, 0, "Lay Mines");
            new SimpleTurnGenerator(server).Generate();

            Minefield field = server.AllMinefields.Values.Single();
            Assert.AreEqual((int)Me, (int)field.Owner);
            Assert.AreEqual(Here, field.Position);
            Assert.AreEqual(70, field.NumberOfMines, "80 laid, then 10 decayed");
            Assert.IsInstanceOf<LayMinesTask>(fleet.Waypoints[0].Task, "the order stands");

            new SimpleTurnGenerator(server).Generate();

            Assert.AreSame(field, server.AllMinefields.Values.Single());
            Assert.AreEqual(140, field.NumberOfMines, "70 + 80, then 10 decayed");
        }

        /// <summary>
        /// A fleet that arrives with the order has moved that year, so it lays from the next.
        /// </summary>
        [Test]
        public void AFleetArrivingWithTheOrderLaysFromTheNextYear()
        {
            AddStar("Far Away", new NovaPoint(900, 900));
            NovaPoint there = new NovaPoint(120, 100);
            Fleet fleet = MakeFleet(empire, 1, MakeLayer(1, MineType.Standard, 40), 2, Here, new NoTask());
            fleet.Waypoints.Add(new Waypoint { Position = new NovaPoint(there), Destination = "There", WarpFactor = 5, Task = new LayMinesTask() });

            new SimpleTurnGenerator(server).Generate();

            Assert.AreEqual(there, fleet.Position, "arrived");
            Assert.IsEmpty(server.AllMinefields);
            Assert.IsInstanceOf<LayMinesTask>(fleet.Waypoints[0].Task, "the order waits at the waypoint");

            new SimpleTurnGenerator(server).Generate();

            Minefield field = server.AllMinefields.Values.Single();
            Assert.AreEqual(there, field.Position);
            Assert.AreEqual(70, field.NumberOfMines);
        }

        /// <summary>
        /// Matthew's game: a mine layer designed during play, from the real components. The
        /// design reaches the server through the orders file, which names each part but carries
        /// none of its properties, and the console builds ships from the copy it holds. That
        /// copy used to stay a bare hull until the game was reloaded, so every Frigate "had no
        /// mine laying pod" and its Lay Mines order was cancelled each turn. (DesignCommand now
        /// links the parts: f821b76.)
        /// </summary>
        [Test]
        public void AMineLayerDesignedDuringPlayLaysMines()
        {
            AddStar("Far Away", new NovaPoint(900, 900));
            ShipDesign clients = DesignAFrigateMineLayer();
            Assert.AreEqual(240, clients.MinesLaidPerYear(MineType.Standard), "the client's copy: three Mine Dispenser 80s");

            // What ParseCommands does with the design order read from the orders file.
            ICommand order = ThroughTheOrdersFile(new DesignCommand(CommandMode.Add, clients));
            Assert.IsTrue(order.IsValid(empire), "the server accepts the design");
            order.ApplyToState(empire);

            // What Manufacture does: ships are built from the server's copy.
            Fleet fleet = MakeFleet(empire, 14, empire.Designs[clients.Key], 1, Here, new NoTask());
            WaypointEdit.SetTask(new Stack<ICommand>(), empire, fleet, 0, "Lay Mines");

            new SimpleTurnGenerator(server).Generate();

            Assert.IsInstanceOf<LayMinesTask>(fleet.Waypoints[0].Task, "the order stands, not cancelled");
            Minefield field = server.AllMinefields.Values.Single();
            Assert.AreEqual(230, field.NumberOfMines, "240 laid, then 10 decayed");
        }

        // ---------------------------------------------------------------------
        // Hitting mines
        // ---------------------------------------------------------------------

        /// <summary>
        /// The hit check never asked whose mines they were, so a fleet speeding out of its own
        /// field could hit it.
        /// </summary>
        [Test]
        public void YourOwnMinesNeverHitYourFleets()
        {
            AddField(Me, 1, Here, 900, MineType.Standard); // radius 30
            Fleet fleet = MakeSpeeder(empire, 1, 20);

            MinefieldOutcome outcome = FlyEast(fleet);

            Assert.AreEqual(MinefieldOutcome.Clear, outcome);
            Assert.AreEqual(20, fleet.Composition.Values.Single().Armor);
            Assert.IsEmpty(server.AllMessages);
        }

        /// <summary>
        /// The control for the test above, with dice that always hit. (The hit model itself is
        /// pinned in MinefieldHitTest.) A lone ship takes a standard field's fleet minimum of
        /// 500. The hit sets off 5% of the field's mines; that is not decay, which comes once a
        /// year in MinefieldDecayStep. (Decay used to run here, once for each fleet.)
        /// </summary>
        [Test]
        public void AnEnemyFleetInYourFieldIsHit()
        {
            Minefield field = AddField(Me, 1, Here, 900, MineType.Standard);
            Fleet fleet = MakeSpeeder(enemy, 1, 1000);

            MinefieldOutcome outcome = FlyEast(fleet);

            Assert.AreEqual(MinefieldOutcome.Stopped, outcome);
            Assert.AreEqual(500, fleet.Composition.Values.Single().Armor);
            Assert.AreEqual(1, server.AllMessages.Count(m => m.Audience == Them), "the fleet's owner is told");
            Assert.AreEqual(1, server.AllMessages.Count(m => m.Audience == Me), "and so is the field's");
            Assert.AreEqual(855, field.NumberOfMines);
        }

        /// <summary>
        /// A fleet the mines destroy is left empty for the cleanup after movement. It used to be
        /// removed from its empire on the spot, which broke the loop over all fleets, and its
        /// message couldn't be saved (Event was a bare string, with no Type).
        /// </summary>
        [Test]
        public void AFleetLostToMinesIsLeftForTheCleanup()
        {
            AddField(Me, 1, Here, 900, MineType.Standard);
            Fleet fleet = MakeSpeeder(enemy, 1, 20);

            Assert.DoesNotThrow(() =>
            {
                foreach (Fleet each in server.IterateAllFleets())
                {
                    Assert.AreEqual(MinefieldOutcome.Destroyed, FlyEast(each));
                }
            });

            Assert.IsEmpty(fleet.Composition);
            foreach (Message message in server.AllMessages)
            {
                Assert.DoesNotThrow(() => message.ToXml(new XmlDocument()));
            }

            server.CleanupFleets();
            Assert.IsFalse(enemy.OwnedFleets.ContainsKey(fleet.Key));
        }

        // ---------------------------------------------------------------------
        // Saving, and the players' intel
        // ---------------------------------------------------------------------

        [Test]
        public void AMinefieldSurvivesSavingAndLoading()
        {
            Minefield field = AddField(Me, 3, new NovaPoint(12, 34), 567, MineType.SpeedTrap);
            field.SafeSpeed = 5;

            Minefield loaded = new Minefield(field.ToXml(new XmlDocument()));

            AssertSameField(field, loaded);
        }

        /// <summary>
        /// The intel file is how the owner sees their field. Its loader looked for "Minefield"
        /// while the field saved itself as "Minefiled", so no field ever arrived.
        /// </summary>
        [Test]
        public void ThePlayersIntelCarriesTheirMinefields()
        {
            Minefield field = AddField(Me, 3, new NovaPoint(12, 34), 567, MineType.Heavy);
            Intel intel = new Intel();
            intel.AllMinefields = server.AllMinefields;

            XmlDocument xmldoc = new XmlDocument();
            Global.InitializeXmlDocument(xmldoc);
            xmldoc.ChildNodes.Item(1).AppendChild(intel.ToXml(xmldoc));
            Intel loaded = new Intel(xmldoc);

            AssertSameField(field, loaded.AllMinefields[field.Key]);
        }

        /// <summary>
        /// The server's save: it read each field's key back as an int, which a key holding its
        /// owner overflows.
        /// </summary>
        [Test]
        public void TheServerSaveKeepsMinefields()
        {
            Minefield field = AddField(Me, 3, new NovaPoint(12, 34), 567, MineType.Standard);
            server.GameFolder = Path.GetTempPath();
            server.StatePathName = Path.GetTempFileName();
            try
            {
                server.ToXml();
                XmlDocument xmldoc = new XmlDocument();
                xmldoc.Load(server.StatePathName);

                ServerData loaded = new ServerData(xmldoc);

                AssertSameField(field, loaded.AllMinefields[field.Key]);
            }
            finally
            {
                File.Delete(server.StatePathName);
            }
        }

        // ---------------------------------------------------------------------

        private static void AssertSameField(Minefield expected, Minefield actual)
        {
            Assert.AreEqual(expected.Key, actual.Key);
            Assert.AreEqual(expected.Owner, actual.Owner);
            Assert.AreEqual(expected.Id, actual.Id);
            Assert.AreEqual(expected.Position, actual.Position);
            Assert.AreEqual(expected.NumberOfMines, actual.NumberOfMines);
            Assert.AreEqual(expected.SafeSpeed, actual.SafeSpeed);
            Assert.AreEqual(expected.MineType, actual.MineType);
        }

        private Minefield AddField(ushort owner, uint id, NovaPoint at, int mines, MineType kind)
        {
            Minefield field = new Minefield();
            field.Owner = owner;
            field.Id = id;
            field.Position = new NovaPoint(at);
            field.NumberOfMines = mines;
            field.MineType = kind;
            server.AllMinefields.Add(field.Key, field);
            return field;
        }

        private void AddStar(string name, NovaPoint at)
        {
            Star star = new Star();
            star.Name = name;
            star.Position = new NovaPoint(at);
            server.AllStars.Add(star.Key, star);
        }

        /// <summary>
        /// Fly a fleet 81 ly east, a year at warp 9, and check the leg for mines with dice that
        /// always hit.
        /// </summary>
        private MinefieldOutcome FlyEast(Fleet fleet)
        {
            NovaPoint from = new NovaPoint(fleet.Position);
            fleet.Position = new NovaPoint(from.X + 81, from.Y);
            return new CheckForMinefields(server, new ScriptedRandom(0)).Check(fleet, from, 9, false);
        }

        /// <summary>
        /// A one-ship fleet 10 ly east of Here, heading far east at warp 9.
        /// </summary>
        private Fleet MakeSpeeder(EmpireData owner, uint id, int armor)
        {
            NovaPoint at = new NovaPoint(110, 100);
            Fleet fleet = MakeFleet(owner, id, MakeLayer(50 + id, MineType.Standard, 0, 0, armor), 1, at, new NoTask());
            fleet.Waypoints[0] = new Waypoint { Position = new NovaPoint(500, 100), Destination = "Far East", WarpFactor = 9, Task = new NoTask() };
            return fleet;
        }

        private static Fleet MakeFleet(EmpireData owner, uint id, ShipDesign design, int ships, NovaPoint at, IWaypointTask task)
        {
            Fleet fleet = new Fleet("Layer " + id, (ushort)owner.Id, id, new NovaPoint(at));
            fleet.Composition.Add(design.Key, new ShipToken(design, ships));
            fleet.Waypoints.Add(new Waypoint { Position = new NovaPoint(at), Destination = "Here", Task = task });
            owner.AddOrUpdateFleet(fleet);
            return fleet;
        }

        /// <summary>
        /// Matthew's "Frigate Mine Layer", as the ship designer makes it from components.xml:
        /// a Frigate with a fuel scoop, two Tritanium, three Mine Dispenser 80s and two Ferret
        /// Scanners.
        /// </summary>
        private static ShipDesign DesignAFrigateMineLayer()
        {
            AllComponents allComponents = new AllComponents();
            Component frigate = allComponents.Fetch("Frigate");
            Assert.IsNotNull(frigate, "components.xml has the Frigate");

            foreach (HullModule module in ((Hull)frigate.Properties["Hull"]).Modules)
            {
                string part = null;
                switch (module.ComponentType)
                {
                    case "Engine":
                        part = "Trans-Galactic Fuel Scoop";
                        break;
                    case "Shield or Armor":
                        part = "Tritanium";
                        break;
                    case "General Purpose":
                        part = "Mine Dispenser 80";
                        break;
                    case "Scanner":
                        part = "Ferret Scanner";
                        break;
                }

                module.AllocatedComponent = allComponents.Fetch(part);
                Assert.IsNotNull(module.AllocatedComponent, "components.xml has the " + part);
                module.ComponentCount = module.ComponentMaximum;
            }

            ShipDesign design = new ShipDesign(0x10000000B);
            design.Name = "Frigate Mine Layer";
            design.Owner = Me;
            design.Type = ItemType.Ship;
            design.Blueprint = frigate;
            design.Icon = AllShipIcons.Data.GetIconBySource("Frigate0000.png");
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
        /// A design with one kind of mine layer, at the safe speed and hit chance Nova's
        /// components give that kind, and optionally a mine-layer hull's efficiency.
        /// </summary>
        private static ShipDesign MakeLayer(long key, MineType kind, int rate, double hullEfficiency = 0, int armor = 20)
        {
            Hull hull = new Hull();
            hull.Modules = new List<HullModule>();
            hull.ArmorStrength = armor;
            hull.FuelCapacity = 200;

            ShipDesign design = new ShipDesign(key);
            design.Name = "Mine Layer";
            design.Blueprint = new Component();
            design.Blueprint.Properties.Add("Hull", hull);

            if (rate > 0)
            {
                MineLayer layer = new MineLayer();
                layer.LayerRate = rate;
                switch (kind)
                {
                    case MineType.Heavy:
                        layer.HitChance = MineLayer.HeavyHitChance;
                        layer.SafeSpeed = 6;
                        break;
                    case MineType.SpeedTrap:
                        layer.HitChance = MineLayer.SpeedTrapHitChance;
                        layer.SafeSpeed = 5;
                        break;
                    default:
                        layer.HitChance = MineLayer.StandardHitChance;
                        layer.SafeSpeed = 4;
                        break;
                }
                design.Blueprint.Properties.Add("Mine Layer", layer);
            }

            if (hullEfficiency > 0)
            {
                DoubleProperty efficiency = new DoubleProperty();
                efficiency.Value = hullEfficiency;
                design.Blueprint.Properties.Add("Mine Layer Efficiency", efficiency);
            }

            design.Update();
            return design;
        }
    }
}
