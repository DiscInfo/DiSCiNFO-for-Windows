using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using BDInfo;
using BDInfo.DVD;
class RealDiscs
{
    static int Main(string[] args)
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        int checkedTitles=0;
        using(var plan=JsonDocument.Parse(File.ReadAllText(args[0])))
        foreach(var title in plan.RootElement.EnumerateArray())
        {
            if(!title.GetProperty("dvd").GetBoolean())continue;
            string name=title.GetProperty("disc").GetString();
            string input=title.GetProperty("samples")[0].GetProperty("path").GetString();
            string folder=Path.GetDirectoryName(Path.GetDirectoryName(input));
            var bd=new BDROM(folder);
            try {
                bd.Scan();
                var playlist=bd.PlaylistFiles[title.GetProperty("playlist").GetString()];
                var result=VisibleAspectRatio.Measure(bd,playlist);
                JsonDocument reference=null;
                foreach(var f in Directory.GetFiles(args[1],"result.json",SearchOption.AllDirectories)) {
                    var d=JsonDocument.Parse(File.ReadAllText(f));
                    if(d.RootElement.GetProperty("disc").GetString()==name){reference=d;break;} d.Dispose();
                }
                if(reference==null)throw new Exception("Missing reference: "+name);
                using(reference){
                    var expected=reference.RootElement.GetProperty("comparison").GetProperty("paired_legacy_width");
                    if(result==null || result.Width!=expected.GetProperty("crop")[0].GetInt32() || result.Height!=expected.GetProperty("crop")[1].GetInt32() || Math.Abs(result.Ratio-expected.GetProperty("ratio").GetDouble())>1e-12)
                        throw new Exception("Production scan mismatch: "+name+" "+result);
                }
                Console.WriteLine("PASS "+name+" "+result);checkedTitles++;
            } finally {bd.CloseDiscImage();}
        }
        Console.WriteLine("Production DVD measurements matched: "+checkedTitles);return checkedTitles==0?1:0;
    }
}
