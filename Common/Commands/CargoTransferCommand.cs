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
    using System;
    using System.Collections.Generic;
    using System.Globalization;
    using System.Xml;

    using Nova.Common.Waypoints;

    /// <summary>
    /// Move cargo between a fleet and the planet it orbits, or between two fleets in the same
    /// place, as ordered from the cargo dialogs.
    /// </summary>
    /// <remarks>
    /// This happens at once, as in Stars!: in the client as soon as the dialog closes, and on
    /// the server when the orders are read, before any fleet moves. The planet dialog used to
    /// add Load and Unload waypoint tasks to the end of the fleet's route, so a fleet that
    /// already had somewhere to go left first and never loaded. The fleet-to-fleet dialog
    /// changed the client's fleets and gave no order at all, so the server never heard of it.
    ///
    /// A planet the empire doesn't own: only minerals, only at an uninhabited planet, and only
    /// while one of the empire's fleets is remote mining it (RemoteMiningTask.MayLoadAt), as in
    /// Stars!. The client knows such a planet only by its report, so IsValid and ApplyToState
    /// go by the report's minerals; the server goes by the planet itself, with IsValidAt and
    /// ApplyAt (TurnGenerator.ParseCommands).
    /// </remarks>
    public class CargoTransferCommand : ICommand
    {
        /// <summary>
        /// The fleet the dialog was opened on.
        /// </summary>
        public long FleetKey { get; set; }

        /// <summary>
        /// For a planet transfer, the planet the fleet orbits. Null otherwise.
        /// </summary>
        public string StarName { get; set; }

        /// <summary>
        /// For a fleet-to-fleet transfer, the other fleet. 0 otherwise.
        /// </summary>
        public long OtherFleetKey { get; set; }

        /// <summary>
        /// The cargo moved onto the fleet, from the planet or the other fleet. A negative
        /// amount moves that much the other way.
        /// </summary>
        public Cargo ToFleet { get; set; }

        /// <summary>
        /// Fuel (mg) moved onto the fleet from the other fleet; negative moves it the other
        /// way. Always 0 for a planet.
        /// </summary>
        public int FuelToFleet { get; set; }

        /// <summary>
        /// Creates an empty transfer order.
        /// </summary>
        public CargoTransferCommand()
        {
            ToFleet = new Cargo();
        }

        /// <summary>
        /// Load: read a transfer order from XML.
        /// </summary>
        public CargoTransferCommand(XmlNode node) : this()
        {
            for (XmlNode subnode = node.FirstChild; subnode != null; subnode = subnode.NextSibling)
            {
                switch (subnode.Name.ToLower())
                {
                    case "fleetkey":
                        FleetKey = long.Parse(subnode.FirstChild.Value, NumberStyles.HexNumber);
                        break;

                    case "starname":
                        StarName = subnode.FirstChild.Value;
                        break;

                    case "otherfleetkey":
                        OtherFleetKey = long.Parse(subnode.FirstChild.Value, NumberStyles.HexNumber);
                        break;

                    case "cargo":
                        ToFleet = new Cargo(subnode);
                        break;

                    case "fueltofleet":
                        FuelToFleet = int.Parse(subnode.FirstChild.Value, CultureInfo.InvariantCulture);
                        break;
                }
            }
        }

        /// <summary>
        /// True if the order moves nothing.
        /// </summary>
        public bool IsEmpty
        {
            get
            {
                foreach (int amount in ToFleet.Commodities.Values)
                {
                    if (amount != 0)
                    {
                        return false;
                    }
                }

                return FuelToFleet == 0;
            }
        }

        /// <summary>
        /// The cargo dialog at a planet closed with OK: order the change and make it at once.
        /// </summary>
        /// <param name="commands">This turn's orders.</param>
        /// <param name="empire">The player's empire, changed at once.</param>
        /// <param name="fleet">The fleet the dialog was opened on.</param>
        /// <param name="planet">The planet it orbits: the Star if the empire owns it, otherwise
        /// the empire's report of it.</param>
        /// <param name="fleetCargoAfter">The fleet's cargo as the dialog left it.</param>
        /// <returns>The order given, or null if nothing moved or it can't be done.</returns>
        public static CargoTransferCommand OrderWithPlanet(Stack<ICommand> commands, EmpireData empire, Fleet fleet, Mappable planet, Cargo fleetCargoAfter)
        {
            if (planet == null)
            {
                return null;
            }

            CargoTransferCommand command = new CargoTransferCommand();
            command.FleetKey = fleet.Key;
            command.StarName = planet.Name;
            command.ToFleet = Difference(fleetCargoAfter, fleet.Cargo);

            return Give(commands, empire, command);
        }

        /// <summary>
        /// The fleet-to-fleet cargo dialog closed with OK: order the change and make it at once.
        /// </summary>
        /// <param name="commands">This turn's orders.</param>
        /// <param name="empire">The player's empire, changed at once.</param>
        /// <param name="fleet">The fleet the dialog was opened on (its left side).</param>
        /// <param name="other">The other fleet (its right side).</param>
        /// <param name="fleetCargoAfter">The fleet's cargo as the dialog left it.</param>
        /// <param name="fleetFuelAfter">The fleet's fuel as the dialog left it. The dialog
        /// counts whole mg, from the fleet's fuel rounded down.</param>
        /// <returns>The order given, or null if nothing moved or it can't be done.</returns>
        public static CargoTransferCommand OrderBetweenFleets(Stack<ICommand> commands, EmpireData empire, Fleet fleet, Fleet other, Cargo fleetCargoAfter, int fleetFuelAfter)
        {
            CargoTransferCommand command = new CargoTransferCommand();
            command.FleetKey = fleet.Key;
            command.OtherFleetKey = other.Key;
            command.ToFleet = Difference(fleetCargoAfter, fleet.Cargo);
            command.FuelToFleet = fleetFuelAfter - (int)fleet.FuelAvailable;

            return Give(commands, empire, command);
        }

        /// <inheritdoc />
        public bool IsValid(EmpireData empire)
        {
            Fleet fleet;
            if (ToFleet == null || !empire.OwnedFleets.TryGetValue(FleetKey, out fleet))
            {
                return false;
            }

            bool toPlanet = !string.IsNullOrEmpty(StarName);
            if (toPlanet == (OtherFleetKey != 0))
            {
                // One or the other.
                return false;
            }

            if (toPlanet && !empire.OwnedStars.Contains(StarName))
            {
                // A planet it doesn't own: one it is remote mining (see remarks), by its report.
                StarIntel report;
                return empire.StarReports.TryGetValue(StarName, out report)
                    && IsValidAtUninhabited(empire, fleet, report, report.ResourcesOnHand);
            }

            if (toPlanet)
            {
                // The empire's own planet, and only while orbiting it.
                if (FuelToFleet != 0)
                {
                    return false;
                }

                Star star = empire.OwnedStars[StarName];
                if (star.Position != fleet.Position)
                {
                    return false;
                }

                foreach (ResourceType kind in ToFleet.Commodities.Keys)
                {
                    if (fleet.Cargo[kind] + ToFleet[kind] < 0 || OnPlanet(star, kind) - ToFleet[kind] < 0)
                    {
                        return false;
                    }
                }

                return Fits(fleet, ToFleet);
            }

            Fleet other;
            if (OtherFleetKey == FleetKey ||
                !empire.OwnedFleets.TryGetValue(OtherFleetKey, out other) ||
                other.Position != fleet.Position)
            {
                return false;
            }

            Cargo toOther = Difference(new Cargo(), ToFleet);
            foreach (ResourceType kind in ToFleet.Commodities.Keys)
            {
                if (fleet.Cargo[kind] + ToFleet[kind] < 0 || other.Cargo[kind] + toOther[kind] < 0)
                {
                    return false;
                }
            }

            return Fits(fleet, ToFleet) && Fits(other, toOther);
        }

        /// <inheritdoc />
        public void ApplyToState(EmpireData empire)
        {
            if (!IsValid(empire))
            {
                return;
            }

            Fleet fleet = empire.OwnedFleets[FleetKey];
            fleet.Cargo.Add(ToFleet);

            if (!string.IsNullOrEmpty(StarName))
            {
                // A negative amount puts it on the planet.
                if (empire.OwnedStars.Contains(StarName))
                {
                    empire.OwnedStars[StarName].Remove(ToFleet);
                }
                else
                {
                    TakeMinerals(empire.StarReports[StarName].ResourcesOnHand);
                }

                return;
            }

            Fleet other = empire.OwnedFleets[OtherFleetKey];
            other.Cargo.Remove(ToFleet);

            // Fuel is kept to what there is and what fits, as the fleets' fuel isn't whole mg.
            double fuel = FuelToFleet;
            if (fuel > 0)
            {
                fuel = Math.Min(fuel, Math.Min(other.FuelAvailable, fleet.TotalFuelCapacity - fleet.FuelAvailable));
            }
            else
            {
                fuel = Math.Max(fuel, -Math.Min(fleet.FuelAvailable, other.TotalFuelCapacity - other.FuelAvailable));
            }

            if (fuel * FuelToFleet > 0)
            {
                fleet.FuelAvailable += fuel;
                other.FuelAvailable -= fuel;
            }
        }

        /// <summary>
        /// True for a planet transfer at a planet the empire doesn't own, which the server
        /// checks and makes with IsValidAt and ApplyAt.
        /// </summary>
        public bool IsAtPlanetNotOwned(EmpireData empire)
        {
            return !string.IsNullOrEmpty(StarName) && OtherFleetKey == 0 && !empire.OwnedStars.Contains(StarName);
        }

        /// <summary>
        /// The server's check of a transfer at a planet the empire doesn't own, against the
        /// planet itself: the empire's report may say more than is there now.
        /// </summary>
        public bool IsValidAt(EmpireData empire, Star star)
        {
            Fleet fleet;
            return star != null
                && ToFleet != null
                && IsAtPlanetNotOwned(empire)
                && star.Name == StarName
                && empire.OwnedFleets.TryGetValue(FleetKey, out fleet)
                && IsValidAtUninhabited(empire, fleet, star, star.ResourcesOnHand);
        }

        /// <summary>
        /// The server makes a transfer at a planet the empire doesn't own, if it is valid.
        /// </summary>
        public void ApplyAt(EmpireData empire, Star star)
        {
            if (!IsValidAt(empire, star))
            {
                return;
            }

            empire.OwnedFleets[FleetKey].Cargo.Add(ToFleet);
            TakeMinerals(star.ResourcesOnHand);
        }

        /// <summary>
        /// Save: Serialize this command to an <see cref="XmlElement"/>.
        /// </summary>
        /// <param name="xmldoc">The parent <see cref="XmlDocument"/>.</param>
        /// <returns>An <see cref="XmlElement"/> representation of the command.</returns>
        public XmlElement ToXml(XmlDocument xmldoc)
        {
            XmlElement xmlelCom = xmldoc.CreateElement("Command");
            xmlelCom.SetAttribute("Type", "CargoTransfer");
            Global.SaveData(xmldoc, xmlelCom, "FleetKey", FleetKey.ToString("X"));
            if (!string.IsNullOrEmpty(StarName))
            {
                Global.SaveData(xmldoc, xmlelCom, "StarName", StarName);
            }

            if (OtherFleetKey != 0)
            {
                Global.SaveData(xmldoc, xmlelCom, "OtherFleetKey", OtherFleetKey.ToString("X"));
            }

            xmlelCom.AppendChild(ToFleet.ToXml(xmldoc));
            Global.SaveData(xmldoc, xmlelCom, "FuelToFleet", FuelToFleet.ToString(CultureInfo.InvariantCulture));

            return xmlelCom;
        }

        /// <summary>
        /// Push the order and apply it, if it moves something and can be done.
        /// </summary>
        private static CargoTransferCommand Give(Stack<ICommand> commands, EmpireData empire, CargoTransferCommand command)
        {
            if (command.IsEmpty || !command.IsValid(empire))
            {
                return null;
            }

            commands.Push(command);
            command.ApplyToState(empire);
            return command;
        }

        /// <summary>
        /// A transfer at a planet the empire doesn't own (see remarks): minerals only, both
        /// ways, no fuel, and no more than the planet's minerals (as given) or the fleet holds.
        /// </summary>
        private bool IsValidAtUninhabited(EmpireData empire, Fleet fleet, Mappable planet, Resources onPlanet)
        {
            if (FuelToFleet != 0 || onPlanet == null || planet.Position != fleet.Position || !RemoteMiningTask.MayLoadAt(empire, planet))
            {
                return false;
            }

            foreach (ResourceType kind in ToFleet.Commodities.Keys)
            {
                int amount = ToFleet[kind];
                if (amount == 0)
                {
                    continue;
                }

                if (!IsMineral(kind) || fleet.Cargo[kind] + amount < 0 || Mineral(onPlanet, kind) - amount < 0)
                {
                    return false;
                }
            }

            return Fits(fleet, ToFleet);
        }

        /// <summary>
        /// Takes the order's minerals off a planet that isn't the empire's (or puts them down,
        /// for a negative amount).
        /// </summary>
        private void TakeMinerals(Resources onPlanet)
        {
            onPlanet.Ironium -= ToFleet.Ironium;
            onPlanet.Boranium -= ToFleet.Boranium;
            onPlanet.Germanium -= ToFleet.Germanium;
        }

        private static bool IsMineral(ResourceType kind)
        {
            return kind == ResourceType.Ironium || kind == ResourceType.Boranium || kind == ResourceType.Germanium;
        }

        private static int Mineral(Resources minerals, ResourceType kind)
        {
            switch (kind)
            {
                case ResourceType.Ironium:
                    return minerals.Ironium;
                case ResourceType.Boranium:
                    return minerals.Boranium;
                case ResourceType.Germanium:
                    return minerals.Germanium;
                default:
                    return 0;
            }
        }

        /// <summary>
        /// How much of a commodity the planet has to give, in kT.
        /// </summary>
        private static int OnPlanet(Star star, ResourceType kind)
        {
            switch (kind)
            {
                case ResourceType.Ironium:
                    return star.ResourcesOnHand.Ironium;
                case ResourceType.Boranium:
                    return star.ResourcesOnHand.Boranium;
                case ResourceType.Germanium:
                    return star.ResourcesOnHand.Germanium;
                case ResourceType.ColonistsInKilotons:
                    return star.Colonists / Global.ColonistsPerKiloton;
                default:
                    return 0;
            }
        }

        /// <summary>
        /// True if the fleet's hold takes the change: within its capacity, or no fuller than
        /// it was (so a fleet already over capacity can still unload).
        /// </summary>
        private static bool Fits(Fleet fleet, Cargo change)
        {
            int massAfter = fleet.Cargo.Mass + change.Mass;
            return massAfter <= fleet.TotalCargoCapacity || change.Mass <= 0;
        }

        /// <summary>
        /// a - b, commodity by commodity.
        /// </summary>
        private static Cargo Difference(Cargo a, Cargo b)
        {
            Cargo difference = new Cargo(a);
            difference.Remove(b);
            return difference;
        }
    }
}
