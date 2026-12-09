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
    using System.Globalization;
    using System.Xml;
    
    using Nova.Common;

    public enum CargoMode
    {
        Load = 0,
        Unload
    }   
    
    /// <summary>
    /// Loads or unloads cargo at a planet: the Load Cargo and Unload Cargo waypoint tasks.
    /// </summary>
    public class CargoTask : IWaypointTask
    {        
        private List<Message> messages = new List<Message>();
        
        /// <inheritdoc />
        public List<Message> Messages
        {
            get { return messages; }
        }
        
        /// <inheritdoc />
        public string Name
        {
            get
            {
                if (Mode == CargoMode.Load) 
                { 
                    return "Load Cargo"; 
                }
                else 
                { 
                    return "Unload Cargo"; 
                }
            }
        }
        
        /// <summary>
        /// Cargo object representing the amount to Load or Unload. An unload with nothing set
        /// (the Waypoint Task box's "Unload Cargo") unloads everything aboard on arrival.
        /// </summary>
        public Cargo Amount { get; set; }
        
        /// <summary>
        /// Load or Unload cargo. Mixed operations are represented by more than one Task.
        /// </summary>
        public CargoMode Mode { get; set; }
        
        
        /// <summary>
        /// Default Constructor.
        /// </summary>
        public CargoTask()
        {
            Amount = new Cargo();
            Mode = CargoMode.Unload;
        }
        
        
        /// <summary>
        /// Copy Constructor.
        /// </summary>
        /// <param name="other">CargoTask to copy.</param>
        public CargoTask(CargoTask copy)
        {
            Amount = new Cargo(copy.Amount);
            Mode = copy.Mode;            
        }
        
        
        /// <summary>
        /// Load: Read an object of this class from and XmlNode representation.
        /// </summary>
        /// <param name="node">An XmlNode containing a representation of this object.</param>
        public CargoTask(XmlNode node)
        {
            if (node == null)
            {
                return;
            }
            
            XmlNode mainNode = node.FirstChild;
            while (mainNode != null)
            {
                try
                {
                    switch (mainNode.Name.ToLower())
                    {                            
                        case "cargo":
                            Amount = new Cargo(mainNode);
                            break;
                        case "mode":
                            Mode = (CargoMode)Enum.Parse(typeof(CargoMode), mainNode.FirstChild.Value);
                            break;                             
                    }
                }
                catch (Exception e)
                {
                    Report.Error(e.Message);
                }
                mainNode = mainNode.NextSibling;
            }
        }
        
        
        /// <inheritdoc />
        public XmlElement ToXml(XmlDocument xmldoc)
        {
            XmlElement xmlelTask = xmldoc.CreateElement("CargoTask");
            Global.SaveData(xmldoc, xmlelTask, "Mode", Mode.ToString());
            xmlelTask.AppendChild(Amount.ToXml(xmldoc));
            
            return xmlelTask;
        }

        
        /// <inheritdoc />
        public bool IsValid(Fleet fleet, Mappable target, EmpireData sender, EmpireData receiver)
        {
            if (fleet.InOrbit == null || target == null || !(target is Star))
            {
                Message message = new Message();            
                message.Audience = fleet.Owner;
                message.Text = "Fleet " + fleet.Name + " attempted to " + (Mode == CargoMode.Load ? "load" : "unload") + " cargo while not in orbit.";
                Messages.Add(message);
                return false;
            }
            
            Star star = target as Star;
            
            // Check ownership.
            if (fleet.Owner != star.Owner && Mode == CargoMode.Load)
            {
                // Loading at a planet you don't own: only minerals mined on an uninhabited
                // planet, while one of your fleets is remote mining it (as in Stars!). It
                // used to go down the Invade path below, as Unload does.
                if (RemoteMiningTask.MayLoadAt(sender, star))
                {
                    return true;
                }

                AddMessage(fleet, "Fleet " + fleet.Name + " has orders to load cargo at " + star.Name + ", which isn't yours. "
                    + "Minerals can be loaded from an uninhabited planet only while one of your fleets is parked there remote mining it.");
                return false;
            }

            if (fleet.Owner != star.Owner)
            {
                bool toReturn = false;
                
                InvadeTask invade = new InvadeTask();
                
                if (invade.IsValid(fleet, target, sender, receiver))
                {
                    toReturn = invade.Perform(fleet, target, sender, receiver);
                }
                
                Messages.AddRange(invade.Messages);
                
                return toReturn;                
            }
            
            return true;           
        }
        
        
        /// <inheritdoc />
        public bool Perform(Fleet fleet, Mappable target, EmpireData sender, EmpireData receiver)
        {            
            switch (Mode)
            {
                case CargoMode.Load:
                    return Load(fleet, target, sender, receiver);
                    
                case CargoMode.Unload:
                    return Unload(fleet, target, sender, receiver);
            }
            
            return false;
        }

        
        /// <summary>
        /// The order the hold is filled in when it can't take everything ordered: colonists,
        /// then ironium, boranium and germanium, as in FreeStars (Fleet.cpp ProcessTransport
        /// works through the cargo types from population up).
        /// </summary>
        private static readonly ResourceType[] LoadingOrder =
        {
            ResourceType.ColonistsInKilotons,
            ResourceType.Ironium,
            ResourceType.Boranium,
            ResourceType.Germanium
        };

        /// <summary>
        /// The order a message lists cargo in.
        /// </summary>
        private static readonly ResourceType[] ListingOrder =
        {
            ResourceType.Ironium,
            ResourceType.Boranium,
            ResourceType.Germanium,
            ResourceType.ColonistsInKilotons
        };


        /// <summary>
        /// Performs concrete unloading: what was ordered, but no more of anything than the
        /// fleet carries. (It used to put down the whole order, taking the fleet's cargo
        /// negative.)
        /// </summary>
        private bool Unload(Fleet fleet, Mappable target, EmpireData sender, EmpireData receiver)
        {
            Star star = target as Star;

            // Nothing set means everything aboard, taken when the fleet arrives, so whatever it
            // picked up on the way goes too.
            Cargo ordered = IsUnset(Amount) ? new Cargo(fleet.Cargo) : Amount;

            Cargo moved = new Cargo();
            bool carriedLess = false;
            foreach (ResourceType kind in ListingOrder)
            {
                int wanted = Math.Max(0, ordered[kind]);
                int aboard = Math.Max(0, fleet.Cargo[kind]);
                moved[kind] = Math.Min(wanted, aboard);
                carriedLess |= wanted > aboard;
            }

            star.Add(moved);
            fleet.Cargo.Remove(moved);

            string text = "Fleet " + fleet.Name + " has unloaded " + Describe(moved) + " at " + star.Name;
            if (carriedLess)
            {
                text += " (ordered: " + Describe(ordered) + "; it carried no more)";
            }

            AddMessage(fleet, text + ".");
            return true;
        }


        /// <summary>
        /// Performs concrete loading: what was ordered, but no more than the planet has and no
        /// more than fits in the fleet's hold. (It used to take the whole order, so an AI's
        /// load order could take a planet's stocks negative and overfill the hold.)
        /// </summary>
        /// <remarks>
        /// As in FreeStars (CargoHolder.cpp TransferAmount and TransferCargo): minerals and
        /// colonists share the one hold, and colonists move in whole groups of 100 (1 kT).
        /// Every colonist may be taken; nothing keeps a minimum behind.
        /// </remarks>
        private bool Load(Fleet fleet, Mappable target, EmpireData sender, EmpireData receiver)
        {
            Star star = target as Star;
            Cargo ordered = Amount ?? new Cargo();

            int room = Math.Max(0, fleet.TotalCargoCapacity - fleet.Cargo.Mass);
            Cargo moved = new Cargo();
            bool planetHadLess = false;
            bool holdFull = false;
            foreach (ResourceType kind in LoadingOrder)
            {
                int wanted = Math.Max(0, ordered[kind]);
                int there = Math.Max(0, OnPlanet(star, kind));
                if (kind == ResourceType.ColonistsInKilotons && star.Owner != fleet.Owner)
                {
                    there = 0; // only minerals come off a planet that isn't yours
                }

                int amount = Math.Min(wanted, there);
                planetHadLess |= wanted > there;

                if (amount > room)
                {
                    amount = room;
                    holdFull = true;
                }

                moved[kind] = amount;
                room -= amount;
            }

            fleet.Cargo.Add(moved);
            star.Remove(moved);

            string text = "Fleet " + fleet.Name + " has loaded " + Describe(moved) + " from " + star.Name;
            if (planetHadLess || holdFull)
            {
                string why = planetHadLess ? star.Name + " had too little" : string.Empty;
                if (holdFull)
                {
                    why += (planetHadLess ? " and " : string.Empty) + "the hold is full";
                }

                text += " (ordered: " + Describe(ordered) + "; " + why + ")";
            }

            AddMessage(fleet, text + ".");
            return true;
        }


        /// <summary>
        /// How much of a commodity a planet has to give, in kT. Colonists count in whole groups
        /// of 100, so a part group stays behind.
        /// </summary>
        private static int OnPlanet(Star star, ResourceType kind)
        {
            switch (kind)
            {
                case ResourceType.Ironium:
                    return star.ResourcesOnHand.Ironium;
                case ResourceType.Boranium:
                    return star.ResourcesOnHand.Boranium;
                case ResourceType.Germanium:
                    return star.ResourcesOnHand.Germanium;
                case ResourceType.ColonistsInKilotons:
                    return star.Colonists / Global.ColonistsPerKiloton;
                default:
                    return 0;
            }
        }


        /// <summary>
        /// True if no amount is set, as for the Waypoint Task box's "Unload Cargo".
        /// </summary>
        private static bool IsUnset(Cargo amount)
        {
            if (amount == null)
            {
                return true;
            }

            foreach (int value in amount.Commodities.Values)
            {
                if (value != 0)
                {
                    return false;
                }
            }

            return true;
        }


        /// <summary>
        /// Cargo in words, such as "30 kT of ironium and 2000 colonists", or "nothing".
        /// </summary>
        private static string Describe(Cargo cargo)
        {
            List<string> parts = new List<string>();
            foreach (ResourceType kind in ListingOrder)
            {
                int amount = cargo[kind];
                if (amount <= 0)
                {
                    continue;
                }

                if (kind == ResourceType.ColonistsInKilotons)
                {
                    parts.Add((amount * Global.ColonistsPerKiloton).ToString(CultureInfo.InvariantCulture) + " colonists");
                }
                else
                {
                    parts.Add(amount.ToString(CultureInfo.InvariantCulture) + " kT of " + kind.ToString().ToLowerInvariant());
                }
            }

            if (parts.Count == 0)
            {
                return "nothing";
            }

            string last = parts[parts.Count - 1];
            parts.RemoveAt(parts.Count - 1);
            return parts.Count == 0 ? last : string.Join(", ", parts) + " and " + last;
        }


        /// <summary>
        /// Tell the fleet's owner.
        /// </summary>
        private void AddMessage(Fleet fleet, string text)
        {
            Message message = new Message();
            message.Audience = fleet.Owner; // unset, it went to every player (0 means everyone)
            message.Text = text;
            Messages.Add(message);
        }
    }
}
