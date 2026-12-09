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

namespace Nova.Server.TurnSteps
{
    using System.Collections.Generic;
    using System.Linq;

    using Nova.Common;

    /// <summary>
    /// Every minefield decays, once a year.
    /// </summary>
    /// <remarks>
    /// As in Stars!: a field loses 2% of its mines a year, plus 4% for each planet inside
    /// it, up to 50%, and never fewer than 10 mines, so small fields die out. A field with
    /// no mines left is gone. (See Minefield.Decay. Source: FreeStars' MineField::Decay and
    /// its rules file. Space Demolition's slower decay isn't done yet.) This used to happen
    /// inside the hit check, once per moving fleet, and removed fields from the collection
    /// it was going through.
    /// </remarks>
    public class MinefieldDecayStep : ITurnStep
    {
        public void Process(ServerData serverState)
        {
            List<long> cleared = new List<long>();

            foreach (Minefield field in serverState.AllMinefields.Values)
            {
                int planetsInside = serverState.AllStars.Values.Count(star => field.Contains(star.Position));
                field.Decay(planetsInside);

                if (field.NumberOfMines <= 0)
                {
                    cleared.Add(field.Key);
                }
            }

            foreach (long key in cleared)
            {
                serverState.AllMinefields.Remove(key);
            }
        }
    }
}
