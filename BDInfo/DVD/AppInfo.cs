//============================================================================
// DiSCiNFO - BDInfo fork with DVD-Video support and visible aspect ratio
// Licensed under the GNU Lesser General Public License 2.1 (see license.txt)
//=============================================================================

using System.Reflection;

namespace BDInfo
{
    public static class AppInfo
    {
        /// <summary>BDInfo release this fork is based on (UniqProject master).</summary>
        public const string BDInfoBaseVersion = "0.7.6.2";

        public const string Name = "DiSCiNFO";

        public static string Version
        {
            get
            {
                var v = Assembly.GetExecutingAssembly().GetName().Version;
                return v.Major + "." + v.Minor + "." + v.Build;
            }
        }

        /// <summary>Value of the report's "BDInfo:" line, e.g. "0.7.6.2 (DiSCiNFO 1.0.0)".</summary>
        public static string ReportVersion => BDInfoBaseVersion + " (" + Name + " " + Version + ")";
    }
}
