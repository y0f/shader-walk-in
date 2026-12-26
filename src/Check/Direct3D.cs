using System;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Text;

namespace WalkIn
{
    /// <summary>Compiles one converted shader with Microsoft's compiler and draws it with Direct3D 11 on the processor (WARP).</summary>
    static unsafe class Direct3D
    {
        // The layout of this buffer must stay in step with Values.
        const string Host = @"cbuffer Host : register(b0) {
float3 iResolution; float iTime, iTimeDelta, iFrameRate, iSampleRate; int iFrame; float4 iMouse, iDate; float iChannelTime[4]; float3 iChannelResolution[4]; };
static float4 gl_FragCoord;
";
        const string Pixel = @"
float4 bench_pixel(float4 p : SV_Position) : SV_Target {
float2 f = float2(p.x, DOWN ? iResolution.y - p.y : p.y); gl_FragCoord = float4(f, .5, 1.); float4 c = float4(0., 0., 0., 1.); mainImage(c, f); return float4(c.rgb, 1.); }";
        const string Vertex = "float4 v(uint i : SV_VertexID) : SV_Position { return float4(i == 2 ? 3 : -1, i == 1 ? 3 : -1, 0, 1); }";

        /// <summary>The same values as in prototype/reference.mjs. What is not set there is zero in WebGL.</summary>
        static float[] Values()
        {
            var v = new float[12 * 4];
            const float time = 4f;
            v[0] = Picture.W;
            v[1] = Picture.H;
            v[2] = 1;
            v[3] = time;
            v[4] = 1 / 60f;
            v[5] = 60;
            v[7] = BitConverter.Int32BitsToSingle((int)(time * 60));
            v[12] = 2026;
            v[13] = 11;
            v[14] = 26;
            v[15] = 43200;
            return v;
        }

        [DllImport("d3dcompiler_47.dll")]
        static extern int D3DCompile(byte* source, nint size, [MarshalAs(UnmanagedType.LPStr)] string name, void* defines, void* include,
            [MarshalAs(UnmanagedType.LPStr)] string entry, [MarshalAs(UnmanagedType.LPStr)] string target, uint flags, uint effectFlags, void** code, void** errors);
        [DllImport("d3d11.dll")]
        static extern int D3D11CreateDevice(void* adapter, int driver, void* software, uint flags, void* levels, uint levelCount, uint sdk, void** device, void* level, void** context);

        // Direct3D objects are called through their table of functions, in the order of d3d11.h.
        static void* At(void* o, int slot) => (*(void***)o)[slot];
        static void Try(int hr, string what)
        {
            if (hr < 0)
                throw new IOException($"{what} failed with 0x{hr:X8}");
        }
        static byte* Data(void* blob) => ((delegate* unmanaged<void*, byte*>)At(blob, 3))(blob);
        static nint Size(void* blob) => ((delegate* unmanaged<void*, nint>)At(blob, 4))(blob);

        static void* Compile(string source, string name, string entry, string target)
        {
            const uint level3 = 1 << 15;
            void* code = null, errors = null;
            var b = Encoding.UTF8.GetBytes(source);
            int hr;
            fixed (byte* p = b)
                hr = D3DCompile(p, b.Length, name, null, null, entry, target, level3, 0, &code, &errors);
            if (hr < 0)
                throw new InvalidDataException(errors == null ? $"D3DCompile failed with 0x{hr:X8}" : Encoding.UTF8.GetString(Data(errors), (int)Size(errors)).TrimEnd('\0', '\n'));
            return code;
        }

        /// <summary>Makes one of the textures of prototype/textures.mjs and gives it to the pixel shader.</summary>
        static void Bind(void* dev, void* ctx, uint slot, string kind, string file)
        {
            const uint shaderResource = 8, rgba8 = 28, cube = 4;
            int size = kind == "2D" ? 256 : kind == "Cube" ? 64 : 32, sides = kind == "Cube" ? 6 : 1, levels = BitOperations.Log2((uint)size) + 1;
            var data = File.ReadAllBytes(file);
            void* texture, view, sampler;
            fixed (byte* p = data)
            {
                // for every side, every size: the pixels, the length of a row and of a layer
                void** parts = stackalloc void*[sides * levels * 2];
                for (int l = 0, at = 0; l < levels; l++)
                {
                    int w = size >> l, d = kind == "3D" ? w : 1;
                    for (int s = 0; s < sides; s++, at += w * w * d * 4)
                    {
                        parts[(s * levels + l) * 2] = p + at;
                        ((uint*)&parts[(s * levels + l) * 2 + 1])[0] = (uint)w * 4;
                        ((uint*)&parts[(s * levels + l) * 2 + 1])[1] = (uint)(w * w * 4);
                    }
                }
                uint n = (uint)size;
                uint* flat = stackalloc uint[] { n, n, (uint)levels, (uint)sides, rgba8, 1, 0, 0, shaderResource, 0, sides > 1 ? cube : 0 }, deep = stackalloc uint[] { n, n, n, (uint)levels, rgba8, 0, shaderResource, 0, 0 };
                Try(((delegate* unmanaged<void*, uint*, void**, void**, int>)At(dev, kind == "3D" ? 6 : 5))(dev, kind == "3D" ? deep : flat, parts, &texture), "making a texture");
            }
            uint* what = stackalloc uint[] { rgba8, kind == "2D" ? 4u : kind == "3D" ? 8u : 9u, 0, (uint)levels, 0, 0 };
            Try(((delegate* unmanaged<void*, void*, void*, void**, int>)At(dev, 7))(dev, texture, what, &view), "CreateShaderResourceView");
            uint* how = stackalloc uint[] { 0x15, 1, 1, 1, 0, 1, 1, 0, 0, 0, 0, 0, BitConverter.SingleToUInt32Bits(float.MaxValue) }; // blends pixels and sizes, repeats
            Try(((delegate* unmanaged<void*, uint*, void**, int>)At(dev, 23))(dev, how, &sampler), "CreateSamplerState");
            ((delegate* unmanaged<void*, uint, uint, void**, void>)At(ctx, 8))(ctx, slot, 1, &view);
            ((delegate* unmanaged<void*, uint, uint, void**, void>)At(ctx, 10))(ctx, slot, 1, &sampler);
        }

        /// <summary>
        /// Returns the picture as red, green, blue, alpha from the bottom row up. Like WebGL it is drawn with the first row at the bottom: derivatives come from one row of
        /// every 2x2 pixels, so drawn the other way round they differ from the original. "down" draws with the first row at the top, as Unity can do.
        /// </summary>
        public static byte[] Draw(string prelude, string shader, bool down, Action compiled, string textures)
        {
            var channels = Enumerable.Range(0, 4).Select(i => Hlsl.Channel(shader, i)).ToArray();
            for (int i = 0; i < 4; i++)
                shader = shader.Replace($" iChannel{i};\nSamplerState sampleriChannel{i};", $" iChannel{i} : register(t{i});\nSamplerState sampleriChannel{i} : register(s{i});");
            void* ps = Compile($"#define DOWN {(down ? 1 : 0)}\n{Host}#line 1 \"prelude\"\n{prelude}\n#line 1 \"shader\"\n{shader}\n#line 1 \"bench\"{Pixel}", "bench", "bench_pixel", "ps_5_0"), vs = Compile(Vertex, "bench", "v", "vs_5_0");
            compiled();
            const int warp = 5;
            void* dev, ctx, vertex, pixel, buffer, target, copy, view;
            Try(D3D11CreateDevice(null, warp, null, 0, null, 0, 7, &dev, null, &ctx), "creating the device");
            Try(((delegate* unmanaged<void*, void*, nint, void*, void**, int>)At(dev, 12))(dev, Data(vs), Size(vs), null, &vertex), "CreateVertexShader");
            Try(((delegate* unmanaged<void*, void*, nint, void*, void**, int>)At(dev, 15))(dev, Data(ps), Size(ps), null, &pixel), "CreatePixelShader");
            var values = Values();
            for (int i = 0; i < 4; i++)
                if (channels[i] != null)
                    for (int k = 0; k < 3; k++)
                        values[32 + i * 4 + k] = channels[i] == "2D" ? k < 2 ? 256 : 1 : channels[i] == "Cube" ? k < 2 ? 64 : 1 : 32;
            const uint constant = 4, renderTarget = 32, rgba8 = 28, staging = 3, cpuRead = 0x20000;
            fixed (float* v = values)
            {
                uint* size = stackalloc uint[] { (uint)values.Length * 4, 0, constant, 0, 0, 0 };
                void** data = stackalloc void*[] { v, null };
                Try(((delegate* unmanaged<void*, uint*, void**, void**, int>)At(dev, 3))(dev, size, data, &buffer), "CreateBuffer");
            }
            uint* t = stackalloc uint[] { Picture.W, Picture.H, 1, 1, rgba8, 1, 0, 0, renderTarget, 0, 0 }, s = stackalloc uint[] { Picture.W, Picture.H, 1, 1, rgba8, 1, 0, staging, 0, cpuRead, 0 };
            var texture = (delegate* unmanaged<void*, uint*, void*, void**, int>)At(dev, 5);
            Try(texture(dev, t, null, &target), "CreateTexture2D");
            Try(texture(dev, s, null, &copy), "CreateTexture2D");
            Try(((delegate* unmanaged<void*, void*, void*, void**, int>)At(dev, 9))(dev, target, null, &view), "CreateRenderTargetView");

            float* port = stackalloc float[] { 0, 0, Picture.W, Picture.H, 0, 1 };
            ((delegate* unmanaged<void*, uint, float*, void>)At(ctx, 44))(ctx, 1, port);
            ((delegate* unmanaged<void*, uint, void**, void*, void>)At(ctx, 33))(ctx, 1, &view, null);
            ((delegate* unmanaged<void*, int, void>)At(ctx, 24))(ctx, 4);
            ((delegate* unmanaged<void*, void*, void*, uint, void>)At(ctx, 11))(ctx, vertex, null, 0);
            ((delegate* unmanaged<void*, void*, void*, uint, void>)At(ctx, 9))(ctx, pixel, null, 0);
            ((delegate* unmanaged<void*, uint, uint, void**, void>)At(ctx, 16))(ctx, 0, 1, &buffer);
            for (uint i = 0; i < 4; i++)
                if (channels[i] != null)
                    Bind(dev, ctx, i, channels[i]!, Path.Combine(textures, channels[i] + ".raw"));
            ((delegate* unmanaged<void*, uint, uint, void>)At(ctx, 13))(ctx, 3, 0);
            ((delegate* unmanaged<void*, void*, void*, void>)At(ctx, 47))(ctx, copy, target);
            void** map = stackalloc void*[2]; // the pixels, then the length of a row and of the whole
            Try(((delegate* unmanaged<void*, void*, uint, uint, uint, void**, int>)At(ctx, 14))(ctx, copy, 0, 1, 0, map), "reading the picture");
            Try(((delegate* unmanaged<void*, int>)At(dev, 39))(dev), "drawing");
            var picture = new byte[Picture.W * Picture.H * 4];
            int row = *(int*)(map + 1);
            for (int y = 0; y < Picture.H; y++)
                new ReadOnlySpan<byte>((byte*)map[0] + (down ? Picture.H - 1 - y : y) * row, Picture.W * 4).CopyTo(picture.AsSpan(y * Picture.W * 4));
            return picture;
        }
    }
}
