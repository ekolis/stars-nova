#region Copyright Notice
// ============================================================================
// Copyright (C) 2008 Ken Reed
// Copyright (C) 2009, 2010 stars-nova
//
// This file is part of Stars-Nova.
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

#region Module Description
// ===========================================================================
// Definition of a Minefield. Each empire has its own fields, one kind of mine
// to a field. Like a fleet, a field's Key holds its owner and an Id that is
// unique among that owner's fields; the server hands out the Id when the field
// is laid.
// ===========================================================================
#endregion

namespace Nova.Common
{
    using System;
    using System.Xml;

    using Nova.Common.DataStructures;

    /// <summary>
    /// The three kinds of mine. Each kind lays its own fields.
    /// </summary>
    public enum MineType
    {
        Standard,
        Heavy,
        SpeedTrap
    }

    [Serializable]
    public class Minefield : Mappable
    {
        /// <summary>
        /// Share of its mines a field loses each year.
        /// </summary>
        public const double BaseDecayRate = 0.02;

        /// <summary>
        /// Extra share lost each year for each planet inside the field.
        /// </summary>
        public const double PlanetDecayRate = 0.04;

        /// <summary>
        /// The most a field can lose in one year, as a share of its mines.
        /// </summary>
        public const double MaxDecayRate = 0.5;

        /// <summary>
        /// The fewest mines a field loses in a year, so small fields die out.
        /// </summary>
        public const int MinimumDecay = 10;

        /// <summary>
        /// Chance of a hit per light year flown inside a standard field, for each warp over
        /// its safe speed.
        /// </summary>
        public const double StandardHitChance = 0.003;

        /// <summary>
        /// Chance of a hit per light year inside a heavy field, for each warp over its safe speed.
        /// </summary>
        public const double HeavyHitChance = 0.01;

        /// <summary>
        /// Chance of a hit per light year inside a speed trap, for each warp over its safe speed.
        /// </summary>
        public const double SpeedTrapHitChance = 0.035;

        public int NumberOfMines;
        public int SafeSpeed = 4;
        public MineType MineType = MineType.Standard;

        /// <summary>
        /// Default constructor.
        /// </summary>
        public Minefield()
        {
            Type = ItemType.Minefield;
        }

        /// <summary>
        /// Determine the spatial radius of a Minefield, rounded down to whole light years.
        /// </summary>
        public int Radius
        {
            get
            {
                return (int)Math.Sqrt(NumberOfMines);
            }
        }

        /// <summary>
        /// Whether a point lies inside the field: no further from its centre than the square
        /// root of its mine count. Compared as squares, so there is no rounding.
        /// </summary>
        public bool Contains(NovaPoint point)
        {
            return PointUtilities.DistanceSquare(Position, point) <= NumberOfMines;
        }

        /// <summary>
        /// Add a year's mines laid at a point inside the field. The centre moves towards that
        /// point by the new mines' share of the total, so a field grows towards its layers.
        /// </summary>
        /// <param name="layerPosition">Where the mines were laid.</param>
        /// <param name="mines">How many were laid.</param>
        public void AddMines(NovaPoint layerPosition, int mines)
        {
            NumberOfMines += mines;
            if (NumberOfMines <= 0)
            {
                return;
            }

            double share = (double)mines / NumberOfMines;
            Position = new NovaPoint(
                (int)Math.Floor(Position.X + (share * (layerPosition.X - Position.X)) + 0.5),
                (int)Math.Floor(Position.Y + (share * (layerPosition.Y - Position.Y)) + 0.5));
        }

        /// <summary>
        /// A year's decay: the base rate, plus more for each planet inside the field, up to
        /// the maximum, and never fewer than the minimum. A field can't go below zero mines.
        /// </summary>
        /// <param name="planetsInside">How many planets lie inside the field.</param>
        public void Decay(int planetsInside)
        {
            NumberOfMines = Math.Max(0, NumberOfMines - MinesLostPerYear(planetsInside));
        }

        /// <summary>
        /// How many mines the field will lose in a year's decay (see Decay). The minefield
        /// summary shows it.
        /// </summary>
        /// <param name="planetsInside">How many planets lie inside the field.</param>
        public int MinesLostPerYear(int planetsInside)
        {
            double rate = Math.Min(MaxDecayRate, BaseDecayRate + (PlanetDecayRate * planetsInside));
            int lost = Math.Max(MinimumDecay, (int)Math.Floor((NumberOfMines * rate) + 0.5));
            return Math.Min(Math.Max(0, NumberOfMines), lost);
        }

        /// <summary>
        /// The kind of mine, as messages and the minefield summary name it: "standard",
        /// "heavy" or "speed trap".
        /// </summary>
        public static string KindName(MineType kind)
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

        /// <summary>
        /// The chance of a hit for each light year a fleet flies inside the field at this warp:
        /// nothing at or below the safe speed, then the kind's chance for each warp over it.
        /// Standard mines are 0.3% per warp, heavy 1% and speed traps 3.5%, so a fleet at warp
        /// 9 has a 1.5% chance per light year in a standard field.
        /// </summary>
        /// <param name="warp">The warp the fleet is flying at.</param>
        public double HitChancePerLightYear(int warp)
        {
            if (warp <= SafeSpeed)
            {
                return 0;
            }

            double perWarp;
            switch (MineType)
            {
                case MineType.Heavy:
                    perWarp = HeavyHitChance;
                    break;
                case MineType.SpeedTrap:
                    perWarp = SpeedTrapHitChance;
                    break;
                default:
                    perWarp = StandardHitChance;
                    break;
            }
            return perWarp * (warp - SafeSpeed);
        }

        /// <summary>
        /// Where a straight path runs through the field: how far along it the path goes in, and
        /// how far along it comes out, each cut to the path's own ends.
        /// </summary>
        /// <param name="from">The start of the path.</param>
        /// <param name="to">The end of the path.</param>
        /// <param name="enter">Light years from the start to where the path enters the field
        /// (0 if it starts inside).</param>
        /// <param name="leave">Light years from the start to where the path leaves the field
        /// (the path's length if it ends inside).</param>
        /// <returns>True if some stretch of the path lies inside the field.</returns>
        public bool PathInside(NovaPoint from, NovaPoint to, out double enter, out double leave)
        {
            enter = 0;
            leave = 0;

            double length = PointUtilities.Distance(from, to);
            if (length <= 0)
            {
                return false;
            }

            // Points along the path are from + t * unit, for t from 0 to length. They lie on
            // the field's edge where |from - centre + t * unit|^2 = radius^2, and the square
            // of the radius is the number of mines.
            double unitX = (to.X - from.X) / length;
            double unitY = (to.Y - from.Y) / length;
            double offsetX = from.X - Position.X;
            double offsetY = from.Y - Position.Y;

            double half = (offsetX * unitX) + (offsetY * unitY);
            double rest = (offsetX * offsetX) + (offsetY * offsetY) - NumberOfMines;
            double discriminant = (half * half) - rest;
            if (discriminant <= 0)
            {
                return false; // misses the field, or only touches its edge
            }

            double root = Math.Sqrt(discriminant);
            enter = Math.Max(0, -half - root);
            leave = Math.Min(length, -half + root);
            return leave > enter;
        }

        /// <summary>
        /// How many light years of a straight path lie inside the field.
        /// </summary>
        /// <param name="from">The start of the path.</param>
        /// <param name="to">The end of the path.</param>
        public double LightYearsInside(NovaPoint from, NovaPoint to)
        {
            double enter;
            double leave;
            return PathInside(from, to, out enter, out leave) ? leave - enter : 0;
        }

        /// <summary>
        /// The damage a hit does to each engine of each ship: standard mines 100 (125 to ram
        /// scoop engines), heavy mines 500 (600), and speed traps none.
        /// </summary>
        /// <param name="ramScoop">Whether the ship's engines are ram scoops.</param>
        public int DamagePerEngine(bool ramScoop)
        {
            switch (MineType)
            {
                case MineType.Heavy:
                    return ramScoop ? 600 : 500;
                case MineType.SpeedTrap:
                    return 0;
                default:
                    return ramScoop ? 125 : 100;
            }
        }

        /// <summary>
        /// The least damage a hit does to a whole fleet, for each engine a ship has: standard
        /// mines 500 (600 with ram scoops), heavy mines 2000 (2500), and speed traps none. A
        /// small fleet shares this out, so a lone scout takes all of it.
        /// </summary>
        /// <param name="ramScoop">Whether the ships' engines are ram scoops.</param>
        public int MinimumFleetDamagePerEngine(bool ramScoop)
        {
            switch (MineType)
            {
                case MineType.Heavy:
                    return ramScoop ? 2500 : 2000;
                case MineType.SpeedTrap:
                    return 0;
                default:
                    return ramScoop ? 600 : 500;
            }
        }

        /// <summary>
        /// The mines a hit sets off. A field of 10 or fewer is used up. Up to 200 mines it
        /// loses 10, up to 1000 it loses 5%, up to 5000 it loses 50, and above that 1%. Each
        /// step meets the next (5% of 200 is 10, 5% of 1000 is 50, 1% of 5000 is 50). The
        /// count left is rounded down.
        /// </summary>
        public void ReduceAfterHit()
        {
            int mines = NumberOfMines;
            if (mines <= 10)
            {
                NumberOfMines = 0;
            }
            else if (mines <= 200)
            {
                NumberOfMines = mines - 10;
            }
            else if (mines <= 1000)
            {
                NumberOfMines = mines * 95 / 100;
            }
            else if (mines <= 5000)
            {
                NumberOfMines = mines - 50;
            }
            else
            {
                NumberOfMines = (int)((long)mines * 99 / 100);
            }
        }

        /// <summary>
        /// Generate an XmlElement representation of the Minefield for saving to file.
        /// </summary>
        /// <param name="xmldoc">The parent XmlDocument.</param>
        /// <returns>An XmlElement representing the Minefield.</returns>
        public new XmlElement ToXml(XmlDocument xmldoc)
        {
            XmlElement xmlelMinefield = xmldoc.CreateElement("Minefield");

            xmlelMinefield.AppendChild(base.ToXml(xmldoc));

            Global.SaveData(xmldoc, xmlelMinefield, "NumberOfMines", NumberOfMines.ToString(System.Globalization.CultureInfo.InvariantCulture));
            Global.SaveData(xmldoc, xmlelMinefield, "SafeSpeed", SafeSpeed.ToString(System.Globalization.CultureInfo.InvariantCulture));
            Global.SaveData(xmldoc, xmlelMinefield, "MineType", MineType.ToString());

            return xmlelMinefield;
        }

        /// <summary>
        /// Load: initializing Constructor from an xml node.
        /// </summary>
        /// <param name="node">A <see cref="Minefield"/> node Nova save file (xml document).</param>
        public Minefield(XmlNode node)
            : base(node)
        {
            XmlNode subnode = node.FirstChild;
            while (subnode != null)
            {
                try
                {
                    switch (subnode.Name.ToLower())
                    {
                        case "numberofmines":
                            NumberOfMines = int.Parse(((XmlText)subnode.FirstChild).Value, System.Globalization.CultureInfo.InvariantCulture);
                            break;

                        case "safespeed":
                            SafeSpeed = int.Parse(((XmlText)subnode.FirstChild).Value, System.Globalization.CultureInfo.InvariantCulture);
                            break;

                        case "minetype":
                            MineType = (MineType)Enum.Parse(typeof(MineType), ((XmlText)subnode.FirstChild).Value);
                            break;
                    }
                }
                catch (Exception e)
                {
                    Report.Error("Error loading Minefield : " + e.Message);
                }
                subnode = subnode.NextSibling;
            }
        }
    }
}
