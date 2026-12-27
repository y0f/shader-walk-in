using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace WalkIn
{
    /// <summary>A pasted shader with everything that was chosen for it. The Unity shader and the materials are made from this.</summary>
    public sealed class WalkInSource : ScriptableObject
    {
        [Serializable]
        public sealed class Choice
        {
            public string name; public double[] value;
        }

        public string title = "", author = "", link = "", licence = "";
        /// <summary>The licence that was read from the code. Another one was typed.</summary>
        [HideInInspector] public string foundLicence = "";
        [TextArea(5, 20)] public string code = "";
        /// <summary>The other tabs of a shader with several passes: what goes in front of every pass, and buffer A to D.</summary>
        public string common = ""; public string[] bufferCode = { "", "", "", "" };
        /// <summary>What the channels of the buffers read, four for each buffer.</summary>
        public string[] bufferChannels = new string[16];
        [Tooltip("The pass to walk in. Automatic takes the first one with a camera.")] public int walkIn = -1;
        [Tooltip("Size of the buffers in pixels. On Shadertoy that is the size of the window.")] public Vector2Int bufferSize = new Vector2Int(1024, 576);
        [Tooltip("Buffers with 16 bits per number instead of 32: faster, and every Quest can smooth them. Shaders that keep large or exact numbers in a buffer need 32.")] public bool halfBuffers;
        /// <summary>Values that are built in, because the shader cannot change them while it runs.</summary>
        public List<Choice> builtIn = new List<Choice>();
        public string cameraPosition = "", cameraDirection = ""; public int cameraLine;
        /// <summary>The pass that the camera was set by hand for.</summary>
        public int cameraPass;
        [Tooltip("Where the shader's own camera is at this many seconds is where you start.")] public float startTime;
        [Tooltip("Keeps the ground level when the shader's camera looks up, down or tilts.")] public bool level = true;
        [Tooltip("What is up in the shader.")] public UpAxis up;
        [Tooltip("The whole world, or a box in a world that is there already.")] public Shape shape;
        /// <summary>What each channel of the image holds: "2D", "3D", "Cube", "A" to "D" for a buffer, "Black", or nothing to find that out from the code.</summary>
        public string[] channels = new string[4];
        [Serializable]
        public sealed class Buffer
        {
            public int pass; public Shader shader; public Material material; public RenderTexture front, back;
        }
        public List<Buffer> buffers = new List<Buffer>();
        public Material material, picture; public Shader shader, pictureShader;

        public enum Shape
        {
            World, Window, Model
        }
        public enum UpAxis
        {
            Automatic, Y, Z, MinusY, MinusZ
        }

        public CameraSwap.Manual Manual => cameraLine > 0 && cameraDirection != "" ? new CameraSwap.Manual { Origin = cameraPosition, Direction = cameraDirection, Line = cameraLine } : null;
        public string Credit => (title == "" ? "Untitled" : title) + (author == "" ? "" : " by " + author) + (link == "" ? "" : "\n" + link) + "\nLicence: " + (licence == "" ? "not given" : licence);

        public bool Empty => string.IsNullOrWhiteSpace(code) && bufferCode.All(string.IsNullOrWhiteSpace);
        public Vector2Int BufferSize => new Vector2Int(Mathf.Clamp(bufferSize.x, 16, 4096), Mathf.Clamp(bufferSize.y, 16, 4096));
        public ref string Reads(int pass, int channel)
        {
            if (pass == 0)
                return ref channels[channel];
            return ref bufferChannels[pass * 4 - 4 + channel];
        }
        /// <summary>Works out which pass is the place and which buffers it needs.</summary>
        public Passes Plan()
        {
            var p = new Passes { Common = common ?? "", Manual = Manual, ManualPass = cameraPass, Chosen = walkIn };
            for (int i = 0; i < 5; i++)
            {
                p.Code[i] = (i == 0 ? code : bufferCode[i - 1]) ?? "";
                for (int c = 0; c < 4; c++)
                    p.Reads[i][c] = Reads(i, c) ?? "";
            }
            return p.Find(BuiltIn);
        }
        public List<Setting> FindSettings() => Plan().Settings;
        void BuiltIn(List<Setting> all)
        {
            foreach (var c in builtIn)
            {
                var s = all.FirstOrDefault(x => x.Name == c.name && !x.Live);
                if (s != null && c.value.Length == s.Value.Length)
                    s.Value = c.value;
            }
        }
        public void Choose(Setting s)
        {
            builtIn.RemoveAll(c => c.name == s.Name);
            builtIn.Add(new Choice { name = s.Name, value = s.Value });
        }
    }

    [CustomEditor(typeof(WalkInSource))]
    sealed class WalkInSourceEditor : Editor
    {
        public override void OnInspectorGUI()
        {
            if (GUILayout.Button("Open in shader walk-in", GUILayout.Height(28)))
                WalkInWindow.Open((WalkInSource)target);
            EditorGUILayout.HelpBox(((WalkInSource)target).Credit, MessageType.None);
        }
    }
}
