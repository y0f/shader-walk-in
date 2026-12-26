using System.Collections.Generic;

namespace WalkIn
{
    /// <summary>What the name of a GLSL type says. Arrays are written like "float[3]".</summary>
    static class Types
    {
        public static readonly HashSet<string> Basic = new HashSet<string>(("void bool int uint float vec2 vec3 vec4 ivec2 ivec3 ivec4 uvec2 uvec3 uvec4 bvec2 bvec3 bvec4 " +
            "mat2 mat3 mat4 mat2x2 mat2x3 mat2x4 mat3x2 mat3x3 mat3x4 mat4x2 mat4x3 mat4x4 sampler2D sampler3D samplerCube sampler2DArray").Split(' '));

        public static bool Plain(string t) => t == "float" || t == "int" || t == "uint" || t == "bool";
        public static bool Vec(string t) => t != null && t.Contains("vec") && Basic.Contains(t);
        public static bool Mat(string t) => t != null && t.StartsWith("mat") && Basic.Contains(t);
        public static bool IsArray(string t) => t != null && t.Contains("[");

        public static string Scalar(string t) => Plain(t) ? t : t[0] == 'i' ? "int" : t[0] == 'u' ? "uint" : t[0] == 'b' ? "bool" : "float";
        public static string Vector(string scalar, int n) => (scalar == "float" ? "" : scalar.Substring(0, 1)) + "vec" + n;
        public static string Matrix(int columns, int rows) => "mat" + columns + (rows == columns ? "" : "x" + rows);
        public static int Columns(string m) => m[3] - '0';
        public static int Rows(string t) => t[t.Length - 1] - '0';
        /// <summary>How many numbers a scalar, a vector or a matrix holds.</summary>
        public static int Size(string t) => Vec(t) ? Rows(t) : Mat(t) ? Columns(t) * Rows(t) : 1;

        public static string Element(string array)
        {
            int i = array.IndexOf('['), e = array.IndexOf(']');
            return array.Substring(0, i) + array.Substring(e + 1);
        }
        public static int Length(string array)
        {
            int i = array.IndexOf('['), e = array.IndexOf(']');
            return e > i + 1 ? int.Parse(array.Substring(i + 1, e - i - 1)) : 0;
        }
        /// <summary>The place of x, y, z and w, or of their other names, in a vector.</summary>
        public static int Part(char c) => "xyzwrgbastpq".IndexOf(c) % 4;
    }
}
