using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using WalkIn;

// walkin <in folder> <out folder>: swaps the camera of every .glsl file. The result of each goes to report.json.
// walkin hlsl <in folder> <out folder>: converts every .glsl file to HLSL. The result of each goes to hlsl-report.json.
if (args.Length == 3 && args[0] == "hlsl") return ToHlsl(args[1], args[2]);
if (args.Length != 2) { Console.Error.WriteLine("usage: walkin [hlsl] <in folder> <out folder>"); return 2; }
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

static int ToHlsl(string from, string to)
{
    Directory.CreateDirectory(to);
    File.WriteAllText(Path.Combine(to, "prelude.hlsl"), Hlsl.Prelude);
    var report = Directory.GetFiles(from, "*.glsl").OrderBy(f => f).Select(f =>
    {
        string id = Path.GetFileNameWithoutExtension(f), outFile = Path.Combine(to, id + ".hlsl");
        File.Delete(outFile);
        try { File.WriteAllText(outFile, Hlsl.Convert(File.ReadAllText(f))); return new { id, ok = true, line = 0, error = (string?)null }; }
        catch (ShaderException e) { return new { id, ok = false, line = e.Line, error = (string?)e.Message }; }
    }).ToList();
    File.WriteAllText(Path.Combine(to, "hlsl-report.json"), JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true }));
    foreach (var r in report) if (!r.ok) Console.WriteLine($"{r.id}  FAILED {r.error}");
    Console.WriteLine($"{report.Count(r => r.ok)} of {report.Count} converted");
    return 0;
}
