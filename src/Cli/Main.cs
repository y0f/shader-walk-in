using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using WalkIn;

// walkin <in folder> <out folder>: swaps the camera of every .glsl file. The result of each goes to report.json.
if (args.Length != 2) { Console.Error.WriteLine("usage: walkin <in folder> <out folder>"); return 2; }
Directory.CreateDirectory(args[1]);
File.WriteAllText(Path.Combine(args[1], "prelude.glsl"), CameraSwap.Prelude);
var report = Directory.GetFiles(args[0], "*.glsl").OrderBy(f => f).Select(f =>
{
    string id = Path.GetFileNameWithoutExtension(f), outFile = Path.Combine(args[1], id + ".glsl");
    File.Delete(outFile);
    try
    {
        var s = CameraSwap.Run(File.ReadAllText(f));
        File.WriteAllText(outFile, s.Code);
        return new { id, ok = true, origin = s.Origin, direction = s.Direction, line = s.Line, how = s.How, error = (string?)null };
    }
    catch (ShaderException e) { return new { id, ok = false, origin = "", direction = "", line = e.Line, how = "", error = (string?)e.Message }; }
}).ToList();
File.WriteAllText(Path.Combine(args[1], "report.json"), JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true }));
foreach (var r in report) Console.WriteLine($"{r.id}  {(r.ok ? $"{r.origin} | {r.direction} | line {r.line} | {r.how}" : "FAILED " + r.error)}");
return 0;
