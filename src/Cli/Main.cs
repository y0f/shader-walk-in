using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using WalkIn;

CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
// walkin <in folder> <out folder>: swaps the camera of every .glsl file. The result of each goes to report.json.
// walkin unity <in folder> <out folder>: writes a Unity shader for every .glsl file, one that finds its camera and one that draws at a lower resolution.
// walkin settings <in folder> <out folder>: the same as hlsl, with every setting as a value that the compiler does not know. Lists the settings.
// walkin passes <in folder> <out folder>: the same as unity for shaders with several passes, from the files of prototype/select_passes.py. Writes the pass that became the place and its buffers.
// walkin hlsl <in folder> <out folder>: converts every .glsl file to HLSL. The result of each goes to hlsl-report.json.
if (args.Length == 3 && args[0] == "hlsl") return ToHlsl(args[1], args[2], false);
if (args.Length == 3 && args[0] == "settings") return ToHlsl(args[1], args[2], true);
if (args.Length == 3 && args[0] == "unity") return ToUnity(args[1], args[2]);
if (args.Length == 3 && args[0] == "passes") return ToPasses(args[1], args[2]);
if (args.Length != 2) { Console.Error.WriteLine("usage: walkin [hlsl | settings | unity | passes] <in folder> <out folder>"); return 2; }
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
        return new
        {
            id,
            ok = true,
            origin = s.Origin,
            direction = s.Direction,
            line = s.Line,
            how = s.How,
            error = (string?)null
        };
    }
    catch (ShaderException e) { return new { id, ok = false, origin = "", direction = "", line = e.Line, how = "", error = (string?)e.Message }; }
}).ToList();
File.WriteAllText(Path.Combine(args[1], "report.json"), JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true }));
foreach (var r in report) Console.WriteLine($"{r.id}  {(r.ok ? $"{r.origin} | {r.direction} | line {r.line} | {r.how}" : "FAILED " + r.error)}");
return 0;

static int ToHlsl(string from, string to, bool settings)
{
    Directory.CreateDirectory(to);
    File.WriteAllText(Path.Combine(to, "prelude.hlsl"), Hlsl.Prelude);
    var report = Directory.GetFiles(from, "*.glsl").OrderBy(f => f).Select(f =>
    {
        string id = Path.GetFileNameWithoutExtension(f), outFile = Path.Combine(to, id + ".hlsl");
        File.Delete(outFile);
        try
        {
            File.WriteAllText(outFile, settings ? WithSettings(id, File.ReadAllText(f)) : Hlsl.Convert(File.ReadAllText(f)));
            return new
            {
                id,
                ok = true,
                line = 0,
                error = (string?)null
            };
        }
        catch (ShaderException e) { return new { id, ok = false, line = e.Line, error = (string?)e.Message }; }
    }).ToList();
    File.WriteAllText(Path.Combine(to, "hlsl-report.json"), JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true }));
    foreach (var r in report)
        if (!r.ok)
            Console.WriteLine($"{r.id}  FAILED {r.error}");
    Console.WriteLine($"{report.Count(r => r.ok)} of {report.Count} converted");
    return 0;
}

static int ToUnity(string from, string to)
{
    Directory.CreateDirectory(to);
    int ok = 0, all = 0;
    foreach (var f in Directory.GetFiles(from, "*.glsl").OrderBy(f => f))
    {
        string id = Path.GetFileNameWithoutExtension(f), source = File.ReadAllText(f), file = Path.Combine(to, id);
        all++;
        File.Delete(file + ".shader");
        File.Delete(file + ".probe.shader");
        File.Delete(file + ".picture.shader");
        try
        {
            var settings = Settings.Find(source);
            File.WriteAllText(file + ".shader", UnityShader.Write("Walk-in/" + id, source, UnityShader.Kind.Walk, settings));
            File.WriteAllText(file + ".probe.shader", UnityShader.Write("Hidden/Walk-in probe/" + id, source, UnityShader.Kind.Probe, settings));
            File.WriteAllText(file + ".picture.shader", UnityShader.Write("Hidden/Walk-in picture/" + id, source, UnityShader.Kind.Picture, settings));
            ok++;
        }
        catch (ShaderException e) { Console.WriteLine($"{id}  FAILED {e.Message}"); }
    }
    Console.WriteLine($"{ok} of {all} written");
    return 0;
}

// iSampleRate is 0 in the test bench, but the compiler cannot know that
static string WithSettings(string id, string source)
{
    var all = Settings.Find(source);
    foreach (var s in all)
        Console.WriteLine($"{id}\t{(s.Live ? "live" : "built in")}\t{(s.Color ? "color" : s.Type)}\t{s.Name}\t{Settings.Print(s)}\t{s.Note}");
    return Hlsl.Convert(Settings.Apply(source, all), all.Where(s => s.Live).ToDictionary(s => s.Name, s => s.Type == "int" ? $"({Settings.Print(s)} + (int)iSampleRate)" : s.Type == "bool" ? $"(iSampleRate == {(s.Value[0] != 0 ? 0 : 1)})" : s.Type == "float" ? $"({s.Value[0]:R} + iSampleRate)" : $"(float{s.Type[3]}({string.Join(", ", s.Value.Select(x => x.ToString("R")))}) + iSampleRate)"));
}

static int ToPasses(string from, string to)
{
    Directory.CreateDirectory(to);
    using var listed = JsonDocument.Parse(File.ReadAllText(Path.Combine(from, "passes.json")));
    string[] files = { "image", "buffer_a", "buffer_b", "buffer_c", "buffer_d" };
    var report = listed.RootElement.EnumerateObject().Select(shader =>
    {
        try
        {
            var p = new Passes { Common = File.ReadAllText(Path.Combine(from, shader.Name + ".common.txt")) };
            foreach (var pass in shader.Value.EnumerateObject())
            {
                int i = Array.IndexOf(files, pass.Name);
                p.Code[i] = File.ReadAllText(Path.Combine(from, shader.Name + "." + pass.Name + ".txt"));
                Array.Fill(p.Reads[i], Passes.Black);
                foreach (var c in pass.Value.EnumerateArray())
                    p.Reads[i][c[0].GetInt32()] = c[1].GetString() == "key" ? Passes.Black : c[1].GetString()!;
            }
            p.Find();
            foreach (var kind in new[] { UnityShader.Kind.Walk, UnityShader.Kind.Probe })
                File.WriteAllText(Path.Combine(to, shader.Name + "." + kind + ".shader"), p.Where(p.Main, () => UnityShader.Write("Passes/" + kind + "/" + shader.Name, p.Full(p.Main), kind, p.Settings, "", null, p.Kinds(p.Main))));
            foreach (int b in p.Buffers)
                File.WriteAllText(Path.Combine(to, shader.Name + "." + files[b] + ".shader"), p.Where(b, () => UnityShader.Write("Passes/" + files[b] + "/" + shader.Name, p.Full(b), UnityShader.Kind.Buffer, p.SettingsOf(b), "", null, p.Kinds(b))));
            return new { id = shader.Name, main = p.Main, buffers = p.Buffers.ToArray(), reads = Enumerable.Range(0, 5).Select(i => p.ReadsOf(i)).ToArray(), itself = p.ReadsItself, error = (string?)null };
        }
        catch (ShaderException e) { return new { id = shader.Name, main = -1, buffers = new int[0], reads = new string[0][], itself = false, error = (string?)e.Message }; }
    }).ToList();
    File.WriteAllText(Path.Combine(to, "passes-report.json"), JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true }));
    foreach (var r in report)
        Console.WriteLine(r.id + "  " + (r.error != null ? "FAILED " + r.error : Passes.Names[r.main] + (r.itself ? ", reads itself" : "") + (r.buffers.Length > 0 ? ", needs " + string.Join(" ", r.buffers.Select(b => Passes.Names[b])) : "")));
    return 0;
}
