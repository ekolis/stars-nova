using System.Linq;
#region Copyright Notice
// ============================================================================
// Copyright (C) 2008 Ken Reed
// Copyright (C) 2009-2012 The Stars-Nova Project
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

namespace Nova.Common.Waypoints
{
    using System;
    using System.Collections.Generic;
    using System.Xml;
    
    using Nova.Common;
    
    /// <summary>
    /// Performs Star Colonisation.
    /// </summary>
    public class ScrapTask : IWaypointTask
    {
        private List<Message> messages = new List<Message>();
        
        public List<Message> Messages
        {
            get{ return messages;}
        }  
        
        public string Name
        {
            get{return "Scrap";}
        }
        
        public ScrapTask()
        {
             
        }
        
        /// <summary>
        /// Load: Read in a ColoniseTask from and XmlNode representation.
        /// </summary>
        /// <param name="node">An XmlNode containing a representation of a ProductionUnit</param>
        public ScrapTask(XmlNode node)
        {
            if (node == null)
            {
                return;
            }    
        }
        
        public bool IsValid(Fleet fleet, Mappable target, EmpireData sender, EmpireData receiver = null)
        {
            return true; // fleet.GetTravelStatus() == Fleet.TravelStatus.Arrived;           
        }
        
        /// <summary>
        /// Scrap a fleet (fleets include starbases).
        /// </summary>
        /// <param name="fleet"></param>
        /// <param name="star"></param>
        /// <remarks>
        /// As in Stars! (FreeStars Rules::ScrapRecover and ScrapResource), the planet gets
        /// back this share of the minerals that built the whole fleet:
        ///
        /// Colonisation                         - 75% (ColoniseTask)
        /// Scrap at a planet with a starbase    - 80%, or 90% if its owner has Ultimate Recycling
        /// Scrap at a planet without a starbase - a third, or 45% with Ultimate Recycling
        /// Scrap in space                       - a third, left as salvage (not done yet: Nova
        ///                                        has no salvage, so the fleet stays)
        ///
        /// With Ultimate Recycling the planet also gets 70% (with a starbase) or 35% of the
        /// resources, for that year's production. Anything aboard is unloaded too:
        /// minerals always, colonists only onto the fleet owner's own planet.
        ///
        /// This used to give back the full cost, resources included, of one ship per design.
        /// None of the percentages were applied, and the fleet owner's traits were checked.
        /// </remarks>
        public bool Perform(Fleet fleet, Mappable target, EmpireData sender, EmpireData receiver = null)
        {
            if (fleet.InOrbit == null || target == null || !(target is Star))
            {
                // TODO (priority 4) - create a scrap packet in space
                return false;
            }

            Star star = (Star)target;

            // Ultimate Recycling is the planet owner's trait, as in FreeStars.
            EmpireData planetOwner = receiver;
            if (planetOwner == null && sender != null && sender.Id == star.Owner)
            {
                planetOwner = sender;
            }

            Resources cost = fleet.TotalCost;
            Resources minerals = MineralsBack(cost, MineralShare(star, planetOwner)) + fleet.Cargo.ToResource();
            int resources = (int)(cost.Energy * ResourceShare(star, planetOwner));

            star.ResourcesOnHand += minerals;
            star.ScrappedResources += resources;
            if (star.Owner == fleet.Owner)
            {
                star.Colonists += fleet.Cargo.ColonistNumbers;
            }

            Message message = new Message();
            Messages.Add(message);
            message.Audience = fleet.Owner;
            message.Text = fleet.Name + " has been scrapped at " + star.Name + ", recovering "
                + (minerals.Ironium + minerals.Boranium + minerals.Germanium) + " kT of minerals"
                + (resources > 0 ? " and " + resources + " resources" : string.Empty) + ".";

            fleet.Cargo.Clear();
            fleet.Composition.Clear(); // disapear the ships. The (now empty) fleet will be cleaned up latter.
            return true;
        }

        /// <summary>
        /// The share of a scrapped fleet's minerals that a planet gets back.
        /// </summary>
        /// <param name="star">The planet the fleet is scrapped at.</param>
        /// <param name="planetOwner">The planet's owner, or null if it has none.</param>
        public static double MineralShare(Star star, EmpireData planetOwner)
        {
            bool ultimateRecycling = planetOwner != null && planetOwner.Race.HasTrait("UR");
            if (star.Starbase != null)
            {
                return ultimateRecycling ? 0.9 : 0.8;
            }

            return ultimateRecycling ? 0.45 : 1.0 / 3.0;
        }

        /// <summary>
        /// The share of a scrapped fleet's resources that a planet gets back: none, unless its
        /// owner has Ultimate Recycling.
        /// </summary>
        /// <param name="star">The planet the fleet is scrapped at.</param>
        /// <param name="planetOwner">The planet's owner, or null if it has none.</param>
        public static double ResourceShare(Star star, EmpireData planetOwner)
        {
            if (planetOwner == null || !planetOwner.Race.HasTrait("UR"))
            {
                return 0;
            }

            return star.Starbase != null ? 0.7 : 0.35;
        }

        /// <summary>
        /// The minerals in a cost, each kind times a share and rounded to the nearest kT.
        /// No resources.
        /// </summary>
        public static Resources MineralsBack(Resources cost, double share)
        {
            return new Resources(
                (int)((cost.Ironium * share) + 0.5),
                (int)((cost.Boranium * share) + 0.5),
                (int)((cost.Germanium * share) + 0.5),
                0);
        }
        
        public XmlElement ToXml(XmlDocument xmldoc)
        {
            XmlElement xmlelTask = xmldoc.CreateElement("ScrapTask");
            
            return xmlelTask;
        }
    }
}
