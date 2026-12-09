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
    using System.Collections.Generic;
    using System.Globalization;

    using Nova.Common;
    using Nova.Common.DataStructures;
    using Nova.Common.Waypoints;

    /// <summary>
    /// Fleets with a Remote Mining order mine a year's minerals.
    /// </summary>
    /// <remarks>
    /// As in Stars!:
    /// - A fleet mines only in a year it ends where it started, with Remote Mining as the
    ///   order at the waypoint it sits on. A fleet that has just arrived mines from the next
    ///   year on.
    /// - The order is checked again here (RemoteMiningTask.IsValid), after fleets have moved
    ///   and colonised: a planet inhabited since is not mined, and the order is cancelled.
    /// - A fleet mines with all its robots, up to RemoteMiningTask.MaxMiningRate. What it
    ///   mines lands on the planet's surface (Star.MineRemotely), and its owner is told how
    ///   much. (Stars! reports only refusals; the yearly report is Nova's, because a planet's
    ///   surface minerals show only to its owner.)
    /// It runs after battles, so ships lost in battle mine nothing, and before mine laying,
    /// which is the Stars! order of events. Sources: the original game's remote-mining check,
    /// FreeStars (Fleet::RemoteMine, Planet::Mine, rules/MyModRules.xml), written afresh.
    /// </remarks>
    public class RemoteMiningStep : ITurnStep
    {
        /// <summary>
        /// The Message type of the reports sent to the player.
        /// </summary>
        public const string MessageType = "RemoteMining";

        private readonly Dictionary<long, NovaPoint> startPositions = new Dictionary<long, NovaPoint>();

        /// <summary>
        /// Note where every fleet starts the year, before anything moves. Only a fleet found
        /// in the same place afterwards mines.
        /// </summary>
        public void NoteStartPositions(ServerData serverState)
        {
            startPositions.Clear();
            foreach (Fleet fleet in serverState.IterateAllFleets())
            {
                startPositions[fleet.Key] = new NovaPoint(fleet.Position);
            }
        }

        public void Process(ServerData serverState)
        {
            foreach (Fleet fleet in serverState.IterateAllFleets())
            {
                if (fleet.Waypoints.Count == 0 || !(fleet.Waypoints[0].Task is RemoteMiningTask))
                {
                    continue;
                }

                NovaPoint start;
                if (!startPositions.TryGetValue(fleet.Key, out start) || start != fleet.Position)
                {
                    continue; // it moved this year
                }

                Star star = null;
                if (fleet.InOrbit != null)
                {
                    serverState.AllStars.TryGetValue(fleet.InOrbit.Name, out star);
                }

                EmpireData owner;
                serverState.AllEmpires.TryGetValue(fleet.Owner, out owner);
                EmpireData planetOwner = null;
                if (star != null)
                {
                    serverState.AllEmpires.TryGetValue(star.Owner, out planetOwner);
                }

                RemoteMiningTask task = (RemoteMiningTask)fleet.Waypoints[0].Task;
                if (!task.IsValid(fleet, star, owner, planetOwner))
                {
                    serverState.AllMessages.AddRange(task.Messages);
                    fleet.Waypoints[0].Task = new NoTask();
                    continue;
                }

                serverState.AllMessages.Add(Mine(fleet, star));
            }
        }

        /// <summary>
        /// A year's mining by one fleet at a planet.
        /// </summary>
        /// <returns>A message for the fleet's owner.</returns>
        public static Message Mine(Fleet fleet, Star star)
        {
            int rate = Math.Min(fleet.MiningRate, RemoteMiningTask.MaxMiningRate);
            Resources mined = star.MineRemotely(rate);

            return new Message(
                fleet.Owner,
                fleet.Name + " has mined " + Kilotons(mined.Ironium) + " of ironium, " + Kilotons(mined.Boranium)
                    + " of boranium and " + Kilotons(mined.Germanium) + " of germanium at " + star.Name + ".",
                MessageType,
                null);
        }

        private static string Kilotons(int value)
        {
            return value.ToString(CultureInfo.InvariantCulture) + " kT";
        }
    }
}
