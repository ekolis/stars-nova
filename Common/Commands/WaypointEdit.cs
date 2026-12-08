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

namespace Nova.Common.Commands
{
    using System.Collections.Generic;

    using Nova.Common.Waypoints;

    /// <summary>
    /// Speed and task changes to one of a fleet's waypoints, made as orders: each change
    /// applies to the empire at once and goes on the turn's order stack for the server.
    /// </summary>
    /// <remarks>
    /// The fleet panel's speed slider and Waypoint Task box use these. They live here rather
    /// than in the panel so the tests can reach them without loading the 32-bit Nova.exe.
    /// </remarks>
    public static class WaypointEdit
    {
        /// <summary>
        /// Give a waypoint a new task, keeping where it goes and how fast.
        /// </summary>
        /// <param name="commands">This turn's orders.</param>
        /// <param name="empire">The player's empire, changed at once.</param>
        /// <param name="fleet">The fleet whose waypoint changes.</param>
        /// <param name="index">The waypoint's place in the route (0 is where the fleet is now).</param>
        /// <param name="taskName">The task as the Waypoint Task box names it, e.g. "Colonise".</param>
        /// <returns>The order given.</returns>
        public static WaypointCommand SetTask(Stack<ICommand> commands, EmpireData empire, Fleet fleet, int index, string taskName)
        {
            Waypoint edited = new Waypoint(fleet.Waypoints[index]);
            edited.LoadTask(taskName, null);

            return Give(commands, empire, new WaypointCommand(CommandMode.Edit, edited, fleet.Key, index));
        }

        /// <summary>
        /// Change the speed a fleet travels to a waypoint, keeping its task.
        /// </summary>
        /// <param name="commands">This turn's orders.</param>
        /// <param name="empire">The player's empire, changed at once.</param>
        /// <param name="fleet">The fleet whose waypoint changes.</param>
        /// <param name="index">The waypoint's place in the route.</param>
        /// <param name="warpFactor">The new speed.</param>
        /// <returns>The order given.</returns>
        public static WaypointCommand SetWarp(Stack<ICommand> commands, EmpireData empire, Fleet fleet, int index, int warpFactor)
        {
            // The copy constructor leaves the task out.
            Waypoint edited = new Waypoint(fleet.Waypoints[index]);
            edited.Task = fleet.Waypoints[index].Task;
            edited.WarpFactor = warpFactor;

            return Give(commands, empire, new WaypointCommand(CommandMode.Edit, edited, fleet.Key, index));
        }

        /// <summary>
        /// Push an edit order and apply it.
        /// </summary>
        /// <remarks>
        /// An edit replaces the whole waypoint, built from the waypoint as it stands. So when the
        /// newest order is an edit of the same fleet's same waypoint, the new one carries all of
        /// it, and the old one is dropped rather than leaving an order for every notch of the
        /// speed slider. This used to match on the waypoint's destination instead of the fleet:
        /// changing a second fleet's speed to the same star threw away the first fleet's order.
        /// </remarks>
        private static WaypointCommand Give(Stack<ICommand> commands, EmpireData empire, WaypointCommand command)
        {
            WaypointCommand last = commands.Count > 0 ? commands.Peek() as WaypointCommand : null;

            if (last != null &&
                last.Mode == CommandMode.Edit &&
                last.FleetKey == command.FleetKey &&
                last.Index == command.Index)
            {
                commands.Pop();
            }

            commands.Push(command);

            if (command.IsValid(empire))
            {
                command.ApplyToState(empire);
            }

            return command;
        }
    }
}
