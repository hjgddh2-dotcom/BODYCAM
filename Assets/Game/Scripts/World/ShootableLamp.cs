using System.Collections;
using System.Collections.Generic;
using Game.Combat;
using UnityEngine;
using UnityEngine.Rendering;

namespace Game.World
{
    /// <summary>A hanging work light: a round through it puts it out in a shower of sparks and sets it swinging.</summary>
    public sealed class ShootableLamp : MonoBehaviour, IShootable
    {
        public Light glow;
        public bool hanging = true;

        static readonly List<ShootableLamp> All = new List<ShootableLamp>();
        static readonly int Emission = Shader.PropertyToID("_EmissionColor");
        static readonly int Base = Shader.PropertyToID("_BaseColor");
        Renderer _renderer;
        MaterialPropertyBlock _block;
        Quaternion _rot;
        Vector3 _pivot;
        float _glow;
        bool _out;
        Vector2 _swing, _swingVel;

        void Awake()
        {
            _renderer = GetComponent<Renderer>();
            _rot = transform.rotation;
            _pivot = _renderer.bounds.center + Vector3.up * _renderer.bounds.extents.y;
            _home = transform.position;
            if (glow != null) _glow = glow.intensity;
            All.Add(this);
            enabled = false;
        }

        void OnDestroy() => All.Remove(this);

        public void Shot(Vector3 point, Vector3 direction, float damage)
        {
            _swingVel += new Vector2(direction.x, direction.z) * 60f;
            enabled = hanging;
            if (_out) return;
            _out = true;
            _block ??= new MaterialPropertyBlock();
            _block.SetColor(Emission, Color.black);
            _block.SetColor(Base, new Color(0.25f, 0.25f, 0.25f, 1f));
            _renderer.SetPropertyBlock(_block);
            if (glow != null) glow.intensity = 0f;
            var fx = ImpactFx.Ensure();
            fx.Sparks(point, Vector3.down, 26);
            fx.Sparks(point, -direction, 10);
            Sfx.Play("glass", point, 0.9f, 0.1f, 1.2f, 36f);
        }

        // a lamp on a cable is a pendulum
        void Update()
        {
            float dt = Mathf.Min(Time.deltaTime, 0.05f);
            _swingVel += (-_swing * 9f - _swingVel * 0.5f) * dt;
            _swing += _swingVel * dt;
            Quaternion tilt = Quaternion.Euler(_swing.y, 0f, -_swing.x);
            transform.rotation = tilt * _rot;
            transform.position = _pivot + tilt * (_home - _pivot);
            if (_swing.sqrMagnitude < 0.01f && _swingVel.sqrMagnitude < 0.01f) enabled = false;
        }

        Vector3 _home;

        public static void RestoreAll()
        {
            foreach (var l in All)
            {
                if (l == null) continue;
                l._out = false;
                l._swing = l._swingVel = Vector2.zero;
                l.transform.SetPositionAndRotation(l._home, l._rot);
                l._renderer.SetPropertyBlock(null);
                if (l.glow != null) l.glow.intensity = l._glow;
                l.enabled = false;
            }
        }
    }
}
