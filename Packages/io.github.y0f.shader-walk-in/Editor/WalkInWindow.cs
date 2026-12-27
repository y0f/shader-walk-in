using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace WalkIn
{
    /// <summary>Paste a shader on the left, look around in it on the right.</summary>
    public sealed class WalkInWindow : EditorWindow
    {
        Buffers buffers; float untilStep; [SerializeField] int tab; [SerializeField] WalkInSource source; [SerializeField] string kept = ""; Builder.Result result; Shader walk, probe; Material material; Builder.View view; PreviewRenderUtility preview; Mesh box; MaterialEditor inspector;
        string problem = ""; Vector2 scroll, codeScroll; Vector3 at; Vector2 turn; double last; float time, milliseconds = -1; bool playing = true, floor = true, panel = true, byHand; List<KeyValuePair<string, int>> vectors; readonly HashSet<KeyCode> held = new HashSet<KeyCode>();

        [MenuItem("Tools/Shader walk-in/Open", priority = 0)] public static void Open() => Open(null);
        [MenuItem("Tools/Shader walk-in/Make a demo scene", priority = 1)]
        static void Demo()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                return;
            try
            {
                Builder.DemoScene();
            }
            catch (System.InvalidOperationException e) { EditorUtility.DisplayDialog("Shader walk-in", e.Message, "OK"); }
        }
        public static void Open(WalkInSource s)
        {
            var w = GetWindow<WalkInWindow>("Shader walk-in");
            w.minSize = new Vector2(820, 520);
            w.Clear();
            w.kept = w.problem = "";
            w.tab = 0;
            w.source = s != null ? s : CreateInstance<WalkInSource>();
            if (s != null)
                w.Convert();
        }

        void OnEnable()
        {
            wantsMouseMove = false;
            EditorApplication.update += Tick;
            if (source == null)
                source = CreateInstance<WalkInSource>();
            if (!source.Empty)
                Convert();
            // the values that were chosen before Unity loaded the scripts again
            if (material != null && kept != "")
            {
                EditorJsonUtility.FromJsonOverwrite(kept, material);
                material.shader = walk;
                material.hideFlags = HideFlags.HideAndDontSave;
                Textures.Fill(material, false, result.Reads);
                Builder.Apply(view, material);
            }
        }
        void OnDisable()
        {
            EditorApplication.update -= Tick;
            kept = material != null ? EditorJsonUtility.ToJson(material) : "";
            Clear();
            if (preview != null)
            {
                preview.Cleanup();
                preview = null;
            }
            if (box != null)
                DestroyImmediate(box);
        }
        void Clear()
        {
            buffers?.Dispose();
            buffers = null;
            if (inspector != null)
                DestroyImmediate(inspector);
            if (material != null)
                DestroyImmediate(material);
            if (walk != null)
                DestroyImmediate(walk);
            if (probe != null)
                DestroyImmediate(probe);
            inspector = null;
            material = null;
            walk = probe = null;
        }
        void Tick()
        {
            if (material == null)
                return;
            float d = Mathf.Min(.1f, (float)(EditorApplication.timeSinceStartup - last));
            last = EditorApplication.timeSinceStartup;
            bool redraw = playing;
            if (playing)
            {
                time += d * material.GetFloat("_TimeSpeed");
                untilStep -= d;
                if (untilStep <= 0)
                {
                    untilStep = Mathf.Max(untilStep + 1 / 60f, 0);
                    buffers?.Step(material, source.startTime + time);
                }
            }
            var go = Vector3.zero;
            if (held.Contains(KeyCode.W))
                go.z++;
            if (held.Contains(KeyCode.S))
                go.z--;
            if (held.Contains(KeyCode.D))
                go.x++;
            if (held.Contains(KeyCode.A))
                go.x--;
            if (held.Contains(KeyCode.E))
                go.y++;
            if (held.Contains(KeyCode.Q))
                go.y--;
            if (go != Vector3.zero)
            {
                at += Quaternion.Euler(turn.y, turn.x, 0) * go * d * 2.5f;
                redraw = true;
            }
            if (redraw)
                Repaint();
        }

        /// <summary>Converts the code and compiles it in memory. Nothing is written to the project yet.</summary>
        public void Convert()
        {
            var old = material != null ? new Material(material) : source.material != null ? new Material(source.material) : null;
            Clear();
            problem = "";
            milliseconds = -1;
            result = Builder.Convert(source);
            if (result.Problem != null)
            {
                Fail(result.Problem, result.Line);
                return;
            }
            try
            {
                EditorUtility.DisplayProgressBar("Shader walk-in", "Compiling. A large shader takes a while.", .5f);
                walk = ShaderUtil.CreateShaderAsset(result.Walk, false);
                probe = ShaderUtil.CreateShaderAsset(result.Probe, false);
                string bad = Builder.Error(walk) ?? Builder.Error(probe);
                if (bad != null)
                {
                    Fail(bad, 0);
                    Clear();
                    return;
                }
                material = new Material(walk) { hideFlags = HideFlags.HideAndDontSave };
                if (old != null)
                {
                    var fresh = new Material(walk);
                    material.CopyPropertiesFromMaterial(old);
                    material.shader = walk;
                    DestroyImmediate(fresh);
                }
                Textures.Fill(material, false, result.Reads);
                material.SetFloat("_Step", 0);
                material.SetVector("_StepSize", Vector4.zero);
                buffers = new Buffers(result, source);
                for (int i = 0; i < 4; i++)
                    buffers.Step(material, source.startTime);
                Aim();
                inspector = (MaterialEditor)Editor.CreateEditor(material, typeof(MaterialEditor));
                last = EditorApplication.timeSinceStartup;
            }
            catch (ShaderException e) { Fail(e.Message, e.Line); Clear(); }
            finally { EditorUtility.ClearProgressBar(); if (old != null) DestroyImmediate(old); }
        }
        void Aim()
        {
            view = Builder.Aim(source, probe, material);
            Builder.Apply(view, material);
        }
        void Fail(string what, int where)
        {
            problem = what;
            byHand |= what.Contains("no camera ray");
            try
            {
                vectors = Passes.Vectors(source.common, HandPass == 0 ? source.code : source.bufferCode[HandPass - 1]);
            }
            catch (ShaderException) { vectors = null; }
        }

        void OnGUI()
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                using (new EditorGUILayout.VerticalScope(GUILayout.Width(Mathf.Clamp(position.width * .42f, 360, 560))))
                    Left();
                using (new EditorGUILayout.VerticalScope())
                    Right();
            }
        }

        /// <summary>Whether almost nothing of the old text is left at the start and the end.</summary>
        public static bool Another(string old, string now)
        {
            int most = Mathf.Min(old.Length, now.Length), a = 0, b = 0;
            if (old.Trim().Length < 40 || now.Trim().Length < 40)
                return false;
            while (a < most && old[a] == now[a])
                a++;
            while (b < most - a && old[old.Length - 1 - b] == now[now.Length - 1 - b])
                b++;
            return a + b < old.Length * .3f;
        }

        void Left()
        {
            EditorGUIUtility.labelWidth = 200;
            scroll = EditorGUILayout.BeginScrollView(scroll);
            GUILayout.Label("GLSL of a shader, for example from Shadertoy", EditorStyles.boldLabel);
            int next = GUILayout.Toolbar(tab, Enumerable.Range(0, 6).Select(i => new GUIContent(Tabs[i] + (Filled(i) ? " *" : ""), i == 1 ? "Code that goes in front of every pass" : i > 1 ? "Only for shaders with several passes" : "")).ToArray());
            if (next != tab)
            {
                tab = next;
                GUIUtility.keyboardControl = 0;
            }
            codeScroll = EditorGUILayout.BeginScrollView(codeScroll, GUILayout.Height(190));
            EditorGUI.BeginChangeCheck();
            string code = EditorGUILayout.TextArea(Code, GUILayout.ExpandHeight(true));
            if (EditorGUI.EndChangeCheck())
            {
                bool pasted = code.Length > Code.Length + 40;
                // in the other tabs it can also be a new version of one pass
                if (Another(Code, code) && (tab == 0 || !Enumerable.Range(0, 6).Any(i => i != tab && Filled(i)) || EditorUtility.DisplayDialog("Shader walk-in", "Does this text belong to another shader?", "Yes, start a new one", "No, only this tab changes")))
                {
                    // another shader gets settings, credits and files of its own
                    Clear();
                    result = null;
                    problem = "";
                    source = CreateInstance<WalkInSource>();
                    pasted = true;
                }
                Undo.RecordObject(source, "Edit shader");
                Code = code;
                EditorUtility.SetDirty(source);
                if (pasted)
                    Builder.ReadCredits(source);
            }
            EditorGUILayout.EndScrollView();
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("Convert", GUILayout.Height(30)))
                    Convert();
                int example = EditorGUILayout.Popup(-1, Builder.Examples, GUILayout.Width(20), GUILayout.Height(30));
                if (example >= 0)
                {
                    Open(Builder.Example(Builder.Examples[example]));
                    GUIUtility.ExitGUI();
                }
            }
            if (problem != "")
                EditorGUILayout.HelpBox(problem, MessageType.Error);
            GUILayout.Space(6);
            GUILayout.Label("Credits, kept with the shader and shown in the world", EditorStyles.boldLabel);
            EditorGUI.BeginChangeCheck();
            source.title = EditorGUILayout.TextField("Title", source.title);
            source.author = EditorGUILayout.TextField("Author", source.author);
            source.link = EditorGUILayout.TextField("Link", source.link);
            source.licence = EditorGUILayout.TextField("Licence", source.licence);
            if (EditorGUI.EndChangeCheck())
                EditorUtility.SetDirty(source);
            if (source.licence.Contains("NC") || source.licence == "" && !source.Empty)
                EditorGUILayout.HelpBox(source.licence == "" ? "No licence was found. Without one you may not publish it unless the author agrees." : "This licence does not allow commercial use, such as a world that earns money.", MessageType.Warning);
            if (result != null && result.ReadsItself)
                EditorGUILayout.HelpBox(Passes.Names[result.Main] + " mixes with its own last picture. That picture cannot follow a head, so the channel stays black. Some shaders look grainy or dark without it.", MessageType.Info);
            CameraPart();
            if (result != null && result.Settings != null)
                BuiltIn();
            Channels();
            if (inspector != null)
            {
                GUILayout.Space(6);
                GUILayout.Label("Settings", EditorStyles.boldLabel);
                Properties();
            }
            EditorGUILayout.EndScrollView();
            EditorGUIUtility.labelWidth = 0;
        }

        // the window runs the clock itself, and there is nothing to fade to
        static readonly string[] Own = { "_TimeOffset", "_Fade", "_FadeFlip" };
        /// <summary>One by one: MaterialEditor.PropertiesGUI expects an inspector around it and draws over the rest of the window.</summary>
        void Properties()
        {
            float label = EditorGUIUtility.labelWidth;
            EditorGUI.BeginChangeCheck();
            foreach (var p in MaterialEditor.GetMaterialProperties(new Object[] { material }))
                if ((p.flags & (MaterialProperty.PropFlags.HideInInspector | MaterialProperty.PropFlags.PerRendererData)) == 0)
                    if (!Own.Contains(p.name))
                        inspector.ShaderProperty(p, new GUIContent(p.displayName, p.displayName));
            if (EditorGUI.EndChangeCheck())
                Repaint();
            EditorGUIUtility.labelWidth = label;
        }

        /// <summary>The pass in which a camera is set by hand.</summary>
        int HandPass => source.cameraLine > 0 ? source.cameraPass : source.walkIn >= 0 ? source.walkIn : Mathf.Max(0, tab - 1);
        void CameraPart()
        {
            GUILayout.Space(6);
            GUILayout.Label("Camera", EditorStyles.boldLabel);
            EditorGUI.BeginChangeCheck();
            source.startTime = EditorGUILayout.FloatField(new GUIContent("Start at second", "You start where the shader's own camera is at that moment."), source.startTime);
            source.level = EditorGUILayout.Toggle(new GUIContent("Level horizon", "Keeps the ground level when the shader's camera looks up, down or tilts."), source.level);
            if (source.level)
                source.up = (WalkInSource.UpAxis)EditorGUILayout.EnumPopup("Up in the shader", source.up);
            if (EditorGUI.EndChangeCheck() && material != null)
            {
                EditorUtility.SetDirty(source);
                try
                {
                    Aim();
                }
                catch (ShaderException e) { Fail(e.Message, 0); }
            }
            if (view != null && view.Moves && material != null)
                EditorGUILayout.HelpBox("This camera moves by itself. You stand still, unless you turn on 'Ride along' in the settings. That can make people sick.", MessageType.Info);
            byHand = EditorGUILayout.Foldout(byHand || source.cameraLine > 0, "Set the camera by hand", true);
            if (!byHand && source.cameraLine > 0)
            {
                source.cameraLine = 0;
                source.cameraDirection = source.cameraPosition = "";
            }
            if (!byHand)
                return;
            EditorGUILayout.HelpBox("For when the camera is not found. Give the variable with the position of the camera, the one with the direction of the ray, and the line after which both are final.", MessageType.None);
            if (source.cameraLine == 0 && source.cameraPass != HandPass)
            {
                source.cameraPass = HandPass;
                vectors = null;
            }
            if (Enumerable.Range(2, 4).Any(Filled))
                EditorGUILayout.LabelField(new GUIContent("Pass", "The tab that is open, or the pass chosen under 'Walk around in'. Close and open 'Set the camera by hand' to change it."), new GUIContent(Passes.Names[source.cameraPass]));
            source.cameraPosition = Pick("Position", source.cameraPosition, false);
            source.cameraDirection = Pick("Direction", source.cameraDirection, true);
            source.cameraLine = EditorGUILayout.IntField("After line", source.cameraLine);
        }
        string Pick(string label, string now, bool setLine)
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                now = EditorGUILayout.TextField(label, now);
                if (vectors == null || vectors.Count == 0)
                    return now;
                int i = EditorGUILayout.Popup(-1, vectors.Select(v => v.Key + "  (line " + v.Value + ")").ToArray(), GUILayout.Width(34));
                if (i < 0)
                    return now;
                if (setLine || source.cameraLine < vectors[i].Value)
                    source.cameraLine = Mathf.Max(source.cameraLine, vectors[i].Value);
                return vectors[i].Key;
            }
        }

        static readonly string[] Tabs = { "Image", "Common", "A", "B", "C", "D" };
        bool Filled(int t) => !string.IsNullOrWhiteSpace(t == 0 ? source.code : t == 1 ? source.common : source.bufferCode[t - 2]);
        string Code
        {
            get => (tab == 0 ? source.code : tab == 1 ? source.common : source.bufferCode[tab - 2]) ?? "";
            set
            {
                if (tab == 0)
                    source.code = value;
                else if (tab == 1)
                    source.common = value;
                else
                    source.bufferCode[tab - 2] = value;
            }
        }

        static readonly string[] Kinds = { "", "2D", "3D", "Cube", Passes.Black, "A", "B", "C", "D" }, KindNames = { "Automatic", "Texture", "3D texture", "Cubemap", "Nothing, black", "Buffer A", "Buffer B", "Buffer C", "Buffer D" };
        /// <summary>What the channels of the tab that is open read.</summary>
        void Channels()
        {
            int pass = tab == 0 ? 0 : tab - 1;
            bool several = Enumerable.Range(2, 4).Any(Filled);
            var used = tab == 1 ? new List<int>() : Enumerable.Range(0, 4).Where(i => System.Text.RegularExpressions.Regex.IsMatch(Code, @"\biChannel" + i + @"\b")).ToList();
            if (used.Count > 0)
            {
                GUILayout.Space(6);
                GUILayout.Label(new GUIContent("Channels of " + Passes.Names[pass], "On Shadertoy these are the four boxes under the code of every tab."), EditorStyles.boldLabel);
            }
            foreach (int i in used)
            {
                bool guess = several && Filled(i + 2);
                var names = KindNames.Select((n, k) => new GUIContent(k == 0 && guess ? "Automatic: " + Passes.Names[i + 1] : n)).ToArray();
                int now = Mathf.Max(0, System.Array.IndexOf(Kinds, source.Reads(pass, i) ?? "")), next = EditorGUILayout.Popup(new GUIContent("Channel " + i, "Cubemaps and 3D textures look the same in the code. Choose it here when the guess is wrong. Images go in the settings below, those of a buffer in its own material."), now, names);
                if (next == now)
                    continue;
                source.Reads(pass, i) = Kinds[next];
                Changed();
            }
            if (!several)
                return;
            GUILayout.Space(6);
            GUILayout.Label("Passes", EditorStyles.boldLabel);
            int walkIn = EditorGUILayout.Popup(new GUIContent("Walk around in", "What comes after this pass, such as a blur over the finished picture, is left out."), source.walkIn + 1, new[] { new GUIContent(result != null && result.Problem == null ? "Automatic: " + Passes.Names[result.Main] : "Automatic") }.Concat(Passes.Names.Select(n => new GUIContent(n))).ToArray()) - 1;
            if (walkIn != source.walkIn)
            {
                source.walkIn = walkIn;
                Changed();
            }
            EditorGUI.BeginChangeCheck();
            var size = EditorGUILayout.DelayedIntField(new GUIContent("Width of the buffers", "In pixels. Wider is sharper and slower. The height follows, as 16 to 9."), source.bufferSize.x);
            if (EditorGUI.EndChangeCheck())
            {
                source.bufferSize = new Vector2Int(Mathf.Clamp(size, 64, 4096), Mathf.Clamp(size, 64, 4096) * 9 / 16);
                Changed();
            }
            bool half = EditorGUILayout.Toggle(new GUIContent("Buffers in 16 bits", "Faster, and every Quest can smooth them. Shaders that keep large or exact numbers in a buffer need 32 bits."), source.halfBuffers);
            if (half != source.halfBuffers)
            {
                source.halfBuffers = half;
                Changed();
            }
        }
        void Changed()
        {
            EditorUtility.SetDirty(source);
            Convert();
            GUIUtility.ExitGUI();
        }

        void BuiltIn()
        {
            var fixedOnes = result.Settings.Where(s => !s.Live && !s.Type.StartsWith("vec")).ToList();
            if (fixedOnes.Count == 0)
                return;
            GUILayout.Space(6);
            GUILayout.Label(new GUIContent("Built in", "The shader needs these before it runs, so changing one converts it again."), EditorStyles.boldLabel);
            foreach (var s in fixedOnes)
            {
                EditorGUI.BeginChangeCheck();
                var label = new GUIContent(UnityShader.Label(s.Name), s.Note);
                double v = s.Type == "bool" ? (EditorGUILayout.Toggle(label, s.Value[0] != 0) ? 1 : 0) : s.Type == "int" ? EditorGUILayout.DelayedIntField(label, (int)s.Value[0]) : EditorGUILayout.DelayedDoubleField(label, s.Value[0]);
                if (EditorGUI.EndChangeCheck())
                {
                    s.Value = new[] { v };
                    source.Choose(s);
                    EditorUtility.SetDirty(source);
                    Convert();
                    GUIUtility.ExitGUI();
                }
            }
        }

        void Right()
        {
            var r = GUILayoutUtility.GetRect(100, 10000, 100, 10000);
            if (material == null)
            {
                GUI.Box(r, "");
                GUI.Label(r, source.Empty ? "Paste a shader on the left." : "Press Convert.", new GUIStyle(EditorStyles.centeredGreyMiniLabel) { fontSize = 13 });
            }
            else
            {
                Input(r);
                if (Event.current.type == EventType.Repaint)
                    GUI.DrawTexture(r, Render(r), ScaleMode.StretchToFill, false);
            }
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Label("Drag to look, WASD to walk, Q and E for down and up.", EditorStyles.miniLabel);
                GUILayout.FlexibleSpace();
                playing = GUILayout.Toggle(playing, "Play", EditorStyles.miniButton);
                if (GUILayout.Button("Back to start", EditorStyles.miniButton))
                {
                    at = Vector3.zero;
                    turn = Vector2.zero;
                    time = 0;
                    buffers?.Restart();
                }
            }
            using (new EditorGUI.DisabledScope(material == null))
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    if (GUILayout.Button("Measure speed", GUILayout.Width(110)))
                        milliseconds = Builder.Measure(material, source.startTime) + (buffers == null ? 0 : buffers.Measure(material, source.startTime + time));
                    if (milliseconds >= 0)
                        GUILayout.Label(Speed(milliseconds), EditorStyles.wordWrappedMiniLabel);
                }
                using (new EditorGUILayout.HorizontalScope())
                {
                    int shape = EditorGUILayout.Popup((int)source.shape, Shapes, GUILayout.Width(130));
                    if (shape != (int)source.shape)
                    {
                        source.shape = (WalkInSource.Shape)shape;
                        EditorUtility.SetDirty(source);
                    }
                    if (shape == 0)
                        floor = GUILayout.Toggle(floor, "Invisible floor");
                    panel = GUILayout.Toggle(panel, "Settings panel");
                    GUILayout.FlexibleSpace();
                    if (GUILayout.Button("Save", GUILayout.Width(80), GUILayout.Height(28)))
                        Save();
                    if (GUILayout.Button("Put in the scene", GUILayout.Width(150), GUILayout.Height(28)) && Save())
                        Try(() => Builder.AddToScene(new[] { source }, floor, panel));
                    var there = FindObjectOfType<WalkInPlace>();
                    if (there != null && GUILayout.Button(new GUIContent("Add to " + there.name, "Fades between the shaders of one place."), GUILayout.Height(28)) && Save())
                        Try(() => AddTo(there));
                }
            }
            GUILayout.Space(4);
        }
        static readonly GUIContent[] Shapes = { new GUIContent("Whole world", "The shader is everywhere around you."), new GUIContent("Window", "A frame in your own world, with the world of the shader behind it."), new GUIContent("Model in a box", "What the camera of the shader looks at, in a box that you can walk around.") };
        public static string Speed(float ms) => $"{ms:0.0} ms for both eyes of a Quest 3 at full resolution, on this graphics card. " + (ms > 11 ? "Too slow for 90 fps here: lower the resolution or the steps." : ms > 6 ? "Little room left for the rest of the world." : "Fine for this card, slower cards need more.");
        bool Save()
        {
            try
            {
                if (source.title == "")
                    source.title = "Untitled";
                Builder.Save(source, material);
                Builder.RefreshScene(source);
                return true;
            }
            catch (ShaderException e) { Fail(e.Message, e.Line); return false; }
        }
        void Try(System.Action what)
        {
            try
            {
                what();
                problem = "";
            }
            catch (System.InvalidOperationException e) { Fail(e.Message, 0); }
        }
        void AddTo(WalkInPlace there)
        {
            var all = Builder.SourcesOf(there);
            // saving it brought the place up to date
            if (all.Contains(source))
                return;
            if (all.Any(s => s == null))
                throw new System.InvalidOperationException("a shader of that place was not made with shader walk-in");
            Builder.Extend(there, all, source);
        }

        void Input(Rect r)
        {
            int id = GUIUtility.GetControlID(FocusType.Keyboard);
            var e = Event.current;
            if (e.type == EventType.MouseDown && r.Contains(e.mousePosition))
            {
                GUIUtility.hotControl = id;
                GUIUtility.keyboardControl = id;
                e.Use();
            }
            if (e.type == EventType.MouseDrag && GUIUtility.hotControl == id)
            {
                turn.x += e.delta.x * .25f;
                turn.y = Mathf.Clamp(turn.y + e.delta.y * .25f, -89, 89);
                e.Use();
                Repaint();
            }
            if (e.type == EventType.MouseUp && GUIUtility.hotControl == id)
            {
                GUIUtility.hotControl = 0;
                e.Use();
            }
            if (GUIUtility.keyboardControl != id)
            {
                held.Clear();
                return;
            }
            if (e.type == EventType.KeyDown)
            {
                held.Add(e.keyCode);
                e.Use();
            }
            if (e.type == EventType.KeyUp)
            {
                held.Remove(e.keyCode);
                e.Use();
            }
        }
        Texture Render(Rect r)
        {
            if (preview == null)
            {
                preview = new PreviewRenderUtility();
                preview.camera.nearClipPlane = .05f;
                preview.camera.farClipPlane = 1000;
            }
            if (box == null)
                box = Builder.NewBox();
            material.SetFloat("_Shape", 0);
            material.SetFloat("_TimeSynced", 1);
            material.SetFloat("_TimeOffset", source.startTime + time);
            preview.BeginPreview(r, GUIStyle.none);
            preview.cameraFieldOfView = view == null ? 60 : Mathf.Clamp(2 * Mathf.Atan(view.Tan) * Mathf.Rad2Deg, 30, 100);
            preview.camera.transform.SetPositionAndRotation(at, Quaternion.Euler(turn.y, turn.x, 0));
            preview.DrawMesh(box, Matrix4x4.identity, material, 0);
            preview.camera.Render();
            return preview.EndPreview();
        }
    }

    [CustomEditor(typeof(WalkInPlace))]
    sealed class WalkInPlaceEditor : Editor
    {
        public override void OnInspectorGUI()
        {
            if (UdonSharpEditor.UdonSharpGUI.DrawDefaultUdonSharpBehaviourHeader(target))
                return;
            var p = (WalkInPlace)target;
            DrawDefaultInspector();
            GUILayout.Space(8);
            if (GUILayout.Button("Take over the values of the materials"))
            {
                var s = Builder.SourcesOf(p);
                if (s.All(x => x != null))
                {
                    Builder.Record(p, "Take over values");
                    Builder.Refresh(p, s);
                    UdonSharpEditor.UdonSharpEditorUtility.CopyProxyToUdon(p);
                    EditorUtility.SetDirty(p);
                }
            }
            if (GUILayout.Button("Keep the current look as a preset"))
            {
                Builder.Record(p, "Add preset");
                Builder.AddPreset(p);
            }
            int n = p.rowStart.Length;
            if (n > 0 && p.presets.Length > 0)
            {
                EditorGUILayout.LabelField("Presets", (p.presets.Length / n).ToString());
                if (GUILayout.Button("Remove the last preset"))
                {
                    Builder.Record(p, "Remove preset");
                    p.presets = p.presets.Take(p.presets.Length - n).ToArray();
                    UdonSharpEditor.UdonSharpEditorUtility.CopyProxyToUdon(p);
                    EditorUtility.SetDirty(p);
                }
            }
        }
    }
}
