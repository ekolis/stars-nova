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
    using System.IO;
    using System.Xml;

    using Nova.Common;
    using Nova.Common.Components;
    using Nova.Common.DataStructures;
    using Nova.Common.Waypoints;
    using Nova.Server;

    using NUnit.Framework;

    /// <summary>
    /// A design keeps its own copy of its hull's figures, so a corrected hull in components.xml
    /// reached only new designs. Loading a game now brings every design's hull up to date, and
    /// the ships already built keep the same share of their armor.
    /// </summary>
    /// <remarks>
    /// The figures are the ones fixed in components.xml (ded8747): Large Freighter 100 kT (now
    /// 125), Meta Morph 50 armor (now 500), Super Freighter 10000 mg of fuel (now 8000).
    /// </remarks>
    [TestFixture]
    public class HullRefreshTest
    {
        private const ushort Me = 1;
        private static readonly NovaPoint Here = new NovaPoint(100, 100);

        private AllComponents allComponents;
        private EmpireData empire;

        [SetUp]
        public void SetUp()
        {
            allComponents = new AllComponents();
            empire = new EmpireData();
            empire.Id = Me;
        }

        // ---------------------------------------------------------------------
        // ShipDesign.RefreshHull
        // ---------------------------------------------------------------------

        [Test]
        public void AnOldHullTakesTheFiguresInComponentsXml()
        {
            ShipDesign design = OldDesign("Large Freighter", 1, hull => { }, blueprint => blueprint.Mass = 100);
            Assert.AreEqual(100, design.Mass, "the old Large Freighter");

            Assert.IsTrue(design.RefreshHull(allComponents));
            design.Update();

            Assert.AreEqual(125, design.Mass);
        }

        [Test]
        public void RefreshingKeepsThePartsFitted()
        {
            Component engine = allComponents.Fetch("Quick Jump 5");
            ShipDesign design = OldDesign("Large Freighter", 1, hull => { }, blueprint => blueprint.Mass = 100);
            HullModule engines = design.Hull.Modules.Find(module => module.ComponentType == "Engine");
            engines.AllocatedComponent = engine;
            engines.ComponentCount = 2;
            design.Update();

            design.RefreshHull(allComponents);
            design.Update();

            engines = design.Hull.Modules.Find(module => module.ComponentType == "Engine");
            Assert.AreSame(engine, engines.AllocatedComponent);
            Assert.AreEqual(2, engines.ComponentCount);
            Assert.AreEqual(125 + (2 * engine.Mass), design.Mass);
        }

        [Test]
        public void AnUpToDateHullIsLeftAlone()
        {
            ShipDesign design = OldDesign("Large Freighter", 1, hull => { }, blueprint => { });

            Assert.IsFalse(design.RefreshHull(allComponents));
            Assert.AreEqual(125, design.Mass);
        }

        [Test]
        public void AHullComponentsXmlDoesNotKnowIsLeftAlone()
        {
            ShipDesign design = OldDesign("Large Freighter", 1, hull => { }, blueprint => { blueprint.Name = "Homemade Hull"; blueprint.Mass = 100; });

            Assert.IsFalse(design.RefreshHull(allComponents));
            design.Update();
            Assert.AreEqual(100, design.Mass);
        }

        [Test]
        public void ADesignBuiltOnTheSharedHullIsLeftAlone()
        {
            ShipDesign design = new ShipDesign(DesignKey(1));
            design.Name = "Shared";
            design.Blueprint = allComponents.Fetch("Fuel Transport");
            design.Update();

            Assert.IsFalse(design.RefreshHull(allComponents));
            Assert.AreEqual(750, design.FuelCapacity);
        }

        // ---------------------------------------------------------------------
        // Loading a game
        // ---------------------------------------------------------------------

        [Test]
        public void LoadingBringsADesignsHullUpToDate()
        {
            ShipDesign design = OldDesign("Large Freighter", 1, hull => { }, blueprint => blueprint.Mass = 100);
            AddDesign(design);

            EmpireData loaded = Reload(empire);

            Assert.AreEqual(125, loaded.Designs[design.Key].Mass);
        }

        [Test]
        public void LoadingTopsUpTheArmorOfShipsAlreadyBuilt()
        {
            ShipDesign design = OldDesign("Meta Morph", 1, hull => hull.ArmorStrength = 50, blueprint => { });
            AddDesign(design);
            Fleet fleet = MakeFleet(1, design, 2);
            Assert.AreEqual(100, fleet.Composition[design.Key].Armor, "two old Meta Morphs, undamaged");

            EmpireData loaded = Reload(empire);

            ShipToken token = loaded.OwnedFleets[fleet.Key].Composition[design.Key];
            Assert.AreEqual(500, loaded.Designs[design.Key].Armor);
            Assert.AreEqual(1000, token.Armor, 0.001);
            Assert.AreEqual(0, token.Damage, 0.001);
        }

        [Test]
        public void ADamagedShipKeepsItsShareOfDamage()
        {
            ShipDesign design = OldDesign("Meta Morph", 1, hull => hull.ArmorStrength = 50, blueprint => { });
            AddDesign(design);
            Fleet fleet = MakeFleet(1, design, 2);
            fleet.Composition[design.Key].Armor = 60;   // 40 % damage

            EmpireData loaded = Reload(empire);

            ShipToken token = loaded.OwnedFleets[fleet.Key].Composition[design.Key];
            Assert.AreEqual(600, token.Armor, 0.001);
            Assert.AreEqual(40, token.Damage, 0.001);
        }

        [Test]
        public void FuelOverTheNewTankIsLost()
        {
            ShipDesign design = OldDesign("Super Freighter", 1, hull => hull.FuelCapacity = 10000, blueprint => { });
            AddDesign(design);
            Fleet full = MakeFleet(1, design, 1);
            full.FuelAvailable = 10000;
            Fleet half = MakeFleet(2, design, 1);
            half.FuelAvailable = 5000;

            EmpireData loaded = Reload(empire);

            Assert.AreEqual(8000, loaded.OwnedFleets[full.Key].TotalFuelCapacity);
            Assert.AreEqual(8000, loaded.OwnedFleets[full.Key].FuelAvailable, 0.001);
            Assert.AreEqual(5000, loaded.OwnedFleets[half.Key].FuelAvailable, 0.001);
        }

        [Test]
        public void LoadingTwiceChangesNothingMore()
        {
            ShipDesign design = OldDesign("Meta Morph", 1, hull => hull.ArmorStrength = 50, blueprint => { });
            AddDesign(design);
            Fleet fleet = MakeFleet(1, design, 2);
            fleet.Composition[design.Key].Armor = 60;

            EmpireData twice = Reload(Reload(empire));

            Assert.AreEqual(600, twice.OwnedFleets[fleet.Key].Composition[design.Key].Armor, 0.001);
        }

        /// <summary>
        /// The server's own save, as the console loads it.
        /// </summary>
        [Test]
        public void TheServerLoadTopsUpArmorToo()
        {
            ShipDesign design = OldDesign("Meta Morph", 1, hull => hull.ArmorStrength = 50, blueprint => { });
            AddDesign(design);
            Fleet fleet = MakeFleet(1, design, 2);

            ServerData server = new SimpleServerData();
            server.AllEmpires.Add(empire.Id, empire);
            server.GameFolder = Path.GetTempPath();
            server.StatePathName = Path.GetTempFileName();
            try
            {
                server.ToXml();
                XmlDocument xmldoc = new XmlDocument();
                xmldoc.Load(server.StatePathName);

                ServerData loaded = new ServerData(xmldoc);

                EmpireData mine = loaded.AllEmpires[Me];
                Assert.AreEqual(500, mine.Designs[design.Key].Armor);
                Assert.AreEqual(1000, mine.OwnedFleets[fleet.Key].Composition[design.Key].Armor, 0.001);
            }
            finally
            {
                File.Delete(server.StatePathName);
            }
        }

        // ---------------------------------------------------------------------
        // Helpers
        // ---------------------------------------------------------------------

        private static long DesignKey(int id)
        {
            return ((long)Me << 32) | (uint)id;
        }

        /// <summary>
        /// A design on its own copy of a hull from components.xml, altered as an old save had it.
        /// </summary>
        private ShipDesign OldDesign(string hullName, int id, System.Action<Hull> oldHull, System.Action<Component> oldBlueprint)
        {
            Component real = allComponents.Fetch(hullName);
            Assert.IsNotNull(real, "components.xml has the " + hullName);
            Component blueprint = new Component(real);
            oldHull((Hull)blueprint.Properties["Hull"]);
            oldBlueprint(blueprint);

            ShipDesign design = new ShipDesign(DesignKey(id));
            design.Name = "Old " + hullName;
            design.Icon = new ShipIcon("Large_Freighter0000.png", null);   // saving a design writes its icon
            design.Blueprint = blueprint;
            design.Update();
            return design;
        }

        private void AddDesign(ShipDesign design)
        {
            empire.Designs.Add(design.Key, design);
        }

        private Fleet MakeFleet(uint id, ShipDesign design, int ships)
        {
            Fleet fleet = new Fleet("Fleet " + id, Me, id, new NovaPoint(Here));
            fleet.Composition.Add(design.Key, new ShipToken(design, ships));
            fleet.Waypoints.Add(new Waypoint { Position = new NovaPoint(Here), Destination = "Here", Task = new NoTask() });
            fleet.FuelAvailable = fleet.TotalFuelCapacity;
            empire.AddOrUpdateFleet(fleet);
            return fleet;
        }

        private static EmpireData Reload(EmpireData saved)
        {
            XmlDocument xmldoc = new XmlDocument();
            XmlElement element = saved.ToXml(xmldoc);
            xmldoc.AppendChild(element);
            return new EmpireData(element);
        }
    }
}
