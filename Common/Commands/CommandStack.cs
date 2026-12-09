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
    using System.Collections.Generic;
    using System.Xml;

    /// <summary>
    /// Saving, reloading and replaying a client's stack of orders for the turn.
    /// </summary>
    /// <remarks>
    /// Kept here rather than in the client so the writer and the reader sit side by side,
    /// and so the tests can reach them without loading the 32-bit Nova.exe.
    /// </remarks>
    public static class CommandStack
    {
        /// <summary>
        /// Write the orders as a "Commands" element, in the stack's order: newest first.
        /// </summary>
        /// <param name="xmldoc">The document the element is for.</param>
        /// <param name="commands">The orders.</param>
        /// <returns>The "Commands" element.</returns>
        public static XmlElement ToXml(XmlDocument xmldoc, Stack<ICommand> commands)
        {
            XmlElement xmlelCommands = xmldoc.CreateElement("Commands");
            foreach (ICommand command in commands)
            {
                xmlelCommands.AppendChild(command.ToXml(xmldoc));
            }
            return xmlelCommands;
        }

        /// <summary>
        /// Read a "Commands" element written by ToXml back into the stack it came from.
        /// </summary>
        /// <param name="commandsNode">The "Commands" element.</param>
        /// <returns>The orders, newest on top. Unknown command types are skipped.</returns>
        public static Stack<ICommand> FromXml(XmlNode commandsNode)
        {
            // The element lists the newest first, so push them oldest first.
            List<ICommand> saved = new List<ICommand>();
            for (XmlNode node = commandsNode.FirstChild; node != null; node = node.NextSibling)
            {
                ICommand command = CommandReader.Read(node);
                if (command != null)
                {
                    saved.Add(command);
                }
            }

            Stack<ICommand> commands = new Stack<ICommand>();
            for (int i = saved.Count - 1; i >= 0; i--)
            {
                commands.Push(saved[i]);
            }
            return commands;
        }

        /// <summary>
        /// Apply restored orders again to a freshly loaded turn.
        /// </summary>
        /// <remarks>
        /// Loading a turn replaces the empire with the turn file's copy, which is how things
        /// stood at the start of the turn. Applying the turn's orders again, oldest first,
        /// puts back what the player had done, and is exactly what the server will do with
        /// them. Orders that no longer make sense are dropped, as the server would drop them.
        /// </remarks>
        /// <param name="commands">The restored orders. Left holding the ones that still apply.</param>
        /// <param name="empire">The empire as loaded from the turn file.</param>
        /// <param name="savedThisTurn">False if the orders were saved in an earlier turn:
        /// they have been sent already, so they are cleared instead.</param>
        public static void Reapply(Stack<ICommand> commands, EmpireData empire, bool savedThisTurn)
        {
            // A stack lists the newest first; replay oldest first.
            List<ICommand> saved = new List<ICommand>(commands);
            saved.Reverse();
            commands.Clear();

            if (!savedThisTurn)
            {
                return;
            }

            foreach (ICommand command in saved)
            {
                if (command.IsValid(empire))
                {
                    command.ApplyToState(empire);
                    commands.Push(command);
                }
            }
        }
    }
}
