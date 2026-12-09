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
    using System;
    using System.Globalization;

    using Nova.Common;

    /// <summary>
    /// Inner Strength colonists breed aboard their fleets.
    /// </summary>
    /// <remarks>
    /// As in Stars!: colonists in a fleet's hold grow at half the race's growth rate, with no
    /// crowding, in whole kilotons (100 colonists) rounded down, as the hold carries them. The
    /// hold's free space caps the growth; the rest beam down if the fleet orbits one of its
    /// owner's planets, and are lost otherwise. It happens once fleets have moved, so it is
    /// where the fleet ends the turn that counts.
    /// </remarks>
    public class FreighterGrowthStep : ITurnStep
    {
        /// <summary>
        /// Freighter growth as a fraction of the race's growth rate.
        /// </summary>
        public const double GrowthFactor = 0.5;

        /// <summary>
        /// The Message type of the report sent to the player.
        /// </summary>
        public const string MessageType = "FreighterGrowth";

        public void Process(ServerData serverState)
        {
            foreach (EmpireData empire in serverState.AllEmpires.Values)
            {
                if (!empire.Race.HasTrait("IS"))
                {
                    continue;
                }

                foreach (Fleet fleet in empire.OwnedFleets.Values)
                {
                    Message message = Grow(fleet, empire.Race);
                    if (message != null)
                    {
                        serverState.AllMessages.Add(message);
                    }
                }
            }
        }

        /// <summary>
        /// Grow the colonists aboard one fleet.
        /// </summary>
        /// <param name="fleet">The fleet, owned by an Inner Strength race.</param>
        /// <param name="race">The fleet owner's race.</param>
        /// <returns>A message for the fleet's owner, or null if nothing grew.</returns>
        private static Message Grow(Fleet fleet, Race race)
        {
            int colonists = fleet.Cargo.ColonistNumbers;
            if (colonists <= 0)
            {
                return null;
            }

            int bornKilotons = (int)(colonists * GrowthFactor * race.GrowthRate / 100.0) / Global.ColonistsPerKiloton;
            if (bornKilotons <= 0)
            {
                return null;
            }

            int roomKilotons = Math.Max(0, fleet.TotalCargoCapacity - fleet.Cargo.Mass);
            int keptKilotons = Math.Min(bornKilotons, roomKilotons);
            int overflow = (bornKilotons - keptKilotons) * Global.ColonistsPerKiloton;

            fleet.Cargo.ColonistsInKilotons += keptKilotons;

            Star homeWorld = fleet.InOrbit as Star;
            bool beamedDown = overflow > 0 && homeWorld != null && homeWorld.Owner == fleet.Owner;
            if (beamedDown)
            {
                homeWorld.Colonists += overflow;
            }

            string text = "Your colonists aboard " + fleet.Name + " have grown by "
                + Number(bornKilotons * Global.ColonistsPerKiloton);
            if (overflow > 0)
            {
                string fate = beamedDown ? "beamed down to " + homeWorld.Name : "were lost";
                text += keptKilotons > 0
                    ? "; " + Number(overflow) + " had no room in the hold and " + fate
                    : ", but the hold is full and they " + fate;
            }

            return new Message(fleet.Owner, text + ".", MessageType, null);
        }

        private static string Number(int value)
        {
            return value.ToString(CultureInfo.InvariantCulture);
        }
    }
}
