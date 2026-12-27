using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace WalkIn
{
    /// <summary>
    /// A shader with several passes: finds the pass with the camera, which becomes the place, and the buffers that it needs.
    /// Whatever comes after that pass, such as a blur over the finished picture, is left out.
    /// </summary>
    public sealed class Passes
    {
        public static readonly string[] Names = { "Image", "Buffer A", "Buffer B", "Buffer C", "Buffer D" };
        /// <summary>What a channel can hold besides a texture: "A" to "D" for a buffer, and nothing at all, which is black.</summary>
        public const string Black = "Black";

        /// <summary>Goes in front of every pass.</summary>
        public string Common = "";
        /// <summary>The image and buffer A to D.</summary>
        public readonly string[] Code = { "", "", "", "", "" };
        /// <summary>Per pass what its channels read: "2D", "3D", "Cube", "A" to "D", Black, or nothing to guess it.</summary>
        public readonly string[][] Reads = Enumerable.Range(0, 5).Select(i => new[] { "", "", "", "" }).ToArray();
        /// <summary>The pass to walk in, or -1 to find it.</summary>
        public int Chosen = -1;
        public CameraSwap.Manual Manual;
        /// <summary>The pass that the camera was set by hand for. In another one it is not used.</summary>
        public int ManualPass;

        /// <summary>The pass that becomes the place.</summary>
        public int Main { get; private set; }
        /// <summary>The buffers that have to be drawn, in order. 1 is buffer A.</summary>
        public List<int> Buffers { get; private set; }
        /// <summary>The place mixes with its own last picture, which cannot follow a head. That channel stays black.</summary>
        public bool ReadsItself { get; private set; }
        /// <summary>Settings of the pass that becomes the place.</summary>
        public List<Setting> Settings { get; private set; }
        readonly Dictionary<int, List<Setting>> shared = new Dictionary<int, List<Setting>>();
        readonly string[][] found = new string[5][];

        public bool Several => Code.Skip(1).Any(c => !string.IsNullOrWhiteSpace(c));
        bool Has(int pass) => !string.IsNullOrWhiteSpace(Code[pass]);
        int Offset => Common == "" ? 0 : Common.Count(c => c == '\n') + 1;
        public string Full(int pass) => Common == "" ? Code[pass] : Common + "\n" + Code[pass];
        /// <summary>What every channel of a pass reads, after Find.</summary>
        public string[] ReadsOf(int pass) => found[pass];
        /// <summary>The buffer that a channel reads, or 0.</summary>
        public int BufferAt(int pass, int channel) => found[pass][channel].Length == 1 ? found[pass][channel][0] - 'A' + 1 : 0;
        /// <summary>What the converter has to know about the channels: a buffer is a flat texture.</summary>
        public string[] Kinds(int pass) => found[pass].Select(r => r.Length == 1 || r == Black ? "2D" : r).ToArray();
        public List<Setting> SettingsOf(int buffer) => shared[buffer];

        /// <summary>builtIn changes the values of settings before they are looked at.</summary>
        public Passes Find(Action<List<Setting>> builtIn = null)
        {
            for (int p = 0; p < 5; p++)
                found[p] = Enumerable.Range(0, 4).Select(c => Reads[p][c] != "" ? Reads[p][c] : c + 1 < 5 && Has(c + 1) && Regex.IsMatch(Bare(Code[p]), @"\biChannel" + c + @"\b") ? ((char)('A' + c)).ToString() : "").ToArray();
            Main = Chosen >= 0 && Has(Chosen) ? Chosen : Manual != null && Has(ManualPass) ? ManualPass : WithCamera();

            // everything that the place reads, also through another buffer
            var need = new HashSet<int>();
            var todo = new Stack<int>(new[] { Main });
            ReadsItself = false;
            while (todo.Count > 0)
            {
                int p = todo.Pop();
                for (int c = 0; c < 4; c++)
                {
                    int b = BufferAt(p, c);
                    if (b == 0)
                        continue;
                    if (b == Main || !Has(b))
                    {
                        ReadsItself |= b == Main;
                        found[p][c] = Black;
                    }
                    else if (need.Add(b))
                        todo.Push(b);
                }
            }
            Buffers = need.OrderBy(b => b).ToList();

            Settings = Where(Main, () => WalkIn.Settings.Find(Full(Main)));
            // a setting of the common part has to be the same in every pass
            shared.Clear();
            foreach (var b in Buffers)
                shared[b] = Where(b, () => WalkIn.Settings.Find(Full(b))).Where(s => s.Line <= Offset && Settings.Any(m => m.Line <= Offset && m.Name == s.Name && m.Type == s.Type)).ToList();
            foreach (var m in Settings.Where(m => m.Line <= Offset))
                m.Live &= shared.Values.SelectMany(l => l).Where(s => s.Name == m.Name).All(s => s.Live);
            // which values can be built in is only known now
            builtIn?.Invoke(Settings);
            foreach (var s in shared.Values.SelectMany(l => l))
            {
                var m = Settings.First(x => x.Name == s.Name);
                s.Live = m.Live;
                s.Value = m.Value;
                s.Color = m.Color;
                s.Min = m.Min;
                s.Max = m.Max;
            }
            return this;
        }

        int WithCamera()
        {
            ShaderException first = null;
            for (int p = 0; p < 5; p++)
            {
                if (!Has(p))
                    continue;
                try
                {
                    Where(p, () => CameraSwap.Run(Full(p) + Pragmas(Kinds(p)), Lines(p)));
                    return p;
                }
                catch (ShaderException e)
                {
                    // a mistake in the code must not make another pass the place
                    if (!e.Message.Contains("no camera ray") || !Several)
                        throw;
                    first = first ?? e;
                }
            }
            throw first ?? new ShaderException(0, "Paste a shader first.");
        }
        public static string Pragmas(IReadOnlyList<string> kinds) => kinds == null ? "" : string.Concat(kinds.Select((t, i) => string.IsNullOrEmpty(t) ? "" : "\n#pragma iChannel" + i + " " + t));

        /// <summary>The camera that was set by hand, with the line in the text of the common part and the pass together.</summary>
        public CameraSwap.Manual Lines(int pass) => Manual == null || pass != ManualPass ? null : new CameraSwap.Manual { Origin = Manual.Origin, Direction = Manual.Direction, Line = Manual.Line + Offset };

        /// <summary>Runs something on a pass. A mistake is reported with the tab and the line in that tab.</summary>
        public T Where<T>(int pass, Func<T> what)
        {
            try
            {
                return what();
            }
            catch (ShaderException e) when (Several || Common != "")
            {
                string text = Regex.Replace(e.Message, @"^line \d+: ", "");
                bool common = e.Line > 0 && e.Line <= Offset;
                throw new ShaderException(0, (common ? "Common" : Names[pass]) + (e.Line > 0 ? ", line " + (common ? e.Line : e.Line - Offset) : "") + ": " + text);
            }
        }
        /// <summary>The variables of a pass that can be the camera, with their line in that tab.</summary>
        public static List<KeyValuePair<string, int>> Vectors(string common, string code)
        {
            int offset = string.IsNullOrEmpty(common) ? 0 : common.Count(c => c == '\n') + 1;
            return CameraSwap.Vectors(offset == 0 ? code : common + "\n" + code).Where(v => v.Value > offset).Select(v => new KeyValuePair<string, int>(v.Key, v.Value - offset)).ToList();
        }
        static string Bare(string s) => Regex.Replace(s, @"//[^\n]*|/\*.*?\*/", "", RegexOptions.Singleline);
    }
}
