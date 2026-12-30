using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using BDInfo.DVD;

namespace BDInfo.Tests
{
    internal static class PairedEdgeTests
    {
        private static void Check(bool value) { if (!value) throw new Exception("Paired-edge assertion failed"); }
        private static PairedEdges.Picture Picture(int left = 0, int right = 0, int top = 72, int bottom = 72)
        {
            var pixels = new byte[720 * 576];
            for (int y = top; y < 576 - bottom; y++)
                for (int x = left; x < 720 - right; x++) pixels[y * 720 + x] = 128;
            return PairedEdges.Profile(pixels, 720, 576, 20, 64.0 / 45);
        }
        private static PairedEdges.Vote Vote(PairedEdges.Picture p)
        { return PairedEdges.Sample(new List<PairedEdges.Picture> { p }, 16.0 / 9); }
        internal static void Run(Action<string, Action> test)
        {
            test("Paired edges measure known encoded letterbox dimensions", () => {
                var v = Vote(Picture()); var r = PairedEdges.Aggregate(new[] { v, v, v });
                Check(r != null && r.Width == 720 && r.Height == 432 && Math.Abs(r.Ratio - 64.0 / 27) < 1e-12);
            });
            test("One location cannot establish a title ratio", () => Check(PairedEdges.Aggregate(new[] { Vote(Picture()) }) == null));
            test("Black frames do not invent boundaries", () => {
                var p = PairedEdges.Profile(new byte[720 * 576], 720, 576, 0, 1);
                var v = Vote(p); Check(v.X == null && v.Y == null);
                Check(PairedEdges.Aggregate(new[] { v, v, v }) == null);
            });
            test("Isolated windowboxed picture remains unknown", () => {
                var v = Vote(Picture(100, 100, 100, 100)); Check(PairedEdges.Aggregate(new[] { v, v, v }) == null);
            });
            test("Axes from separate locations cannot invent a rectangle", () => {
                var v = Vote(Picture());
                var x = new PairedEdges.Vote { Width=720, Height=576, Sar=v.Sar, Coded=v.Coded, X=v.X };
                var y = new PairedEdges.Vote { Width=720, Height=576, Sar=v.Sar, Coded=v.Coded, Y=v.Y };
                Check(PairedEdges.Aggregate(new[] {x,x,x,y,y,y}) == null);
            });
            test("Mixed coded geometry is rejected", () => {
                var v = Vote(Picture()); var other = Vote(Picture()); other.Sar = 1;
                Check(PairedEdges.Aggregate(new[] {v,v,v,other}) == null);
            });
            test("Real coexisting alternative rectangles produce a range", () => {
                var a = Vote(Picture()); var b = Vote(Picture(0,0,0,0));
                var r = PairedEdges.Aggregate(new[] {a,a,a,a,b,b,b});
                Check(r != null && r.Variable && r.MinRatio < r.MaxRatio);
            });
            test("Two clear bands reject one band of local edge clutter", () => {
                var p = Picture(); for (int i=0;i<576;i++) p.Rows[0][i]=128;
                var v=Vote(p); Check(v.Y.A==72 && v.Y.B==72);
            });
            test("Unsustained threshold crossings do not become edges", () => {
                var bands=Enumerable.Range(0,3).Select(_ => new double[576]).ToArray();
                foreach(var b in bands) b[20]=128;
                Check(PairedEdges.GetPair(bands)==null);
            });
            test("Field recovery preserves original indices and excludes lead-in", () => {
                var p=Picture(); p.Index=15; var q=Picture(); q.Index=17;
                var r=Picture(); r.Index=30; var s=Picture(); s.Index=40;
                var retained=PairedEdges.RetainFullDecode(new List<PairedEdges.Picture>{p,q,r,s});
                Check(retained.Count==3 && retained[0].Index==17);
                s.Suspect=true; Check(PairedEdges.RetainFullDecode(new List<PairedEdges.Picture>{p,q,r,s}).Count==0);
            });
            test("Single missing field requests full decoding", () => {
                var p=Picture(); foreach(var band in p.Rows) for(int y=0;y<576;y+=2)band[y]=0;
                Check(PairedEdges.SuspectFields(p.Rows)); Check(!PairedEdges.SuspectFields(Picture().Rows));
            });
            test("Even-sized medians match numerical prototype", () => Check(PairedEdges.Percentile(new double[]{1,2,7,8},.5)==4.5));
            test("Decoder protocol rejects incomplete and oversized results", () => {
                foreach(string text in new[]{"", "{\"end\":true,\"protocol\":1,\"decoded\":1}\n", new string('x',4097)}) {
                    bool rejected=false;
                    try { using(var stream=new MemoryStream(Encoding.ASCII.GetBytes(text)))DvdFrameDecoder.ReadRecords(stream); }
                    catch(InvalidDataException){rejected=true;} catch(IOException){rejected=true;} Check(rejected);
                }
            });
            test("Decoder protocol omits flagged pictures without losing indices", () => {
                string record="{\"index\":0,\"w\":720,\"h\":576,\"sar_num\":1,\"sar_den\":1,\"flags\":1,\"decode_error_flags\":0,\"bytes\":0}\n";
                using(var stream=new MemoryStream(Encoding.ASCII.GetBytes(record+"{\"end\":true,\"protocol\":1,\"decoded\":1}\n")))
                    Check(DvdFrameDecoder.ReadRecords(stream).Count==0);
            });
        }
    }
}
