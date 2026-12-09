#region Copyright Notice
// ============================================================================
// Copyright (C) 2008 Ken Reed
// Copyright (C) 2009, 2010 stars-nova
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

#region Module Description
// ===========================================================================
// Some error reporting utilities.
// ===========================================================================
#endregion

using System;
using System.Diagnostics;
using System.Runtime.Serialization;
using System.Windows.Forms;

namespace Nova.Common
{
    /// <summary>
    /// Provides a variety of message pop ups.
    /// </summary>
    public static class Report
    {
        /// <summary>
        /// When true, every method here throws a <see cref="ReportException"/>
        /// instead of showing its dialog. The unit tests turn this on, so a test
        /// that reaches Report fails with the message rather than opening a modal
        /// MessageBox on the desktop and hanging the run. Off by default; the game
        /// never sets it.
        /// </summary>
        public static bool ThrowInsteadOfDialog { get; set; }

        /// <summary>
        /// Report an error.
        /// </summary>
        /// <param name="text">Message to display.</param>
        public static void Error(string text)
        {
            ThrowIfNoDialogs(ReportLevel.Error, text);
            MessageBox.Show(
                "Nova has encountered an error, but will continue anyway." + Environment.NewLine + "Details: " + text,
                "Nova - Error ",
                MessageBoxButtons.OK,
                MessageBoxIcon.Error,
                MessageBoxDefaultButton.Button1,
                MessageBoxOptions.DefaultDesktopOnly);
        }


        /// <summary>
        /// Raise a dialog to report an information message.
        /// </summary>
        /// <param name="text">Message to display.</param>
        public static void Information(string text)
        {
            ThrowIfNoDialogs(ReportLevel.Information, text);
            MessageBox.Show(
                text,
                "Nova - Information",
                MessageBoxButtons.OK,
                MessageBoxIcon.Information,
                MessageBoxDefaultButton.Button1,
                MessageBoxOptions.DefaultDesktopOnly);
        }

        /// <summary>
        /// Report a fatal error and terminate the application.
        /// </summary>
        /// <param name="text">Message to display.</param>
        public static void FatalError(string text)
        {
            ThrowIfNoDialogs(ReportLevel.FatalError, text);
            MessageBox.Show(
                text + "\r\n\r\n(This error will terminate the program)",
                "Nova - Fatal Error",
                MessageBoxButtons.OK,
                MessageBoxIcon.Stop,
                MessageBoxDefaultButton.Button1,
                MessageBoxOptions.DefaultDesktopOnly);

            System.Threading.Thread.CurrentThread.Abort();
        }

        /// <summary>
        /// Report Debug Messages if in debugging mode. Otherwise do nothing.
        /// </summary>
        /// <param name="text">Message to display.</param>
        [Conditional("DEBUG")]
        public static void Debug(string text)
        {
            ThrowIfNoDialogs(ReportLevel.Debug, text);
            MessageBox.Show(
                text,
                "Nova - Debug",
                MessageBoxButtons.OK,
                MessageBoxIcon.Information,
                MessageBoxDefaultButton.Button1,
                MessageBoxOptions.DefaultDesktopOnly);
        }

        /// <summary>
        /// Throw in place of a dialog while <see cref="ThrowInsteadOfDialog"/> is set.
        /// </summary>
        private static void ThrowIfNoDialogs(ReportLevel level, string text)
        {
            if (ThrowInsteadOfDialog)
            {
                throw new ReportException(level, text);
            }
        }
    }

    /// <summary>
    /// Which <see cref="Report"/> method was called.
    /// </summary>
    public enum ReportLevel
    {
        Error,
        Information,
        FatalError,
        Debug
    }

    /// <summary>
    /// Thrown by <see cref="Report"/> instead of showing a dialog, while
    /// <see cref="Report.ThrowInsteadOfDialog"/> is set (under unit tests).
    /// </summary>
    /// <remarks>
    /// Serializable so the message survives if it escapes a worker thread and
    /// crosses into another AppDomain on its way to the test host.
    /// </remarks>
    [Serializable]
    public class ReportException : Exception
    {
        public ReportException(ReportLevel level, string text)
            : base("Report." + level + ": " + text)
        {
            Level = level;
            Text = text;
        }

        protected ReportException(SerializationInfo info, StreamingContext context)
            : base(info, context)
        {
            Level = (ReportLevel)info.GetInt32("Level");
            Text = info.GetString("Text");
        }

        /// <summary>
        /// Which Report method was called.
        /// </summary>
        public ReportLevel Level { get; private set; }

        /// <summary>
        /// The text that would have been shown.
        /// </summary>
        public string Text { get; private set; }

        public override void GetObjectData(SerializationInfo info, StreamingContext context)
        {
            base.GetObjectData(info, context);
            info.AddValue("Level", (int)Level);
            info.AddValue("Text", Text);
        }
    }
}
