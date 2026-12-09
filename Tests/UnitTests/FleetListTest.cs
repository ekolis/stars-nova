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
    using Nova.Common;
    using Nova.Common.DataStructures;

    using NUnit.Framework;

    /// <summary>
    /// FleetList.GetNext / GetPrevious drive the fleet panel's Next and Previous buttons.
    /// </summary>
    [TestFixture]
    public class FleetListTest
    {
        private const ushort Me = 1;
        private const ushort Them = 2;

        [Test]
        public void NextAndPreviousWrapRound()
        {
            Fleet one = MakeFleet(Me, 1);
            Fleet two = MakeFleet(Me, 2);
            Fleet three = MakeFleet(Me, 3);
            FleetList fleets = MakeList(one, two, three);

            Assert.AreSame(two, fleets.GetNext(one));
            Assert.AreSame(one, fleets.GetNext(three), "Next from the last fleet should wrap to the first");
            Assert.AreSame(two, fleets.GetPrevious(three));
            Assert.AreSame(three, fleets.GetPrevious(one), "Previous from the first fleet should wrap to the last");
        }

        [Test]
        public void OnlyFleetIsItsOwnNeighbour()
        {
            Fleet one = MakeFleet(Me, 1);
            FleetList fleets = MakeList(one);

            Assert.AreSame(one, fleets.GetNext(one));
            Assert.AreSame(one, fleets.GetPrevious(one));
        }

        /// <summary>
        /// A fleet that was just merged away is no longer in the list, but the panel may
        /// still be showing it. Next and Previous must step to its neighbours by key.
        /// </summary>
        [Test]
        public void RemovedFleetStepsToItsNeighbours()
        {
            Fleet one = MakeFleet(Me, 1);
            Fleet mergedAway = MakeFleet(Me, 2);
            Fleet three = MakeFleet(Me, 3);
            FleetList fleets = MakeList(one, three);

            Assert.AreSame(three, fleets.GetNext(mergedAway));
            Assert.AreSame(one, fleets.GetPrevious(mergedAway));
        }

        [Test]
        public void RemovedLastFleetWrapsRound()
        {
            Fleet one = MakeFleet(Me, 1);
            Fleet two = MakeFleet(Me, 2);
            Fleet mergedAway = MakeFleet(Me, 4);
            FleetList fleets = MakeList(one, two);

            Assert.AreSame(one, fleets.GetNext(mergedAway));
            Assert.AreSame(two, fleets.GetPrevious(mergedAway));
        }

        [Test]
        public void RemovedFleetFindsTheOneRemainingFleet()
        {
            Fleet one = MakeFleet(Me, 1);
            Fleet mergedAway = MakeFleet(Me, 2);
            FleetList fleets = MakeList(one);

            Assert.AreSame(one, fleets.GetNext(mergedAway));
            Assert.AreSame(one, fleets.GetPrevious(mergedAway));
        }

        [Test]
        public void SkipsOtherOwnersFleets()
        {
            Fleet mine = MakeFleet(Me, 1);
            Fleet alsoMine = MakeFleet(Me, 2);
            Fleet theirs = MakeFleet(Them, 1);
            FleetList fleets = MakeList(mine, theirs, alsoMine);

            Assert.AreSame(alsoMine, fleets.GetNext(mine));
            Assert.AreSame(mine, fleets.GetNext(alsoMine));
        }

        /// <summary>
        /// With no fleet of the same owner to step to, the old loop never ended.
        /// </summary>
        [Test]
        [Timeout(5000)]
        public void NoFleetOfTheSameOwnerReturnsTheFleetItself()
        {
            Fleet mine = MakeFleet(Me, 1);
            FleetList fleets = MakeList(MakeFleet(Them, 1), MakeFleet(Them, 2));

            Assert.AreSame(mine, fleets.GetNext(mine));
            Assert.AreSame(mine, fleets.GetPrevious(mine));
        }

        [Test]
        public void EmptyListReturnsTheFleetItself()
        {
            Fleet mine = MakeFleet(Me, 1);
            FleetList fleets = new FleetList();

            Assert.AreSame(mine, fleets.GetNext(mine));
            Assert.AreSame(mine, fleets.GetPrevious(mine));
        }

        private static Fleet MakeFleet(ushort owner, uint id)
        {
            return new Fleet("Fleet " + owner + "/" + id, owner, id, new NovaPoint(0, 0));
        }

        private static FleetList MakeList(params Fleet[] fleets)
        {
            FleetList list = new FleetList();
            foreach (Fleet fleet in fleets)
            {
                list.Add(fleet);
            }
            return list;
        }
    }
}
