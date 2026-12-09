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
    using System.Xml;

    using Nova.Common.Waypoints;

    /// <summary>
    /// Split a fleet, or merge two, as ordered from the Split/Merge Fleet dialog.
    /// </summary>
    /// <remarks>
    /// This happens at once, as in Stars!: in the client as soon as the dialog closes, and on
    /// the server when the orders are read, before any fleet moves. It used to be a waypoint
    /// task added to the end of the fleet's route, which the server only reached when the
    /// fleet got there. Which ships end up where is held in a <see cref="SplitMergeTask"/>,
    /// which does the moving.
    /// </remarks>
    public class SplitMergeCommand : ICommand
    {
        /// <summary>
        /// The fleet the dialog was opened on (its left side).
        /// </summary>
        public long FleetKey { get; set; }

        /// <summary>
        /// For a split, the key of the new fleet. The client chooses it, so the server makes
        /// the same fleet and later orders this turn (a route, a rename) can refer to it.
        /// 0 for a merge.
        /// </summary>
        public long NewFleetKey { get; set; }

        /// <summary>
        /// Which ships end up in each fleet, and the other fleet of a merge.
        /// </summary>
        public SplitMergeTask Task { get; set; }

        /// <summary>
        /// Creates a split or merge order.
        /// </summary>
        /// <param name="fleetKey">The fleet the dialog was opened on.</param>
        /// <param name="task">The ships for each side; its OtherFleetKey is 0 for a split.</param>
        /// <param name="newFleetKey">For a split, the key for the new fleet.</param>
        public SplitMergeCommand(long fleetKey, SplitMergeTask task, long newFleetKey = 0)
        {
            FleetKey = fleetKey;
            Task = task;
            NewFleetKey = newFleetKey;
        }

        /// <summary>
        /// Load: read a split or merge order from XML.
        /// </summary>
        public SplitMergeCommand(XmlNode node)
        {
            XmlNode subnode = node.FirstChild;
            while (subnode != null)
            {
                switch (subnode.Name.ToLower())
                {
                    case "fleetkey":
                        FleetKey = long.Parse(subnode.FirstChild.Value, System.Globalization.NumberStyles.HexNumber);
                        break;

                    case "newfleetkey":
                        NewFleetKey = long.Parse(subnode.FirstChild.Value, System.Globalization.NumberStyles.HexNumber);
                        break;

                    case "splitmergetask":
                        Task = new SplitMergeTask(subnode);
                        break;
                }

                subnode = subnode.NextSibling;
            }
        }

        /// <inheritdoc />
        public bool IsValid(EmpireData empire)
        {
            Fleet fleet;
            if (Task == null || !empire.OwnedFleets.TryGetValue(FleetKey, out fleet))
            {
                return false;
            }

            if (Task.OtherFleetKey == 0)
            {
                // A split: the new fleet's key must be this empire's, and not in use.
                if (NewFleetKey == 0 || NewFleetKey.Owner() != empire.Id || empire.OwnedFleets.ContainsKey(NewFleetKey))
                {
                    return false;
                }
            }
            else if (Task.OtherFleetKey == FleetKey)
            {
                return false;
            }

            // Both fleets present and together, and no ships made or lost.
            return Task.IsValid(fleet, null, empire, empire);
        }

        /// <inheritdoc />
        public void ApplyToState(EmpireData empire)
        {
            if (!IsValid(empire))
            {
                return;
            }

            Fleet fleet = empire.OwnedFleets[FleetKey];
            Fleet otherFleet = Task.OtherFleetKey != 0
                ? empire.OwnedFleets[Task.OtherFleetKey]
                : empire.MakeNewFleet(fleet, NewFleetKey);

            Task.Reassign(fleet, otherFleet);

            // Add and remove fleets now, so that later orders this turn see the result.
            KeepOrRemove(empire, fleet);
            KeepOrRemove(empire, otherFleet);
        }

        /// <inheritdoc />
        public XmlElement ToXml(XmlDocument xmldoc)
        {
            XmlElement xmlelCom = xmldoc.CreateElement("Command");
            xmlelCom.SetAttribute("Type", "SplitMerge");
            Global.SaveData(xmldoc, xmlelCom, "FleetKey", FleetKey.ToString("X"));
            if (NewFleetKey != 0)
            {
                Global.SaveData(xmldoc, xmlelCom, "NewFleetKey", NewFleetKey.ToString("X"));
            }
            xmlelCom.AppendChild(Task.ToXml(xmldoc));

            return xmlelCom;
        }

        /// <summary>
        /// Remove a fleet left with no ships; add a new fleet that has some (refreshing the
        /// report of one already owned).
        /// </summary>
        private static void KeepOrRemove(EmpireData empire, Fleet fleet)
        {
            if (fleet.Composition.Count == 0)
            {
                empire.RemoveFleet(fleet);
            }
            else if (!empire.OwnedFleets.ContainsKey(fleet.Key) || empire.FleetReports.ContainsKey(fleet.Key))
            {
                empire.AddOrUpdateFleet(fleet);
            }
        }
    }
}
