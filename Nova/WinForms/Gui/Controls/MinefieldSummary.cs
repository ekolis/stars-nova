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

namespace Nova.WinForms.Gui
{
    using System.Drawing;
    using System.Globalization;
    using System.Linq;
    using System.Windows.Forms;

    using Nova.Common;

    /// <Summary>
    /// The summary of a minefield picked on the star map: whose it is, where, what kind,
    /// how many mines, how far it reaches, how fast it decays and its safe speed.
    /// </Summary>
    public class MinefieldSummary : UserControl
    {
        private readonly EmpireData empireState;

        private readonly Label owner;
        private readonly Label location;
        private readonly Label kind;
        private readonly Label mines;
        private readonly Label radius;
        private readonly Label decay;
        private readonly Label safeSpeed;

        private int row = 0;

        /// <Summary>
        /// Initializes a new instance of the MinefieldSummary class.
        /// </Summary>
        public MinefieldSummary(EmpireData empireState)
        {
            this.empireState = empireState;

            SuspendLayout();
            Size = new Size(345, 150);
            owner = AddRow("Owner:");
            location = AddRow("Location:");
            kind = AddRow("Field type:");
            mines = AddRow("Mines:");
            radius = AddRow("Radius:");
            decay = AddRow("Decay:");
            safeSpeed = AddRow("Safe speed:");
            ResumeLayout();
        }

        /// <Summary>
        /// The minefield on show.
        /// </Summary>
        public Minefield Value
        {
            set
            {
                if (value == null)
                {
                    return;
                }

                owner.Text = OwnerName(value);
                // Plain digits: "(1137, 241)", as the map's cursor location shows it.
                location.Text = "(" + value.Position.X.ToString(CultureInfo.InvariantCulture) + ", "
                    + value.Position.Y.ToString(CultureInfo.InvariantCulture) + ")";
                kind.Text = Capitalised(Minefield.KindName(value.MineType));
                mines.Text = Number(value.NumberOfMines);
                radius.Text = Number(value.Radius) + " light years";

                // A field decays faster for each planet inside it (Minefield.Decay).
                int planetsInside = empireState.StarReports.Values.Count(star => value.Contains(star.Position));
                decay.Text = Number(value.MinesLostPerYear(planetsInside)) + " mines a year";

                safeSpeed.Text = "Warp " + Number(value.SafeSpeed);
            }
        }

        /// <Summary>
        /// The frame's title for a minefield: "Your Standard Minefield", or the owner's.
        /// </Summary>
        public string Title(Minefield minefield)
        {
            string name = Capitalised(Minefield.KindName(minefield.MineType)) + " Minefield";
            if (minefield.Owner == empireState.Id)
            {
                return "Your " + name;
            }

            return OwnerName(minefield) + " " + name;
        }

        private string OwnerName(Minefield minefield)
        {
            if (minefield.Owner == empireState.Id)
            {
                return "You";
            }

            EmpireIntel report;
            if (empireState.EmpireReports.TryGetValue(minefield.Owner, out report) && !string.IsNullOrEmpty(report.RaceName))
            {
                return report.RaceName;
            }

            return "Unknown";
        }

        /// <Summary>
        /// Add a caption and its value, one row down, as the fleet summary lays them out.
        /// </Summary>
        private Label AddRow(string caption)
        {
            int y = 15 + (row * 17);
            row++;

            Label captionLabel = new Label();
            captionLabel.AutoSize = true;
            captionLabel.Location = new Point(13, y);
            captionLabel.Text = caption;
            Controls.Add(captionLabel);

            Label valueLabel = new Label();
            valueLabel.AutoSize = true;
            valueLabel.Location = new Point(135, y);
            Controls.Add(valueLabel);
            return valueLabel;
        }

        private static string Capitalised(string text)
        {
            return string.Join(" ", text.Split(' ').Select(word => word.Length == 0 ? word : char.ToUpper(word[0], CultureInfo.InvariantCulture) + word.Substring(1)));
        }

        private static string Number(int value)
        {
            return value.ToString("N0", CultureInfo.InvariantCulture);
        }
    }
}
