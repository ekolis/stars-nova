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
    using System.Linq;

    using Nova.Common;
    using Nova.Common.Components;
    using Nova.Common.DataStructures;
    using Nova.Common.Waypoints;
    using Nova.Server;
    using Nova.Server.TurnSteps;

    using NUnit.Framework;

    /// <summary>
    /// Inner Strength colonists breed in their fleets' holds: half the race's growth rate, in
    /// whole kilotons, capped by the hold, the rest beamed down to the owner's planet if the
    /// fleet orbits one. Nova's trait description promised this, but nothing did it.
    /// </summary>
    [TestFixture]
    public class FreighterGrowthTest
    {
        private const ushort Me = 1;
        private const ushort Them = 2;
        private static readonly NovaPoint Home = new NovaPoint(10, 10);

        private ShipDesign freighter;
        private EmpireData empire;
        private ServerData server;
        private Star homeWorld;
        private Fleet fleet;

        [SetUp]
        public void SetUp()
        {
            freighter = MakeDesign(1);

            empire = new EmpireData();
            empire.Id = Me;
            empire.Race.Traits.SetPrimary("IS");
            empire.Race.GrowthRate = 20;

            server = new SimpleServerData();
            server.AllEmpires.Add(empire.Id, empire);

            homeWorld = new Star();
            homeWorld.Name = "Home";
            homeWorld.Position = new NovaPoint(Home);
            homeWorld.Owner = Me;
            homeWorld.Colonists = 10000;
            server.AllStars.Add(homeWorld.Key, homeWorld);

            // One freighter with a 100 kT hold, orbiting Home.
            fleet = new Fleet("Ark", Me, 1, new NovaPoint(Home));
            fleet.Composition.Add(freighter.Key, new ShipToken(freighter, 1));
            fleet.Waypoints.Add(new Waypoint { Position = new NovaPoint(Home), Destination = "Home", Task = new NoTask() });
            fleet.InOrbit = homeWorld;
            empire.AddOrUpdateFleet(fleet);
        }

        [Test]
        public void ColonistsGrowAtHalfTheRaceGrowthRate()
        {
            fleet.Cargo.ColonistsInKilotons = 50;

            new FreighterGrowthStep().Process(server);

            // 5,000 colonists at half of 20% = 500 more.
            Assert.AreEqual(55, fleet.Cargo.ColonistsInKilotons);
            Assert.AreEqual(10000, homeWorld.Colonists, "nothing to beam down");
            Message message = server.AllMessages.Single();
            Assert.AreEqual((int)Me, message.Audience);
            Assert.AreEqual(FreighterGrowthStep.MessageType, message.Type);
            Assert.AreEqual("Your colonists aboard Ark have grown by 500.", message.Text);
        }

        /// <summary>
        /// The hold carries colonists in kilotons of 100, so growth is whole kilotons, rounded
        /// down. At 10% a load of under 10 kT never grows.
        /// </summary>
        [TestCase(13, 14)]
        [TestCase(10, 11)]
        [TestCase(9, 9)]
        [TestCase(0, 0)]
        public void GrowthIsWholeKilotonsRoundedDown(int before, int after)
        {
            fleet.Cargo.ColonistsInKilotons = before;

            new FreighterGrowthStep().Process(server);

            Assert.AreEqual(after, fleet.Cargo.ColonistsInKilotons);
            Assert.AreEqual(before == after ? 0 : 1, server.AllMessages.Count, "a message only when they grew");
        }

        [Test]
        public void OnlyInnerStrengthColonistsBreedInTransit()
        {
            empire.Race.Traits.SetPrimary("JOAT");
            fleet.Cargo.ColonistsInKilotons = 50;

            new FreighterGrowthStep().Process(server);

            Assert.AreEqual(50, fleet.Cargo.ColonistsInKilotons);
            Assert.AreEqual(0, server.AllMessages.Count);
        }

        /// <summary>
        /// FreeStars (the C++ clone) gets this case wrong: it keeps the overflow's size in the
        /// hold and beams down the free space's, overfilling the fleet.
        /// </summary>
        [Test]
        public void WhatTheHoldCannotTakeBeamsDownToYourPlanet()
        {
            fleet.Cargo.ColonistsInKilotons = 98;

            new FreighterGrowthStep().Process(server);

            // 9,800 at 10% = 980, so 9 kT born: 2 kT fill the hold, 700 beam down.
            Assert.AreEqual(100, fleet.Cargo.ColonistsInKilotons);
            Assert.AreEqual(10700, homeWorld.Colonists);
            Assert.AreEqual(
                "Your colonists aboard Ark have grown by 900; 700 had no room in the hold and beamed down to Home.",
                server.AllMessages.Single().Text);
        }

        [Test]
        public void MineralsTakeUpRoomInTheHoldToo()
        {
            fleet.Cargo.Ironium = 60;
            fleet.Cargo.ColonistsInKilotons = 39;

            new FreighterGrowthStep().Process(server);

            // 3,900 at 10% = 390, so 3 kT born, but only 1 kT of room.
            Assert.AreEqual(40, fleet.Cargo.ColonistsInKilotons);
            Assert.AreEqual(60, fleet.Cargo.Ironium);
            Assert.AreEqual(10200, homeWorld.Colonists);
        }

        [Test]
        public void OverflowIsLostInDeepSpace()
        {
            fleet.InOrbit = null;
            fleet.Cargo.ColonistsInKilotons = 100;

            new FreighterGrowthStep().Process(server);

            Assert.AreEqual(100, fleet.Cargo.ColonistsInKilotons);
            Assert.AreEqual(10000, homeWorld.Colonists);
            Assert.AreEqual(
                "Your colonists aboard Ark have grown by 1000, but the hold is full and they were lost.",
                server.AllMessages.Single().Text);
        }

        [Test]
        public void OverflowIsLostOverSomeoneElsesPlanet()
        {
            homeWorld.Owner = Them;
            fleet.Cargo.ColonistsInKilotons = 100;

            new FreighterGrowthStep().Process(server);

            Assert.AreEqual(100, fleet.Cargo.ColonistsInKilotons);
            Assert.AreEqual(10000, homeWorld.Colonists, "their planet gets none of ours");
        }

        /// <summary>
        /// Wired into turn generation (after fleets move). Home is left unowned here so the
        /// planet update step skips it.
        /// </summary>
        [Test]
        public void ColonistsGrowWhenATurnIsGenerated()
        {
            homeWorld.Owner = Global.Nobody;
            fleet.Cargo.ColonistsInKilotons = 50;

            new SimpleTurnGenerator(server).Generate();

            Assert.AreEqual(55, fleet.Cargo.ColonistsInKilotons);
        }

        private static ShipDesign MakeDesign(long key)
        {
            // 20 armor, 100 kT cargo, 200 mg fuel per ship.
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
}
