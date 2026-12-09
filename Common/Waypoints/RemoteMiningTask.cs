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

namespace Nova.Common.Waypoints
{
    using System.Collections.Generic;
    using System.Xml;

    using Nova.Common;

    /// <summary>
    /// The Remote Mining order: a standing order for a fleet's mining robots to mine the
    /// planet at this waypoint.
    /// </summary>
    /// <remarks>
    /// As in Stars! (the original game's remote-mining check, and FreeStars Fleet::RemoteMine):
    /// - Only an uninhabited planet can be mined. An Alternate Reality race may also mine its
    ///   own planets, since it has no planet mines; never another empire's.
    /// - The fleet needs mining robots, and must be at a planet, not in deep space.
    /// - An order that fails any of these is cancelled, with a message to the fleet's owner.
    /// - Like Lay Mines, it isn't done once on arrival. The order stays with the waypoint, and
    ///   each year the fleet spends there without moving, the server's RemoteMiningStep mines
    ///   (Star.MineRemotely has the arithmetic). A fleet that has just arrived mines from the
    ///   next year.
    /// - Advanced Remote Mining gives a race more mining hulls and robots; it doesn't change
    ///   the rate.
    /// </remarks>
    public class RemoteMiningTask : IWaypointTask
    {
        /// <summary>
        /// The most a fleet mines with, however many robots it carries, as in Stars!.
        /// </summary>
        public const int MaxMiningRate = 4000;

        private List<Message> messages = new List<Message>();

        public List<Message> Messages
        {
            get { return messages; }
        }

        public string Name
        {
            get { return "Remote Mining"; }
        }

        public RemoteMiningTask()
        {
        }

        /// <summary>
        /// Load: read in a RemoteMiningTask from an XmlNode representation. It has no settings.
        /// </summary>
        /// <param name="node">An XmlNode containing a representation of a RemoteMiningTask.</param>
        public RemoteMiningTask(XmlNode node)
        {
        }

        /// <summary>
        /// Can this fleet mine the target? An Alternate Reality race (sender's race) may mine
        /// its own planets too.
        /// </summary>
        public bool IsValid(Fleet fleet, Mappable target, EmpireData sender, EmpireData receiver = null)
        {
            Messages.Clear();

            Star star = target as Star;
            if (star == null)
            {
                return Refuse(fleet, fleet.Name + " has orders to mine remotely, but it is in deep space. The order has been cancelled.");
            }

            if (fleet.MiningRate <= 0)
            {
                return Refuse(fleet, fleet.Name + " has orders to mine " + star.Name + " remotely, but no ship in the fleet has mining robots. The order has been cancelled.");
            }

            if (star.Owner != Global.Nobody && !MayMineOwnPlanet(fleet, star, sender))
            {
                return Refuse(fleet, fleet.Name + " has orders to mine " + star.Name + " remotely, but " + star.Name + " is inhabited. Only uninhabited planets can be mined remotely. The order has been cancelled.");
            }

            return true;
        }

        /// <summary>
        /// Nothing happens on arrival: a fleet that has just moved mines nothing that year.
        /// The order stays with the waypoint, and RemoteMiningStep mines (see remarks).
        /// </summary>
        public bool Perform(Fleet fleet, Mappable target, EmpireData sender, EmpireData receiver = null)
        {
            return true;
        }

        public XmlElement ToXml(XmlDocument xmldoc)
        {
            return xmldoc.CreateElement("RemoteMiningTask");
        }

        /// <summary>
        /// May this empire load minerals from this planet, which it doesn't own? Only from an
        /// uninhabited planet, and only while one of the empire's fleets is parked there remote
        /// mining it: with the order, with mining robots, and no further waypoint, so it stays
        /// the year. Any of the empire's fleets there may then load, the miner included.
        /// </summary>
        /// <remarks>
        /// As in Stars!: the original's transport task lets a fleet load at an uninhabited
        /// planet beside one of its owner's fleets that has mining robots and is there all
        /// year, and FreeStars (Game::UpdateLoadBy) lets a player load there while one of its
        /// fleets has the Remote Mining order. This asks for both. The planet may be the
        /// client's report of it (StarIntel), as the client has nothing else.
        /// </remarks>
        public static bool MayLoadAt(EmpireData empire, Mappable planet)
        {
            if (empire == null || planet == null || planet.Owner != Global.Nobody)
            {
                return false;
            }

            foreach (Fleet fleet in empire.OwnedFleets.Values)
            {
                if (fleet.Position == planet.Position
                    && fleet.Waypoints.Count == 1
                    && fleet.Waypoints[0].Task is RemoteMiningTask
                    && fleet.MiningRate > 0)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// The surface minerals an empire knows of on a planet, for the planet panel's bars:
        /// its own planet's, or those of an uninhabited planet it's remote mining, as the
        /// year's scan saw them (the scan step puts them in the report only there). Other
        /// planets show none.
        /// </summary>
        public static Resources SurfaceMineralsSeen(EmpireData empire, StarIntel planet)
        {
            if (planet.Owner == empire.Id && empire.OwnedStars.Contains(planet.Name))
            {
                return empire.OwnedStars[planet.Name].ResourcesOnHand;
            }

            StarIntel report;
            if (empire.StarReports.TryGetValue(planet.Name, out report) && report.ResourcesOnHand != null)
            {
                return report.ResourcesOnHand;
            }

            return new Resources();
        }

        private static bool MayMineOwnPlanet(Fleet fleet, Star star, EmpireData sender)
        {
            return star.Owner == fleet.Owner
                && sender != null
                && sender.Race != null
                && sender.Race.HasTrait("AR");
        }

        private bool Refuse(Fleet fleet, string text)
        {
            Messages.Add(new Message(fleet.Owner, text, "RemoteMining", null));
            return false;
        }
    }
}
