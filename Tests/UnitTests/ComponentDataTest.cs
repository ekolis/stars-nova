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
    using Nova.Common;
    using Nova.Common.Components;

    using NUnit.Framework;

    /// <summary>
    /// Hull and part figures in components.xml, as Stars! has them.
    /// </summary>
    /// <remarks>
    /// Every row was checked against two sources: the original game's hull and part tables, and
    /// FreeStars (vkholodkov/freestars, GPL v2: rules/MyModRules.xml). Each row had one figure
    /// wrong in Nova; the comment beside it says which, and what Nova had.
    /// </remarks>
    [TestFixture]
    public class ComponentDataTest
    {
        private AllComponents allComponents;

        [OneTimeSetUp]
        public void LoadComponents()
        {
            allComponents = new AllComponents();
        }

        /// <summary>
        /// A hull's mass, cost (ironium, boranium, germanium, resources), fuel, cargo and armor.
        /// </summary>
        [TestCase("Small Freighter", 25, 12, 0, 17, 20, 130, 70, 25)]            // mass was 255
        [TestCase("Large Freighter", 125, 35, 0, 21, 100, 2600, 1200, 150)]      // mass was 100
        [TestCase("Super Freighter", 175, 45, 0, 21, 125, 8000, 3000, 400)]      // fuel was 10000
        [TestCase("Mini Miner", 80, 25, 0, 6, 50, 210, 0, 130)]                  // fuel was 21
        [TestCase("Meta Morph", 85, 50, 12, 12, 120, 700, 300, 500)]             // armor was 50
        [TestCase("Super Mine Layer", 30, 20, 3, 9, 30, 2200, 0, 1200)]          // ironium was 200
        public void HullFigures(string name, int mass, int ironium, int boranium, int germanium, int resources, int fuel, int cargo, int armor)
        {
            Component component = allComponents.Fetch(name);
            Assert.IsNotNull(component, "components.xml has the " + name);
            Assert.IsTrue(component.Properties.ContainsKey("Hull"), name + " is a hull");
            Hull hull = (Hull)component.Properties["Hull"];

            Assert.Multiple(() =>
            {
                Assert.AreEqual(mass, component.Mass, name + ": mass (kT)");
                AssertCost(component, ironium, boranium, germanium, resources);
                Assert.AreEqual(fuel, hull.FuelCapacity, name + ": fuel (mg)");
                Assert.AreEqual(cargo, hull.BaseCargo, name + ": cargo (kT)");
                Assert.AreEqual(armor, hull.ArmorStrength, name + ": armor");
            });
        }

        /// <summary>
        /// A part's mass and cost (ironium, boranium, germanium, resources).
        /// </summary>
        [TestCase("Maneuvering Jet", 5, 5, 0, 5, 10)]            // mass was 35
        [TestCase("Overthruster", 5, 10, 0, 8, 20)]              // mass was 35
        [TestCase("Beam Deflector", 1, 0, 0, 10, 8)]             // mass was 35
        [TestCase("Super Fuel Tank", 8, 8, 0, 0, 8)]             // mass was 25
        [TestCase("Anti-matter Generator", 10, 8, 3, 3, 10)]     // mass was 0
        public void PartFigures(string name, int mass, int ironium, int boranium, int germanium, int resources)
        {
            Component component = allComponents.Fetch(name);
            Assert.IsNotNull(component, "components.xml has the " + name);

            Assert.Multiple(() =>
            {
                Assert.AreEqual(mass, component.Mass, name + ": mass (kT)");
                AssertCost(component, ironium, boranium, germanium, resources);
            });
        }

        /// <summary>
        /// A design picks up a part's mass for every part fitted: a Super Freighter with two
        /// anti-matter generators weighs 175 + 2 x 10 kT. (Nova's generators weighed nothing.)
        /// </summary>
        [Test]
        public void ADesignWeighsItsGenerators()
        {
            Component hullComponent = new Component(allComponents.Fetch("Super Freighter"));
            Hull hull = (Hull)hullComponent.Properties["Hull"];
            Component generator = allComponents.Fetch("Anti-matter Generator");

            HullModule electrical = hull.Modules.Find(module => module.ComponentType.Contains("Electrical"));
            Assert.IsNotNull(electrical, "the Super Freighter has a slot that takes electrical parts");
            electrical.AllocatedComponent = generator;
            electrical.ComponentCount = 2;

            ShipDesign design = new ShipDesign(1);
            design.Name = "Generator Freighter";
            design.Blueprint = hullComponent;
            design.Update();

            Assert.AreEqual(175 + (2 * 10), design.Mass);
        }

        private static void AssertCost(Component component, int ironium, int boranium, int germanium, int resources)
        {
            Assert.AreEqual(ironium, component.Cost.Ironium, component.Name + ": ironium");
            Assert.AreEqual(boranium, component.Cost.Boranium, component.Name + ": boranium");
            Assert.AreEqual(germanium, component.Cost.Germanium, component.Name + ": germanium");
            Assert.AreEqual(resources, component.Cost.Energy, component.Name + ": resources");
        }
    }
}
