using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using BDInfo.DVD;

namespace BDInfo.Tests
{
    internal static class RegressionTests
    {
        private static int failures, passed, skipped;
        private static string root;

        public static int Main()
        {
            Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
            BDInfoSettings.DetectVisibleAspectRatio = false;
            root = Path.Combine(Path.GetTempPath(), "discinfo-tests-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            try
            {
                PairedEdgeTests.Run(Test);
                Test("Complete DVD retains its IFO duration", () => {
                    var bd = Open(Fixture());
                    var title = bd.Dvd.Titles.Values.Single();
                    new DvdTitleScanner(bd.Dvd, title).Scan(null);
                    Equal(60.0, title.Playlist.TotalLength);
                    Contains(Report(bd), " / 0.000 kbps / 0 Captions");
                });
                Test("Cell spanning two VOBs remains complete", () => {
                    var path = Fixture(40);
                    File.WriteAllBytes(Vob(path, 2), new byte[60 * 2048]);
                    var bd = Open(path);
                    var title = bd.Dvd.Titles.Values.Single();
                    new DvdTitleScanner(bd.Dvd, title).Scan(null);
                    Equal(60.0, title.Playlist.TotalLength);
                    Equal(204800L, title.TotalBytes);
                });
                Test("Truncated copy fails instead of reporting a shorter duration", () => {
                    var run = Cli(Fixture(50));
                    Equal(1, run.Code);
                    Contains(run.Error, "Incomplete DVD copy");
                    Contains(run.Error, "TITLE 01 (VTS_01)");
                    Check(!run.Output.Contains("0:00:30"), "No plausible shortened report");
                });
                Test("Partial sector is rejected", () => {
                    var path = Fixture();
                    using (var file = File.OpenWrite(Vob(path))) file.SetLength(204799);
                    Contains(Cli(path).Error, "2048-byte sector");
                });
                Test("Missing first VOB is named", () => {
                    var path = Fixture();
                    File.Move(Vob(path), Vob(path, 2));
                    Contains(Cli(path).Error, "VTS_01_1.VOB is missing");
                });
                Test("Missing middle VOB is named", () => {
                    var path = Fixture(50);
                    File.WriteAllBytes(Vob(path, 3), new byte[50 * 2048]);
                    Contains(Cli(path).Error, "VTS_01_2.VOB is missing");
                });
                Test("All title VOBs missing gives an integrity error", () => {
                    var path = Fixture();
                    File.Delete(Vob(path));
                    Contains(Cli(path).Error, "Incomplete DVD copy");
                });
                Test("File truncated after metadata scan raises a read error", () => {
                    var path = Fixture();
                    var bd = Open(path);
                    using (var file = File.OpenWrite(Vob(path))) file.SetLength(50 * 2048);
                    Throws<EndOfStreamException>(() => new DvdTitleScanner(bd.Dvd, bd.Dvd.Titles.Values.Single()).Scan(null));
                    Check(!Report(bd).Contains("0 Captions"), "Incomplete scan must not claim zero captions");
                });
                Test("Cancelled scan must not claim zero captions", () => {
                    var bd = Open(Fixture());
                    new DvdTitleScanner(bd.Dvd, bd.Dvd.Titles.Values.Single()).Scan(() => true);
                    Check(!Report(bd).Contains("0 Captions"), "Cancelled scan count is unknown");
                });
                Test("Unscanned report must not claim zero captions", () => {
                    var bd = Open(Fixture());
                    Check(!Report(bd, new ScanBDROMResult()).Contains("0 Captions"), "Unscanned count is unknown");
                });
                Test("DVD subtitle precision is three decimals", () => {
                    var bd = ScannedFixture();
                    var sub = bd.Dvd.Titles.Values.Single().Playlist.GraphicsStreams[0];
                    sub.BitRate = 1; sub.Captions = 1;
                    Contains(Report(bd), "Subtitle:       Undetermined / 0.001 kbps / 1 Caption");
                    sub.BitRate = 3315;
                    Contains(Report(bd), " / 3.315 kbps / 1 Caption");
                });
                Test("Blu-ray report keeps two subtitle decimals", () => {
                    var bd = ScannedFixture();
                    var sub = bd.Dvd.Titles.Values.Single().Playlist.GraphicsStreams[0];
                    // Report-model regression, not a Blu-ray parser fixture.
                    bd.IsDVD = false;
                    sub.StreamType = TSStreamType.PRESENTATION_GRAPHICS;
                    sub.BitRate = 1234; sub.Captions = 1;
                    Contains(Report(bd), " / 1.23 kbps / 1 Caption");
                    Check(!Report(bd).Contains("Standard:"), "No DVD standard on BD reports");
                });
                Test("PAL and NTSC summary use the selected title attributes", () => {
                    var bd = ScannedFixture();
                    Contains(Report(bd), "Standard:       PAL");
                    bd.Dvd.Titles.Values.Single().Ifo.Video.IsPal = false;
                    // Disc-level IsPal is still true: only the selected title changed.
                    Contains(Report(bd), "Standard:       NTSC");
                });
                Test("Version lines retain the unmodified BDInfo version", () => {
                    var report = Report(ScannedFixture());
                    Contains(report, "BDInfo:         0.7.6.2\r\nDiSCiNFO:       " + AppInfo.Version);
                    Check(!report.Contains("0.7.6.2 (DiSCiNFO"), "No combined version value");
                });
                Test("Forced captions and audio have no internal padding", () => {
                    var audio = new TSAudioStream { SampleRate = 48000, BitRate = 192000, ChannelCount = 2 };
                    Contains(audio.Description, "48 kHz / 192 kbps");
                    var sub = new TSGraphicsStream { Captions = 1132, ForcedCaptions = 18 };
                    Contains(sub.Description, "1132 Captions (+ 18 Forced Captions)");
                    sub.Captions = 0;
                    Check(!sub.GetDescription(true).Contains("0 Captions"), "Forced-only is not an empty track");
                });
                Test("Failed title does not claim zero captions even with stale counters", () => {
                    var bd = ScannedFixture();
                    var result = new ScanBDROMResult { ScanException = null };
                    result.FileExceptions[bd.Dvd.Titles.Keys.Single()] = new IOException("test failure");
                    Check(!Report(bd, result).Contains("0 Captions"), "Failed title count is unknown");
                });
                Test("Failed BD clip does not claim zero captions", () => {
                    var bd = ScannedFixture();
                    bd.IsDVD = false;
                    var result = new ScanBDROMResult { ScanException = null };
                    result.FileExceptions[bd.Dvd.Titles.Values.Single().Segments[0].VobName] = new IOException("test failure");
                    Check(!Report(bd, result).Contains("0 Captions"), "Failed clip count is unknown");
                });
                Test("ISO9660-only image has actionable error and releases its handle", () => {
                    var path = Fixture();
                    var image = Path.Combine(root, Guid.NewGuid().ToString("N") + ".iso");
                    var builder = new DiscUtils.Iso9660.CDBuilder { UseJoliet = true, VolumeIdentifier = "TEST" };
                    foreach (var file in Directory.GetFiles(Path.Combine(path, "VIDEO_TS")))
                        builder.AddFile("VIDEO_TS/" + Path.GetFileName(file), file);
                    builder.Build(image);
                    var run = Cli(image);
                    Equal(1, run.Code);
                    Contains(run.Error, "UDF"); Contains(run.Error, "mount or extract"); Contains(run.Error, "VIDEO_TS");
                    using (File.Open(image, FileMode.Open, FileAccess.ReadWrite, FileShare.None)) { }
                });
                Test("CLI scan failure returns 1 while retaining the report", () => {
                    if (!OperatingSystem.IsLinux() || Environment.UserName == "root")
                        throw new SkipException("Run on Linux as a non-root user for the unreadable-VOB case.");
                    var path = Fixture();
                    var file = Vob(path);
                    File.SetUnixFileMode(file, UnixFileMode.None);
                    try
                    {
                        var run = Cli(path);
                        Equal(1, run.Code);
                        Contains(run.Output, "WARNING: File errors were encountered during scan:");
                        Contains(run.Error, "failed to scan");
                        Check(!run.Output.Contains("0 Captions"), "Failed count is unknown");
                    }
                    finally { File.SetUnixFileMode(file, UnixFileMode.UserRead | UnixFileMode.UserWrite); }
                });
                Test("Successful CLI scan returns 0", () => {
                    var run = Cli(Fixture()); Equal(0, run.Code); Equal("", run.Error);
                });
                AspectTests();
            }
            finally { Directory.Delete(root, true); }
            Console.WriteLine("Passed: {0}; failed: {1}; skipped: {2}", passed, failures, skipped);
            return failures == 0 ? 0 : 1;
        }

        private static void AspectTests()
        {
            foreach (var line in File.ReadAllLines(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "aspect-cases.tsv")))
            {
                if (line.Length == 0 || line.StartsWith("#")) continue;
                var f = line.Split('\t');
                Test("Aspect measurement " + f[0], () => {
                    var sample = Sample(int.Parse(f[1]), int.Parse(f[2]), int.Parse(f[3]), int.Parse(f[4]),
                        double.Parse(f[5], CultureInfo.InvariantCulture), double.Parse(f[6], CultureInfo.InvariantCulture));
                    var result = Aggregate(Enumerable.Repeat(sample, 6).ToArray());
                    Check(Math.Abs(result.Ratio - double.Parse(f[7], CultureInfo.InvariantCulture)) < 0.000001, "Expected ratio");
                    Check(!NeedsMore(result, 6), "Consistent samples finish in one pass");
                });
            }
            Test("Weak DVD agreement triggers another pass", () => {
                var result = Aggregate(Sample(720,576,720,576), Sample(720,576,720,576),
                    Sample(720,576,700,460), Sample(720,576,660,420), Sample(720,576,620,380), Sample(720,576,580,340));
                Check(result != null && !result.Variable, "First pass can return a non-variable weak result");
                Check(NeedsMore(result, 6), "Two agreeing samples out of six are insufficient");
            });
            Test("Potential BD format change triggers another pass", () => {
                var full = Sample(1920,1080,1920,1080);
                var scope = Sample(1920,1080,1920,800);
                var result = Aggregate(full,full,full,full,scope,scope);
                Check(result.Variable, "Two substantial format clusters");
                Check(NeedsMore(result, 6), "Variable result needs verification");
            });
            Test("Too few valid measurements trigger another pass", () => {
                var full = Sample(720,576,720,576);
                Check(NeedsMore(Aggregate(full,full,full), 12), "Only a quarter of planned samples was valid");
                Check(NeedsMore(Aggregate(full,full), 6), "No result also retries");
            });
        }

        // Test the production aggregation with synthetic measurements. No decoder or film assets required.
        private static readonly Type SampleType = typeof(VisibleAspectRatio).GetNestedType("Sample", BindingFlags.NonPublic);
        private static object Sample(int w, int h, int cw, int ch, double sar = 1, double dar = 16.0 / 9)
        {
            var sample = Activator.CreateInstance(SampleType, true);
            foreach (var field in new Dictionary<string, object> { {"Width",w}, {"Height",h}, {"CropW",cw}, {"CropH",ch}, {"Sar",sar}, {"CodedRatio",dar} })
                SampleType.GetField(field.Key).SetValue(sample, field.Value);
            return sample;
        }
        private static VisibleAspectRatio.Result Aggregate(params object[] samples)
        {
            var list = (IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(SampleType));
            foreach (var sample in samples) list.Add(sample);
            return (VisibleAspectRatio.Result)typeof(VisibleAspectRatio).GetMethod("Aggregate", BindingFlags.Static | BindingFlags.NonPublic)
                .Invoke(null, new object[] { list, false });
        }
        private static bool NeedsMore(VisibleAspectRatio.Result result, int planned) =>
            (bool)typeof(VisibleAspectRatio).GetMethod("NeedsMoreSamples", BindingFlags.Static | BindingFlags.NonPublic)
                .Invoke(null, new object[] { result, planned });

        private static BDROM Open(string path) { var bd = new BDROM(path); bd.Scan(); return bd; }
        private static BDROM ScannedFixture()
        {
            var bd = Open(Fixture());
            new DvdTitleScanner(bd.Dvd, bd.Dvd.Titles.Values.Single()).Scan(null);
            return bd;
        }
        private static string Report(BDROM bd, ScanBDROMResult result = null)
        {
            using (var form = new FormReport())
            {
                form.Generate(bd, bd.PlaylistFiles.Values.ToList(), result ?? new ScanBDROMResult { ScanException = null });
                return form.ReportText;
            }
        }
        private sealed class CliResult { public int Code; public string Output, Error; }
        private static CliResult Cli(string path)
        {
            var stdout = Console.Out; var stderr = Console.Error;
            using (var output = new StringWriter())
            using (var error = new StringWriter())
            {
                try
                {
                    Console.SetOut(output); Console.SetError(error);
                    int code = ReportCli.Run(new[] { "--report", path, "--no-visible-ar" });
                    return new CliResult { Code = code, Output = output.ToString(), Error = error.ToString() };
                }
                finally { Console.SetOut(stdout); Console.SetError(stderr); }
            }
        }
        private static string Vob(string path, int number = 1) => Path.Combine(path, "VIDEO_TS", "VTS_01_" + number + ".VOB");

        // Minimal parser fixture: 60-second PAL title, one cell covering sectors 0..99,
        // one declared subtitle stream, and zero-filled VOB data. Tests metadata and
        // scan error handling, not DVD authoring conformance or video decoding.
        private static string Fixture(int sectors = 100)
        {
            string path = Path.Combine(root, Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(Path.Combine(path, "VIDEO_TS"));
            var vmg = new byte[4096]; Put(vmg, 0, Encoding.ASCII.GetBytes("DVDVIDEO-VMG"));
            U32(vmg,0xc4,1); U16(vmg,2048,1); vmg[2057]=1; U16(vmg,2058,1); vmg[2062]=1; vmg[2063]=1;
            var vts = new byte[6144]; Put(vts,0,Encoding.ASCII.GetBytes("DVDVIDEO-VTS")); vts[0x200]=0x5c;
            U32(vts,0xc8,1); U32(vts,0xcc,2); U16(vts,2048,1); U32(vts,2052,15);
            U32(vts,2056,12); U16(vts,2060,1); U16(vts,2062,1); U16(vts,4096,1); U32(vts,4108,16);
            int p=4112; vts[p+2]=1; vts[p+3]=1; Put(vts,p+4,new byte[]{0,1,0,0x40});
            U16(vts,p+0xe6,0xec); U16(vts,p+0xe8,0xed); vts[p+0xec]=1;
            int c=p+0xed; Put(vts,c+4,new byte[]{0,1,0,0x40}); U32(vts,c+8,0); U32(vts,c+20,99);
            U16(vts,0x254,1); U32(vts,p+0x1c,0x80000000);
            File.WriteAllBytes(Path.Combine(path,"VIDEO_TS","VIDEO_TS.IFO"),vmg);
            File.WriteAllBytes(Path.Combine(path,"VIDEO_TS","VTS_01_0.IFO"),vts);
            File.WriteAllBytes(Vob(path),new byte[sectors*2048]);
            return path;
        }
        private static void Put(byte[] d,int offset,byte[] value) => Array.Copy(value,0,d,offset,value.Length);
        private static void U16(byte[] d,int o,int n) { d[o]=(byte)(n>>8); d[o+1]=(byte)n; }
        private static void U32(byte[] d,int o,uint n) { d[o]=(byte)(n>>24); d[o+1]=(byte)(n>>16); d[o+2]=(byte)(n>>8); d[o+3]=(byte)n; }
        private sealed class SkipException : Exception { public SkipException(string message) : base(message) { } }
        private static void Test(string name, Action test)
        {
            try { test(); passed++; Console.WriteLine("PASS " + name); }
            catch (SkipException ex) { skipped++; Console.WriteLine("SKIP " + name + ": " + ex.Message); }
            catch (Exception ex) { failures++; Console.WriteLine("FAIL " + name + ": " + ex); }
        }
        private static void Check(bool condition, string message) { if (!condition) throw new Exception(message); }
        private static void Contains(string text, string expected) => Check(text.Contains(expected), "Missing: " + expected + "\nActual: " + text);
        private static void Equal<T>(T expected,T actual) => Check(EqualityComparer<T>.Default.Equals(expected,actual), "Expected " + expected + ", got " + actual);
        private static void Throws<T>(Action action) where T : Exception
        {
            try { action(); } catch (T) { return; }
            throw new Exception("Expected " + typeof(T).Name);
        }
    }
}
