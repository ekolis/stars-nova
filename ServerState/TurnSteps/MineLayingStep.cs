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
    using System.Linq;

    using Nova.Common;
    using Nova.Common.DataStructures;
    using Nova.Common.Waypoints;

    /// <summary>
    /// Fleets with a Lay Mines order lay a year's mines.
    /// </summary>
    /// <remarks>
    /// As in Stars!:
    /// - A fleet lays mines only in a year it ends where it started, with Lay Mines as the
    ///   order at the waypoint it sits on. A fleet that has just arrived lays from the next
    ///   year on.
    /// - Each kind of mine (standard, heavy, speed trap) lays its own fields. A year's mines
    ///   of a kind are every ship's layer rate for that kind, times the number of ships, and
    ///   the mine-layer hulls double their ships' rate.
    /// - Mines laid inside one of the owner's own fields of the same kind join it, and the
    ///   field's centre moves towards the layer by the new mines' share of the total.
    ///   Otherwise the mines start a new field, centred on the fleet. Fields of other
    ///   empires are never joined.
    /// - A field's radius is the square root of its mine count.
    /// It runs after battles, so ships lost in battle lay nothing, and before minefields
    /// decay (MinefieldDecayStep), which is the Stars! order of events. Sources: FreeStars
    /// (Fleet::LayMines, Player::LayMines, MineField::AddMines), written afresh for Nova.
    /// </remarks>
    public class MineLayingStep : ITurnStep
    {
        /// <summary>
        /// The Message type of the reports sent to the player.
        /// </summary>
        public const string MessageType = "Minefield";

        private readonly Dictionary<long, NovaPoint> startPositions = new Dictionary<long, NovaPoint>();

        /// <summary>
        /// Note where every fleet starts the year, before anything moves. Only a fleet found
        /// in the same place afterwards lays mines.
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
                if (fleet.Waypoints.Count == 0 || !(fleet.Waypoints[0].Task is LayMinesTask))
                {
                    continue;
                }

                NovaPoint start;
                if (!startPositions.TryGetValue(fleet.Key, out start) || start != fleet.Position)
                {
                    continue; // it moved this year
                }

                foreach (MineType kind in Enum.GetValues(typeof(MineType)))
                {
                    int mines = fleet.MinesLaidPerYear(kind);
                    if (mines > 0)
                    {
                        serverState.AllMessages.Add(Lay(serverState.AllMinefields, fleet, kind, mines));
                    }
                }
            }
        }

        /// <summary>
        /// Lay mines of one kind where a fleet is: into its owner's field of that kind there,
        /// or into a new field.
        /// </summary>
        /// <param name="minefields">Every minefield in the game, keyed by Key.</param>
        /// <param name="fleet">The fleet laying the mines.</param>
        /// <param name="kind">The kind of mine.</param>
        /// <param name="mines">How many to lay.</param>
        /// <returns>A message for the fleet's owner.</returns>
        public static Message Lay(Dictionary<long, Minefield> minefields, Fleet fleet, MineType kind, int mines)
        {
            string laid = fleet.Name + " has laid " + Number(mines) + " " + KindName(kind) + " mines";

            Minefield field = minefields.Values.FirstOrDefault(
                f => f.Owner == fleet.Owner && f.MineType == kind && f.Contains(fleet.Position));

            if (field != null)
            {
                field.AddMines(fleet.Position, mines);
                return new Message(
                    fleet.Owner,
                    laid + ", adding to a minefield that now holds " + Number(field.NumberOfMines) + ".",
                    MessageType,
                    null);
            }

            field = new Minefield();
            field.Owner = fleet.Owner;
            field.Id = NextId(minefields, fleet.Owner);
            field.Name = KindName(kind) + " minefield #" + Number((int)field.Id);
            field.Position = new NovaPoint(fleet.Position);
            field.NumberOfMines = mines;
            field.MineType = kind;
            field.SafeSpeed = SafeSpeed(fleet, kind);
            minefields.Add(field.Key, field);

            return new Message(fleet.Owner, laid + ", starting a new minefield.", MessageType, null);
        }

        /// <summary>
        /// One more than the highest Id among an empire's fields, so the new field's Key is
        /// unique.
        /// </summary>
        private static uint NextId(Dictionary<long, Minefield> minefields, ushort owner)
        {
            uint highest = 0;
            foreach (Minefield field in minefields.Values)
            {
                if (field.Owner == owner && field.Id > highest)
                {
                    highest = field.Id;
                }
            }
            return highest + 1;
        }

        /// <summary>
        /// The safe speed of the fleet's mines of this kind, from the first ship that lays them.
        /// </summary>
        private static int SafeSpeed(Fleet fleet, MineType kind)
        {
            foreach (ShipToken token in fleet.Composition.Values)
            {
                if (token.Design.MinesLaidPerYear(kind) > 0)
                {
                    return token.Design.MineLayerFor(kind).SafeSpeed;
                }
            }
            return new Minefield().SafeSpeed;
        }

        private static string KindName(MineType kind)
        {
            switch (kind)
            {
                case MineType.Heavy:
                    return "heavy";
                case MineType.SpeedTrap:
                    return "speed trap";
                default:
                    return "standard";
            }
        }

        private static string Number(int value)
        {
            return value.ToString(CultureInfo.InvariantCulture);
        }
    }
}
