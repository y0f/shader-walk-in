using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using static WalkIn.Types;

namespace WalkIn
{
    public enum K
    {
        // expressions
        Id, Num, Binary, Unary, Postfix, Ternary, Call, Member, Index, Comma, Assign, InitList,
        // statements
        Block, Decl, Var, If, For, While, Do, Return, Jump, Expr, Switch, Case, Empty
    }

    public sealed class Sym
    {
        public string Name, Type; public bool Global, Const, IsStruct; public Func Owner; public int Param = -1; public string Dir = "in"; public Node Decl;
        public bool Out => Dir != "in";
        public override string ToString() => Type + " " + Name;
    }

    /// <summary>A piece of the program. From and To are positions in the token list.</summary>
    public sealed class Node
    {
        public K Kind; public string Text, Type; public int From, To, Height; public List<Node> Kids = new List<Node>(); public Node Parent; public Sym Sym; public Func Target;
        public Node this[int i] => Kids[i];
        public bool IsStatement => Kind >= K.Block && Kind != K.Var;
        public bool IsLoop => Kind == K.For || Kind == K.While || Kind == K.Do;
        public IEnumerable<Node> All()
        {
            yield return this;
            foreach (var k in Kids)
                foreach (var n in k.All())
                    yield return n;
        }
    }

    public sealed class Func
    {
        public string Name, Type; public List<Sym> Params = new List<Sym>(); public Node Body; public int From, To;
    }

    /// <summary>Name is what the shader calls it. Program.Structs and every type use a name of its own, because two functions can both have a struct P.</summary>
    public sealed class Struct
    {
        public string Name; public int From; public List<KeyValuePair<string, string>> Fields = new List<KeyValuePair<string, string>>();
    }

    public sealed class Program
    {
        public List<Token> Tokens; public List<Func> Funcs = new List<Func>(); public List<Sym> Globals = new List<Sym>();
        public List<Node> GlobalDecls = new List<Node>(); public Dictionary<string, Struct> Structs = new Dictionary<string, Struct>();
        public readonly Constants Constants; public Program()
        {
            Constants = new Constants(Structs);
        }
        /// <summary>The function that draws the picture. Other functions may be called mainImage as well, with other parameters.</summary>
        public Func Main
        {
            get
            {
                var all = Funcs.Where(f => f.Name == "mainImage" && f.Body != null).ToList();
                if (all.Count == 0)
                    throw new ShaderException(1, "there is no mainImage function");
                return all.FirstOrDefault(f => f.Type == "void" && f.Params.Count == 2 && f.Params[0].Type == "vec4" && f.Params[0].Out && f.Params[1].Type == "vec2") ?? throw new ShaderException(Tokens[all[0].From].Line, "mainImage must take (out vec4 fragColor, in vec2 fragCoord)");
            }
        }
        public string Source(Node n) => string.Join(" ", Tokens.Skip(n.From).Take(n.To - n.From).Select(t => t.Text));
    }

    /// <summary>Parses GLSL ES 3.00 and works out the type of every expression.</summary>
    public sealed class Parser
    {
        static readonly HashSet<string> Qualifiers = new HashSet<string>("const in out inout highp mediump lowp uniform varying attribute flat smooth centroid invariant".Split(' '));
        static readonly Dictionary<string, string> Inputs = new Dictionary<string, string>
        {
            { "iResolution", "vec3" }, { "iTime", "float" }, { "iGlobalTime", "float" }, { "iTimeDelta", "float" }, { "iFrame", "int" }, { "iFrameRate", "float" }, { "iMouse", "vec4" }, { "iDate", "vec4" },
            { "iSampleRate", "float" }, { "iChannelTime", "float[4]" }, { "iChannelResolution", "vec3[4]" }, { "gl_FragCoord", "vec4" }, { "gl_FragColor", "vec4" }, { "gl_FragDepth", "float" },
            { "iChannel0", "sampler2D" }, { "iChannel1", "sampler2D" }, { "iChannel2", "sampler2D" }, { "iChannel3", "sampler2D" }
        };

        readonly List<Token> t; int p; readonly Program prog; readonly List<Dictionary<string, Sym>> scopes = new List<Dictionary<string, Sym>>(); Func current; readonly List<Node> calls = new List<Node>(); int nested;

        Parser(List<Token> tokens)
        {
            t = tokens;
            prog = new Program { Tokens = tokens };
            t.Add(new Token { Kind = Tok.End, Text = "end of the shader", Line = t.Count > 0 ? t[t.Count - 1].Line : 1 });
            scopes.Add(Inputs.ToDictionary(k => k.Key, k => new Sym { Name = k.Key, Type = k.Value, Global = true }));
            scopes.Add(new Dictionary<string, Sym>());
        }

        public static Program Parse(string source, params string[] defined)
        {
            var x = new Parser(Preprocessor.Run(source, defined));
            foreach (Match m in ChannelLine.Matches(source))
                x.scopes[0]["iChannel" + m.Groups[1].Value].Type = "sampler" + m.Groups[2].Value;
            x.chosen.UnionWith(ChannelLine.Matches(source).Cast<Match>().Select(m => "iChannel" + m.Groups[1].Value));
            x.Unit();
            // a call may have been matched to a declaration "float map(vec3 p);" that gets its body later
            foreach (var n in x.calls)
                n.Target = x.prog.Funcs.FirstOrDefault(f => f.Body != null && f.Name == n.Target.Name && f.Params.Select(q => q.Type).SequenceEqual(n.Target.Params.Select(q => q.Type))) ?? n.Target;
            foreach (var f in x.prog.Funcs)
                if (f.Body != null)
                    Link(f.Body);
            foreach (var g in x.prog.GlobalDecls)
                Link(g);
            return x.prog;
        }
        static void Link(Node n)
        {
            foreach (var k in n.Kids)
            {
                k.Parent = n;
                // what kind of texture a channel holds may only have become clear after this use
                if (k.Kind == K.Id && k.Type.StartsWith("sampler"))
                    k.Type = k.Sym.Type;
                Link(k);
            }
        }

        // ---- textures ----
        /// <summary>"#pragma iChannel0 3D" says what a channel holds. Without it that follows from how the shader uses the channel, but a cubemap and a 3D texture look the same.</summary>
        static readonly Regex ChannelLine = new Regex(@"^[ \t]*#[ \t]*pragma[ \t]+iChannel([0-3])[ \t]+(2D|3D|Cube)\b", RegexOptions.Multiline);
        readonly HashSet<string> chosen = new HashSet<string>();
        static bool Channel(Node n) => n.Kind == K.Id && n.Sym.Global && n.Text.StartsWith("iChannel") && n.Type.StartsWith("sampler");

        /// <summary>A texture function was called: 2 numbers mean a flat texture, 3 mean a cubemap, unless something else was said.</summary>
        void Sampled(Node n, string type, int at)
        {
            if (!Channel(n) || n.Sym.Type == type || type == "samplerCube" && n.Sym.Type == "sampler3D")
                return;
            if (!chosen.Add(n.Text))
                throw new ShaderException(t[at].Line, n.Text + " is used as two kinds of texture");
            n.Type = n.Sym.Type = type;
        }

        /// <summary>Multiplied by a number, or cut into cells: that is a place in a 3D texture. In a cubemap only the direction counts, so nobody would do that.</summary>
        static bool Scaled(Node n)
        {
            while (n.Kind == K.Comma && n.Text == "()")
                n = n[0];
            return n.Kind == K.Call && (n.Text == "fract" || n.Text == "floor") || n.Kind == K.Binary && ((n.Text == "*" || n.Text == "/") && n.Kids.Any(k => k.Kind == K.Num || k.Type == "float" && k.All().All(x => x.Kind == K.Num || x.Kind == K.Binary || x.Kind == K.Comma)) || n.Kids.Any(Scaled));
        }

        // ---- helpers ----
        string S => t[p].Text;
        ShaderException Bad(string what) => new ShaderException(t[p].Line, what);
        bool Is(string s) => t[p].Text == s && t[p].Kind != Tok.End;
        bool Eat(string s)
        {
            if (!Is(s))
                return false;
            p++;
            return true;
        }
        // a ; is missing where the previous part ends, not where the next one starts
        void Need(string s)
        {
            if (!Eat(s))
                throw new ShaderException(t[s == ";" && p > 0 ? p - 1 : p].Line, "expected '" + s + "' but found '" + S + "'");
        }
        string Name()
        {
            if (t[p].Kind != Tok.Id)
                throw Bad("expected a name but found '" + S + "'");
            return t[p++].Text;
        }
        Node New(K kind, int from, params Node[] kids)
        {
            var n = new Node { Kind = kind, From = from, To = p, Kids = kids.Where(k => k != null).ToList() };
            foreach (var k in n.Kids)
                n.Height = Math.Max(n.Height, k.Height + 1);
            return n.Height > MaxHeight ? throw new ShaderException(t[from].Line, "this is too long, split it up") : n;
        }
        // Everything here calls itself, and a program that runs out of stack cannot be saved. Browsers stop at a height of 256.
        const int MaxNested = 200, MaxHeight = 400;
        Node Nest(Func<Node> parse)
        {
            if (++nested > MaxNested)
                throw Bad("this is nested too deeply");
            var n = parse();
            nested--;
            return n;
        }
        Node Scoped(Func<Node> parse)
        {
            scopes.Add(new Dictionary<string, Sym>());
            var n = parse();
            scopes.RemoveAt(scopes.Count - 1);
            return n;
        }
        void Add(Sym s, int at)
        {
            var scope = scopes[scopes.Count - 1];
            if (scope.ContainsKey(s.Name))
                throw new ShaderException(t[at].Line, "'" + s.Name + "' is declared twice");
            scope[s.Name] = s;
        }
        Sym Look(string name)
        {
            for (int i = scopes.Count - 1; i >= 0; i--)
            {
                Sym s;
                if (scopes[i].TryGetValue(name, out s))
                    return s;
            }
            return null;
        }
        bool IsType(int at) => t[at].Kind == Tok.Id && (Basic.Contains(t[at].Text) || StructOf(t[at].Text) != null);
        string StructOf(string name)
        {
            var s = Look(name);
            return s != null && s.IsStruct ? s.Type : null;
        }
        bool StartsDecl()
        {
            if (t[p].Kind != Tok.Id)
                return false;
            if (Qualifiers.Contains(S) || S == "struct" || S == "precision")
                return true;
            if (!IsType(p))
                return false;
            int q = p + 1; // "vec3 a", "float[3] a", but not "vec3(1)"
            while (t[q].Text == "[")
            {
                while (t[q].Text != "]" && t[q].Kind != Tok.End)
                    q++;
                if (t[q].Kind != Tok.End)
                    q++;
            }
            return t[q].Kind == Tok.Id;
        }
        static string Clean(string type)
        {
            if (type.Length == 6 && type.StartsWith("mat") && type[3] == type[5])
                return type.Substring(0, 4);
            return type;
        }

        // ---- declarations ----
        void Unit()
        {
            while (t[p].Kind != Tok.End)
            {
                if (Eat(";"))
                    continue;
                int from = p;
                if (S == "precision")
                {
                    Precision();
                    continue;
                }
                bool isConst;
                string dir, type = TypeSpec(out isConst, out dir);
                if (Eat(";"))
                    continue;
                if (dir != "" && dir != "uniform")
                    throw new ShaderException(t[from].Line, "'" + dir + "' does not belong here");
                int nameAt = p;
                string name = Name();
                if (Is("("))
                {
                    Function(from, type, name);
                    continue;
                }
                p = nameAt;
                var d = Declarators(from, type, isConst, true, dir == "uniform");
                if (d.Kids.Count > 0)
                    prog.GlobalDecls.Add(d);
                else
                {
                    t.RemoveRange(from, p - from);
                    p = from;
                }
            }
        }

        void Precision()
        {
            p = Math.Min(p + 3, t.Count - 1);
            Need(";");
        }

        string TypeSpec(out bool isConst, out string dir)
        {
            isConst = false;
            dir = "";
            while (Qualifiers.Contains(S) || S == "layout")
            {
                if (S == "layout")
                {
                    while (!Eat(")"))
                    {
                        if (t[p].Kind == Tok.End)
                            throw Bad("a ( is never closed");
                        p++;
                    }
                    continue;
                }
                if (S == "const")
                    isConst = true;
                if (S == "in" || S == "out" || S == "inout" || S == "uniform" || S == "varying" || S == "attribute")
                    dir = S;
                p++;
            }
            string type;
            if (Eat("struct"))
            {
                int at = p;
                string name = t[p].Kind == Tok.Id ? Name() : "anonymous" + p;
                type = name;
                for (int i = 2; prog.Structs.ContainsKey(type); i++)
                    type = name + "_" + i;
                var st = new Struct { Name = name, From = p - 1 };
                Need("{");
                while (!Eat("}"))
                {
                    if (Is("struct"))
                        throw Bad("a struct cannot be declared inside another one");
                    bool c;
                    string d, ft = TypeSpec(out c, out d);
                    do
                    {
                        string n = Name();
                        if (st.Fields.Any(f => f.Key == n))
                            throw new ShaderException(t[p - 1].Line, "'" + n + "' is declared twice");
                        st.Fields.Add(new KeyValuePair<string, string>(n, Dims(ft, ArraySuffix())));
                    } while (Eat(","));
                    Need(";");
                }
                prog.Structs[type] = st;
                Add(new Sym { Name = name, Type = type, IsStruct = true }, at);
            }
            else
            {
                if (!IsType(p))
                    throw Bad("unknown type '" + S + "'");
                type = StructOf(S) ?? Clean(S);
                p++;
            }
            return type + ArraySuffix();
        }

        // "float[2] a[3]" is three times float[2], so the sizes behind the name come first. A size that is not a known number stays empty.
        static string Dims(string type, string suffix)
        {
            int i = type.IndexOf('[');
            return i < 0 ? type + suffix : type.Substring(0, i) + suffix + type.Substring(i);
        }
        string ArraySuffix()
        {
            string s = "";
            while (Eat("["))
            {
                int at = p;
                var size = Is("]") ? null : Expression();
                Need("]");
                double? n = size == null ? null : prog.Constants.Value(size);
                if (n != null && (size.Type != "int" && size.Type != "uint" || n < 1 || n > int.MaxValue))
                    throw new ShaderException(t[at].Line, "an array cannot have the size " + n.Value.ToString("G7", CultureInfo.InvariantCulture));
                s += n == null ? "[]" : "[" + (int)n + "]";
            }
            return s;
        }

        static readonly Regex Float = new Regex("^([0-9]+\\.[0-9]*|\\.[0-9]+|[0-9]+(?=[eE]))([eE][+-]?[0-9]+)?[fF]?$"), Whole = new Regex("^(0[xX](?<16>[0-9a-fA-F]+)|(?<8>0[0-7]*)|(?<10>[1-9][0-9]*))[uU]?$");
        /// <summary>The value and the type of a number, true or false.</summary>
        public static double Number(string s, int line, out string type)
        {
            if (s == "true" || s == "false")
            {
                type = "bool";
                return s == "true" ? 1 : 0;
            }
            double v;
            type = "float";
            if (Float.IsMatch(s))
                return double.TryParse(s.TrimEnd('f', 'F'), NumberStyles.Float, CultureInfo.InvariantCulture, out v) ? (float)v : double.PositiveInfinity;
            var m = Whole.Match(s);
            if (!m.Success)
                throw new ShaderException(line, "'" + s + "' is not a number");
            type = s.EndsWith("u") || s.EndsWith("U") ? "uint" : "int";
            v = 0;
            foreach (int b in new[] { 8, 10, 16 })
                foreach (char c in m.Groups[b.ToString()].Value)
                    v = v * b + Uri.FromHex(c);
            if (v > uint.MaxValue)
                throw new ShaderException(line, "'" + s + "' is too large");
            return type == "int" ? unchecked((int)(uint)v) : v;
        }

        Node Declarators(int from, string type, bool isConst, bool global, bool uniform = false)
        {
            var d = New(K.Decl, from);
            do
            {
                int at = p;
                string name = Name();
                string full = Dims(type, ArraySuffix()), input;
                Node init = null;
                if (uniform && Inputs.TryGetValue(name, out input)) // shaders copied out of another tool declare the inputs themselves
                {
                    if (input != full)
                        throw new ShaderException(t[at].Line, "'" + name + "' must be a " + input + ", not a " + full);
                    continue;
                }
                if (Eat("="))
                    init = Initialiser();
                if (init != null && full.Contains("[]") && init.Type != null && init.Type.Contains("["))
                    full = init.Type;
                var v = New(K.Var, at, init);
                v.Text = name;
                v.Type = full;
                v.Sym = new Sym { Name = name, Type = full, Global = global, Const = isConst, Owner = current, Decl = v };
                if (isConst && init != null)
                    prog.Constants.Values(init); // now, because a long row of constants that use each other would go deep later
                Add(v.Sym, at);
                if (global)
                    prog.Globals.Add(v.Sym);
                d.Kids.Add(v);
            } while (Eat(","));
            Need(";");
            d.To = p;
            return d;
        }

        Node Initialiser()
        {
            if (!Is("{"))
                return Assignment();
            int from = p++;
            var n = New(K.InitList, from);
            while (!Eat("}"))
            {
                n.Kids.Add(Nest(Initialiser));
                if (!Is("}"))
                    Need(",");
            }
            n.To = p;
            return n;
        }

        void Function(int from, string type, string name)
        {
            var f = new Func { Name = name, Type = type, From = from };
            Need("(");
            current = f;
            int nameAt = p - 2;
            scopes.Add(new Dictionary<string, Sym>());
            if (Is("void") && t[p + 1].Text == ")")
                p++;
            while (!Eat(")"))
            {
                bool c;
                string dir, pt = TypeSpec(out c, out dir);
                int at = p;
                string pn = t[p].Kind == Tok.Id ? Name() : "";
                pt = Dims(pt, ArraySuffix());
                var s = new Sym { Name = pn, Type = pt, Const = c, Dir = dir == "" ? "in" : dir, Owner = f, Param = f.Params.Count };
                f.Params.Add(s);
                if (pn != "")
                    Add(s, at);
                if (!Is(")"))
                    Need(",");
            }
            prog.Funcs.Add(f);
            if (!Eat(";"))
            {
                if (prog.Funcs.Any(o => o.Body != null && o.Name == name && o.Params.Select(q => q.Type).SequenceEqual(f.Params.Select(q => q.Type))))
                    throw new ShaderException(t[nameAt].Line, "'" + name + "' is written twice");
                f.Body = Block();
            }
            f.To = p;
            scopes.RemoveAt(scopes.Count - 1);
            current = null;
        }

        // ---- statements ----
        Node Block()
        {
            int from = p;
            Need("{");
            var b = New(K.Block, from);
            Scoped(() => { while (!Eat("}")) { if (t[p].Kind == Tok.End) throw new ShaderException(t[from].Line, "this { is never closed"); b.Kids.Add(Nest(Statement)); } return b; });
            b.To = p;
            return b;
        }

        Node Simple()
        {
            int from = p;
            if (Eat(";"))
                return New(K.Empty, from);
            if (S == "precision")
            {
                Precision();
                return New(K.Empty, from);
            }
            if (StartsDecl())
            {
                bool c;
                string d, type = TypeSpec(out c, out d);
                if (d != "")
                    throw new ShaderException(t[from].Line, "'" + d + "' does not belong here");
                if (Eat(";"))
                    return New(K.Empty, from);
                return Declarators(from, type, c, false);
            }
            var e = Expression();
            Need(";");
            return New(K.Expr, from, e);
        }

        Node Statement()
        {
            int from = p;
            Node a, b, c;
            switch (S)
            {
                case "{":
                    return Block();
                case "if":
                    p++;
                    Need("(");
                    a = Expression();
                    Need(")");
                    b = Nest(Body);
                    c = Eat("else") ? Nest(Body) : null;
                    return New(K.If, from, a, b, c);
                case "for":
                    return Scoped(() =>
                    {
                        p++;
                        Need("(");
                        a = Simple();
                        if (Is(";"))
                        {
                            b = New(K.Empty, p);
                        }
                        else
                            b = Condition();
                        Need(";");
                        if (Is(")"))
                            c = New(K.Empty, p);
                        else
                            c = Expression();
                        Need(")");
                        return New(K.For, from, a, b, c, Nest(Statement));
                    });
                case "while":
                    return Scoped(() => { p++; Need("("); a = Condition(); Need(")"); b = Nest(Statement); return New(K.While, from, a, b); });
                case "do":
                    p++;
                    a = Nest(Body);
                    Need("while");
                    Need("(");
                    b = Expression();
                    Need(")");
                    Need(";");
                    return New(K.Do, from, a, b);
                case "return":
                    p++;
                    a = Is(";") ? null : Expression();
                    Need(";");
                    return New(K.Return, from, a);
                case "break":
                case "continue":
                case "discard":
                    {
                        string s = S;
                        p++;
                        Need(";");
                        var j = New(K.Jump, from);
                        j.Text = s;
                        return j;
                    }
                case "switch":
                    p++;
                    Need("(");
                    a = Expression();
                    Need(")");
                    b = Block();
                    return New(K.Switch, from, a, b);
                case "case":
                    p++;
                    a = Expression();
                    Need(":");
                    return New(K.Case, from, a);
                case "default":
                    p++;
                    Need(":");
                    return New(K.Case, from);
            }
            return Simple();
        }

        Node Body() => Scoped(Statement);

        Node Condition()
        {
            if (!StartsDecl())
                return Expression();
            int from = p;
            bool c;
            string d, type = TypeSpec(out c, out d);
            int at = p;
            string name = Name();
            Need("=");
            var v = New(K.Var, at, Assignment());
            v.Text = name;
            v.Type = type;
            v.Sym = new Sym { Name = name, Type = type, Owner = current, Decl = v };
            Add(v.Sym, at);
            return New(K.Decl, from, v);
        }

        // ---- expressions ----
        Node Expression()
        {
            int from = p;
            var e = Nest(Assignment);
            if (!Is(","))
                return e;
            var list = new List<Node> { e };
            while (Eat(","))
                list.Add(Assignment());
            var n = New(K.Comma, from, list.ToArray());
            n.Type = list[list.Count - 1].Type;
            return n;
        }

        static readonly HashSet<string> Assigns = new HashSet<string> { "=", "+=", "-=", "*=", "/=", "%=", "&=", "|=", "^=", "<<=", ">>=" };

        Node Assignment()
        {
            int from = p;
            var a = Ternary();
            if (!Assigns.Contains(S))
                return a;
            string op = S;
            p++;
            var b = Nest(Assignment);
            var n = New(K.Assign, from, a, b);
            n.Text = op;
            n.Type = a.Type;
            return n;
        }

        Node Ternary()
        {
            int from = p;
            var a = Binary(0);
            if (!Eat("?"))
                return a;
            var b = Expression();
            Need(":");
            var c = Nest(Assignment);
            var n = New(K.Ternary, from, a, b, c);
            n.Type = b.Type;
            return n;
        }

        static readonly string[][] Levels =
        {
            new[] { "||" }, new[] { "^^" }, new[] { "&&" }, new[] { "|" }, new[] { "^" }, new[] { "&" }, new[] { "==", "!=" },
            new[] { "<", ">", "<=", ">=" }, new[] { "<<", ">>" }, new[] { "+", "-" }, new[] { "*", "/", "%" }
        };

        // parses operators that bind at least as tightly as "lowest"
        Node Binary(int lowest)
        {
            int from = p;
            var a = Unary();
            while (true)
            {
                int level = t[p].Kind == Tok.Op ? Array.FindIndex(Levels, l => l.Contains(S)) : -1;
                if (level < lowest)
                    return a;
                string op = S;
                p++;
                var b = Binary(level + 1);
                var n = New(K.Binary, from, a, b);
                n.Text = op;
                n.Type = level < 3 || level == 6 || level == 7 ? "bool" : Mix(op, a.Type, b.Type);
                a = n;
            }
        }

        static string Mix(string op, string a, string b)
        {
            if (a == null || b == null)
                return a ?? b;
            if (op == "<<" || op == ">>")
                return a;
            if (op == "*" && Mat(a) && Vec(b))
                return "vec" + Rows(a);
            if (op == "*" && Vec(a) && Mat(b))
                return "vec" + Columns(b);
            if (op == "*" && Mat(a) && Mat(b))
                return Matrix(Columns(b), Rows(a));
            return Mat(a) || Vec(a) ? a : b;
        }

        Node Unary()
        {
            int from = p;
            if (t[p].Kind == Tok.Op && (S == "-" || S == "+" || S == "!" || S == "~" || S == "++" || S == "--"))
            {
                string op = S;
                p++;
                var a = Nest(Unary);
                var n = New(K.Unary, from, a);
                n.Text = op;
                n.Type = a.Type;
                return n;
            }
            return Postfix();
        }

        Node Postfix()
        {
            int from = p;
            Node a;
            if (Eat("("))
            {
                a = Expression();
                Need(")");
                var paren = New(K.Comma, from, a);
                paren.Text = "()";
                paren.Type = a.Type;
                a = paren;
            }
            else if (t[p].Kind == Tok.Num || S == "true" || S == "false")
            {
                string s = S, type;
                Number(s, t[p].Line, out type);
                p++;
                a = New(K.Num, from);
                a.Text = s;
                a.Type = type;
            }
            else
            {
                string name = Name(), made = StructOf(name), type = made ?? Clean(name), ctor = type, dims = "";
                if (Is("[") && (Basic.Contains(name) || made != null))
                {
                    dims = ArraySuffix();
                    ctor += dims;
                }
                if (Eat("("))
                {
                    var args = new List<Node>();
                    if (Is("void"))
                        p++;
                    while (!Eat(")"))
                    {
                        args.Add(Nest(Assignment));
                        if (!Is(")"))
                            Need(",");
                    }
                    if (dims.StartsWith("[]") && args.Count > 0)
                        ctor = type + "[" + args.Count + "]" + (args[0].Type != null && args[0].Type.Contains("[") ? args[0].Type.Substring(args[0].Type.IndexOf('[')) : "");
                    a = New(K.Call, from, args.ToArray());
                    a.Text = ctor;
                    a.Target = made != null ? null : Resolve(name, args);
                    if (a.Target != null)
                        calls.Add(a);
                    a.Type = a.Target != null ? a.Target.Type : CallType(ctor, args, from);
                }
                else
                {
                    var s = Look(name);
                    if (s == null || made != null)
                        throw new ShaderException(t[from].Line, "'" + name + (name.StartsWith("gl_") ? "' is not supported" : "' is not declared"));
                    a = New(K.Id, from);
                    a.Text = name;
                    a.Sym = s;
                    a.Type = s.Type;
                }
            }
            while (true)
            {
                if (Eat("["))
                {
                    var i = Expression();
                    Need("]");
                    var n = New(K.Index, from, a, i);
                    n.Type = IsArray(a.Type) ? Element(a.Type) : Mat(a.Type) ? "vec" + Rows(a.Type) : Vec(a.Type) ? Scalar(a.Type) : throw new ShaderException(t[from].Line, "[ ] does not work on " + (a.Type ?? "this"));
                    a = n;
                }
                else if (Eat("."))
                {
                    int at = p;
                    string f = Name();
                    Struct st;
                    if (f == "length" && Eat("("))
                    {
                        Need(")");
                        var l = New(K.Member, from, a);
                        l.Text = "length()";
                        l.Type = "int";
                        a = l;
                        continue;
                    }
                    var n = New(K.Member, from, a);
                    n.Text = f;
                    if (a.Type != null && prog.Structs.TryGetValue(a.Type, out st))
                    {
                        var hit = st.Fields.Where(x => x.Key == f).ToList();
                        if (hit.Count == 0)
                            throw new ShaderException(t[at].Line, "'" + a.Type + "' has no field '" + f + "'");
                        n.Type = hit[0].Value;
                    }
                    else if (Vec(a.Type))
                        n.Type = f.Length == 1 ? Scalar(a.Type) : Vector(Scalar(a.Type), f.Length);
                    else
                        throw new ShaderException(t[at].Line, "'" + (a.Type ?? "this") + "' has no part '" + f + "'");
                    a = n;
                }
                else if (t[p].Kind == Tok.Op && (S == "++" || S == "--"))
                {
                    string op = S;
                    p++;
                    var n = New(K.Postfix, from, a);
                    n.Text = op;
                    n.Type = a.Type;
                    a = n;
                }
                else
                    return a;
            }
        }

        Func Resolve(string name, List<Node> args)
        {
            var same = prog.Funcs.Where(f => f.Name == name && f.Params.Count == args.Count).ToList();
            var found = same.FirstOrDefault(f => f.Params.Select((x, i) => x.Type == args[i].Type).All(x => x)) ?? same.FirstOrDefault(f => f.Params.Select((x, i) => x.Type == args[i].Type || Channel(args[i]) && x.Type.StartsWith("sampler")).All(x => x)) ?? same.FirstOrDefault();
            for (int i = 0; found != null && i < args.Count; i++)
                if (found.Params[i].Type.StartsWith("sampler"))
                    Sampled(args[i], found.Params[i].Type, args[i].From);
            return found;
        }

        static readonly HashSet<string> ToFloat = new HashSet<string> { "length", "distance", "dot", "determinant" };
        string CallType(string name, List<Node> args, int at)
        {
            if (Basic.Contains(name) || name.EndsWith("]") || prog.Structs.ContainsKey(name))
                return name;
            if (args.Count == 0 || args.Any(a => a.Type == null))
                throw new ShaderException(t[at].Line, "function '" + name + "' does not exist, or takes other arguments");
            if (ToFloat.Contains(name))
                return "float";
            if (name == "cross")
                return "vec3";
            if (name.StartsWith("texture") || name.StartsWith("texelFetch"))
            {
                if (args.Count > 1 && name != "textureSize" && !name.StartsWith("textureProj") && Vec(args[1].Type))
                    Sampled(args[0], Rows(args[1].Type) == 2 ? "sampler2D" : args[1].Type == "ivec3" || Scaled(args[1]) ? "sampler3D" : "samplerCube", at);
                return name != "textureSize" ? "vec4" : args[0].Type == "sampler3D" ? "ivec3" : "ivec2";
            }
            if (name == "any" || name == "all")
                return "bool";
            string first = args[0].Type;
            if (name == "transpose" && Mat(first))
                return Matrix(Rows(first), Columns(first));
            if (name == "isnan" || name == "isinf")
                return first == "float" ? "bool" : "b" + first;
            if (name.StartsWith("pack"))
                return "uint";
            if (name.StartsWith("unpack"))
                return "vec2";
            if (name == "outerProduct" && args.Count == 2 && Vec(first) && Vec(args[1].Type))
                return Matrix(Rows(args[1].Type), Rows(first));
            if (name == "floatBitsToInt")
                return first == "float" ? "int" : "i" + first;
            if (name == "floatBitsToUint")
                return first == "float" ? "uint" : "u" + first;
            if (name == "intBitsToFloat" || name == "uintBitsToFloat")
                return first == "int" || first == "uint" ? "float" : first.Substring(1);
            if (name == "lessThan" || name == "greaterThan" || name == "lessThanEqual" || name == "greaterThanEqual" || name == "equal" || name == "notEqual" || name == "not")
                return "bvec" + Rows(first);
            if (!Known.Contains(name))
                throw new ShaderException(t[at].Line, "function '" + name + "' does not exist, or takes other arguments");
            foreach (var x in args)
                if (Vec(x.Type))
                    return x.Type;
            return first;
        }

        static readonly HashSet<string> Known = new HashSet<string>(("radians degrees sin cos tan asin acos atan sinh cosh tanh asinh acosh atanh pow exp log exp2 log2 sqrt inversesqrt abs sign floor trunc round roundEven ceil fract " +
            "mod modf min max clamp mix step smoothstep isnan isinf normalize faceforward reflect refract matrixCompMult outerProduct transpose inverse dFdx dFdy fwidth " +
            "packSnorm2x16 unpackSnorm2x16 packUnorm2x16 unpackUnorm2x16 packHalf2x16 unpackHalf2x16").Split(' '));
    }
}
