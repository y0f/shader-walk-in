namespace WalkIn
{
    /// <summary>
    /// Writes the Unity shader for a pasted shader: the inside of a box, drawn from the position of each eye.
    /// Position 0,0,0 of the object is where the shader's own camera stands, and its forward is where that camera looks.
    /// </summary>
    public static class UnityShader
    {
        /// <summary>probe: a shader that draws the shader's own camera ray into a small picture instead. Unity reads the camera properties from that.</summary>
        public static string Write(string name, string glsl, bool probe = false)
        {
            string code = Hlsl.Convert(CameraSwap.Prelude + CameraSwap.Run(glsl).Code);
            return "Shader \"" + name + "\"\n{\n" + Properties + "    SubShader\n    {\n" + (probe ? ProbeState : WalkState) +
                "        Pass\n        {\n            HLSLPROGRAM\n" + Start + Hlsl.Prelude + code + "\n" + Host + (probe ? Probe : Walk) + "            ENDHLSL\n        }\n    }\n}\n";
        }

        const string Properties =
@"    Properties
    {
        _WorldScale (""Shader units per metre"", Float) = 1
        _TimeSpeed (""Time speed"", Float) = 1
        _TimeOffset (""Time offset"", Float) = 0
        [HideInInspector] _Eye (""Camera position"", Vector) = (0, 0, 0, 0)
        [HideInInspector] _Right (""Camera right"", Vector) = (1, 0, 0, 0)
        [HideInInspector] _Up (""Camera up"", Vector) = (0, 1, 0, 0)
        [HideInInspector] _Forward (""Camera forward"", Vector) = (0, 0, 1, 0)
        [HideInInspector] _RayLength (""Length of a camera ray"", Float) = 1
    }
";
        const string WalkState = "        Tags { \"RenderType\"=\"Opaque\" \"Queue\"=\"Geometry\" \"DisableBatching\"=\"True\" \"IgnoreProjector\"=\"True\" }\n        Cull Front\n";
        const string ProbeState = "        Cull Off ZTest Always ZWrite Off\n";

        const string Start =
@"#pragma vertex wi_vert
#pragma fragment wi_frag
#pragma target 3.5
#include ""UnityCG.cginc""
static float3 iResolution; static float iTime, iTimeDelta, iFrameRate, iSampleRate; static int iFrame; static float4 iMouse, iDate, gl_FragCoord;
static float iChannelTime[4]; static float3 iChannelResolution[4];
float _WorldScale, _TimeSpeed, _TimeOffset, _RayLength; float4 _Eye, _Right, _Up, _Forward;
";
        const string Host =
@"
float4 wi_draw(float2 pixel, float2 size)
{
    iResolution = float3(size, 1); iTime = _Time.y * _TimeSpeed + _TimeOffset; iTimeDelta = unity_DeltaTime.x; iFrameRate = 60; iSampleRate = 44100; iFrame = (int)(iTime * 60);
    iMouse = 0; iDate = float4(2026, 0, 1, iTime); for (int i = 0; i < 4; i++) { iChannelTime[i] = iTime; iChannelResolution[i] = 0; }
    gl_FragCoord = float4(pixel, 0.5, 1); wi_coord = gl_FragCoord; float4 color = float4(0, 0, 0, 1);
    mainImage(color, pixel); return color;
}
";
        const string Walk =
@"struct wi_in { float4 vertex : POSITION; UNITY_VERTEX_INPUT_INSTANCE_ID };
struct wi_v2f { float4 pos : SV_POSITION; float3 local : TEXCOORD0; float4 screen : TEXCOORD1; UNITY_VERTEX_OUTPUT_STEREO };
wi_v2f wi_vert(wi_in v)
{
    wi_v2f o; UNITY_SETUP_INSTANCE_ID(v); UNITY_INITIALIZE_OUTPUT(wi_v2f, o); UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
    o.pos = UnityObjectToClipPos(v.vertex); o.local = v.vertex.xyz; o.screen = ComputeNonStereoScreenPos(o.pos); return o;
}
float3 wi_turn(float3 v) { return _Right.xyz * v.x + _Up.xyz * v.y + _Forward.xyz * v.z; }
float4 wi_frag(wi_v2f i, out float depth : SV_Depth) : SV_Target
{
    UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
    float3 eye = mul(unity_WorldToObject, float4(_WorldSpaceCameraPos, 1)).xyz, ray = normalize(i.local - eye);
    wi_mode = 2; wi_rayO = _Eye.xyz + wi_turn(eye) * _WorldScale; wi_rayD = wi_turn(ray) * _RayLength;
    // SV_POSITION counts through both eyes when they are drawn side by side, and _ScreenParams may count both as well
    float2 at = i.screen.xy / i.screen.w, size = _ScreenParams.xy;
#ifdef UNITY_SINGLE_PASS_STEREO
    if (abs(ddx(at.x)) * size.x > 1.5) size.x *= 0.5;
#endif
    float3 color = saturate(wi_draw(floor(at * size) + 0.5, size).rgb);
    // what the shader never looked at is at the far end of the view
    float4 clip = UnityObjectToClipPos(float4(eye + ray * (wi_t / _WorldScale), 1)); float z = clip.z / clip.w;
#if defined(SHADER_API_GLES3) || defined(SHADER_API_GLCORE)
    z = z * 0.5 + 0.5;
#endif
#if UNITY_REVERSED_Z
    depth = wi_t > 0 ? clamp(z, 1e-7, 1) : 1e-7;
#else
    depth = wi_t > 0 ? clamp(z, 0, 0.9999999) : 0.9999999;
#endif
#ifndef UNITY_COLORSPACE_GAMMA
    color = float3(GammaToLinearSpaceExact(color.r), GammaToLinearSpaceExact(color.g), GammaToLinearSpaceExact(color.b));
#endif
    return float4(color, 1);
}
";
        // 5 x 2 pixels: the centre, right, up, left and down of the picture; the first row is where the ray starts, the second where it goes
        const string Probe =
@"float4 _Size;
float4 wi_vert(float4 vertex : POSITION, float2 uv : TEXCOORD0, out float2 at : TEXCOORD0) : SV_POSITION { at = uv; return UnityObjectToClipPos(vertex); }
float4 wi_frag(float4 pos : SV_POSITION, float2 at : TEXCOORD0) : SV_Target
{
    int i = (int)(at.x * 5); float2 side = i == 1 ? float2(1, 0) : i == 2 ? float2(0, 1) : i == 3 ? float2(-1, 0) : i == 4 ? float2(0, -1) : 0;
    wi_mode = 1; wi_draw(_Size.xy * 0.5 + side * _Size.y * 0.25, _Size.xy);
    return at.y < 0.5 ? float4(wi_seenO, wi_gotO ? 1 : 0) : float4(wi_seenD, wi_gotD ? 1 : 0);
}
";
    }
}
