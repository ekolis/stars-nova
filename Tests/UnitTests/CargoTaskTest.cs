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
    using Nova.Common.Commands;
    using Nova.Common.Components;
    using Nova.Common.DataStructures;
    using Nova.Common.Waypoints;
    using Nova.Server;

    using NUnit.Framework;

    /// <summary>
    /// Load and Unload waypoint tasks move only what is there and what fits. Load used to move
    /// the whole order whatever the planet had or the hold could take, so an AI's load order
    /// (<c>DefaultFleetAI.Colonise</c>) could take a planet's stocks negative or overfill a
    /// hold, and Unload could put down more than the fleet carried.
    /// </summary>
    /// <remarks>
    /// Rules from FreeStars (Server/CargoHolder.cpp <c>TransferAmount</c> and
    /// <c>TransferCargo</c>, Fleet.cpp <c>ProcessTransport</c>, Planet.cpp <c>DeadCheck</c>):
    /// a transfer takes no more than the source has and no more than the hold has room for;
    /// minerals and colonists share one hold; colonists move in whole groups of 100 (1 kT);
    /// the cargo types are loaded colonists first, then ironium, boranium and germanium. There
    /// is no floor on what a planet keeps: every colonist may be taken (Stars! then abandons a
    /// planet left with fewer than 100).
    /// </remarks>
    [TestFixture]
    public class CargoTaskTest
    {
        private const ushort Me = 1;
        private static readonly NovaPoint Here = new NovaPoint(10, 10);

        private EmpireData empire;
        private Star mars;
        private Fleet ark;

        [SetUp]
        public void SetUp()
        {
            empire = new EmpireData();
            empire.Id = Me;

            mars = new Star();
            mars.Name = "Mars";
            mars.Position = new NovaPoint(Here);
            mars.Owner = Me;

            // One freighter with a 100 kT hold, orbiting Mars.
            ark = MakeFleet("Ark", 1, new ShipToken(MakeDesign(1, 100), 1));
            ark.InOrbit = mars;
        }

        [TestCase(ResourceType.Ironium)]
        [TestCase(ResourceType.Boranium)]
        [TestCase(ResourceType.Germanium)]
        public void ALoadTakesNoMoreOfAMineralThanThePlanetHas(ResourceType mineral)
        {
            SetOnPlanet(mineral, 30);
            CargoTask load = LoadOrder();
            load.Amount[mineral] = 50;

            Perform(load);

            Assert.AreEqual(30, ark.Cargo[mineral], "the fleet gets what was there");
            Assert.AreEqual(0, OnPlanet(mineral), "and the planet is left with none, not -20");
        }

        [Test]
        public void ALoadStopsWhenTheHoldIsFull()
        {
            ark.Cargo.Ironium = 20;
            mars.ResourcesOnHand.Germanium = 500;
            CargoTask load = LoadOrder(germanium: 200);

            Perform(load);

            Assert.AreEqual(80, ark.Cargo.Germanium, "room for 80 kT beside the 20 kT of ironium");
            Assert.AreEqual(100, ark.Cargo.Mass);
            Assert.AreEqual(420, mars.ResourcesOnHand.Germanium, "the rest stays on the planet");
        }

        /// <summary>
        /// Capacity is the whole fleet's: every ship of every design in it.
        /// </summary>
        [Test]
        public void TheHoldIsEveryShipInTheFleet()
        {
            Fleet convoy = MakeFleet(
                "Convoy",
                2,
                new ShipToken(MakeDesign(2, 100), 2),
                new ShipToken(MakeDesign(3, 50), 1));
            convoy.InOrbit = mars;
            Assert.AreEqual(250, convoy.TotalCargoCapacity);
            mars.ResourcesOnHand.Ironium = 1000;

            CargoTask load = LoadOrder(ironium: 400);
            Assert.IsTrue(load.IsValid(convoy, mars, empire, empire));
            load.Perform(convoy, mars, empire, empire);

            Assert.AreEqual(250, convoy.Cargo.Ironium);
            Assert.AreEqual(750, mars.ResourcesOnHand.Ironium);
        }

        /// <summary>
        /// Minerals and colonists share one hold, and colonists are loaded first (FreeStars works
        /// through the cargo types from population up).
        /// </summary>
        [Test]
        public void ColonistsAndMineralsShareTheHoldColonistsFirst()
        {
            mars.Colonists = 10000;
            mars.ResourcesOnHand.Germanium = 500;
            CargoTask load = LoadOrder(germanium: 60, colonistsKt: 60);

            Perform(load);

            Assert.AreEqual(60, ark.Cargo.ColonistsInKilotons);
            Assert.AreEqual(40, ark.Cargo.Germanium, "what room was left after the colonists");
            Assert.AreEqual(4000, mars.Colonists);
            Assert.AreEqual(460, mars.ResourcesOnHand.Germanium);
        }

        /// <summary>
        /// Colonists travel in whole kilotons of 100, so a part group stays behind.
        /// </summary>
        [Test]
        public void ALoadTakesOnlyWholeHundredsOfColonistsAndNoMoreThanThePlanetHas()
        {
            mars.Colonists = 5050;
            CargoTask load = LoadOrder(colonistsKt: 60);

            Perform(load);

            Assert.AreEqual(50, ark.Cargo.ColonistsInKilotons);
            Assert.AreEqual(50, mars.Colonists, "the part group of 50 stays, and it isn't -950");
        }

        /// <summary>
        /// Stars! lets a player take every colonist off a planet (and abandons it if fewer than
        /// 100 are left). Nothing keeps a minimum behind.
        /// </summary>
        [Test]
        public void ALoadMayTakeEveryColonist()
        {
            mars.Colonists = 3000;
            CargoTask load = LoadOrder(colonistsKt: 30);

            Perform(load);

            Assert.AreEqual(30, ark.Cargo.ColonistsInKilotons);
            Assert.AreEqual(0, mars.Colonists);
        }

        [Test]
        public void AnUnloadPutsDownNoMoreThanTheFleetCarries()
        {
            mars.Colonists = 5000;
            ark.Cargo.Ironium = 20;
            ark.Cargo.ColonistsInKilotons = 10;
            CargoTask unload = UnloadOrder(ironium: 50, germanium: 10, colonistsKt: 30);

            Perform(unload);

            Assert.AreEqual(20, mars.ResourcesOnHand.Ironium);
            Assert.AreEqual(0, mars.ResourcesOnHand.Germanium, "it carried no germanium");
            Assert.AreEqual(6000, mars.Colonists);
            Assert.AreEqual(0, ark.Cargo.Ironium, "not -30");
            Assert.AreEqual(0, ark.Cargo.Germanium, "not -10");
            Assert.AreEqual(0, ark.Cargo.ColonistsInKilotons, "not -20");
        }

        /// <summary>
        /// A hand-edited orders file could ask for a negative amount, which the old code moved
        /// the other way.
        /// </summary>
        [TestCase(CargoMode.Load)]
        [TestCase(CargoMode.Unload)]
        public void ANegativeAmountMovesNothing(CargoMode mode)
        {
            mars.ResourcesOnHand.Ironium = 100;
            ark.Cargo.Ironium = 20;
            CargoTask task = new CargoTask();
            task.Mode = mode;
            task.Amount.Ironium = -50;

            Perform(task);

            Assert.AreEqual(20, ark.Cargo.Ironium);
            Assert.AreEqual(100, mars.ResourcesOnHand.Ironium);
        }

        /// <summary>
        /// A planet the old code already took into the red gives nothing, and goes no lower.
        /// </summary>
        [Test]
        public void APlanetInTheRedGivesNothing()
        {
            mars.ResourcesOnHand.Germanium = -20;
            CargoTask load = LoadOrder(germanium: 10);

            Perform(load);

            Assert.AreEqual(0, ark.Cargo.Germanium);
            Assert.AreEqual(-20, mars.ResourcesOnHand.Germanium);
        }

        [Test]
        public void AFleetAlreadyOverItsCapacityLoadsNothing()
        {
            ark.Cargo.Ironium = 120;
            mars.ResourcesOnHand.Ironium = 50;
            CargoTask load = LoadOrder(ironium: 10);

            Perform(load);

            Assert.AreEqual(120, ark.Cargo.Ironium);
            Assert.AreEqual(50, mars.ResourcesOnHand.Ironium);
        }

        [Test]
        public void TheLoadMessageSaysWhatWasLoaded()
        {
            mars.Colonists = 10000;
            mars.ResourcesOnHand.Ironium = 100;
            mars.ResourcesOnHand.Germanium = 100;
            CargoTask load = LoadOrder(ironium: 30, germanium: 10, colonistsKt: 20);

            Perform(load);

            Message message = load.Messages.Single();
            Assert.AreEqual("Fleet Ark has loaded 30 kT of ironium, 10 kT of germanium and 2000 colonists from Mars.", message.Text);
            Assert.AreEqual((int)Me, message.Audience, "only the owner hears of it");
        }

        [Test]
        public void AShortLoadSaysWhatWasLoadedWhatWasOrderedAndWhy()
        {
            mars.ResourcesOnHand.Ironium = 30;
            CargoTask load = LoadOrder(ironium: 50);

            Perform(load);

            Assert.AreEqual(
                "Fleet Ark has loaded 30 kT of ironium from Mars (ordered: 50 kT of ironium; Mars had too little).",
                load.Messages.Single().Text);
        }

        [Test]
        public void ALoadCutShortByAFullHoldSaysSo()
        {
            mars.Colonists = 20000;
            mars.ResourcesOnHand.Boranium = 10;
            CargoTask load = LoadOrder(boranium: 20, colonistsKt: 95);

            Perform(load);

            Assert.AreEqual(
                "Fleet Ark has loaded 5 kT of boranium and 9500 colonists from Mars"
                + " (ordered: 20 kT of boranium and 9500 colonists; Mars had too little and the hold is full).",
                load.Messages.Single().Text);
        }

        [Test]
        public void ALoadOfNothingSaysSo()
        {
            CargoTask load = LoadOrder(ironium: 10);

            Perform(load);

            Assert.AreEqual(
                "Fleet Ark has loaded nothing from Mars (ordered: 10 kT of ironium; Mars had too little).",
                load.Messages.Single().Text);
        }

        [Test]
        public void AShortUnloadSaysWhatWasUnloaded()
        {
            ark.Cargo.Ironium = 20;
            CargoTask unload = UnloadOrder(ironium: 50);

            Perform(unload);

            Message message = unload.Messages.Single();
            Assert.AreEqual(
                "Fleet Ark has unloaded 20 kT of ironium at Mars (ordered: 50 kT of ironium; it carried no more).",
                message.Text);
            Assert.AreEqual((int)Me, message.Audience, "only the owner hears of it");
        }

        /// <summary>
        /// The Waypoint Task box's "Unload Cargo" sets no amounts: everything aboard goes.
        /// </summary>
        [Test]
        public void UnloadingEverythingSaysWhatWasUnloaded()
        {
            ark.Cargo.Ironium = 30;
            ark.Cargo.ColonistsInKilotons = 20;
            CargoTask unload = new CargoTask();

            Perform(unload);

            Assert.AreEqual(0, ark.Cargo.Mass);
            Assert.AreEqual(
                "Fleet Ark has unloaded 30 kT of ironium and 2000 colonists at Mars.",
                unload.Messages.Single().Text);
        }

        /// <summary>
        /// The live case: <c>DefaultFleetAI.Colonise</c> adds a load waypoint at the planet its
        /// colony ship orbits, and the server runs it during the turn.
        /// </summary>
        [Test]
        public void AnAiLoadOrderIsKeptToWhatIsThereAndWhatFitsWhenTheTurnRuns()
        {
            ServerData server = new SimpleServerData();
            server.AllEmpires.Add(empire.Id, empire);
            server.AllStars.Add(mars.Key, mars);
            empire.OwnedStars.Add(mars);

            mars.Colonists = 10000;
            mars.ResourcesOnHand.Germanium = 30;

            // The planet is ours and populated, so it gets its yearly update: mining divides by
            // the concentrations, and with no research costs (a bare test race's) research
            // would level up for ever.
            mars.ThisRace = empire.Race;
            mars.MineralConcentration.Ironium = 50;
            mars.MineralConcentration.Boranium = 50;
            mars.MineralConcentration.Germanium = 50;
            foreach (TechLevel.ResearchField field in Enum.GetValues(typeof(TechLevel.ResearchField)))
            {
                empire.Race.ResearchCosts[field] = 100;
            }
            empire.StarReports.Add(mars.Name, new StarIntel(mars, ScanLevel.None, 0));

            // As the AI gives it: 80 kT of colonists, and more germanium than Mars has or fits.
            CargoTask load = LoadOrder(germanium: 50, colonistsKt: 80);
            Waypoint waypoint = new Waypoint();
            waypoint.Task = load;
            waypoint.Position = new NovaPoint(Here);
            waypoint.WarpFactor = 6;
            waypoint.Destination = mars.Name;
            new WaypointCommand(CommandMode.Add, waypoint, ark.Key).ApplyToState(empire);

            new SimpleTurnGenerator(server).Generate();

            Assert.AreEqual(80, ark.Cargo.ColonistsInKilotons);
            Assert.AreEqual(20, ark.Cargo.Germanium, "the room left after the colonists");
            Assert.AreEqual(100, ark.Cargo.Mass, "not 130 in a 100 kT hold");
            Assert.GreaterOrEqual(mars.ResourcesOnHand.Germanium, 10, "10 kT left, plus whatever was mined; not -20");
        }

        private static CargoTask LoadOrder(int ironium = 0, int boranium = 0, int germanium = 0, int colonistsKt = 0)
        {
            return Order(CargoMode.Load, ironium, boranium, germanium, colonistsKt);
        }

        private static CargoTask UnloadOrder(int ironium = 0, int boranium = 0, int germanium = 0, int colonistsKt = 0)
        {
            return Order(CargoMode.Unload, ironium, boranium, germanium, colonistsKt);
        }

        private static CargoTask Order(CargoMode mode, int ironium, int boranium, int germanium, int colonistsKt)
        {
            CargoTask task = new CargoTask();
            task.Mode = mode;
            task.Amount.Ironium = ironium;
            task.Amount.Boranium = boranium;
            task.Amount.Germanium = germanium;
            task.Amount.ColonistsInKilotons = colonistsKt;
            return task;
        }

        private void Perform(CargoTask task)
        {
            Assert.IsTrue(task.IsValid(ark, mars, empire, empire));
            task.Perform(ark, mars, empire, empire);
        }

        private void SetOnPlanet(ResourceType mineral, int amount)
        {
            Resources stock = mars.ResourcesOnHand;
            switch (mineral)
            {
                case ResourceType.Ironium:
                    stock.Ironium = amount;
                    break;
                case ResourceType.Boranium:
                    stock.Boranium = amount;
                    break;
                case ResourceType.Germanium:
                    stock.Germanium = amount;
                    break;
            }
        }

        private int OnPlanet(ResourceType mineral)
        {
            Resources stock = mars.ResourcesOnHand;
            switch (mineral)
            {
                case ResourceType.Ironium:
                    return stock.Ironium;
                case ResourceType.Boranium:
                    return stock.Boranium;
                default:
                    return stock.Germanium;
            }
        }

        private Fleet MakeFleet(string name, uint id, params ShipToken[] tokens)
        {
            Fleet fleet = new Fleet(name, Me, id, new NovaPoint(Here));
            foreach (ShipToken token in tokens)
            {
                fleet.Composition.Add(token.Design.Key, token);
            }

            fleet.Waypoints.Add(new Waypoint { Position = new NovaPoint(Here), Destination = "Mars", Task = new NoTask() });
            empire.AddOrUpdateFleet(fleet);
            return fleet;
        }

        private static ShipDesign MakeDesign(long key, int cargo)
        {
            Hull hull = new Hull();
            hull.Modules = new List<HullModule>();
            hull.ArmorStrength = 20;
            hull.BaseCargo = cargo;
            hull.FuelCapacity = 200;

            ShipDesign design = new ShipDesign(key);
            design.Name = "Freighter " + key;
            design.Blueprint = new Component();
            design.Blueprint.Properties.Add("Hull", hull);
            design.Update();
            return design;
        }
    }
}
