using System.Collections.Generic;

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
