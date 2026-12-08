using System.Collections.Generic;

using Nova.Common;
using Nova.Common.Components;

using NUnit.Framework;

namespace Nova.Tests.UnitTests
{
    [TestFixture]
    public class ShipDesignTest
    {
        /// <summary>
        /// ShipDesign.Update() must be idempotent: calling it more than once must not
        /// accumulate weapons, bombs, or mine layers. Regression test for the double-count
        /// bug (Update() used to add to the previous totals instead of resetting them).
        /// </summary>
        [Test]
        public void UpdateIsIdempotent()
        {
            ShipDesign design = new ShipDesign(1);
            design.Blueprint = MakeBlueprint();

            design.Update();
            Assert.AreEqual(1, design.Weapons.Count, "expected one weapon after the first Update()");
            Assert.AreEqual(StandardLayerRate, design.StandardMines.LayerRate, "expected exactly the fitted mine layer's rate after the first Update()");
            int weapons = design.Weapons.Count;
            int bombInstallations = design.ConventionalBombs.Installations;

            design.Update();

            Assert.AreEqual(weapons, design.Weapons.Count, "weapons double-counted after the second Update()");
            Assert.AreEqual(bombInstallations, design.ConventionalBombs.Installations, "bombs double-counted after the second Update()");
            Assert.AreEqual(StandardLayerRate, design.StandardMines.LayerRate, "mine layers double-counted after the second Update()");
        }

        /// <summary>
        /// A design with no mine layer must not be able to lay mines. (A plain MineLayer
        /// defaults to a laying rate of 50, and the totals used to start from one.)
        /// </summary>
        [Test]
        public void NoMineLayerMeansNoMines()
        {
            ShipDesign design = new ShipDesign(1);
            design.Blueprint = new Component();
            design.Blueprint.Properties.Add("Hull", MakeHull());

            Assert.AreEqual(0, design.MineCount, "a design with no mine layer laid mines");
            Assert.AreEqual(0, design.HeavyMines.LayerRate);
            Assert.AreEqual(0, design.SpeedBumbMines.LayerRate);
        }

        /// <summary>
        /// Heavy mine layers must add up into the heavy total, keeping their own stats, and
        /// must not leak into the standard total. (They used to be added to a standard-mine
        /// starting value, which MineLayer refuses with an error dialog.)
        /// </summary>
        [Test]
        public void HeavyMineLayerCountsAsHeavyMines()
        {
            ShipDesign design = new ShipDesign(1);
            design.Blueprint = new Component();
            design.Blueprint.Properties.Add("Hull", MakeHull());
            design.Blueprint.Properties.Add("Mine Layer", new MineLayer { LayerRate = 40, HitChance = MineLayer.HeavyHitChance, SafeSpeed = 6 });

            design.Update();

            Assert.AreEqual(40, design.HeavyMines.LayerRate);
            Assert.AreEqual(MineLayer.HeavyHitChance, design.HeavyMines.HitChance);
            Assert.AreEqual(6, design.HeavyMines.SafeSpeed, "the heavy total lost the layer's safe speed");
            Assert.AreEqual(0, design.StandardMines.LayerRate, "heavy mines leaked into the standard total");
        }

        /// <summary>
        /// Every part in a slot counts towards the design's mass and cost, as it does towards
        /// its armor, scanners and mines. Update used to add each slot's part once, so a slot
        /// of three parts cost and weighed as one (in the queue, fuel use and dock checks),
        /// while the ship designer's own totals counted all three.
        /// </summary>
        [Test]
        public void EveryPartInASlotCountsTowardsMassAndCost()
        {
            Component part = new Component();
            part.Name = "Test Part";
            part.Mass = 10;
            part.Cost = new Resources(1, 2, 3, 4);

            Hull hull = MakeHull();
            hull.Modules.Add(new HullModule { AllocatedComponent = part, ComponentCount = 3, ComponentMaximum = 3, ComponentType = "General Purpose" });

            ShipDesign design = new ShipDesign(1);
            design.Blueprint = new Component();
            design.Blueprint.Mass = 8;
            design.Blueprint.Cost = new Resources(4, 2, 4, 12);
            design.Blueprint.Properties.Add("Hull", hull);

            design.Update();
            design.Update();

            Assert.AreEqual(8 + (3 * 10), design.Mass, "hull plus three parts");
            AssertCost(new Resources(4 + 3, 2 + 6, 4 + 9, 12 + 12), design.Cost, "hull plus three parts");
        }

        /// <summary>
        /// Matthew's Frigate Mine Layer, from components.xml: a Frigate (8 kT) with a
        /// Trans-Galactic Fuel Scoop, two Tritanium, three Mine Dispenser 80s and two Ferret
        /// Scanners. Counting every part, it weighs 243 kT and costs 317 resources. Nova used
        /// to say 120 kT and 141.
        /// </summary>
        [Test]
        public void TheFrigateMineLayerCostsAllItsParts()
        {
            AllComponents allComponents = new AllComponents();
            Component frigate = allComponents.Fetch("Frigate");
            Assert.IsNotNull(frigate, "components.xml has the Frigate");

            foreach (HullModule module in ((Hull)frigate.Properties["Hull"]).Modules)
            {
                switch (module.ComponentType)
                {
                    case "Engine":
                        module.AllocatedComponent = allComponents.Fetch("Trans-Galactic Fuel Scoop");
                        break;
                    case "Shield or Armor":
                        module.AllocatedComponent = allComponents.Fetch("Tritanium");
                        break;
                    case "General Purpose":
                        module.AllocatedComponent = allComponents.Fetch("Mine Dispenser 80");
                        break;
                    case "Scanner":
                        module.AllocatedComponent = allComponents.Fetch("Ferret Scanner");
                        break;
                }

                Assert.IsNotNull(module.AllocatedComponent, "components.xml has the part for the " + module.ComponentType + " slot");
                module.ComponentCount = module.ComponentMaximum;
            }

            ShipDesign design = new ShipDesign(0x10000000B);
            design.Blueprint = frigate;
            design.Update();

            Assert.AreEqual(243, design.Mass, "8 + 19 + 2 x 60 + 3 x 30 + 2 x 3");
            AssertCost(new Resources(29, 48, 62, 317), design.Cost, "every part counted");
        }

        private static void AssertCost(Resources expected, Resources actual, string what)
        {
            Assert.AreEqual(expected.Ironium, actual.Ironium, what + ": ironium");
            Assert.AreEqual(expected.Boranium, actual.Boranium, what + ": boranium");
            Assert.AreEqual(expected.Germanium, actual.Germanium, what + ": germanium");
            Assert.AreEqual(expected.Energy, actual.Energy, what + ": resources");
        }

        private const int StandardLayerRate = 30; // deliberately not MineLayer's default of 50

        private Component MakeBlueprint()
        {
            Component blueprint = new Component();

            blueprint.Properties.Add("Hull", MakeHull());
            blueprint.Properties.Add("Weapon", new Weapon { Power = 100, Range = 3, Initiative = 1, Accuracy = 90 });
            blueprint.Properties.Add("Bomb", new Bomb(10, 0.1, 100, false));
            blueprint.Properties.Add("Mine Layer", new MineLayer { LayerRate = StandardLayerRate });

            return blueprint;
        }

        private static Hull MakeHull()
        {
            Hull hull = new Hull();
            hull.Modules = new List<HullModule>();
            return hull;
        }
    }
}
