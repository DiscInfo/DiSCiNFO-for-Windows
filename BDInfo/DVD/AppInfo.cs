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
                var assembly = Assembly.GetExecutingAssembly();
                var info = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>();
                if (info != null) return info.InformationalVersion;
                var v = assembly.GetName().Version;
                return v.Major + "." + v.Minor + "." + v.Build;
            }
        }

    }
}
