//============================================================================
// DiSCiNFO - command line for Linux: the few window parts FormReport.cs uses
// Licensed under the GNU Lesser General Public License 2.1 (see license.txt)
//=============================================================================
//
// FormReport.cs is compiled unchanged, so the Linux report is produced by the
// very same code as the Windows one. It only needs a text box to write into
// and a few lists; these stand-ins provide exactly that and nothing else.

using System;
using System.Collections.Generic;

namespace System.Windows.Forms
{
    public class Form : IDisposable
    {
        public void Show() { }
        public void Dispose() { }
    }

    public class TextBox
    {
        public string Text = "";
        public void Select(int start, int length) { }
        public void SelectAll() { }
    }

    public class ComboBox
    {
        public readonly List<object> Items = new List<object>();
        private int _index = -1;
        public int SelectedIndex
        {
            get { return _index; }
            set { _index = value < Items.Count ? value : -1; }
        }
        public object SelectedItem => _index >= 0 && _index < Items.Count ? Items[_index] : null;
    }

    public class Button
    {
        public string Text = "";
        public bool IsDisposed = false;
    }

    public static class Clipboard
    {
        public static void SetText(string text) { }
    }

    public enum Keys { A = 65 }

    public class KeyEventArgs : EventArgs
    {
        public bool Control;
        public Keys KeyCode;
        public bool SuppressKeyPress;
        public bool Handled;
    }

    public class FormClosedEventArgs : EventArgs { }
}

namespace BDInfo
{
    using System.Windows.Forms;

    public partial class FormReport
    {
        private TextBox textBoxReport;
        private ComboBox comboBoxPlaylist, comboBoxAngle, comboBoxStream, comboBoxChartType;

        private void InitializeComponent()
        {
            textBoxReport = new TextBox();
            comboBoxPlaylist = new ComboBox();
            comboBoxAngle = new ComboBox();
            comboBoxStream = new ComboBox();
            comboBoxChartType = new ComboBox();
            comboBoxChartType.Items.Add("Video Bitrate: 1-Second Window");
        }
    }

    /// <summary>No charts on the command line.</summary>
    public class FormChart : Form
    {
        public void Generate(string chartType, TSPlaylistFile playlist, ushort pid, int angleIndex) { }
    }

    /// <summary>From FormMain.cs (BDInfo), kept identical.</summary>
    public class ScanBDROMResult
    {
        public Exception ScanException = new Exception("Scan has not been run.");
        public Dictionary<string, Exception> FileExceptions = new Dictionary<string, Exception>();
    }

    public static class FormMain
    {
        /// <summary>From FormMain.cs (BDInfo), kept identical: longest playlist first.</summary>
        public static int ComparePlaylistFiles(TSPlaylistFile x, TSPlaylistFile y)
        {
            if (x == null && y == null) return 0;
            if (x == null) return 1;
            if (y == null) return -1;
            if (x.TotalLength > y.TotalLength) return -1;
            if (y.TotalLength > x.TotalLength) return 1;
            return x.Name.CompareTo(y.Name);
        }
    }
}
