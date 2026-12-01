using System.IO;
using Haunted.Game;
using UnityEditor;
using UnityEngine;

namespace Haunted.Editor
{
    /// <summary>Writes made sounds as raw floats, to be measured outside: -executeMethod Haunted.Editor.SoundCheck.Run -out (folder) -kinds note:0,piano0:3.</summary>
    public static class SoundCheck
    {
        public static void Run()
        {
            try
            {
                var args = System.Environment.GetCommandLineArgs();
                string Arg(string n) { return args[System.Array.IndexOf(args, n) + 1]; }
                Directory.CreateDirectory(Arg("-out"));
                foreach (var k in Arg("-kinds").Split(','))
                {
                    var p = k.Split(':');
                    var b = TaskSounds.Samples(p[0], int.Parse(p[1]));
                    var raw = new byte[b.Length * 4];
                    System.Buffer.BlockCopy(b, 0, raw, 0, raw.Length);
                    File.WriteAllBytes(Path.Combine(Arg("-out"), p[0] + "-" + p[1] + ".f32"), raw);
                }
                Debug.Log("SoundCheck rate " + AudioSettings.outputSampleRate);
            }
            catch (System.Exception e) { Debug.LogException(e); EditorApplication.Exit(1); return; }
            EditorApplication.Exit(0);
        }
    }
}
