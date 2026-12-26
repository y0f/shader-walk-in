using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace WalkIn
{
    public enum Tok
    {
        Id, Num, Op, End
    }

    public sealed class Token
    {
        public Tok Kind; public string Text; public int Line;
        public HashSet<string> Hidden; // macros that may not expand here again
        public bool LineStart, Spaced; // the first on its line, and with something empty in front
        public Token With(int line, HashSet<string> hidden) => new Token { Kind = Kind, Text = Text, Line = line, Hidden = hidden };
        public override string ToString() => Text;
    }

    /// <summary>A problem in the pasted shader, with the line it is on.</summary>
    public sealed class ShaderException : Exception
    {
        public readonly int Line;
        public ShaderException(int line, string message) : base((line > 0 ? "line " + line + ": " : "") + message) { Line = line; }
    }

    /// <summary>Splits GLSL into tokens and expands every macro.</summary>
    public sealed class Preprocessor
    {
        sealed class Macro
        {
            public string[] Args; public List<Token> Body;
        }

        static readonly string[] Ops =
        {
            "<<=", ">>=", "++", "--", "+=", "-=", "*=", "/=", "%=", "&=", "|=", "^=", "&&", "||", "^^", "==", "!=", "<=", ">=", "<<", ">>"
        };

        readonly Dictionary<string, Macro> macros = new Dictionary<string, Macro>();

        public static List<Token> Run(string source, params string[] defined)
        {
            var p = new Preprocessor();
            foreach (var d in new[] { "__LINE__ 0", "__FILE__ 0", "GL_ES 1", "__VERSION__ 300", "GL_FRAGMENT_PRECISION_HIGH 1", "HW_PERFORMANCE 1" }.Concat(defined))
                p.Define(Scan(d));
            return p.Process(Scan(source));
        }

        static List<Token> Scan(string source)
        {
            // a \ at the end of a line joins it with the next one, also in the middle of a name
            source = source.Replace("\r\n", "\n").Replace('\r', '\n');
            var joined = new StringBuilder();
            var lines = new List<int>();
            int line = 1;
            for (int k = 0; k < source.Length; k++)
            {
                if (source[k] == '\\' && k + 1 < source.Length && source[k + 1] == '\n')
                {
                    k++;
                    line++;
                    continue;
                }
                joined.Append(source[k]);
                lines.Add(line);
                if (source[k] == '\n')
                    line++;
            }
            string s = joined.ToString();
            var list = new List<Token>();
            int i = 0;
            bool start = true, spaced = false;
            while (i < s.Length)
            {
                char c = s[i];
                if (c == '\n')
                {
                    i++;
                    start = true;
                    continue;
                }
                if (char.IsWhiteSpace(c) || c == '\uFEFF' || c == '\u200B')
                {
                    i++;
                    spaced = true;
                    continue;
                }
                if (c == '/' && i + 1 < s.Length && s[i + 1] == '/')
                {
                    while (i < s.Length && s[i] != '\n')
                        i++;
                    continue;
                }
                if (c == '/' && i + 1 < s.Length && s[i + 1] == '*')
                {
                    int e = s.IndexOf("*/", i + 2, StringComparison.Ordinal);
                    if (e < 0)
                        throw new ShaderException(lines[i], "comment is never closed");
                    i = e + 2;
                    spaced = true;
                    continue;
                }
                int b = i;
                Tok kind;
                if (char.IsLetter(c) || c == '_')
                {
                    while (i < s.Length && (char.IsLetterOrDigit(s[i]) || s[i] == '_'))
                        i++;
                    kind = Tok.Id;
                }
                else if (IsDigit(c) || c == '.' && i + 1 < s.Length && IsDigit(s[i + 1]))
                {
                    // everything that is glued to it, so that Parser.Number can refuse 1.0.5 and 3L
                    bool hex = c == '0' && i + 1 < s.Length && (s[i + 1] == 'x' || s[i + 1] == 'X');
                    while (i < s.Length && (char.IsLetterOrDigit(s[i]) || s[i] == '_' || s[i] == '.' || !hex && (s[i] == '+' || s[i] == '-') && (s[i - 1] == 'e' || s[i - 1] == 'E')))
                        i++;
                    kind = Tok.Num;
                }
                else
                {
                    kind = Tok.Op;
                    var op = Ops.FirstOrDefault(o => string.CompareOrdinal(s, i, o, 0, o.Length) == 0);
                    i += op == null ? 1 : op.Length;
                }
                list.Add(new Token { Kind = kind, Text = s.Substring(b, i - b), Line = lines[b], LineStart = start, Spaced = spaced });
                start = spaced = false;
            }
            return list;
        }

        static readonly HashSet<string> None = new HashSet<string>();
        static bool IsDigit(char c) => c >= '0' && c <= '9';

        void Define(List<Token> t)
        {
            var m = new Macro();
            int i = 1;
            if (t[0].Kind != Tok.Id)
                throw new ShaderException(t[0].Line, "'" + t[0].Text + "' cannot be the name of a macro");
            if (t.Count > 1 && t[1].Text == "(" && !t[1].Spaced) // "A(" starts the arguments, "A (" the text of the macro
            {
                var args = new List<string>();
                for (i = 2; i < t.Count && t[i].Text != ")"; i++)
                    if (t[i].Text != ",")
                        args.Add(t[i].Text);
                m.Args = args.ToArray();
                i++;
            }
            m.Body = t.Skip(i).ToList();
            Macro old;
            if (macros.TryGetValue(t[0].Text, out old) && !((old.Args ?? new string[0]).SequenceEqual(m.Args ?? new string[0]) && old.Args == null == (m.Args == null) && old.Body.Select(x => x.Text).SequenceEqual(m.Body.Select(x => x.Text))))
                throw new ShaderException(t[0].Line, "macro " + t[0].Text + " already has another meaning");
            macros[t[0].Text] = m;
        }

        /// <summary>One open #if. Outer: the lines around it count. Taken: one of its branches was chosen.</summary>
        sealed class Branch
        {
            public int Line; public bool Outer, On, Taken, Else;
        }

        List<Token> Process(List<Token> src)
        {
            var result = new List<Token>();
            var pending = new List<Token>();
            var open = new Stack<Branch>();
            Action flush = () => { result.AddRange(Expand(pending)); pending = new List<Token>(); };
            int i = 0;
            while (i < src.Count)
            {
                bool live = open.Count == 0 || open.Peek().On;
                if (!(src[i].Text == "#" && src[i].LineStart))
                {
                    if (live)
                        pending.Add(src[i]);
                    i++;
                    continue;
                }
                int line = src[i].Line, e = i + 1;
                while (e < src.Count && !src[e].LineStart)
                    e++;
                var d = src.GetRange(i + 1, e - i - 1);
                i = e;
                if (d.Count == 0)
                    continue;
                string name = d[0].Text;
                var rest = d.Skip(1).ToList();
                Action<int> only = n => { if (rest.Count > n) throw new ShaderException(line, "'" + rest[n].Text + "' does not belong behind #" + name); };
                if (rest.Count == 0 && (name == "define" || name == "undef" || name == "ifdef" || name == "ifndef"))
                    throw new ShaderException(line, "#" + name + " without a name");
                if (open.Count == 0 && (name == "elif" || name == "else" || name == "endif"))
                    throw new ShaderException(line, "#" + name + " without #if");
                switch (name)
                {
                    case "define":
                        if (live)
                        {
                            flush();
                            Define(rest);
                        }
                        break;
                    case "undef":
                        if (live)
                        {
                            only(1);
                            flush();
                            macros.Remove(rest[0].Text);
                        }
                        break;
                    case "ifdef":
                    case "ifndef":
                    case "if":
                        {
                            if (live && name != "if")
                                only(1);
                            bool on = live && (name == "if" ? Eval(rest, line) != 0 : macros.ContainsKey(rest[0].Text) == (name == "ifdef"));
                            open.Push(new Branch { Line = line, Outer = live, On = on, Taken = on });
                            break;
                        }
                    case "elif":
                    case "else":
                        {
                            var b = open.Peek();
                            if (b.Else)
                                throw new ShaderException(line, "#" + name + " after #else");
                            if (name == "else")
                            {
                                b.Else = true;
                                if (b.Outer)
                                    only(0);
                            }
                            b.On = b.Outer && !b.Taken && (name == "else" || Eval(rest, line) != 0);
                            b.Taken |= b.On;
                            break;
                        }
                    case "endif":
                        if (open.Pop().Outer)
                            only(0);
                        break;
                    case "error":
                        if (live)
                            throw new ShaderException(line, "#error " + string.Join(" ", rest));
                        break;
                    case "pragma":
                    case "extension":
                    case "version":
                    case "line":
                        break;
                    default:
                        if (live)
                            throw new ShaderException(line, "#" + name + " does not exist");
                        break;
                }
            }
            if (open.Count > 0)
                throw new ShaderException(open.Peek().Line, "this #if is never closed");
            flush();
            return result;
        }

        List<Token> Expand(List<Token> input) => Expand(input, 0);
        List<Token> Expand(List<Token> input, int nested)
        {
            if (nested > 100 && input.Count > 0)
                throw new ShaderException(input[0].Line, "macros are nested too deeply here");
            var output = new List<Token>();
            var todo = new Stack<Token>(((IEnumerable<Token>)input).Reverse());
            while (todo.Count > 0)
            {
                var t = todo.Pop();
                Macro m;
                if (t.Text == "__LINE__")
                {
                    output.Add(new Token { Kind = Tok.Num, Text = t.Line.ToString(), Line = t.Line });
                    continue;
                }
                if (t.Kind != Tok.Id || !macros.TryGetValue(t.Text, out m) || t.Hidden != null && t.Hidden.Contains(t.Text))
                {
                    output.Add(t);
                    continue;
                }
                var hide = new HashSet<string>(t.Hidden ?? None) { t.Text };
                if (m.Args == null)
                {
                    foreach (var b in ((IEnumerable<Token>)m.Body).Reverse())
                        todo.Push(b.With(t.Line, hide));
                    continue;
                }
                if (todo.Count == 0 || todo.Peek().Text != "(")
                {
                    output.Add(t);
                    continue;
                }
                todo.Pop();
                var args = new List<List<Token>> { new List<Token>() };
                int depth = 1;
                while (true)
                {
                    if (todo.Count == 0)
                        throw new ShaderException(t.Line, "macro " + t.Text + " is missing a )");
                    var a = todo.Pop();
                    if (a.Text == "(" || a.Text == "[")
                        depth++;
                    if (a.Text == ")" || a.Text == "]")
                        depth--;
                    if (depth == 0)
                        break;
                    if (a.Text == "," && depth == 1)
                        args.Add(new List<Token>());
                    else
                        args[args.Count - 1].Add(a);
                }
                if (args.Count != m.Args.Length && !(m.Args.Length == 0 && args[0].Count == 0))
                    throw new ShaderException(t.Line, "macro " + t.Text + " takes " + m.Args.Length + " arguments, not " + args.Count);
                var full = args.Select(x => Expand(x, nested + 1)).ToList();
                var body = new List<Token>();
                foreach (var b in m.Body)
                {
                    int k = b.Kind == Tok.Id ? Array.IndexOf(m.Args, b.Text) : -1;
                    if (k < 0)
                        body.Add(b.With(t.Line, hide));
                    else
                        foreach (var x in full[k])
                        {
                            var h = new HashSet<string>(x.Hidden ?? None);
                            h.UnionWith(hide);
                            body.Add(x.With(x.Line, h));
                        }
                }
                for (int k = body.Count - 1; k >= 0; k--)
                    todo.Push(body[k]);
            }
            return output;
        }

        // ---- #if expressions ----
        int Eval(List<Token> t, int line)
        {
            var plain = new List<Token>();
            for (int i = 0; i < t.Count; i++)
            {
                if (t[i].Text != "defined")
                {
                    plain.Add(t[i]);
                    continue;
                }
                bool paren = i + 1 < t.Count && t[i + 1].Text == "(";
                int at = i + (paren ? 2 : 1);
                if (at >= t.Count)
                    throw new ShaderException(line, "defined without a name");
                plain.Add(new Token { Kind = Tok.Num, Text = macros.ContainsKey(t[at].Text) ? "1" : "0", Line = line });
                i = at + (paren ? 1 : 0);
            }
            var x = Expand(plain);
            int p = 0;
            int v = Binary(x, ref p, 0, line, true);
            if (p < x.Count)
                throw new ShaderException(line, "'" + x[p].Text + "' is not expected in an #if");
            return v;
        }

        static readonly string[][] Levels =
        {
            new[] { "||" }, new[] { "&&" }, new[] { "|" }, new[] { "^" }, new[] { "&" }, new[] { "==", "!=" },
            new[] { "<", ">", "<=", ">=" }, new[] { "<<", ">>" }, new[] { "+", "-" }, new[] { "*", "/", "%" }
        };

        // Browsers calculate in 32 bits here. "live" is false behind "0 &&" and "1 ||", where a mistake does not count.
        static int Unary(List<Token> x, ref int p, int line, bool live)
        {
            if (p >= x.Count)
                throw new ShaderException(line, "#if ends too early");
            var t = x[p++];
            if (t.Text == "!")
                return Unary(x, ref p, line, live) == 0 ? 1 : 0;
            if (t.Text == "-")
                return unchecked(-Unary(x, ref p, line, live));
            if (t.Text == "+")
                return Unary(x, ref p, line, live);
            if (t.Text == "~")
                return ~Unary(x, ref p, line, live);
            if (t.Text == "(")
            {
                int v = Binary(x, ref p, 0, line, live);
                if (p >= x.Count || x[p++].Text != ")")
                    throw new ShaderException(line, "#if is missing a )");
                return v;
            }
            if (t.Kind == Tok.Id && !live)
                return 0;
            if (t.Kind == Tok.Id)
                throw new ShaderException(line, "'" + t.Text + "' in an #if is not defined");
            string type = "";
            double n = t.Kind == Tok.Num ? Parser.Number(t.Text, line, out type) : 0;
            if (t.Kind != Tok.Num || type == "float")
                throw new ShaderException(line, "'" + t.Text + "' is not expected in an #if");
            return unchecked((int)(long)n);
        }

        static int Binary(List<Token> x, ref int p, int lowest, int line, bool live)
        {
            int a = Unary(x, ref p, line, live);
            while (true)
            {
                string op = p < x.Count ? x[p].Text : "";
                int level = Array.FindIndex(Levels, l => l.Contains(op));
                if (level < lowest)
                    return a;
                p++;
                int b = Binary(x, ref p, level + 1, line, live && !(op == "&&" && a == 0) && !(op == "||" && a != 0));
                if (live && b == 0 && (op == "/" || op == "%"))
                    throw new ShaderException(line, "#if divides by zero");
                if (live && (b < 0 || b > 31) && (op == "<<" || op == ">>"))
                    throw new ShaderException(line, "#if cannot shift by " + b);
                switch (op)
                {
                    case "||":
                        a = a != 0 || b != 0 ? 1 : 0;
                        break;
                    case "&&":
                        a = a != 0 && b != 0 ? 1 : 0;
                        break;
                    case "|":
                        a |= b;
                        break;
                    case "^":
                        a ^= b;
                        break;
                    case "&":
                        a &= b;
                        break;
                    case "==":
                        a = a == b ? 1 : 0;
                        break;
                    case "!=":
                        a = a != b ? 1 : 0;
                        break;
                    case "<":
                        a = a < b ? 1 : 0;
                        break;
                    case ">":
                        a = a > b ? 1 : 0;
                        break;
                    case "<=":
                        a = a <= b ? 1 : 0;
                        break;
                    case ">=":
                        a = a >= b ? 1 : 0;
                        break;
                    case "<<":
                        a <<= b;
                        break;
                    case ">>":
                        a = (int)((uint)a >> b);
                        break; // the sign is not kept
                    case "+":
                        a = unchecked(a + b);
                        break;
                    case "-":
                        a = unchecked(a - b);
                        break;
                    case "*":
                        a = unchecked(a * b);
                        break;
                    case "/":
                        a = b == 0 ? 0 : unchecked((int)((long)a / b));
                        break;
                    default:
                        a = b == 0 ? 0 : (int)((long)a % b);
                        break;
                }
            }
        }
    }
}
