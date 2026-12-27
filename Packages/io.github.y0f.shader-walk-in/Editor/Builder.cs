using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using UdonSharpEditor;
using UnityEditor;
using UnityEditor.Events;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;
using VRC.SDK3.Components;
using VRC.Udon;
using Object = UnityEngine.Object;

namespace WalkIn
{
    /// <summary>From a pasted shader to an object in the scene. The window calls these, and so can scripts.</summary>
    public static class Builder
    {
        public const string Folder = "Assets/Shader walk-in"; const float BoxSize = 400; const int PictureSize = 2048, QuestPictureSize = 1280;

        // ---- the shader's own camera ----
        public sealed class View
        {
            public Vector3 Eye, Start, Right, Up, Forward, Look; public float Length, Tan; public bool Flat, Moves;
        }

        /// <summary>Draws the shader's own camera ray in the middle and at four sides, and works out the camera from that.</summary>
        public static View FindCamera(Shader probe, Material values, float time)
        {
            var m = new Material(probe);
            try
            {
                if (values != null)
                    m.CopyPropertiesFromMaterial(values);
                m.SetVector("_Size", SizeOf(m));
                var v = Look(m, time);
                foreach (float later in new[] { .37f, 1.9f, 7.3f })
                {
                    var w = Look(m, time + later);
                    if ((w.Start - v.Start).magnitude > 1e-3f || Vector3.Angle(w.Forward, v.Forward) > .1f)
                        v.Moves = true;
                }
                return v;
            }
            finally { Object.DestroyImmediate(m); }
        }
        static View Look(Material m, float time)
        {
            m.SetFloat("_TimeSynced", 1);
            m.SetFloat("_TimeOffset", time);
            var rt = RenderTexture.GetTemporary(5, 2, 0, RenderTextureFormat.ARGBFloat, RenderTextureReadWrite.Linear);
            Graphics.Blit(Texture2D.whiteTexture, rt, m);
            var t = new Texture2D(5, 2, TextureFormat.RGBAFloat, false, true);
            var old = RenderTexture.active;
            RenderTexture.active = rt;
            t.ReadPixels(new Rect(0, 0, 5, 2), 0, 0);
            RenderTexture.active = old;
            RenderTexture.ReleaseTemporary(rt);
            var c = t.GetPixels();
            Object.DestroyImmediate(t);
            if (Enumerable.Range(5, 5).Any(i => c[i].a < .5f))
                throw new ShaderException(0, "the shader never reaches its camera ray");
            var o = Enumerable.Range(0, 5).Select(i => new Vector3(c[i].r, c[i].g, c[i].b)).ToArray();
            var d = Enumerable.Range(5, 5).Select(i => new Vector3(c[i].r, c[i].g, c[i].b)).ToArray();
            var n = d.Select(x => x.normalized).ToArray();
            var v = new View { Eye = o[0], Start = o[0], Forward = n[0], Look = n[0], Length = d[0].magnitude };
            Vector3 r = n[1] - n[3], u = n[2] - n[4];
            if (float.IsNaN(r.sqrMagnitude + u.sqrMagnitude + o[0].sqrMagnitude) || r.magnitude < 1e-4f || u.magnitude < 1e-4f)
            {
                v.Flat = true;
                return v;
            }
            if ((o[1] - o[0]).magnitude > 1e-5f)
                v.Eye = o[1] - n[1] * (Vector3.Dot(o[1] - o[3], r) / Vector3.Dot(r, r)); // rays that start at the screen instead of the eye
            v.Right = (r - v.Forward * Vector3.Dot(r, v.Forward)).normalized;
            u -= v.Forward * Vector3.Dot(u, v.Forward);
            v.Up = (u - v.Right * Vector3.Dot(u, v.Right)).normalized;
            v.Tan = Mathf.Abs(Vector3.Dot(n[2], v.Up) / Vector3.Dot(n[2], v.Forward)) / .5f;
            return v;
        }

        /// <summary>Turns the view upright: up is the axis of the shader that the camera's own up is closest to, and forward stays as close as it can.</summary>
        public static void Level(View v, WalkInSource.UpAxis axis)
        {
            Vector3 up = axis == WalkInSource.UpAxis.Y ? Vector3.up : axis == WalkInSource.UpAxis.MinusY ? Vector3.down : axis == WalkInSource.UpAxis.Z ? Vector3.forward : axis == WalkInSource.UpAxis.MinusZ ? Vector3.back : new[] { Vector3.up, Vector3.forward, Vector3.down, Vector3.back }.OrderBy(a => -Mathf.Round(Vector3.Dot(a, v.Up) * 20)).First();
            float hand = Mathf.Sign(Vector3.Dot(Vector3.Cross(v.Up, v.Forward), v.Right));
            var f = v.Forward - up * Vector3.Dot(v.Forward, up);
            if (f.magnitude < .05f)
                f = -Mathf.Sign(Vector3.Dot(v.Forward, up)) * (v.Up - up * Vector3.Dot(v.Up, up));
            v.Forward = f.normalized;
            v.Up = up;
            v.Right = Vector3.Cross(v.Up, v.Forward) * hand;
        }
        public static void Apply(View v, Material m)
        {
            m.SetVector("_Eye", v.Eye);
            m.SetVector("_EyeStart", v.Start);
            m.SetVector("_Right", v.Right);
            m.SetVector("_Up", v.Up);
            m.SetVector("_Forward", v.Forward);
            m.SetFloat("_RayLength", v.Length);
            m.SetVector("_Size", SizeOf(m));
        }
        static Vector4 SizeOf(Material m) => m.HasProperty("_StepSize") && m.GetVector("_StepSize").x > 0 ? m.GetVector("_StepSize") : new Vector4(1920, 1080, 0, 0);

        // ---- conversion ----
        public sealed class Result
        {
            public List<Setting> Settings; public string Walk, Probe, Picture; public string Problem; public int Line;
            /// <summary>What the channels of the place read, and the buffers that have to be drawn for it.</summary>
            public string[] Reads = { "", "", "", "" }; public List<Buffer> Buffers = new List<Buffer>(); public bool ReadsItself; public int Main;
            public sealed class Buffer
            {
                public int Pass; public string Text; public string[] Reads; public List<Setting> Settings;
            }
        }

        /// <summary>Converts without touching the project. A problem comes back as text with a line.</summary>
        public static Result Convert(WalkInSource s)
        {
            var r = new Result();
            if (s.Empty)
            {
                r.Problem = "Paste a shader first.";
                return r;
            }
            try
            {
                var plan = s.Plan();
                r.Settings = plan.Settings;
                r.Reads = plan.ReadsOf(plan.Main);
                r.ReadsItself = plan.ReadsItself;
                r.Main = plan.Main;
                string code = plan.Full(plan.Main);
                string name = Clean(s.title), note = s.Credit + "\nMade with shader walk-in: https://github.com/y0f/shader-walk-in";
                Func<string, UnityShader.Kind, string> write = (where, kind) => plan.Where(plan.Main, () => UnityShader.Write(where + name, code, kind, r.Settings, note, plan.Lines(plan.Main), plan.Kinds(plan.Main)));
                r.Walk = write("Walk-in/", UnityShader.Kind.Walk);
                r.Probe = write("Hidden/Walk-in probe/", UnityShader.Kind.Probe);
                r.Picture = write("Hidden/Walk-in picture/", UnityShader.Kind.Picture);
                foreach (int b in plan.Buffers)
                    r.Buffers.Add(new Result.Buffer { Pass = b, Reads = plan.ReadsOf(b), Settings = plan.SettingsOf(b), Text = plan.Where(b, () => UnityShader.Write("Hidden/Walk-in " + Passes.Names[b].ToLowerInvariant() + "/" + name, plan.Full(b), UnityShader.Kind.Buffer, plan.SettingsOf(b), note, null, plan.Kinds(b))) });
            }
            catch (ShaderException e) { r.Problem = e.Message; r.Line = e.Line; }
            return r;
        }
        public static string Clean(string name)
        {
            name = Regex.Replace(name ?? "", @"[^\w\- ]", "").Trim();
            return name == "" ? "Untitled" : name;
        }
        /// <summary>The first error of a shader that Unity compiled, or null.</summary>
        public static string Error(Shader s) => s == null ? "Unity could not read the shader" : ShaderUtil.GetShaderMessages(s).Where(m => m.severity == UnityEditor.Rendering.ShaderCompilerMessageSeverity.Error).Select(m => m.message + " (line " + m.line + " of the converted shader)").FirstOrDefault();

        /// <summary>Reads title, author, link and licence out of the comments of a pasted shader, where they are still empty.</summary>
        public static void ReadCredits(WalkInSource s)
        {
            string code = s.common + "\n" + s.code + "\n" + string.Join("\n", s.bufferCode);
            var link = Regex.Match(code, @"https?://(?:www\.)?shadertoy\.com/view/\w+");
            if (s.link == "" && link.Success)
                s.link = link.Value;
            var author = Regex.Match(code, @"(?im)^[ \t/*]*(?:created by|author\s*[:=]|by|copyright(?:\s*\(c\)|\s*©)?(?:\s*\d{4})?)\s+([^\r\n*]{2,60}?)(?:\s*[-,/(].*)?\s*$");
            if (s.author == "" && author.Success)
                s.author = author.Groups[1].Value.Trim();
            // read again when another tab was pasted, unless somebody typed it
            if (s.licence == s.foundLicence)
                s.licence = "";
            bool typed = s.licence != "";
            // the strictest first, anywhere in the code
            const string by = @"(?:Attribution|CC[ _-]?BY)[ _-]*";
            foreach (var p in new[] { new[] { by + @"(?:NonCommercial|NC)[ _-]*(?:ShareAlike|SA)", "CC BY-NC-SA" }, new[] { by + @"(?:NonCommercial|NC)[ _-]*(?:NoDeriv\w*|ND)", "CC BY-NC-ND" }, new[] { by + @"(?:NonCommercial|NC)\b", "CC BY-NC" }, new[] { by + @"(?:NoDeriv\w*|ND)\b", "CC BY-ND" }, new[] { by + @"(?:ShareAlike|SA)\b", "CC BY-SA" } })
                if (s.licence == "" && Regex.IsMatch(code, p[0], RegexOptions.IgnoreCase))
                    s.licence = p[1];
            // what allows more only counts at the top: further down it often belongs to one borrowed function
            string top = string.Join("\n", new[] { s.common, s.code }.Select(c => Regex.Match(c, @"\A(?:\s+|//[^\n]*|/\*.*?\*/)*", RegexOptions.Singleline).Value));
            foreach (var p in new[] { new[] { @"\bCC[ -]BY\b|Creative Commons Attribution", "CC BY" }, new[] { @"\bMIT\b", "MIT" }, new[] { @"\bCC0\b|Creative Commons Zero|public domain", "CC0" } })
                if (s.licence == "" && Regex.IsMatch(top, p[0], RegexOptions.IgnoreCase))
                    s.licence = p[1];
            if (s.licence == "" && s.link.Contains("shadertoy.com"))
                s.licence = "CC BY-NC-SA 3.0 (Shadertoy's default, no commercial use)";
            s.foundLicence = typed ? "" : s.licence;
        }

        // ---- files ----
        /// <summary>Writes the shader and its materials next to the source. Values that were chosen in the material stay.</summary>
        public static void Save(WalkInSource s, Material values = null)
        {
            var r = Convert(s);
            if (r.Problem != null)
                throw new ShaderException(r.Line, r.Problem);
            string folder = AssetDatabase.GetAssetPath(s) == "" ? null : Path.GetDirectoryName(AssetDatabase.GetAssetPath(s)).Replace('\\', '/');
            if (folder == null)
            {
                if (!AssetDatabase.IsValidFolder(Folder))
                    AssetDatabase.CreateFolder("Assets", Folder.Substring(7));
                folder = AssetDatabase.GUIDToAssetPath(AssetDatabase.CreateFolder(Folder, Clean(s.title)));
                AssetDatabase.CreateAsset(s, folder + "/" + Path.GetFileName(folder) + ".asset");
            }
            // two shaders must not have the same name, and the folder is unique already
            string name = Path.GetFileName(folder), at = folder + "/" + name;
            Func<string, string> rename = x => Regex.Replace(x, "(?m)^Shader \"(.*/).*\"", q => "Shader \"" + q.Groups[1].Value + name + "\"", RegexOptions.Multiline);
            File.WriteAllText(at + ".shader", rename(r.Walk));
            File.WriteAllText(at + " picture.shader", rename(r.Picture));
            AssetDatabase.ImportAsset(at + ".shader");
            AssetDatabase.ImportAsset(at + " picture.shader");
            s.shader = AssetDatabase.LoadAssetAtPath<Shader>(at + ".shader");
            s.pictureShader = AssetDatabase.LoadAssetAtPath<Shader>(at + " picture.shader");
            string bad = Error(s.shader) ?? Error(s.pictureShader);
            if (bad != null)
                throw new ShaderException(0, bad);
            if (s.material == null)
            {
                s.material = new Material(s.shader);
                AssetDatabase.CreateAsset(s.material, at + ".mat");
            }
            if (s.picture == null)
            {
                s.picture = new Material(s.pictureShader);
                AssetDatabase.CreateAsset(s.picture, at + " picture.mat");
            }
            s.material.shader = s.shader;
            s.picture.shader = s.pictureShader;
            if (values != null)
                s.material.CopyPropertiesFromMaterial(values);
            // the preview of the window runs the clock of the material
            s.material.SetFloat("_TimeSynced", 0);
            s.material.SetFloat("_TimeOffset", s.startTime);
            Textures.Fill(s.material, true, r.Reads);
            SaveBuffers(s, r, at, rename);
            SetCamera(s, r);
            if (values != null)
            {
                // the window keeps working with its own copy
                values.SetFloat("_WorldScale", s.material.GetFloat("_WorldScale"));
                values.SetVector("_BoxMiddle", s.material.GetVector("_BoxMiddle"));
            }
            Match(s.picture, s.material);
            EditorUtility.SetDirty(s);
            AssetDatabase.SaveAssets();
        }
        static void SaveBuffers(WalkInSource s, Result r, string at, Func<string, string> rename)
        {
            s.buffers.RemoveAll(b => r.Buffers.All(x => x.Pass != b.pass));
            foreach (var b in r.Buffers)
            {
                var one = s.buffers.FirstOrDefault(x => x.pass == b.Pass);
                if (one == null)
                    s.buffers.Add(one = new WalkInSource.Buffer { pass = b.Pass });
                string file = at + " " + Passes.Names[b.Pass].ToLowerInvariant();
                File.WriteAllText(file + ".shader", rename(b.Text));
                AssetDatabase.ImportAsset(file + ".shader");
                one.shader = AssetDatabase.LoadAssetAtPath<Shader>(file + ".shader");
                string bad = Error(one.shader);
                if (bad != null)
                    throw new ShaderException(0, Passes.Names[b.Pass] + ": " + bad);
                if (one.material == null)
                    AssetDatabase.CreateAsset(one.material = new Material(one.shader), file + ".mat");
                one.material.shader = one.shader;
                Textures.Fill(one.material, true, b.Reads);
                if (one.front == null)
                    AssetDatabase.CreateAsset(one.front = Buffers.NewTexture(s.BufferSize, s.halfBuffers), file + " 1.renderTexture");
                if (one.back == null)
                    AssetDatabase.CreateAsset(one.back = Buffers.NewTexture(s.BufferSize, s.halfBuffers), file + " 2.renderTexture");
                one.material.SetVector("_StepSize", new Vector4(s.BufferSize.x, s.BufferSize.y, 0, 0));
                foreach (var t in new[] { one.front, one.back })
                    if (t.width != s.BufferSize.x || t.height != s.BufferSize.y || t.format == RenderTextureFormat.ARGBHalf != s.halfBuffers)
                    {
                        t.Release();
                        t.format = s.halfBuffers ? RenderTextureFormat.ARGBHalf : RenderTextureFormat.ARGBFloat;
                        t.width = s.BufferSize.x;
                        t.height = s.BufferSize.y;
                        EditorUtility.SetDirty(t);
                    }
                EditorUtility.SetDirty(one.material);
            }
            s.buffers.Sort((a, b) => a.pass - b.pass);
            if (s.buffers.Count == 0)
            {
                s.material.SetFloat("_Step", 0);
                s.material.SetVector("_StepSize", Vector4.zero);
            }
        }
        /// <summary>The material for a lower resolution has to be the same, also in what gets built in.</summary>
        public static void Match(Material picture, Material material)
        {
            picture.CopyPropertiesFromMaterial(material);
            EditorUtility.SetDirty(picture);
        }
        public static View SetCamera(WalkInSource s, Result r)
        {
            var probe = ShaderUtil.CreateShaderAsset(r.Probe, false);
            try
            {
                string bad = Error(probe);
                if (bad != null)
                    throw new ShaderException(0, bad);
                // the camera of a shader can come out of a buffer, so those have to be drawn first
                using (var b = new Buffers(s, r))
                    for (int i = 0; i < 4; i++)
                        b.Step(s.material, s.startTime);
                var v = Aim(s, probe, s.material);
                Apply(v, s.material);
                Fit(s, v);
                return v;
            }
            finally { Object.DestroyImmediate(probe); }
        }
        /// <summary>Tells the material what it is shown as. The box of a model goes around what the shader's own camera looks at, and shows as much of it as that camera does.</summary>
        static void Fit(WalkInSource s, View v)
        {
            var m = s.material;
            m.SetFloat("_Shape", (int)s.shape);
            bool boxed = m.GetVector("_BoxMiddle") != Vector4.zero;
            if (boxed == (s.shape == WalkInSource.Shape.Model))
                return;
            m.SetFloat("_WorldScale", 1);
            m.SetVector("_BoxMiddle", Vector4.zero);
            if (boxed)
                return;
            float d = MiddleDistance(s.picture, m, v);
            if (d <= 0)
                throw new ShaderException(0, "nothing solid was found in the middle of the picture, so there is nothing to put a box around. Try another second to start at, or show it as a window.");
            m.SetFloat("_WorldScale", 2 * v.Tan * d / ModelSize.y);
            m.SetVector("_BoxMiddle", v.Look * d);
        }
        /// <summary>How far away the things in the middle of the first view are, in units of the shader, or 0 when there is only sky.</summary>
        static float MiddleDistance(Material picture, Material values, View v)
        {
            const int n = 32;
            var m = new Material(picture);
            var rt = RenderTexture.GetTemporary(n, n, 0, RenderTextureFormat.ARGBFloat, RenderTextureReadWrite.Linear);
            var t = new Texture2D(n, n, TextureFormat.RGBAFloat, false, true);
            var old = RenderTexture.active;
            try
            {
                m.CopyPropertiesFromMaterial(values);
                m.SetFloat("_Shape", 0);
                m.SetFloat("_TimeSynced", 1);
                m.SetFloat("_Picture", 1);
                m.SetVector("_PictureSize", new Vector4(n, n, 0, 0));
                m.SetVector("_PictureTan", new Vector4(v.Tan * .3f, v.Tan * .3f, 0, 0));
                m.SetVector("_PictureEye", Vector4.zero);
                var look = new Vector3(Vector3.Dot(v.Look, v.Right), Vector3.Dot(v.Look, v.Up), Vector3.Dot(v.Look, v.Forward));
                m.SetMatrix("_PictureTurn", Matrix4x4.Rotate(Quaternion.Inverse(Quaternion.LookRotation(look, Mathf.Abs(look.y) > .99f ? Vector3.forward : Vector3.up))));
                Graphics.Blit(Texture2D.whiteTexture, rt, m);
                RenderTexture.active = rt;
                t.ReadPixels(new Rect(0, 0, n, n), 0, 0);
                var far = t.GetPixels().Select(c => c.a).Where(a => a > 0).OrderBy(a => a).ToArray();
                return far.Length < n * n / 5 ? 0 : far[far.Length / 2];
            }
            finally { RenderTexture.active = old; RenderTexture.ReleaseTemporary(rt); Object.DestroyImmediate(t); Object.DestroyImmediate(m); }
        }
        public static View Aim(WalkInSource s, Shader probe, Material values)
        {
            var v = FindCamera(probe, values, s.startTime);
            if (v.Flat)
                throw new ShaderException(0, "every pixel looks in the same direction, so there is no 3D camera to replace");
            if (s.level)
                Level(v, s.up);
            return v;
        }

        // ---- scene ----
        /// <summary>The inside of a box, large enough that nobody walks out of it by accident.</summary>
        public static Mesh Box()
        {
            string path = Folder + "/Box.asset";
            var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (mesh != null)
                return mesh;
            if (!AssetDatabase.IsValidFolder(Folder))
                AssetDatabase.CreateFolder("Assets", Folder.Substring(7));
            mesh = NewBox();
            AssetDatabase.CreateAsset(mesh, path);
            return mesh;
        }
        public static Mesh NewBox()
        {
            var g = GameObject.CreatePrimitive(PrimitiveType.Cube);
            var from = g.GetComponent<MeshFilter>().sharedMesh;
            var m = new Mesh { name = "Box", vertices = from.vertices.Select(v => v * BoxSize).ToArray(), triangles = from.triangles };
            m.RecalculateBounds();
            Object.DestroyImmediate(g);
            return m;
        }

        static RenderTexture PictureTexture(string name, int size = PictureSize)
        {
            string path = Folder + "/" + name + ".renderTexture";
            var t = AssetDatabase.LoadAssetAtPath<RenderTexture>(path);
            if (t != null)
                return t;
            t = new RenderTexture(size, size, 0, RenderTextureFormat.ARGBHalf, RenderTextureReadWrite.Linear) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, useMipMap = false };
            AssetDatabase.CreateAsset(t, path);
            return t;
        }

        /// <summary>UdonSharp compiles all scripts together, so one with an error anywhere in the project stops this one as well.</summary>
        static void NeedUdon()
        {
            if (!UdonSharp.UdonSharpProgramAsset.AnyUdonSharpScriptHasError())
                return;
            UdonSharp.Compiler.UdonSharpCompilerV1.CompileSync(new UdonSharp.Compiler.UdonSharpCompileOptions());
            if (UdonSharp.UdonSharpProgramAsset.AnyUdonSharpScriptHasError())
                throw new InvalidOperationException("an UdonSharp script in this project has an error, see the Console. Try again when it is gone. Right after a project is opened for the first time it goes away by itself.");
        }

        /// <summary>Puts the shaders in the open scene as one place, with a floor to stand on and a panel.</summary>
        public static WalkInPlace AddToScene(IList<WalkInSource> sources, bool floor = true, bool panel = true)
        {
            NeedUdon();
            OneOwner(null, sources);
            var root = new GameObject(sources.Count == 1 ? sources[0].title == "" ? "Shader walk-in" : sources[0].title : "Shader walk-in");
            Undo.RegisterCreatedObjectUndo(root, "Add shader walk-in");
            var place = root.AddUdonSharpComponent<WalkInPlace>();
            var spawn = Object.FindObjectOfType<VRCSceneDescriptor>();
            if (spawn != null && spawn.spawns != null && spawn.spawns.Length > 0 && spawn.spawns[0] != null)
                root.transform.SetPositionAndRotation(spawn.spawns[0].position, Quaternion.Euler(0, spawn.spawns[0].eulerAngles.y, 0));
            bool world = sources[0].shape == WalkInSource.Shape.World;
            OneShape(sources);
            place.places = sources.Select(s => Add(s, root.transform)).ToArray();
            place.picture0 = PictureTexture("Left eye");
            place.picture1 = PictureTexture("Right eye");
            place.questPicture0 = PictureTexture("Left eye, Quest", QuestPictureSize);
            place.questPicture1 = PictureTexture("Right eye, Quest", QuestPictureSize);
            if (floor && world)
            {
                var f = new GameObject("Floor, invisible");
                f.transform.SetParent(root.transform, false);
                var c = f.AddComponent<BoxCollider>();
                c.size = new Vector3(60, .1f, 60);
                c.center = new Vector3(0, -.05f, 0);
            }
            Refresh(place, sources);
            if (panel)
                Panel(place, root.transform);
            UdonSharpEditorUtility.CopyProxyToUdon(place);
            EditorUtility.SetDirty(place);
            EditorSceneManager.MarkSceneDirty(root.scene);
            Selection.activeGameObject = root;
            return place;
        }
        /// <summary>The shaders that come with the package.</summary>
        public static readonly string[] Examples = { "Hall", "Cave", "Lake", "Rain", "Island" };
        public static WalkInSource Example(string name)
        {
            var s = ScriptableObject.CreateInstance<WalkInSource>();
            s.title = name;
            s.author = "y0f";
            s.licence = "MPL-2.0";
            Func<string, string> read = file => File.Exists(file = Path.GetFullPath("Packages/io.github.y0f.shader-walk-in/Editor/Examples/" + file + ".glsl")) ? File.ReadAllText(file) : "";
            s.code = read(name);
            s.common = read(name + " common");
            s.bufferCode[0] = read(name + " buffer A");
            s.halfBuffers = s.bufferCode[0] != "";
            return s;
        }

        /// <summary>A new scene with the VRChat world prefab and the three examples as one place.</summary>
        public static WalkInPlace DemoScene()
        {
            NeedUdon();
            var sources = new List<WalkInSource>();
            foreach (var name in Examples.Take(3))
            {
                // examples that were made before are used again
                var made = AssetDatabase.LoadAssetAtPath<WalkInSource>(Folder + "/" + name + "/" + name + ".asset");
                if (made == null)
                {
                    made = Example(name);
                    Save(made);
                }
                sources.Add(made);
            }
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene);
            var world = AssetDatabase.FindAssets("VRCWorld t:prefab").Select(AssetDatabase.GUIDToAssetPath).FirstOrDefault(p => Path.GetFileName(p) == "VRCWorld.prefab");
            if (world == null)
                throw new InvalidOperationException("the prefab VRCWorld of the VRChat SDK was not found");
            PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(world));
            var place = AddToScene(sources);
            AddPreset(place);
            return place;
        }

        /// <summary>The camera of the shader is at the height of the eyes of someone who stands on the floor.</summary>
        const float EyeHeight = 1.6f;
        static readonly Vector3 WindowSize = new Vector3(1.92f, 1.08f, .05f), ModelSize = new Vector3(.8f, .5f, .8f);
        static void OneShape(IEnumerable<WalkInSource> sources)
        {
            if (sources.Select(s => s.shape).Distinct().Count() > 1)
                throw new InvalidOperationException("the shaders of one place have to be shown in the same way: all as the world, all as a window or all as a model.");
        }
        /// <summary>The box that a shader is drawn on, with its size and place in the scene.</summary>
        static void Stand(MeshRenderer r, WalkInSource s)
        {
            bool world = s.shape == WalkInSource.Shape.World;
            r.GetComponent<MeshFilter>().sharedMesh = world ? Box() : Resources.GetBuiltinResource<Mesh>("Cube.fbx");
            r.transform.localPosition = world ? new Vector3(0, EyeHeight, 0) : s.shape == WalkInSource.Shape.Window ? new Vector3(0, 1.5f, 2) : new Vector3(0, 1.1f, 1.2f);
            r.transform.localScale = world ? Vector3.one : s.shape == WalkInSource.Shape.Window ? WindowSize : ModelSize;
        }
        static MeshRenderer Add(WalkInSource s, Transform root)
        {
            var g = new GameObject(s.title == "" ? "Shader" : s.title);
            g.transform.SetParent(root, false);
            g.AddComponent<MeshFilter>();
            var r = g.AddComponent<MeshRenderer>();
            Stand(r, s);
            r.sharedMaterial = s.material;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            r.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
            r.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
            return r;
        }

        /// <summary>Tells the script which buffers to draw, and which channel reads which one.</summary>
        static void RefreshBuffers(WalkInPlace p, IList<WalkInSource> sources)
        {
            var place = new List<int>();
            var all = new List<WalkInSource.Buffer>();
            var reads = new List<int>();
            p.placeReads = Enumerable.Repeat(-1, sources.Count * 4).ToArray();
            for (int i = 0; i < sources.Count; i++)
            {
                if (sources[i].buffers.Count == 0)
                    continue;
                var plan = sources[i].Plan();
                int first = all.Count;
                Func<int, int, int> find = (pass, channel) => { int b = plan.BufferAt(pass, channel), at = sources[i].buffers.FindIndex(x => x.pass == b); return b == 0 || at < 0 ? -1 : first + at; };
                foreach (var b in sources[i].buffers)
                {
                    place.Add(i);
                    all.Add(b);
                    for (int c = 0; c < 4; c++)
                        reads.Add(find(b.pass, c));
                }
                for (int c = 0; c < 4; c++)
                    p.placeReads[i * 4 + c] = find(plan.Main, c);
            }
            p.bufferPlaces = place.ToArray();
            p.bufferMaterials = all.Select(b => b.material).ToArray();
            p.bufferFront = all.Select(b => b.front).ToArray();
            p.bufferBack = all.Select(b => b.back).ToArray();
            p.bufferReads = reads.ToArray();
        }

        /// <summary>Copies the settings of the materials into the script, so that they can be changed in the world. Returns whether the settings are other ones than before. Presets do not fit then, and are removed.</summary>
        public static bool Refresh(WalkInPlace p, IList<WalkInSource> sources)
        {
            var names = new List<string>();
            var props = new List<string>();
            var places = new List<int>();
            var parts = new List<int>();
            var kinds = new List<int>();
            var min = new List<float>();
            var max = new List<float>();
            var start = new List<float>();
            for (int i = 0; i < sources.Count; i++)
                foreach (var s in sources[i].FindSettings().Where(x => x.Live))
                {
                    var m = sources[i].material;
                    string label = UnityShader.Label(s.Name);
                    if (!m.HasProperty(s.Property))
                        continue;
                    int n = s.Type.StartsWith("vec") ? s.Type[3] - '0' : 1;
                    if (s.Color)
                        n = 3;
                    for (int k = 0; k < n; k++)
                    {
                        float v = n == 1 ? m.GetFloat(s.Property) : s.Color ? m.GetColor(s.Property)[k] : m.GetVector(s.Property)[k];
                        names.Add(n == 1 ? label : label + " " + (s.Color ? new[] { "red", "green", "blue" }[k] : "xyzw".Substring(k, 1)));
                        props.Add(s.Property);
                        places.Add(i);
                        parts.Add(n == 1 ? -1 : k);
                        kinds.Add(s.Color ? 3 : s.Type == "bool" ? 2 : s.Type == "int" ? 1 : 0);
                        min.Add(s.Color || s.Type == "bool" ? 0 : Mathf.Min((float)s.Min, v));
                        max.Add(s.Color || s.Type == "bool" ? 1 : Mathf.Max((float)s.Max, v));
                        start.Add(v);
                    }
                }
            foreach (var s in sources)
                Match(s.picture, s.material);
            bool changed = !props.SequenceEqual(p.rowProperties) || !places.SequenceEqual(p.rowPlaces) || !parts.SequenceEqual(p.rowParts);
            if (changed)
                p.presets = new float[0];
            p.rowsKey = props.Select((x, i) => x + places[i] + "," + parts[i]).Aggregate(17, (h, x) => x.Aggregate(h, (k, c) => unchecked(k * 31 + c)));
            // a box covers a part of the view, so drawing the whole view first would cost more
            p.pictureMaterials = sources.Select(s => s.shape == WalkInSource.Shape.World ? s.picture : null).ToArray();
            p.credits = sources.Select(s => s.Credit).ToArray();
            RefreshBuffers(p, sources);
            p.rowNames = names.ToArray();
            p.rowProperties = props.ToArray();
            p.rowPlaces = places.ToArray();
            p.rowParts = parts.ToArray();
            p.rowKinds = kinds.ToArray();
            p.rowMin = min.ToArray();
            p.rowMax = max.ToArray();
            p.rowStart = start.ToArray();
            return changed;
        }
        /// <summary>For undo. UdonSharp keeps the values of a script twice, and both have to go back.</summary>
        public static void Record(WalkInPlace p, string what)
        {
            Undo.RegisterCompleteObjectUndo(p, what);
            var udon = UdonSharpEditorUtility.GetBackingUdonBehaviour(p);
            if (udon != null)
                Undo.RegisterCompleteObjectUndo(udon, what);
        }
        /// <summary>Two places would draw into the same textures at different times.</summary>
        static void OneOwner(WalkInPlace p, IEnumerable<WalkInSource> sources)
        {
            var twice = sources.FirstOrDefault(s => s.buffers.Count > 0 && Object.FindObjectsOfType<WalkInPlace>().Any(o => o != p && o.places.Any(r => r != null && r.sharedMaterial == s.material)));
            if (twice != null)
                throw new InvalidOperationException(twice.title + " is in the scene already. A shader with buffers can only be in one place: delete that one first.");
        }
        /// <summary>Brings the places of the open scenes that use a source in line with it, after it was saved.</summary>
        public static void RefreshScene(WalkInSource s)
        {
            foreach (var p in Object.FindObjectsOfType<WalkInPlace>().Where(p => p.places.Any(r => r != null && r.sharedMaterial == s.material)))
            {
                var all = SourcesOf(p);
                if (all.Any(x => x == null))
                    continue;
                Record(p, "Refresh shader");
                for (int i = 0; i < all.Count; i++)
                    if (all[i] == s && (p.places[i].GetComponent<MeshFilter>().sharedMesh.name == "Box") != (s.shape == WalkInSource.Shape.World))
                        Stand(p.places[i], s);
                Refresh(p, all);
                UdonSharpEditorUtility.CopyProxyToUdon(p);
                EditorUtility.SetDirty(p);
                EditorSceneManager.MarkSceneDirty(p.gameObject.scene);
            }
        }
        /// <summary>Adds a shader to a place that is already in the scene.</summary>
        public static void Extend(WalkInPlace p, List<WalkInSource> sources, WalkInSource extra)
        {
            NeedUdon();
            OneOwner(p, new[] { extra });
            Record(p, "Add shader");
            sources.Add(extra);
            OneShape(sources);
            var added = Add(extra, p.transform);
            if (extra.shape != WalkInSource.Shape.World)
            {
                var first = p.places[0].transform;
                added.transform.SetPositionAndRotation(first.position, first.rotation);
                added.transform.localScale = first.localScale;
            }
            Undo.RegisterCreatedObjectUndo(added.gameObject, "Add shader");
            p.places = p.places.Concat(new[] { added }).ToArray();
            Refresh(p, sources);
            UdonSharpEditorUtility.CopyProxyToUdon(p);
            EditorUtility.SetDirty(p);
            EditorSceneManager.MarkSceneDirty(p.gameObject.scene);
        }
        /// <summary>The sources of the materials that a place uses.</summary>
        public static List<WalkInSource> SourcesOf(WalkInPlace p)
        {
            var all = AssetDatabase.FindAssets("t:WalkInSource").Select(g => AssetDatabase.LoadAssetAtPath<WalkInSource>(AssetDatabase.GUIDToAssetPath(g))).ToList();
            return p.places.Select(r => all.FirstOrDefault(s => r != null && s.material == r.sharedMaterial)).ToList();
        }
        /// <summary>Keeps the current values of the materials as a look that can be chosen in the world.</summary>
        public static void AddPreset(WalkInPlace p)
        {
            var s = SourcesOf(p);
            if (s.Any(x => x == null))
                throw new InvalidOperationException("a shader of this place was not made with shader walk-in");
            var start = p.rowStart;
            bool changed = Refresh(p, s);
            var now = p.rowStart;
            if (!changed)
                p.rowStart = start;
            p.presets = p.presets.Concat(now).ToArray();
            UdonSharpEditorUtility.CopyProxyToUdon(p);
            EditorUtility.SetDirty(p);
        }

        // ---- panel ----
        static readonly Color Ink = new Color(.09f, .08f, .13f), Paper = new Color(.96f, .95f, 1), Accent = new Color(.72f, .64f, 1);
        static RectTransform Box(string name, Transform parent, float x, float y, float w, float h)
        {
            var r = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
            r.SetParent(parent, false);
            r.anchorMin = r.anchorMax = r.pivot = new Vector2(0, 1);
            r.anchoredPosition = new Vector2(x, -y);
            r.sizeDelta = new Vector2(w, h);
            return r;
        }
        static Text Write(string name, Transform parent, float x, float y, float w, float h, int size, TextAnchor anchor = TextAnchor.MiddleLeft, string text = "")
        {
            var t = Box(name, parent, x, y, w, h).gameObject.AddComponent<Text>();
            t.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            t.fontSize = size;
            t.color = Paper;
            t.alignment = anchor;
            t.text = text;
            t.raycastTarget = false;
            t.horizontalOverflow = HorizontalWrapMode.Wrap;
            t.verticalOverflow = VerticalWrapMode.Truncate;
            return t;
        }
        static Image Fill(RectTransform r, Color c)
        {
            var i = r.gameObject.AddComponent<Image>();
            i.color = c;
            return i;
        }

        /// <summary>A panel in the world: the quality for the visitor, and the look of the shader for everybody.</summary>
        public static GameObject Panel(WalkInPlace p, Transform parent, int rows = 6)
        {
            const float w = 800, row = 92;
            float h = 130 + rows * row + 190;
            var canvas = new GameObject("Panel", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster), typeof(VRCUiShape));
            canvas.layer = 0;
            var rect = canvas.GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            rect.sizeDelta = new Vector2(w, h);
            rect.localScale = Vector3.one * .001f;
            rect.localPosition = new Vector3(-1.4f, 1.35f, 1.2f);
            rect.localRotation = Quaternion.Euler(0, -48, 0);
            canvas.GetComponent<Canvas>().renderMode = RenderMode.WorldSpace;
            canvas.GetComponent<CanvasScaler>().dynamicPixelsPerUnit = 2;
            var hit = canvas.GetComponent<BoxCollider>();
            if (hit == null)
                hit = canvas.AddComponent<BoxCollider>();
            hit.isTrigger = true;
            hit.size = new Vector3(w, h, 1);
            var back = Box("Background", rect, 0, 0, w, h);
            Fill(back, Ink);
            var udon = UdonSharpEditorUtility.GetBackingUdonBehaviour(p);
            UnityAction<string> send = udon.SendCustomEvent;
            p.title = Write("Title", back, 40, 26, 560, 60, 38);
            p.pageText = Write("Page", back, 600, 26, 160, 60, 28, TextAnchor.MiddleRight);
            var sliders = new List<Slider>();
            var labels = new List<Text>();
            for (int i = 0; i < rows; i++)
            {
                float y = 110 + i * row;
                labels.Add(Write("Label " + (i + 1), back, 40, y, w - 80, 40, 26));
                var r = Box("Slider " + (i + 1), back, 40, y + 42, w - 80, 36);
                var s = r.gameObject.AddComponent<Slider>();
                // a laser has to hit the row, not the thin line in it
                Fill(r, Color.clear).raycastPadding = new Vector4(0, -8, 0, -16);
                var line = Box("Line", r, 0, 13, w - 80, 10);
                Fill(line, new Color(1, 1, 1, .18f));
                var area = Box("Area", r, 0, 0, w - 80, 36);
                area.anchorMin = Vector2.zero;
                area.anchorMax = Vector2.one;
                area.offsetMin = new Vector2(18, 0);
                area.offsetMax = new Vector2(-18, 0);
                var fill = Box("Fill", area, 0, 0, 0, 0);
                Fill(fill, Accent);
                fill.anchorMin = new Vector2(0, .36f);
                fill.anchorMax = new Vector2(1, .64f);
                fill.offsetMin = new Vector2(-18, 0);
                fill.offsetMax = Vector2.zero;
                var knob = Box("Knob", area, 0, 0, 36, 0);
                knob.pivot = new Vector2(.5f, .5f);
                knob.anchorMin = Vector2.zero;
                knob.anchorMax = new Vector2(0, 1);
                knob.sizeDelta = new Vector2(36, 0);
                knob.anchoredPosition = Vector2.zero;
                s.targetGraphic = Fill(knob, Paper);
                s.fillRect = fill;
                s.handleRect = knob;
                var nav = s.navigation;
                nav.mode = Navigation.Mode.None;
                s.navigation = nav;
                UnityEventTools.AddStringPersistentListener(s.onValueChanged, send, "_Moved");
                sliders.Add(s);
            }
            float foot = 118 + rows * row;
            string[] names = { "More", "Next shader", "Next look", "Reset" }, events = { "_NextPage", "_NextShader", "_NextPreset", "_Reset" };
            for (int i = 0; i < 4; i++)
            {
                var b = Box(names[i], back, 40 + i * 183, foot, 171, 62);
                var button = b.gameObject.AddComponent<Button>();
                button.targetGraphic = Fill(b, new Color(1, 1, 1, .14f));
                var nav = button.navigation;
                nav.mode = Navigation.Mode.None;
                button.navigation = nav;
                UnityEventTools.AddStringPersistentListener(button.onClick, send, events[i]);
                Write("Text", b, 0, 0, 171, 62, 25, TextAnchor.MiddleCenter, names[i]);
                if (i == 1)
                    p.nextShader = b.gameObject;
                if (i == 2)
                    p.nextLook = b.gameObject;
            }
            p.credit = Write("Credit", back, 40, foot + 74, w - 80, 84, 19);
            p.status = Write("Status", back, 40, foot + 156, w - 80, 30, 18);
            p.sliders = sliders.ToArray();
            p.labels = labels.ToArray();
            foreach (var g in canvas.GetComponentsInChildren<Transform>(true))
                g.gameObject.layer = 0;
            return canvas;
        }

        // ---- speed ----
        /// <summary>Milliseconds for one step of the buffers that a material of the project needs.</summary>
        public static float MeasureBuffers(Material m)
        {
            var s = AssetDatabase.FindAssets("t:WalkInSource").Select(g => AssetDatabase.LoadAssetAtPath<WalkInSource>(AssetDatabase.GUIDToAssetPath(g))).FirstOrDefault(x => x.material == m);
            if (s == null || s.buffers.Count == 0)
                return 0;
            // the source can have been changed without saving it
            var r = Convert(s);
            if (r.Problem != null || r.Buffers.Any(b => s.buffers.All(x => x.pass != b.Pass)))
                return 0;
            using (var b = new Buffers(s, r))
                return b.Measure(m, s.startTime);
        }
        /// <summary>Milliseconds that this graphics card needs for one frame of a Quest 3 at full resolution, both eyes together. The slowest of four directions.</summary>
        public static float Measure(Material m, float time = 0)
        {
            const int w = 2064, h = 2208;
            var rt = RenderTexture.GetTemporary(w, h, 32, RenderTextureFormat.ARGB32);
            var pixel = new Texture2D(1, 1, TextureFormat.RGBA32, false);
            var box = NewBox();
            var copy = new Material(m);
            copy.SetFloat("_Shape", 0); // a box is at its heaviest when it fills the view
            copy.SetFloat("_TimeSynced", 1);
            copy.SetFloat("_TimeOffset", time);
            var proj = Matrix4x4.Perspective(96, (float)w / h, .05f, 1000);
            Func<int, Quaternion, double> draw = (times, turn) => { var b = new UnityEngine.Rendering.CommandBuffer(); b.SetRenderTarget(rt); b.SetViewProjectionMatrices(Matrix4x4.Scale(new Vector3(1, 1, -1)) * Matrix4x4.Rotate(Quaternion.Inverse(turn)), proj); b.SetGlobalVector("_WorldSpaceCameraPos", Vector3.zero); for (int i = 0; i < times; i++) { b.ClearRenderTarget(true, true, Color.black); b.DrawMesh(box, Matrix4x4.identity, copy, 0, 0); } var c = System.Diagnostics.Stopwatch.StartNew(); Graphics.ExecuteCommandBuffer(b); var old = RenderTexture.active; RenderTexture.active = rt; pixel.ReadPixels(new Rect(0, 0, 1, 1), 0, 0); RenderTexture.active = old; b.Release(); return c.Elapsed.TotalMilliseconds / times; };
            // otherwise this measures the placeholder that Unity draws while it compiles
            bool later = ShaderUtil.allowAsyncCompilation;
            ShaderUtil.allowAsyncCompilation = false;
            try
            {
                draw(1, Quaternion.identity);
                double worst = 0;
                for (int i = 0; i < 4; i++)
                {
                    var turn = Quaternion.Euler(0, i * 90, 0);
                    draw(1, turn);
                    worst = Math.Max(worst, Math.Min(draw(4, turn), draw(4, turn)));
                }
                return (float)worst * 2;
            }
            finally { ShaderUtil.allowAsyncCompilation = later; RenderTexture.ReleaseTemporary(rt); Object.DestroyImmediate(pixel); Object.DestroyImmediate(box); Object.DestroyImmediate(copy); }
        }
    }
}
