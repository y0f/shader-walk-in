using System.Linq;
using UnityEditor;
using UnityEngine;
using VRC.SDKBase.Editor.BuildPipeline;

namespace WalkIn
{
    /// <summary>Measures every shader of the scene before a build, and asks what to do when one is too slow.</summary>
    sealed class UploadCheck : IVRCSDKBuildRequestedCallback
    {
        public int callbackOrder => 100;
        public bool OnBuildRequested(VRCSDKRequestedBuildType type)
        {
            if (type != VRCSDKRequestedBuildType.Scene)
                return true;
            foreach (var p in Object.FindObjectsOfType<WalkInPlace>())
                for (int i = 0; i < p.places.Length && i < p.pictureMaterials.Length; i++)
                    if (p.places[i] != null && p.places[i].sharedMaterial != null && p.pictureMaterials[i] != null)
                        Builder.Match(p.pictureMaterials[i], p.places[i].sharedMaterial);
            // a window or a model covers a part of the view, so it may take more when it fills all of it
            var slow = Object.FindObjectsOfType<WalkInPlace>().SelectMany(p => p.places).Where(r => r != null && r.sharedMaterial != null).Select(r => new { r.name, boxed = r.sharedMaterial.GetFloat("_Shape") > 0, ms = Builder.Measure(r.sharedMaterial) + Builder.MeasureBuffers(r.sharedMaterial) }).Where(x => x.ms > (x.boxed ? 22 : 11)).ToList();
            foreach (var x in slow)
                Debug.LogWarning("[walk-in] " + x.name + ": " + WalkInWindow.Speed(x.ms));
            if (slow.Count == 0 || Application.isBatchMode)
                return true;
            return EditorUtility.DisplayDialog("Shader walk-in", "Too slow for 90 fps in VR on this graphics card:\n\n" + string.Join("\n", slow.Select(x => $"{x.name}: {x.ms:0} ms")) + "\n\nThe automatic quality will lower the resolution or the number of steps.", "Build anyway", "Stop");
        }
    }
}
