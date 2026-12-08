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
    using System.Linq;
    using System.Xml;

    using Nova.Common;
    using Nova.Common.Components;
    using Nova.Common.DataStructures;
    using Nova.Common.Waypoints;
    using Nova.Server;

    using NUnit.Framework;

    /// <summary>
    /// How a fleet hits enemy mines, by the Stars! rules (see CheckForMinefields), with dice
    /// the test chooses.
    /// </summary>
    /// <remarks>
    /// Most tests fly a leg of 81 light years due east, from 40 to 121, at warp 9. The usual
    /// field holds 400 mines (radius 20) and is centred at 80, so the leg is inside it from
    /// 20 to 60 light years along, and ends outside it.
    /// The old check used 3% per light year per warp over the safe speed, counted the whole
    /// trip, looked only at where the fleet ended, never hit a fleet that arrived, did a flat
    /// 50 damage, and left the field as it was.
    /// </remarks>
    [TestFixture]
    public class MinefieldHitTest
    {
        private static readonly NovaPoint From = new NovaPoint(40, 100);
        private static readonly NovaPoint To = new NovaPoint(121, 100);
        private static readonly NovaPoint Centre = new NovaPoint(80, 100);

        private MinefieldScenario game;

        [SetUp]
        public void SetUp()
        {
            game = new MinefieldScenario();
        }

        // ---------------------------------------------------------------------
        // The chance of a hit
        // ---------------------------------------------------------------------

        [TestCase(MineType.Standard, 9, 0.015)]
        [TestCase(MineType.Standard, 5, 0.003)]
        [TestCase(MineType.Heavy, 9, 0.03)]
        [TestCase(MineType.SpeedTrap, 9, 0.14)]
        [TestCase(MineType.SpeedTrap, 10, 0.175)]
        [TestCase(MineType.Standard, 4, 0.0, Description = "safe at the safe speed")]
        [TestCase(MineType.Heavy, 6, 0.0)]
        [TestCase(MineType.SpeedTrap, 5, 0.0)]
        [TestCase(MineType.Heavy, 2, 0.0, Description = "and below it")]
        public void TheChancePerLightYearIsTheKindsOddsForEachWarpOverTheSafeSpeed(MineType kind, int warp, double chance)
        {
            Minefield field = game.AddField(Centre, 400, kind);

            Assert.AreEqual(chance, field.HitChancePerLightYear(warp), 1e-12);
        }

        /// <summary>
        /// A roll a hair over the chance per light year never hits, all the way through the
        /// field. A roll a hair under it hits in the first whole light year inside, 21 along.
        /// </summary>
        [TestCase(MineType.Standard, 0.015)]
        [TestCase(MineType.Heavy, 0.03)]
        [TestCase(MineType.SpeedTrap, 0.14)]
        public void ARollJustUnderTheChanceHitsAndJustOverMisses(MineType kind, double chance)
        {
            game.AddField(Centre, 400, kind);
            Fleet fleet = Ship(10000);

            Assert.AreEqual(MinefieldOutcome.Clear, Fly(fleet, new ScriptedRandom(chance * 1.001)));
            Assert.AreEqual(To, fleet.Position);

            Assert.AreEqual(MinefieldOutcome.Stopped, Fly(fleet, new ScriptedRandom(chance * 0.999)));
            Assert.AreEqual(new NovaPoint(61, 100), fleet.Position);
        }

        [Test]
        public void AtTheSafeSpeedNoDiceAreRolled()
        {
            game.AddField(Centre, 400, MineType.Standard);
            Fleet fleet = Ship(10000);
            ScriptedRandom dice = new ScriptedRandom(0);

            Assert.AreEqual(MinefieldOutcome.Clear, Fly(fleet, From, To, dice, 4, false));
            Assert.AreEqual(0, dice.Rolls);
        }

        // ---------------------------------------------------------------------
        // The stretch of the path inside the field
        // ---------------------------------------------------------------------

        [TestCase(0, 100, 200, 100, 60.0, Description = "straight through the middle")]
        [TestCase(100, 100, 200, 100, 30.0, Description = "starting at the middle")]
        [TestCase(0, 100, 100, 100, 30.0, Description = "ending at the middle")]
        [TestCase(90, 100, 110, 100, 20.0, Description = "all inside")]
        [TestCase(0, 118, 200, 118, 48.0, Description = "a chord 18 off the middle")]
        [TestCase(0, 0, 200, 200, 60.0, Description = "diagonally through the middle")]
        [TestCase(0, 100, 50, 100, 0.0, Description = "stopping short")]
        [TestCase(0, 130, 200, 130, 0.0, Description = "grazing the edge")]
        [TestCase(0, 200, 200, 200, 0.0, Description = "passing well clear")]
        public void LightYearsInsideIsTheStretchOfThePathInTheField(int x1, int y1, int x2, int y2, double inside)
        {
            Minefield field = game.AddField(new NovaPoint(100, 100), 900, MineType.Standard); // radius 30

            Assert.AreEqual(inside, field.LightYearsInside(new NovaPoint(x1, y1), new NovaPoint(x2, y2)), 1e-9);
        }

        /// <summary>
        /// One roll for each light year inside the field (20 to 60 along), and none for the
        /// 41 light years outside it. The old check took the whole trip or the radius instead.
        /// </summary>
        [Test]
        public void TheDiceAreRolledOnceForEachLightYearInsideTheField()
        {
            game.AddField(Centre, 400, MineType.Standard);
            Fleet fleet = Ship(10000);
            ScriptedRandom dice = new ScriptedRandom(0.99);

            Assert.AreEqual(MinefieldOutcome.Clear, Fly(fleet, dice));
            Assert.AreEqual(40, dice.Rolls);
        }

        /// <summary>
        /// A field of 420 mines has a radius of 20.49, so the leg enters it 19.51 along, and
        /// spends 0.49 of its 20th light year inside. That part year has 0.49 of the chance.
        /// </summary>
        [Test]
        public void APartLightYearCountsForItsPart()
        {
            Minefield field = game.AddField(Centre, 420, MineType.Standard);
            Fleet fleet = Ship(10000);

            Assert.AreEqual(MinefieldOutcome.Stopped, Fly(fleet, new ScriptedRandom(0.015 * 0.49)));
            Assert.AreEqual(new NovaPoint(60, 100), fleet.Position, "hit in the part year");

            field.NumberOfMines = 420; // the hit set some off
            fleet = Ship(10000, 2);
            Assert.AreEqual(MinefieldOutcome.Stopped, Fly(fleet, new ScriptedRandom(0.015 * 0.50)));
            Assert.AreEqual(new NovaPoint(61, 100), fleet.Position, "too high for the part year, so hit in the next");
        }

        /// <summary>
        /// The old check looked only at where the fleet ended, so crossing a field was safe.
        /// </summary>
        [Test]
        public void AFleetThatCrossesAFieldAndLeavesItCanBeHit()
        {
            Minefield field = game.AddField(Centre, 400, MineType.Standard);
            Fleet fleet = Ship(10000);
            Assert.IsFalse(field.Contains(To), "the leg ends outside the field");

            Assert.AreEqual(MinefieldOutcome.Stopped, Fly(fleet, new ScriptedRandom(0)));

            Assert.AreEqual(new NovaPoint(61, 100), fleet.Position, "stopped in its first light year inside");
            Assert.IsTrue(field.Contains(fleet.Position));
            Assert.Less(fleet.Composition.Values.Single().Armor, 10000);
        }

        /// <summary>
        /// Fleet.Move sets the waypoint's warp to 0 when the fleet gets there, and the old check
        /// read the warp afterwards, so an arriving fleet was never hit. A fleet stopped short
        /// gets its warp back, to go on next year.
        /// </summary>
        [Test]
        public void AFleetThatReachesItsWaypointCanBeHit()
        {
            game.AddField(Centre, 400, MineType.Standard);
            Fleet fleet = Ship(10000);
            fleet.Waypoints[0] = new Waypoint { Position = new NovaPoint(To), Destination = "There", WarpFactor = 0 };

            Assert.AreEqual(MinefieldOutcome.Stopped, Fly(fleet, From, To, new ScriptedRandom(0), 9, true));

            Assert.AreEqual(new NovaPoint(61, 100), fleet.Position);
            Assert.AreEqual(9, fleet.Waypoints[0].WarpFactor, "it goes on at warp 9");
        }

        /// <summary>
        /// A mine that goes off right at the waypoint still lets the fleet get there, so its
        /// waypoint keeps the 0 warp of an arrival.
        /// </summary>
        [Test]
        public void AMineAtTheWaypointItselfLetsTheFleetArrive()
        {
            NovaPoint there = new NovaPoint(60, 100);
            game.AddField(there, 25, MineType.Standard); // inside from 15 to 20 along
            Fleet fleet = Ship(10000);
            fleet.Waypoints[0] = new Waypoint { Position = new NovaPoint(there), Destination = "There", WarpFactor = 0 };
            ScriptedRandom dice = new ScriptedRandom(0.99, 0.99, 0.99, 0.99, 0);

            Assert.AreEqual(MinefieldOutcome.Stopped, Fly(fleet, From, there, dice, 5, true));

            Assert.AreEqual(5, dice.Rolls);
            Assert.AreEqual(there, fleet.Position);
            Assert.AreEqual(0, fleet.Waypoints[0].WarpFactor);
        }

        [TestCase(81.0, 9, 9)]
        [TestCase(80.0, 9, 9)]
        [TestCase(65.0, 9, 9)]
        [TestCase(64.0, 9, 8)]
        [TestCase(17.0, 9, 5)]
        [TestCase(16.0, 9, 4)]
        [TestCase(0.5, 9, 1)]
        [TestCase(100.0, 7, 7, Description = "never above the ordered warp")]
        public void TheLowestWarpToCoverADistance(double distance, int ordered, int lowest)
        {
            Assert.AreEqual(lowest, CheckForMinefields.LowestWarpToCover(distance, ordered));
        }

        /// <summary>
        /// A last hop of 16 light years needs only warp 4, which is safe in a standard field,
        /// even though the fleet was ordered to warp 9. The same hop mid-flight is at warp 9.
        /// </summary>
        [Test]
        public void AFleetReachingItsWaypointCountsAsFlyingAtTheLowestWarpThatGetsItThere()
        {
            game.AddField(Centre, 400, MineType.Standard);
            NovaPoint start = new NovaPoint(70, 100);
            NovaPoint end = new NovaPoint(86, 100);
            Fleet fleet = Ship(10000);
            ScriptedRandom dice = new ScriptedRandom(0);

            Assert.AreEqual(MinefieldOutcome.Clear, Fly(fleet, start, end, dice, 9, true));
            Assert.AreEqual(0, dice.Rolls);

            Assert.AreEqual(MinefieldOutcome.Stopped, Fly(fleet, start, end, dice, 9, false));
        }

        /// <summary>
        /// Two fields along the leg: the fleet stops in the first, and never reaches the second.
        /// </summary>
        [Test]
        public void TheFirstMineToGoOffStopsTheFleet()
        {
            Minefield first = game.AddField(new NovaPoint(60, 100), 100, MineType.Standard);   // 10 to 30 along
            Minefield second = game.AddField(new NovaPoint(100, 100), 100, MineType.Standard); // 50 to 70 along
            Fleet fleet = Ship(10000);

            Assert.AreEqual(MinefieldOutcome.Stopped, Fly(fleet, new ScriptedRandom(0)));

            Assert.AreEqual(new NovaPoint(51, 100), fleet.Position);
            Assert.AreEqual(90, first.NumberOfMines);
            Assert.AreEqual(100, second.NumberOfMines);
        }

        // ---------------------------------------------------------------------
        // Damage
        // ---------------------------------------------------------------------

        /// <summary>
        /// Each ship takes the field's damage for each of its engines, and the fleet takes at
        /// least the field's minimum for each engine a ship has, shared out. The old check did
        /// a flat 50 to every stack.
        /// </summary>
        [TestCase(MineType.Standard, false, 1, 1, 500, Description = "a lone ship takes the fleet minimum")]
        [TestCase(MineType.Standard, false, 1, 3, 166, Description = "three ships share it, rounded down")]
        [TestCase(MineType.Standard, false, 1, 5, 100)]
        [TestCase(MineType.Standard, false, 1, 10, 100, Description = "ten ships take 100 each")]
        [TestCase(MineType.Standard, false, 2, 1, 1000, Description = "the minimum is per engine")]
        [TestCase(MineType.Standard, false, 2, 10, 200, Description = "and so is the damage")]
        [TestCase(MineType.Standard, true, 1, 1, 600, Description = "ram scoops: more")]
        [TestCase(MineType.Standard, true, 1, 10, 125)]
        [TestCase(MineType.Heavy, false, 1, 1, 2000)]
        [TestCase(MineType.Heavy, false, 1, 10, 500)]
        [TestCase(MineType.Heavy, true, 1, 1, 2500)]
        [TestCase(MineType.Heavy, true, 1, 10, 600)]
        [TestCase(MineType.SpeedTrap, false, 1, 1, 0, Description = "speed traps do none")]
        [TestCase(MineType.SpeedTrap, true, 2, 10, 0)]
        public void EachShipTakesTheFieldsDamage(MineType kind, bool ramScoop, int engines, int ships, int damageEach)
        {
            game.AddField(Centre, 400, kind);
            ShipDesign design = MinefieldScenario.MakeDesign(1, 10000, 0, engines, ramScoop);
            Fleet fleet = game.MakeFleet(1, From, new ShipToken(design, ships));

            Assert.AreEqual(MinefieldOutcome.Stopped, Fly(fleet, new ScriptedRandom(0)), "a hit stops the fleet, even with no damage");

            ShipToken token = fleet.Composition.Values.Single();
            Assert.AreEqual(ships, token.Quantity);
            Assert.AreEqual((10000 - damageEach) * ships, token.Armor, 1e-9);
            Assert.AreEqual(damageEach, CheckForMinefields.Damage(game.Server.AllMinefields.Values.Single(), design, ships));
        }

        /// <summary>
        /// Shields soak up the damage, but no more than half of it; the rest comes off the armor.
        /// </summary>
        [TestCase(0, 500)]
        [TestCase(100, 400)]
        [TestCase(250, 250)]
        [TestCase(1000, 250)]
        public void ShieldsSoakUpToHalfTheDamage(int shield, int armorLost)
        {
            game.AddField(Centre, 400, MineType.Standard);
            Fleet fleet = game.MakeFleet(1, From, new ShipToken(MinefieldScenario.MakeDesign(1, 10000, shield), 1));

            Fly(fleet, new ScriptedRandom(0));

            Assert.AreEqual(10000 - armorLost, fleet.Composition.Values.Single().Armor, 1e-9);
        }

        /// <summary>
        /// Five ships take 100 each. The two with 50 armor are lost; the three with 500 are not.
        /// </summary>
        [Test]
        public void ShipsThatCannotTakeTheHitAreDestroyed()
        {
            game.AddField(Centre, 400, MineType.Standard);
            ShipDesign frail = MinefieldScenario.MakeDesign(1, 50);
            ShipDesign tough = MinefieldScenario.MakeDesign(2, 500);
            Fleet fleet = game.MakeFleet(1, From, new ShipToken(frail, 2), new ShipToken(tough, 3));

            Assert.AreEqual(MinefieldOutcome.Stopped, Fly(fleet, new ScriptedRandom(0)));

            Assert.IsFalse(fleet.Composition.ContainsKey(frail.Key));
            Assert.AreEqual(3, fleet.Composition[tough.Key].Quantity);
            Assert.AreEqual(1200, fleet.Composition[tough.Key].Armor, 1e-9);
            StringAssert.Contains("2 of its ships were destroyed", MessageTo(MinefieldScenario.Flier).Text);
        }

        /// <summary>
        /// One plain ship and one ram scoop: each design takes its own minimum's share, 500 / 2
        /// and 600 / 2.
        /// </summary>
        [Test]
        public void AMixedFleetSharesOutEachDesignsOwnMinimum()
        {
            game.AddField(Centre, 400, MineType.Standard);
            ShipDesign plain = MinefieldScenario.MakeDesign(1, 10000);
            ShipDesign scoop = MinefieldScenario.MakeDesign(2, 10000, 0, 1, true);
            Fleet fleet = game.MakeFleet(1, From, new ShipToken(plain, 1), new ShipToken(scoop, 1));

            Fly(fleet, new ScriptedRandom(0));

            Assert.AreEqual(10000 - 250, fleet.Composition[plain.Key].Armor, 1e-9);
            Assert.AreEqual(10000 - 300, fleet.Composition[scoop.Key].Armor, 1e-9);
        }

        [Test]
        public void AFleetThatLosesEveryShipIsLeftEmpty()
        {
            game.AddField(Centre, 400, MineType.Heavy); // 3 ships share 2000: 666 each
            Fleet fleet = game.MakeFleet(1, From, new ShipToken(MinefieldScenario.MakeDesign(1, 500), 3));

            Assert.AreEqual(MinefieldOutcome.Destroyed, Fly(fleet, new ScriptedRandom(0)));

            Assert.IsEmpty(fleet.Composition);
            StringAssert.Contains("You lost this fleet", MessageTo(MinefieldScenario.Flier).Text);
        }

        // ---------------------------------------------------------------------
        // The field
        // ---------------------------------------------------------------------

        [TestCase(10, 0, Description = "10 or fewer: used up")]
        [TestCase(11, 1, Description = "up to 200: 10 go off")]
        [TestCase(200, 190)]
        [TestCase(201, 190, Description = "up to 1000: 5%, the count left rounded down")]
        [TestCase(1000, 950)]
        [TestCase(1001, 951, Description = "up to 5000: 50")]
        [TestCase(5000, 4950)]
        [TestCase(5001, 4950, Description = "above 5000: 1%")]
        [TestCase(20000, 19800)]
        public void AHitSetsOffSomeOfTheFieldsMines(int before, int after)
        {
            Minefield field = game.AddField(Centre, before, MineType.Standard);

            field.ReduceAfterHit();

            Assert.AreEqual(after, field.NumberOfMines);
        }

        /// <summary>
        /// The old check left a field that was hit as it was.
        /// </summary>
        [Test]
        public void AFieldThatIsHitLosesMines()
        {
            Minefield field = game.AddField(Centre, 400, MineType.Standard);
            Fleet fleet = Ship(10000);

            Fly(fleet, new ScriptedRandom(0));

            Assert.AreEqual(380, field.NumberOfMines);
        }

        [Test]
        public void AFieldUsedUpByAHitIsGone()
        {
            Minefield field = game.AddField(Centre, 9, MineType.Standard);
            Fleet fleet = Ship(10000);

            Assert.AreEqual(MinefieldOutcome.Stopped, Fly(fleet, new ScriptedRandom(0)));

            Assert.IsFalse(game.Server.AllMinefields.ContainsKey(field.Key));
            StringAssert.Contains("used up the field", MessageTo(MinefieldScenario.Layer).Text);
        }

        // ---------------------------------------------------------------------
        // Messages
        // ---------------------------------------------------------------------

        /// <summary>
        /// The fleet's owner and the field's owner each hear of the hit, in messages that can be
        /// saved (no Event, which a bare object would break).
        /// </summary>
        [Test]
        public void BothOwnersAreTold()
        {
            game.AddField(Centre, 400, MineType.Standard);
            Fleet fleet = Ship(10000);

            Fly(fleet, new ScriptedRandom(0));

            Assert.AreEqual(2, game.Server.AllMessages.Count);
            StringAssert.Contains("has hit a standard minefield at 61, 100", MessageTo(MinefieldScenario.Flier).Text);
            StringAssert.Contains("hit your standard minefield", MessageTo(MinefieldScenario.Layer).Text);
            StringAssert.Contains("lost 20 mines", MessageTo(MinefieldScenario.Layer).Text);
            foreach (Message message in game.Server.AllMessages)
            {
                Assert.AreEqual("Minefield", message.Type);
                Assert.IsNull(message.Event);
                Assert.DoesNotThrow(() => message.ToXml(new XmlDocument()));
            }
        }

        // ---------------------------------------------------------------------

        /// <summary>
        /// A fleet of one design, at the start of the usual leg.
        /// </summary>
        private Fleet Ship(int armor, uint id = 1)
        {
            return game.MakeFleet(id, From, new ShipToken(MinefieldScenario.MakeDesign(id, armor), 1));
        }

        /// <summary>
        /// The usual leg, at warp 9, not reaching a waypoint.
        /// </summary>
        private MinefieldOutcome Fly(Fleet fleet, Random dice)
        {
            return Fly(fleet, From, To, dice, 9, false);
        }

        /// <summary>
        /// Put the fleet at the end of a leg, as Fleet.Move does, then check the leg.
        /// </summary>
        private MinefieldOutcome Fly(Fleet fleet, NovaPoint from, NovaPoint to, Random dice, int warp, bool arrived)
        {
            fleet.Position = new NovaPoint(to);
            return new CheckForMinefields(game.Server, dice).Check(fleet, new NovaPoint(from), warp, arrived);
        }

        private Message MessageTo(ushort empire)
        {
            return game.Server.AllMessages.Single(message => message.Audience == empire);
        }
    }
}
