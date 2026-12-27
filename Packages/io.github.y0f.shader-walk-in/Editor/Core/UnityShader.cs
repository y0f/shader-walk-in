using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace WalkIn
{
    /// <summary>
    /// Writes the Unity shaders for a pasted shader: the inside of a box, drawn from the position of each eye.
    /// Position 0,0,0 of the object is where the shader's own camera stands, and its forward is where that camera looks.
    /// </summary>
    public static class UnityShader
    {
        public enum Kind
        {
            /// <summary>The place itself.</summary>
            Walk,
            /// <summary>Draws the shader's own camera ray into a small picture. Unity reads the camera properties from that.</summary>
            Probe,
            /// <summary>Draws the view of one eye into a picture of a lower resolution, with the distance in alpha. The place shows that picture.</summary>
            Picture,
            /// <summary>A buffer of a shader with several passes. It has no camera and is drawn again for every step.</summary>
            Buffer
        }

        /// <summary>note: goes on top of the file as a comment, such as the author and the licence.</summary>
        public static string Write(string name, string glsl, Kind kind = Kind.Walk, IReadOnlyList<Setting> settings = null, string note = "", CameraSwap.Manual manual = null, IReadOnlyList<string> textures = null)
        {
            settings = settings ?? new Setting[0];
            var live = settings.Where(s => s.Live).ToList();
            // at the end, so that the numbers of the lines stay the same
            string kinds = Passes.Pragmas(textures), plain = Settings.Apply(glsl, settings) + kinds;
            var start = live.ToDictionary(s => s.Name, Start);
            string code = kind == Kind.Buffer ? Hlsl.Convert(plain, start) : Hlsl.Convert(CameraSwap.Prelude + CameraSwap.Run(plain, manual).Code + kinds, start);
            var b = new StringBuilder();
            foreach (var line in note.Replace("\r", "").Split('\n'))
                if (line.Trim() != "")
                    b.Append("// ").Append(line.Trim()).Append('\n');
            b.Append("Shader \"").Append(name.Replace("\"", "'")).Append("\"\n{\n    Properties\n    {\n");
            if (live.Count > 0)
                b.Append("        [Header(From the shader itself)]\n");
            foreach (var s in live)
                b.Append("        ").Append(Property(s)).Append('\n');
            for (int i = 0; i < 4; i++)
            {
                string t = Hlsl.Channel(code, i);
                if (t != null)
                    b.Append($"        [WalkInChannel] iChannel{i} (\"Channel {i}\", {t}) = \"black\" {{}}\n        [HideInInspector] wi_storediChannel{i} (\"Channel {i} was stored as sRGB\", Float) = 0\n");
            }
            b.Append(Properties).Append("    }\n    SubShader\n    {\n").Append(kind == Kind.Walk ? WalkState : FlatState).Append("        Pass\n        {\n            HLSLPROGRAM\n").Append(kind == Kind.Walk || kind == Kind.Picture ? "#pragma shader_feature_local WI_RIDE\n" : "").Append(Top);
            foreach (var s in live)
                b.Append(s.Type.StartsWith("vec") ? "float4 " : "float ").Append(s.Property).Append(";\n");
            return b.Append(Hlsl.Prelude).Append(code).Append('\n').Append(Host.Replace("CHANNELS", Sizes(code)).Replace("wi_coord = gl_FragCoord;", kind == Kind.Buffer ? "" : "wi_coord = gl_FragCoord;")).Append(kind == Kind.Walk ? Shared + Walk : kind == Kind.Probe ? Probe : kind == Kind.Buffer ? Buffer : Shared + Picture).Append("            ENDHLSL\n        }\n    }\n}\n").ToString();
        }

        static string Sizes(string code) => string.Concat(Enumerable.Range(0, 4).Select(i => new { i, kind = Hlsl.Channel(code, i) }).Where(c => c.kind != null)
            .Select(c => $" iChannelResolution[{c.i}] = float3(wi_textureSize(iChannel{c.i}, sampleriChannel{c.i}, 0, 0){(c.kind == "3D" ? "" : ", 1")});"));

        // ---- a setting as a property of the material ----
        static string N(double x) => x.ToString("0.#######", CultureInfo.InvariantCulture);
        /// <summary>"MAX_DIST" and "maxDist" both become "Max dist".</summary>
        public static string Label(string name)
        {
            var b = new StringBuilder();
            char last = ' ';
            foreach (char c in name)
            {
                if (c == '_')
                {
                    if (last != ' ')
                        b.Append(last = ' ');
                    continue;
                }
                if (char.IsUpper(c) && char.IsLower(last))
                    b.Append(' ');
                b.Append(last = c);
            }
            string s = b.ToString().Trim();
            if (s.Length > 2 || s.Contains(' '))
                s = s.ToLowerInvariant();
            return s.Length == 0 ? name : s.Length > 2 ? char.ToUpperInvariant(s[0]) + s.Substring(1) : s;
        }
        static string Property(Setting s)
        {
            string at = s.Property + " (\"" + Label(s.Name) + "\", ", four = "(" + string.Join(", ", Enumerable.Range(0, 4).Select(i => N(i < s.Value.Length ? s.Value[i] : s.Color ? 1 : 0))) + ")";
            if (s.Type == "bool")
                return "[ToggleUI] " + at + "Float) = " + N(s.Value[0]);
            if (s.Color)
                return at + "Color) = " + four;
            if (s.Type.StartsWith("vec"))
                return at + "Vector) = " + four;
            return (s.Type == "int" ? "[IntRange] " : "") + at + "Range(" + N(s.Min) + ", " + N(s.Max) + ")) = " + N(s.Value[0]);
        }
        // Unity hands over a colour in linear light when the project uses that. The shader wants the numbers of the author.
        static string Start(Setting s) =>
            s.Type == "bool" ? "(" + s.Property + " > 0.5)" : s.Type == "int" ? "(int)round(" + s.Property + ")" : s.Type == "float" ? s.Property :
            s.Color ? (s.Type == "vec3" ? "wi_color(" + s.Property + ").rgb" : "wi_color(" + s.Property + ")") : s.Property + "." + "xyzw".Substring(0, s.Type[3] - '0');

        const string Properties =
@"        [Header(Place)]
        [HideInInspector] _Shape (""Show as"", Float) = 0
        _WorldScale (""Shader units per metre"", Float) = 1
        [HideInInspector] _BoxMiddle (""Middle of the box, from its camera"", Vector) = (0, 0, 0, 0)
        _TimeSpeed (""Time speed"", Float) = 1
        _TimeOffset (""Time offset"", Float) = 0
        [Toggle(WI_RIDE)] _Ride (""Ride along with its camera"", Float) = 0
        [ToggleUI] _ScreenEffects (""Keep effects on the screen"", Float) = 0
        [Header(Quality)]
        _MaxSteps (""Most steps, 0 for its own"", Float) = 0
        _MirrorSteps (""Most steps in mirrors and photos, 0 is the same"", Float) = 0
        _ViewDistance (""View distance, 0 for unlimited"", Float) = 0
        _FarColor (""Colour at the view distance"", Color) = (0.5, 0.5, 0.5, 1)
        [Header(Fading to another shader)]
        _Fade (""How much is visible"", Range(0, 1)) = 1
        [ToggleUI] _FadeFlip (""The other half"", Float) = 0
        [HideInInspector] _Step (""Steps of the buffers so far"", Float) = 0
        [HideInInspector] _StepSize (""Size of the buffers"", Vector) = (0, 0, 0, 0)
        [HideInInspector] _TimeSynced (""Time comes from a script"", Float) = 0
        [HideInInspector] _Eye (""Camera position"", Vector) = (0, 0, 0, 0)
        [HideInInspector] _EyeStart (""Start of the middle ray"", Vector) = (0, 0, 0, 0)
        [HideInInspector] _Right (""Camera right"", Vector) = (1, 0, 0, 0)
        [HideInInspector] _Up (""Camera up"", Vector) = (0, 1, 0, 0)
        [HideInInspector] _Forward (""Camera forward"", Vector) = (0, 0, 1, 0)
        [HideInInspector] _RayLength (""Length of a camera ray"", Float) = 1
        [HideInInspector] _Size (""Size of the picture in pixels"", Vector) = (1920, 1080, 0, 0)
        [HideInInspector] _Picture (""Share of the picture that is used"", Float) = 0
        [HideInInspector] _PictureTan (""Half the width and height of the picture at 1 metre"", Vector) = (1, 1, 0, 0)
        [HideInInspector] [NoScaleOffset] _Picture0 (""Left eye"", 2D) = ""black"" {}
        [HideInInspector] [NoScaleOffset] _Picture1 (""Right eye"", 2D) = ""black"" {}
";
        // after the skybox, which would otherwise be drawn over everything that is at the far end
        const string WalkState = "        Tags { \"RenderType\"=\"Opaque\" \"Queue\"=\"Geometry+510\" \"DisableBatching\"=\"True\" \"IgnoreProjector\"=\"True\" }\n        Cull Front\n";
        const string FlatState = "        Cull Off ZTest Always ZWrite Off\n";

        const string Top =
@"#pragma vertex wi_vert
#pragma fragment wi_frag
#pragma target 3.5
#include ""UnityCG.cginc""
static float3 iResolution; static float iTime, iTimeDelta, iFrameRate, iSampleRate; static int iFrame; static float4 iMouse, iDate, gl_FragCoord;
static float iChannelTime[4]; static float3 iChannelResolution[4];
float _WorldScale, _TimeSpeed, _TimeOffset, _TimeSynced, _RayLength, _ScreenEffects, _MaxSteps, _MirrorSteps, _ViewDistance, _Fade, _FadeFlip, _VRChatMirrorMode, _VRChatCameraMode, _Step, _Shape;
float4 _StepSize, _BoxMiddle, _Eye, _EyeStart, _Right, _Up, _Forward, _FarColor, _Size;
float4 wi_color(float4 c)
{
#ifndef UNITY_COLORSPACE_GAMMA
    c.rgb = float3(LinearToGammaSpaceExact(c.r), LinearToGammaSpaceExact(c.g), LinearToGammaSpaceExact(c.b));
#endif
    return c;
}
// the shader expects the numbers of a texture as they were stored
#define WI_STORED(c, g) wi_stored(c, g)
float4 wi_stored(float4 c, float srgb) { if (srgb > 0.5) c = wi_color(c); return c; }
// the place is drawn per pixel; a vertex only asks where the shader's camera is, and has no neighbours to compare with
#ifdef SHADER_STAGE_VERTEX
#define ddx(x) ((x) * 0)
#define ddy(x) ((x) * 0)
#define fwidth(x) ((x) * 0)
#define clip(x)
#endif
";
        const string Host =
@"
float4 wi_draw(float2 pixel, float2 size)
{
    iTime = (_TimeSynced > 0.5 ? 0 : _Time.y * _TimeSpeed) + _TimeOffset;
    iResolution = float3(size, 1); iTimeDelta = unity_DeltaTime.x; iFrameRate = 60; iSampleRate = 44100; iFrame = _Step > 0 ? (int)_Step - 1 : (int)(iTime * 60);
    if (_Step > 0) iTimeDelta = 1 / 60.0;
    iMouse = 0; iDate = float4(2026, 0, 1, iTime); for (int i = 0; i < 4; i++) { iChannelTime[i] = iTime; iChannelResolution[i] = 0; }CHANNELS
    gl_FragCoord = float4(pixel, 0.5, 1); wi_coord = gl_FragCoord; float4 color = float4(0, 0, 0, 1);
    mainImage(color, pixel); return color;
}
";
        const string Shared =
@"float3 wi_turn(float3 v) { return _Right.xyz * v.x + _Up.xyz * v.y + _Forward.xyz * v.z; }
float3 wi_linear(float3 c)
{
#ifndef UNITY_COLORSPACE_GAMMA
    c = float3(GammaToLinearSpaceExact(c.r), GammaToLinearSpaceExact(c.g), GammaToLinearSpaceExact(c.b));
#endif
    return c;
}
static float wi_room = 0; // where the box of a model ends, in metres
// Colour in the numbers of the author, and the distance in metres. A distance of 0 means that nothing is there.
float4 wi_view(float3 eye, float3 ray, float2 pixel, float2 size, float3 moved, float steps)
{
    wi_mode = 2; wi_rayO = _Eye.xyz + moved + wi_turn(eye) * _WorldScale; wi_rayD = wi_turn(ray) * _RayLength; wi_limit = (int)steps; wi_far = _ViewDistance * _WorldScale;
    if (_Shape > 0.5) wi_rayO += _BoxMiddle.xyz;
    if (wi_room > 0 && (wi_far <= 0 || wi_far > wi_room * _WorldScale)) wi_far = wi_room * _WorldScale;
    // a vignette or a frame would hang in front of the eyes, so every pixel is the middle one
    // a shader that looks something up in a buffer counts in the pixels of that buffer
    if (_ScreenEffects < 0.5 && _StepSize.x > 0) size = _StepSize.xy;
    if (_ScreenEffects < 0.5) pixel = floor(size * 0.5) + 0.5;
    float3 color = saturate(wi_draw(pixel, size).rgb);
    // a ray that got to the distance where the shader gives up ran into nothing: the sky
    float far = wi_t / _WorldScale; if (wi_sky || wi_end > 0 && wi_t >= wi_end * _RayLength * 0.999) far = 0;
    if (_ViewDistance > 0) { float k = wi_t > 0 ? smoothstep(0.7, 1, wi_t / wi_far) : 0; color = lerp(color, wi_color(_FarColor).rgb, k); if (k >= 1) far = 0; }
    return float4(color, max(far, 0));
}
";
        const string Walk =
@"sampler2D _Picture0, _Picture1; float4 _Picture0_TexelSize, _PictureTan; float4x4 _Picture0Turn, _Picture1Turn; float4 _Picture0Eye, _Picture1Eye; float _Picture;
struct wi_in { float4 vertex : POSITION; UNITY_VERTEX_INPUT_INSTANCE_ID };
struct wi_v2f { float4 pos : SV_POSITION; float3 local : TEXCOORD0; float4 screen : TEXCOORD1; nointerpolation float3 moved : TEXCOORD2; UNITY_VERTEX_OUTPUT_STEREO };
wi_v2f wi_vert(wi_in v)
{
    wi_v2f o; UNITY_SETUP_INSTANCE_ID(v); UNITY_INITIALIZE_OUTPUT(wi_v2f, o); UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
    o.pos = UnityObjectToClipPos(v.vertex); o.local = v.vertex.xyz; o.screen = ComputeNonStereoScreenPos(o.pos); o.moved = 0;
#ifdef WI_RIDE
    wi_mode = 1; wi_draw(_Size.xy * 0.5, _Size.xy); if (wi_gotO) o.moved = wi_seenO - _EyeStart.xyz;
#endif
    return o;
}
// A box counts in metres of the world, whatever its own size is. The world around you follows the size of its object.
static float3 wi_scale = 1;
float4 wi_clip(float3 p) { return UnityObjectToClipPos(float4(p / wi_scale, 1)); }
// The picture was drawn from where the eye was a moment ago, so look up the direction. The distance comes from one pixel: a mix of near and far is neither.
bool wi_shown(float3 ray, out float4 seen)
{
    seen = 0;
#if defined(USING_STEREO_MATRICES)
    bool right = unity_StereoEyeIndex > 0;
#else
    bool right = false;
#endif
    float3 v = mul((float3x3)(right ? _Picture1Turn : _Picture0Turn), ray); float2 at = v.xy / (v.z * _PictureTan.xy) * 0.5 + 0.5;
    if (_Picture <= 0 || _Shape > 0.5 || _VRChatMirrorMode > 0.5 || _VRChatCameraMode > 0.5 || v.z <= 0 || any(at < 0) || any(at > 1)) return false;
    float2 size = floor(_Picture0_TexelSize.zw * _Picture), p = at * size, one = _Picture0_TexelSize.xy; float4 smooth = float4(clamp(p, 0.5, size - 0.5) * one, 0, 0), exact = float4((min(floor(p), size - 1) + 0.5) * one, 0, 0);
    seen = right ? float4(tex2Dlod(_Picture1, smooth).rgb, tex2Dlod(_Picture1, exact).a) : float4(tex2Dlod(_Picture0, smooth).rgb, tex2Dlod(_Picture0, exact).a); return true;
}
float4 wi_frag(wi_v2f i, out float depth : SV_Depth) : SV_Target
{
    UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
    if (_Shape > 0.5) wi_scale = float3(length(unity_ObjectToWorld._m00_m10_m20), length(unity_ObjectToWorld._m01_m11_m21), length(unity_ObjectToWorld._m02_m12_m22));
    float3 back = i.local * wi_scale, eye = mul(unity_WorldToObject, float4(_WorldSpaceCameraPos, 1)).xyz * wi_scale, ray = normalize(back - eye); float end = length(back - eye);
    if (_Fade < 1)
    {
        // grains by direction, so that both eyes see the same ones; the shader that is not shown in a pixel costs nothing there
        float3 g = floor(ray * 160); float n = frac(sin(dot(g, float3(12.9898, 78.233, 37.719))) * 43758.5453) * 0.999; clip(_FadeFlip > 0.5 ? n - (1 - _Fade) : (n < _Fade ? 1 : -1));
    }
    float4 seen;
    [branch] if (!wi_shown(ray, seen))
    {
        // SV_POSITION counts through both eyes when they are drawn side by side, and _ScreenParams may count both as well
        float2 at = i.screen.xy / i.screen.w, size = _ScreenParams.xy;
#ifdef UNITY_SINGLE_PASS_STEREO
        if (abs(ddx(at.x)) * size.x > 1.5) size.x *= 0.5;
#endif
        // the camera of a mirror stands behind the mirror, so its rays start at the near side of what it draws
        float start = 0;
        if (_VRChatMirrorMode > 0.5)
        {
            float4 a = wi_clip(eye), b = wi_clip(eye + ray) - a;
#if UNITY_REVERSED_Z
            start = max(0, (a.w - a.z) / (b.z - b.w));
#else
            start = max(0, -(a.z + a.w) / (b.z + b.w));
#endif
        }
        if (_Shape > 0.5)
        {
            // from outside, a ray starts where it enters the box
            float3 way = abs(ray) < 1e-6 ? 1e-6 : ray, to = (-0.5 * wi_scale * sign(way) - eye) / way; start = max(start, max(to.x, max(to.y, to.z)));
            if (_Shape > 1.5) wi_room = max(end - start, 0.0001);
        }
        bool other = _VRChatMirrorMode > 0.5 || _VRChatCameraMode > 0.5;
        seen = wi_view(eye + ray * start, ray, floor(at * size) + 0.5, size, i.moved, other && _MirrorSteps > 0 ? _MirrorSteps : _MaxSteps); seen.rgb = wi_linear(seen.rgb); if (seen.a > 0) seen.a += start;
        if (_Shape > 1.5) clip(seen.a > 0 && seen.a < end * 0.9999 ? 1 : -1);
        // behind a window there is no end, but what stands behind it in the world stays hidden
        else if (_Shape > 0.5) seen.a = seen.a > 0 ? min(seen.a, end) : end;
    }
    // what the shader never looked at is at the far end of the view
    float4 at_clip = wi_clip(eye + ray * seen.a); float z = at_clip.z / at_clip.w;
#if defined(SHADER_API_GLES3) || defined(SHADER_API_GLCORE)
    z = z * 0.5 + 0.5;
#endif
#if UNITY_REVERSED_Z
    depth = seen.a > 0 ? clamp(z, 1e-7, 1) : 1e-7;
#else
    depth = seen.a > 0 ? clamp(z, 0, 0.9999999) : 0.9999999;
#endif
    return float4(seen.rgb, 1);
}
";
        // 5 x 2 pixels: the centre, right, up, left and down of the picture; the first row is where the ray starts, the second where it goes
        const string Probe =
@"float4 wi_vert(float4 vertex : POSITION, float2 uv : TEXCOORD0, out float2 at : TEXCOORD0) : SV_POSITION { at = uv; return UnityObjectToClipPos(vertex); }
float4 wi_frag(float4 pos : SV_POSITION, float2 at : TEXCOORD0) : SV_Target
{
    int i = (int)(at.x * 5); float2 side = i == 1 ? float2(1, 0) : i == 2 ? float2(0, 1) : i == 3 ? float2(-1, 0) : i == 4 ? float2(0, -1) : 0;
    wi_mode = 1; wi_draw(_Size.xy * 0.5 + side * _Size.y * 0.25, _Size.xy);
    return at.y < 0.5 ? float4(wi_seenO, wi_gotO ? 1 : 0) : float4(wi_seenD, wi_gotD ? 1 : 0);
}
";
        const string Buffer =
@"float4 wi_vert(float4 vertex : POSITION, float2 uv : TEXCOORD0, out float2 at : TEXCOORD0) : SV_POSITION { at = uv; return UnityObjectToClipPos(vertex); }
float4 wi_frag(float4 pos : SV_POSITION, float2 at : TEXCOORD0) : SV_Target { return wi_draw(floor(at * _StepSize.xy) + 0.5, _StepSize.xy); }
";
        // Only the lower left part of the picture is used, so that the resolution can change every frame without a new picture.
        const string Picture =
@"float4 _PictureTan, _PictureSize, _PictureEye; float4x4 _PictureTurn; float _Picture;
float4 wi_vert(float4 vertex : POSITION, float2 uv : TEXCOORD0, out float2 at : TEXCOORD0, out nointerpolation float3 moved : TEXCOORD1) : SV_POSITION
{
    at = uv; moved = 0;
#ifdef WI_RIDE
    wi_mode = 1; wi_draw(_Size.xy * 0.5, _Size.xy); if (wi_gotO) moved = wi_seenO - _EyeStart.xyz;
#endif
    return UnityObjectToClipPos(vertex);
}
float4 wi_frag(float4 pos : SV_POSITION, float2 at : TEXCOORD0, nointerpolation float3 moved : TEXCOORD1) : SV_Target
{
    float2 size = floor(_PictureSize.xy * _Picture), p = at * _PictureSize.xy; if (any(p > size)) discard;
    float3 ray = normalize(mul(float3((p / size * 2 - 1) * _PictureTan.xy, 1), (float3x3)_PictureTurn));
    float4 seen = wi_view(_PictureEye.xyz, ray, p, size, moved, _MaxSteps); return float4(wi_linear(seen.rgb), seen.a);
}
";
    }
}
