using System;
using UnityEngine;

namespace Game.Match
{
    /// <summary>
    /// What a bomb map knows about itself: where each side starts, where the charge may be set, the ways from
    /// one to the other, and where people stand to watch them. Filled in when the scene is built.
    /// </summary>
    public sealed class DefuseMap : MonoBehaviour
    {
        [Serializable]
        public class Site
        {
            public string name;
            public Vector2 min, max;        // x, z
            public float y;
            public Vector3 Centre => new Vector3((min.x + max.x) * 0.5f, y, (min.y + max.y) * 0.5f);
            public bool Contains(Vector3 p, float margin = 0f) =>
                p.x >= min.x + margin && p.x <= max.x - margin && p.z >= min.y + margin && p.z <= max.y - margin && Mathf.Abs(p.y - y) < 1.3f;
        }

        [Serializable]
        public class Route
        {
            public string name;
            public int site;
            public Vector3[] points;
        }

        [Serializable]
        public class Post
        {
            public string group;            // a site's name, or MID
            public Vector3 position, look;
        }

        [Serializable]
        public class Place
        {
            public string name;
            public Vector3 position;
        }

        public string title = "SALT ROAD";
        public Site[] sites;
        public Route[] routes;
        public Post[] holds, after;
        public Place[] places;
        public Vector3[] attackSpawns, defendSpawns;
        public float attackYaw = 90f, defendYaw = 270f;
        public Vector3 boundsMin, boundsMax;
        public Vector3 overviewPosition;
        public float overviewYaw, overviewPitch;

        public int SiteAt(Vector3 p, float margin = 0f)
        {
            for (int i = 0; i < sites.Length; i++) if (sites[i].Contains(p, margin)) return i;
            return -1;
        }

        public string PlaceName(Vector3 p)
        {
            string best = "";
            float d = float.MaxValue;
            foreach (var pl in places)
            {
                float k = (pl.position - p).sqrMagnitude;
                if (k < d) { d = k; best = pl.name; }
            }
            return best;
        }
    }
}
