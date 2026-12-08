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
            double rate = Math.Min(MaxDecayRate, BaseDecayRate + (PlanetDecayRate * planetsInside));
            int lost = Math.Max(MinimumDecay, (int)Math.Floor((NumberOfMines * rate) + 0.5));
            NumberOfMines = Math.Max(0, NumberOfMines - lost);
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
