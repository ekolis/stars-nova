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
            int weapons = design.Weapons.Count;
            int bombInstallations = design.ConventionalBombs.Installations;
            int mineLayerRate = design.StandardMines.LayerRate;

            design.Update();

            Assert.AreEqual(weapons, design.Weapons.Count, "weapons double-counted after the second Update()");
            Assert.AreEqual(bombInstallations, design.ConventionalBombs.Installations, "bombs double-counted after the second Update()");
            Assert.AreEqual(mineLayerRate, design.StandardMines.LayerRate, "mine layers double-counted after the second Update()");
        }

        private Component MakeBlueprint()
        {
            Component blueprint = new Component();

            Hull hull = new Hull();
            hull.Modules = new List<HullModule>();
            blueprint.Properties.Add("Hull", hull);
            blueprint.Properties.Add("Weapon", new Weapon { Power = 100, Range = 3, Initiative = 1, Accuracy = 90 });
            blueprint.Properties.Add("Bomb", new Bomb(10, 0.1, 100, false));
            blueprint.Properties.Add("Mine Layer", new MineLayer());

            return blueprint;
        }
    }
}
