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

namespace Nova.Tests.UnitTests
{
    using System;
    using System.IO;

    using Nova.Common;
    using Nova.Server;

    using NUnit.Framework;

    /// <summary>
    /// A game's turn files belong in that game's own folder, however the console opened it.
    /// </summary>
    /// <remarks>
    /// nova.conf's ServerFolder is set only when a game is created. The console's Open Game
    /// set the game's folder from the file chosen, but the intel writer replaced it with
    /// ServerFolder every turn. A game opened that way, while ServerFolder named another game,
    /// had its .intel files written into the other game's folder, and the next turn's orders
    /// were read from there too.
    /// <para>
    /// Every test here points <see cref="FileSearcher.ConfigFileOverride"/> at a nova.conf in a
    /// temp folder, so a run never reads or writes the player's own config or game.
    /// </para>
    /// </remarks>
    [TestFixture]
    public class IntelWriterTest
    {
        private const ushort Me = 1;
        private const string RaceName = "Tester";

        private string root;
        private string gameFolder;
        private string otherGameFolder;

        [SetUp]
        public void SetUp()
        {
            root = Path.Combine(Path.GetTempPath(), "NovaIntelWriterTest-" + Guid.NewGuid().ToString("N"));
            gameFolder = Path.Combine(root, "This Game");
            otherGameFolder = Path.Combine(root, "Last Game Created");
            Directory.CreateDirectory(gameFolder);
            Directory.CreateDirectory(otherGameFolder);

            FileSearcher.ConfigFileOverride = Path.Combine(root, Global.ConfigFileName);
            using (Config conf = new Config())
            {
                conf[Global.ServerFolderKey] = otherGameFolder;
            }
        }

        [TearDown]
        public void TearDown()
        {
            FileSearcher.ConfigFileOverride = null;
            Directory.Delete(root, true);
        }

        /// <summary>
        /// The intel goes to the game's folder, not to the folder nova.conf names.
        /// </summary>
        [Test]
        public void IntelGoesToTheGamesFolderNotTheConfiguredOne()
        {
            ServerData server = NewServer();
            server.GameFolder = gameFolder;

            new IntelWriter(server, new Scores(server)).WriteIntel();

            Assert.IsTrue(File.Exists(IntelIn(gameFolder)), "No intel in the game's folder.");
            Assert.IsEmpty(Directory.GetFileSystemEntries(otherGameFolder), "Files written to the other game's folder.");
            Assert.AreEqual(gameFolder, server.GameFolder);
        }

        /// <summary>
        /// Two whole turns: the first turn's writer must not move the game, or the second
        /// turn backs up, reads orders and writes intel in the other game's folder.
        /// </summary>
        [Test]
        public void TheGameStaysInItsFolderFromTurnToTurn()
        {
            ServerData server = NewServer();
            server.GameFolder = gameFolder;

            new TurnGenerator(server).Generate();
            new TurnGenerator(server).Generate();

            Assert.AreEqual(gameFolder, server.GameFolder);
            Assert.AreEqual(Global.StartingYear + 2, ReadIntelYear(IntelIn(gameFolder)), "The game's folder lacks the latest intel.");
            Assert.IsTrue(Directory.Exists(Path.Combine(gameFolder, (Global.StartingYear + 1).ToString())), "The second turn's backup isn't in the game's folder.");
            Assert.IsEmpty(Directory.GetFileSystemEntries(otherGameFolder), "Files written to the other game's folder.");
        }

        /// <summary>
        /// A server with no folder yet still falls back to nova.conf's ServerFolder, and keeps it.
        /// </summary>
        [Test]
        public void WithNoGameFolderIntelGoesToTheConfiguredFolder()
        {
            ServerData server = NewServer();
            Assert.IsNull(server.GameFolder);

            new IntelWriter(server, new Scores(server)).WriteIntel();

            Assert.IsTrue(File.Exists(IntelIn(otherGameFolder)), "No intel in the configured folder.");
            Assert.AreEqual(otherGameFolder, server.GameFolder);
        }

        // ---------------------------------------------------------------------

        private static ServerData NewServer()
        {
            ServerData server = new ServerData();
            EmpireData empire = new EmpireData();
            empire.Id = Me;
            empire.Race.Name = RaceName;
            empire.Race.PluralName = RaceName + "s";
            server.AllEmpires.Add(empire.Id, empire);
            server.AllRaces.Add(RaceName, empire.Race);
            return server;
        }

        private static string IntelIn(string folder)
        {
            return Path.Combine(folder, RaceName + Global.IntelExtension);
        }

        private static int ReadIntelYear(string intelFile)
        {
            System.Xml.XmlDocument xmldoc = new System.Xml.XmlDocument();
            xmldoc.Load(intelFile);
            return new Intel(xmldoc).EmpireState.TurnYear;
        }
    }
}
