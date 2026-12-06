//============================================================================
// DiSCiNFO - command line for Linux
// Licensed under the GNU Lesser General Public License 2.1 (see license.txt)
//=============================================================================

using System;
using System.Text;

namespace BDInfo
{
    public static class Program
    {
        public static int Main(string[] args)
        {
            // code pages used by the disc code (as on .NET Framework)
            Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

            if (args.Length > 0 && (args[0] == "--version" || args[0] == "-V"))
            {
                Console.WriteLine(AppInfo.Name + " " + AppInfo.Version + " (BDInfo " + AppInfo.BDInfoBaseVersion + ")");
                return 0;
            }
            // "discinfo <path> ..." is the same as "discinfo --report <path> ..."
            if (args.Length == 0 || (args[0] != "--report" && args[0] != "-r" && args[0] != "--help" && args[0] != "-h"))
            {
                string[] withReport = new string[args.Length + 1];
                withReport[0] = "--report";
                Array.Copy(args, 0, withReport, 1, args.Length);
                args = withReport;
            }
            return ReportCli.Run(args);
        }
    }
}
