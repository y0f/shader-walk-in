using System;
using System.Collections.Generic;
using System.Linq;

namespace WalkIn
{
    public enum Tok { Id, Num, Op, End }

    public sealed class Token
    {
        public Tok Kind; public string Text; public int Line;
        public HashSet<string> Hidden; // macros that may not expand here again
        public bool LineStart;
        public Token With(int line, HashSet<string> hidden) => new Token { Kind = Kind, Text = Text, Line = line, Hidden = hidden };
        public override string ToString() => Text;
    }

    /// <summary>A problem in the pasted shader, with the line it is on.</summary>
    public sealed class ShaderException : Exception
    {
        public readonly int Line;
        public ShaderException(int line, string message) : base("line " + line + ": " + message) { Line = line; }
    }

    /// <summary>Splits GLSL into tokens and expands every macro.</summary>
    public sealed class Preprocessor
    {
        sealed class Macro { public string[] Args; public List<Token> Body; }

        static readonly string[] Ops =
        {
            "<<=", ">>=", "++", "--", "+=", "-=", "*=", "/=", "%=", "&=", "|=", "^=", "&&", "||", "^^", "==", "!=", "<=", ">=", "<<", ">>"
        };

        readonly Dictionary<string, Macro> macros = new Dictionary<string, Macro>();

        public static List<Token> Run(string source, params string[] defined)
        {
            var p = new Preprocessor();
            foreach (var d in new[] { "GL_ES 1", "__VERSION__ 300", "GL_FRAGMENT_PRECISION_HIGH 1", "HW_PERFORMANCE 1" }.Concat(defined))
                p.Define(Scan(d));
            return p.Process(Scan(source));
        }

        static List<Token> Scan(string s)
        {
            s = s.Replace("\r\n", "\n").Replace('\r', '\n');
            var list = new List<Token>();
            int i = 0, line = 1; bool start = true;
            while (i < s.Length)
            {
                char c = s[i];
                if (c == '\\' && i + 1 < s.Length && s[i + 1] == '\n') { i += 2; line++; continue; }
                if (c == '\n') { i++; line++; start = true; continue; }
                if (char.IsWhiteSpace(c) || c == '\uFEFF' || c == '\u200B') { i++; continue; }
                if (c == '/' && i + 1 < s.Length && s[i + 1] == '/')
                {
                    while (i < s.Length && s[i] != '\n') { if (s[i] == '\\' && i + 1 < s.Length && s[i + 1] == '\n') { line++; i++; } i++; }
                    continue;
                }
                if (c == '/' && i + 1 < s.Length && s[i + 1] == '*')
                {
                    int e = s.IndexOf("*/", i + 2, StringComparison.Ordinal);
                    if (e < 0) throw new ShaderException(line, "comment is never closed");
                    for (; i < e + 2; i++) if (s[i] == '\n') line++;
                    continue;
                }
                int b = i; Tok kind;
                if (char.IsLetter(c) || c == '_')
                {
                    while (i < s.Length && (char.IsLetterOrDigit(s[i]) || s[i] == '_')) i++;
                    kind = Tok.Id;
                }
                else if (IsDigit(c) || c == '.' && i + 1 < s.Length && IsDigit(s[i + 1]))
                {
                    if (c == '0' && i + 1 < s.Length && (s[i + 1] == 'x' || s[i + 1] == 'X'))
                    {
                        i += 2; while (i < s.Length && Uri.IsHexDigit(s[i])) i++;
                    }
                    else
                    {
                        while (i < s.Length && (IsDigit(s[i]) || s[i] == '.')) i++;
                        if (i < s.Length && (s[i] == 'e' || s[i] == 'E'))
                        {
                            int k = i + 1; if (k < s.Length && (s[k] == '+' || s[k] == '-')) k++;
                            if (k < s.Length && IsDigit(s[k])) { i = k; while (i < s.Length && IsDigit(s[i])) i++; }
                        }
                    }
                    while (i < s.Length && "fFuUlL".IndexOf(s[i]) >= 0) i++;
                    kind = Tok.Num;
                }
                else
                {
                    kind = Tok.Op;
                    var op = Ops.FirstOrDefault(o => string.CompareOrdinal(s, i, o, 0, o.Length) == 0);
                    i += op == null ? 1 : op.Length;
                }
                // "MACRO(" and "MACRO (" mean different things in a #define, so keep the difference.
                list.Add(new Token { Kind = kind, Text = s.Substring(b, i - b), Line = line, LineStart = start, Hidden = b > 0 && char.IsWhiteSpace(s[b - 1]) ? Spaced : null });
                start = false;
            }
            return list;
        }

        static readonly HashSet<string> Spaced = new HashSet<string>();
        static bool IsDigit(char c) => c >= '0' && c <= '9';

        void Define(List<Token> t)
        {
            var m = new Macro(); int i = 1;
            if (t.Count > 1 && t[1].Text == "(" && t[1].Hidden != Spaced)
            {
                var args = new List<string>();
                for (i = 2; i < t.Count && t[i].Text != ")"; i++) if (t[i].Text != ",") args.Add(t[i].Text);
                m.Args = args.ToArray(); i++;
            }
            m.Body = t.Skip(i).ToList();
            macros[t[0].Text] = m;
        }

        List<Token> Process(List<Token> src)
        {
            var result = new List<Token>(); var pending = new List<Token>();
            var on = new Stack<bool>(); var taken = new Stack<bool>(); // one entry per open #if
            Action flush = () => { result.AddRange(Expand(pending)); pending = new List<Token>(); };
            int i = 0;
            while (i < src.Count)
            {
                bool live = on.All(x => x);
                if (!(src[i].Text == "#" && src[i].LineStart)) { if (live) pending.Add(src[i]); i++; continue; }
                int line = src[i].Line, e = i + 1;
                while (e < src.Count && !src[e].LineStart) e++;
                var d = src.GetRange(i + 1, e - i - 1); i = e;
                if (d.Count == 0) continue;
                var rest = d.Skip(1).ToList();
                switch (d[0].Text)
                {
                    case "define": if (live) { flush(); if (rest.Count == 0) throw new ShaderException(line, "#define without a name"); Define(rest); } break;
                    case "undef": if (live) { flush(); macros.Remove(rest[0].Text); } break;
                    case "ifdef": case "ifndef": case "if":
                        {
                            bool v = live && (d[0].Text == "if" ? Eval(rest, line) != 0 : macros.ContainsKey(rest[0].Text) == (d[0].Text == "ifdef"));
                            on.Push(v); taken.Push(v || !live); break;
                        }
                    case "elif": case "else":
                        {
                            if (on.Count == 0) throw new ShaderException(line, "#" + d[0].Text + " without #if");
                            on.Pop(); bool was = taken.Pop();
                            bool v = !was && (d[0].Text == "else" || Eval(rest, line) != 0);
                            on.Push(v); taken.Push(was || v); break;
                        }
                    case "endif":
                        if (on.Count == 0) throw new ShaderException(line, "#endif without #if");
                        on.Pop(); taken.Pop(); break;
                    case "error": if (live) throw new ShaderException(line, "#error " + string.Join(" ", rest)); break;
                }
            }
            if (on.Count > 0) throw new ShaderException(src.Last().Line, "#if is never closed");
            flush();
            return result;
        }

        List<Token> Expand(List<Token> input)
        {
            var output = new List<Token>();
            var todo = new Stack<Token>(((IEnumerable<Token>)input).Reverse());
            while (todo.Count > 0)
            {
                var t = todo.Pop(); Macro m;
                if (t.Kind != Tok.Id || !macros.TryGetValue(t.Text, out m) || t.Hidden != null && t.Hidden.Contains(t.Text)) { output.Add(t); continue; }
                var hide = new HashSet<string>(t.Hidden ?? Spaced) { t.Text };
                if (m.Args == null) { foreach (var b in ((IEnumerable<Token>)m.Body).Reverse()) todo.Push(b.With(t.Line, hide)); continue; }
                if (todo.Count == 0 || todo.Peek().Text != "(") { output.Add(t); continue; }
                todo.Pop();
                var args = new List<List<Token>> { new List<Token>() }; int depth = 1;
                while (true)
                {
                    if (todo.Count == 0) throw new ShaderException(t.Line, "macro " + t.Text + " is missing a )");
                    var a = todo.Pop();
                    if (a.Text == "(" || a.Text == "[") depth++;
                    if (a.Text == ")" || a.Text == "]") depth--;
                    if (depth == 0) break;
                    if (a.Text == "," && depth == 1) args.Add(new List<Token>()); else args[args.Count - 1].Add(a);
                }
                if (args.Count != m.Args.Length && !(m.Args.Length == 0 && args[0].Count == 0))
                    throw new ShaderException(t.Line, "macro " + t.Text + " takes " + m.Args.Length + " arguments, not " + args.Count);
                var full = args.Select(Expand).ToList();
                var body = new List<Token>();
                foreach (var b in m.Body)
                {
                    int k = b.Kind == Tok.Id ? Array.IndexOf(m.Args, b.Text) : -1;
                    if (k < 0) body.Add(b.With(t.Line, hide));
                    else foreach (var x in full[k]) { var h = new HashSet<string>(x.Hidden ?? Spaced); h.UnionWith(hide); body.Add(x.With(t.Line, h)); }
                }
                for (int k = body.Count - 1; k >= 0; k--) todo.Push(body[k]);
            }
            return output;
        }

        // ---- #if expressions ----
        long Eval(List<Token> t, int line)
        {
            var plain = new List<Token>();
            for (int i = 0; i < t.Count; i++)
            {
                if (t[i].Text != "defined") { plain.Add(t[i]); continue; }
                bool paren = i + 1 < t.Count && t[i + 1].Text == "("; int at = i + (paren ? 2 : 1);
                if (at >= t.Count) throw new ShaderException(line, "defined without a name");
                plain.Add(new Token { Kind = Tok.Num, Text = macros.ContainsKey(t[at].Text) ? "1" : "0", Line = line });
                i = at + (paren ? 1 : 0);
            }
            var x = Expand(plain); int p = 0;
            return Binary(x, ref p, 0, line);
        }

        static readonly string[][] Levels =
        {
            new[] { "||" }, new[] { "&&" }, new[] { "|" }, new[] { "^" }, new[] { "&" }, new[] { "==", "!=" },
            new[] { "<", ">", "<=", ">=" }, new[] { "<<", ">>" }, new[] { "+", "-" }, new[] { "*", "/", "%" }
        };

        static long Binary(List<Token> x, ref int p, int level, int line)
        {
            if (level == Levels.Length)
            {
                if (p >= x.Count) throw new ShaderException(line, "#if ends too early");
                var t = x[p++];
                if (t.Text == "!") return Binary(x, ref p, level, line) == 0 ? 1 : 0;
                if (t.Text == "-") return -Binary(x, ref p, level, line);
                if (t.Text == "+") return Binary(x, ref p, level, line);
                if (t.Text == "(") { long v = Binary(x, ref p, 0, line); p++; return v; }
                if (t.Kind == Tok.Id) return 0;
                double n; string s = t.Text.TrimEnd('u', 'U', 'f', 'F');
                return double.TryParse(s, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out n) ? (long)n : 0;
            }
            long a = Binary(x, ref p, level + 1, line);
            while (p < x.Count && Levels[level].Contains(x[p].Text))
            {
                string op = x[p++].Text; long b = Binary(x, ref p, level + 1, line);
                switch (op)
                {
                    case "||": a = a != 0 || b != 0 ? 1 : 0; break;
                    case "&&": a = a != 0 && b != 0 ? 1 : 0; break;
                    case "|": a |= b; break; case "^": a ^= b; break; case "&": a &= b; break;
                    case "==": a = a == b ? 1 : 0; break; case "!=": a = a != b ? 1 : 0; break;
                    case "<": a = a < b ? 1 : 0; break; case ">": a = a > b ? 1 : 0; break;
                    case "<=": a = a <= b ? 1 : 0; break; case ">=": a = a >= b ? 1 : 0; break;
                    case "<<": a <<= (int)b; break; case ">>": a >>= (int)b; break;
                    case "+": a += b; break; case "-": a -= b; break; case "*": a *= b; break;
                    default: if (b == 0) throw new ShaderException(line, "#if divides by zero"); a = op == "/" ? a / b : a % b; break;
                }
            }
            return a;
        }
    }
}
