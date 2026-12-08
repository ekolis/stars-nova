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
    /// The Lay Mines order: a standing order to lay mines at this waypoint.
    /// </summary>
    /// <remarks>
    /// As in Stars!, it isn't done once on arrival. The order stays with the waypoint, and
    /// each year the fleet spends there without moving, the server's MineLayingStep lays a
    /// year's mines into the owner's field (or starts one). Stars! also offers a number of
    /// years; Nova has no way to choose one yet, so the order lasts until it is changed or
    /// the fleet moves on.
    /// </remarks>
    public class LayMinesTask : IWaypointTask
    {
        private List<Message> messages = new List<Message>();
        
        public List<Message> Messages
        {
            get{ return messages;}
        } 
        
        public string Name
        {
            get{return "Lay Mines";}
        }
        
        public LayMinesTask()
        {
             
        }
        
        /// <summary>
        /// Load: Read in a LayMinesTask from and XmlNode representation.
        /// </summary>
        /// <param name="node">An XmlNode containing a representation of a ProductionUnit</param>
        public LayMinesTask(XmlNode node)
        {
            if (node == null)
            {
                return;
            }    
        }
        
        public bool IsValid(Fleet fleet, Mappable target, EmpireData sender, EmpireData receiver)
        {
            Message message = new Message();
            Messages.Add(message);            
            message.Audience = fleet.Owner;
            
            
            if (fleet.NumberOfMines == 0)
            {
                message.Text = fleet.Name + " attempted to lay mines. The order has been canceled because no ship in the fleet has a mine laying pod.";
                return false;
            }
            
            Messages.Clear();
            return true;           
        }
        
        /// <summary>
        /// Nothing happens on arrival: a fleet that has just moved lays no mines that year.
        /// The order stays with the waypoint, and MineLayingStep lays the mines (see remarks).
        /// </summary>
        public bool Perform(Fleet fleet, Mappable target, EmpireData sender, EmpireData receiver)
        {
            return true;
        }
        
        public XmlElement ToXml(XmlDocument xmldoc)
        {
            XmlElement xmlelTask = xmldoc.CreateElement("LayMinesTask");
            
            return xmlelTask;
        }
    }
}
