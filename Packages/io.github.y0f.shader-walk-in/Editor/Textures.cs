using System;
using UnityEditor;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;

namespace WalkIn
{
    /// <summary>What a channel holds until somebody gives it an image: noise, or a sky for a cubemap.</summary>
    static class Textures
    {
        const int Flat = 256, Deep = 32, Side = 64;

        /// <summary>Gives every empty channel of a material something, and tells the shader how each texture was stored. Saved materials get textures from the project.</summary>
        public static void Fill(Material m, bool saved, string[] reads = null)
        {
            for (int i = 0; i < 4; i++)
            {
                string channel = "iChannel" + i;
                int at = m.shader.FindPropertyIndex(channel);
                if (at < 0)
                    continue;
                // a buffer comes later, and black is what the shader gets by itself
                if (reads != null && (reads[i].Length == 1 || reads[i] == Passes.Black))
                {
                    if (reads[i] == Passes.Black || saved && !EditorUtility.IsPersistent(m.GetTexture(channel)))
                        m.SetTexture(channel, null);
                    m.SetFloat("wi_stored" + channel, 0);
                    continue;
                }
                var kind = m.shader.GetPropertyTextureDimension(at);
                var t = m.GetTexture(channel);
                if (t == null || t.dimension != kind || saved && !EditorUtility.IsPersistent(t))
                    m.SetTexture(channel, t = Default(kind, saved));
                Stored(m, channel);
            }
        }
        public static void Stored(Material m, string channel)
        {
            var t = m.GetTexture(channel);
            m.SetFloat("wi_stored" + channel, t != null && GraphicsFormatUtility.IsSRGBFormat(t.graphicsFormat) ? 1 : 0);
        }

        static readonly Texture[] made = new Texture[3];
        static Texture Default(TextureDimension kind, bool saved)
        {
            int i = kind == TextureDimension.Tex3D ? 1 : kind == TextureDimension.Cube ? 2 : 0;
            if (!saved)
            {
                if (made[i] == null)
                {
                    made[i] = Make(i);
                    made[i].hideFlags = HideFlags.HideAndDontSave;
                }
                return made[i];
            }
            string path = Builder.Folder + "/" + new[] { "Noise", "Noise 3D", "Sky" }[i] + ".asset";
            var t = AssetDatabase.LoadAssetAtPath<Texture>(path);
            if (t == null)
                AssetDatabase.CreateAsset(t = Make(i), path);
            return t;
        }

        static byte Noise(int x, int y, int z, int c)
        {
            unchecked
            {
                uint h = (uint)(x * 374761393 + y * 668265263 + z * 1274126177 + c * 974634777);
                h = (h ^ h >> 13) * 1103515245;
                h = (h ^ h >> 16) * 1911520717;
                return (byte)((h ^ h >> 15) >> 24);
            }
        }

        static Texture Make(int kind)
        {
            const TextureFormat format = TextureFormat.RGBA32;
            if (kind == 1)
            {
                var pixels = new Color32[Deep * Deep * Deep];
                for (int i = 0; i < pixels.Length; i++)
                {
                    int x = i % Deep, y = i / Deep % Deep, z = i / Deep / Deep;
                    pixels[i] = new Color32(Noise(x, y, z, 0), Noise(x, y, z, 1), Noise(x, y, z, 2), Noise(x, y, z, 3));
                }
                var t = new Texture3D(Deep, Deep, Deep, GraphicsFormatUtility.GetGraphicsFormat(format, false), TextureCreationFlags.MipChain) { name = "Noise 3D", wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Trilinear };
                t.SetPixels32(pixels);
                t.Apply();
                return t;
            }
            if (kind == 2)
            {
                var t = new Cubemap(Side, GraphicsFormatUtility.GetGraphicsFormat(format, false), TextureCreationFlags.MipChain) { name = "Sky", filterMode = FilterMode.Trilinear };
                foreach (CubemapFace face in Enum.GetValues(typeof(CubemapFace)))
                {
                    if (face == CubemapFace.Unknown)
                        continue;
                    var pixels = new Color[Side * Side];
                    for (int i = 0; i < pixels.Length; i++)
                        pixels[i] = Sky(Direction(face, (i % Side + .5f) / Side * 2 - 1, (i / Side + .5f) / Side * 2 - 1));
                    t.SetPixels(pixels, face);
                }
                t.Apply();
                return t;
            }
            else
            {
                // green is red moved by 37 and 17 pixels, and alpha is blue moved the same way: many shaders use that to read two layers of noise at once
                var pixels = new Color32[Flat * Flat];
                for (int i = 0; i < pixels.Length; i++)
                {
                    int x = i % Flat, y = i / Flat, x2 = (x + 37) % Flat, y2 = (y + 17) % Flat;
                    pixels[i] = new Color32(Noise(x2, y2, 0, 0), Noise(x, y, 0, 0), Noise(x2, y2, 0, 1), Noise(x, y, 0, 1));
                }
                var t = new Texture2D(Flat, Flat, format, true, true) { name = "Noise", wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Trilinear };
                t.SetPixels32(pixels);
                t.Apply();
                return t;
            }
        }

        static Vector3 Direction(CubemapFace face, float x, float y)
        {
            switch (face)
            {
                case CubemapFace.PositiveX: return new Vector3(1, -y, -x).normalized;
                case CubemapFace.NegativeX: return new Vector3(-1, -y, x).normalized;
                case CubemapFace.PositiveY: return new Vector3(x, 1, y).normalized;
                case CubemapFace.NegativeY: return new Vector3(x, -1, -y).normalized;
                case CubemapFace.PositiveZ: return new Vector3(x, -y, 1).normalized;
                default: return new Vector3(-x, -y, -1).normalized;
            }
        }
        static Color Sky(Vector3 d)
        {
            var c = Color.Lerp(new Color(.85f, .87f, .9f), new Color(.25f, .45f, .75f), Mathf.Sqrt(Mathf.Clamp01(d.y)));
            if (d.y < 0)
                c = Color.Lerp(c, new Color(.3f, .28f, .26f), Mathf.Clamp01(-d.y * 6));
            c += Color.white * Mathf.Pow(Mathf.Clamp01(Vector3.Dot(d, new Vector3(.5f, .6f, .62f).normalized)), 60);
            c.a = 1;
            return c;
        }
    }

    /// <summary>The slot for the image of a channel, in the inspector of the material.</summary>
    sealed class WalkInChannelDrawer : MaterialPropertyDrawer
    {
        public override float GetPropertyHeight(MaterialProperty prop, string label, MaterialEditor editor) => MaterialEditor.GetDefaultPropertyHeight(prop);
        public override void OnGUI(Rect position, MaterialProperty prop, GUIContent label, MaterialEditor editor)
        {
            EditorGUI.BeginChangeCheck();
            editor.TextureProperty(position, prop, label.text, true);
            if (!EditorGUI.EndChangeCheck())
                return;
            editor.serializedObject.ApplyModifiedProperties();
            foreach (Material m in prop.targets)
                Textures.Stored(m, prop.name);
        }
    }
}
