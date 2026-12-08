#region Copyright Notice
// ============================================================================
// Copyright (C) 2009, 2010. 2011 The Stars-Nova Project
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
// MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE. See the
// GNU General Public License for more details.
//
// You should have received a copy of the GNU General Public License
// along with this program. If not, see <http://www.gnu.org/licenses/>
// ===========================================================================
#endregion

#region Module Description
// ===========================================================================
// A simple AI harness.
// This runs as a command line application to have the computer play a nova
// turn.
//
// TODO (priority 5) - suggest placing wrappers around OrderWriter.WriteOrders and GuiState.Initialize 
//        incase these interfaces change when file formats are reworked.
//
// TODO (priority 5) - suggest refactor this to better seperate the AI itself from the program that 
//        interfaces with the console and data files.
// ===========================================================================
#endregion

namespace Nova.Ai
{
    using System;
    using System.IO;

    using Nova.Client;
    using Nova.Common;
    using Nova.Common.Components;

    public class Program
    {
        private static readonly AbstractAI AI = new DefaultAi();
        private static Stream intelLock = null;

        public static void Main(string[] args)
        {
            string raceName;
            int turnNumber = -1;

            // read paramaters for race and turn to play
            CommandArguments commandArguments;
            try
            {
                commandArguments = new CommandArguments(args);
                Console.WriteLine("Nova AI");
                if (commandArguments.Count < 3)
                {
                    Console.WriteLine("Usage: Nova --ai -r <race_name> -t <turn_number> -i <intel_file>");
                    return;
                }

                raceName = commandArguments[CommandArguments.Option.RaceName];
                turnNumber = int.Parse(commandArguments[CommandArguments.Option.Turn], System.Globalization.CultureInfo.InvariantCulture);
            }
            catch
            {
                Console.WriteLine("Usage: Nova --ai -r <race_name> -t <turn_number> -i <intel_file>");
                return;
            }
            // read in race data
            Console.WriteLine("Playing turn {0} for race \"{1}\".", turnNumber, raceName);
            try
            {
                // TODO (priority 6) - bypass password entry for AI.
                // Note: passwords have currently been disabled completely, awaiting a new more effective implementation - Dan 02 Mar 10
                // ClientState.Initialize(commandArguments.ToArray()); 

                // One copy of the AI per race at a time: the console launches it again if it has
                // not submitted by the next check. Windows deletes the lock file when this copy
                // exits, however it exits.
                try
                {
                    intelLock = new FileStream(LockFileName(commandArguments, raceName), FileMode.OpenOrCreate, FileAccess.Write, FileShare.None, 1, FileOptions.DeleteOnClose);
                }
                catch (System.IO.IOException)
                {
                    // A copy of the AI is already running for this race, so quit. (This used to
                    // carry on anyway, then crash at the end closing a lock it never had.)
                    Console.WriteLine("The AI for {0} is already running, so this copy is stopping.", raceName);
                    return;
                }


                AI.Initialize(commandArguments);
            }
            catch
            {
                Console.WriteLine("Nova_AI encountered an error reading its intel.");
                return;
            }

            // play turn
            AI.DoMove();

            // save turn)
            try
            {
                OrderWriter orderWriter = new OrderWriter(AI.ClientState);
                orderWriter.WriteOrders();
            }
            catch
            {
                Console.WriteLine("Nova_AI encountered an error writing its orders.");
            }

            intelLock.Dispose();
            return;
        }

        /// <summary>
        /// The AI's lock file: in the game folder, beside the race's intel file. It used to be
        /// made in the current folder, leaving stray .lock files wherever the game was started.
        /// </summary>
        /// <param name="commandArguments">The AI's command line, with the intel file.</param>
        /// <param name="raceName">The race the AI is playing.</param>
        /// <returns>The lock file's path.</returns>
        private static string LockFileName(CommandArguments commandArguments, string raceName)
        {
            string folder = string.Empty;
            if (commandArguments.Contains(CommandArguments.Option.IntelFileName))
            {
                folder = Path.GetDirectoryName(Path.GetFullPath(commandArguments[CommandArguments.Option.IntelFileName]));
            }
            return Path.Combine(folder, raceName + ".lock");
        }
    }
}
