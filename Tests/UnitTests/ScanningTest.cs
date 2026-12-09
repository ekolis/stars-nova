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
    using Nova.Server.TurnSteps;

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

        // A homeworld, with planets 150 and 200 ly out and enemy fleets 150 and 250 ly out.
        private const ushort Enemy = 2;
        private const long EnemyDesignKey = 0x200000001;
        private static readonly NovaPoint HomeAt = new NovaPoint(500, 500);
        private static readonly NovaPoint NearPlanetAt = new NovaPoint(650, 500);
        private static readonly NovaPoint FarPlanetAt = new NovaPoint(300, 500);
        private static readonly NovaPoint NearFleetAt = new NovaPoint(500, 650);
        private static readonly NovaPoint FarFleetAt = new NovaPoint(500, 250);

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
        // Planetary scanners. In Stars! (FreeStars' Planet::GetScanSpace/GetScanPenetrating)
        // a planet with a scanner scans with the best planetary scanner its owner can build,
        // which has a normal range and a penetrating range of its own.

        /// <summary>
        /// The best planetary scanner a race can build: the Snoopers once it has the tech,
        /// but never for No Advanced Scanners, and nothing at all for Alternate Reality.
        /// </summary>
        [TestCase("JOAT", null, "Snooper 320X", 320, 160)]
        [TestCase("JOAT", "NAS", "Scoper 280", 280, 0)]
        [TestCase("AR", null, null, 0, 0)]
        public void ARaceGetsTheBestScannerItCanBuild(string primary, string secondary, string expected, int normal, int penetrating)
        {
            EmpireData empire = AnEmpire(Me, new TechLevel(3, 10, 3, 0, 0, 0), primary, secondary);

            Component best = empire.BestPlanetaryScanner();

            if (expected == null)
            {
                Assert.IsNull(best);
                return;
            }

            Assert.AreEqual(expected, best.Name);
            Scanner ranges = (Scanner)best.Properties["Scanner"];
            Assert.AreEqual(normal, ranges.NormalScan);
            Assert.AreEqual(penetrating, ranges.PenetratingScan);
        }

        /// <summary>
        /// Research puts each new component on the race's list whether its traits bar it or
        /// not, so the choice has to check the traits itself.
        /// </summary>
        [TestCase("JOAT", "NAS", "Snooper 320X", "Scoper 280")]
        [TestCase("AR", null, "Scoper 280", null)]
        public void ABarredScannerOnTheListIsPassedOver(string primary, string secondary, string barred, string expected)
        {
            EmpireData empire = AnEmpire(Me, new TechLevel(3, 10, 3, 0, 0, 0), primary, secondary);
            empire.AvailableComponents.Add(allComponents.Fetch(barred));

            Component best = empire.BestPlanetaryScanner();

            Assert.AreEqual(expected, best == null ? null : best.Name);
        }

        /// <summary>
        /// Matthew's game: the homeworld's panel says "Scoper 220", but the game started it
        /// at 50 ly and only the name changed. After one turn it scans the full 220 ly, and
        /// sees a fleet 150 ly out. Scopers can't penetrate, so a planet as near stays
        /// unexplored.
        /// </summary>
        [Test]
        public void AStaleHomeworldScansAsFarAsItsScanner()
        {
            SimpleServerData server = new SimpleServerData();
            EmpireData empire = AnEmpire(Me, new TechLevel(0, 6, 0, 0, 0, 0), "JOAT", null);
            Star home = AStaleHomeworld(server, empire);
            AddStar(server, "Near", NearPlanetAt, gravity: 50);
            Fleet near = AnEnemyFleet(server, empire, 11, NearFleetAt);
            Fleet far = AnEnemyFleet(server, empire, 12, FarFleetAt);

            new OrdersTurnGenerator(server, () => { }).Generate();

            Assert.AreEqual("Scoper 220", home.ScannerType);
            Assert.AreEqual(220, home.ScanRange, "normal range");
            Assert.AreEqual(0, home.PenScanRange, "penetrating range");
            Assert.IsTrue(empire.FleetReports.ContainsKey(near.Key), "a fleet 150 ly out is in range");
            Assert.IsFalse(empire.FleetReports.ContainsKey(far.Key), "a fleet 250 ly out isn't");
            Assert.AreEqual(Global.Unset, empire.StarReports["Near"].Year, "a Scoper doesn't explore planets");
        }

        /// <summary>
        /// Once the race can build a Snooper the homeworld uses it, and its yellow circle
        /// explores the planets inside it.
        /// </summary>
        [Test]
        public void ASnooperExploresThePlanetsInsideItsPenetratingRange()
        {
            SimpleServerData server = new SimpleServerData();
            EmpireData empire = AnEmpire(Me, new TechLevel(3, 10, 3, 0, 0, 0), "JOAT", null);
            Star home = AStaleHomeworld(server, empire);
            Star near = AddStar(server, "Near", NearPlanetAt, gravity: 50);
            AddStar(server, "Far", FarPlanetAt, gravity: 50);

            new OrdersTurnGenerator(server, () => { }).Generate();

            Assert.AreEqual("Snooper 320X", home.ScannerType);
            Assert.AreEqual(320, home.ScanRange, "normal range");
            Assert.AreEqual(160, home.PenScanRange, "penetrating range");
            Assert.AreEqual(ThisYear + 1, empire.StarReports["Near"].Year, "a planet 150 ly out is explored");
            Assert.AreEqual(near.Gravity, empire.StarReports["Near"].Gravity, "its environment is known");
            Assert.AreEqual(Global.Unset, empire.StarReports["Far"].Year, "a planet 200 ly out isn't");
        }

        /// <summary>
        /// A colony has no planetary scanner until one is built there, so a better scanner
        /// doesn't give it one. Nor does the scanner name that research used to write on
        /// every planet: three AI colonies in Matthew's save say "Scoper 150" but scan 0 ly.
        /// </summary>
        [TestCase("None")]
        [TestCase("Scoper 150")]
        public void AColonyWithoutAScannerStaysWithout(string scannerType)
        {
            SimpleServerData server = new SimpleServerData();
            EmpireData empire = AnEmpire(Me, new TechLevel(3, 10, 3, 0, 0, 0), "JOAT", null);
            server.TurnYear = ThisYear;
            server.AllEmpires.Add(empire.Id, empire);
            Star colony = AddStar(server, "Colony", NearPlanetAt, gravity: 50);
            colony.Owner = Me;
            colony.ScannerType = scannerType;
            empire.OwnedStars.Add(colony);

            new OrdersTurnGenerator(server, () => { }).Generate();

            Assert.AreEqual("None", colony.ScannerType);
            Assert.IsFalse(colony.HasScanner);
            Assert.AreEqual(0, colony.ScanRange);
            Assert.AreEqual(0, colony.PenScanRange);
        }

        /// <summary>
        /// The penetrating range is saved with the planet, so the client can draw it.
        /// </summary>
        [Test]
        public void APlanetsPenetratingRangeIsSaved()
        {
            Star star = new Star();
            star.Name = "Home";
            star.FitScanner(allComponents.Fetch("Snooper 320X"));

            Star loaded = new Star(star.ToXml(new XmlDocument()));

            Assert.AreEqual("Snooper 320X", loaded.ScannerType);
            Assert.AreEqual(320, loaded.ScanRange);
            Assert.AreEqual(160, loaded.PenScanRange);
        }

        // ---------------------------------------------------------------------
        // No Advanced Scanners doubles normal scanner ranges, a planet's and a fleet's alike,
        // and leaves penetrating ranges as they are. FreeStars: the trait's SpaceScanFactor
        // (2.0) multiplies Fleet::GetScanSpace and Planet::GetScanSpace; GetScanPenetrating has
        // no factor. A planet and a fleet keep their scanners' own figures (ScanRange,
        // PenScanRange); EmpireData applies the owner's traits.

        /// <summary>
        /// A Super Stealth frigate with Chameleon Scanners, which penetrate: No Advanced
        /// Scanners doubles its normal range, but not its penetrating range.
        /// </summary>
        [TestCase(null, 1)]
        [TestCase("NAS", 2)]
        public void NasDoublesAFleetsNormalRangeOnly(string secondary, int factor)
        {
            EmpireData empire = AnEmpire(Me, new TechLevel(0, 6, 0, 0, 0, 0), "SS", secondary);
            Fleet scout = BuildShip(empire, DesignAFrigate(Me, DesignKey, "Chameleon", "Chameleon Scanner"));
            Assert.That(scout.ScanRange, Is.GreaterThan(0), "the frigate has a normal range");
            Assert.That(scout.PenScanRange, Is.GreaterThan(0), "and a penetrating range");

            Assert.AreEqual(scout.ScanRange * factor, empire.NormalScanRange(scout), "normal range");
            Assert.AreEqual(scout.PenScanRange, empire.PenetratingScanRange(scout), "penetrating range");
        }

        /// <summary>
        /// The ship designer's figures for a design: what a ship of it scans. No Advanced
        /// Scanners doubles the normal range, as Stars!'s designer shows for your own designs.
        /// </summary>
        [TestCase(null, 1)]
        [TestCase("NAS", 2)]
        public void ADesignScansAsItsShipsWill(string secondary, int factor)
        {
            EmpireData empire = AnEmpire(Me, new TechLevel(0, 6, 0, 0, 0, 0), "SS", secondary);
            ShipDesign design = DesignAFrigate(Me, DesignKey, "Chameleon", "Chameleon Scanner");
            Assert.That(design.ScanRangeNormal, Is.GreaterThan(0), "the design has a normal range");
            Assert.That(design.ScanRangePenetrating, Is.GreaterThan(0), "and a penetrating range");

            Assert.AreEqual(design.ScanRangeNormal * factor, empire.NormalScanRange(design), "normal range");
            Assert.AreEqual(design.ScanRangePenetrating, empire.PenetratingScanRange(design), "penetrating range");

            Fleet ship = BuildShip(empire, design);
            Assert.AreEqual(empire.NormalScanRange(ship), empire.NormalScanRange(design), "as the ship scans");
            Assert.AreEqual(empire.PenetratingScanRange(ship), empire.PenetratingScanRange(design));
        }

        /// <summary>
        /// A planet's planetary scanner: doubled for No Advanced Scanners (whose best at
        /// Electronics 10 is the Scoper 280), as the scanner says for anyone else.
        /// </summary>
        [TestCase("JOAT", null, "Snooper 320X", 320, 160)]
        [TestCase("JOAT", "NAS", "Scoper 280", 560, 0)]
        [TestCase("HE", "NAS", "Viewer 50", 100, 0)]
        public void APlanetScansAsItsOwnersTraitsSay(string primary, string secondary, string scanner, int normal, int penetrating)
        {
            EmpireData empire = AnEmpire(Me, new TechLevel(3, 10, 3, 0, 0, 0), primary, secondary);
            Star home = new Star();
            home.Name = "Home";
            home.Owner = Me;
            home.FitScanner(allComponents.Fetch(scanner));

            Assert.AreEqual(normal, empire.NormalScanRange(home), "normal range");
            Assert.AreEqual(penetrating, empire.PenetratingScanRange(home), "penetrating range");
        }

        /// <summary>
        /// A No Advanced Scanners scout sees an enemy fleet half as far again as its scanners
        /// reach; anyone else's doesn't.
        /// </summary>
        [TestCase(null, false)]
        [TestCase("NAS", true)]
        public void ANasScoutSeesTwiceAsFar(string secondary, bool seen)
        {
            SimpleServerData server = new SimpleServerData();
            server.TurnYear = ThisYear;
            EmpireData empire = AnEmpire(Me, new TechLevel(0, 6, 0, 0, 0, 0), "JOAT", secondary);
            server.AllEmpires.Add(empire.Id, empire);
            Fleet scout = BuildShip(empire, DesignAFrigate(Me, DesignKey, "Scanner", "Mole Scanner"));
            int range = scout.ScanRange;
            Assert.That(range, Is.GreaterThan(0), "the scout has a scanner");
            Fleet enemy = AnEnemyFleet(server, empire, 11, new NovaPoint(ScoutAt.X, ScoutAt.Y + (range * 3 / 2)));

            new OrdersTurnGenerator(server, () => { }).Generate();

            Assert.AreEqual(seen, empire.FleetReports.ContainsKey(enemy.Key), "an enemy 1.5 times the scanners' range out");
        }

        /// <summary>
        /// A No Advanced Scanners homeworld with a Scoper 220 scans 440 ly: it sees the fleet
        /// 250 ly out that a Scoper 220 alone doesn't (AStaleHomeworldScansAsFarAsItsScanner).
        /// It still explores no planets.
        /// </summary>
        [Test]
        public void ANasHomeworldScansTwiceAsFar()
        {
            SimpleServerData server = new SimpleServerData();
            EmpireData empire = AnEmpire(Me, new TechLevel(0, 6, 0, 0, 0, 0), "JOAT", "NAS");
            Star home = AStaleHomeworld(server, empire);
            AddStar(server, "Near", NearPlanetAt, gravity: 50);
            Fleet far = AnEnemyFleet(server, empire, 12, FarFleetAt);

            new OrdersTurnGenerator(server, () => { }).Generate();

            Assert.AreEqual("Scoper 220", home.ScannerType);
            Assert.AreEqual(220, home.ScanRange, "the scanner's own range is kept");
            Assert.AreEqual(440, empire.NormalScanRange(home), "and doubled");
            Assert.AreEqual(0, empire.PenetratingScanRange(home), "no penetrating range");
            Assert.IsTrue(empire.FleetReports.ContainsKey(far.Key), "a fleet 250 ly out is in range");
            Assert.AreEqual(Global.Unset, empire.StarReports["Near"].Year, "a Scoper doesn't explore planets");
        }

        // ---------------------------------------------------------------------
        // Alternate Reality can't build planetary scanners. A planet of theirs scans by its
        // starbase instead, as far as the square root of a tenth of its population, and an
        // Ultra Station or a Death Star penetrates half as far. FreeStars: the AR trait's
        // BuiltInScan (PopFactor 0.1, HullType Base, PenScanHullType SuperStation) in
        // RacialTrait::BuiltinScan, which Planet::GetScanSpace and GetScanPenetrating take
        // from the planet's starbase design and population. With No Advanced Scanners the
        // original game multiplies the normal range by 1412/1000, rounded down (FreeStars
        // doubles it, as for any planet), and leaves the starbase no penetrating range.

        /// <summary>
        /// What a planet's starbase scans, by race, hull and population.
        /// </summary>
        [TestCase("AR", null, "Space Station", 25000, 50, 0)]
        [TestCase("AR", null, "Space Station", 250000, 158, 0)]
        [TestCase("AR", null, "Orbital Fort", 1000000, 316, 0)]
        [TestCase("AR", null, "Ultra Station", 1000000, 316, 158)]
        [TestCase("AR", null, "Death Star", 640000, 252, 126)]
        [TestCase("AR", "NAS", "Death Star", 640000, 355, 0)]
        [TestCase("AR", "NAS", "Space Station", 250000, 223, 0)]
        [TestCase("AR", null, null, 1000000, 0, 0)]
        [TestCase("AR", null, "Space Station", 0, 0, 0)]
        [TestCase("JOAT", null, "Ultra Station", 1000000, 0, 0)]
        public void APlanetsStarbaseScansForAlternateRealityOnly(string primary, string secondary, string hull, int colonists, int normal, int penetrating)
        {
            EmpireData empire = AnEmpire(Me, new TechLevel(0), primary, secondary);
            Star home = new Star();
            home.Name = "Home";
            home.Owner = Me;
            home.Position = new NovaPoint(HomeAt);
            home.Colonists = colonists;
            if (hull != null)
            {
                home.Starbase = AStarbase(empire, hull, home);
            }

            Assert.AreEqual(normal, empire.NormalScanRange(home), "normal range");
            Assert.AreEqual(penetrating, empire.PenetratingScanRange(home), "penetrating range");
        }

        /// <summary>
        /// An Alternate Reality planet scans by its starbase alone: a planetary scanner left
        /// on it (an older save's) counts for nothing, even before the turn takes it away.
        /// </summary>
        [TestCase(null, 0)]
        [TestCase("Space Station", 316)]
        public void AnArPlanetIgnoresALeftoverPlanetaryScanner(string hull, int normal)
        {
            EmpireData empire = AnEmpire(Me, new TechLevel(0), "AR", null);
            Star home = new Star();
            home.Name = "Home";
            home.Owner = Me;
            home.Position = new NovaPoint(HomeAt);
            home.Colonists = 1000000;
            home.FitScanner(allComponents.Fetch("Snooper 320X"));
            Assert.AreEqual(320, home.ScanRange, "the planet holds the scanner's figures");
            if (hull != null)
            {
                home.Starbase = AStarbase(empire, hull, home);
            }

            Assert.AreEqual(normal, empire.NormalScanRange(home), "normal range");
            Assert.AreEqual(0, empire.PenetratingScanRange(home), "penetrating range");
        }

        /// <summary>
        /// An Alternate Reality planet of 250,000 (158 ly) with a starbase sees an enemy fleet
        /// 150 ly out, but not one 250 ly out. Without a starbase it sees neither.
        /// </summary>
        [TestCase(true)]
        [TestCase(false)]
        public void AnArPlanetSeesFleetsByItsStarbase(bool starbase)
        {
            SimpleServerData server = new SimpleServerData();
            server.TurnYear = ThisYear;
            EmpireData empire = AnEmpire(Me, new TechLevel(0), "AR", null);
            server.AllEmpires.Add(empire.Id, empire);
            Star home = AnOwnedPlanet(server, empire, 250000);
            if (starbase)
            {
                home.Starbase = AStarbase(empire, "Space Station", home);
            }

            Fleet near = AnEnemyFleet(server, empire, 11, NearFleetAt);
            Fleet far = AnEnemyFleet(server, empire, 12, FarFleetAt);

            new ScanStep().Process(server);

            Assert.AreEqual(starbase, empire.FleetReports.ContainsKey(near.Key), "a fleet 150 ly out");
            Assert.IsFalse(empire.FleetReports.ContainsKey(far.Key), "a fleet 250 ly out");
        }

        /// <summary>
        /// An Alternate Reality planet of 1,000,000 with an Ultra Station penetrates 158 ly: it
        /// explores a planet 150 ly out, but not one 200 ly out. A Space Station explores
        /// neither.
        /// </summary>
        [TestCase("Ultra Station", true)]
        [TestCase("Space Station", false)]
        public void AnArUltraStationExploresPlanets(string hull, bool explored)
        {
            SimpleServerData server = new SimpleServerData();
            server.TurnYear = ThisYear;
            EmpireData empire = AnEmpire(Me, new TechLevel(0), "AR", null);
            server.AllEmpires.Add(empire.Id, empire);
            Star home = AnOwnedPlanet(server, empire, 1000000);
            home.Starbase = AStarbase(empire, hull, home);
            AddStar(server, "Near", NearPlanetAt, gravity: 50);
            AddStar(server, "Far", FarPlanetAt, gravity: 50);

            new ScanStep().Process(server);

            Assert.AreEqual(explored ? ThisYear : Global.Unset, empire.StarReports["Near"].Year, "a planet 150 ly out");
            Assert.AreEqual(Global.Unset, empire.StarReports["Far"].Year, "a planet 200 ly out");
        }

        /// <summary>
        /// An Alternate Reality homeworld from a game started before planetary scanners were
        /// fixed: the game gave it the "Scoper 150" every homeworld had, at 50 ly. AR can't
        /// have a planetary scanner, so the turn takes it away and the planet scans by its
        /// starbase. With 400,000 colonists that's about 200 ly: it sees the fleet 150 ly out,
        /// which 50 ly didn't, but not the one 250 ly out.
        /// </summary>
        [Test]
        public void AnArHomeworldFromAnOlderSaveScansByItsStarbase()
        {
            SimpleServerData server = new SimpleServerData();
            EmpireData empire = AnEmpire(Me, new TechLevel(0), "AR", null);
            Star home = AStaleHomeworld(server, empire);
            home.ScannerType = "Scoper 150";
            home.ScanRange = 50;
            home.Colonists = 400000;
            home.Starbase = AStarbase(empire, "Space Station", home);
            ReadyForAPopulatedTurn(empire, home);
            Fleet near = AnEnemyFleet(server, empire, 11, NearFleetAt);
            Fleet far = AnEnemyFleet(server, empire, 12, FarFleetAt);

            new OrdersTurnGenerator(server, () => { }).Generate();

            Assert.AreEqual("None", home.ScannerType, "AR has no planetary scanner");
            Assert.IsFalse(home.HasScanner);
            Assert.AreEqual(0, home.ScanRange);
            Assert.AreEqual(0, home.PenScanRange);
            Assert.That(home.Colonists, Is.InRange(225000, 625000 - 1), "the test's population still puts one fleet in range and one out");
            Assert.AreEqual((int)Math.Sqrt(home.Colonists / 10), empire.NormalScanRange(home), "the starbase's range");
            Assert.AreEqual(0, empire.PenetratingScanRange(home), "a Space Station doesn't penetrate");
            Assert.IsTrue(empire.FleetReports.ContainsKey(near.Key), "a fleet 150 ly out is in range");
            Assert.IsFalse(empire.FleetReports.ContainsKey(far.Key), "a fleet 250 ly out isn't");
        }

        // ---------------------------------------------------------------------

        private static EmpireData AnEmpire(ushort id, TechLevel tech, string primary, string secondary)
        {
            EmpireData empire = new EmpireData();
            empire.Id = id;
            empire.TurnYear = ThisYear;
            empire.Race.Traits.SetPrimary(primary);
            if (secondary != null)
            {
                empire.Race.Traits.Add(secondary);
            }

            empire.ResearchLevels = tech;
            empire.AvailableComponents = new RaceComponents(empire.Race, tech);
            return empire;
        }

        /// <summary>
        /// A homeworld as Matthew's save has it: named for the Scoper 220 it was given at
        /// the start of the game, but still scanning only 50 ly. It has no colonists, so the
        /// turn does no research or production there.
        /// </summary>
        private static Star AStaleHomeworld(SimpleServerData server, EmpireData empire)
        {
            server.TurnYear = ThisYear;
            server.AllEmpires.Add(empire.Id, empire);

            Star home = AddStar(server, "Home", HomeAt, gravity: 50);
            home.Owner = empire.Id;
            home.ScannerType = "Scoper 220";
            home.ScanRange = 50;
            empire.OwnedStars.Add(home);
            return home;
        }

        /// <summary>
        /// A planet of the empire's at the homeworld's place, with the given population.
        /// </summary>
        private static Star AnOwnedPlanet(SimpleServerData server, EmpireData empire, int colonists)
        {
            Star home = AddStar(server, "Home", HomeAt, gravity: 50);
            home.Owner = empire.Id;
            home.Colonists = colonists;
            empire.OwnedStars.Add(home);
            return home;
        }

        /// <summary>
        /// A starbase of the given hull, with nothing fitted, orbiting the planet.
        /// </summary>
        private Fleet AStarbase(EmpireData empire, string hull, Star star)
        {
            Component blueprint = allComponents.Fetch(hull);
            Assert.IsNotNull(blueprint, "components.xml has the " + hull);

            ShipDesign design = new ShipDesign(empire.GetNextDesignKey());
            design.Name = hull;
            design.Type = ItemType.Starbase;
            design.Blueprint = blueprint;
            design.Icon = AllShipIcons.Data.GetIconBySource("Frigate0000.png");
            design.Update();
            empire.Designs.Add(design.Key, design);

            Fleet starbase = new Fleet(design, 1, star, empire.GetNextFleetKey());
            starbase.Name = star.Name + " Starbase";
            empire.AddOrUpdateFleet(starbase);
            return starbase;
        }

        /// <summary>
        /// What a whole turn needs of a populated planet and its owner: the planet update
        /// mines it, and mining divides by its mineral concentrations; and research with no
        /// research costs (a bare test race's) levels up for ever.
        /// </summary>
        private static void ReadyForAPopulatedTurn(EmpireData empire, Star star)
        {
            star.MineralConcentration.Ironium = 50;
            star.MineralConcentration.Boranium = 50;
            star.MineralConcentration.Germanium = 50;
            foreach (TechLevel.ResearchField field in Enum.GetValues(typeof(TechLevel.ResearchField)))
            {
                empire.Race.ResearchCosts[field] = 100;
            }
        }

        /// <summary>
        /// An enemy's unarmed frigate, waiting out in space.
        /// </summary>
        private Fleet AnEnemyFleet(SimpleServerData server, EmpireData mine, uint id, NovaPoint at)
        {
            EmpireData enemy;
            if (!server.AllEmpires.TryGetValue(Enemy, out enemy))
            {
                enemy = AnEmpire(Enemy, new TechLevel(0), "JOAT", null);
                server.AllEmpires.Add(enemy.Id, enemy);
                enemy.Designs.Add(EnemyDesignKey, DesignAFrigate(Enemy, EnemyDesignKey, "Raider", null));
                mine.EmpireReports.Add(enemy.Id, new EmpireIntel(enemy));
                enemy.EmpireReports.Add(mine.Id, new EmpireIntel(mine));
            }

            Fleet fleet = new Fleet("Raider #" + id, Enemy, id, new NovaPoint(at));
            fleet.Composition.Add(EnemyDesignKey, new ShipToken(enemy.Designs[EnemyDesignKey], 1));
            fleet.Waypoints.Add(new Waypoint { Position = new NovaPoint(at), Destination = "Space", Task = new NoTask() });
            enemy.AddOrUpdateFleet(fleet);
            return fleet;
        }

        /// <summary>
        /// The client's design, as the designer makes it from the real components: Matthew's
        /// "Scanner", a Frigate with Ferret Scanners in its scanner and general slots.
        /// </summary>
        private ShipDesign DesignAScout()
        {
            return DesignAFrigate(Me, DesignKey, "Scanner", "Ferret Scanner");
        }

        /// <summary>
        /// A Frigate with a fuel scoop, and the given scanner (if any) in its scanner and
        /// general slots.
        /// </summary>
        private ShipDesign DesignAFrigate(ushort owner, long key, string name, string scanner)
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
                        if (scanner != null)
                        {
                            Fit(module, scanner);
                        }

                        break;
                }
            }

            ShipDesign design = new ShipDesign(key);
            design.Name = name;
            design.Owner = owner;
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
