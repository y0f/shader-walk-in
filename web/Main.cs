using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices.JavaScript;
using System.Text;
using System.Text.Json;
using WalkIn;

// The converter of the Unity package in the browser. The page draws with WebGL, so it gets GLSL instead of HLSL.
[System.Runtime.Versioning.SupportedOSPlatform("browser")]
public static partial class Web
{
    public static void Main() { }

    /// <summary>In: { code: [image, A, B, C, D], common, reads: [[4 texts] x 5], values: { name: [numbers] }, fixed: whether every setting is built in }. Out: what app.js needs to draw it, or { error }.</summary>
    [JSExport]
    internal static string Convert(string json)
    {
        using var buffer = new MemoryStream();
        using (var w = new Utf8JsonWriter(buffer))
        {
            w.WriteStartObject();
            try
            {
                Convert(JsonDocument.Parse(json).RootElement, w);
            }
            catch (ShaderException e)
            {
                w.WriteString("error", e.Message);
            }
            w.WriteEndObject();
        }
        return Encoding.UTF8.GetString(buffer.ToArray());
    }

    static void Convert(JsonElement a, Utf8JsonWriter w)
    {
        var p = new Passes { Common = a.GetProperty("common").GetString() };
        for (int i = 0; i < 5; i++)
        {
            p.Code[i] = a.GetProperty("code")[i].GetString();
            for (int c = 0; c < 4; c++)
                p.Reads[i][c] = a.GetProperty("reads")[i][c].GetString();
        }
        var values = a.GetProperty("values");
        bool built = a.GetProperty("fixed").GetBoolean();
        p.Find(all =>
        {
            foreach (var s in all)
            {
                s.Live &= !built;
                if (values.TryGetProperty(s.Name, out var v) && v.GetArrayLength() == s.Value.Length)
                    s.Value = v.EnumerateArray().Select(x => x.GetDouble()).ToArray();
            }
        });

        // everything is worked out before the first word is written, because each of these can fail
        string unity = p.Where(p.Main, () => UnityShader.Write("Walk-in/Web", p.Full(p.Main), UnityShader.Kind.Walk, p.Settings, "", null, p.Kinds(p.Main)));
        string kinds = Passes.Pragmas(p.Kinds(p.Main));
        var swap = p.Where(p.Main, () => CameraSwap.Run(Settings.Apply(p.Full(p.Main), p.Settings) + kinds));
        var buffers = p.Buffers.Select(b => new { b, unity = p.Where(b, () => UnityShader.Write("Walk-in/Web", p.Full(b), UnityShader.Kind.Buffer, p.SettingsOf(b), "", null, p.Kinds(b))) }).ToList();

        w.WriteString("name", Passes.Names[p.Main]);
        w.WriteBoolean("itself", p.ReadsItself);
        w.WriteBoolean("loop", swap.HasLoop);
        w.WriteString("prelude", CameraSwap.Prelude);
        w.WriteStartObject("place");
        Pass(w, p, p.Main, swap.Code, unity);
        w.WriteEndObject();
        w.WriteStartArray("buffers");
        foreach (var x in buffers)
        {
            w.WriteStartObject();
            Pass(w, p, x.b, Settings.Apply(p.Full(x.b), p.SettingsOf(x.b)), x.unity);
            w.WriteEndObject();
        }
        w.WriteEndArray();
        w.WriteStartArray("settings");
        foreach (var s in p.Settings)
        {
            w.WriteStartObject();
            w.WriteString("name", s.Name);
            w.WriteString("label", UnityShader.Label(s.Name));
            w.WriteString("type", s.Type);
            w.WriteString("note", s.Note);
            w.WriteBoolean("live", s.Live);
            w.WriteBoolean("color", s.Color);
            w.WriteNumber("min", s.Min);
            w.WriteNumber("max", s.Max);
            w.WriteStartArray("value");
            foreach (double v in s.Value)
                w.WriteNumberValue(v);
            w.WriteEndArray();
            w.WriteEndObject();
        }
        w.WriteEndArray();
    }

    /// <summary>unity: the same pass for Unity. That is where it shows which kind of texture a channel turned out to hold.</summary>
    static void Pass(Utf8JsonWriter w, Passes p, int pass, string code, string unity)
    {
        w.WriteNumber("pass", pass);
        w.WriteString("code", code);
        w.WriteStartArray("reads");
        for (int c = 0; c < 4; c++)
        {
            string read = p.ReadsOf(pass)[c];
            w.WriteStringValue(read.Length == 1 || read == Passes.Black ? read : Hlsl.Channel(unity, c) ?? "");
        }
        w.WriteEndArray();
    }
}
