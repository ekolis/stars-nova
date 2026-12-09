#region Copyright Notice
// ============================================================================
// Copyright (C) 2009, 2010, 2011 The Stars-Nova Project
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

namespace Nova.Common
{
    using System;
    using System.Collections;
    using System.Collections.Generic;
    using System.Linq;
    using System.Text;
    
    /// <summary> 
    /// Defines a collection of FleetIntel objects using DictionaryBase.
    /// Allows these to be accessed by the fleet's key (which is a unique key),
    /// as well as maintaining a sorted list for next/previous functionality. 
    /// </summary>
    [Serializable]
    public class FleetList : Dictionary<long, Fleet>
    {
        /// <summary>
        /// Default constructor.
        /// </summary>
        public FleetList()
        {
        }

        /// <summary>
        /// Add a new fleet to the FleetList.
        /// </summary>
        /// <param name="fleet">The Fleet to be added to the FleetList.</param>
        public void Add(Fleet fleet)
        {
            Add(fleet.Key, fleet);
        }

        /// <summary>
        /// Remove a Fleet from the FleetList.
        /// </summary>
        /// <param name="fleet">The fleet to remove.</param>
        public void Remove(Fleet fleet)
        {
            Remove(fleet.Key);
        }

        /// <summary>
        /// Check if the fleet list contains a particular trait.
        /// </summary>
        /// <param name="fleet">The Fleet to check for.</param>
        /// <returns>true if fleet is in the FleetList.</returns>
        public bool Contains(Fleet fleet)
        {
            if (fleet == null)
            {
                return false;
            }
            if (fleet.Name == null)
            {
                return false;
            }
            
            return ContainsKey(fleet.Key);
        }

        /// <summary>
        /// Check if the fleet list contains a particular fleet.
        /// </summary>
        /// <param name="key">The name of a fleet.</param>
        /// <returns>true if key is the key of one of the fleets in the FleetList.</returns>
        public bool Contains(long key)
        {
            return ContainsKey(key);
        }

        
        /// <summary>
        /// Get the next fleet in key order that belongs to the same owner.
        /// </summary>
        /// <param name="fleet">The current fleet. It need not be in the list any more.</param>
        /// <returns>The next fleet, or <paramref name="fleet"/> itself if it has no neighbour.</returns>
        /// <exception cref="ArgumentNullException">If fleet is null.</exception>
        public Fleet GetNext(Fleet fleet)
        {
            return Step(fleet, +1);
        }


        /// <summary>
        /// Get the previous fleet in key order that belongs to the same owner.
        /// </summary>
        /// <param name="fleet">The current fleet. It need not be in the list any more.</param>
        /// <returns>The previous fleet, or <paramref name="fleet"/> itself if it has no neighbour.</returns>
        /// <exception cref="ArgumentNullException">If fleet is null.</exception>
        public Fleet GetPrevious(Fleet fleet)
        {
            return Step(fleet, -1);
        }


        /// <summary>
        /// Walk the fleets in key order, wrapping round, to the nearest one with the same owner.
        /// </summary>
        /// <remarks>
        /// A fleet that is no longer in the list (just merged away, say) still gets a
        /// neighbour: the walk starts from where its key would sit in the sorted list.
        /// The walk visits each key at most once, so it ends even if no fleet matches.
        /// </remarks>
        private Fleet Step(Fleet fleet, int direction)
        {
            if (fleet == null)
            {
                throw new ArgumentNullException("fleet");
            }

            List<long> keyList = new List<long>(Keys);
            keyList.Sort();

            int index = keyList.BinarySearch(fleet.Key);
            if (index < 0)
            {
                // Not in the list: ~index is where it would go. Start just before that
                // slot going forward, or on it going backward.
                int slot = ~index;
                index = direction > 0 ? slot - 1 : slot;
            }

            for (int step = 0; step < keyList.Count; step++)
            {
                index = (index + direction + keyList.Count) % keyList.Count;
                Fleet candidate = this[keyList[index]];
                if (candidate.Owner == fleet.Owner)
                {
                    return candidate;
                }
            }

            return fleet;
        }
    }
}
