using System.Collections.Generic;
using UnityEngine;

namespace Game.Combat
{
    /// <summary>One-shot 3D sounds from Resources/Audio. Clips are named name_1, name_2, ... and picked at random.</summary>
    public static class Sfx
    {
        static readonly Dictionary<string, AudioClip[]> Cache = new Dictionary<string, AudioClip[]>();
        static readonly List<AudioSource> Pool = new List<AudioSource>();
        static readonly List<AudioLowPassFilter> Filters = new List<AudioLowPassFilter>();
        static Transform _root, _listener;
        static int _next;

        static AudioClip[] Clips(string name)
        {
            if (Cache.TryGetValue(name, out var c)) return c;
            var list = new List<AudioClip>();
            for (int i = 1; i <= 6; i++)
            {
                var clip = Resources.Load<AudioClip>($"Audio/{name}_{i}");
                if (clip == null) break;
                list.Add(clip);
            }
            if (list.Count == 0)
            {
                var single = Resources.Load<AudioClip>("Audio/" + name);
                if (single != null) list.Add(single);
            }
            c = list.ToArray();
            Cache[name] = c;
            return c;
        }

        static AudioSource Source()
        {
            if (_root == null)
            {
                _root = new GameObject("Sfx").transform;
                Pool.Clear();
                Filters.Clear();
                for (int i = 0; i < 40; i++)
                {
                    var s = new GameObject("Voice").AddComponent<AudioSource>();
                    s.transform.SetParent(_root, false);
                    s.playOnAwake = false;
                    s.spatialBlend = 1f;
                    s.rolloffMode = AudioRolloffMode.Logarithmic;
                    s.dopplerLevel = 0f;
                    Pool.Add(s);
                    Filters.Add(s.gameObject.AddComponent<AudioLowPassFilter>());
                }
            }
            for (int i = 0; i < Pool.Count; i++)
            {
                _next = (_next + 1) % Pool.Count;
                if (!Pool[_next].isPlaying) return Pool[_next];
            }
            return Pool[_next];
        }

        /// <summary>Play a sound at a point. near/far are the distances of full volume and silence.</summary>
        public static void Play(string name, Vector3 pos, float volume = 1f, float jitter = 0.06f, float near = 1.5f, float far = 40f, int priority = 128)
        {
            var clips = Clips(name);
            if (clips.Length == 0) return;
            var s = Source();
            // Distance takes the top end off a sound; a wall between takes most of it. A hole in the wall lets it back.
            float cutoff = 22000f;
            if (_listener == null && Camera.main != null) _listener = Camera.main.transform;
            if (_listener != null)
            {
                float dist = Vector3.Distance(pos, _listener.position);
                if (dist > 3.5f)
                {
                    cutoff = Mathf.Lerp(22000f, 3400f, Mathf.InverseLerp(12f, 90f, dist));
                    if (Game.World.Sight.Blocked(pos, _listener.position)) { cutoff *= 0.3f; volume *= 0.78f; }
                }
            }
            Filters[_next].cutoffFrequency = cutoff;
            s.transform.position = pos;
            s.clip = clips[Random.Range(0, clips.Length)];
            s.volume = volume;
            s.pitch = 1f + Random.Range(-jitter, jitter);
            s.minDistance = near;
            s.maxDistance = far;
            s.priority = priority;
            s.reverbZoneMix = 1f;
            s.Play();
        }

        public static AudioClip Clip(string name)
        {
            var c = Clips(name);
            return c.Length > 0 ? c[0] : null;
        }
    }
}
