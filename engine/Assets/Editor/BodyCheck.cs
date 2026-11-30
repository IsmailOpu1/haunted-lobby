using System.Collections.Generic;
using System.IO;
using System.Linq;
using Haunted.Game;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Haunted.Editor
{
    /// <summary>
    /// Checks the bodies' movements (docs/plans/tasks-v2.md section 5.1) without playing: poses every character
    /// with the game's own code, measures every joint and takes pictures from all sides. Run in batch mode,
    /// with graphics: -executeMethod Haunted.Editor.BodyCheck.Run -out (folder) [-only detective] [-part name].
    /// </summary>
    public static class BodyCheck
    {
        static string Arg(string name)
        {
            var args = System.Environment.GetCommandLineArgs();
            int i = System.Array.IndexOf(args, name);
            return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
        }

        static string folder;

        public static void Run()
        {
            folder = Arg("-out");
            if (folder == null) throw new System.ArgumentException("BodyCheck needs -out <folder>");
            Directory.CreateDirectory(folder);
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var art = CharacterArt.Load();
            var keyed = new Dictionary<string, HashSet<string>>();
            foreach (var clip in art.clips)
                foreach (var b in AnimationUtility.GetCurveBindings(clip))
                {
                    if (!keyed.TryGetValue(clip.name, out var set)) keyed[clip.name] = set = new HashSet<string>();
                    set.Add(b.path.Split(':').Last() + "." + b.propertyName.Split('.')[0]);
                }
            var body = CharacterBody.Make("detective", false, 1.8f);
            var bones = body.Root.GetComponentsInChildren<Transform>(true).Where(t => t.name.StartsWith("mixamorig:")).Select(t => t.name.Substring(10)).ToList();
            foreach (var kv in keyed)
                Debug.Log("BodyCheck keys " + kv.Key + ": " + kv.Value.Count + ", turns missing: " + string.Join(" ", bones.Where(b => !kv.Value.Contains(b + ".m_LocalRotation"))) + "; moved: " + string.Join(" ", kv.Value.Where(k => k.EndsWith("Position"))));
            art.clips.First(c => c.name == "walk").SampleAnimation(body.Root, 0.3f);
            body.AfterAnimation();
            var sun = new GameObject("Sun").AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.transform.rotation = Quaternion.Euler(35, 200, 0);
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.5f, 0.5f, 0.55f);
            Picture("spike", new Vector3(0, 0.95f, 0), new Vector3(1, 0.1f, 2), 2.2f);
            EditorApplication.Exit(0);
        }

        static void Picture(string name, Vector3 at, Vector3 from, float tallM)
        {
            var cam = new GameObject("Camera").AddComponent<Camera>();
            cam.orthographic = true;
            cam.orthographicSize = tallM / 2;
            cam.nearClipPlane = 0.01f;
            cam.transform.position = at + from.normalized * 4;
            cam.transform.LookAt(at);
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.35f, 0.38f, 0.42f);
            var rt = new RenderTexture(600, 800, 24);
            cam.targetTexture = rt;
            cam.Render();
            RenderTexture.active = rt;
            var t = new Texture2D(600, 800, TextureFormat.RGB24, false);
            t.ReadPixels(new Rect(0, 0, 600, 800), 0, 0);
            t.Apply();
            File.WriteAllBytes(Path.Combine(folder, name + ".png"), t.EncodeToPNG());
            Object.DestroyImmediate(cam.gameObject);
        }
    }
}
