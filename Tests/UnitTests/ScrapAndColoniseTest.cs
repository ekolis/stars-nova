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

    using Nova.Common;
    using Nova.Common.Components;
    using Nova.Common.DataStructures;
    using Nova.Common.Waypoints;
    using Nova.Server;
    using Nova.Server.TurnSteps;

    using NUnit.Framework;

    /// <summary>
    /// What a planet gets back when a fleet is scrapped or colonises it, as in Stars!
    /// (FreeStars Rules::ScrapRecover and ScrapResource): a share of the minerals that built
    /// every ship in the fleet, plus anything aboard, and resources only with Ultimate
    /// Recycling. Nova used to give back the full cost, resources included, of one ship per
    /// design, and colonising wiped the minerals already on the planet.
    /// </summary>
    [TestFixture]
    public class ScrapAndColoniseTest
    {
        private const ushort Me = 1;
        private const ushort Them = 2;

        // Each ship costs 30 ironium, 60 boranium, 90 germanium and 120 resources. The tests
        // use fleets of two, so a share of one ship's cost is a share of the wrong amount.
        private static readonly Resources ShipCost = new Resources(30, 60, 90, 120);

        private EmpireData me;
        private EmpireData them;

        [SetUp]
        public void SetUp()
        {
            me = new EmpireData();
            me.Id = Me;
            them = new EmpireData();
            them.Id = Them;
        }

        /// <summary>
        /// A fleet costs every ship in it, and a report of it weighs every ship.
        /// </summary>
        [Test]
        public void AFleetCostsAndWeighsEveryShipInIt()
        {
            Fleet fleet = MakeFleet(me, "Pair", 2, false);

            AssertResources(new Resources(60, 120, 180, 240), fleet.TotalCost, "two ships' cost");

            FleetIntel report = new FleetIntel(fleet, ScanLevel.Owned, 2100);
            Assert.AreEqual(2 * 50, report.Mass, "two ships' mass");
        }

        /// <summary>
        /// At a planet with a starbase, 80% of the minerals come back, on top of what's there,
        /// with anything aboard. The colonists land on my own planet. No resources.
        /// </summary>
        [Test]
        public void ScrappingAtAStarbaseGivesBackFourFifthsOfTheMinerals()
        {
            Star mars = MakeStar("Mars", Me, 1000);
            mars.Starbase = new Fleet("Mars Starbase", Me, 99, new NovaPoint(0, 0));

            Fleet fleet = MakeFleet(me, "Pair", 2, false);
            fleet.InOrbit = mars;
            fleet.Cargo.Ironium = 10;
            fleet.Cargo.ColonistsInKilotons = 5;

            Assert.IsTrue(new ScrapTask().Perform(fleet, mars, me, me));

            // 80% of 60/120/180, plus 10 ironium aboard, plus 100 of each already there.
            AssertResources(new Resources(100 + 48 + 10, 100 + 96, 100 + 144, 0), mars.ResourcesOnHand, "minerals on Mars");
            Assert.AreEqual(0, mars.ScrappedResources, "no resources without Ultimate Recycling");
            Assert.AreEqual(1000 + 500, mars.Colonists, "the colonists aboard land");
            Assert.AreEqual(0, fleet.Composition.Count, "the ships are gone");
        }

        /// <summary>
        /// At a planet without a starbase, a third of the minerals come back. Colonists don't
        /// land on someone else's planet.
        /// </summary>
        [Test]
        public void ScrappingWithoutAStarbaseGivesBackAThird()
        {
            Star mars = MakeStar("Mars", Them, 1000);

            Fleet fleet = MakeFleet(me, "Pair", 2, false);
            fleet.InOrbit = mars;
            fleet.Cargo.ColonistsInKilotons = 5;

            Assert.IsTrue(new ScrapTask().Perform(fleet, mars, me, them));

            AssertResources(new Resources(100 + 20, 100 + 40, 100 + 60, 0), mars.ResourcesOnHand, "a third of 60/120/180");
            Assert.AreEqual(0, mars.ScrappedResources);
            Assert.AreEqual(1000, mars.Colonists, "my colonists don't land on their planet");
        }

        /// <summary>
        /// Ultimate Recycling, the planet owner's trait, brings back 90% of the minerals and
        /// 70% of the resources with a starbase, 45% and 35% without.
        /// </summary>
        [TestCase(true, 54, 108, 162, 168)]
        [TestCase(false, 27, 54, 81, 84)]
        public void UltimateRecyclingBringsBackMoreAndResourcesToo(bool starbase, int ironium, int boranium, int germanium, int resources)
        {
            me.Race.Traits.Add("UR");
            Star mars = MakeStar("Mars", Me, 1000);
            if (starbase)
            {
                mars.Starbase = new Fleet("Mars Starbase", Me, 99, new NovaPoint(0, 0));
            }

            Fleet fleet = MakeFleet(me, "Pair", 2, false);
            fleet.InOrbit = mars;

            Assert.IsTrue(new ScrapTask().Perform(fleet, mars, me, me));

            AssertResources(new Resources(100 + ironium, 100 + boranium, 100 + germanium, 0), mars.ResourcesOnHand, "minerals on Mars");
            Assert.AreEqual(resources, mars.ScrappedResources, "resources for this year's production");
        }

        /// <summary>
        /// Ultimate Recycling is the planet owner's trait: scrapping my UR fleet at their
        /// planet gets the ordinary share.
        /// </summary>
        [Test]
        public void UltimateRecyclingIsThePlanetOwnersTrait()
        {
            me.Race.Traits.Add("UR");
            Star mars = MakeStar("Mars", Them, 1000);

            Fleet fleet = MakeFleet(me, "Pair", 2, false);
            fleet.InOrbit = mars;

            Assert.IsTrue(new ScrapTask().Perform(fleet, mars, me, them));

            AssertResources(new Resources(100 + 20, 100 + 40, 100 + 60, 0), mars.ResourcesOnHand, "a third, not 45%");
            Assert.AreEqual(0, mars.ScrappedResources);
        }

        /// <summary>
        /// The turn's scrap step finds the planet's owner, so their Ultimate Recycling counts,
        /// and the fleet's owner hears what was recovered.
        /// </summary>
        [Test]
        public void TheScrapStepUsesThePlanetOwnersRecycling()
        {
            them.Race.Traits.Add("UR");
            ServerData server = new SimpleServerData();
            server.AllEmpires.Add(me.Id, me);
            server.AllEmpires.Add(them.Id, them);

            Star mars = MakeStar("Mars", Them, 1000);
            server.AllStars.Add(mars.Key, mars);

            Fleet fleet = MakeFleet(me, "Pair", 2, false);
            fleet.Waypoints[0] = new Waypoint { Position = new NovaPoint(mars.Position), Destination = "Mars", Task = new ScrapTask() };

            new ScrapFleetStep().Process(server);

            AssertResources(new Resources(100 + 27, 100 + 54, 100 + 81, 0), mars.ResourcesOnHand, "their 45%, no starbase");
            Assert.AreEqual(84, mars.ScrappedResources, "their 35% of the resources");
            Assert.IsFalse(me.OwnedFleets.ContainsKey(fleet.Key), "the fleet is gone");
            Assert.IsTrue(server.AllMessages.Any(m => m.Audience == Me && m.Text.Contains("scrapped at Mars")), "I hear about it");
        }

        /// <summary>
        /// Resources recycled this year go into this year's production: here, with nothing to
        /// build, into research. (They used to be added to resources on hand, which the planet
        /// update overwrites, so they were lost.)
        /// </summary>
        [Test]
        public void RecycledResourcesGoIntoThisYearsProduction()
        {
            Assert.AreEqual(168, ResearchAfterAYear(168) - ResearchAfterAYear(0));
        }

        /// <summary>
        /// Colonising breaks up the colony ships: 75% of the minerals that built every one of
        /// them land, with the minerals aboard, on top of what's already on the planet. No
        /// resources.
        /// </summary>
        [Test]
        public void ColonisingLeavesThreeQuartersOfEveryShipsMinerals()
        {
            Star mars = MakeStar("Mars", Global.Nobody, 0);
            me.StarReports.Add(mars.Name, new StarIntel(mars, ScanLevel.None, 0));

            Fleet fleet = MakeFleet(me, "Mayflowers", 2, true);
            fleet.InOrbit = mars;
            fleet.Cargo.Ironium = 10;
            fleet.Cargo.ColonistsInKilotons = 25;

            ColoniseTask colonise = new ColoniseTask();
            Assert.IsTrue(colonise.IsValid(fleet, mars, me, null));
            Assert.IsTrue(colonise.Perform(fleet, mars, me, null));

            // 75% of 60/120/180, the 10 ironium aboard, and the 100 of each already there.
            AssertResources(new Resources(100 + 45 + 10, 100 + 90, 100 + 135, 0), mars.ResourcesOnHand, "minerals on Mars");
            Assert.AreEqual(2500, mars.Colonists);
            Assert.AreEqual((int)Me, (int)mars.Owner);
        }

        /// <summary>
        /// The research one of my planets puts in over a year, with this many resources
        /// recycled there.
        /// </summary>
        private int ResearchAfterAYear(int recycled)
        {
            me = new EmpireData();
            me.Id = Me;

            // Make research too dear to finish a level, so none of it is spent.
            foreach (TechLevel.ResearchField field in Enum.GetValues(typeof(TechLevel.ResearchField)))
            {
                me.Race.ResearchCosts[field] = 100000;
            }

            ServerData server = new SimpleServerData();
            server.AllEmpires.Add(me.Id, me);

            Star mars = MakeStar("Mars", Me, 10000);
            mars.MineralConcentration.Ironium = 50;
            mars.MineralConcentration.Boranium = 50;
            mars.MineralConcentration.Germanium = 50;
            mars.ScrappedResources = recycled;
            server.AllStars.Add(mars.Key, mars);

            new StarUpdateStep().Process(server);

            Assert.AreEqual(0, mars.ScrappedResources, "spent this year, not again next year");

            int research = 0;
            foreach (TechLevel.ResearchField field in Enum.GetValues(typeof(TechLevel.ResearchField)))
            {
                research += me.ResearchResources[field];
            }

            return research;
        }

        private static Fleet MakeFleet(EmpireData owner, string name, int ships, bool colonyModule)
        {
            ShipDesign design = MakeDesign(colonyModule);
            Fleet fleet = new Fleet(name, owner.Id, 1, new NovaPoint(0, 0));
            fleet.Composition.Add(design.Key, new ShipToken(design, ships));
            fleet.Waypoints.Add(new Waypoint { Position = new NovaPoint(0, 0), Destination = "Mars", Task = new NoTask() });
            owner.AddOrUpdateFleet(fleet);
            return fleet;
        }

        private static Star MakeStar(string name, ushort owner, int colonists)
        {
            Star star = new Star();
            star.Name = name;
            star.Position = new NovaPoint(0, 0);
            star.Owner = owner;
            star.Colonists = colonists;
            star.ResourcesOnHand = new Resources(100, 100, 100, 0);
            return star;
        }

        /// <summary>
        /// A 50 kT ship costing ShipCost, with a colonisation module if asked.
        /// </summary>
        private static ShipDesign MakeDesign(bool colonyModule)
        {
            Hull hull = new Hull();
            hull.Modules = new List<HullModule>();
            hull.ArmorStrength = 20;
            hull.BaseCargo = 100;
            hull.FuelCapacity = 200;

            if (colonyModule)
            {
                Component pod = new Component();
                pod.Properties.Add("Colonizer", new Colonizer());
                hull.Modules.Add(new HullModule { AllocatedComponent = pod, ComponentCount = 1 });
            }

            ShipDesign design = new ShipDesign(colonyModule ? 2 : 1);
            design.Name = colonyModule ? "Colony Ship" : "Freighter";
            design.Blueprint = new Component();
            design.Blueprint.Mass = 50;
            design.Blueprint.Cost = new Resources(ShipCost.Ironium, ShipCost.Boranium, ShipCost.Germanium, ShipCost.Energy);
            design.Blueprint.Properties.Add("Hull", hull);
            design.Update();
            return design;
        }

        private static void AssertResources(Resources expected, Resources actual, string what)
        {
            Assert.AreEqual(expected.Ironium, actual.Ironium, what + ": ironium");
            Assert.AreEqual(expected.Boranium, actual.Boranium, what + ": boranium");
            Assert.AreEqual(expected.Germanium, actual.Germanium, what + ": germanium");
            Assert.AreEqual(expected.Energy, actual.Energy, what + ": resources");
        }
    }
}
