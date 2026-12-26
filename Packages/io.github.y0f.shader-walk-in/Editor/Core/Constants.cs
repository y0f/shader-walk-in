using System;
using System.Collections.Generic;
using System.Linq;
using static WalkIn.Types;

namespace WalkIn
{
    /// <summary>Works out constant expressions as a browser does: a float has 32 bits after every step, and a whole number that gets too large wraps around.</summary>
    public sealed class Constants
    {
        readonly Dictionary<string, Struct> structs; readonly Dictionary<Node, double[]> known = new Dictionary<Node, double[]>();
        public Constants(Dictionary<string, Struct> structs)
        {
            this.structs = structs;
        }

        /// <summary>The value of a constant scalar, or null.</summary>
        public double? Value(Node n) => Plain(n.Type) ? Values(n)?[0] : null;

        /// <summary>All numbers of a constant, in the order of its constructor. Null when it is not a constant, not valid, or uses something that is not worked out here.</summary>
        public double[] Values(Node n)
        {
            double[] v;
            if (known.TryGetValue(n, out v))
                return v;
            v = Work(n);
            if (v != null && v.Length != Count(n.Type))
                v = null;
            known[n] = v;
            return v;
        }

        int Count(string type)
        {
            Struct s;
            if (IsArray(type))
                return Length(type) * Count(Element(type));
            return type == null || type == "void" ? -1 : structs.TryGetValue(type, out s) ? s.Fields.Sum(f => Count(f.Value)) : Size(type);
        }

        double[] Work(Node n)
        {
            switch (n.Kind)
            {
                case K.Num:
                    return new[] { Parser.Number(n.Text, 0, out _) };
                case K.Id:
                    {
                        var s = n.Sym;
                        return s.Const && s.Param < 0 && s.Decl != null && s.Decl.Kids.Count > 0 && s.Decl[0].Type == s.Type ? Values(s.Decl[0]) : null;
                    }
                case K.Comma:
                    return n.Text == "()" ? Values(n[0]) : null;
                case K.Member:
                    return Member(n);
                case K.Index:
                    {
                        var i = Value(n[1]);
                        var of = i == null || Scalar(n[1].Type) == "float" || Scalar(n[1].Type) == "bool" ? null : Values(n[0]);
                        int size = Count(n.Type);
                        return of != null && i >= 0 && (i + 1) * size <= of.Length ? Cut(of, (int)i * size, size) : null;
                    }
                case K.Ternary:
                    {
                        var c = n[0].Type == "bool" ? Value(n[0]) : null;
                        double[] a = Values(n[1]), b = Values(n[2]);
                        return c == null || a == null || b == null || n[1].Type != n[2].Type ? null : c != 0 ? a : b;
                    }
                case K.Unary:
                    return Unary(n);
                case K.Binary:
                    return Binary(n);
                case K.Call:
                    return n.Target != null ? null : Plain(n.Text) || Vec(n.Text) || Mat(n.Text) || IsArray(n.Text) || structs.ContainsKey(n.Text) ? Make(n) : Builtin(n);
            }
            return null;
        }

        static double[] Cut(double[] v, int from, int size) => v.Skip(from).Take(size).ToArray();

        double[] Member(Node n)
        {
            string of = n[0].Type;
            Struct s;
            if (n.Text == "length()")
                return IsArray(of) && Length(of) > 0 ? new double[] { Length(of) } : null;
            var v = Values(n[0]);
            if (v == null)
                return null;
            if (structs.TryGetValue(of, out s))
                return Cut(v, s.Fields.TakeWhile(f => f.Key != n.Text).Sum(f => Count(f.Value)), Count(n.Type));
            return Vec(of) && n.Text.All(c => Part(c) >= 0 && Part(c) < v.Length) ? n.Text.Select(c => v[Part(c)]).ToArray() : null;
        }

        double[] Unary(Node n)
        {
            var v = Values(n[0]);
            if (v == null || IsArray(n.Type) || structs.ContainsKey(n.Type))
                return null;
            string kind = Scalar(n.Type), op = n.Text;
            if (op == "!" && n.Type == "bool")
                return new[] { 1 - v[0] };
            if (kind == "bool" || op != "-" && op != "+" && (op != "~" || kind == "float"))
                return null;
            return v.Select(x => op == "+" ? x : Fit(op == "-" ? -x : -x - 1, kind)).ToArray();
        }

        double[] Binary(Node n)
        {
            double[] a = Values(n[0]), b = a == null ? null : Values(n[1]);
            if (b == null)
                return null;
            string x = n[0].Type, y = n[1].Type, op = n.Text;
            Func<bool, double[]> truth = t => new double[] { t ? 1 : 0 };
            if (op == "==" || op == "!=")
                return x == y ? truth(a.Zip(b, (p, q) => p == q).All(t => t) == (op == "==")) : null;
            if (op == "&&" || op == "||" || op == "^^")
                return x != "bool" || y != "bool" ? null : truth(op == "&&" ? a[0] + b[0] == 2 : op == "||" ? a[0] + b[0] > 0 : a[0] != b[0]);
            if (op[0] == '<' && op != "<<" || op[0] == '>' && op != ">>")
                return x != y || !Plain(x) || x == "bool" ? null : truth(op == "<" ? a[0] < b[0] : op == ">" ? a[0] > b[0] : op == "<=" ? a[0] <= b[0] : a[0] >= b[0]);

            if (IsArray(x) || IsArray(y) || structs.ContainsKey(x) || structs.ContainsKey(y) || op == "*" && (Mat(x) && !Plain(y) || Mat(y) && !Plain(x)))
                return null;
            string kind = Scalar(x);
            bool shift = op == "<<" || op == ">>", real = kind == "float";
            if (kind == "bool" || Scalar(y) == "bool" || (shift ? Scalar(y) == "float" : Scalar(y) != kind) || x != y && !Plain(y) && (shift ? Size(x) != Size(y) : !Plain(x)))
                return null;
            var v = new double[Math.Max(a.Length, b.Length)];
            for (int i = 0; i < v.Length; i++)
            {
                double? r = real ? Real(op, a[i % a.Length], b[i % b.Length]) : Whole(op, (long)a[i % a.Length], (long)b[i % b.Length]);
                if (r == null)
                    return null;
                v[i] = Fit(r.Value, kind);
            }
            return v;
        }
        static double? Real(string op, double a, double b) => op == "+" ? a + b : op == "-" ? a - b : op == "*" ? a * b : op == "/" ? a / b : (double?)null;
        static double? Whole(string op, long a, long b)
        {
            switch (op)
            {
                case "+":
                    return a + b;
                case "-":
                    return a - b;
                case "*":
                    return (uint)unchecked(a * b); // more than a double can hold, but only the lowest 32 bits count
                case "&":
                    return a & b;
                case "|":
                    return a | b;
                case "^":
                    return a ^ b;
                case "/":
                    return b == 0 ? (double?)null : a / b;
                case "%":
                    return b == 0 ? (double?)null : a % b;
                case "<<":
                    return b < 0 || b > 31 ? (double?)null : a << (int)b;
                default:
                    return b < 0 || b > 31 ? (double?)null : a >> (int)b;
            }
        }
        static double Fit(double x, string kind) => kind == "float" ? (float)x : kind == "int" ? unchecked((int)(long)x) : kind == "uint" ? unchecked((uint)(long)x) : x;

        static double? Turn(double x, string from, string to)
        {
            if (to == "bool")
                return x != 0 ? 1 : 0;
            if (from != "float" || to == "float")
                return Fit(x, to);
            x = Math.Truncate(x);
            return x >= (to == "int" ? int.MinValue : 0) && x <= (to == "int" ? int.MaxValue : uint.MaxValue) ? x : (double?)null;
        }

        double[] Make(Node n)
        {
            var parts = n.Kids.Select(Values).ToList();
            Struct s;
            string type = n.Text;
            if (parts.Count == 0 || parts.Contains(null))
                return null;
            if (IsArray(type))
                return n.Kids.All(k => k.Type == Element(type)) ? parts.SelectMany(p => p).ToArray() : null;
            if (structs.TryGetValue(type, out s))
                return n.Kids.Select(k => k.Type).SequenceEqual(s.Fields.Select(f => f.Value)) ? parts.SelectMany(p => p).ToArray() : null;
            if (n.Kids.Any(k => IsArray(k.Type) || structs.ContainsKey(k.Type)) || Mat(type) && n.Kids.Any(k => Mat(k.Type)))
                return null;
            int size = Size(type);
            var v = n.Kids.SelectMany((k, i) => parts[i].Select(x => Turn(x, Scalar(k.Type), Scalar(type)))).ToList();
            if (v.Count == 1 && Mat(type))
                v = Enumerable.Range(0, size).Select(i => i % Rows(type) == i / Rows(type) ? v[0] : 0).ToList();
            else if (v.Count == 1)
                v = Enumerable.Repeat(v[0], size).ToList();
            else if (v.Count < size || v.Count - parts.Last().Length >= size || Mat(type) && v.Count > size)
                return null; // the last value has to be needed
            return v.Take(size).Contains(null) ? null : v.Take(size).Select(x => x.Value).ToArray();
        }

        static float F(double x) => (float)x;
        static readonly Dictionary<string, Func<double, double>> One = new Dictionary<string, Func<double, double>>
        {
            { "abs", Math.Abs }, { "sign", x => x > 0 ? 1 : x < 0 ? -1 : 0 }, { "floor", Math.Floor }, { "ceil", Math.Ceiling }, { "trunc", Math.Truncate }, { "fract", x => x - Math.Floor(x) },
            { "round", x => Math.Round(x, MidpointRounding.AwayFromZero) }, { "roundEven", x => Math.Round(x) }, { "sqrt", Math.Sqrt }, { "inversesqrt", x => 1 / F(Math.Sqrt(x)) },
            { "sin", Math.Sin }, { "cos", Math.Cos }, { "tan", Math.Tan }, { "asin", Math.Asin }, { "acos", Math.Acos }, { "atan", Math.Atan }, { "exp", Math.Exp }, { "log", Math.Log },
            { "exp2", x => Math.Pow(2, x) }, { "log2", x => Math.Log(x) / Math.Log(2) }, { "radians", x => x * F(Math.PI / 180) }, { "degrees", x => x * F(180 / Math.PI) }
        };
        static readonly Dictionary<string, Func<double, double, double>> Two = new Dictionary<string, Func<double, double, double>>
        {
            { "min", Math.Min }, { "max", Math.Max }, { "mod", (x, y) => x - F(y * Math.Floor(F(x / y))) }, { "pow", (x, y) => x < 0 ? double.NaN : Math.Pow(x, y) }, { "step", (e, x) => x < e ? 0 : 1 }, { "atan", (y, x) => x == 0 && y == 0 ? double.NaN : Math.Atan2(y, x) }
        };
        static readonly Dictionary<string, Func<double, double, double, double>> Three = new Dictionary<string, Func<double, double, double, double>>
        {
            { "clamp", (x, a, b) => a > b ? double.NaN : Math.Min(Math.Max(x, a), b) }, { "mix", (x, y, a) => F(x * F(1 - a)) + F(y * a) },
            { "smoothstep", (a, b, x) => { if (a >= b) return double.NaN; double t = Math.Min(Math.Max(F(F(x - a) / F(b - a)), 0), 1); return F(t * t) * F(3 - F(2 * t)); } }
        };

        double[] Builtin(Node n)
        {
            int count = n.Kids.Count;
            string f = n.Text;
            bool whole = f == "abs" || f == "sign" || f == "min" || f == "max" || f == "clamp";
            if (!(count == 1 && One.ContainsKey(f) || count == 2 && Two.ContainsKey(f) || count == 3 && Three.ContainsKey(f)))
                return null;
            foreach (var k in n.Kids)
                if (!Plain(k.Type) && k.Type != n.Type || Mat(k.Type) || Scalar(k.Type) != Scalar(n.Type) || Scalar(k.Type) != "float" && !(whole && k.Type != "bool"))
                    return null;
            var parts = n.Kids.Select(Values).ToList();
            if (parts.Contains(null))
                return null;
            var v = Enumerable.Range(0, Size(n.Type)).Select(i =>
            {
                Func<int, double> at = k => parts[k][i % parts[k].Length];
                return Fit(count == 1 ? One[f](at(0)) : count == 2 ? Two[f](at(0), at(1)) : Three[f](at(0), at(1), at(2)), Scalar(n.Type));
            }).ToArray();
            return v.Any(double.IsNaN) ? null : v; // outside what the function is defined for
        }
    }
}
