using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using static WalkIn.Hlsl;
using static WalkIn.Types;

namespace WalkIn
{
    /// <summary>
    /// Converts GLSL ES 3.00 to HLSL for ps_5_0.
    ///
    /// A GLSL matrix is column-major and HLSL fills matrices by row. Every GLSL column is stored as an HLSL row, so mat2x3 becomes float2x3, m[i] and the constructors
    /// mean the same in both, and only the arguments of mul() are swapped.
    ///
    /// HLSL evaluates both sides of ?:, and of the logical operators. Therefore every expression becomes text without side effects: assignments, ++ and calls that change
    /// something are written out as statements before it, in the order GLSL runs them.
    /// </summary>
    public static class Hlsl
    {
        public static string Convert(string glsl) => Convert(glsl, null);
        /// <summary>start: HLSL for the first value of a global variable, by its name. This is how a setting gets its value.</summary>
        public static string Convert(string glsl, IDictionary<string, string> start) => new Converter(Parser.Parse(glsl), start).Run();

        // ---- what a converted shader needs in front of it ----
        const string PerSize = "#define WI_EACH(F) F(float,bool,uint) F(float2,bool2,uint2) F(float3,bool3,uint3) F(float4,bool4,uint4)\n";
        const string PerFloat =
            "#define WI_F(T,B,U) T wi_mod(T x,T y){return x-y*floor(x/y);} \\\n" +
            " T wi_atan(T y,T x){return atan2(y,(x==0.0f&&y==0.0f)?(T)1.0f:x);} \\\n" +
            " T wi_tanh(T x){return tanh(clamp(x,-80.0f,80.0f));} \\\n" +
            " T wi_asinh(T x){return sign(x)*log(abs(x)+sqrt(x*x+1.0f));} \\\n" +
            " T wi_acosh(T x){return log(x+sqrt(x*x-1.0f));} \\\n" +
            " T wi_atanh(T x){return 0.5f*log((1.0f+x)/(1.0f-x));} \\\n" +
            " T wi_dFdy(T x){return ddy(gl_FragCoord.y)<0.0f?-ddy(x):ddy(x);} \\\n" +
            " B wi_isnan(T x){return (asuint(x)&0x7fffffffu)>0x7f800000u;} \\\n" +
            " B wi_isinf(T x){return (asuint(x)&0x7fffffffu)==0x7f800000u;}\n" +
            "WI_EACH(WI_F)\n#undef WI_F\n#undef WI_EACH\n";
        // read and write a part of a vector or a column of a matrix, for an index that is not a constant
        const string Parts =
            "#define WI_V(T) T wi_at(T##2 v,int i){return i==0?v.x:v.y;} \\\n" +
            " T wi_at(T##3 v,int i){return i==0?v.x:i==1?v.y:v.z;} \\\n" +
            " T wi_at(T##4 v,int i){return i==0?v.x:i==1?v.y:i==2?v.z:v.w;} \\\n" +
            " T##2 wi_with(T##2 v,int i,T x){return int2(0,1)==i?(T##2)x:v;} \\\n" +
            " T##3 wi_with(T##3 v,int i,T x){return int3(0,1,2)==i?(T##3)x:v;} \\\n" +
            " T##4 wi_with(T##4 v,int i,T x){return int4(0,1,2,3)==i?(T##4)x:v;}\n" +
            "WI_V(float) WI_V(int) WI_V(uint) WI_V(bool)\n#undef WI_V\n" +
            "#define WI_M(R) float##R wi_column(float2x##R m,int i){return i==0?m[0]:m[1];} \\\n" +
            " float##R wi_column(float3x##R m,int i){return i==0?m[0]:i==1?m[1]:m[2];} \\\n" +
            " float##R wi_column(float4x##R m,int i){return i==0?m[0]:i==1?m[1]:i==2?m[2]:m[3];} \\\n" +
            " float2x##R wi_with(float2x##R m,int i,float##R x){return float2x##R(i==0?x:m[0],i==1?x:m[1]);} \\\n" +
            " float3x##R wi_with(float3x##R m,int i,float##R x){return float3x##R(i==0?x:m[0],i==1?x:m[1],i==2?x:m[2]);} \\\n" +
            " float4x##R wi_with(float4x##R m,int i,float##R x){return float4x##R(i==0?x:m[0],i==1?x:m[1],i==2?x:m[2],i==3?x:m[3]);} \\\n" +
            " float2x##R wi_outer(float##R c,float2 r){return float2x##R(c*r.x,c*r.y);} \\\n" +
            " float3x##R wi_outer(float##R c,float3 r){return float3x##R(c*r.x,c*r.y,c*r.z);} \\\n" +
            " float4x##R wi_outer(float##R c,float4 r){return float4x##R(c*r.x,c*r.y,c*r.z,c*r.w);}\n" +
            "WI_M(2) WI_M(3) WI_M(4)\n#undef WI_M\n";
        const string Inverse =
            "float2x2 wi_inverse(float2x2 m){return float2x2(m[1][1],-m[0][1],-m[1][0],m[0][0])/(m[0][0]*m[1][1]-m[0][1]*m[1][0]);}\n" +
            "float3x3 wi_inverse(float3x3 m){float3 a=cross(m[1],m[2]),b=cross(m[2],m[0]),c=cross(m[0],m[1]);return transpose(float3x3(a,b,c))/dot(m[0],a);}\n" +
            "float4x4 wi_inverse(float4x4 m){\n" +
            " float2 a=m[0].xy,b=m[0].zw,c=m[1].xy,d=m[1].zw,e=m[2].xy,f=m[2].zw,g=m[3].xy,h=m[3].zw;\n" +
            " float s0=a.x*c.y-c.x*a.y,s1=a.x*d.x-c.x*b.x,s2=a.x*d.y-c.x*b.y,s3=a.y*d.x-c.y*b.x,s4=a.y*d.y-c.y*b.y,s5=b.x*d.y-d.x*b.y;\n" +
            " float t5=f.x*h.y-h.x*f.y,t4=e.y*h.y-g.y*f.y,t3=e.y*h.x-g.y*f.x,t2=e.x*h.y-g.x*f.y,t1=e.x*h.x-g.x*f.x,t0=e.x*g.y-g.x*e.y;\n" +
            " return float4x4(c.y*t5-d.x*t4+d.y*t3,-a.y*t5+b.x*t4-b.y*t3,g.y*s5-h.x*s4+h.y*s3,-e.y*s5+f.x*s4-f.y*s3,\n" +
            "  -c.x*t5+d.x*t2-d.y*t1,a.x*t5-b.x*t2+b.y*t1,-g.x*s5+h.x*s2-h.y*s1,e.x*s5-f.x*s2+f.y*s1,\n" +
            "  c.x*t4-c.y*t2+d.y*t0,-a.x*t4+a.y*t2-b.y*t0,g.x*s4-g.y*s2+h.y*s0,-e.x*s4+e.y*s2-f.y*s0,\n" +
            "  -c.x*t3+c.y*t1-d.x*t0,a.x*t3-a.y*t1+b.x*t0,-g.x*s3+g.y*s1-h.x*s0,e.x*s3-e.y*s1+f.x*s0)/(s0*t5-s1*t4+s2*t3+s3*t2-s4*t1+s5*t0);}\n";
        const string Pack =
            "uint wi_packHalf2x16(float2 v){uint2 h=f32tof16(v);return h.x|(h.y<<16);}\n" +
            "float2 wi_unpackHalf2x16(uint p){return f16tof32(uint2(p&0xffffu,p>>16));}\n" +
            "uint wi_packUnorm2x16(float2 v){uint2 h=(uint2)round(saturate(v)*65535.0f);return h.x|(h.y<<16);}\n" +
            "float2 wi_unpackUnorm2x16(uint p){return float2(p&0xffffu,p>>16)/65535.0f;}\n" +
            "uint wi_packSnorm2x16(float2 v){int2 h=(int2)round(clamp(v,-1.0f,1.0f)*32767.0f);return ((uint)h.x&0xffffu)|((uint)h.y<<16);}\n" +
            "float2 wi_unpackSnorm2x16(uint p){return clamp(float2((int)(p<<16)>>16,(int)p>>16)/32767.0f,-1.0f,1.0f);}\n";
        // A texture goes through a function together with its sampler and whether its colours were stored for the eye, which the shader expects to see unchanged.
        // The slope is given along, because a plain Sample is not allowed inside a branch. Inside a loop there is no slope, so the full resolution is used.
        const string Textures =
            "#ifndef WI_STORED\n#define WI_STORED(c,g) (c)\n#endif\n" +
            "#define WI_T(X,V) float4 wi_texture(X t,SamplerState s,float g,V p){return WI_STORED(t.SampleGrad(s,p,ddx(p),ddy(p)),g);} \\\n" +
            " float4 wi_texture(X t,SamplerState s,float g,V p,float b){return WI_STORED(t.SampleGrad(s,p,ddx(p)*exp2(b),ddy(p)*exp2(b)),g);} \\\n" +
            " float4 wi_textureInLoop(X t,SamplerState s,float g,V p){return WI_STORED(t.SampleLevel(s,p,0.0f),g);} \\\n" +
            " float4 wi_textureInLoop(X t,SamplerState s,float g,V p,float b){return WI_STORED(t.SampleLevel(s,p,max(b,0.0f)),g);} \\\n" +
            " float4 wi_textureLod(X t,SamplerState s,float g,V p,float l){return WI_STORED(t.SampleLevel(s,p,l),g);} \\\n" +
            " float4 wi_textureGrad(X t,SamplerState s,float g,V p,V x,V y){return WI_STORED(t.SampleGrad(s,p,x,y),g);}\n" +
            "WI_T(Texture2D,float2) WI_T(Texture3D,float3) WI_T(TextureCube,float3)\n#undef WI_T\n" +
            "float4 wi_texelFetch(Texture2D t,SamplerState s,float g,int2 p,int l){return WI_STORED(t.Load(int3(p,l)),g);}\n" +
            "float4 wi_texelFetch(Texture3D t,SamplerState s,float g,int3 p,int l){return WI_STORED(t.Load(int4(p,l)),g);}\n" +
            "int2 wi_textureSize(Texture2D t,SamplerState s,float g,int l){uint w,h,n;t.GetDimensions((uint)l,w,h,n);return int2(w,h);}\n" +
            "int2 wi_textureSize(TextureCube t,SamplerState s,float g,int l){uint w,h,n;t.GetDimensions((uint)l,w,h,n);return int2(w,h);}\n" +
            "int3 wi_textureSize(Texture3D t,SamplerState s,float g,int l){uint w,h,d,n;t.GetDimensions((uint)l,w,h,d,n);return int3(w,h,d);}\n";
        public const string Prelude = PerSize + PerFloat + Parts + Inverse + Pack + Textures;

        /// <summary>What a channel of converted code holds: "2D", "3D", "Cube", or null when the shader does not use it.</summary>
        public static string Channel(string converted, int i)
        {
            var m = Regex.Match(converted, "^Texture(2D|3D|Cube) iChannel" + i + ";", RegexOptions.Multiline);
            return m.Success ? m.Groups[1].Value : null;
        }

        // ---- names ----
        static readonly HashSet<string> Taken = new HashSet<string>((
            // HLSL
            "appendstructuredbuffer asm asm_fragment auto blendstate bool break buffer byteaddressbuffer case cast catch cbuffer centroid char class column_major compile compile_fragment " +
            "compileshader computeshader const const_cast constantbuffer consumestructuredbuffer continue default delete depthstencilstate depthstencilview discard do domainshader double dword dynamic_cast else enum explicit export extern " +
            "false float for friend geometryshader globallycoherent goto groupshared half hullshader if in inline inout inputpatch int interface line lineadj linear linestream long matrix mutable namespace " +
            "new nointerpolation noperspective operator out outputpatch packoffset pass pixelfragment pixelshader point pointstream precise private protected public rasterizerorderedbuffer rasterizerstate register reinterpret_cast " +
            "rendertargetview return row_major rwbuffer rwbyteaddressbuffer rwstructuredbuffer rwtexture1d rwtexture1darray rwtexture2d rwtexture2darray rwtexture3d sample sampler sampler1d sampler2d sampler3d samplercube " +
            "samplerstate samplercomparisonstate shared short signed sizeof snorm stateblock stateblock_state static static_cast string struct structuredbuffer switch tbuffer technique technique10 technique11 template texture texture1d " +
            "texture1darray texture2d texture2darray texture2dms texture2dmsarray texture3d texturecube texturecubearray this throw triangle triangleadj trianglestream true try typedef typename uint uniform union unorm unsigned using vector " +
            "vertexfragment vertexshader virtual void volatile while null " +
            "abort abs acos all allmemorybarrier allmemorybarrierwithgroupsync any asdouble asfloat asin asint asuint atan atan2 ceil checkaccessfullymapped clamp clip cos cosh countbits cross d3dcolortoubyte4 ddx ddx_coarse ddx_fine ddy " +
            "ddy_coarse ddy_fine degrees determinant devicememorybarrier devicememorybarrierwithgroupsync distance dot dst errorf evaluateattributecentroid evaluateattributeatsample evaluateattributesnapped exp exp2 f16tof32 f32tof16 " +
            "faceforward firstbithigh firstbitlow floor fma fmod frac frexp fwidth getrendertargetsamplecount getrendertargetsampleposition groupmemorybarrier groupmemorybarrierwithgroupsync interlockedadd interlockedand " +
            "interlockedcompareexchange interlockedcomparestore interlockedexchange interlockedmax interlockedmin interlockedor interlockedxor isfinite isinf isnan ldexp length lerp lit log log10 log2 mad max min modf msad4 mul noise " +
            "normalize pow printf process2dquadtessfactorsavg radians rcp reflect refract reversebits round rsqrt saturate sign sin sincos sinh smoothstep sqrt step tan tanh transpose trunc " +
            "tex1d tex1dbias tex1dgrad tex1dlod tex1dproj tex2d tex2dbias tex2dgrad tex2dlod tex2dproj tex3d tex3dbias tex3dgrad tex3dlod tex3dproj texcube texcubebias texcubegrad texcubelod texcubeproj " +
            "tex2darray tex2darraylod texrect texrectbias texrectlod texrectproj " +
            // Unity, as far as Patterns does not cover it. Lower case like the rest: a needless rename does no harm.
            "main frag vert v2f appdata appdata_base appdata_full appdata_img appdata_tan v2f_img v2f_vertex_lit vert_img fixed fxgroup fogc vface vpos wpos directional spot point_cookie directional_cookie emissive_rgbm_scale scaled_normal tangent_space_rotation " +
            "dirlightmap_off dynamiclightmap_off lightmap_off lightmap_rgbm_scale fog_linear fog_exp fog_exp2 instancing_on glstate_lightmodel_ambient glstate_matrix_projection glstate_matrix_transpose_modelview0 " +
            "computegrabscreenpos computenonstereoscreenpos computescreenpos gammatolinearspace gammatolinearspaceexact isgammaspace linear01depth lineareyedepth linearrgbtoluminance lineartogammaspace lineartogammaspaceexact " +
            "luminance multiplyuv odsoffset objspacelightdir objspaceviewdir packheightmap parallaxoffset parallaxoffset1step shevallinearl0l1 shevallinearl2 shevallinearl0l1_sampleprobevolume shade4pointlights shadesh12order shadesh3order shadesh9 " +
            "shadevertexlights shadevertexlightsfull shadeshperpixel shadeshpervertex transformviewtoprojection unpackheightmap vertexlight worldspacelightdir worldspaceviewdir samplecubereflection transformstereoscreenspacetex " +
            "blendnormals boxprojectedcubemapdirection calculatesurfacegradient calculatesurfacenormal createtangenttoworldpervertex diffuseandspecularfrommetallic dirlightmapdiffuse disneydiffuse " +
            "energyconservationbetweendiffuseandspecular fresnellerp fresnellerpfast fresnelterm ggxterm getlocalframe hammersley2d hash initrandom integratedfg integrateld lerponeto lerpwhiteto ndfblinnphongnormalizedterm " +
            "oneminusreflectivityfrommetallic perceptualroughnesstoroughness perceptualroughnesstospecpower perturbnormal pow4 pow5 premultiplyalpha radicalinverse_vdc resetunitygi resetunitylight reversebits32 " +
            "roughnesstoperceptualroughness samplecubedistance smithbeckmannvisibilityterm smithjointggxvisibilityterm smithvisibilityterm smoothnesstoperceptualroughness smoothnesstoroughness specularstrength " +
            "mipmapleveltoperceptualroughness blinnterm brdf_unity_indirect call_merge cooktorrancevisibilityterm dotclamped implicitvisibilityterm kelemenvisibilityterm lambertterm lazarovfresnelterm " +
            "modifiedkelemenvisibilityterm rdfblinnphongnormalizedterm roughnesstospecpower seblagardefresnelterm smithggxvisibilityterm subtractmainlightwithrealtimeattenuationfromlightmap " +
            "api_has_guaranteed_r16_support autolight_included dxc_sampler_compatibility handle_shadows_blending_in_gi read_shadow_coords stereo_instancing_on perceptualroughnesstomipmaplevel surfaceoutput surfaceoutputstandard surfaceoutputstandardspecular").Split(' '));
        static readonly Regex Patterns = new Regex("^(_[A-Z]\\w*|(bool|int|uint|dword|float|double|half|fixed|min16float|min10float|min16int|min12int|min16uint)([1-4](x[1-4])?)?|(?i:unity|SV_|SHADER_|SHADOW|SAMPLE_|SAMPLER_|TRANSFER_|TRANSFORM_|" +
            "CBUFFER_|GLOBAL_CBUFFER|COMPUTE_|DECODE_|DECL|DEFAULT_|LIGHTMAP_|LIGHTING_|LIGHT_|USING_|HLSL|V2F_|FOG_|BRDF\\d|Decode(Depth|Dir|Float|HDR|Light|Real|View)|Encode(Depth|Float|View)|ImportanceSample|Integrate|Lighting(Bli|Lam|Sta)|LPPV_|(EDITORVIZ|PBR_VALIDATION|INCLUDE_UNITY|MERGE_UNITY|HDR_LIGHT)_|(albedo|conductor|dieletric|gems)(Min|Max)|UnpackN|UnpackScale|" +
            "Texture(1|2|3|Cube)|sampler(1|2|3|Cube|Rect)|COLOR\\d?$)\\w*)$", RegexOptions.CultureInvariant);
        static readonly HashSet<string> Helpers = new HashSet<string>(Regex.Matches(Prelude, "\\bwi_\\w+").Cast<Match>().Select(m => m.Value));

        static string Safe(string name) => Taken.Contains(name.ToLowerInvariant()) || Patterns.IsMatch(name) || Helpers.Contains(name) ? name + "_" : name;
        internal static string Pick(string name, params HashSet<string>[] used)
        {
            name = Safe(name);
            string s = name;
            for (int i = 2; used.Any(u => u.Contains(s)); i++)
                s = name + "_" + i;
            used[0].Add(s);
            return s;
        }
    }

    sealed class Converter
    {
        readonly Dictionary<Sym, string> names = new Dictionary<Sym, string>(); readonly Dictionary<Func, string> funcs = new Dictionary<Func, string>(); readonly Dictionary<string, string> structs = new Dictionary<string, string>(); readonly Dictionary<string, Dictionary<string, string>> fields = new Dictionary<string, Dictionary<string, string>>();
        readonly HashSet<string> shared = new HashSet<string>(("iResolution iTime iTimeDelta iFrameRate iSampleRate iFrame iMouse iDate iChannelTime iChannelResolution gl_FragCoord mainImage").Split(' ')); HashSet<string> local = new HashSet<string>();
        int temps;

        // ---- what a function touches ----
        sealed class Info
        {
            public readonly HashSet<Sym> Reads = new HashSet<Sym>(), Writes = new HashSet<Sym>(); public bool Slow, Stops;
            public void Add(Info i)
            {
                Reads.UnionWith(i.Reads);
                Writes.UnionWith(i.Writes);
                Slow |= i.Slow;
                Stops |= i.Stops;
            }
        }
        readonly Dictionary<Func, Info> infos = new Dictionary<Func, Info>();

        Info About(Func f)
        {
            Info i;
            if (infos.TryGetValue(f, out i))
            {
                if (i == null)
                    throw new ShaderException(prog.Tokens[f.From].Line, "'" + f.Name + "' calls itself");
                return i;
            }
            infos[f] = null;
            var all = About(f.Body);
            i = new Info { Slow = all.Slow, Stops = all.Stops };
            i.Reads.UnionWith(all.Reads.Where(s => s.Global));
            i.Writes.UnionWith(all.Writes.Where(s => s.Global));
            infos[f] = i;
            order.Add(f);
            return i;
        }

        readonly Dictionary<Node, Info> about = new Dictionary<Node, Info>();
        Info About(Node n)
        {
            Info i;
            if (about.TryGetValue(n, out i))
                return i;
            i = new Info();
            foreach (var k in n.Kids)
                i.Add(About(k));
            if (n.Kind == K.Id)
                i.Reads.Add(n.Sym);
            if (n.Kind == K.Assign || Steps(n))
                i.Writes.Add(Base(n[0]));
            if (n.IsLoop)
                i.Slow = true;
            if (n.Kind == K.Jump && n.Text == "discard")
                i.Stops = true;
            if (n.Kind == K.Call && n.Text == "modf" && n.Target == null && n.Kids.Count == 2)
                i.Writes.Add(Base(n[1]));
            if (n.Kind == K.Call && n.Target != null)
            {
                i.Add(About(Body(n)));
                for (int k = 0; k < n.Kids.Count; k++)
                    if (n.Target.Params[k].Out)
                        i.Writes.Add(Base(n[k]));
            }
            about[n] = i;
            return i;
        }
        static bool Steps(Node n) => n.Kind == K.Postfix || n.Kind == K.Unary && (n.Text == "++" || n.Text == "--");
        Func Body(Node call) => call.Target.Body != null ? call.Target : throw Bad(call, "function '" + call.Text + "' is declared but never written");
        static Node Bare(Node e)
        {
            while (e.Kind == K.Comma && e.Text == "()")
                e = e[0];
            return e;
        }
        /// <summary>The parts of something like v.a[i].x, from the variable to the whole. When the first is no variable, it cannot be assigned to.</summary>
        static List<Node> Chain(Node e)
        {
            var chain = new List<Node> { Bare(e) };
            while (chain[0].Kind == K.Member && chain[0].Text != "length()" || chain[0].Kind == K.Index)
                chain.Insert(0, Bare(chain[0][0]));
            return chain;
        }
        Sym Base(Node e)
        {
            var n = Chain(e)[0];
            return n.Kind == K.Id ? n.Sym : throw Bad(e, "this cannot be assigned to");
        }
        /// <summary>Must only run when it is needed: it changes something, or it is too much work to do for nothing.</summary>
        bool Lazy(Node e)
        {
            var i = About(e);
            return i.Writes.Count > 0 || i.Slow || i.Stops;
        }

        // ---- types ----
        double? Value(Node n) => prog.Constants.Value(n);
        bool Composite(string t) => IsArray(t) || prog.Structs.ContainsKey(t);

        string Name(string type, Node at)
        {
            if (IsArray(type))
                type = type.Substring(0, type.IndexOf('['));
            string s;
            if (structs.TryGetValue(type, out s))
                return s;
            if (type.StartsWith("sampler"))
                throw Bad(at, "a " + type + " is not supported here");
            return type == "void" || Plain(type) ? type : Mat(type) ? "float" + Columns(type) + "x" + Rows(type) : Vec(type) ? Scalar(type) + Rows(type) : throw Bad(at, "unknown type '" + type + "'");
        }
        string Declare(string type, string name, Node at)
        {
            if (type.Contains("[]"))
                throw Bad(at, "the size of this array is not a constant, or one that cannot be worked out here");
            if (type == "void")
                throw Bad(at, "nothing can be of type void");
            return Name(type, at) + " " + name + (IsArray(type) ? type.Substring(type.IndexOf('[')) : "");
        }
        string Zero(string type, Node at) => "(" + Declare(type, "", at).Replace(" ", "") + ")0";
        // HLSL returns an array only through a type with a name
        string Returned(string type, Node at)
        {
            if (!IsArray(type))
                return Name(type, at);
            string s;
            if (!arrays.TryGetValue(type, out s))
            {
                arrays[type] = s = Pick("wi_array" + arrays.Count, shared);
                helpers.Add("typedef " + Declare(type, s, at) + ";");
            }
            return s;
        }
        readonly Dictionary<string, string> arrays = new Dictionary<string, string>();

        /// <summary>The channels that the shader uses, by name.</summary>
        readonly Dictionary<string, Sym> channels = new Dictionary<string, Sym>();
        static bool Sampler(string type) => type == "sampler2D" || type == "sampler3D" || type == "samplerCube";
        int Line(Node n) => prog.Tokens[n.From].Line;
        ShaderException Bad(Node n, string what) => new ShaderException(Line(n), what);
        void Want(Node n, string type)
        {
            if (n.Type != type)
                throw Bad(n, "this should be " + type + " but it is " + (n.Type ?? "unknown"));
        }

        // ---- the whole program ----
        readonly Program prog; readonly List<Func> order = new List<Func>(); readonly List<string> helpers = new List<string>(); List<string> lines = new List<string>(); bool blocks; int depth;
        readonly IDictionary<string, string> start;
        public Converter(Program p, IDictionary<string, string> start)
        {
            prog = p;
            this.start = start ?? new Dictionary<string, string>();
        }

        public string Run()
        {
            var main = prog.Main;
            foreach (var s in prog.Structs)
            {
                structs[s.Key] = Pick(s.Value.Name, shared);
                var used = new HashSet<string>();
                fields[s.Key] = s.Value.Fields.ToDictionary(f => f.Key, f => Pick(f.Key, used));
            }
            foreach (var g in prog.GlobalDecls)
                About(g);
            About(main);
            calls = order.SelectMany(f => f.Body.All()).Where(n => n.Kind == K.Call && n.Target != null).ToLookup(n => n.Target);
            foreach (var f in order)
                funcs[f] = f == main ? "mainImage" : Pick(f.Name, shared);
            foreach (var g in prog.Globals)
                names[g] = Pick(g.Name, shared);

            foreach (var s in prog.Structs)
            {
                var where = new Node { From = s.Value.From };
                helpers.Add("struct " + structs[s.Key] + " { " + string.Join(" ", s.Value.Fields.Select(f => Declare(f.Value, fields[s.Key][f.Key], where) + ";")) + " };");
            }
            // only what mainImage reaches: a leftover function may use things that do not exist here
            var parts = prog.GlobalDecls.Select(d => new { d.From, Write = (Action)(() => { foreach (var v in d.Kids) Global(v); }) })
                .Concat(order.Select(f => new { f.From, Write = (Action)(() => Function(f)) })).OrderBy(x => x.From).ToList();
            foreach (var p in parts)
                p.Write();
            var textures = channels.Values.OrderBy(s => s.Name).Select(s => "Texture" + s.Type.Substring(7) + " " + s.Name + ";\nSamplerState sampler" + s.Name + ";\nfloat wi_stored" + s.Name + ";");
            var early = order.Where(f => prog.Funcs.Any(q => q.Body == null && q.Name == f.Name)).Select(f => Head(f) + ";").ToList();
            return string.Join("\n", textures.Concat(helpers).Concat(early).Concat(lines)) + "\n";
        }

        void Global(Node v)
        {
            string name = names[v.Sym], left = (v.Sym.Const ? "static const " : "static ") + Declare(v.Type, name, v), init = Zero(v.Type, v);
            string given;
            if (start.TryGetValue(v.Text, out given))
            {
                Write("static " + Declare(v.Type, name, v) + " = " + given + ";");
                return;
            }
            if (v.Kids.Count > 0)
            {
                Want(v[0], v.Type);
                local = new HashSet<string>();
                depth = 1;
                var pre = Capture(() => init = Braces(v[0]), out _);
                depth = 0;
                if (pre.Count > 0)
                {
                    string made = Pick("wi_init_" + v.Text, shared);
                    Write(Returned(v.Type, v) + " " + made + "()");
                    Write("{");
                    lines.AddRange(pre);
                    if (init[0] == '{')
                    {
                        Write("    " + Declare(v.Type, "wi_made", v) + " = " + init + ";");
                        init = "wi_made";
                    }
                    Write("    return " + init + ";");
                    Write("}");
                    init = made + "()";
                }
            }
            Write(left + " = " + init + ";");
        }

        string Head(Func f)
        {
            local = new HashSet<string>();
            var at = new Node { From = f.From };
            return Returned(f.Type, at) + " " + funcs[f] + "(" + string.Join(", ", f.Params.Select(p =>
            {
                string s;
                if (!names.TryGetValue(p, out s))
                    names[p] = s = Pick(p.Name == "" ? "wi_unused" : p.Name, local, shared);
                else
                    local.Add(s);
                return Sampler(p.Type) ? "Texture" + p.Type.Substring(7) + " " + s + ", SamplerState sampler" + s + ", float wi_stored" + s : (p.Out ? p.Dir + " " : "") + Declare(p.Type, s, at);
            })) + ")";
        }

        void Function(Func f)
        {
            current = f;
            Write(Head(f));
            Write("{");
            depth++;
            foreach (var p in f.Params.Where(p => p.Dir == "out"))
                Write(names[p] + " = " + Zero(p.Type, f.Body) + ";");
            done = result = null;
            var body = Capture(() => Sequence(f.Body.Kids), out _);
            if (done != null)
                Write("bool " + done + " = false;");
            if (result != null)
                Write(Declare(f.Type, result, f.Body) + " = " + Zero(f.Type, f.Body) + ";");
            lines.AddRange(body);
            if (f.Type != "void" && (f.Body.Kids.Count == 0 || f.Body.Kids.Last().Kind != K.Return))
                if (IsArray(f.Type))
                {
                    string t = Temp(f.Type, Zero(f.Type, f.Body), f.Body);
                    Write("return " + t + ";");
                }
                else
                    Write("return " + Zero(f.Type, f.Body) + ";");
            depth--;
            Write("}");
        }
        Func current;

        // ---- writing ----
        void Write(string s) => lines.Add(new string(' ', depth * 4) + s);
        void Open(string s)
        {
            blocks = true;
            Write(s);
            depth++;
        }
        void Close()
        {
            depth--;
            Write("}");
        }
        List<string> Capture(Action a, out bool complex)
        {
            var old = lines;
            bool was = blocks;
            lines = new List<string>();
            blocks = false;
            a();
            var mine = lines;
            complex = blocks;
            lines = old;
            blocks = was;
            return mine;
        }
        string Fresh()
        {
            string s;
            do
                s = "wi_" + ++temps;
            while (shared.Contains(s) || !local.Add(s));
            return s;
        }
        string Temp(string type, string value, Node at)
        {
            string s = Fresh();
            blocks = true;
            Write(Declare(type, s, at) + (value == null ? "" : " = " + value) + ";");
            return s;
        }

        // ---- statements ----
        string skip; // the flag that a "break" sets when it belongs to a switch
        int loops; string done, result; bool leaving; // how many loops are around the current statement, and what stands for "return" where it does not work
        readonly HashSet<Sym> hoisted = new HashSet<Sym>();

        void Statement(Node n)
        {
            switch (n.Kind)
            {
                case K.Block:
                    Open("{");
                    Sequence(n.Kids);
                    Close();
                    break;
                case K.Decl:
                    foreach (var v in n.Kids)
                        Local(v);
                    break;
                case K.Expr:
                    Effect(n[0]);
                    break;
                case K.If:
                    Want(n[0], "bool");
                    Open(If(n[0]) + E(n[0]) + ") {");
                    Within(n[1]);
                    Close();
                    if (n.Kids.Count > 2)
                    {
                        Open("else {");
                        Within(n[2]);
                        Close();
                    }
                    break;
                case K.For:
                case K.While:
                case K.Do:
                    Loop(n);
                    break;
                case K.Switch:
                    Switch(n);
                    break;
                case K.Return:
                    if (n.Kids.Count == 0)
                    {
                        if (current.Type != "void")
                            throw Bad(n, "a value of type " + current.Type + " must be returned");
                        Leave(null);
                        break;
                    }
                    Want(n[0], current.Type);
                    Leave(E(n[0], !Deep));
                    break;
                case K.Jump:
                    Write(n.Text == "break" && skip != null ? skip + " = true;" : n.Text + ";");
                    break;
            }
        }
        // "float a = 1.; for (...) if (!c) a = 0.;" where c is the same in every round: when c is used again later, FXC can take a for c.
        // A real branch keeps it from combining the two, and so does unrolling. In a short loop a branch would keep FXC from unrolling.
        string If(Node condition) => Steady(condition) ? "[branch] if (" : "if (";
        bool Steady(Node condition) => Loops(condition).Any(l => !Short(l) && Steady(condition, l));
        // Not for a condition without variables: FXC drops that "if" and gives its [branch] to the one inside, which is an error when that has its own.
        bool Steady(Node condition, Node loop)
        {
            var c = Bare(condition);
            if (c.Kind == K.Unary && c.Text == "!" || c.Text == "&&" || c.Text == "||")
                return c.Kids.Any(k => Steady(k, loop));
            return About(c).Reads.Any(s => !s.Const) && Fixed(c, loop, new HashSet<Sym>());
        }
        /// <summary>Has the same value in every round of a loop, which can also be around a call of the function it is in.</summary>
        bool Fixed(Node e, Node loop, HashSet<Sym> seen) => About(e).Reads.All(s =>
        {
            if (!seen.Add(s))
                return true;
            if (About(loop).Writes.Contains(s))
                return false;
            if (s.Owner == null || s.Owner.From < loop.From && s.Owner.To > loop.To && (s.Decl == null || s.Decl.From < loop.From || s.Decl.From > loop.To))
                return true;
            if (s.Param >= 0)
                return !About(s.Owner.Body).Writes.Contains(s) && calls[s.Owner].Any(c => Loops(c).Contains(loop) && Fixed(c[s.Param], loop, seen));
            return !About(s.Owner.Body).Writes.Contains(s) && s.Decl.Kids.Count > 0 && Fixed(s.Decl[0], loop, seen);
        });
        bool Splits(Node n) => n.Kind == K.If || n.Kind == K.Switch || n.Kind == K.Ternary || (n.Text == "&&" || n.Text == "||") && Lazy(n[1]);

        // every loop around a node, also those around the calls of its function
        IEnumerable<Node> Loops(Node n)
        {
            for (; n.Parent != null; n = n.Parent)
                if (n.Parent.IsLoop)
                    yield return n.Parent;
            Func f = order.Find(q => q.Body == n);
            if (f != null)
                foreach (var l in Around(f))
                    yield return l;
        }
        HashSet<Node> Around(Func f)
        {
            HashSet<Node> l;
            if (!around.TryGetValue(f, out l))
                around[f] = l = new HashSet<Node>(calls[f].SelectMany(Loops));
            return l;
        }
        readonly Dictionary<Func, HashSet<Node>> around = new Dictionary<Func, HashSet<Node>>(); ILookup<Func, Node> calls;
        // everything that runs in a node, also in the functions it calls
        IEnumerable<Node> Runs(Node n, HashSet<Func> seen) => n.All().SelectMany(k => k.Kind == K.Call && k.Target != null && seen.Add(k.Target) ? Runs(k.Target.Body, seen).Prepend(k) : new[] { k });

        void Sequence(IEnumerable<Node> list)
        {
            var rest = list.ToList();
            for (int i = 0; i < rest.Count; i++)
            {
                Statement(rest[i]);
                if (skip == null || !Breaks(rest[i]))
                    continue;
                if (i + 1 < rest.Count && !Ends(rest[i]))
                {
                    Open("if (!" + skip + ") {");
                    Sequence(rest.Skip(i + 1));
                    Close();
                }
                return;
            }
        }
        static bool Breaks(Node n) => n.Kind == K.Jump && n.Text == "break" || !n.IsLoop && n.Kind != K.Switch && n.Kids.Any(Breaks);

        // FXC accepts "return" in a loop in a loop but can compile it wrongly. There every loop is left one by one.
        bool Deep => loops > 1;
        void Leave(string value)
        {
            if (!Deep)
            {
                Write(value == null ? "return;" : "return " + value + ";");
                return;
            }
            if (done == null)
            {
                done = Fresh();
                if (value != null)
                    result = Fresh();
            }
            if (value != null)
                Write(result + " = " + value + ";");
            Write(done + " = true;");
            Write("break;");
            leaving = true;
        }

        string NameLocal(Node v)
        {
            string s;
            if (!names.TryGetValue(v.Sym, out s))
                names[v.Sym] = s = Pick(v.Text, local, shared);
            return s;
        }

        void Local(Node v)
        {
            if (hoisted.Contains(v.Sym))
            {
                if (v.Kids.Count > 0)
                {
                    Want(v[0], v.Type);
                    Write(names[v.Sym] + " = " + E(v[0], true) + ";");
                }
                return;
            }
            string init = v.Kids.Count == 0 ? Zero(v.Type, v) : null;
            if (init == null)
            {
                Want(v[0], v.Type);
                init = Braces(v[0]);
            }
            string left = Declare(v.Type, NameLocal(v), v); // named after the value, which may use an outer variable of the same name
            Write((v.Sym.Const ? "const " : "") + left + " = " + init + ";");
        }

        // Keeps FXC from unrolling: that is slow, and an error when it does not succeed.
        // Without [fastopt] it can compile a[i + 1 & 3] = i + 1 & 7 wrongly when there are one or two rounds.
        const string Keep = "[loop][fastopt] ";
        // A short loop is left to FXC. Unrolled, a hash of the counter is worked out while compiling, as in a browser on Windows.
        // Otherwise the sin() of the graphics card decides, and one digit off there puts everything in another place.
        bool Short(Node n)
        {
            const int turns = 32;
            if (n.Kind != K.For || n[0].Kind != K.Decl || n[1].Kind != K.Binary || About(n[3]).Slow || n[3].All().Any(k => k.Kind == K.Return || k.Kind == K.Jump))
                return false;
            var s = Bare(n[1][0]).Sym;
            if (s == null || s.Decl == null || s.Decl.Kids.Count == 0)
                return false;
            double? first = Value(s.Decl[0]), end = Value(n[1][1]);
            double by = Counts(n, s);
            return by != 0 && (end - first) / by <= turns;
        }
        void Loop(Node n)
        {
            bool isFor = n.Kind == K.For, isDo = n.Kind == K.Do;
            Node cond = n[isFor || isDo ? 1 : 0], body = n[isFor ? 3 : isDo ? 0 : 1], step = isFor ? n[2] : null;
            string head = "", test = "", next = "";
            bool complex, was = leaving;
            var outer = skip;
            leaving = false;
            if (isFor)
            {
                var init = Capture(() => Statement(n[0]), out complex);
                if (init.Count == 1 && !complex)
                    head = init[0].Trim().TrimEnd(';');
                else
                    lines.AddRange(init);
            }
            depth++;
            var checks = Capture(() =>
            {
                if (cond.Kind == K.Empty)
                    return;
                if (cond.Kind == K.Decl)
                {
                    Local(cond[0]);
                    Want(cond[0], "bool");
                    test = names[cond[0].Sym];
                }
                else
                {
                    Want(cond, "bool");
                    test = E(cond);
                }
            }, out complex);
            var steps = Capture(() => { if (step != null && step.Kind != K.Empty) Effect(step); }, out complex);
            depth--;
            string keep = !Short(n) ? Keep : Runs(body, new HashSet<Func>()).Any(k => Splits(k) && Steady(k[0], n)) ? "[unroll] " : "";
            bool moved = Continues(body) && (isDo || complex);
            if (!complex)
                next = string.Join(", ", steps.Select(s => s.Trim().TrimEnd(';')));
            string stop = test == "" ? "" : Tab + "if (!" + Wrap(test, 11) + ") break;";
            if (moved)
            {
                // "continue" has to run the end of the loop first, so that moves to the start of the next round
                string flag = Temp("bool", "false", n);
                Open(Keep + "for (" + head + "; ; ) {");
                Open("if (" + flag + ") {");
                lines.AddRange(isDo ? checks.Concat(new[] { stop }) : steps);
                Close();
                Write(flag + " = true;");
                if (!isDo && test != "")
                {
                    lines.AddRange(checks);
                    lines.Add(stop);
                }
                Inside(body);
            }
            else
            {
                bool plain = checks.Count == 0 && !isDo;
                Open(isFor || !plain ? keep + "for (" + head + "; " + (plain ? test : "") + "; " + next + ") {" : keep + "while (" + test + ") {");
                if (!plain && !isDo)
                {
                    lines.AddRange(checks);
                    lines.Add(stop);
                }
                Inside(body);
                if (complex)
                    lines.AddRange(steps);
                if (isDo)
                {
                    lines.AddRange(checks);
                    lines.Add(stop);
                }
            }
            Close();
            skip = outer;
            if (leaving)
            {
                Open("if (" + done + ") {");
                Write(loops > 0 ? "break;" : result == null ? "return;" : "return " + result + ";");
                Close();
            }
            leaving = loops > 0 && (leaving || was);
        }
        string Tab => new string(' ', depth * 4 + 4);
        void Inside(Node body)
        {
            skip = null;
            loops++;
            Within(body);
            loops--;
        }
        void Within(Node body)
        {
            if (body.Kind == K.Block)
                Sequence(body.Kids);
            else
                Statement(body);
        }
        static bool Continues(Node n) => n.Kind == K.Jump && n.Text == "continue" || !n.IsLoop && n.Kids.Any(Continues);

        // FXC compiles many a switch wrongly without an error, for one with "return", "break" or another switch in it.
        // So this becomes "if" and "else if", and a case that runs on gets a copy of what follows it.
        void Switch(Node n)
        {
            var labels = new List<List<Node>>();
            var bodies = new List<List<Node>>();
            foreach (var k in n[1].Kids)
            {
                if (k.Kind != K.Case)
                {
                    if (bodies.Count == 0)
                        throw Bad(k, "a statement in a switch must follow a case");
                    bodies.Last().Add(k);
                    continue;
                }
                if (bodies.Count == 0 || bodies.Last().Count > 0)
                {
                    labels.Add(new List<Node>());
                    bodies.Add(new List<Node>());
                }
                labels.Last().Add(k);
            }
            if (n[0].Type != "int" && n[0].Type != "uint")
                throw Bad(n[0], "a switch does not work on " + (n[0].Type ?? "unknown"));
            string value = Simple(E(n[0]), n[0]);
            for (int i = 0; i < bodies.Count; i++)
                foreach (var v in bodies[i].Where(k => k.Kind == K.Decl).SelectMany(k => k.Kids))
                    if (bodies.Skip(i + 1).Any(b => b.Any(k => k.All().Any(q => q.Kind == K.Id && q.Sym == v.Sym))))
                    {
                        hoisted.Add(v.Sym);
                        string left = Declare(v.Type, NameLocal(v), v);
                        Write(left + " = " + Zero(v.Type, v) + ";");
                    }
            var runs = bodies.Select((b, i) =>
            {
                var run = new List<Node>();
                foreach (var k in bodies.Skip(i).SelectMany(x => x))
                {
                    if (k.Kind == K.Jump && k.Text == "break")
                        break;
                    run.Add(k);
                    if (Ends(k))
                        break;
                }
                return run;
            }).ToList();
            string outer = skip, head = If(n[0]);
            if (runs.Any(q => q.Any(Breaks)))
            {
                skip = Fresh();
                Write("bool " + skip + " = false;");
            }
            foreach (int i in Enumerable.Range(0, bodies.Count).OrderBy(i => labels[i].Any(l => l.Kids.Count == 0)))
            {
                foreach (var l in labels[i].Where(l => l.Kids.Count > 0))
                    Want(l[0], n[0].Type);
                Open(labels[i].Any(l => l.Kids.Count == 0) ? (bodies.Count == 1 ? "{" : "else {") : head + string.Join(" || ", labels[i].Select(l => value + " == " + Literal(l[0], "a case must be a constant"))) + ") {");
                head = "else if (";
                Sequence(runs[i]);
                Close();
            }
            skip = outer;
        }
        static bool Ends(Node n) => n.Kind == K.Return || n.Kind == K.Jump || n.Kind == K.Block && n.Kids.Any(Ends) || n.Kind == K.If && n.Kids.Count > 2 && Ends(n[1]) && Ends(n[2]);
        /// <summary>An expression of which only the effects matter.</summary>
        void Effect(Node n)
        {
            n = Bare(n);
            if (n.Kind == K.Comma)
                foreach (var k in n.Kids)
                    Effect(k);
            else if (n.Kind == K.Assign)
                Assign(n);
            else if (Steps(n))
                Step(n);
            else if (n.Kind == K.Call && n.Target != null)
                Call(n, true, true);
            else if (n.Kind == K.Ternary && Lazy(n))
            {
                Want(n[0], "bool");
                Open(If(n[0]) + E(n[0]) + ") {");
                Effect(n[1]);
                Close();
                Open("else {");
                Effect(n[2]);
                Close();
            }
            else if (About(n).Writes.Count > 0 || About(n).Stops)
                E(n);
        }

        // ---- values that can be assigned to ----
        readonly Dictionary<Node, string> replaced = new Dictionary<Node, string>();

        /// <summary>
        /// HLSL cannot write to v[i] or m[i] when i is not a constant, and to s.a[i] only where it can unroll.
        /// Then a copy is changed instead, and "after" gets the statements that put it back.
        /// </summary>
        string Target(Node n, List<string> after, bool overwritten = false)
        {
            var s = Base(n);
            if (s.Const || !names.ContainsKey(s))
                throw Bad(n, "'" + s.Name + "' cannot be changed");
            var chain = Chain(n);
            foreach (var x in chain)
            {
                bool field = x.Kind == K.Index && IsArray(x[0].Type);
                if (x.Kind != K.Index || field && Bare(x[0]).Kind != K.Member || replaced.ContainsKey(x) || Value(x[1]) != null)
                    continue;
                string whole = E(x[0]), i = At(x), t = Temp(x.Type, overwritten && x == chain.Last() ? null : Item(x, whole, i), n);
                replaced[x] = t;
                string rest = Target(n, after, overwritten), copy = field ? Fresh() : null;
                after.Add(field ? Declare(x[0].Type, copy, n) + " = " + whole + "; " + copy + "[" + i + "] = " + t + "; " + whole + " = " + copy + ";" : whole + " = wi_with(" + whole + ", " + Int(x, i) + ", " + t + ");");
                replaced.Remove(x);
                return rest;
            }
            return E(n);
        }

        // Gives every index in an assignable value a fixed text, before "changed" and the indexes behind it can change what it reads.
        void Pin(Node n, IEnumerable<Sym> changed, List<Node> pinned)
        {
            var list = Chain(n).Where(x => x.Kind == K.Index && Value(x[1]) == null && !indexes.ContainsKey(x)).ToList();
            for (int i = 0; i < list.Count; i++)
            {
                var x = list[i];
                string s = At(x);
                if (list.Skip(i + 1).SelectMany(k => About(k[1]).Writes).Concat(changed).Any(About(x[1]).Reads.Contains))
                    s = Temp(x[1].Type, s, x);
                indexes[x] = s;
                pinned.Add(x);
            }
        }
        readonly Dictionary<Node, string> indexes = new Dictionary<Node, string>();
        void Unpin(List<Node> pinned)
        {
            foreach (var x in pinned)
                indexes.Remove(x);
        }
        string At(Node index)
        {
            string s;
            if (indexes.TryGetValue(index, out s))
                return s;
            string of = index[0].Type, by = index[1].Type;
            int n = IsArray(of) ? Length(of) : Mat(of) ? Columns(of) : Rows(of);
            if (n == 0 || by != "int" && by != "uint")
                throw Bad(index, by + " cannot be an index into " + of);
            var v = Value(index[1]);
            if (v != null)
                return v >= 0 && v < n ? Literal(index[1]) : throw Bad(index, "index " + v + " is outside this " + of);
            s = E(index[1]);
            var range = Range(index[1]);
            if (range != null && range[0] >= 0 && range[1] < n)
                return s;
            return by == "uint" ? "min(" + s + ", " + (n - 1) + "u)" : "clamp(" + s + ", 0, " + (n - 1) + ")"; // browsers do the same
        }
        // FXC can add up all parts of v[i] or m[i] when v or m is a constant and i is not
        string Item(Node index, string whole, string i) => IsArray(index[0].Type) || Value(index[1]) != null ? Wrap(whole, 12) + "[" + i + "]" : (Mat(index[0].Type) ? "wi_column(" : "wi_at(") + whole + ", " + Int(index, i) + ")";
        static string Int(Node index, string i) => index[1].Type == "uint" ? "int(" + i + ")" : i;

        // the lowest and highest value a whole number can have, or null when that is not clear
        double[] Range(Node n)
        {
            n = Bare(n);
            var v = Value(n);
            if (v != null)
                return new[] { v.Value, v.Value };
            if (n.Kind == K.Binary)
            {
                var a = Range(n[0]);
                var b = Range(n[1]);
                if (n.Text == "%" && b != null && b[0] == b[1] && b[0] > 0 && (n.Type == "uint" || a != null && a[0] >= 0))
                    return new[] { 0, b[0] - 1 };
                if (n.Text == "&" && b != null && b[0] == b[1] && b[0] >= 0)
                    return new[] { 0, b[0] };
                if (a == null || b == null)
                    return null;
                var all = n.Text == "+" ? new[] { a[0] + b[0], a[1] + b[1] } : n.Text == "-" ? new[] { a[0] - b[1], a[1] - b[0] } : n.Text == "*" ? new[] { a[0] * b[0], a[0] * b[1], a[1] * b[0], a[1] * b[1] } : null;
                return all == null || all.Min() < (n.Type == "uint" ? 0 : int.MinValue) || all.Max() > int.MaxValue ? null : new[] { all.Min(), all.Max() };
            }
            var loop = n.Kind == K.Id && n.Sym.Decl != null && n.Sym.Decl.Kids.Count > 0 && n.Sym.Decl.Parent != null ? n.Sym.Decl.Parent.Parent : null;
            double by = loop == null ? 0 : Counts(loop, n.Sym);
            if (by == 0)
                return null;
            var first = Range(n.Sym.Decl[0]);
            if (first != null && first[0] != first[1])
                return null; // FXC also tries the round after the last one of such a loop
            var end = Range(loop[1][1]);
            int open = loop[1].Text.Length == 1 ? 1 : 0;
            if (first == null || end == null)
                return null;
            return by > 0 ? new[] { first[0], end[1] - open } : n.Type == "int" ? new[] { end[0] + open, first[1] } : null;
        }

        /// <summary>The fixed step with which a "for" moves its variable towards a limit, or 0 when it does something else.</summary>
        double Counts(Node loop, Sym s)
        {
            if (loop.Kind != K.For || loop[0] != s.Decl.Parent || loop[1].Kind != K.Binary || Bare(loop[1][0]).Sym != s || About(loop[1][1]).Reads.Contains(s) || About(loop[1]).Writes.Contains(s) || About(loop[3]).Writes.Contains(s))
                return 0;
            var step = Bare(loop[2]);
            double by = Steps(step) ? 1 : step.Kind == K.Assign ? Value(step[1]) ?? 0 : 0;
            char op = loop[1].Text[0];
            if (by <= 0 || Bare(step[0]).Sym != s)
                return 0;
            return (step.Text == "++" || step.Text == "+=") && op == '<' ? by : (step.Text == "--" || step.Text == "-=") && op == '>' ? -by : 0;
        }

        string Assign(Node n)
        {
            Node a = n[0], b = n[1];
            string op = n.Text;
            var change = About(b).Writes;
            var pinned = new List<Node>();
            var after = new List<string>();
            Pin(a, change.Append(Base(a)), pinned);
            if (op == "=")
                Want(b, a.Type);
            else if (Arithmetic(n, op.Substring(0, op.Length - 1), a, b) != a.Type)
                throw Bad(n, "the result of " + op + " does not fit in " + a.Type);
            // browsers read the left side of += last, so when the right side changes it, that has to happen first
            string value = E(b, !change.Contains(Base(a))), left = Target(a, after, op == "=");
            if (op == "=")
                Write(left + " = " + value + ";");
            else if (op == "*=" && Mat(b.Type))
                Write(left + " = mul(" + value + ", " + left + ");");
            else
            {
                if (op == "<<=" || op == ">>=")
                    value = Shift(a, b, value);
                Write(left + " " + op + " " + value + ";");
            }
            foreach (var s in after)
                Write(s);
            left = after.Count > 0 ? E(a) : left;
            Unpin(pinned);
            return left;
        }

        string Step(Node n)
        {
            var pinned = new List<Node>();
            var after = new List<string>();
            Pin(n[0], new[] { Base(n[0]) }, pinned);
            if (Scalar(n.Type) == "bool" || Composite(n.Type))
                throw Bad(n, "'" + n.Text + "' does not work on " + n.Type);
            string left = Target(n[0], after);
            Write(left + n.Text + ";");
            foreach (var s in after)
                Write(s);
            left = after.Count > 0 ? E(n[0]) : left;
            Unpin(pinned);
            return left;
        }

        // ---- expressions ----

        /// <summary>
        /// Writes the parts of an expression from left to right. When a later part changes something that an earlier part reads, the earlier one is stored first,
        /// unless "write" gave null for it.
        /// </summary>
        List<string> Parts(IList<Node> nodes, Func<Node, int, string> write)
        {
            var info = nodes.Select(About).ToList();
            var text = new List<string>();
            for (int i = 0; i < nodes.Count; i++)
            {
                if (info[i].Writes.Count > 0)
                    for (int k = 0; k < i; k++)
                        if (text[k] != null && info[k].Reads.Overlaps(info[i].Writes))
                            text[k] = Temp(nodes[k].Type, text[k], nodes[k]);
                text.Add(write(nodes[i], i));
            }
            return text;
        }
        List<string> Parts(IList<Node> nodes) => Parts(nodes, (n, i) => E(n));

        static readonly string[] Levels = { "? :", "||", "&&", "|", "^", "&", "== !=", "< > <= >=", "<< >>", "+ -", "* / %" };
        static int Level(string op) => System.Array.FindIndex(Levels, l => l.Split(' ').Contains(op));
        // how tightly the outermost operator of a text binds: 11 is a sign in front, 12 nothing at all
        static int Binds(string s)
        {
            int depth = 0, best = s[0] == '-' || s[0] == '!' || s[0] == '~' || s[0] == '+' ? 11 : 12;
            for (int i = 0; i < s.Length; i++)
            {
                if (s[i] == '(' || s[i] == '[' || s[i] == '{')
                    depth++;
                else if (s[i] == ')' || s[i] == ']' || s[i] == '}')
                    depth--;
                if (depth > 0 || s[i] != ' ')
                    continue;
                int e = s.IndexOf(' ', i + 1);
                if (e > 0)
                {
                    int l = Level(s.Substring(i + 1, e - i - 1));
                    if (l >= 0)
                        best = Math.Min(best, l);
                }
            }
            return best;
        }
        static string Wrap(string s, int level) => Binds(s) >= level ? s : "(" + s + ")";

        /// <summary>"last": nothing else happens in this statement, so a call that changes something may stay where it is.</summary>
        string E(Node n, bool last = false)
        {
            string s;
            if (replaced.TryGetValue(n, out s))
                return s;
            // FXC works out constants with more precision than 32 bits: floor(.29 * 100.) becomes 28 there, and 1103515245 * 12345 does not wrap around
            if (n.Kind != K.Id && n.Kind != K.Comma && n.Type != null && !Composite(n.Type) && prog.Constants.Values(n) != null)
                return Literal(n);
            switch (n.Kind)
            {
                case K.Id:
                    return Id(n);
                case K.Comma:
                    for (int i = 0; i + 1 < n.Kids.Count; i++)
                        Effect(n[i]);
                    return E(n.Kids.Last(), last);
                case K.Assign:
                    return Assign(n);
                case K.Postfix:
                    {
                        var pinned = new List<Node>();
                        Pin(n[0], new[] { Base(n[0]) }, pinned);
                        string old = Temp(n.Type, E(n[0]), n);
                        Step(n);
                        Unpin(pinned);
                        return old;
                    }
                case K.Unary:
                    if (Steps(n))
                        return Step(n);
                    if (n.Text == "!")
                        Want(n[0], "bool");
                    else if (n.Type == null || Composite(n.Type) || Scalar(n.Type) == "bool" || n.Text == "~" && Scalar(n.Type) == "float")
                        throw Bad(n, "'" + n.Text + "' does not work on " + (n.Type ?? "this"));
                    return n.Text + Wrap(E(n[0]), 12);
                case K.Binary:
                    return Binary(n);
                case K.Ternary:
                    return Choose(n);
                case K.Call:
                    return n.Target != null ? Call(n, last) : IsArray(n.Text) ? Temp(n.Type, Braces(n), n) : Construct(n) ?? Builtin(n);
                case K.Member:
                    return Member(n);
                case K.Index:
                    {
                        if (Chain(n)[0].Kind != K.Id)
                        {
                            var p = Parts(n.Kids, (k, i) => i == 0 ? E(k) : At(n));
                            return Item(n, p[0], p[1]);
                        }
                        // a[f()] reads a after f, which may change it
                        var pinned = new List<Node>();
                        Pin(n, new Sym[0], pinned);
                        s = Item(n, E(n[0]), At(n));
                        Unpin(pinned);
                        return s;
                    }
            }
            throw Bad(n, "'{ }' as a value is not supported");
        }

        string Id(Node n)
        {
            string s;
            if (n.Type.StartsWith("sampler"))
            {
                if (!Sampler(n.Type) || n.Sym.Name != "" && !names.ContainsKey(n.Sym) && !n.Sym.Global)
                    throw Bad(n, "a " + n.Type + " is not supported");
                if (!names.TryGetValue(n.Sym, out s))
                    channels[s = n.Text] = n.Sym;
                return s + ", sampler" + s + ", wi_stored" + s;
            }
            if (names.TryGetValue(n.Sym, out s))
                return s;
            if (n.Text == "gl_FragColor" || n.Text == "gl_FragDepth")
                throw Bad(n, n.Text + " is not supported, the colour goes into the first parameter of mainImage");
            return n.Text == "iGlobalTime" ? "iTime" : n.Text;
        }

        string Literal(Node n, string otherwise = null)
        {
            var v = prog.Constants.Values(n);
            if (v == null)
                throw Bad(n, otherwise);
            string kind = Scalar(n.Type);
            var all = v.Select(x => Number(x, kind)).ToList();
            if (Plain(n.Type))
                return all[0];
            return Vec(n.Type) && all.Distinct().Count() == 1 ? "((" + Name(n.Type, n) + ")" + all[0] + ")" : Name(n.Type, n) + "(" + string.Join(", ", all) + ")";
        }
        static string Number(double v, string kind)
        {
            if (kind == "bool")
                return v != 0 ? "true" : "false";
            if (kind != "float")
                return v == int.MinValue ? "int(2147483648u)" : v.ToString("0", CultureInfo.InvariantCulture) + (kind == "uint" ? "u" : "");
            if (double.IsNaN(v) || double.IsInfinity(v))
                return "asfloat(" + (v > 0 ? "0x7f800000u" : v < 0 ? "0xff800000u" : "0x7fc00000u") + ")";
            if (v == 0)
                return 1 / v < 0 ? "-0.0f" : "0.0f";
            string s = ((float)v).ToString("G7", CultureInfo.InvariantCulture);
            if (float.Parse(s, CultureInfo.InvariantCulture) != (float)v)
                s = ((float)v).ToString("G9", CultureInfo.InvariantCulture);
            int e = s.IndexOf('E');
            string m = e < 0 ? s : s.Substring(0, e);
            return (m.Contains(".") ? m : m + ".0") + (e < 0 ? "" : "e" + s.Substring(e + 1)) + "f";
        }

        string Arithmetic(Node n, string op, Node a, Node b)
        {
            string x = a.Type, y = b.Type;
            if (x == null || y == null || x == "void" || y == "void" || Composite(x) || Composite(y))
                throw Bad(n, "'" + op + "' does not work on " + (x ?? "unknown") + " and " + (y ?? "unknown"));
            bool shift = op == "<<" || op == ">>", bits = shift || op == "%" || op == "&" || op == "|" || op == "^";
            bool fits = Scalar(x) == Scalar(y) || shift;
            string type = Plain(x) && !shift ? y : x;
            if (op == "*" && (Mat(x) || Mat(y)) && !Plain(x) && !Plain(y))
            {
                fits &= (Mat(x) ? Columns(x) : Rows(x)) == Rows(y); // a vector on the left is a row
                type = Mat(x) && Mat(y) ? (Columns(y) == Rows(x) ? "mat" + Rows(x) : "mat" + Columns(y) + "x" + Rows(x)) : "vec" + (Mat(x) ? Rows(x) : Columns(y));
            }
            else
                fits &= Size(x) == Size(y) && Mat(x) == Mat(y) || Plain(x) && !shift || Plain(y);
            if (!fits || Scalar(x) == "bool" || bits && Scalar(x) == "float")
                throw Bad(n, "'" + op + "' does not work on " + x + " and " + y);
            return type;
        }
        string Shift(Node a, Node b, string by) => Scalar(a.Type) == Scalar(b.Type) ? by : "((" + (Plain(b.Type) ? Scalar(a.Type) : Scalar(a.Type) + Rows(b.Type)) + ")" + Wrap(by, 12) + ")"; // or >> of an int becomes one of an uint

        string Binary(Node n)
        {
            Node a = n[0], b = n[1];
            string op = n.Text;
            if (op == "&&" || op == "||" || op == "^^")
            {
                Want(a, "bool");
                Want(b, "bool");
                if (op != "^^" && Lazy(b))
                {
                    string t = Temp("bool", E(a), n);
                    Open(If(a) + (op == "&&" ? "" : "!") + t + ") {");
                    Write(t + " = " + E(b, true) + ";");
                    Close();
                    return t;
                }
                var c = Parts(n.Kids);
                return op == "^^" ? Wrap(c[0], 7) + " != " + Wrap(c[1], 7) : Wrap(c[0], Level(op)) + " " + op + " " + Wrap(c[1], Level(op) + 1);
            }
            var p = Parts(n.Kids);
            if (op == "==" || op == "!=")
            {
                Want(b, a.Type);
                if (Composite(a.Type))
                    return (op == "==" ? "" : "!") + Same(a.Type, n) + "(" + p[0] + ", " + p[1] + ")";
                string s = Wrap(p[0], 7) + " " + op + " " + Wrap(p[1], 7);
                return Plain(a.Type) ? s : (op == "==" ? "all(" : "any(") + s + ")";
            }
            int level = Level(op);
            if (level == Level("<"))
            {
                Want(b, a.Type);
                if (!Plain(a.Type) || a.Type == "bool")
                    throw Bad(n, "'" + op + "' does not work on " + a.Type);
            }
            else if (Arithmetic(n, op, a, b) != n.Type)
                throw Bad(n, "the type of this is not clear");
            if ((op == "+" || op == "-" || op == "*") && Scalar(n.Type) != "float" && About(n).Reads.All(s => s.Const && s.Param < 0))
                p[0] = Temp(a.Type, p[0], n); // with a variable it does wrap around
            if (op == "*" && (Mat(a.Type) || Mat(b.Type)) && !Plain(a.Type) && !Plain(b.Type))
                return "mul(" + p[1] + ", " + p[0] + ")";
            if (op == "<<" || op == ">>")
                p[1] = Shift(a, b, p[1]);
            return Wrap(p[0], level) + " " + op + " " + Wrap(p[1], level + 1);
        }

        string Same(string type, Node at)
        {
            string s;
            if (same.TryGetValue(type, out s))
                return s;
            Struct st;
            string test;
            Func<string, string, string> one = (t, f) => Composite(t) ? Same(t, at) + "(a" + f + ", b" + f + ")" : Plain(t) ? "a" + f + " == b" + f : "all(a" + f + " == b" + f + ")";
            if (IsArray(type))
                test = string.Join(" && ", Enumerable.Range(0, Length(type)).Select(i => one(Element(type), "[" + i + "]")));
            else
            {
                prog.Structs.TryGetValue(type, out st);
                test = string.Join(" && ", st.Fields.Select(f => one(f.Value, "." + fields[type][f.Key])));
            }
            same[type] = s = Pick("wi_same" + same.Count, shared);
            helpers.Add("bool " + s + "(" + Declare(type, "a", at) + ", " + Declare(type, "b", at) + ") { return " + test + "; }");
            return s;
        }
        readonly Dictionary<string, string> same = new Dictionary<string, string>();

        string Choose(Node n)
        {
            Want(n[0], "bool");
            Want(n[2], n[1].Type);
            if (!Composite(n.Type) && !Lazy(n[1]) && !Lazy(n[2]) && !Steady(n[0]))
            {
                var p = Parts(n.Kids);
                return Wrap(p[0], 1) + " ? " + Wrap(p[1], 1) + " : " + Wrap(p[2], 1);
            }
            string c = E(n[0]), t = Temp(n.Type, null, n);
            Open(If(n[0]) + c + ") {");
            Write(t + " = " + E(n[1], true) + ";");
            Close();
            Open("else {");
            Write(t + " = " + E(n[2], true) + ";");
            Close();
            return t;
        }

        string Member(Node n)
        {
            string of = n[0].Type;
            if (n.Text == "length()")
            {
                if (!IsArray(of))
                    throw Bad(n, ".length() needs an array");
                if (Length(of) == 0)
                    throw Bad(n, "the size of this array is not a known number");
                Effect(n[0]);
                return Length(of).ToString(CultureInfo.InvariantCulture);
            }
            string s = Wrap(E(n[0]), 12) + ".";
            if (prog.Structs.ContainsKey(of))
                return s + fields[of][n.Text];
            if (!Vec(of) || !new[] { "xyzw", "rgba", "stpq" }.Any(set => n.Text.All(c => set.IndexOf(c) >= 0)) || n.Text.Length > 4 || n.Text.Any(c => Part(c) >= Rows(of)))
                throw Bad(n, "'" + of + "' has no part '" + n.Text + "'");
            return s + string.Concat(n.Text.Select(c => "xyzw"[Part(c)]));
        }

        string Call(Node n, bool last, bool drop = false)
        {
            var f = Body(n);
            var after = new List<string>();
            var pinned = new List<Node>();
            for (int i = 0; i < n.Kids.Count; i++)
                Want(n[i], f.Params[i].Type);
            var p = Parts(n.Kids, (k, i) => { if (!f.Params[i].Out) return E(k); Pin(k, About(n).Writes, pinned); return null; });
            for (int i = 0; i < p.Count; i++)
                p[i] = p[i] ?? Target(n[i], after);
            string call = funcs[f] + "(" + string.Join(", ", p) + ")";
            Unpin(pinned);
            // FXC crashes on some functions of which one call uses the result and another does not, so every result is stored
            if (n.Type == "void")
                Write(call + ";");
            else if (drop || after.Count > 0 || !last && About(n).Writes.Count > 0)
                call = Temp(n.Type, call, n);
            foreach (var s in after)
                Write(s);
            return call;
        }

        // ---- constructors ----
        // an array, and everything in it, as { a, b, c }
        string Braces(Node n, bool inside = false)
        {
            var x = Bare(n);
            if (x.Kind != K.Call || x.Target != null || !IsArray(x.Text) && !(inside && prog.Structs.ContainsKey(x.Text)))
                return E(n, !inside);
            CheckParts(x);
            return "{ " + string.Join(", ", Parts(x.Kids, (k, i) => Braces(k, true))) + " }";
        }

        void CheckParts(Node n)
        {
            Struct st;
            var want = prog.Structs.TryGetValue(n.Text, out st) ? st.Fields.Select(f => f.Value).ToList() : Enumerable.Repeat(Element(n.Text), Length(n.Text)).ToList();
            if (want.Count != n.Kids.Count)
                throw Bad(n, n.Text + " needs " + want.Count + " values, not " + n.Kids.Count);
            for (int i = 0; i < want.Count; i++)
                Want(n[i], want[i]);
        }

        string Construct(Node n)
        {
            Struct st;
            string type = n.Text;
            if (prog.Structs.TryGetValue(type, out st))
            {
                CheckParts(n);
                string make;
                if (!makers.TryGetValue(type, out make))
                {
                    makers[type] = make = Pick("wi_new_" + structs[type], shared);
                    helpers.Add(structs[type] + " " + make + "(" + string.Join(", ", st.Fields.Select((f, i) => Declare(f.Value, "a" + i, n))) + ") { " + structs[type] + " s; " + string.Concat(st.Fields.Select((f, i) => "s." + fields[type][f.Key] + " = a" + i + "; ")) + "return s; }");
                }
                return make + "(" + string.Join(", ", Parts(n.Kids)) + ")";
            }
            if (!Plain(type) && !Vec(type) && !Mat(type))
                return null;
            if (n.Kids.Count == 0 || n.Kids.Any(k => k.Type == null || k.Type == "void" || Composite(k.Type) || k.Type.StartsWith("sampler")))
                throw Bad(n, type + " cannot be made from this");
            var parts = Parts(n.Kids);
            string from = n[0].Type, name = Name(type, n);
            if (n.Kids.Count == 1)
            {
                if (from == type)
                    return parts[0];
                if (Plain(type))
                {
                    string s = Plain(from) ? parts[0] : Wrap(parts[0], 12) + (Mat(from) ? "[0].x" : ".x");
                    return Scalar(from) == type ? s : name + "(" + s + ")";
                }
                if (Vec(type) && Plain(from))
                    return "((" + name + ")" + Wrap(parts[0], 12) + ")";
                if (Vec(type) && Vec(from) && Rows(from) >= Rows(type))
                {
                    string s = Wrap(parts[0], 12) + (Rows(from) > Rows(type) ? "." + "xyzw".Substring(0, Rows(type)) : "");
                    return Scalar(from) == Scalar(type) ? s : "((" + name + ")" + s + ")";
                }
                if (Mat(type) && Plain(from) || Mat(type) && Mat(from))
                {
                    string m = Simple(parts[0], n[0]);
                    int rows = Rows(type), have = Mat(from) ? Rows(from) : 0;
                    return name + "(" + string.Join(", ", Enumerable.Range(0, Columns(type)).Select(c =>
                    {
                        if (Plain(from))
                            return string.Join(", ", Enumerable.Range(0, rows).Select(r => r == c ? m : "0.0f"));
                        string kept = c >= Columns(from) ? "" : m + "[" + c + "]" + (have > rows ? "." + "xyzw".Substring(0, rows) : "");
                        return string.Join(", ", new[] { kept }.Concat(Enumerable.Range(0, rows).Where(r => kept == "" || r >= have).Select(r => r == c ? "1.0f" : "0.0f")).Where(q => q != ""));
                    })) + ")";
                }
            }
            if (Plain(type))
                throw Bad(n, type + " takes one value");
            int total = 0, size = Size(type);
            var list = new List<string>();
            for (int i = 0; i < parts.Count; i++)
            {
                string t = n[i].Type, s = parts[i];
                if (total >= size)
                    throw Bad(n[i], "too many values for " + type);
                if (Mat(t))
                {
                    if (Mat(type))
                        throw Bad(n, type + " cannot be made from a matrix and something else");
                    s = Simple(s, n[i]);
                    for (int c = 0; c < Columns(t) && total < size; c++, total += Rows(t))
                        list.Add(s + "[" + c + "]" + Cut(Rows(t), size - total));
                }
                else
                {
                    list.Add(size - total < Size(t) ? Wrap(s, 12) + Cut(Size(t), size - total) : s);
                    total += Size(t);
                }
            }
            if (total < size)
                throw Bad(n, type + " needs " + size + " numbers, not " + total);
            return name + "(" + string.Join(", ", list) + ")";
        }
        static string Cut(int have, int room) => room >= have ? "" : "." + "xyzw".Substring(0, room);
        string Simple(string s, Node n) => s.All(c => char.IsLetterOrDigit(c) || c == '_' || c == '.') ? s : Temp(n.Type, s, n);
        readonly Dictionary<string, string> makers = new Dictionary<string, string>();

        // ---- built-in functions: name in GLSL, number of arguments, name in HLSL when that differs ----
        static readonly Dictionary<string, string[]> Known = (
            "radians/1 degrees/1 sin/1 cos/1 tan/1 asin/1 acos/1 atan/1 sinh/1 cosh/1 tanh/1/wi_tanh asinh/1/wi_asinh acosh/1/wi_acosh atanh/1/wi_atanh pow/2 exp/1 log/1 exp2/1 log2/1 sqrt/1 inversesqrt/1/rsqrt abs/1 sign/1 floor/1 " +
            "trunc/1 round/1 roundEven/1/round ceil/1 fract/1/frac mod/2/wi_mod modf/2 min/2 max/2 clamp/3 mix/3/lerp step/2 smoothstep/3 isnan/1/wi_isnan isinf/1/wi_isinf length/1 distance/2 dot/2 cross/2 normalize/1 faceforward/3 reflect/2 " +
            "refract/3 matrixCompMult/2 outerProduct/2/wi_outer transpose/1 determinant/1 inverse/1/wi_inverse dFdx/1/ddx dFdy/1/wi_dFdy fwidth/1 lessThan/2/< lessThanEqual/2/<= greaterThan/2/> greaterThanEqual/2/>= equal/2/== notEqual/2/!= " +
            "any/1 all/1 not/1 floatBitsToInt/1/asint floatBitsToUint/1/asuint intBitsToFloat/1/asfloat uintBitsToFloat/1/asfloat packSnorm2x16/1/wi_packSnorm2x16 unpackSnorm2x16/1/wi_unpackSnorm2x16 packUnorm2x16/1/wi_packUnorm2x16 " +
            "unpackUnorm2x16/1/wi_unpackUnorm2x16 packHalf2x16/1/wi_packHalf2x16 unpackHalf2x16/1/wi_unpackHalf2x16").Split(' ').Select(s => s.Split(new[] { '/' }, 3)).ToDictionary(s => s[0]);
        static readonly HashSet<string> AnyNumber = new HashSet<string>("abs sign min max clamp lessThan lessThanEqual greaterThan greaterThanEqual equal notEqual any all not intBitsToFloat uintBitsToFloat unpackSnorm2x16 unpackUnorm2x16 unpackHalf2x16".Split(' '));

        // ---- textures ----
        HashSet<Func> looped;
        /// <summary>
        /// Whether a call is inside a loop that can stop early, there or in a function around it. Neighbouring pixels are then in different rounds, so there is no slope.
        /// A loop that always goes on to the end, such as one for antialiasing, is fine.
        /// </summary>
        bool InLoop(Node n)
        {
            if (looped == null)
            {
                looped = new HashSet<Func>();
                int before;
                do
                {
                    before = looped.Count;
                    foreach (var f in order)
                        foreach (var c in f.Body.All())
                            if (c.Kind == K.Call && c.Target != null && (looped.Contains(f) || Around(c)))
                                looped.Add(Body(c));
                }
                while (looped.Count > before);
            }
            return Around(n) || current != null && looped.Contains(current);
        }
        static bool Around(Node n)
        {
            for (var x = n.Parent; x != null; x = x.Parent)
                if (x.IsLoop && (x.Kind != K.For || x.All().Any(k => k.Kind == K.Return || k.Kind == K.Jump && k.Text != "continue" || k.Kind == K.Call && k.Text == "wi_enough")))
                    return true;
            return false;
        }

        string Texture(Node n)
        {
            string f = n.Text == "texture2D" || n.Text == "textureCube" ? "texture" : n.Text, kind = n[0].Type;
            if (!Sampler(kind))
                throw Bad(n, f + " needs a texture");
            int size = kind == "sampler2D" ? 2 : 3, count = n.Kids.Count;
            string at = "vec" + size, whole = size == 2 ? "ivec2" : "ivec3";
            var p = Parts(n.Kids);
            if (f == "textureProj" && count > 1 && size == 2 && (n[1].Type == "vec3" || n[1].Type == "vec4"))
            {
                string q = Simple(p[1], n[1]);
                p[1] = q + ".xy / " + q + (n[1].Type == "vec3" ? ".z" : ".w");
                f = "texture";
            }
            else
            {
                var types = f == "texture" ? new[] { at, "float" } : f == "textureLod" ? new[] { at, "float" } : f == "textureGrad" ? new[] { at, at, at } : f == "texelFetch" && kind != "samplerCube" ? new[] { whole, "int" } : f == "textureSize" ? new[] { "int" } : null;
                if (types == null)
                    throw Bad(n, "function '" + f + "' is not supported");
                if (count - 1 != types.Length && !(f == "texture" && count == 2))
                    throw Bad(n, f + " takes " + (types.Length + 1) + " values, not " + count);
                for (int i = 1; i < count; i++)
                    Want(n[i], types[i - 1]);
            }
            return "wi_" + f + (f == "texture" && InLoop(n) ? "InLoop" : "") + "(" + string.Join(", ", p) + ")";
        }

        string Builtin(Node n)
        {
            string f = n.Text, type = n.Type;
            string[] known;
            if (f.StartsWith("tex"))
                return Texture(n);
            if (!Known.TryGetValue(f, out known))
                throw Bad(n, "function '" + f + "' is not supported");
            int count = n.Kids.Count;
            if (count.ToString(CultureInfo.InvariantCulture) != known[1] && !(f == "atan" && count == 2))
                throw Bad(n, f + " takes " + known[1] + " values, not " + count);
            string kind = AnyNumber.Contains(f) ? Scalar(n[0].Type) : "float";
            bool pick = f == "mix" && Scalar(n[2].Type) == "bool";
            for (int i = 0; i < count; i++)
                if (n[i].Type == null || Composite(n[i].Type) || Scalar(n[i].Type) != kind && !(pick && i == 2))
                    throw Bad(n[i], f + " does not work on " + (n[i].Type ?? "unknown"));
            if (n.Kids.Select(k => Size(k.Type)).Where(k => k > 1).Distinct().Count() > 1 && f != "outerProduct")
                throw Bad(n, "the values given to " + f + " differ in size");

            var after = new List<string>();
            var pinned = new List<Node>();
            string name = known.Length > 2 ? known[2] : f;
            var p = Parts(n.Kids, (k, i) => { if (f != "modf" || i == 0) return E(k); Pin(k, About(n).Writes, pinned); return null; });
            if (f == "modf")
            {
                string t = Temp(type, "modf(" + p[0] + ", " + Target(n[1], after) + ")", n);
                foreach (var s in after)
                    Write(s);
                Unpin(pinned);
                return t;
            }
            if (f == "not")
                return "!" + Wrap(p[0], 12);
            if (f == "matrixCompMult")
                return Wrap(p[0], 10) + " * " + Wrap(p[1], 11);
            if (pick)
                return Wrap(p[2], 1) + " ? " + Wrap(p[1], 1) + " : " + Wrap(p[0], 1);
            if (Level(name) > 0)
                return Wrap(p[0], 8) + " " + name + " " + Wrap(p[1], 8);
            if (f == "atan" && count == 2)
                name = "wi_atan";
            if (f == "mod" && n[1].Type != type)
                p[1] = "(" + Name(type, n) + ")" + Wrap(p[1], 12);
            string call = name + "(" + string.Join(", ", p) + ")";
            return f == "sign" && kind == "float" ? "((" + Name(type, n) + ")" + call + ")" : call; // sign gives int in HLSL
        }
    }
}
