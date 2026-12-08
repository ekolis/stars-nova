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
// Tests that Report throws under test instead of showing a dialog.
// ===========================================================================
#endregion

using System;
using Nova.Common;
using NUnit.Framework;

namespace Nova.Tests.UnitTests
{
    /// <summary>
    /// Report must throw under test. If it showed its dialog instead, the run
    /// would hang on a MessageBox until someone closed it.
    /// </summary>
    [TestFixture]
    public class ReportTest
    {
        [Test]
        public void SetUpFixture_SwitchesReportToThrow()
        {
            Assert.That(Report.ThrowInsteadOfDialog, Is.True, "ReportSetUp did not run for this fixture.");
        }

        [TestCase(ReportLevel.Error)]
        [TestCase(ReportLevel.Information)]
        [TestCase(ReportLevel.FatalError)]
#if DEBUG
        // Report.Debug is [Conditional("DEBUG")]: in a Release build the call vanishes.
        [TestCase(ReportLevel.Debug)]
#endif
        public void Report_UnderTest_ThrowsInsteadOfShowingADialog(ReportLevel level)
        {
            // Check the switch first: with it off, the call below would open a
            // modal MessageBox and block. This fails fast instead.
            Assert.That(Report.ThrowInsteadOfDialog, Is.True, "ReportSetUp did not run; not calling Report.");

            string text = "test message for " + level;
            ReportException e = Assert.Throws<ReportException>(() => Call(level, text));

            Assert.That(e.Level, Is.EqualTo(level));
            Assert.That(e.Text, Is.EqualTo(text));
            Assert.That(e.Message, Does.Contain(text));
        }

        private static void Call(ReportLevel level, string text)
        {
            switch (level)
            {
                case ReportLevel.Error:
                    Report.Error(text);
                    break;
                case ReportLevel.Information:
                    Report.Information(text);
                    break;
                case ReportLevel.FatalError:
                    Report.FatalError(text);
                    break;
                case ReportLevel.Debug:
                    Report.Debug(text);
                    break;
                default:
                    throw new ArgumentOutOfRangeException(nameof(level));
            }
        }
    }
}
