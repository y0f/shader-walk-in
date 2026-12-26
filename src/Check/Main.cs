using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using WalkIn;

// check <set> [id ...]: draws the converted shaders of out/<set>/hlsl and compares them with the originals that prototype/reference.mjs drew.
// check --draw <prelude> <shader> <picture> <up|down>: draws one shader, with the first row at the bottom or at the top. This runs in a process of its own, because the compiler can hang or crash.
if (args.Length == 5 && args[0] == "--draw")
{
    try
    {
        File.WriteAllBytes(args[3], Direct3D.Draw(File.ReadAllText(args[1]), File.ReadAllText(args[2]), args[4] == "down", () => Console.WriteLine("compiled"), Path.Combine(Path.GetDirectoryName(args[1])!, "textures")));
        return 0;
    }
    catch (InvalidDataException e) { Console.Error.Write(e.Message); return 3; }
    catch (IOException e) { Console.Error.Write(e.Message); return 4; }
}
if (args.Length == 0) { Console.Error.WriteLine("usage: check <set> [id ...]"); return 2; }
Process.GetCurrentProcess().PriorityClass = ProcessPriorityClass.BelowNormal; // the processes started from here inherit it
string set = args[0], dir = Path.Combine("out", set, "hlsl"), drawn = Path.Combine(dir, "drawn"), shots = Path.Combine(dir, "shots");
var only = args.Skip(1).ToList();
bool tests = File.Exists(Path.Combine("prototype", "tests", set + ".json")); // language tests must draw white, exactly, and both ways up
var json = new JsonSerializerOptions { WriteIndented = true, PropertyNamingPolicy = JsonNamingPolicy.CamelCase, PropertyNameCaseInsensitive = true };
var report = JsonSerializer.Deserialize<List<Converted>>(File.ReadAllText(Path.Combine(dir, "hlsl-report.json")), json)!;
foreach (string id in only) if (report.All(r => r.Id != id)) { Console.Error.WriteLine($"{id} is not in corpus/{set}"); return 2; }
Directory.CreateDirectory(drawn);
if (only.Count > 0) Directory.CreateDirectory(shots);

var work = report.Where(r => only.Count == 0 || only.Contains(r.Id)).ToArray();
var results = new Result[work.Length];
int jobs = int.TryParse(Environment.GetEnvironmentVariable("JOBS"), out int j) ? j : 8;
Parallel.ForEach(System.Collections.Concurrent.Partitioner.Create(Enumerable.Range(0, work.Length), System.Collections.Concurrent.EnumerablePartitionerOptions.NoBuffering),
    new ParallelOptions { MaxDegreeOfParallelism = jobs }, i => results[i] = One(work[i]));
if (only.Count == 0) File.WriteAllText(Path.Combine(dir, "match.json"), JsonSerializer.Serialize(results, json));
Summary();
return results.Any(r => r.Status is "differs" or "hlsl-error" or "hlsl-timeout" || tests && r.Status != "match") ? 1 : 0;

Result One(Converted c)
{
    var originals = new[] { "swiftshader", "warp" }.Select(b => (Name: b, Error: JsonSerializer.Deserialize<Reference>(File.ReadAllText(Path.Combine(dir, "ref", $"{c.Id}.{b}.json")), json)!.Error))
        .Select(o => (o.Name, o.Error, Picture: o.Error == null ? File.ReadAllBytes(Path.Combine(dir, "ref", $"{c.Id}.{o.Name}.raw")) : null)).ToArray();
    if (tests)
        originals = originals.Select(o => o.Picture == null || Picture.White(o.Picture) ? o : (o.Name, "does not draw white", null)).ToArray();
    var good = originals.Where(o => o.Picture != null).ToArray();
    var r = new Result { Id = c.Id, Originals = tests || good.Length < 2 ? null : Round(Picture.Share(good[0].Picture!, good[1].Picture!)), OriginalError = string.Join("; ", originals.Where(o => o.Error != null).Select(o => $"{o.Name}: {First(o.Error!)}")) };
    if (r.OriginalError == "")
        r.OriginalError = null;
    if (!tests && good.Any(o => Picture.Flat(o.Picture!)))
        r.Flag = "flat-picture";
    byte[]? picture = null, against = null;
    if (good.Length == 0)
    {
        r.Status = "original-fails";
        r.Error = r.OriginalError;
    }
    else if (!c.Ok)
    {
        r.Status = "refused";
        r.Error = c.Error;
    }
    else
    {
        (r.Status, r.Error, picture) = Draw(c.Id, "up");
        if (tests && picture != null && Picture.White(picture))
            (r.Status, r.Error, picture) = Draw(c.Id, "down");
        if (picture != null)
        {
            var best = good.Select(o => (o.Name, o.Picture, Share: tests ? Picture.White(picture) ? 1 : 0 : Picture.Share(picture, o.Picture!))).MaxBy(o => o.Share);
            against = best.Picture;
            r.Share = Round(best.Share);
            r.Against = best.Name;
            r.Status = best.Share >= .9 ? "match" : "differs";
        }
    }
    if (only.Count > 0)
        Picture.Save(Path.Combine(shots, c.Id + ".png"), new[] { originals[0].Picture, originals[1].Picture, picture }, against);
    return r;
}

(string, string?, byte[]?) Draw(string id, string way)
{
    const int seconds = 60;
    string file = Path.Combine(drawn, id + ".raw");
    File.Delete(file);
    for (int attempt = 1; ; attempt++)
    {
        using var p = Process.Start(new ProcessStartInfo(Environment.ProcessPath!, new[] { "--draw", Path.Combine(dir, "prelude.hlsl"), Path.Combine(dir, id + ".hlsl"), file, way }) { RedirectStandardOutput = true, RedirectStandardError = true })!;
        var said = p.StandardOutput.ReadToEndAsync();
        var error = p.StandardError.ReadToEndAsync();
        if (!p.WaitForExit(seconds * 1000))
        {
            p.Kill();
            p.WaitForExit();
            return ("hlsl-timeout", (said.Result == "" ? "compiling" : "drawing") + $" took more than {seconds} s", null);
        }
        if (p.ExitCode == 0)
            return ("", null, File.ReadAllBytes(file));
        if (p.ExitCode == 3)
            return ("hlsl-error", error.Result.Split('\n').FirstOrDefault(l => l.Contains("error")) ?? error.Result, null);
        // The device can be lost when the machine is busy, so that gets a second chance.
        if (attempt == 2)
            return ("hlsl-error", (said.Result == "" ? "the compiler crashed" : "compiled, but could not be drawn") + $" (exit code 0x{p.ExitCode:X}): " + First(error.Result), null);
    }
}

void Summary()
{
    foreach (var g in results.Where(r => r.Status != "match" || only.Count > 0).GroupBy(r => r.Status).OrderBy(g => g.Key))
    {
        Console.WriteLine($"{g.Key} ({g.Count()})");
        foreach (var r in g)
            Console.WriteLine($"  {r.Id}  {(r.Share == null ? "" : $"{r.Share:P1} of {r.Against}  ")}{(r.Originals < .9 ? $"originals agree {r.Originals:P1}  " : "")}{r.Flag} {r.Error}");
    }
    var match = results.Where(r => r.Status == "match").ToList();
    int count = results.Count(r => r.Status != "original-fails");
    Console.WriteLine($"{set}: {match.Count} of {count} match" + string.Concat(results.GroupBy(r => r.Status).Where(g => g.Key != "match").OrderBy(g => g.Key).Select(g => $", {g.Count()} {g.Key}")));
    if (tests)
        return;
    var flat = match.Where(r => r.Flag != null).ToList();
    var both = results.Where(r => r.Originals != null).ToList();
    var apart = both.Where(r => r.Originals < .9).ToList();
    Console.WriteLine($"closest to: {string.Join(", ", match.GroupBy(r => r.Against).Select(g => $"{g.Key} {g.Count()}"))}");
    Console.WriteLine($"matches that say little, because a single colour would match as well: {flat.Count}  {string.Join(" ", flat.Select(r => r.Id))}");
    Console.WriteLine($"the two originals differ from each other: {apart.Count} of {both.Count}  {string.Join(" ", apart.Select(r => r.Id))}");
}

static double Round(double x) => Math.Floor(x * 1e4) / 1e4; // never up, so that 89.99% does not read as 90%
static string First(string s) => s.Trim().Split('\n')[0];

record Converted(string Id, bool Ok, int Line, string? Error);
record Reference(string? Error);
class Result
{
    public string Id { get; set; } = "";
    public string Status { get; set; } = "";
    public double? Share { get; set; }
    public string? Error { get; set; }
    /// <summary>The original that the result is closest to, and the share in which the two originals agree with each other.</summary>
    public string? Against { get; set; }
    public double? Originals { get; set; }
    public string? OriginalError { get; set; }
    public string? Flag { get; set; }
}
