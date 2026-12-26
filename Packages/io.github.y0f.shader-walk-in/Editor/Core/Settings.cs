using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace WalkIn
{
    /// <summary>A number, colour or switch that the author gave a name, so that it can be changed without reading the code.</summary>
    public sealed class Setting
    {
        /// <summary>float, int, bool, vec2, vec3 or vec4. A bool without Live is a #define that is there or not.</summary>
        public string Name, Type, Note = ""; public double[] Value; public int Line;
        /// <summary>Whether it can change while the shader runs. The others are built in, because an #if, the size of an array or the length of a loop uses them.</summary>
        public bool Live; public bool Color; public double Min, Max;
        internal int From, To; internal bool Defined;
        public string Property => "_S_" + Name;
    }

    /// <summary>Finds the settings of a shader in its "#define NAME 1.0" and "const float NAME = 1.0;" lines.</summary>
    public static class Settings
    {
        const string Number = @"[-+]?[ \t]*(?:\d+\.?\d*|\.\d+)(?:[eE][-+]?\d+)?[fFuU]?";
        const string Value = @"\(?[ \t]*(?:" + Number + @"|true|false|vec[234][ \t]*\([ \t]*" + Number + @"(?:[ \t]*,[ \t]*" + Number + @")*[ \t]*\))[ \t]*\)?";
        static readonly Regex Define = new Regex(@"^[ \t]*#[ \t]*define[ \t]+(?<name>\w+)(?:[ \t]+(?<value>" + Value + @"))?[ \t]*\r?$", RegexOptions.Multiline);
        static readonly Regex Constant = new Regex(@"\bconst\s+(?:(?:highp|mediump|lowp)\s+)?(?<type>float|int|bool|vec[234])\s+(?<name>\w+)\s*=\s*(?<value>" + Value + @")\s*;");
        static readonly Regex Switched = new Regex(@"^[ \t]*//[ \t]*#[ \t]*define[ \t]+(?<name>\w+)[ \t]*(?://.*)?\r?$", RegexOptions.Multiline);
        static readonly Regex Directive = new Regex(@"^[ \t]*#[ \t]*(?<kind>\w+)(?<rest>[^\n]*)$", RegexOptions.Multiline);
        // numbers that belong to the mathematics, not to the picture
        static readonly Regex Maths = new Regex(@"^_*(M_)?((TWO|HALF|INV|ONE_OVER)_?)?(PI|TAU|PHI|E|SQRT\w*|GOLDEN\w*)(_?\d|_?HALF|_?INV)?$|^\w*(EPS|EPSILON|INFINITY)\w*$|^INF$|^(HASH|PRIME|SEED)\w*$|^(TRUE|FALSE|ZERO|ONE|UP|ZERO_?ONE)$", RegexOptions.IgnoreCase);

        // numbers that stand for a thing, such as MATERIAL_FLOOR or ID_SKY
        static readonly Regex Label = new Regex(@"^(MAT|MATERIAL|ID|OBJ|OBJECT|TYPE|KEY|CHAR|CH|MODE|STATE|HIT|TEX|SURF|SURFACE)_?(?!.*(DIST|SIZE|SCALE|EPS|MIN|MAX|STEP|COL|PRECISION|THRESH))[A-Z0-9_]*$|_(ID|MAT|MATERIAL|OBJ)$");
        static readonly Regex Whole = new Regex(@"^\d+\.?0*$");

        /// <summary>The same text with spaces for comments, so that every position stays the same.</summary>
        static string Bare(string s) => Regex.Replace(s, @"//[^\n]*|/\*.*?\*/", m => Regex.Replace(m.Value, @"[^\n]", " "), RegexOptions.Singleline);

        public static List<Setting> Find(string source)
        {
            string code = Bare(source);
            var all = new List<Setting>();
            var directives = Directive.Matches(code).Cast<Match>().ToList();
            Func<string, string, bool> has = (text, name) => Regex.IsMatch(text, @"\b" + name + @"\b");
            Func<string, bool> asked = name => directives.Any(d => d.Groups["kind"].Value != "define" && d.Groups["kind"].Value != "undef" && has(d.Groups["rest"].Value, name));
            Func<string, bool> once = name => directives.Count(d => (d.Groups["kind"].Value == "define" || d.Groups["kind"].Value == "undef") && Regex.IsMatch(d.Groups["rest"].Value, @"^[ \t]*" + name + @"\b")) == 1;

            foreach (Match m in Define.Matches(code))
            {
                string name = m.Groups["name"].Value;
                if (Maths.IsMatch(name) || !once(name))
                    continue;
                if (m.Groups["value"].Success)
                    Add(all, source, m, name, null, true, !asked(name));
                else if (asked(name))
                    all.Add(new Setting { Name = name, Type = "bool", Value = new[] { 1.0 }, From = m.Index, To = m.Index + m.Length, Defined = true, Line = LineOf(source, m.Index), Note = NoteAt(source, m.Index + m.Length) });
            }
            foreach (Match m in Constant.Matches(code))
                if (!Maths.IsMatch(m.Groups["name"].Value) && Depth(code, m.Index) == 0)
                    Add(all, source, m, m.Groups["name"].Value, m.Groups["type"].Value, false, true);
            foreach (Match m in Switched.Matches(source))
            {
                string name = m.Groups["name"].Value;
                if (!asked(name) || directives.Any(d => d.Groups["kind"].Value == "define" && has(d.Groups["rest"].Value, name)))
                    continue;
                all.Add(new Setting { Name = name, Type = "bool", Value = new[] { 0.0 }, From = m.Index, To = m.Index + m.Length, Defined = true, Line = LineOf(source, m.Index), Note = NoteAt(source, m.Index + m.Value.IndexOf(name, StringComparison.Ordinal) + name.Length) });
            }
            all = all.GroupBy(s => s.Name).Where(g => g.Count() == 1).Select(g => g.First()).OrderBy(s => s.From).ToList();
            foreach (var s in all.Where(s => s.Live))
                if (!Works(source, new[] { s }))
                {
                    s.Live = false;
                }
            // a loop with a length that is not known beforehand cannot be unrolled, which made one shader ten times slower
            var lengths = LoopLengths(source, all);
            foreach (var s in all.Where(s => lengths.Contains(s.Name)))
                s.Live = false;
            // each works alone; make sure that they work together
            var live = new List<Setting>();
            foreach (var s in all.Where(s => s.Live))
            {
                live.Add(s);
            }
            if (live.Count > 1 && !Works(source, live))
            {
                live.Clear();
                foreach (var s in all.Where(s => s.Live))
                {
                    live.Add(s);
                    if (!Works(source, live))
                    {
                        live.Remove(s);
                        s.Live = false;
                    }
                }
            }
            // what the picture never uses is not a setting
            var used = Tokens(source, all);
            return all.Where(s => !s.Live || used.Contains(s.Name)).ToList();
        }

        static HashSet<string> Tokens(string source, List<Setting> all)
        {
            try
            {
                return new HashSet<string>(Preprocessor.Run(Apply(source, all)).Where(t => t.Kind == Tok.Id).GroupBy(t => t.Text).Where(g => g.Count() > 1).Select(g => g.Key));
            }
            catch (ShaderException) { return new HashSet<string>(all.Select(s => s.Name)); }
        }

        static HashSet<string> LoopLengths(string source, List<Setting> all)
        {
            var found = new HashSet<string>();
            var live = all.Where(s => s.Live).ToList();
            if (live.Count == 0)
                return found;
            try
            {
                foreach (var loop in Parser.Parse(Apply(source, all)).Funcs.Where(f => f.Body != null).SelectMany(f => f.Body.All()).Where(n => n.Kind == K.For))
                {
                    // "i < STEPS", but not "t < FAR": the first is about the counter of the loop
                    var counters = new HashSet<Sym>(loop[0].All().Where(n => n.Kind == K.Var).Select(n => n.Sym));
                    foreach (var n in loop[1].All().Where(n => n.Kind == K.Binary && n.Kids.Any(k => k.Kind == K.Id && counters.Contains(k.Sym))))
                        foreach (var id in n.All().Where(x => x.Kind == K.Id && live.Any(s => s.Name == x.Text)))
                            found.Add(id.Text);
                }
            }
            catch (ShaderException) { }
            return found;
        }

        static bool Works(string source, IEnumerable<Setting> live)
        {
            var keep = live.ToList();
            var before = keep.Select(s => s.Live).ToList();
            keep.ForEach(s => s.Live = true);
            try
            {
                Hlsl.Convert(Apply(source, keep), keep.ToDictionary(s => s.Name, s => "0"));
                return true;
            }
            catch (ShaderException) { return false; }
            finally { for (int i = 0; i < keep.Count; i++) keep[i].Live = before[i]; }
        }

        static void Add(List<Setting> all, string source, Match m, string name, string type, bool defined, bool live)
        {
            string text = Regex.Replace(m.Groups["value"].Value, @"\s+", "");
            while (text.StartsWith("(") && text.EndsWith(")"))
                text = text.Substring(1, text.Length - 2);
            text = text.Trim('(').TrimStart();
            var numbers = Regex.Matches(Regex.Replace(text, @"^vec[234]\(", ""), Number.Replace(@"[ \t]*", "")).Cast<Match>().Select(x => x.Value).ToList();
            string own = text.StartsWith("vec") ? text.Substring(0, 4) : text == "true" || text == "false" ? "bool" : Regex.IsMatch(text, @"[.fF]|[eE]") ? "float" : "int";
            if (type == null)
                type = own;
            else if (type != own && !(type == "float" && own == "int"))
                return;
            if (numbers.Any(n => n.EndsWith("u") || n.EndsWith("U")))
                return;
            var v = own == "bool" ? new[] { text == "true" ? 1.0 : 0.0 } : numbers.Select(n => double.Parse(n.TrimEnd('f', 'F'), NumberStyles.Float, CultureInfo.InvariantCulture)).ToArray();
            if (type.StartsWith("vec"))
            {
                int size = type[3] - '0';
                if (v.Length == 1)
                    v = Enumerable.Repeat(v[0], size).ToArray();
                if (v.Length != size)
                    return;
            }
            else if (v.Length != 1)
                return;
            if (v.Any(x => Math.Abs(x) > 1e6) || v.Length == 1 && Whole.IsMatch(numbers.FirstOrDefault() ?? "") && v[0] < 100 && Label.IsMatch(name))
                return;
            var s = new Setting { Name = name, Type = type, Value = v, From = m.Index, To = m.Index + m.Length, Defined = defined, Live = live, Line = LineOf(source, m.Index), Note = NoteAt(source, m.Index + m.Length) };
            s.Color = (type == "vec3" || type == "vec4") && v.All(x => x >= 0 && x <= 1) && (Regex.IsMatch(name, "col|sky|fog|light|sun|tint|albedo|background|ambient|diff|spec|glow", RegexOptions.IgnoreCase) && !Regex.IsMatch(name, "dir|pos|size", RegexOptions.IgnoreCase));
            double top = v.Max(x => Math.Abs(x));
            s.Max = top == 0 ? 1 : type == "int" ? Math.Max(4, top * 3) : top * 3;
            s.Min = v.Any(x => x < 0) ? -s.Max : type == "int" ? Math.Min(1, v[0]) : 0;
            all.Add(s);
        }

        static int Depth(string code, int at)
        {
            int d = 0;
            for (int i = 0; i < at; i++)
                if (code[i] == '{')
                    d++;
                else if (code[i] == '}')
                    d--;
            return d;
        }
        static int LineOf(string s, int at) => s.Take(at).Count(c => c == '\n') + 1 + s.Skip(at).TakeWhile(char.IsWhiteSpace).Count(c => c == '\n');
        static string NoteAt(string source, int at)
        {
            // the match can include the spaces that stand for the comment, so look at the whole line
            int start = source.LastIndexOf('\n', Math.Max(0, at - 1)) + 1, end = source.IndexOf('\n', Math.Max(start, at - 1));
            if (end < 0)
                end = source.Length;
            var m = Regex.Match(source.Substring(start, Math.Max(0, end - start)).TrimStart(' ', '\t', '/'), @"//+\s*(.*?)\s*$|/\*\s*(.*?)\s*\*/");
            string note = m.Groups[1].Success ? m.Groups[1].Value : m.Groups[2].Value;
            return note.Length > 120 ? note.Substring(0, 120) : note;
        }

        static string Print(double x, bool whole)
        {
            string s = x.ToString(whole ? "0" : "R", CultureInfo.InvariantCulture);
            return whole || s.IndexOfAny(new[] { '.', 'E' }) >= 0 ? s : s + ".";
        }
        /// <summary>The value as GLSL.</summary>
        public static string Print(Setting s) => s.Type == "bool" ? (s.Value[0] != 0 ? "true" : "false") : s.Type.StartsWith("vec") ? s.Type + "(" + string.Join(",", s.Value.Select(x => Print(x, false))) + ")" : Print(s.Value[0], s.Type == "int");

        /// <summary>The shader with every live setting declared as a uniform, and the others written with their current value. Lines keep their number.</summary>
        public static string Apply(string source, IEnumerable<Setting> settings)
        {
            foreach (var s in settings.OrderByDescending(s => s.From))
            {
                string old = source.Substring(s.From, s.To - s.From), text;
                if (s.Live)
                    text = "uniform " + s.Type + " " + s.Name + ";";
                else if (s.Defined && s.Type == "bool" && !Regex.IsMatch(Bare(old), @"define\s+\w+\s+(true|false)"))
                    text = s.Value[0] != 0 ? "#define " + s.Name : "";
                else
                    text = s.Defined ? "#define " + s.Name + " " + (s.Value[0] < 0 && !s.Type.StartsWith("vec") ? "(" + Print(s) + ")" : Print(s)) : "const " + s.Type + " " + s.Name + " = " + Print(s) + ";";
                source = source.Substring(0, s.From) + text + new string('\n', old.Count(c => c == '\n')) + source.Substring(s.To);
            }
            return source;
        }
    }
}
