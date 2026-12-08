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

    /// <summary>
    /// Reads any command back from its XML (a "Command" element with a Type attribute).
    /// </summary>
    /// <remarks>
    /// The one list of command types, shared by the server (reading orders) and the client
    /// (reloading a saved game). They used to keep separate lists, and the client's only
    /// knew Research, so reopening a game dropped every other order of the turn.
    /// </remarks>
    public static class CommandReader
    {
        /// <summary>
        /// Read a command from XML.
        /// </summary>
        /// <param name="node">A "Command" element, as written by ICommand.ToXml.</param>
        /// <returns>The command, or null if its Type is not one we know.</returns>
        public static ICommand Read(XmlNode node)
        {
            XmlAttribute type = node.Attributes == null ? null : node.Attributes["Type"];
            if (type == null)
            {
                return null;
            }

            switch (type.Value.ToLower())
            {
                case "research":
                    return new ResearchCommand(node);

                case "waypoint":
                    return new WaypointCommand(node);

                case "design":
                    return new DesignCommand(node);

                case "production":
                    return new ProductionCommand(node);

                case "renamefleet":
                    return new RenameFleetCommand(node);

                case "splitmerge":
                    return new SplitMergeCommand(node);

                case "cargotransfer":
                    return new CargoTransferCommand(node);

                default:
                    return null;
            }
        }
    }
}
