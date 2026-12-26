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
        [TextArea(5, 20)] public string code = "";
        /// <summary>Values that are built in, because the shader cannot change them while it runs.</summary>
        public List<Choice> builtIn = new List<Choice>();
        public string cameraPosition = "", cameraDirection = ""; public int cameraLine;
        [Tooltip("Where the shader's own camera is at this many seconds is where you start.")] public float startTime;
        [Tooltip("Keeps the ground level when the shader's camera looks up, down or tilts.")] public bool level = true;
        [Tooltip("What is up in the shader.")] public UpAxis up;
        /// <summary>What each channel holds: "2D", "3D", "Cube", or nothing to find that out from the code.</summary>
        public string[] channels = new string[4];
        public Material material, picture; public Shader shader, pictureShader;

        public enum UpAxis
        {
            Automatic, Y, Z, MinusY, MinusZ
        }

        public CameraSwap.Manual Manual => cameraLine > 0 && cameraDirection != "" ? new CameraSwap.Manual { Origin = cameraPosition, Direction = cameraDirection, Line = cameraLine } : null;
        public string Credit => (title == "" ? "Untitled" : title) + (author == "" ? "" : " by " + author) + (link == "" ? "" : "\n" + link) + "\nLicence: " + (licence == "" ? "not given" : licence);

        public List<Setting> FindSettings()
        {
            var all = Settings.Find(code);
            foreach (var c in builtIn)
            {
                var s = all.FirstOrDefault(x => x.Name == c.name && !x.Live);
                if (s != null && c.value.Length == s.Value.Length)
                    s.Value = c.value;
            }
            return all;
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
