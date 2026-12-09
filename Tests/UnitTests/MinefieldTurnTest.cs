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
    using Nova.Common.DataStructures;
    using Nova.Common.Waypoints;
    using Nova.Server;

    using NUnit.Framework;

    /// <summary>
    /// Minefields in whole generated turns, through TurnGenerator.UpdateFleet, with the
    /// game's own dice.
    /// </summary>
    /// <remarks>
    /// The game's dice can't be chosen here, so the hits use a speed trap at warp 10: 17.5%
    /// per light year. Over the 85 or 90 light years flown inside, the chance of no hit is
    /// below 1 in 10 million. The other tests are certain either way.
    /// The speed trap spans 105 to 195 (centre 150, 2025 mines, radius 45).
    /// </remarks>
    [TestFixture]
    public class MinefieldTurnTest
    {
        private MinefieldScenario game;

        [SetUp]
        public void SetUp()
        {
            game = new MinefieldScenario();
            game.AddStar("Far Away", new NovaPoint(900, 900));
        }

        /// <summary>
        /// A fleet flying through the trap and out the other side is stopped inside it. The old
        /// check looked only at where the fleet ended, outside the field, so it flew on.
        /// The stop is for the year: the fleet keeps its order to go on at warp 10.
        /// </summary>
        [Test]
        public void ASpeedTrapStopsAFleetFlyingThroughIt()
        {
            game.AddField(new NovaPoint(150, 100), 2025, MineType.SpeedTrap);
            Fleet fleet = Flier(new NovaPoint(100, 100), new NovaPoint(400, 100), 10);
            MessageCatcher turn = new MessageCatcher(game.Server);

            turn.Generate();

            Assert.AreEqual(100, fleet.Position.Y);
            Assert.That(fleet.Position.X, Is.InRange(105, 195), "stopped inside the trap, not at 200");
            Assert.AreEqual(1000, fleet.Composition.Values.Single().Armor, "speed traps do no damage");
            Waypoint onward = fleet.Waypoints.Last();
            Assert.AreEqual("There", onward.Destination);
            Assert.AreEqual(10, onward.WarpFactor);
            Assert.IsTrue(turn.Messages.Any(m => m.Type == "Minefield" && m.Audience == MinefieldScenario.Flier));
        }

        /// <summary>
        /// A fleet whose waypoint lies in the trap can be hit on the way in. The old check read
        /// the warp after Fleet.Move had set it to 0 for the arrival, so it never was.
        /// Stopped short, it hasn't arrived: its route is where it stopped, then the waypoint,
        /// whose order still waits there.
        /// </summary>
        [Test]
        public void AFleetHeadingForAWaypointInsideAFieldCanBeHit()
        {
            game.AddField(new NovaPoint(160, 100), 2025, MineType.SpeedTrap); // 115 to 205
            NovaPoint there = new NovaPoint(200, 100); // exactly a year at warp 10
            Fleet fleet = Flier(new NovaPoint(100, 100), there, 10);
            fleet.Waypoints.Last().Task = new LayMinesTask();

            new SimpleTurnGenerator(game.Server).Generate();

            Assert.AreNotEqual(there, fleet.Position);
            Assert.That(fleet.Position.X, Is.InRange(115, 199));
            Assert.AreEqual(2, fleet.Waypoints.Count);
            StringAssert.StartsWith("Space at", fleet.Waypoints[0].Destination);
            Waypoint onward = fleet.Waypoints[1];
            Assert.AreEqual("There", onward.Destination);
            Assert.AreEqual(10, onward.WarpFactor, "it goes on at warp 10");
            Assert.IsInstanceOf<LayMinesTask>(onward.Task, "the order wasn't carried out short of the waypoint");
        }

        /// <summary>
        /// The next year, a stopped fleet flies on. (The old check set its warp to 0, which
        /// left a fleet that hit mines stuck where it was.)
        /// </summary>
        [Test]
        public void AStoppedFleetFliesOnTheNextYear()
        {
            game.AddField(new NovaPoint(150, 100), 2025, MineType.SpeedTrap);
            Fleet fleet = Flier(new NovaPoint(100, 100), new NovaPoint(400, 100), 10);

            new SimpleTurnGenerator(game.Server).Generate();
            int stoppedAt = fleet.Position.X;
            Assert.Less(stoppedAt, 200, "stopped the first year");

            new SimpleTurnGenerator(game.Server).Generate();

            Assert.Greater(fleet.Position.X, stoppedAt);
        }

        /// <summary>
        /// At its safe speed a fleet flies straight through the trap.
        /// </summary>
        [Test]
        public void AtTheSafeSpeedAFleetFliesStraightThroughATrap()
        {
            game.AddField(new NovaPoint(150, 100), 2025, MineType.SpeedTrap);
            Fleet fleet = Flier(new NovaPoint(100, 100), new NovaPoint(400, 100), 5);
            MessageCatcher turn = new MessageCatcher(game.Server);

            turn.Generate();

            Assert.AreEqual(new NovaPoint(125, 100), fleet.Position);
            Assert.IsFalse(turn.Messages.Any(m => m.Type == "Minefield"));
        }

        /// <summary>
        /// An empire's own trap never stops its fleets.
        /// </summary>
        [Test]
        public void YourOwnTrapNeverStopsYou()
        {
            game.AddField(new NovaPoint(150, 100), 2025, MineType.SpeedTrap, MinefieldScenario.Flier);
            Fleet fleet = Flier(new NovaPoint(100, 100), new NovaPoint(400, 100), 10);

            new SimpleTurnGenerator(game.Server).Generate();

            Assert.AreEqual(new NovaPoint(200, 100), fleet.Position);
        }

        // ---------------------------------------------------------------------

        /// <summary>
        /// A one-ship fleet with 1000 armor at a point, ordered on to another at a warp.
        /// </summary>
        private Fleet Flier(NovaPoint at, NovaPoint to, int warp)
        {
            Fleet fleet = game.MakeFleet(1, at, new ShipToken(MinefieldScenario.MakeDesign(1, 1000), 1));
            fleet.Waypoints.Add(new Waypoint { Position = new NovaPoint(to), Destination = "There", WarpFactor = warp, Task = new NoTask() });
            return fleet;
        }

        /// <summary>
        /// A turn that keeps the year's messages. Generate clears them once the intel is
        /// written, and the test generator writes no intel.
        /// </summary>
        private class MessageCatcher : SimpleTurnGenerator
        {
            private readonly ServerData server;

            public MessageCatcher(ServerData server)
                : base(server)
            {
                this.server = server;
                Messages = new List<Message>();
            }

            public List<Message> Messages { get; private set; }

            protected override void WriteIntel()
            {
                Messages = new List<Message>(server.AllMessages);
            }
        }
    }
}
