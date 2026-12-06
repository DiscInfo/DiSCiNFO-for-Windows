//============================================================================
// DiSCiNFO - command line for Linux: settings
// Licensed under the GNU Lesser General Public License 2.1 (see license.txt)
//=============================================================================

namespace BDInfo
{
    /// <summary>
    /// The defaults of BDInfo's Properties/Settings.settings (what a fresh Windows
    /// install uses), so Linux reports match the Windows ones.
    /// </summary>
    public static class BDInfoSettings
    {
        public static bool MainFormHRSizeFormat = true;
        public static bool GenerateStreamDiagnostics = true;
        public static bool ExtendedStreamDiagnostics = false;
        public static bool EnableSSIF = true;
        public static bool DisplayChapterCount = false;
        public static bool AutosaveReport = false;
        public static bool GenerateFrameDataFile = false;
        public static bool FilterLoopingPlaylists = true;
        public static bool FilterShortPlaylists = true;
        public static int FilterShortPlaylistsValue = 20;
        public static bool UseImagePrefix = false;
        public static string UseImagePrefixValue = "video-";
        public static bool KeepStreamOrder = true;
        public static bool DetectVisibleAspectRatio = true;
        public static bool GenerateTextSummary = true;
        public static string LastPath = "";

        public static void SaveSettings() { }
    }
}
