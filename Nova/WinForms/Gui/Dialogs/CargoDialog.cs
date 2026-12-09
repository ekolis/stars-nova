#region Copyright Notice
// ============================================================================
// Copyright (C) 2008 Ken Reed
// Copyright (C) 2009, 2010, 2011 stars-nova
//
// This file is part of Stars-Nova.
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

namespace Nova.ControlLibrary
{
    using System;
    using System.Collections.Generic;
    using System.Windows.Forms;

    using Nova.Client;
    using Nova.Common;
    using Nova.Common.Commands;
    using Nova.Common.Waypoints;

    /// <summary>
    /// A dialog for transferring cargo between a planet and a ship.
    /// </summary>
    public partial class CargoDialog : Form
    {
        private Fleet fleet;
        private Cargo fleetCargo;
        private Cargo starCargo;
        private ClientData clientData;
        private bool colonistsLocked; // at a planet that isn't yours: minerals only

        /// <summary>
        /// Initializes a new instance of the CargoDialog class.
        /// </summary>
        public CargoDialog(Fleet fleet, ClientData clientData)
        {
            InitializeComponent();
            cargoIron.ValueChanged += CargoIron_ValueChanged;
            cargoBoran.ValueChanged += CargoBoran_ValueChanged;
            cargoGerman.ValueChanged += CargoGermanium_ValueChanged;
            cargoColonistsInKilotons.ValueChanged += CargoColonists_ValueChanged;

            this.clientData = clientData; // SetTarget reads the empire

            SetTarget(fleet);
        }

        public void CargoIron_ValueChanged(int newValue)
        {
            if (fleetCargo.Mass - fleetCargo.Ironium + newValue > meterCargo.Maximum)
            {
                newValue = meterCargo.Maximum - fleetCargo.Mass + fleetCargo.Ironium;
            }

            int total = fleetCargo.Ironium + starCargo.Ironium;

            if (newValue > total)
            {
                newValue = total;
            }

            fleetCargo.Ironium = newValue;
            starCargo.Ironium = total - newValue;

            UpdateMeters();
        }

        public void CargoBoran_ValueChanged(int newValue)
        {
            if (fleetCargo.Mass - fleetCargo.Boranium + newValue > meterCargo.Maximum)
            {
                newValue = meterCargo.Maximum - fleetCargo.Mass + fleetCargo.Boranium;
            }

            int total = fleetCargo.Boranium + starCargo.Boranium;

            if (newValue > total)
            {
                newValue = total;
            }

            fleetCargo.Boranium = newValue;
            starCargo.Boranium = total - newValue;
            UpdateMeters();
        }

        public void CargoGermanium_ValueChanged(int newValue)
        {
            if (fleetCargo.Mass - fleetCargo.Germanium + newValue > meterCargo.Maximum)
            {
                newValue = meterCargo.Maximum - fleetCargo.Mass + fleetCargo.Germanium;
            }

            int total = fleetCargo.Germanium + starCargo.Germanium;

            if (newValue > total)
            {
                newValue = total;
            }

            fleetCargo.Germanium = newValue;
            starCargo.Germanium = total - newValue;
            UpdateMeters();
        }

        public void CargoColonists_ValueChanged(int newValue)
        {
            if (colonistsLocked)
            {
                newValue = fleetCargo.ColonistsInKilotons;
            }

            if (fleetCargo.Mass - fleetCargo.ColonistsInKilotons + newValue > meterCargo.Maximum)
            {
                newValue = meterCargo.Maximum - fleetCargo.Mass + fleetCargo.ColonistsInKilotons;
            }

            int total = fleetCargo.ColonistsInKilotons + starCargo.ColonistsInKilotons;

            if (newValue > total)
            {
                newValue = total;
            }

            fleetCargo.ColonistsInKilotons = newValue;
            starCargo.ColonistsInKilotons = total - newValue;
            UpdateMeters();
        }

        
        private void UpdateMeters()
        {
            cargoIron.Value = fleetCargo.Ironium;
            cargoBoran.Value = fleetCargo.Boranium;
            cargoGerman.Value = fleetCargo.Germanium;
            cargoColonistsInKilotons.Value = fleetCargo.ColonistsInKilotons;

            labelIron.Text = starCargo.Ironium + " kT";
            labelBoran.Text = starCargo.Boranium + " kT";
            labelGerman.Text = starCargo.Germanium + " kT";
            labelColonistsInKilotons.Text = starCargo.ColonistsInKilotons + " kT";

            meterCargo.CargoLevels = fleetCargo;
        }

        private void OkButton_Click(object sender, EventArgs e)
        {
            // The transfer happens at once, here and on the server as it reads the orders,
            // before any fleet moves. It used to be Load and Unload waypoint tasks added to the
            // end of the route, so a fleet that already had somewhere to go left without them.
            CargoTransferCommand.OrderWithPlanet(clientData.Commands, clientData.EmpireState, fleet, fleet.InOrbit, fleetCargo);
        }

        /// <summary>
        /// initialize the various fields in the dialog.
        /// </summary>
        /// <param name="targetFleet">The <see cref="Fleet"/> transferring cargo.</param>
        public void SetTarget(Fleet targetFleet)
        {
            fleet = targetFleet;                     
            fleetCargo = new Cargo(targetFleet.Cargo); // clone this so it can hold values in case we cancel
            starCargo = new Cargo();
            
            // The client has a Star only for its own planets; any other is its report.
            Star star = targetFleet.InOrbit as Star;
            StarIntel report = targetFleet.InOrbit as StarIntel;
            colonistsLocked = star == null;

            if (star != null)
            {
                starCargo.Ironium = star.ResourcesOnHand.Ironium;
                starCargo.Boranium =  star.ResourcesOnHand.Boranium;
                starCargo.Germanium =  star.ResourcesOnHand.Germanium;
                starCargo.ColonistsInKilotons = star.Colonists / Global.ColonistsPerKiloton;
            }
            else if (report != null && RemoteMiningTask.MayLoadAt(clientData.EmpireState, report))
            {
                // An uninhabited planet one of your fleets is remote mining: its minerals, as
                // the server reported them, may be loaded (as in Stars!).
                starCargo.Ironium = report.ResourcesOnHand.Ironium;
                starCargo.Boranium = report.ResourcesOnHand.Boranium;
                starCargo.Germanium = report.ResourcesOnHand.Germanium;
            }
            else
            {
                // Someone else's planet, or one none of your fleets is mining: nothing moves.
                cargoIron.Enabled = false;
                cargoBoran.Enabled = false;
                cargoGerman.Enabled = false;
            }

            cargoColonistsInKilotons.Enabled = !colonistsLocked;

            cargoIron.Maximum = targetFleet.TotalCargoCapacity;
            cargoBoran.Maximum = targetFleet.TotalCargoCapacity;
            cargoGerman.Maximum = targetFleet.TotalCargoCapacity;
            cargoColonistsInKilotons.Maximum = targetFleet.TotalCargoCapacity;

            meterCargo.Maximum = targetFleet.TotalCargoCapacity;

            UpdateMeters();
        }
    }
}
