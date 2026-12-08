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
    using System.Collections.Generic;

    using Nova.Common;
    using Nova.Common.Components;
    using Nova.Common.DataStructures;
    using Nova.Common.Waypoints;
    using Nova.Server;

    /// <summary>
    /// Set-up shared by the minefield hit tests: one empire that owns the fields, another
    /// that flies the fleets, and plain ships with a chosen armor, shield and engines.
    /// </summary>
    public class MinefieldScenario
    {
        /// <summary>The empire that owns the minefields.</summary>
        public const ushort Layer = 1;

        /// <summary>The empire whose fleets fly into them.</summary>
        public const ushort Flier = 2;

        public MinefieldScenario()
        {
            LayerEmpire = new EmpireData();
            LayerEmpire.Id = Layer;
            FlierEmpire = new EmpireData();
            FlierEmpire.Id = Flier;

            Server = new SimpleServerData();
            Server.AllEmpires.Add(LayerEmpire.Id, LayerEmpire);
            Server.AllEmpires.Add(FlierEmpire.Id, FlierEmpire);
        }

        public ServerData Server { get; private set; }

        public EmpireData LayerEmpire { get; private set; }

        public EmpireData FlierEmpire { get; private set; }

        /// <summary>
        /// The safe speed Nova's mine layers give each kind of field.
        /// </summary>
        public static int SafeSpeedOf(MineType kind)
        {
            switch (kind)
            {
                case MineType.Heavy:
                    return 6;
                case MineType.SpeedTrap:
                    return 5;
                default:
                    return 4;
            }
        }

        /// <summary>
        /// A field of the Layer empire's, unless another owner is given.
        /// </summary>
        public Minefield AddField(NovaPoint centre, int mines, MineType kind, ushort owner = Layer)
        {
            Minefield field = new Minefield();
            field.Owner = owner;
            field.Id = (uint)(Server.AllMinefields.Count + 1);
            field.Position = new NovaPoint(centre);
            field.NumberOfMines = mines;
            field.MineType = kind;
            field.SafeSpeed = SafeSpeedOf(kind);
            Server.AllMinefields.Add(field.Key, field);
            return field;
        }

        public void AddStar(string name, NovaPoint at)
        {
            Star star = new Star();
            star.Name = name;
            star.Position = new NovaPoint(at);
            Server.AllStars.Add(star.Key, star);
        }

        /// <summary>
        /// A ship with the given armor and shield, and engines that burn no fuel. They are ram
        /// scoops if asked.
        /// </summary>
        public static ShipDesign MakeDesign(long key, int armor, int shield = 0, int engines = 1, bool ramScoop = false)
        {
            Hull hull = new Hull();
            hull.Modules = new List<HullModule>();
            hull.ArmorStrength = armor;
            hull.FuelCapacity = 200;

            Engine drive = new Engine();
            drive.RamScoop = ramScoop;
            Component engine = new Component();
            engine.Name = ramScoop ? "Test Scoop" : "Test Drive";
            engine.Type = ItemType.Engine;
            engine.Properties.Add("Engine", drive);
            HullModule engineBay = new HullModule();
            engineBay.ComponentType = "Engine";
            engineBay.AllocatedComponent = engine;
            engineBay.ComponentCount = engines;
            engineBay.ComponentMaximum = engines;
            hull.Modules.Add(engineBay);

            if (shield > 0)
            {
                // Fitted as a part: ShipDesign.Update counts a property on the hull itself twice.
                Component shieldPart = new Component();
                shieldPart.Name = "Test Shield";
                shieldPart.Properties.Add("Shield", new IntegerProperty(shield));
                HullModule shieldBay = new HullModule();
                shieldBay.ComponentType = "Shield";
                shieldBay.AllocatedComponent = shieldPart;
                shieldBay.ComponentCount = 1;
                hull.Modules.Add(shieldBay);
            }

            ShipDesign design = new ShipDesign(key);
            design.Name = "Design " + key;
            design.Blueprint = new Component();
            design.Blueprint.Properties.Add("Hull", hull);

            design.Update();
            return design;
        }

        /// <summary>
        /// A fleet of the Flier empire's, sitting at a point (its only waypoint is there).
        /// </summary>
        public Fleet MakeFleet(uint id, NovaPoint at, params ShipToken[] tokens)
        {
            Fleet fleet = new Fleet("Flier " + id, Flier, id, new NovaPoint(at));
            foreach (ShipToken token in tokens)
            {
                fleet.Composition.Add(token.Key, token);
            }
            fleet.Waypoints.Add(new Waypoint { Position = new NovaPoint(at), Destination = "Here", Task = new NoTask() });
            FlierEmpire.AddOrUpdateFleet(fleet);
            return fleet;
        }
    }

    /// <summary>
    /// Dice that give the rolls they are told to, then keep giving the last one, and count
    /// how many times they were rolled.
    /// </summary>
    public class ScriptedRandom : Random
    {
        private readonly Queue<double> rolls;
        private readonly double last;

        public ScriptedRandom(params double[] rolls)
        {
            this.rolls = new Queue<double>(rolls);
            last = rolls.Length > 0 ? rolls[rolls.Length - 1] : 0;
        }

        public int Rolls { get; private set; }

        public override double NextDouble()
        {
            Rolls++;
            return rolls.Count > 0 ? rolls.Dequeue() : last;
        }
    }
}
