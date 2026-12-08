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

    using NUnit.Framework;

    /// <summary>
    /// The figures the minefield summary shows that aren't simply stored on the field.
    /// </summary>
    [TestFixture]
    public class MinefieldSummaryTest
    {
        /// <summary>
        /// The decay the summary shows is what the year's decay takes: 2 % a year, 4 % more
        /// for each planet inside, at most half, at least 10 mines, and never more than the
        /// field holds.
        /// </summary>
        [TestCase(1000, 0, 20)]
        [TestCase(1000, 2, 100)]
        [TestCase(100000, 20, 50000)]
        [TestCase(300, 0, 10)]
        [TestCase(5, 0, 5)]
        [TestCase(0, 0, 0)]
        public void TheDecayShownIsTheYearsDecay(int mines, int planetsInside, int lost)
        {
            Minefield field = new Minefield();
            field.NumberOfMines = mines;

            Assert.AreEqual(lost, field.MinesLostPerYear(planetsInside), "shown");

            field.Decay(planetsInside);
            Assert.AreEqual(mines - lost, field.NumberOfMines, "taken");
        }

        [TestCase(MineType.Standard, "standard")]
        [TestCase(MineType.Heavy, "heavy")]
        [TestCase(MineType.SpeedTrap, "speed trap")]
        public void EachKindHasAName(MineType kind, string name)
        {
            Assert.AreEqual(name, Minefield.KindName(kind));
        }
    }
}
