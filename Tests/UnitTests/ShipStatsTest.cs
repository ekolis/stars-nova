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

    using Nova.Common;
    using Nova.Common.Commands;
    using Nova.Common.Components;
    using Nova.Common.DataStructures;
    using Nova.Common.Waypoints;
    using Nova.Server;

    using NUnit.Framework;

    /// <summary>
    /// A ship's and a fleet's figures: fuel held, fuel made, fuel burnt and ships counted.
    /// </summary>
    /// <remarks>
    /// Rules checked against the original game's behaviour (the fuel transports' hull figures
    /// and the yearly fuel made by fuel transports and anti-matter generators) and FreeStars
    /// (vkholodkov/freestars, GPL v2: rules/MyModRules.xml for the hulls, Fleet::GetFuelUsage
    /// for burning fuel for every ship in a fleet).
    /// </remarks>
    [TestFixture]
    public class ShipStatsTest
    {
        private const ushort Me = 1;
        private static readonly NovaPoint Here = new NovaPoint(100, 100);

        private AllComponents allComponents;
        private EmpireData empire;
        private ServerData server;

        [SetUp]
        public void SetUp()
        {
            allComponents = new AllComponents();
            empire = new EmpireData();
            empire.Id = Me;
            server = new SimpleServerData();
            server.AllEmpires.Add(empire.Id, empire);
        }

        // ---------------------------------------------------------------------
        // The fuel transports' own figures
        // ---------------------------------------------------------------------

        /// <summary>
        /// The Super-Fuel Xport (Nova calls it the Super-Fuel Transport): 111 kT, 12 armor,
        /// 2250 mg of fuel, 20 ironium, 8 germanium and 70 resources, and it makes 200 mg of
        /// fuel a year. Nova held 0 mg in it: the hull's "makes fuel" property took the place
        /// of its fuel tank, and was then counted twice (400 mg a year).
        /// </summary>
        [Test]
        public void TheSuperFuelXportHoldsItsFuel()
        {
            ShipDesign design = BareHull("Super-Fuel Transport", 1);

            Assert.AreEqual(2250, design.FuelCapacity, "fuel held");
            Assert.AreEqual(200, SummaryFuel(design).Generation, "fuel made a year");
            Assert.AreEqual(111, design.Mass);
            Assert.AreEqual(12, design.Armor);
            AssertCost(new Resources(20, 0, 8, 70), design.Cost);
        }

        /// <summary>
        /// The Inner Strength Fuel Transport: 12 kT, 5 armor, 750 mg, 200 mg a year.
        /// </summary>
        [Test]
        public void TheFuelTransportHoldsItsFuel()
        {
            ShipDesign design = BareHull("Fuel Transport", 1);

            Assert.AreEqual(750, design.FuelCapacity, "fuel held");
            Assert.AreEqual(200, SummaryFuel(design).Generation, "fuel made a year");
            Assert.AreEqual(12, design.Mass);
            Assert.AreEqual(5, design.Armor);
            AssertCost(new Resources(10, 0, 5, 50), design.Cost);
        }

        /// <summary>
        /// The fuel transports' slots: one engine and one shield, or two engines, two shields
        /// and a scanner.
        /// </summary>
        [Test]
        public void TheFuelTransportsHaveTheirSlots()
        {
            Assert.AreEqual(new[] { "Engine 1", "Shield 1" }, Slots("Fuel Transport"));
            Assert.AreEqual(new[] { "Engine 2", "Shield 2", "Scanner 1" }, Slots("Super-Fuel Transport"));
        }

        /// <summary>
        /// A property on the hull itself counts once. ShipDesign.Update copied the hull's
        /// properties into the design's totals and then added them again.
        /// </summary>
        [Test]
        public void AHullsOwnPropertyCountsOnce()
        {
            Hull hull = new Hull();
            hull.Modules = new List<HullModule>();
            hull.FuelCapacity = 100;
            ShipDesign design = new ShipDesign(1);
            design.Blueprint = new Component();
            design.Blueprint.Properties.Add("Hull", hull);
            design.Blueprint.Properties.Add("Shield", new IntegerProperty(40));

            design.Update();
            design.Update();

            Assert.AreEqual(40, design.Shield);
            Assert.AreEqual(100, design.FuelCapacity);
        }

        // ---------------------------------------------------------------------
        // Making fuel
        // ---------------------------------------------------------------------

        /// <summary>
        /// Each fuel transport in a fleet adds 200 mg a year to the fleet's fuel.
        /// </summary>
        [Test]
        public void AFleetMakesFuelForEveryTransport()
        {
            Fleet fleet = MakeFleet(1, BareHull("Super-Fuel Transport", 1), 3, Here);
            fleet.FuelAvailable = 0;

            Assert.AreEqual(600, fleet.FuelGeneration);
            fleet.GenerateFuel();

            Assert.AreEqual(600, fleet.FuelAvailable, 1e-9);
        }

        [Test]
        public void MadeFuelStopsWhenTheTanksAreFull()
        {
            Fleet fleet = MakeFleet(1, BareHull("Fuel Transport", 1), 1, Here);
            fleet.FuelAvailable = 700;

            fleet.GenerateFuel();

            Assert.AreEqual(750, fleet.FuelAvailable, 1e-9);
        }

        /// <summary>
        /// An anti-matter generator holds 200 mg and makes 50 mg a year, each one.
        /// </summary>
        [Test]
        public void AnAntiMatterGeneratorMakesFiftyAYear()
        {
            ShipDesign design = WithGenerators(2);
            Fleet fleet = MakeFleet(1, design, 1, Here);
            fleet.FuelAvailable = 0;

            Assert.AreEqual(100 + (2 * 200), design.FuelCapacity, "the hull's 100 mg and 200 mg a generator");
            Assert.AreEqual(100, fleet.FuelGeneration);
            fleet.GenerateFuel();

            Assert.AreEqual(100, fleet.FuelAvailable, 1e-9);
        }

        [Test]
        public void OtherShipsMakeNoFuel()
        {
            Fleet fleet = MakeFleet(1, ScoutWithEngine(1), 2, Here);
            fleet.FuelAvailable = 10;

            Assert.AreEqual(0, fleet.FuelGeneration);
            fleet.GenerateFuel();

            Assert.AreEqual(10, fleet.FuelAvailable, 1e-9);
        }

        /// <summary>
        /// The whole way: two Fuel Transports parked in deep space with empty tanks have
        /// 400 mg after a year and 800 mg after two. Nothing made fuel before.
        /// </summary>
        [Test]
        public void FuelTransportsInDeepSpaceFillUpYearByYear()
        {
            AddStar("Far Away", new NovaPoint(900, 900));
            Fleet fleet = MakeFleet(1, BareHull("Fuel Transport", 1), 2, Here);
            fleet.FuelAvailable = 0;

            new SimpleTurnGenerator(server).Generate();
            Assert.AreEqual(400, fleet.FuelAvailable, 1e-9, "after a year");

            new SimpleTurnGenerator(server).Generate();
            Assert.AreEqual(800, fleet.FuelAvailable, 1e-9, "after two years");
        }

        // ---------------------------------------------------------------------
        // Refuelling another fleet
        // ---------------------------------------------------------------------

        /// <summary>
        /// What a fuel transport is for: in the ship-to-ship cargo dialog, its fuel goes into
        /// another fleet in the same place. With 0 mg aboard it had none to give.
        /// </summary>
        [Test]
        public void ASuperFuelXportRefuelsAnotherFleet()
        {
            Fleet tanker = MakeFleet(1, BareHull("Super-Fuel Transport", 1), 1, Here);
            tanker.FuelAvailable = tanker.TotalFuelCapacity;
            Fleet scout = MakeFleet(2, ScoutWithEngine(2), 1, Here);
            scout.FuelAvailable = 0;

            CargoTransferCommand order = CargoTransferCommand.OrderBetweenFleets(new Stack<ICommand>(), empire, scout, tanker, new Cargo(), 50);

            Assert.IsNotNull(order, "an order is given");
            Assert.AreEqual(50, scout.FuelAvailable, 1e-9, "the scout's tank is full");
            Assert.AreEqual(2200, tanker.FuelAvailable, 1e-9, "the tanker gave 50 mg");
        }

        // ---------------------------------------------------------------------
        // Burning fuel
        // ---------------------------------------------------------------------

        /// <summary>
        /// A fleet burns fuel for every ship in it. Nova burnt one ship's worth for each design,
        /// so three scouts flew on one scout's fuel (and the fleet panel's leg and route fuel
        /// showed a third of the real figure).
        /// </summary>
        [Test]
        public void AFleetBurnsFuelForEveryShip()
        {
            ShipDesign scout = ScoutWithEngine(1);
            Fleet one = MakeFleet(1, scout, 1, Here);
            Fleet three = MakeFleet(2, scout, 3, Here);

            double single = one.FuelConsumption(7, empire.Race);
            Assert.Greater(single, 0, "a Quick Jump 5 burns fuel at warp 7");
            Assert.AreEqual(3 * single, three.FuelConsumption(7, empire.Race), 1e-9);
        }

        /// <summary>
        /// The cargo's weight counts for every ship too: two half-full freighters burn twice
        /// what one half-full freighter does.
        /// </summary>
        [Test]
        public void CargoWeighsOnEveryShip()
        {
            ShipDesign freighter = FreighterWithEngine(1);
            Assert.AreEqual(210, freighter.CargoCapacity, "a Medium Freighter");

            Fleet one = MakeFleet(1, freighter, 1, Here);
            one.Cargo.Ironium = 105;
            Fleet two = MakeFleet(2, freighter, 2, Here);
            two.Cargo.Ironium = 210;

            double single = one.FuelConsumption(7, empire.Race);
            Assert.AreEqual(2 * single, two.FuelConsumption(7, empire.Race), 1e-9);
        }

        /// <summary>
        /// And the fleet really burns it when it moves: a year at warp 7 costs three scouts
        /// three times what it costs one.
        /// </summary>
        [Test]
        public void MovingBurnsFuelForEveryShip()
        {
            ShipDesign scout = ScoutWithEngine(1);
            Fleet one = Heading(MakeFleet(1, scout, 1, Here), 7);
            Fleet three = Heading(MakeFleet(2, scout, 3, Here), 7);
            one.FuelAvailable = 10000;
            three.FuelAvailable = 10000;

            double year = 1.0;
            one.Move(ref year, empire.Race);
            year = 1.0;
            three.Move(ref year, empire.Race);

            // A Scout with a Quick Jump 5 weighs 12 kT and burns 14.7 mg a year at warp 7.
            double singleRate = one.FuelConsumption(7, empire.Race);
            Assert.Greater(10000 - one.FuelAvailable, 0, "one scout burnt fuel");
            Assert.AreEqual(3 * singleRate, 10000 - three.FuelAvailable, 1.0, "three ships' fuel, give or take the rounding to whole mg");
        }

        // ---------------------------------------------------------------------
        // Counting ships
        // ---------------------------------------------------------------------

        /// <summary>
        /// The Fleet Report's "Ships" column counted designs, so five ships of two designs
        /// showed 2.
        /// </summary>
        [Test]
        public void TheShipCountCountsEveryShip()
        {
            Fleet fleet = MakeFleet(1, ScoutWithEngine(1), 3, Here);
            ShipDesign transport = BareHull("Fuel Transport", 2);
            fleet.Composition.Add(transport.Key, new ShipToken(transport, 2));

            Assert.AreEqual(5, fleet.ShipCount);
        }

        // ---------------------------------------------------------------------
        // Helpers
        // ---------------------------------------------------------------------

        private ShipDesign BareHull(string hullName, long key)
        {
            Component hull = allComponents.Fetch(hullName);
            Assert.IsNotNull(hull, "components.xml has the " + hullName);

            ShipDesign design = new ShipDesign(key);
            design.Name = hullName;
            design.Blueprint = hull;
            design.Update();
            return design;
        }

        /// <summary>
        /// A Scout with a Quick Jump 5 (free up to warp 1, burning fuel above).
        /// </summary>
        private ShipDesign ScoutWithEngine(long key)
        {
            return Fitted("Scout", key, "Quick Jump 5");
        }

        /// <summary>
        /// A Medium Freighter (210 kT of cargo) with a Quick Jump 5.
        /// </summary>
        private ShipDesign FreighterWithEngine(long key)
        {
            return Fitted("Medium Freighter", key, "Quick Jump 5");
        }

        private ShipDesign Fitted(string hullName, long key, string engineName)
        {
            Component hull = allComponents.Fetch(hullName);
            Assert.IsNotNull(hull, "components.xml has the " + hullName);
            foreach (HullModule module in ((Hull)hull.Properties["Hull"]).Modules)
            {
                if (module.ComponentType == "Engine")
                {
                    module.AllocatedComponent = allComponents.Fetch(engineName);
                    Assert.IsNotNull(module.AllocatedComponent, "components.xml has the " + engineName);
                    module.ComponentCount = 1;
                }
            }

            ShipDesign design = new ShipDesign(key);
            design.Name = hullName;
            design.Blueprint = hull;
            design.Update();
            return design;
        }

        /// <summary>
        /// A test hull holding 100 mg, with an electrical slot of anti-matter generators.
        /// </summary>
        private ShipDesign WithGenerators(int generators)
        {
            Component generator = allComponents.Fetch("Anti-matter Generator");
            Assert.IsNotNull(generator, "components.xml has the Anti-matter Generator");

            Hull hull = new Hull();
            hull.Modules = new List<HullModule>();
            hull.FuelCapacity = 100;
            hull.Modules.Add(new HullModule { AllocatedComponent = generator, ComponentCount = generators, ComponentMaximum = 3, ComponentType = "Electrical" });

            ShipDesign design = new ShipDesign(5);
            design.Name = "Generator Test";
            design.Blueprint = new Component();
            design.Blueprint.Properties.Add("Hull", hull);
            design.Update();
            return design;
        }

        private Fleet MakeFleet(uint id, ShipDesign design, int ships, NovaPoint at)
        {
            Fleet fleet = new Fleet("Fleet " + id, Me, id, new NovaPoint(at));
            fleet.Composition.Add(design.Key, new ShipToken(design, ships));
            fleet.Waypoints.Add(new Waypoint { Position = new NovaPoint(at), Destination = "Here", Task = new NoTask() });
            empire.AddOrUpdateFleet(fleet);
            return fleet;
        }

        /// <summary>
        /// Send a fleet far east at the given warp.
        /// </summary>
        private static Fleet Heading(Fleet fleet, int warp)
        {
            fleet.Waypoints[0] = new Waypoint { Position = new NovaPoint(fleet.Position.X + 500, fleet.Position.Y), Destination = "Far East", WarpFactor = warp, Task = new NoTask() };
            return fleet;
        }

        private void AddStar(string name, NovaPoint at)
        {
            Star star = new Star();
            star.Name = name;
            star.Position = new NovaPoint(at);
            server.AllStars.Add(star.Key, star);
        }

        private static Fuel SummaryFuel(ShipDesign design)
        {
            Assert.IsTrue(design.Summary.Properties.ContainsKey("Fuel"), "the design has a fuel total");
            return (Fuel)design.Summary.Properties["Fuel"];
        }

        private string[] Slots(string hullName)
        {
            List<string> slots = new List<string>();
            foreach (HullModule module in ((Hull)allComponents.Fetch(hullName).Properties["Hull"]).Modules)
            {
                slots.Add(module.ComponentType + " " + module.ComponentMaximum);
            }

            return slots.ToArray();
        }

        private static void AssertCost(Resources expected, Resources actual)
        {
            Assert.AreEqual(expected.Ironium, actual.Ironium, "ironium");
            Assert.AreEqual(expected.Boranium, actual.Boranium, "boranium");
            Assert.AreEqual(expected.Germanium, actual.Germanium, "germanium");
            Assert.AreEqual(expected.Energy, actual.Energy, "resources");
        }
    }
}
