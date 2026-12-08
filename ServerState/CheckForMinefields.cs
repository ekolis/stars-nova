#region Copyright Notice
// ============================================================================
// Copyright (C) 2008 Ken Reed
// Copyright (C) 2009, 2010, 2026 The Stars-Nova Project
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
// MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE. See the
// GNU General Public License for more details.
//
// You should have received a copy of the GNU General Public License
// along with this program. If not, see <http://www.gnu.org/licenses/>
// ===========================================================================
#endregion

namespace Nova.Server
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;
    using System.Linq;

    using Nova.Common;
    using Nova.Common.Components;
    using Nova.Common.DataStructures;

    /// <summary>
    /// What became of a fleet's flight through enemy minefields.
    /// </summary>
    public enum MinefieldOutcome
    {
        /// <summary>No mine went off.</summary>
        Clear,

        /// <summary>A mine went off. The fleet has stopped where it hit, for the rest of the year.</summary>
        Stopped,

        /// <summary>A mine went off and destroyed every ship. The fleet is left empty.</summary>
        Destroyed
    }

    /// <summary>
    /// Fly a fleet's move through enemy minefields, by the Stars! rules.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The fleet is checked for each light year it flies inside each enemy field, at the
    /// field's chance for its warp (see Minefield.HitChancePerLightYear). A part of a light
    /// year counts for its part. Fields the fleet only passes through count, as well as the
    /// one it ends in. The first mine that goes off stops the fleet there for the rest of the
    /// year, and it carries on next year at its ordered warp.
    /// </para>
    /// <para>
    /// A fleet that reaches its waypoint is taken to fly at the lowest warp that still gets
    /// it there (as FreeStars does), so a short last hop at a high warp is safer.
    /// </para>
    /// <para>
    /// A hit damages every ship (see Damage), and sets off some of the field's mines (see
    /// Minefield.ReduceAfterHit). Speed traps do no damage, but still stop the fleet. A fleet
    /// is never hit by its own empire's mines.
    /// </para>
    /// <para>
    /// Sources: FreeStars (GPL v2) MineField::TestCollide and ReduceFieldCollision,
    /// Fleet::Move1LY, CheckMineHits and TakeMinefieldDamage, and the MineFieldType entries
    /// of rules/MyModRules.xml; and the Stars! wiki's minefield table as quoted in search
    /// results (the wiki itself is behind a bot check). Written afresh. Where FreeStars
    /// differs it is noted on the method.
    /// </para>
    /// </remarks>
    public class CheckForMinefields
    {
        private readonly Random random;
        private readonly ServerData serverState;

        /// <summary>
        /// Check against the game's minefields, with fresh dice.
        /// </summary>
        public CheckForMinefields(ServerData serverState)
            : this(serverState, new Random())
        {
        }

        /// <summary>
        /// Check against the game's minefields, with the given dice (tests pass their own).
        /// </summary>
        public CheckForMinefields(ServerData serverState, Random random)
        {
            this.serverState = serverState;
            this.random = random;
        }

        /// <summary>
        /// Check the leg a fleet has just flown, from where it started to where it is now.
        /// </summary>
        /// <param name="fleet">The fleet, already moved to the end of the leg.</param>
        /// <param name="from">Where the leg started.</param>
        /// <param name="warp">The warp the leg was ordered at. (Fleet.Move sets a waypoint's
        /// warp to 0 when the fleet gets there, so it is passed in.)</param>
        /// <param name="arrived">Whether the fleet reached its waypoint.</param>
        /// <returns>
        /// Clear, Stopped or Destroyed. A stopped fleet has been moved back to where the mine
        /// went off. If that is short of its waypoint, the waypoint's warp is put back; if the
        /// mine went off at the waypoint itself, the fleet has still got there. A destroyed
        /// fleet is left empty for ServerData.CleanupFleets, as this runs while the fleets are
        /// being gone through.
        /// </returns>
        public MinefieldOutcome Check(Fleet fleet, NovaPoint from, int warp, bool arrived)
        {
            NovaPoint to = new NovaPoint(fleet.Position);
            double length = PointUtilities.Distance(from, to);
            if (length <= 0)
            {
                return MinefieldOutcome.Clear;
            }

            int speed = arrived ? LowestWarpToCover(length, warp) : warp;

            List<Crossing> crossings = new List<Crossing>();
            foreach (Minefield field in serverState.AllMinefields.Values.OrderBy(f => f.Key))
            {
                if (field.Owner == fleet.Owner)
                {
                    continue;
                }

                double chance = field.HitChancePerLightYear(speed);
                double enter;
                double leave;
                if (chance > 0 && field.PathInside(from, to, out enter, out leave))
                {
                    crossings.Add(new Crossing(field, chance, enter, leave));
                }
            }

            if (crossings.Count == 0)
            {
                return MinefieldOutcome.Clear;
            }

            // Fly the leg a light year at a time (the last step may be shorter). In each step,
            // each field the fleet is inside for part of that step gets one roll, at its chance
            // per light year times the part of the step spent inside it.
            int steps = (int)Math.Ceiling(length);
            for (int step = 1; step <= steps; step++)
            {
                double stepStart = step - 1;
                double stepEnd = Math.Min(step, length);

                foreach (Crossing crossing in crossings)
                {
                    double inside = Math.Min(stepEnd, crossing.Leave) - Math.Max(stepStart, crossing.Enter);
                    if (inside <= 0)
                    {
                        continue;
                    }

                    if (random.NextDouble() < crossing.Chance * inside)
                    {
                        double hitAt = Math.Min(stepEnd, crossing.Leave);
                        return Hit(fleet, from, to, length, hitAt, warp, arrived, crossing.Field);
                    }
                }
            }

            return MinefieldOutcome.Clear;
        }

        /// <summary>
        /// The lowest warp, up to the ordered one, that covers a distance in a year. A fleet
        /// that reaches its waypoint counts as flying at this warp.
        /// </summary>
        /// <param name="distance">Light years flown.</param>
        /// <param name="warp">The ordered warp.</param>
        public static int LowestWarpToCover(double distance, int warp)
        {
            int lowest = 1;
            while (lowest < warp && lowest * lowest < distance)
            {
                lowest++;
            }
            return Math.Min(lowest, warp);
        }

        /// <summary>
        /// The damage a hit does to each ship of one design in a fleet. Each ship takes the
        /// field's damage per engine for each of its engines, more for ram scoops. But the fleet
        /// as a whole takes at least the field's minimum per engine, shared equally among its
        /// ships. That is the wiki's rule for a fleet of one design, so a lone scout in a
        /// standard field takes 500 and a fleet of ten takes 100 a ship.
        /// </summary>
        /// <remarks>
        /// How Stars! shares the minimum in a fleet of mixed designs was disputed by its own
        /// players. Here each design takes its own minimum's share, so a mixed fleet is never
        /// hit harder than its designs would be apart. FreeStars applies the whole fleet's
        /// damage to every ship, multiplied by its engines. A ship with no engines listed is
        /// counted as having one, since it was moving.
        /// </remarks>
        /// <param name="field">The field that was hit.</param>
        /// <param name="design">The ships' design.</param>
        /// <param name="shipsInFleet">How many ships the whole fleet has.</param>
        public static int Damage(Minefield field, ShipDesign design, int shipsInFleet)
        {
            bool ramScoop = design.Engine != null && design.Engine.RamScoop;
            int engines = Math.Max(1, design.Number_of_Engines);
            int own = field.DamagePerEngine(ramScoop) * engines;
            int shareOfMinimum = field.MinimumFleetDamagePerEngine(ramScoop) * engines / Math.Max(1, shipsInFleet);
            return Math.Max(own, shareOfMinimum);
        }

        /// <summary>
        /// A mine has gone off: stop the fleet there, damage it, shrink the field, and tell
        /// both owners.
        /// </summary>
        private MinefieldOutcome Hit(Fleet fleet, NovaPoint from, NovaPoint to, double length, double hitAt, int warp, bool arrived, Minefield field)
        {
            double share = hitAt / length;
            fleet.Position = new NovaPoint(
                (int)Math.Floor(from.X + ((to.X - from.X) * share) + 0.5),
                (int)Math.Floor(from.Y + ((to.Y - from.Y) * share) + 0.5));
            fleet.InOrbit = null;
            if (arrived && fleet.Position != to)
            {
                // It didn't get there after all, so it keeps its order to go on.
                fleet.Waypoints[0].WarpFactor = warp;
            }

            int totalDamage;
            int shipsLost = InflictDamage(fleet, field, out totalDamage);

            int minesBefore = field.NumberOfMines;
            field.ReduceAfterHit();
            int minesSetOff = minesBefore - field.NumberOfMines;
            if (field.NumberOfMines <= 0)
            {
                serverState.AllMinefields.Remove(field.Key);
            }

            Report(fleet, field, totalDamage, shipsLost, minesSetOff);

            return fleet.Composition.Count == 0 ? MinefieldOutcome.Destroyed : MinefieldOutcome.Stopped;
        }

        /// <summary>
        /// Damage every ship. Shields soak up to half of each ship's damage (rounded up), and
        /// the rest comes off its armor. Every ship of a design takes the same damage, so a
        /// design's ships either all survive or are all destroyed.
        /// </summary>
        /// <returns>The number of ships destroyed.</returns>
        private static int InflictDamage(Fleet fleet, Minefield field, out int totalDamage)
        {
            totalDamage = 0;
            int ships = fleet.Composition.Values.Sum(token => token.Quantity);
            int shipsLost = 0;

            foreach (ShipToken token in fleet.Composition.Values.ToList())
            {
                int damage = Damage(field, token.Design, ships);
                if (damage <= 0 || token.Quantity <= 0)
                {
                    continue;
                }

                totalDamage += damage * token.Quantity;
                int toArmor = damage - Math.Min(token.Design.Shield, (damage + 1) / 2);
                double armorEach = token.Armor / token.Quantity;

                if (toArmor >= armorEach)
                {
                    shipsLost += token.Quantity;
                    fleet.Composition.Remove(token.Key);
                }
                else
                {
                    token.Armor -= toArmor * token.Quantity;
                }
            }

            return shipsLost;
        }

        /// <summary>
        /// Tell the fleet's owner and the field's owner. No Event: a message's Event is saved by
        /// its Type, and a bare string under no Type made Message.ToXml report an error.
        /// </summary>
        private void Report(Fleet fleet, Minefield field, int totalDamage, int shipsLost, int minesSetOff)
        {
            string where = "at " + fleet.Position.X.ToString(CultureInfo.InvariantCulture)
                + ", " + fleet.Position.Y.ToString(CultureInfo.InvariantCulture);
            string kind = KindName(field.MineType);

            string text = "Fleet " + fleet.Name + " has hit a " + kind + " minefield " + where + ". ";
            if (totalDamage == 0)
            {
                text += "The mines did no damage, but the fleet has stopped.";
            }
            else if (fleet.Composition.Count == 0)
            {
                text += "All of its ships were destroyed. You lost this fleet.";
            }
            else
            {
                text += "It took " + Number(totalDamage) + " damage";
                text += shipsLost == 0
                    ? ", and none of its ships were destroyed."
                    : ", and " + Number(shipsLost) + " of its ships were destroyed.";
                text += " It has stopped.";
            }
            serverState.AllMessages.Add(new Message(fleet.Owner, text, "Minefield", null));

            string fieldText = "Fleet " + fleet.Name + " hit your " + kind + " minefield " + where + ". ";
            if (totalDamage == 0)
            {
                fieldText += "It was stopped.";
            }
            else if (fleet.Composition.Count == 0)
            {
                fieldText += "It was destroyed.";
            }
            else
            {
                fieldText += "It took " + Number(totalDamage) + " damage, and lost "
                    + Number(shipsLost) + " ships.";
            }
            fieldText += field.NumberOfMines > 0
                ? " The field lost " + Number(minesSetOff) + " mines."
                : " That used up the field.";
            serverState.AllMessages.Add(new Message(field.Owner, fieldText, "Minefield", null));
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

        /// <summary>
        /// The stretch of the leg inside one enemy field: from Enter to Leave light years along it.
        /// </summary>
        private class Crossing
        {
            public Crossing(Minefield field, double chance, double enter, double leave)
            {
                Field = field;
                Chance = chance;
                Enter = enter;
                Leave = leave;
            }

            public Minefield Field { get; private set; }

            public double Chance { get; private set; }

            public double Enter { get; private set; }

            public double Leave { get; private set; }
        }
    }
}
