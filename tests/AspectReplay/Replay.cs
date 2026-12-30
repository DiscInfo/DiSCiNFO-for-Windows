using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using BDInfo.DVD;
class Replay
{
    static void Check(bool ok,string message) { if(!ok)throw new Exception(message); }
    static void Pair(BinaryReader b,PairedEdges.Pair p) {
        int a=b.ReadInt32(),c=b.ReadInt32();
        Check(a<0?p==null:p!=null&&p.A==a&&p.B==c,"Sample pair mismatch");
    }
    static double[][] Bands(BinaryReader b,int length) {
        var bands=new double[3][];
        for(int i=0;i<3;i++){bands[i]=new double[length];for(int j=0;j<length;j++)bands[i][j]=b.ReadDouble();}return bands;
    }
    static int Main(string[] args) {
        if(args[0]=="native") {
            // TSV: chunk, expected X-left/right, Y-top/bottom; -1 means abstain.
            int count=0;
            foreach(var line in File.ReadLines(args[2])){
                var f=line.Split('\t');var v=DvdFrameDecoder.Measure(args[1],File.ReadAllBytes(f[0]),16.0/9);
                int[] e=f.Skip(1).Select(int.Parse).ToArray();
                Check(e[0]==-2?v==null:v!=null&&(e[0]<0?v.X==null:v.X!=null&&v.X.A==e[0]&&v.X.B==e[1])&&(e[2]<0?v.Y==null:v.Y!=null&&v.Y.A==e[2]&&v.Y.B==e[3]),"Native fixture mismatch: "+Path.GetFileName(Path.GetDirectoryName(f[0]))+" "+f[0]);
                count++;
            }
            Console.WriteLine("Native fixture samples matched: "+count);return 0;
        }
        using(var b=new BinaryReader(File.OpenRead(args[0]))){
            int titles=b.ReadInt32(),samples=0,frames=0;
            for(int t=0;t<titles;t++){
                int n=b.ReadInt32();var votes=new List<PairedEdges.Vote>();
                for(int s=0;s<n;s++){
                    int w=b.ReadInt32(),h=b.ReadInt32();double sar=b.ReadDouble(),coded=b.ReadDouble();int count=b.ReadInt32();
                    var pictures=new List<PairedEdges.Picture>();
                    for(int i=0;i<count;i++)pictures.Add(new PairedEdges.Picture{Width=w,Height=h,Sar=sar,Index=i,Rows=Bands(b,h),Columns=Bands(b,w)});
                    var v=PairedEdges.Sample(pictures,coded);Pair(b,v.X);Pair(b,v.Y);votes.Add(v);samples++;frames+=count;
                }
                bool expected=b.ReadInt32()!=0;var r=PairedEdges.Aggregate(votes);
                Check(expected==(r!=null),"Title availability mismatch "+t);
                if(expected){int w=b.ReadInt32(),h=b.ReadInt32();double ratio=b.ReadDouble();int joint=b.ReadInt32();
                    Check(r.Width==w&&r.Height==h&&Math.Abs(r.Ratio-ratio)<1e-12&&r.Joint==joint,"Title measurement mismatch "+t);}
            }
            Check(b.BaseStream.Position==b.BaseStream.Length,"Trailing data");
            Console.WriteLine($"Matched {titles} titles, {samples} sample pairs, {frames} frame profiles (crop, ratio, joint support).");
        }return 0;
    }
}
