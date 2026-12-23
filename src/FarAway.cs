using System.Collections.Generic;
using UnityEngine;

namespace StandingStonesOfValheim
{
    // What no one can see from far away isn't drawn: a stone's small things (coins, a chain, flowers) stop casting a
    // shadow, and further off stop being drawn, each by its own size, where it would be a few pixels on the screen.
    // The pillar, the ring's stones and everything big stay as they are. Only the drawing is switched off
    // (forceRenderingOff), never the renderer: the things still settle on the ground when the stone loads far away.
    class FarAway : MonoBehaviour
    {
        // How many times its own size away a thing is when its shadow goes, and when it goes itself; never nearer
        // than Least metres. At 200 times it's about 4 pixels high on a 1080 screen.
        const float Shadow = 120f, Drawn = 200f, LeastShadow = 40f, Least = 60f;
        const float Slack = 1.08f; // comes back a little nearer than it went, so nothing flickers at the edge

        class Small
        {
            internal Renderer Renderer;
            internal UnityEngine.Rendering.ShadowCastingMode Mode;
            internal float ShadowTo, DrawnTo;
            internal bool NoShadow, Hidden;
        }

        readonly List<Small> things = new List<Small>();
        float next;

        // Every small mesh under where, but for those kept.
        internal void Watch(Transform where, System.Predicate<Transform> keep)
        {
            things.Clear();
            foreach (Transform child in where)
            {
                if (keep != null && keep(child)) continue;
                foreach (MeshRenderer r in child.GetComponentsInChildren<MeshRenderer>())
                {
                    if (!r.enabled) continue;
                    Vector3 size = r.bounds.size;
                    float big = Mathf.Max(size.x, Mathf.Max(size.y, size.z));
                    Small thing = new Small();
                    thing.Renderer = r;
                    thing.Mode = r.shadowCastingMode;
                    thing.ShadowTo = Mathf.Max(LeastShadow, big * Shadow);
                    thing.DrawnTo = Mathf.Max(Least, big * Drawn);
                    things.Add(thing);
                }
            }
            next = 0f;
        }

        // How far the one who looks is; 0 with no camera (a server: nothing is drawn there anyway).
        internal static float From(Vector3 at)
        {
            Camera camera = Utils.GetMainCamera();
            return camera != null ? Vector3.Distance(camera.transform.position, at) : 0f;
        }

        void Update()
        {
            if (Time.time < next) return;
            next = Time.time + 0.5f;
            Look(From(transform.position));
        }

        internal void Look(float far)
        {
            foreach (Small thing in things)
            {
                if (thing.Renderer == null) continue;
                bool noShadow = far * (thing.NoShadow ? Slack : 1f) > thing.ShadowTo, hidden = far * (thing.Hidden ? Slack : 1f) > thing.DrawnTo;
                if (noShadow != thing.NoShadow)
                {
                    thing.NoShadow = noShadow;
                    thing.Renderer.shadowCastingMode = noShadow ? UnityEngine.Rendering.ShadowCastingMode.Off : thing.Mode;
                }
                if (hidden != thing.Hidden)
                {
                    thing.Hidden = hidden;
                    thing.Renderer.forceRenderingOff = hidden;
                }
            }
        }

#if SSOV_DEV
        internal string Count()
        {
            int shadows = 0, hidden = 0;
            foreach (Small thing in things) { if (thing.NoShadow) shadows++; if (thing.Hidden) hidden++; }
            return things.Count + " meshes, " + shadows + " without shadow, " + hidden + " not drawn";
        }
#endif
    }

    // A stone's things, watched once the stone stands in the world.
    class StoneThings : MonoBehaviour
    {
        void Start()
        {
            if (!Runes.CanDraw) return;
            gameObject.AddComponent<FarAway>().Watch(transform.parent, t => t.name.StartsWith("SSoV_"));
        }
    }
}
