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

#region Module Description
// ===========================================================================
// Whole-run setup for the test assembly.
// ===========================================================================
#endregion

using Nova.Common;
using NUnit.Framework;

/// <summary>
/// Runs once, before any test in the assembly. It is outside every namespace
/// on purpose: NUnit applies a namespace-less SetUpFixture to all fixtures.
/// </summary>
[SetUpFixture]
public class ReportSetUp
{
    /// <summary>
    /// Make <see cref="Report"/> throw instead of opening a modal MessageBox,
    /// so a test that reaches it fails with the message rather than hanging
    /// the run on a dialog nobody is there to close.
    /// </summary>
    [OneTimeSetUp]
    public void ThrowInsteadOfDialogs()
    {
        Report.ThrowInsteadOfDialog = true;
    }
}
