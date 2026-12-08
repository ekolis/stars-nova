#region Copyright Notice
// ============================================================================
// Copyright (C) 2008 Ken Reed
// Copyright (C) 2009-2012 The Stars-Nova Project.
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

namespace Nova.WinForms.Gui
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using System.Windows.Forms;

    using Nova.Client;
    using Nova.Common;
    using Nova.Common.Commands;
    using Nova.Common.Waypoints;
    using Nova.ControlLibrary;
    using Nova.WinForms.Gui.Dialogs;
    using Common.DataStructures;

    /// <Summary>
    /// Ship Detail display panel.
    /// </Summary>
    public partial class FleetDetail : System.Windows.Forms.UserControl
    {
        private readonly EmpireData empireState;
        private ClientData clientData;
        private Stack<ICommand> commands;

        private Fleet selectedFleet;
        private Dictionary<long, Fleet> fleetsAtLocation = new Dictionary<long, Fleet>();


        /// <summary>
        /// Signals that the Fleet being displayed has changed.
        /// </summary>
        public event EventHandler<SelectionArgs> FleetSelectionChanged;

        /// <Summary>
        /// This event should be fired when a waypoint is deleted,
        /// so the StarMap updates right away.
        /// </Summary>
        public event EventHandler StarmapChanged;


        /// <Summary>
        /// Property to set or get the fleet currently being displayed.
        /// </Summary>
        public Fleet Value
        {
            set
            {
                if (value != null)
                {
                    SetFleetDetails(value);
                }
            }
            get
            {
                return selectedFleet;
            }
        }


        /// <Summary>
        /// Initializes a new instance of the FleetDetail class.
        /// </Summary>
        public FleetDetail(ClientData clientState)
        {
            this.clientData = clientState;
            this.empireState = clientState.EmpireState;
            this.commands = clientState.Commands;

            InitializeComponent();
        }

        /// <Summary>
        /// Called when the warp factor slider is moved.
        /// </Summary>
        /// <param name="sender">The source of the event.</param>
        /// <param name="e">A <see cref="EventArgs"/> that contains the event data.</param>
        private void WaypointSpeedChanged(object sender, System.EventArgs e)
        {
            warpText.Text = "Warp " + warpFactor.Value.ToString(System.Globalization.CultureInfo.InvariantCulture);

            if (wayPoints.SelectedItems.Count > 0)
            {
                int index = wayPoints.SelectedIndices[0];

                Waypoint editedWaypoint = new Waypoint();

                editedWaypoint.Destination = selectedFleet.Waypoints[index].Destination;
                editedWaypoint.Position = selectedFleet.Waypoints[index].Position;
                editedWaypoint.Task = selectedFleet.Waypoints[index].Task;

                editedWaypoint.WarpFactor = warpFactor.Value;

                WaypointCommand command = new WaypointCommand(CommandMode.Edit, editedWaypoint, selectedFleet.Key, index);

                // Minimizing clutter. If the last command (at all) was a speed/task change for this same waypoint,
                // then just use that instead of adding a potentialy huge pile of speed edits.

                if (commands.Count > 0)
                {
                    ICommand lastCommand = commands.Peek();

                    // Make sure it's the same waypoint except for speed/task, and that it's not a freshly added
                    // waypoint.
                    if (lastCommand is WaypointCommand && (lastCommand as WaypointCommand).Waypoint != null)
                    {
                        if ((lastCommand as WaypointCommand).Waypoint.Destination == editedWaypoint.Destination &&
                            (lastCommand as WaypointCommand).Waypoint.Position == editedWaypoint.Position &&
                            (lastCommand as WaypointCommand).Mode != CommandMode.Add)
                        {
                            // Discard it.
                            commands.Pop();
                        }
                    }
                }

                commands.Push(command);

                if (command.IsValid(empireState))
                {
                    command.ApplyToState(empireState);
                }

                DisplayLegDetails(index);
            }
        }

        /// <Summary>
        /// On a waypoint being selected update the speed and tasks controls to
        /// reflect the values of the selected waypoint.
        /// </Summary>
        /// <param name="sender">The source of the event.</param>
        /// <param name="e">A <see cref="EventArgs"/> that contains the event data.</param>
        private void WaypointSelection(object sender, System.EventArgs e)
        {
            if (wayPoints.SelectedItems.Count <= 0)
            {
                return;
            }

            int index = wayPoints.SelectedIndices[0];
            DisplayLegDetails(index);
        }

        /// <Summary>
        /// Cargo button pressed. Pop up the cargo transfer dialog.
        /// </Summary>
        /// <param name="sender">The source of the event.</param>
        /// <param name="e">A <see cref="EventArgs"/> that contains the event data.</param>
        private void CargoButton_Click(object sender, System.EventArgs e)
        {
            try
            {
                using (CargoDialog cargoDialog = new CargoDialog(selectedFleet, clientData))
                {
                    cargoDialog.ShowDialog();
                    UpdateCargoMeters();
                    Invalidate();
                }

                meterCargo.CargoLevels = selectedFleet.Cargo;
            }
            catch
            {
                Report.Debug("FleetDetail.cs : CargoButton_Click() - Failed to open cargo dialog.");
            }
        }

        /// <Summary>
        /// Catch the backspace key to delete a fleet waypoint.
        /// </Summary>
        /// <param name="sender">The source of the event.</param>
        /// <param name="e">A <see cref="EventArgs"/> that contains the event data.</param>
        private void OnKeyPress(object sender, KeyPressEventArgs e)
        {
            if (wayPoints.SelectedItems.Count <= 0)
            {
                return;
            }

            int index = wayPoints.SelectedIndices[0];

            // backspace
            if (index == 0 || !(e.KeyChar == (char)8))
            {
                return;
            }

            WaypointCommand command = new WaypointCommand(CommandMode.Delete, selectedFleet.Key, index);

            commands.Push(command);

            if (command.IsValid(empireState))
            {
                command.ApplyToState(empireState);
            }

            // Refresh the waypoint list on the GUI.
            UpdateWaypointList(this, new EventArgs());

            if (StarmapChanged != null)
            {
                OnStarmapChanged(EventArgs.Empty);
            }
        }

        /// <Summary>
        /// Process the delete key to delete a fleet waypoint.
        /// </Summary>
        /// <param name="sender">The source of the event.</param>
        /// <param name="e">A <see cref="EventArgs"/> that contains the event data.</param>
        private void OnKeyDown(object sender, KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Delete)
            {
                int index = wayPoints.SelectedIndices[0];
                if (index > 0)
                {
                    WaypointCommand command = new WaypointCommand(CommandMode.Delete, selectedFleet.Key, index);

                    commands.Push(command);

                    if (command.IsValid(empireState))
                    {
                        command.ApplyToState(empireState);
                    }

                    // Refresh the waypoint list on the GUI.
                    UpdateWaypointList(this, new EventArgs());

                    if (StarmapChanged != null)
                    {
                        OnStarmapChanged(EventArgs.Empty);
                    }
                }
                e.Handled = true;
            }
        }

        /// <Summary>
        /// If a waypoint task changes, and a waypoint is selected, change the task at
        /// that waypoint.
        /// </Summary>
        /// <param name="sender">The source of the event.</param>
        /// <param name="e">A <see cref="EventArgs"/> that contains the event data.</param>
        private void WaypointTaskChanged(object sender, EventArgs e)
        {
            if (wayPoints.SelectedItems.Count <= 0)
            {
                return;
            }

            int index = wayPoints.SelectedIndices[0];

            Waypoint waypoint = selectedFleet.Waypoints[index];

            Waypoint editedWaypoint = new Waypoint();

            editedWaypoint.Destination = selectedFleet.Waypoints[index].Destination;
            editedWaypoint.Position = selectedFleet.Waypoints[index].Position;
            editedWaypoint.WarpFactor = selectedFleet.Waypoints[index].WarpFactor;

            editedWaypoint.LoadTask(WaypointTasks.Text, null);

            WaypointCommand command = new WaypointCommand(CommandMode.Edit, editedWaypoint, selectedFleet.Key, index);

            // Minimizing clutter. If the last command was a speed/task change for this same waypoint,
            // then just use that instead of adding a potentialy huge pile of task edits.
            if (commands.Count > 0)
            {
                ICommand lastCommand = commands.Peek();

                // Make sure it's the same waypoint except for speed/task, and that it's not a freshly added
                // waypoint.
                if (lastCommand is WaypointCommand && (lastCommand as WaypointCommand).Waypoint != null)
                {
                    if ((lastCommand as WaypointCommand).Waypoint.Destination == editedWaypoint.Destination &&
                        (lastCommand as WaypointCommand).Waypoint.Position == editedWaypoint.Position &&
                        (lastCommand as WaypointCommand).Mode != CommandMode.Add)
                    {
                        // Discard it.
                        commands.Pop();
                    }
                }
            }
            commands.Push(command);

            if (command.IsValid(empireState))
            {
                command.ApplyToState(empireState);
            }
        }

        /// <Summary>
        /// The manage fleet button has been pressed.
        /// </Summary>
        /// <param name="sender">The source of the event.</param>
        /// <param name="e">A <see cref="EventArgs"/> that contains the event data.</param>
        private void SplitFleetClick(object sender, EventArgs e)
        {
            DoSplitMerge(null);
        }

        /// <Summary>
        /// Process the Next button being pressed.
        /// </Summary>
        /// <param name="sender">The source of the event.</param>
        /// <param name="e">A <see cref="EventArgs"/> that contains the event data.</param>
        private void NextFleet_Click(object sender, System.EventArgs e)
        {
            ShowNeighbouringFleet(+1);
        }


        /// <Summary>
        /// Process the previous button being pressed.
        /// </Summary>
        /// <param name="sender">The source of the event.</param>
        /// <param name="e">A <see cref="EventArgs"/> that contains the event data.</param>
        private void PreviousFleet_Click(object sender, EventArgs e)
        {
            ShowNeighbouringFleet(-1);
        }

        /// <Summary>
        /// Show the next (+1) or previous (-1) owned fleet.
        /// </Summary>
        /// <remarks>
        /// The fleet on show may no longer be owned (a merge or split can just have removed
        /// it), so it is not looked up in OwnedFleets by key: FleetList finds a neighbour
        /// for it either way.
        /// </remarks>
        private void ShowNeighbouringFleet(int direction)
        {
            FleetList fleets = empireState.OwnedFleets;
            bool showingOwnedFleet = selectedFleet != null && fleets.ContainsKey(selectedFleet.Key);

            if (fleets.Count == 0 || (showingOwnedFleet && fleets.Count == 1))
            {
                previousFleet.Enabled = false;
                nextFleet.Enabled = false;
                return;
            }

            previousFleet.Enabled = true;
            nextFleet.Enabled = true;

            if (selectedFleet == null)
            {
                selectedFleet = fleets.Values.First();
            }
            else
            {
                selectedFleet = direction > 0 ? fleets.GetNext(selectedFleet) : fleets.GetPrevious(selectedFleet);
            }

            // Signal the change.
            OnFleetSelectionChanged(new SelectionArgs(selectedFleet));
        }

        /// <Summary>
        /// If there is another waypoint before the selected one, display the fuel,
        /// time, etc. required for this leg.
        /// </Summary>
        /// <param name="index">Index of the waypoint to display.</param>
        private void DisplayLegDetails(int index)
        {
            Waypoint thisWaypoint = selectedFleet.Waypoints[index];

            WaypointTasks.Text = thisWaypoint.Task.Name;

            if (selectedFleet.Waypoints.Count == 1)
            {
                thisWaypoint.WarpFactor = 0;
            }

            selectedFleet.Waypoints[index] = thisWaypoint;
            warpFactor.Value = thisWaypoint.WarpFactor;
            warpText.Text = "Warp " + thisWaypoint.WarpFactor;

            if (index > 0 && thisWaypoint.WarpFactor > 0)
            {
                Waypoint from = selectedFleet.Waypoints[index - 1];
                Waypoint to = selectedFleet.Waypoints[index];
                double distance = PointUtilities.Distance(from.Position, to.Position);

                double time = distance / (to.WarpFactor * to.WarpFactor);

                double fuelUsed = selectedFleet.FuelConsumption(to.WarpFactor, empireState.Race)

                                * time;

                legDistance.Text = string.Format("{0}", distance.ToString("f1"));
                legFuel.Text = string.Format("{0}", fuelUsed.ToString("f1"));
                legTime.Text = string.Format("{0}", time.ToString("f1"));
            }
            else
            {
                legDistance.Text = "0";
                legFuel.Text = "0";
                legTime.Text = "0";
            }

            Waypoint previous = null;
            double fuelRequired = 0;

            // Sum up the total fuel required for all waypoints in the current
            // route (as long as there is more than one waypoint).

            foreach (Waypoint waypoint in selectedFleet.Waypoints)
            {
                if (previous != null && waypoint.WarpFactor > 0)
                {
                    double distance = PointUtilities.Distance(waypoint.Position, previous.Position);
                    int warp = waypoint.WarpFactor;
                    double speed = warp * warp;
                    double travelTime = distance / speed;

                    fuelRequired += selectedFleet.FuelConsumption(warp, empireState.Race) * travelTime;
                }
                previous = waypoint;
            }

            System.Drawing.Color color = fuelRequired > selectedFleet.FuelAvailable ? System.Drawing.Color.Red : System.Drawing.Color.Black;
            routeFuelUse.ForeColor = color;
            label3.ForeColor = color;
            label5.ForeColor = color;

            routeFuelUse.Text = fuelRequired.ToString("f1");
        }

        /// <Summary>
        /// Set up all the display controls to reflect the selected fleet
        /// </Summary>
        /// <param name="fleet">The selected fleet.</param>
        private void SetFleetDetails(Fleet selectedFleet)
        {
            if (selectedFleet == null)
            {
                return;
            }

            this.selectedFleet = selectedFleet;

            if (empireState.OwnedFleets.Count > 1)
            {
                previousFleet.Enabled = true;
                nextFleet.Enabled = true;
            }
            else
            {
                previousFleet.Enabled = false;
                nextFleet.Enabled = false;
            }

            groupFleetSelection.Text = "Fleet " + selectedFleet.Name;

            fleetComposition.Items.Clear();
            fleetComposition.ShowItemToolTips = true;

            foreach (ShipToken token in selectedFleet.Composition.Values)
            {
                ListViewItem listItem = new ListViewItem(token.Design.Name);

                // Show % damage & remaining armor in a tool tip.
                listItem.ToolTipText = token.Damage.ToString() + "% damage (" + token.Armor.ToString() + " armor remaining.)";

                listItem.SubItems.Add(token.Quantity.ToString(System.Globalization.CultureInfo.InvariantCulture));
                fleetComposition.Items.Add(listItem);
            }

            wayPoints.DataSource = selectedFleet.Waypoints;
            wayPoints.DisplayMember = "Destination";
            wayPoints.SelectedIndex = wayPoints.Items.Count - 1;

            DisplayLegDetails(wayPoints.Items.Count - 1);

            // If we are in orbit around a planet and we have a cargo carrying
            // capacity, enable the Cargo Dialog Button.
            bool inOrbit = selectedFleet.InOrbit != null;
            groupOrbitPlanet.Text = inOrbit ? "Orbiting " + selectedFleet.InOrbit.Name : "In deep space";
            buttonCargo.Enabled = inOrbit && selectedFleet.TotalCargoCapacity > 0;
            buttonGotoPlanet.Enabled = inOrbit;

            List<ComboBoxItem<Fleet>> fleets = new List<ComboBoxItem<Fleet>>();
            fleetsAtLocation = new Dictionary<long, Fleet>();
            foreach (Fleet other in empireState.OwnedFleets.Values)
            {
                if (selectedFleet.Position == other.Position && !other.IsStarbase && selectedFleet.Key != other.Key)
                {
                    fleets.Add(new ComboBoxItem<Fleet>(other.Name, other));
                    fleetsAtLocation[other.Key] = other;
                }
            }

            fleets.Sort(delegate (ComboBoxItem<Fleet> x, ComboBoxItem<Fleet> y)
            {
                return x.DisplayName.CompareTo(y.DisplayName);
            });

            comboOtherFleets.Items.Clear();
            bool haveFleets = fleets.Count > 0;

            if (haveFleets)
            {
                comboOtherFleets.Items.AddRange(fleets.ToArray());
                comboOtherFleets.SelectedIndex = 0;
            }

            buttonMerge.Enabled = haveFleets;
            buttonCargoXfer.Enabled = haveFleets;
            buttonGotoFleet.Enabled = haveFleets;

            UpdateCargoMeters();
            Invalidate();
        }

        private void UpdateCargoMeters()
        {
            meterFuel.Maximum = selectedFleet.TotalFuelCapacity;
            meterFuel.Value = (int)selectedFleet.FuelAvailable;
            meterCargo.Maximum = selectedFleet.TotalCargoCapacity;
            meterCargo.CargoLevels = selectedFleet.Cargo;
            ComboOtherFleets_SelectedIndexChanged(null, null); // Updates the other meters to current selection          
        }



        private Fleet GetSelectedFleetAtLocation()
        {
            if (comboOtherFleets.SelectedItem == null)
            {
                return null;
            }

            ComboBoxItem<Fleet> selected = comboOtherFleets.SelectedItem as ComboBoxItem<Fleet>;
            Fleet fleet;
            if (!fleetsAtLocation.TryGetValue(selected.Tag.Key, out fleet))
            {
                return null;
            }
            return fleet;
        }

        private void ComboOtherFleets_SelectedIndexChanged(object sender, EventArgs e)
        {
            Fleet fleet = GetSelectedFleetAtLocation();
            if (fleet == null)
            {
                meterFuelOther.Value = 0;
                meterFuelOther.Maximum = 0;
                meterCargoOther.CargoLevels = new Cargo();
                meterCargoOther.Maximum = 0;
            }
            else
            {
                meterFuelOther.Maximum = fleet.TotalFuelCapacity;
                meterFuelOther.Value = (int)fleet.FuelAvailable;
                meterCargoOther.Maximum = fleet.TotalCargoCapacity;
                meterCargoOther.CargoLevels = fleet.Cargo;
            }
            Invalidate();
        }

        private void ButtonGotoPlanet_Click(object sender, EventArgs e)
        {
            if (selectedFleet != null && selectedFleet.InOrbit != null)
            {
                OnFleetSelectionChanged(null);
            }
        }

        private void ButtonGotoFleet_Click(object sender, EventArgs e)
        {
            Fleet newFleet = GetSelectedFleetAtLocation();
            if (newFleet == null)
            {
                return;
            }

            // Switch to the fleet picked in "Other fleets at this location".
            selectedFleet = newFleet;

            // Inform of the selection change to all listening objects.
            OnFleetSelectionChanged(new SelectionArgs(selectedFleet));
        }

        private void ButtonMerge_Click(object sender, EventArgs e)
        {
            Fleet newFleet = GetSelectedFleetAtLocation();
            DoSplitMerge(newFleet);
        }

        /// <Summary>
        /// Populate context menu after right clicking the diamond button
        /// </Summary>
        /// <param name="sender">The source of the event.</param>
        /// <param name="e">A <see cref="EventArgs"/> that contains the event data.</param>
        private void ShowWaypointContext(object sender, EventArgs e)
        {
            NovaPoint position = new NovaPoint();
 
            int index = wayPoints.SelectedIndices[0];
            Waypoint waypoint = new Waypoint(selectedFleet.Waypoints[index]);

            position = waypoint.Position;

            List<Mappable> nearObjects = FindNearObjects(position);
            if (nearObjects.Count == 0)
            {
                return;
            }

            contextMenuWaypointTargets.Items.Clear();
            bool needSep = false;
            bool doneSep = false;
            foreach (Item sortableItem in nearObjects)
            {
                ToolStripItem menuItem = contextMenuWaypointTargets.Items.Add(sortableItem.Name);
                if (sortableItem.Type == ItemType.StarIntel)
                {
                    // Put stars at the top o' da list
                    contextMenuWaypointTargets.Items.Insert(0, menuItem);
                    contextMenuWaypointTargets.Items.Insert(1, new ToolStripSeparator());
                }
                 menuItem.Tag = sortableItem;
                if (sortableItem.Type == ItemType.StarIntel)
                {
                    menuItem.Image = Properties.Resources.planeticon;
                    needSep = true;
                }
                else if (sortableItem.Type == ItemType.FleetIntel)
                {
                    menuItem.Image = Properties.Resources.fleet;
                    if (needSep && !doneSep)
                    {
                        contextMenuWaypointTargets.Items.Insert(1, new ToolStripSeparator());
                        doneSep = true;
                    }
                }
            }
        }

        /// <Summary>
        /// Provides a list of objects within a certain distance from a position,
        /// ordered by distance.
        /// 
        /// Copied from StarMap.cs (should probably make this a utility)
        /// </Summary>
        /// <param name="position">Starting Point for the search.</param>
        /// <returns>A list of Fleet and Star objects.</returns>
        private List<Mappable> FindNearObjects(NovaPoint position)
        {
            List<Mappable> nearObjects = new List<Mappable>();

            foreach (FleetIntel report in clientData.EmpireState.FleetReports.Values)
            {
                if (!report.IsStarbase)
                {
                    if (PointUtilities.IsNear(report.Position, position))
                    {
                        nearObjects.Add(report);
                    }
                }
            }

            foreach (StarIntel report in clientData.EmpireState.StarReports.Values)
            {
                if (PointUtilities.IsNear(report.Position, position))
                {
                    nearObjects.Add(report);
                }
            }

            // nearObjects.Sort(ItemSorter);
            return nearObjects;
        }

        /// <summary>
        /// Raise the Split/Merge fleet dialog.
        /// </summary>
        /// <param name="otherFleet">The second fleet to merge with or split into (may be null).</param>
        private void DoSplitMerge(Fleet otherFleet = null)
        {
            using (SplitFleetDialog splitFleet = new SplitFleetDialog())
            {
                splitFleet.SetFleet(selectedFleet, otherFleet);

                if (splitFleet.ShowDialog() == DialogResult.OK)
                {
                    int index = wayPoints.SelectedIndices[0];
                    Waypoint waypoint = new Waypoint(selectedFleet.Waypoints[index]);

                    waypoint.Task = new SplitMergeTask(
                        splitFleet.SourceComposition,
                        splitFleet.OtherComposition,
                        (otherFleet == null) ? 0 : otherFleet.Key);

                    WaypointCommand command = new WaypointCommand(CommandMode.Add, selectedFleet.Key, index);
                    command.Waypoint = waypoint;

                    if (command.IsValid(empireState))
                    {
                        commands.Push(command);

                        command.ApplyToState(empireState);
                        // Also perform it here, to update client state for manual split/merge.
                        if (command.Waypoint.Task.IsValid(selectedFleet, otherFleet, empireState, empireState))
                        {
                            command.Waypoint.Task.Perform(selectedFleet, otherFleet, empireState, empireState);

                            // Now clean and remove empty fleets and update remaining ones
                            // This is done to update the Client State visuals only, the server
                            // will handle this "for real".

                            // Check if original fleet was wiped.
                            if (selectedFleet.Composition.Count == 0)
                            {
                                empireState.RemoveFleet(selectedFleet);
                            }
                            else
                            {
                                empireState.AddOrUpdateFleet(selectedFleet);
                            }

                            // If this was a merge, update old fleet.
                            if (otherFleet != null)
                            {
                                if (otherFleet.Composition.Count == 0)
                                {
                                    empireState.RemoveFleet(otherFleet);
                                }
                                else
                                {
                                    empireState.AddOrUpdateFleet(otherFleet);
                                }
                            }

                            // otherFleet won't come out modified in the case
                            // of a split, so check the fleet Limbo.
                            foreach (Fleet newFleet in empireState.TemporaryFleets)
                            {
                                if (newFleet.Composition.Count == 0)
                                {
                                    empireState.RemoveFleet(newFleet);
                                }
                                else
                                {
                                    empireState.AddOrUpdateFleet(newFleet);
                                }
                            }
                        }
                    }

                    // Stay on a fleet that still exists. This used to switch to otherFleet after
                    // every merge, but a merge always empties otherFleet into selectedFleet, so the
                    // panel ended up showing a fleet that had just been removed (and Next/Previous
                    // then crashed looking it up). A split can also empty the original fleet.
                    if (!empireState.OwnedFleets.ContainsKey(selectedFleet.Key))
                    {
                        selectedFleet = SurvivingFleet(otherFleet) ?? selectedFleet;
                    }
                }

                // Signal the change.
                OnFleetSelectionChanged(new SelectionArgs(selectedFleet));
            }
        }

        /// <summary>
        /// After a split or merge, find a fleet to show in place of one that was emptied:
        /// the other fleet of a merge if it is still owned, else the newest fleet a split made.
        /// </summary>
        /// <param name="otherFleet">The other fleet of a merge (null for a split).</param>
        /// <returns>A fleet that is still owned, or null if there is none.</returns>
        private Fleet SurvivingFleet(Fleet otherFleet)
        {
            if (otherFleet != null && empireState.OwnedFleets.ContainsKey(otherFleet.Key))
            {
                return otherFleet;
            }

            for (int i = empireState.TemporaryFleets.Count - 1; i >= 0; i--)
            {
                Fleet newFleet = empireState.TemporaryFleets[i];
                if (empireState.OwnedFleets.ContainsKey(newFleet.Key))
                {
                    return newFleet;
                }
            }

            return null;
        }

        private void ButtonCargoXfer_Click(object sender, EventArgs e)
        {
            using (CargoTransferDialog dia = new CargoTransferDialog())
            {
                Fleet other = GetSelectedFleetAtLocation();
                if (other != null && other.Key != selectedFleet.Key)
                {
                    dia.SetFleets(selectedFleet, other);
                    if (dia.ShowDialog() == DialogResult.OK)
                    {
                        selectedFleet.Cargo = dia.LeftCargo;
                        selectedFleet.FuelAvailable = dia.LeftFuel;
                        other.Cargo = dia.RightCargo;
                        other.FuelAvailable = dia.RightFuel;

                        UpdateCargoMeters();
                        Invalidate();
                    }
                }
            }
        }

        private void RenameClick(object sender, EventArgs e)
        {
            using (RenameFleetDialog dia = new RenameFleetDialog())
            {
                dia.FleetName = selectedFleet.Name;
                if (dia.ShowDialog() == DialogResult.OK)
                {
                    // rename the fleet withing the GUI imediately
                    selectedFleet.Name = dia.FleetName;

                    // create a command to rename the fleet permanantly
                    RenameFleetCommand renameCommand = new RenameFleetCommand(selectedFleet, dia.FleetName);
                    commands.Push(renameCommand);

                    // Refresh the fleet detail.
                    Invalidate();
                    // Signal the change - rename the fleet in the top left selection panel. 
                    // FIXME (priority 2) - renaming the fleet should also imediately rename the fleet in the right click context menu on the map.
                    OnFleetSelectionChanged(new SelectionArgs(selectedFleet));
                }
            }
        }


        protected virtual void OnFleetSelectionChanged(SelectionArgs e)
        {
            SetFleetDetails(selectedFleet);

            if (FleetSelectionChanged != null)
            {
                FleetSelectionChanged(this, e);
            }
        }

        // Updates WaypointList when waypoints are changed from the StarMap (or other).
        public void UpdateWaypointList(object sender, EventArgs e)
        {
            ((CurrencyManager)wayPoints.BindingContext[wayPoints.DataSource]).Refresh();

            wayPoints.SelectedIndex = wayPoints.Items.Count - 1;
        }

        protected virtual void OnStarmapChanged(EventArgs e)
        {
            if (StarmapChanged != null)
            {
                StarmapChanged(this, e);
            }
        }

        /// <Summary>
        /// Process event thrown by a ToolStripMenuItem from the waypoint context menu.
        /// </Summary>
        /// <param name="sender">The source of the event.</param>
        /// <param name="e">A <see cref="ToolStripItemClickedEventArgs"/> that contains the event data.</param>
        private void ContextMenuWaypointTargets_SelectedIndexChanged(Object sender, ToolStripItemClickedEventArgs e)
        {
            String name = e.ClickedItem.AccessibilityObject.Name;

            int index = wayPoints.SelectedIndices[0];
            Waypoint waypoint = new Waypoint(selectedFleet.Waypoints[index]);

            NovaPoint position = waypoint.Position;

            List<Mappable> nearObjects = FindNearObjects(position);
            if (nearObjects.Count == 0)
            {
                return;
            }

            Mappable target = null;

            foreach(Mappable report in nearObjects)
            {
                if (report.Name == name)
                {
                    target = report;
                    break;
                }
            }
            if (target == null)
            {
                return;
            }

            if (wayPoints.SelectedItems.Count > 0)
            {
                index = wayPoints.SelectedIndices[0];
                selectedFleet.Waypoints[index].Destination = target.Name;
                selectedFleet.Waypoints[index].Position = target.Position;
            }

            (e.ClickedItem as ToolStripMenuItem).Checked = true;
            UpdateWaypointList(this, new EventArgs());
            Invalidate();
        }
    }
}
