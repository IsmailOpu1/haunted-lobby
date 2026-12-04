using System.Collections.Generic;
using UnityEngine;
using static Haunted.Game.Shapes;

namespace Haunted.Game
{
    /// <summary>
    /// The new clock's moving parts (GDD 26.18): the hood's glass door, cut out of the room's baked case and hung on
    /// its hinge, and the winding key in the dial's right hole. Its axes are three's, as the station's are
    /// (Stations.cs DressedClock): the dial faces +z. Every size here was measured on the hotel's own clock
    /// (main-hall.gltf, vintage_grandfather_clock_01_Body).
    /// </summary>
    public class WindingClock
    {
        /// <summary>The right winding hole's middle and the dial's face there; the minute hand's pivot, its plane and length.</summary>
        public const float HoleX = 0.0587f, HoleY = 1.732f, DialZ = 0.118f, PivotY = 1.7319f, HandZ = 0.1275f, MinuteM = 0.118f;
        /// <summary>How deep the key's tip goes into its hole, how far out it is before it goes in, and the key's handle out from its tip.</summary>
        const float DeepM = 0.012f, FitM = 0.035f, KeyLongM = 0.0665f;
        /// <summary>The door: the box it lies in (its glass and moulded frame), the hinge on the viewer's left, how far it opens.</summary>
        const float DoorX = 0.21f, DoorY0 = 1.53f, DoorY1 = 2.08f, DoorZ0 = 0.14f, DoorZ1 = 0.162f, HingeX = -0.1955f, HingeZ = 0.158f, OpenDeg = 105;
        /// <summary>The case's flat front behind the door's frame stays with the case.</summary>
        const float FlatZ = 0.1448f, FlatTolM = 0.0008f;
        const string CaseNode = "vintage_grandfather_clock_01_Body", CaseMaterial = "vintage_grandfather_clock_01";

        public readonly Transform Root, Door, Key;
        public bool HasDoor { get { return door != null; } }
        Transform door;
        float doorOpen = -1;

        public WindingClock(Transform station)
        {
            Root = station;
            Door = Group(station, "Door", HingeX, 0, HingeZ);
            door = CutDoor(station, Door) ? Door : null;
            Key = Group(station, "Key");
            Model(Key);
            Key.gameObject.SetActive(false);
            SetDoor(0);
        }

        /// <summary>The key's model in its grip frame (build_thing_grips.py windingKey): the handle's middle at the origin, the tip 0.0665 m along +z.</summary>
        public static Transform Model(Transform parent)
        {
            var source = Resources.Load<GameObject>("Things/winding_key");
            if (source == null) { Debug.LogWarning("No winding key model"); return null; }
            var model = Object.Instantiate(source, parent, false).transform;
            model.name = "Model";
            // The model's origin is at its tip, its handle the other way along z.
            model.localRotation = Quaternion.Euler(0, 180, 0);
            model.localPosition = new Vector3(0, 0, KeyLongM);
            return model;
        }

        /// <summary>The door open this far (0 shut, 1 open), eased as a hinge swings.</summary>
        public void SetDoor(float open)
        {
            if (Mathf.Approximately(open, doorOpen)) return;
            doorOpen = open;
            float e = open * open * (3 - 2 * open);
            // Toward the viewer, on the hinge at their left.
            Door.localRotation = Quaternion.AngleAxis(OpenDeg * e, Vector3.up);
        }

        /// <summary>The key: shown or not, how far in (0 out by FitM, 1 home), turned this far clockwise as you see it.</summary>
        public void SetKey(bool shown, float inHole, float turnDeg)
        {
            Key.gameObject.SetActive(shown);
            if (!shown) return;
            float z = DialZ - DeepM + KeyLongM + FitM * (1 - inHole);
            Key.localPosition = P(HoleX, HoleY, z);
            // Its +z into the hole (the station's -z in three's axes); you face the dial, so clockwise is about -z.
            Key.localRotation = Quaternion.AngleAxis(-turnDeg, Vector3.forward);
        }

        /// <summary>Where the key's handle is when it is home (the world), and the way into the hole.</summary>
        public Vector3 Handle(float inHole = 1) { return Root.TransformPoint(P(HoleX, HoleY, DialZ - DeepM + KeyLongM + FitM * (1 - inHole))); }
        public Vector3 Into { get { return Root.TransformDirection(Vector3.forward); } }

        /// <summary>The minute hand's tip when it points this far clockwise from twelve (the world).</summary>
        public Vector3 MinuteTip(double minuteDeg, float alongM = MinuteM)
        {
            float a = (float)minuteDeg * Mathf.Deg2Rad;
            return Root.TransformPoint(P(Mathf.Sin(a) * alongM, PivotY + Mathf.Cos(a) * alongM, HandZ));
        }

        /// <summary>The door's free edge, a little up its straight side, where a finger and thumb pinch it (the world): in the frame's middle.</summary>
        public Vector3 DoorEdge { get { return Door.TransformPoint(P(-2 * HingeX - 0.012, 1.66, -0.0065)); } }
        /// <summary>The door's face, out toward you when it is shut (the world).</summary>
        public Vector3 DoorOut { get { return Door.TransformDirection(P(0, 0, 1)); } }

        /// <summary>The pinching hand's frame (Grasp's windingKey: the handle's plate across y, the shaft along z) with the key
        /// turned this far clockwise, as you see it, from its handle lying level.</summary>
        public Quaternion KeyTurn(float deg) { return Root.rotation * Quaternion.AngleAxis(-deg, Vector3.forward); }
        /// <summary>The same pinch on the door's free edge: the finger on its face, the thumb behind it, the fingers up the edge and the forearm from below, on your side of it.</summary>
        public Quaternion DoorTurn { get { return Quaternion.LookRotation(Root.up, -DoorOut); } }
        /// <summary>The pointing finger's frame (the point grip: +y out of the face it is on, the finger along +z) on the dial, turned from straight up toward ten o'clock.</summary>
        public Quaternion PointTurn
        {
            get
            {
                var outOf = Root.TransformDirection(P(0, 0, 1));
                return Quaternion.LookRotation(Quaternion.AngleAxis(-PointLeanDeg, -outOf) * Root.up, outOf);
            }
        }
        public const float PointLeanDeg = 30;
        /// <summary>The key goes in with its handle upright; each twist is then half a turn from palm left to palm right.</summary>
        public const float KeyStartDeg = -90;
        /// <summary>The first finger's pad on the minute hand: this far along it, and off its face (the grip holds the pad 4 mm off a face).</summary>
        public const float PadAlongM = 0.1f, PadOffM = -0.003f;
        public Vector3 Pad(double minuteDeg) { return MinuteTip(minuteDeg, PadAlongM) + Root.TransformDirection(P(0, 0, PadOffM)); }

        /// <summary>A friend's hand on the key (pose_clock.py, settled 2026-12-04): the key is above their eyes and close,
        /// so their forearm comes up from below. The grip is tipped this far up as a whole, and turns the key a quarter at a
        /// time (palm up to palm toward their right), not your half turn: a forearm standing up cannot roll further without the arm
        /// crossing the face.</summary>
        public const float FriendTipDeg = 70, FriendTwistDeg = 90;

        /// <summary>
        /// Where a friend's left hand is at the clock, from what their look says (the turn the key shows; the hand rolls
        /// with it a quarter turn at a time): on the key, on the minute hand, or on the door's edge as it moves. False: at their side.
        /// </summary>
        public bool FriendHand(float door, bool fitted, bool grip, float keyDeg, bool setting, double minutes, out Vector3 at, out Quaternion turn, out string kind)
        {
            at = Vector3.zero;
            turn = Quaternion.identity;
            kind = "windingKey";
            if (setting) { at = Pad(minutes % 60 * 6); turn = PointTurn; kind = "point"; return true; }
            if (fitted && grip) { at = Handle(); turn = Quaternion.AngleAxis(-FriendTipDeg, Root.right) * KeyTurn(KeyStartDeg + Mathf.Repeat(keyDeg - KeyStartDeg, FriendTwistDeg)); return true; }
            if (!fitted && door > 0.02f && door < 0.98f) { at = DoorEdge; turn = DoorTurn; return true; }
            return false;
        }

        /// <summary>How the door's time is shared: opening, the hand reaches it first; shutting, it goes away and comes back to it first.</summary>
        public const float ReachShare = 0.35f, AwayShare = 0.3f, BackShare = 0.3f;

        /// <summary>How far open the door is seen, from WindClockLogic's door time and whether it is being shut.</summary>
        public static float Shown(double door, bool shutting)
        {
            float d = (float)door;
            if (!shutting) return Mathf.Clamp01((d - ReachShare) / (1 - ReachShare));
            float s = 1 - d, swing = 1 - AwayShare - BackShare;
            return 1 - Mathf.Clamp01((s - AwayShare - BackShare) / swing);
        }

        /// <summary>
        /// Cuts the door (every face wholly in its box, but the case's flat front behind it) out of the room's baked
        /// case and hangs it on the hinge, drawn and lit as the case is. False if the case is not found.
        /// </summary>
        static bool CutDoor(Transform station, Transform hinge)
        {
            MeshFilter found = null;
            float best = 3;
            foreach (var f in Object.FindObjectsByType<MeshFilter>(FindObjectsSortMode.None))
            {
                if (f.gameObject.name != CaseNode || f.sharedMesh == null) continue;
                float d = Vector3.Distance(f.transform.position, station.position);
                if (d < best) { best = d; found = f; }
            }
            if (found == null) { Debug.LogWarning("Clock: no case near the station"); return false; }
            var mesh = found.sharedMesh;
            var r = found.GetComponent<MeshRenderer>();
            if (!mesh.isReadable || r == null) { Debug.LogWarning("Clock: the case's mesh cannot be read"); return false; }
            var low = DressedRooms.Current != null ? DressedRooms.Current.LowOf(found) : null;
            var cut = Cut(mesh, found.transform, station, hinge, out var doorMesh);
            if (cut == null) return false;
            Mesh lowCut = null;
            if (low != null && low.isReadable) lowCut = Cut(low, found.transform, station, hinge, out _);
            found.sharedMesh = cut;
            var go = new GameObject("Glass door");
            go.transform.SetParent(hinge, false);
            go.AddComponent<MeshFilter>().sharedMesh = doorMesh;
            var dr = go.AddComponent<MeshRenderer>();
            dr.sharedMaterials = r.sharedMaterials;
            dr.lightmapIndex = r.lightmapIndex;
            dr.lightmapScaleOffset = r.lightmapScaleOffset;
            dr.reflectionProbeUsage = r.reflectionProbeUsage;
            dr.probeAnchor = r.probeAnchor;
            dr.shadowCastingMode = r.shadowCastingMode;
            dr.receiveShadows = r.receiveShadows;
            if (DressedRooms.Current != null) DressedRooms.Current.Replaced(found, cut, lowCut, dr);
            return true;
        }

        /// <summary>The case without the door, and the door alone in the hinge's axes; null if no face is in the box.</summary>
        static Mesh Cut(Mesh mesh, Transform from, Transform station, Transform hinge, out Mesh doorMesh)
        {
            doorMesh = null;
            var v = mesh.vertices;
            var local = new Vector3[v.Length];
            var toStation = station.worldToLocalMatrix * from.localToWorldMatrix;
            for (int i = 0; i < v.Length; i++)
            {
                var p = toStation.MultiplyPoint3x4(v[i]);
                // In three's axes, as the box is.
                local[i] = new Vector3(p.x, p.y, -p.z);
            }
            bool In(int i) { var p = local[i]; return Mathf.Abs(p.x) <= DoorX && p.y >= DoorY0 && p.y <= DoorY1 && p.z >= DoorZ0 && p.z <= DoorZ1; }
            var materials = from.GetComponent<MeshRenderer>().sharedMaterials;
            var keep = new List<int>[mesh.subMeshCount];
            var moved = new List<int>[mesh.subMeshCount];
            int count = 0;
            for (int s = 0; s < mesh.subMeshCount; s++)
            {
                keep[s] = new List<int>();
                moved[s] = new List<int>();
                bool caseWood = s < materials.Length && materials[s] != null && materials[s].name.StartsWith(CaseMaterial) && !materials[s].name.Contains("glass");
                var t = mesh.GetTriangles(s);
                for (int k = 0; k < t.Length; k += 3)
                {
                    int a = t[k], b = t[k + 1], c = t[k + 2];
                    bool door = In(a) && In(b) && In(c);
                    if (door && caseWood)
                    {
                        // The case's flat front behind the frame: flat on its plane, facing out (either winding).
                        var n = Vector3.Cross(local[b] - local[a], local[c] - local[a]);
                        bool onPlane = Mathf.Abs(local[a].z - FlatZ) < FlatTolM && Mathf.Abs(local[b].z - FlatZ) < FlatTolM && Mathf.Abs(local[c].z - FlatZ) < FlatTolM;
                        if (onPlane && Mathf.Abs(n.normalized.z) > 0.9f) door = false;
                    }
                    (door ? moved[s] : keep[s]).AddRange(new[] { a, b, c });
                    if (door) count++;
                }
            }
            if (count == 0) { Debug.LogWarning("Clock: no door in the case"); return null; }
            var cut = Object.Instantiate(mesh);
            cut.name = mesh.name + " (no door)";
            for (int s = 0; s < mesh.subMeshCount; s++) cut.SetTriangles(keep[s], s, false);
            // The door: only its own vertices, moved into the hinge's axes.
            var map = new Dictionary<int, int>();
            var dv = new List<Vector3>();
            var dn = new List<Vector3>();
            var dt = new List<Vector4>();
            var uv0 = new List<Vector2>();
            var uv1 = new List<Vector2>();
            var n0 = mesh.normals;
            var t0 = mesh.tangents;
            var u0 = new List<Vector2>();
            var u1 = new List<Vector2>();
            mesh.GetUVs(0, u0);
            mesh.GetUVs(1, u1);
            var toHinge = hinge.worldToLocalMatrix * from.localToWorldMatrix;
            var subs = new List<int>[mesh.subMeshCount];
            for (int s = 0; s < mesh.subMeshCount; s++)
            {
                subs[s] = new List<int>();
                foreach (int i in moved[s])
                {
                    if (!map.TryGetValue(i, out int j))
                    {
                        j = map[i] = dv.Count;
                        dv.Add(toHinge.MultiplyPoint3x4(v[i]));
                        if (n0.Length > i) dn.Add(toHinge.MultiplyVector(n0[i]).normalized);
                        if (t0.Length > i) { var tv = toHinge.MultiplyVector(t0[i]).normalized; dt.Add(new Vector4(tv.x, tv.y, tv.z, t0[i].w)); }
                        if (u0.Count > i) uv0.Add(u0[i]);
                        if (u1.Count > i) uv1.Add(u1[i]);
                    }
                    subs[s].Add(j);
                }
            }
            doorMesh = new Mesh { name = "Clock door" };
            doorMesh.SetVertices(dv);
            if (dn.Count == dv.Count) doorMesh.SetNormals(dn);
            if (dt.Count == dv.Count) doorMesh.SetTangents(dt);
            if (uv0.Count == dv.Count) doorMesh.SetUVs(0, uv0);
            if (uv1.Count == dv.Count) doorMesh.SetUVs(1, uv1);
            doorMesh.subMeshCount = mesh.subMeshCount;
            for (int s = 0; s < mesh.subMeshCount; s++) doorMesh.SetTriangles(subs[s], s);
            doorMesh.RecalculateBounds();
            var lo = Vector3.one * 9; var hi = -lo;
            foreach (var s in moved) foreach (int i in s) { lo = Vector3.Min(lo, local[i]); hi = Vector3.Max(hi, local[i]); }
            Debug.Log("Clock: door cut from " + mesh.name + ", " + count + " faces of " + mesh.triangles.Length / 3 + ", from " + lo.ToString("F4") + " to " + hi.ToString("F4"));
            return cut;
        }
    }
}
