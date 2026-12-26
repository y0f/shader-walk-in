using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace WalkIn
{
    /// <summary>
    /// Finds the camera ray of a raymarched or raytraced shader and hands control over it to the outside.
    ///
    /// The first "origin + direction * distance" in the order the shader runs, with a direction that depends on the pixel, is the camera ray.
    /// Both parts are followed back to the variable where the shader's own camera ends, and there a call is put in:
    ///   wi_origin(ro); wi_direction(rd);
    /// What those do is up to the host (see Prelude): leave the ray alone, record it, or replace it.
    /// </summary>
    public sealed class CameraSwap
    {
        /// <summary>Whether there is a loop along the camera ray that wi_limit and wi_far can stop.</summary>
        public bool HasLoop; public string Code, Origin, Direction; public int Line; public string How;
        public readonly List<string> Notes = new List<string>();

        /// <summary>
        /// Goes in front of the converted shader. wi_mode: 0 leaves the shader alone, 1 records its own ray, 2 replaces the ray by wi_rayO and wi_rayD.
        /// wi_t is how far along the camera ray the shader last looked: the depth of what it drew. wi_end is the distance at which the shader
        /// itself gives up, or 0 when that is not known, and wi_sky says that it did: a ray that gets there ran into nothing. wi_limit and wi_far stop the loop along the camera ray early; 0 leaves it alone.
        /// </summary>
        public const string Prelude =
            "vec4 wi_coord; int wi_mode=0; vec3 wi_rayO=vec3(0.),wi_rayD=vec3(0.,0.,1.),wi_seenO=vec3(0.),wi_seenD=vec3(0.); bool wi_gotO=false,wi_gotD=false; float wi_t=-1.; int wi_limit=0; float wi_far=0.,wi_end=0.; bool wi_sky=false,wi_on=false;\n" +
            "void wi_origin(inout vec3 v){ if(!wi_gotO){wi_seenO=v;wi_gotO=true;} if(wi_mode==2)v=wi_rayO; }\n" +
            "void wi_direction(inout vec3 v){ if(!wi_gotD){wi_seenD=v;wi_gotD=true;} if(wi_mode==2)v=wi_rayD; }\n" +
            "vec3 wi_offset(){ vec3 v=vec3(0.); wi_origin(v); return v; }\n" +
            "vec3 wi_look(vec3 p){ if(wi_mode==2){ vec3 d=normalize(wi_rayD),v=p-wi_rayO; float k=dot(v,d); wi_on=k>0.&&length(v-d*k)<=.001*k+1e-5; if(wi_on)wi_t=k; } return p; }\n" +
            "bool wi_enough(int n){ return wi_mode==2&&(wi_limit>0&&n>wi_limit||wi_far>0.&&wi_t>wi_far); }\n";

        sealed class Match
        {
            public Node Whole, Origin, Direction, Scale; public Func Func; public List<Node> Chain; public int Tier; public bool Step;
        }

        sealed class Root
        {
            public Node Expr; public string Path = ""; public int Level; public bool IsVariable => Expr.Kind == K.Id;
        }

        readonly Program prog; readonly HashSet<Sym> pixel = new HashSet<Sym>(); readonly Dictionary<Func, HashSet<Sym>> writes = new Dictionary<Func, HashSet<Sym>>();
        readonly List<Match> matches = new List<Match>(); readonly HashSet<Func> visited = new HashSet<Func>();
        readonly SortedDictionary<int, string> before = new SortedDictionary<int, string>(), replace = new SortedDictionary<int, string>();
        int temps;

        CameraSwap(Program p)
        {
            prog = p;
        }

        public static CameraSwap Run(string source, params string[] defined) => Run(source, null, defined);
        /// <summary>manual: where the camera is, for a shader where it is not found or where something else was taken for it.</summary>
        public static CameraSwap Run(string source, Manual manual, params string[] defined)
        {
            var c = new CameraSwap(Parser.Parse(source, defined));
            c.Go(manual);
            return c;
        }

        /// <summary>The names of the variables that hold the position and the direction, and the line after which both are final. The position may be empty.</summary>
        public sealed class Manual
        {
            public string Origin = "", Direction = ""; public int Line;
        }

        /// <summary>Every vec3 that has a name, with the line where it gets its first value: what a person can choose the camera from.</summary>
        public static List<KeyValuePair<string, int>> Vectors(string source)
        {
            var p = Parser.Parse(source);
            return p.Funcs.Where(f => f.Body != null).SelectMany(f => f.Body.All()).Where(n => n.Kind == K.Var && n.Type == "vec3").Select(n => new KeyValuePair<string, int>(n.Text, p.Tokens[n.From].Line)).Distinct().OrderBy(v => v.Value).ToList();
        }

        void Place(Manual m)
        {
            var f = prog.Funcs.Where(x => x.Body != null && prog.Tokens[x.From].Line <= m.Line).OrderBy(x => x.From).LastOrDefault();
            var after = f == null ? null : f.Body.All().Where(n => n.IsStatement && n.Parent != null && n.Parent.Kind == K.Block && prog.Tokens[n.To - 1].Line <= m.Line).OrderBy(n => n.To).ThenBy(n => n.From).LastOrDefault();
            if (after == null)
                throw new ShaderException(m.Line, "the camera cannot be put here: this line is not after a statement inside a function");
            foreach (var name in new[] { m.Direction, m.Origin }.Where(x => !string.IsNullOrEmpty(x)))
            {
                var first = name.Split('.')[0];
                var known = f.Params.FirstOrDefault(q => q.Name == first) ?? f.Body.All().Where(n => n.Kind == K.Var && n.Text == first && n.From < after.To).Select(n => n.Sym).LastOrDefault() ?? prog.Globals.LastOrDefault(g => g.Name == first);
                if (known == null)
                    throw new ShaderException(m.Line, "there is no variable '" + first + "' here");
                Unlock(known);
            }
            if (string.IsNullOrEmpty(m.Direction))
                throw new ShaderException(m.Line, "the name of the direction is missing");
            Put(after.To, "wi_direction ( " + m.Direction + " ) ; " + (string.IsNullOrEmpty(m.Origin) ? "" : "wi_origin ( " + m.Origin + " ) ; "));
            Origin = m.Origin;
            Direction = m.Direction;
            Line = m.Line;
            How = "set by hand";
        }

        void Go(Manual manual)
        {
            var main = prog.Main;
            foreach (var f in prog.Funcs)
                writes[f] = GlobalWrites(f, new HashSet<Func>());
            FindPixelDependent(main);
            FindNormalized();
            Visit(main, new List<Node>());
            var best = matches.OrderBy(Doubt).FirstOrDefault();
            if (best == null && manual == null)
                throw new ShaderException(prog.Tokens[main.From].Line, "no camera ray found: nothing in this shader looks like 'origin + direction * distance'. It may be a flat shader.");
            if (manual != null)
            {
                Place(manual);
                Finish(best);
                return;
            }
            Line = prog.Tokens[best.Whole.From].Line;
            How = new[] { "", "step along a ray in a loop", "step along a ray in a loop without an origin", "point on a ray outside a loop", "origin and direction passed to a function" }[best.Tier];
            Direction = Hook(best, best.Direction, true);
            if (best.Origin != null)
                Origin = Hook(best, best.Origin, false);
            else
            {
                Origin = "0";
                Put(best.Whole.From, "( wi_offset ( ) + ");
                Put(best.Whole.To, " )");
            }
            Finish(best);
        }

        void Finish(Match best)
        {
            foreach (var m in matches.Where(x => x.Tier < 4).GroupBy(x => x.Whole).Select(g => g.First()))
            {
                if (m.Step)
                {
                    var lhs = m.Whole[0];
                    string v = prog.Source(lhs);
                    replace[lhs.To] = "= wi_look ( " + v + " + (";
                    PutFirst(m.Whole.To, " ) )");
                }
                else
                {
                    Put(m.Whole.From, "wi_look ( ");
                    PutFirst(m.Whole.To, " )");
                }
            }
            var loop = best == null ? null : MarchLoop(best);
            if (loop != null && loop.Kind != K.Do)
            {
                var body = loop[loop.Kids.Count - 1];
                string n = "wi_n" + temps++;
                string after, end = End(best, loop, out after);
                Put(loop.From, "{ int " + n + " = 0 ; " + (end != null && after == null ? "wi_end = float ( " + end + " ) ; " : ""), loop.To, (after != null ? " if ( wi_on ) wi_sky = " + after + " ;" : "") + " }");
                Put(body.From, "{ if ( wi_enough ( ++ " + n + " ) ) break ; ", body.To, " }");
                HasLoop = true;
            }
            Code = Print();
        }

        /// <summary>The loop that walks along the camera ray, also when the step itself is in a helper that is called from it.</summary>
        Node MarchLoop(Match m) => m.Tier > 2 ? null : LoopOf(m.Whole) ?? (m.Chain.Count > 0 ? LoopOf(m.Chain[m.Chain.Count - 1]) : null);

        /// <summary>The value that the distance along the ray is compared with in the loop, such as 100.0 in "if (t > 100.0) break;".</summary>
        string End(Match m, Node loop, out string after)
        {
            after = null;
            var ray = new HashSet<Sym>(m.Direction.All().Where(x => x.Kind == K.Id).Select(x => x.Sym));
            var far = new HashSet<Sym>(m.Scale.All().Where(x => x.Kind == K.Id && x.Type == "float" && !ray.Contains(x.Sym)).Select(x => x.Sym));
            if (LoopOf(m.Whole) != loop || far.Count != 1 || Bare(m.Scale).Kids.Count != 2)
                return null;
            foreach (var n in loop.All().Where(x => x.Kind == K.Binary && x.Text.Trim('=').Length == 1 && "<>".Contains(x.Text[0]) && LoopOf(x) == loop | x.Parent == loop))
                for (int i = 0; i < 2; i++)
                {
                    var t = Bare(n[i]);
                    var limit = n[1 - i];
                    bool above = n.Text[0] == '>' == (i == 0), leaves = false, stays = false;
                    if (t.Kind != K.Id || !far.Contains(t.Sym))
                        continue;
                    if (limit.All().Any(x => x.Kind == K.Id && (Writes(loop, x.Sym) || x.Sym.Decl != null && x.Sym.Decl.From > loop.From) || x.Kind == K.Call && x.Target != null))
                        continue;
                    // "if (t > end || ...) break;" or "for (...; t < end && ...;)"
                    var up = n;
                    while (up.Parent != null && (up.Parent.Kind == K.Comma && up.Parent.Text == "()" || up.Parent.Text == "||" && up.Parent.Kind == K.Binary))
                        up = up.Parent;
                    if (up.Parent != null && up.Parent.Kind == K.If && up.Parent[0] == up)
                    {
                        var then = up.Parent[1];
                        while (then.Kind == K.Block && then.Kids.Count > 0)
                            then = then.Kids[then.Kids.Count - 1];
                        leaves = then.Kind == K.Jump && then.Text == "break" || then.Kind == K.Return;
                    }
                    up = n;
                    while (up.Parent != null && (up.Parent.Kind == K.Comma && up.Parent.Text == "()" || up.Parent.Text == "&&" && up.Parent.Kind == K.Binary))
                        up = up.Parent;
                    stays = up.Parent == loop && (loop.Kind == K.For ? loop[1] == up : loop[0] == up);
                    if (!(above && leaves || !above && stays))
                        continue;
                    if (t.Sym.Decl == null || t.Sym.Decl.From < loop.From)
                        after = t.Text + " >= ( " + prog.Source(limit) + " )";
                    return "( " + prog.Source(limit) + " )";
                }
            // a loop that returns what it hits: whoever gets past it hit nothing
            if (loop.All().Any(x => x.Kind == K.Return && LoopOf(x) == loop))
            {
                after = "true";
                return "";
            }
            return null;
        }

        // ---- which values differ per pixel ----
        void FindPixelDependent(Func main)
        {
            if (main.Params[1].Name != "")
                pixel.Add(main.Params[1]);
            int before;
            do
            {
                before = pixel.Count;
                foreach (var f in prog.Funcs.Where(x => x.Body != null))
                    foreach (var n in f.Body.All())
                    {
                        if (n.Kind == K.Var && n.Kids.Count > 0 && Pixel(n[0]))
                            pixel.Add(n.Sym);
                        if (n.Kind == K.Assign && Pixel(n[1]))
                        {
                            var s = Base(n[0]);
                            if (s != null)
                                pixel.Add(s);
                        }
                        if (n.Kind != K.Call || n.Target == null)
                            continue;
                        for (int i = 0; i < n.Kids.Count; i++)
                        {
                            var q = n.Target.Params[i];
                            if (q.Dir != "out" && Pixel(n[i]))
                                pixel.Add(q);
                            if (q.Out && pixel.Contains(q))
                            {
                                var s = Base(n[i]);
                                if (s != null)
                                    pixel.Add(s);
                            }
                        }
                    }
                // a function result differs per pixel when what it returns does
                foreach (var f in prog.Funcs.Where(x => x.Body != null && !varying.Contains(x)))
                    if (f.Body.All().Any(n => n.Kind == K.Return && n.Kids.Count > 0 && Pixel(n[0])))
                    {
                        varying.Add(f);
                        before = -1;
                    }
            } while (pixel.Count != before);
        }
        readonly HashSet<Func> varying = new HashSet<Func>();

        // ---- which values were normalized, or made from something that was ----
        readonly HashSet<Sym> unit = new HashSet<Sym>(); readonly HashSet<Func> unitFuncs = new HashSet<Func>();
        bool Unit(Node e) => e.All().Any(n => n.Kind == K.Id && n.Type != "float" && unit.Contains(n.Sym) || n.Kind == K.Call && (n.Target == null ? n.Text == "normalize" : unitFuncs.Contains(n.Target)));
        void FindNormalized()
        {
            int before;
            do
            {
                before = unit.Count + unitFuncs.Count;
                foreach (var f in prog.Funcs.Where(x => x.Body != null))
                    foreach (var n in f.Body.All())
                    {
                        if (n.Kind == K.Var && n.Kids.Count > 0 && n.Type != "float" && Unit(n[0]))
                            unit.Add(n.Sym);
                        if (n.Kind == K.Assign && n[1].Type != "float" && Unit(n[1]))
                        {
                            var s = Base(n[0]);
                            if (s != null)
                                unit.Add(s);
                        }
                        if (n.Kind == K.Return && n.Kids.Count > 0 && n[0].Type != "float" && Unit(n[0]))
                            unitFuncs.Add(f);
                        if (n.Kind != K.Call || n.Target == null)
                            continue;
                        for (int i = 0; i < n.Kids.Count; i++)
                        {
                            var q = n.Target.Params[i];
                            if (q.Dir != "out" && n[i].Type != "float" && Unit(n[i]))
                                unit.Add(q);
                            if (q.Out && unit.Contains(q))
                            {
                                var s = Base(n[i]);
                                if (s != null)
                                    unit.Add(s);
                            }
                        }
                    }
            } while (unit.Count + unitFuncs.Count != before);
        }
        bool Pixel(Node e) => e.All().Any(n => n.Kind == K.Id && (pixel.Contains(n.Sym) || n.Text == "gl_FragCoord") || n.Kind == K.Call && n.Target != null && varying.Contains(n.Target));

        static Node Bare(Node e)
        {
            while (e.Kind == K.Comma && e.Text == "()")
                e = e[0];
            return e;
        }
        static Node Unwrap(Node e)
        {
            e = Bare(e);
            while (e.Kind == K.Call && e.Text == "normalize" && e.Target == null)
                e = Bare(e[0]);
            return e;
        }
        static Sym Base(Node e)
        {
            e = Bare(e);
            while (e.Kind == K.Member || e.Kind == K.Index)
                e = Bare(e[0]);
            return e.Kind == K.Id ? e.Sym : null;
        }

        HashSet<Sym> GlobalWrites(Func f, HashSet<Func> busy)
        {
            HashSet<Sym> done;
            if (writes.TryGetValue(f, out done))
                return done;
            var set = new HashSet<Sym>();
            if (f.Body == null || !busy.Add(f))
                return set;
            foreach (var n in f.Body.All())
            {
                foreach (var s in Written(n))
                    if (s != null && s.Global)
                        set.Add(s);
                if (n.Kind == K.Call && n.Target != null)
                    set.UnionWith(GlobalWrites(n.Target, busy));
            }
            return set;
        }

        static IEnumerable<Sym> Written(Node n)
        {
            if (n.Kind == K.Assign || n.Kind == K.Postfix || n.Kind == K.Unary && (n.Text == "++" || n.Text == "--"))
                yield return Base(n[0]);
            if (n.Kind == K.Var && n.Kids.Count > 0)
                yield return n.Sym;
            if (n.Kind == K.Call && n.Target != null)
                for (int i = 0; i < n.Kids.Count; i++)
                    if (n.Target.Params[i].Out)
                        yield return Base(n[i]);
        }
        bool Writes(Node part, Sym s) => part.All().Any(n => Written(n).Contains(s) || s.Global && n.Kind == K.Call && n.Target != null && writes[n.Target].Contains(s));

        // ---- walk the program in the order it runs ----
        void Visit(Func f, List<Node> chain)
        {
            if (f.Body == null || !visited.Add(f))
                return;
            Walk(f.Body, f, chain);
        }

        void Walk(Node n, Func f, List<Node> chain)
        {
            if (n.Kind == K.Call && n.Target != null)
                Passed(n, f, chain);
            if (!TryMatch(n, f, chain))
                foreach (var k in n.Kids)
                    Walk(k, f, chain);
            else
                foreach (var k in n.All().Where(x => x.Kind == K.Call && x.Target != null))
                    Visit(k.Target, new List<Node>(chain) { k });
            if (n.Kind == K.Call && n.Target != null)
                Visit(n.Target, new List<Node>(chain) { n });
        }

        bool TryMatch(Node n, Func f, List<Node> chain)
        {
            var m = new Match { Whole = n, Func = f, Chain = chain };
            if (n.Kind == K.Assign && n.Text == "+=" && n.Type == "vec3" && Bare(n[0]).Kind == K.Id && Product(n[1], m))
            {
                m.Step = true;
                m.Origin = Bare(n[0]);
            }
            else if (n.Kind == K.Binary && n.Text == "+" && n.Type == "vec3")
            {
                var terms = new List<Node>();
                Terms(n, terms);
                var rays = terms.Where(x => Product(x, m)).ToList();
                if (rays.Count != 1)
                    return false;
                Product(rays[0], m);
                var rest = terms.Where(x => x != rays[0] && x.Type == "vec3").ToList();
                m.Origin = rest.FirstOrDefault(x => IsPlace(Unwrap(x))) ?? rest.FirstOrDefault();
                if (m.Origin == null)
                    return false;
            }
            else if (n.Kind == K.Binary && n.Text == "*" && n.Type == "vec3" && n.Parent != null && (n.Parent.Kind == K.Var || n.Parent.Kind == K.Assign && n.Parent.Text == "=" && n.Parent[1] == n) && Product(n, m))
            {
            }
            else
                return false;
            m.Tier = Tier(m);
            if (m.Origin == null && m.Tier != 2)
                return false;
            if (m.Tier == 3 && Colour(m))
                return false;
            matches.Add(m);
            return true;
        }

        // Last resort: intersect(ro, rd), with the direction different per pixel and the origin not.
        void Passed(Node n, Func f, List<Node> chain)
        {
            var v = n.Kids.Where(x => x.Type == "vec3").ToList();
            for (int i = 0; i + 1 < v.Count; i++)
                if (!Pixel(v[i]) && Pixel(v[i + 1]) && Unit(v[i + 1]) && IsPlace(Unwrap(v[i + 1])))
                {
                    matches.Add(new Match { Whole = n, Func = f, Chain = chain, Origin = Unwrap(v[i]), Direction = Unwrap(v[i + 1]), Scale = n, Tier = 4 });
                    return;
                }
        }

        static void Terms(Node n, List<Node> list)
        {
            n = Bare(n);
            if (n.Kind == K.Binary && n.Text == "+" && n.Type == "vec3")
            {
                Terms(n[0], list);
                Terms(n[1], list);
            }
            else
                list.Add(n);
        }
        bool IsPlace(Node e) => e.Type == "vec3" && IsVariable(e);
        bool IsVariable(Node e) => e.Kind == K.Id || e.Kind == K.Member && e[0].Type != null && prog.Structs.ContainsKey(e[0].Type) && IsVariable(Bare(e[0]));

        // direction * distance, with any number of plain numbers in it
        bool Product(Node n, Match m)
        {
            n = Bare(n);
            var factors = new List<Node>();
            Factors(n, factors);
            if (factors.Count < 2)
                return false;
            var vectors = factors.Where(x => x.Type != "float" && x.Type != "int").ToList();
            if (vectors.Count != 1 || vectors[0].Type != "vec3")
                return false;
            var d = Unwrap(vectors[0]);
            if (!Pixel(d))
                return false;
            m.Direction = IsPlace(d) ? d : Bare(vectors[0]);
            m.Scale = n;
            return true;
        }
        static void Factors(Node n, List<Node> list)
        {
            n = Bare(n);
            if (n.Kind == K.Binary && n.Text == "*" && n.Type == "vec3" && (Plain(n[0]) || Plain(n[1])))
            {
                Factors(n[0], list);
                Factors(n[1], list);
            }
            else
                list.Add(n);
        }

        // "colour + glow * amount" has the same shape as a ray. What tells them apart outside a loop: a direction was normalized somewhere, and a ray is not added to itself.
        bool Colour(Match m)
        {
            if (m.Step || !Unit(m.Direction))
                return true;
            var origin = Places(m.Origin); // by full name: ray.origin and ray.direction are two places
            if (Places(m.Direction).Overlaps(origin))
                return true;
            var p = m.Whole.Parent;
            return p != null && p.Kind == K.Assign && origin.Contains(prog.Source(p[0]));
        }
        HashSet<string> Places(Node e) => new HashSet<string>(e.All().Where(x => x.Type != "float" && IsVariable(x) && !(x.Parent != null && x.Parent != e.Parent && IsVariable(x.Parent))).Select(prog.Source));

        // The eye is usually the same for every pixel; a ray that starts somewhere else per pixel is more often light travelling on from a surface.
        // Outside a loop, "a + b * t" can be any curve, so there a ray handed to a function is the better sign unless the direction is a variable.
        double Doubt(Match m) => m.Tier + (m.Origin != null && !m.Step && Pixel(m.Origin) ? .5 : 0) + (m.Tier == 3 && !IsPlace(m.Direction) ? 1.2 : 0);

        static bool Plain(Node n) => n.Type == "float" || n.Type == "int";

        static Node LoopOf(Node n)
        {
            for (n = n.Parent; n != null; n = n.Parent)
                if (n.IsLoop)
                    return n;
            return null;
        }

        int Tier(Match m)
        {
            var fixedParts = new HashSet<Sym>(m.Direction.All().Where(x => x.Kind == K.Id).Select(x => x.Sym));
            var used = new HashSet<Sym>(m.Scale.All().Where(x => x.Kind == K.Id && !fixedParts.Contains(x.Sym)).Select(x => x.Sym));
            for (var loop = LoopOf(m.Whole); loop != null; loop = LoopOf(loop))
                if ((m.Step || used.Any(s => Writes(loop, s))) && !fixedParts.Any(d => Writes(loop, d)))
                    return m.Origin != null ? 1 : 2;
            // a helper such as "vec3 at(Ray r, float t)" that is called from a loop
            for (int i = m.Chain.Count - 1; i >= 0; i--)
            {
                var pars = used.Where(s => s.Param >= 0).ToList();
                if (pars.Count == 0)
                    break;
                var loop = LoopOf(m.Chain[i]);
                if (i != m.Chain.Count - 1)
                    break;
                if (loop != null && pars.Any(s => m.Chain[i][s.Param].All().Any(x => x.Kind == K.Id && Writes(loop, x.Sym))))
                    return m.Origin != null ? 1 : 2;
            }
            return 3;
        }

        // ---- follow a value back to where the shader's camera ends ----
        Root Trace(Match m, Node e, bool direction)
        {
            var r = new Root { Expr = Unwrap(e), Level = m.Chain.Count };
            for (int guard = 0; guard < 64; guard++)
            {
                var x = r.Expr;
                if (x.Kind == K.Member && x[0].Type != "vec3")
                {
                    r.Path = "." + x.Text + r.Path;
                    r.Expr = Unwrap(x[0]);
                    continue;
                }
                Struct st;
                if (x.Kind == K.Call && x.Target == null && r.Path != "" && prog.Structs.TryGetValue(x.Text, out st))
                {
                    var parts = r.Path.Substring(1).Split(new[] { '.' }, 2);
                    int i = st.Fields.FindIndex(q => q.Key == parts[0]);
                    r.Expr = Unwrap(x[i]);
                    r.Path = parts.Length > 1 ? "." + parts[1] : "";
                    continue;
                }
                if (x.Kind != K.Id)
                    break;
                if (x.Sym.Param >= 0 && r.Level > 0 && x.Sym.Dir == "in" && !WrittenBefore(m, r.Level, x.Sym))
                {
                    r.Level--;
                    r.Expr = Unwrap(m.Chain[r.Level][x.Sym.Param]);
                    continue;
                }
                // "vec3 p = ro;" is the same place under another name
                if (x.Sym.Param < 0 && x.Sym.Decl != null && x.Sym.Decl.Kids.Count > 0 && !x.Sym.Global && !WrittenBefore(m, r.Level, x.Sym, x.Sym.Decl))
                {
                    var init = Unwrap(x.Sym.Decl[0]);
                    var b = init;
                    while (b.Kind == K.Member && b[0].Type != "vec3")
                        b = Unwrap(b[0]);
                    if (b.Kind == K.Id && (init.Type == x.Type) && b.Sym.Decl != null | b.Sym.Param >= 0)
                    {
                        r.Expr = init;
                        continue;
                    }
                }
                // "Ray r = Ray(ro, rd, 0.);" stays that ray when only its other parts change
                if (r.Path != "" && x.Sym.Param < 0 && x.Sym.Decl != null && x.Sym.Decl.Kids.Count > 0 && !x.Sym.Global)
                {
                    var made = Unwrap(x.Sym.Decl[0]);
                    if (made.Kind == K.Call && made.Target == null && prog.Structs.ContainsKey(made.Text) && !Sets(FuncAt(m, r.Level).Body, x.Sym, r.Path, 0))
                    {
                        r.Expr = made;
                        continue;
                    }
                }
                // "vec3 oc = ro - center;" in a helper: the ray itself is the parameter it was made from
                if (r.Path == "" && x.Sym.Param < 0 && r.Level > (direction ? 0 : dirLevel) && x.Sym.Decl != null && x.Sym.Decl.Kids.Count > 0 && !x.Sym.Global)
                {
                    var from = x.Sym.Decl[0].All().Where(q => q.Kind == K.Id && q.Sym.Param >= 0 && q.Type == "vec3" && (!direction || pixel.Contains(q.Sym))).GroupBy(q => q.Sym).ToList();
                    if (from.Count == 1)
                    {
                        r.Expr = from[0].First();
                        continue;
                    }
                }
                break;
            }
            return r;
        }

        /// <summary>Whether a part of a struct, or all of it, gets another value after it was made.</summary>
        bool Sets(Node body, Sym s, string path, int depth)
        {
            foreach (var n in body.All())
            {
                if (n.Kind == K.Assign && Base(n[0]) == s)
                {
                    string part = prog.Source(n[0]).Replace(" ", "").Substring(s.Name.Length);
                    if (part.Contains("[") || path.StartsWith(part) || part.StartsWith(path))
                        return true;
                }
                if (n.Kind == K.Call && n.Target != null)
                    for (int i = 0; i < n.Kids.Count; i++)
                        if (n.Target.Params[i].Out && Base(n[i]) == s)
                        {
                            var body2 = (prog.Funcs.FirstOrDefault(f => f.Body != null && f.Name == n.Target.Name && f.Params.Count == n.Kids.Count) ?? n.Target).Body;
                            if (body2 == null || depth > 8 || Bare(n[i]).Kind != K.Id || Sets(body2, n.Target.Params[i], path, depth + 1))
                                return true;
                        }
            }
            return false;
        }

        Node StatementAt(Match m, int level)
        {
            var n = level == m.Chain.Count ? m.Whole : m.Chain[level];
            while (!n.IsStatement || n.Parent != null && n.Parent.Kind == K.For && n.Parent[3] != n)
                n = n.Parent;
            return n;
        }

        // the last statement that sets the variable before the ray is used, or null
        Node LastWrite(Match m, int level, Sym s, Node ignore = null, int camera = int.MaxValue)
        {
            for (var n = StatementAt(m, level); n.Parent != null; n = n.Parent)
            {
                if (n.Parent.Kind == K.For && Writes(n.Parent[0], s))
                    return n.Parent[0];
                if (n.Parent.Kind != K.Block)
                    continue;
                for (int i = n.Parent.Kids.IndexOf(n) - 1; i >= 0; i--)
                    if (Writes(n.Parent[i], s) && !(n.Parent[i].From >= camera && Moves(n.Parent[i], s)) && !(ignore != null && ignore.Parent == n.Parent[i]))
                        return n.Parent[i];
            }
            return null;
        }
        bool WrittenBefore(Match m, int level, Sym s, Node ignore = null) => LastWrite(m, level, s, ignore) != null;

        // Once the direction is final, a pixel dependent change of the origin moves along the ray, for example to a bounding sphere. That is no longer the camera.
        bool Moves(Node statement, Sym s) => statement.All().Any(n => n.Kind == K.Assign && Base(n[0]) == s && Pixel(n[1]) || n.Kind == K.Call && n.Target != null && Written(n).Contains(s) && Pixel(n));

        Func dirFunc; int dirAt = -1, dirLevel;

        string Hook(Match m, Node part, bool direction)
        {
            string call = direction ? "wi_direction" : "wi_origin";
            var r = Trace(m, part, direction);
            if (direction)
                dirLevel = r.Level;
            if (r.Expr.Kind == K.Id && r.Expr.Sym.Name != "" && (r.Expr.Sym.Decl != null || r.Expr.Sym.Param >= 0))
            {
                var s = r.Expr.Sym;
                string text = s.Name + r.Path;
                Unlock(s);
                for (int level = r.Level; level >= 0; level--)
                {
                    var func = FuncAt(m, level);
                    bool shared = !direction && func == dirFunc;
                    var last = LastWrite(m, level, s, null, shared ? dirAt : int.MaxValue);
                    if (shared && last != null && last.To <= dirAt)
                    {
                        Put(dirAt, call + " ( " + text + " ) ; ");
                        return text;
                    }
                    if (last != null)
                    {
                        if (direction && last.Parent.Kind != K.For)
                        {
                            dirFunc = func;
                            dirAt = last.To;
                        }
                        if (last.Parent.Kind == K.For)
                            Put(last.Parent[3].From, "{ " + call + " ( " + text + " ) ; ", last.Parent[3].To, " }");
                        else
                            Put(last.To, call + " ( " + text + " ) ; ");
                        return text;
                    }
                    if (!s.Global || level == 0)
                    {
                        Put(FuncAt(m, level).Body.From + 1, call + " ( " + text + " ) ; ");
                        return text;
                    }
                }
            }
            // the ray is written out on the spot, so give it a name first
            var at = StatementAt(m, r.Level);
            string name = "wi_v" + temps++;
            string value = prog.Source(r.Expr);
            bool alone = at.Parent != null && at.Parent.Kind == K.Block;
            if (r.Path != "")
            {
                replace[r.Expr.From] = name;
                Blank(r.Expr.From + 1, r.Expr.To);
                Struct st;
                value = (prog.Structs.TryGetValue(r.Expr.Type, out st) ? st.Name : r.Expr.Type) + " " + name + " = " + value;
            }
            else
            {
                replace[r.Expr.From] = name;
                Blank(r.Expr.From + 1, r.Expr.To);
                value = "vec3 " + name + " = " + value;
            }
            string code = value + " ; " + call + " ( " + name + r.Path + " ) ; ";
            if (alone)
                Put(at.From, code);
            else
                Put(at.From, "{ " + code, at.To, " }");
            return prog.Source(r.Expr) + r.Path;
        }

        Func FuncAt(Match m, int level) => level == m.Chain.Count ? m.Func : level == 0 ? prog.Main : m.Chain[level - 1].Target;

        void Unlock(Sym s)
        {
            if (!s.Const)
                return;
            int i = s.Decl != null ? s.Decl.From : -1;
            if (i < 0)
                return;
            for (i--; i >= 0 && prog.Tokens[i].Text != ";" && prog.Tokens[i].Text != "}" && prog.Tokens[i].Text != "{"; i--)
                if (prog.Tokens[i].Text == "const")
                    replace[i] = "";
        }

        // ---- editing the token list ----
        void Put(int at, string s)
        {
            string o;
            before[at] = before.TryGetValue(at, out o) ? o + s : s;
        }
        void PutFirst(int at, string s)
        {
            string o;
            before[at] = before.TryGetValue(at, out o) ? s + o : s;
        }
        void Put(int from, string s, int to, string e)
        {
            Put(from, s);
            PutFirst(to, e);
        }
        void Blank(int from, int to)
        {
            for (; from < to; from++)
                replace[from] = "";
        }

        string Print()
        {
            var b = new StringBuilder();
            int line = 1;
            for (int i = 0; i < prog.Tokens.Count; i++)
            {
                string s;
                if (before.TryGetValue(i, out s))
                    b.Append(s);
                var t = prog.Tokens[i];
                if (t.Kind == Tok.End)
                    break;
                while (line < t.Line)
                {
                    b.Append('\n');
                    line++;
                }
                b.Append(replace.TryGetValue(i, out s) ? s : t.Text == "gl_FragCoord" ? "wi_coord" : t.Text).Append(' ');
            }
            return b.Append('\n').ToString();
        }
    }
}
