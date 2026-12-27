using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace WalkIn
{
    /// <summary>The buffers of a shader with several passes, in the editor. In a world WalkInPlace does the same.</summary>
    public sealed class Buffers : IDisposable
    {
        public sealed class One
        {
            public int Pass; public string[] Reads; public Material Material; public RenderTexture Front, Back; public List<Setting> Settings; public Shader Made;
        }

        readonly List<One> all; readonly string[] reads; readonly Vector2Int size; readonly bool mine; int step;
        public int Steps => step;

        /// <summary>For the preview: everything stays in memory.</summary>
        public Buffers(Builder.Result r, WalkInSource s)
        {
            mine = true;
            reads = r.Reads;
            size = s.BufferSize;
            all = new List<One>();
            foreach (var b in r.Buffers)
            {
                var one = new One { Pass = b.Pass, Reads = b.Reads, Settings = b.Settings, Made = ShaderUtil.CreateShaderAsset(b.Text, false) };
                all.Add(one);
                string bad = Builder.Error(one.Made);
                if (bad != null)
                {
                    Dispose();
                    throw new ShaderException(0, Passes.Names[b.Pass] + ": " + bad);
                }
                one.Material = new Material(one.Made) { hideFlags = HideFlags.HideAndDontSave };
                var saved = s.buffers.FirstOrDefault(x => x.pass == b.Pass);
                if (saved != null && saved.material != null)
                    one.Material.CopyPropertiesFromMaterial(saved.material);
                Textures.Fill(one.Material, false, one.Reads);
                one.Front = NewTexture(size, s.halfBuffers);
                one.Back = NewTexture(size, s.halfBuffers);
            }
        }
        /// <summary>For a saved shader, with the materials and textures of the project.</summary>
        public Buffers(WalkInSource s, Builder.Result r)
        {
            reads = r.Reads;
            size = s.BufferSize;
            all = r.Buffers.Select(b => new { b, saved = s.buffers.First(x => x.pass == b.Pass) }).Select(x => new One { Pass = x.b.Pass, Reads = x.b.Reads, Settings = x.b.Settings, Material = x.saved.material, Front = x.saved.front, Back = x.saved.back }).ToList();
        }

        /// <summary>As on Shadertoy every channel is a float of 32 bits, unless half of that was chosen.</summary>
        public static RenderTexture NewTexture(Vector2Int size, bool half) => new RenderTexture(size.x, size.y, 0, half ? RenderTextureFormat.ARGBHalf : RenderTextureFormat.ARGBFloat, RenderTextureReadWrite.Linear) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, useMipMap = false };

        /// <summary>The next step begins with empty buffers.</summary>
        public void Restart() => step = 0;
        /// <summary>Draws every buffer once. A buffer that reads itself or a later one sees the picture of the step before.</summary>
        public void Step(Material place, float time)
        {
            if (all.Count == 0)
                return;
            if (step == 0)
                foreach (var b in all)
                    foreach (var t in new[] { b.Front, b.Back })
                        Clear(t);
            step++;
            foreach (var b in all)
            {
                foreach (var s in b.Settings.Where(s => s.Live && place.HasProperty(s.Property)))
                    if (s.Color)
                        b.Material.SetColor(s.Property, place.GetColor(s.Property));
                    else if (s.Type.StartsWith("vec"))
                        b.Material.SetVector(s.Property, place.GetVector(s.Property));
                    else
                        b.Material.SetFloat(s.Property, place.GetFloat(s.Property));
                Bind(b.Material, b.Reads);
                b.Material.SetFloat("_TimeSynced", 1);
                b.Material.SetFloat("_TimeOffset", time);
                Graphics.Blit(null, b.Back, b.Material);
                var drawn = b.Back;
                b.Back = b.Front;
                b.Front = drawn;
            }
            Bind(place, reads);
        }
        void Bind(Material m, string[] from)
        {
            m.SetFloat("_Step", step);
            m.SetVector("_StepSize", new Vector4(size.x, size.y, 0, 0));
            for (int c = 0; c < 4; c++)
                if (from[c].Length == 1)
                    m.SetTexture("iChannel" + c, all.First(b => b.Pass == from[c][0] - 'A' + 1).Front);
        }
        static void Clear(RenderTexture t)
        {
            var old = RenderTexture.active;
            RenderTexture.active = t;
            GL.Clear(false, true, Color.clear);
            RenderTexture.active = old;
        }
        /// <summary>Milliseconds for one step, including the wait for the graphics card.</summary>
        public float Measure(Material place, float time)
        {
            if (all.Count == 0)
                return 0;
            var pixel = new Texture2D(1, 1, TextureFormat.RGBAFloat, false, true);
            Action<int> draw = n =>
            {
                for (int i = 0; i < n; i++)
                    Step(place, time);
                var old = RenderTexture.active;
                RenderTexture.active = all.Last().Front;
                pixel.ReadPixels(new Rect(0, 0, 1, 1), 0, 0);
                RenderTexture.active = old;
            };
            draw(2);
            var c = System.Diagnostics.Stopwatch.StartNew();
            draw(8);
            float ms = (float)c.Elapsed.TotalMilliseconds / 8;
            Object.DestroyImmediate(pixel);
            return ms;
        }
        public void Dispose()
        {
            if (mine)
                foreach (var b in all)
                    foreach (var o in new Object[] { b.Material, b.Front, b.Back, b.Made })
                        if (o != null)
                            Object.DestroyImmediate(o);
            all.Clear();
        }
    }
}
