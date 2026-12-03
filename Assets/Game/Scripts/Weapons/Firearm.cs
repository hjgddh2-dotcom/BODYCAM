using System.Collections.Generic;
using Game.Characters;
using Game.Combat;
using UnityEngine;

namespace Game.Weapons
{
    public enum FireResult { Fired, Dry, NotReady }

    /// <summary>
    /// One physical weapon: its ammunition (real magazines, no magic pool), its moving parts and its shots.
    /// It knows nothing about who holds it beyond the owner reference used to credit hits.
    /// </summary>
    public sealed class Firearm : MonoBehaviour
    {
        public WeaponSpec spec;
        public Operator owner;
        public Transform muzzle, eject;

        public int magRounds;
        public bool chambered, boltLocked, needsPump;
        public readonly List<int> spares = new List<int>();
        public int shells;

        /// <summary>0..1 positions the handling sequences can force on the bolt/slide and on the pump.</summary>
        public float manualSlide, manualPump;
        public float triggerPull;

        Transform _slide, _mag, _round, _trigger, _pump, _magParent;
        Vector3 _slideRest, _magRestPos, _pumpRest;
        Quaternion _magRestRot, _triggerRest;
        Vector3 _magHandPos; Quaternion _magHandRot; bool _hasHandPose;
        int _outRounds, _freshRounds, _mode;
        float _nextShot, _cycle = 1f, _lastDry;

        bool _spent;
        Vector3 _roundCentre;

        public FireMode Mode => spec.modes[_mode];
        public Transform Magazine => _mag;
        /// <summary>The part the support hand rides on and the grip point in that part's space.</summary>
        public Transform LeftGripPart { get; private set; }
        public Vector3 LeftGripLocal { get; private set; }
        public bool MagazineFed => spec.kind != WeaponKind.Shotgun;
        public float LastShotTime { get; private set; } = -10f;

        public void Init(WeaponSpec s, Operator op)
        {
            spec = s; owner = op;
            muzzle = Find("Socket_Muzzle");
            eject = Find("Socket_Eject");
            _slide = Find(s.slidePart);
            _mag = s.magPart != null ? Find(s.magPart) : null;
            _round = Find(s.roundPart);
            _trigger = Find(s.triggerPart);
            _pump = s.pumpPart != null ? Find(s.pumpPart) : null;
            if (_slide) _slideRest = _slide.localPosition;
            if (_pump) _pumpRest = _pump.localPosition;
            if (_trigger) _triggerRest = _trigger.localRotation;
            if (_mag) { _magParent = _mag.parent; _magRestPos = _mag.localPosition; _magRestRot = _mag.localRotation; }
            // Shouldered, the sight line is put exactly on the lens axis (the camera sits 15 mm above the chest anchor).
            var sight = Find("Socket_Sight");
            if (sight != null)
            {
                Vector3 sl = transform.InverseTransformPoint(sight.position);
                s.ads = new Pose(-sl.x, -sl.y + 0.015f, s.ads.pos.z);
            }
            LeftGripPart = s.left.part != null ? Find(s.left.part) : null;
            if (LeftGripPart == null) LeftGripPart = transform;
            LeftGripLocal = LeftGripPart.InverseTransformPoint(transform.TransformPoint(s.left.pos));
            if (_round)
            {
                var mf = _round.GetComponent<MeshFilter>();
                if (mf != null && mf.sharedMesh != null) _roundCentre = mf.sharedMesh.bounds.center;
            }

            magRounds = s.magSize;
            chambered = true;
            if (MagazineFed) for (int i = 0; i < s.spareMags; i++) spares.Add(s.magSize);
            else { shells = s.spareMags; if (_round) _round.gameObject.SetActive(false); }
            foreach (var c in GetComponentsInChildren<Collider>()) Destroy(c);
            // Under the white skylights the baked finish reads as pale grey: bring it back to worn black.
            var tint = new MaterialPropertyBlock();
            tint.SetColor("_BaseColor", new Color(0.58f, 0.58f, 0.6f, 1f));
            foreach (var r in GetComponentsInChildren<MeshRenderer>(true))
                if (r.name != "Dot") r.SetPropertyBlock(tint, 0);
        }

        public Transform Find(string name)
        {
            if (string.IsNullOrEmpty(name)) return null;
            foreach (var t in GetComponentsInChildren<Transform>(true)) if (t.name == name) return t;
            return null;
        }

        public void CycleMode()
        {
            if (spec.modes.Length < 2) return;
            _mode = (_mode + 1) % spec.modes.Length;
            Sfx.Play("selector", transform.position, 0.6f, 0.03f, 0.5f, 8f);
        }

        public bool CanReload => MagazineFed ? spares.Count > 0 : shells > 0 && magRounds < spec.magSize;
        public bool Empty => !chambered && magRounds == 0;

        public FireResult Fire()
        {
            if (Time.time < _nextShot || needsPump) return FireResult.NotReady;
            if (!chambered)
            {
                if (Time.time - _lastDry > 0.25f) { Sfx.Play("dry", transform.position, 0.7f, 0.03f, 0.5f, 10f); _lastDry = Time.time; }
                return FireResult.Dry;
            }
            chambered = false;
            _nextShot = Time.time + 60f / spec.rpm;
            LastShotTime = Time.time;

            Ballistics.Fire(owner, spec, muzzle.position, muzzle.forward);
            var fx = ImpactFx.Ensure();
            fx.MuzzleFlash(muzzle, spec.kind == WeaponKind.Shotgun ? 0.42f : spec.kind == WeaponKind.Carbine ? 0.34f : 0.22f);
            Sfx.Play(spec.fireSound, muzzle.position, 1f, 0.035f, 5f, 160f, 8);

            if (Mode == FireMode.Pump) { needsPump = true; _spent = true; }
            else
            {
                fx.EjectCase(eject, owner != null ? owner.Velocity : Vector3.zero, false);
                _cycle = 0f;
                if (magRounds > 0) { chambered = true; magRounds--; }
                else boltLocked = true;
            }
            return FireResult.Fired;
        }

        /// <summary>The bolt or slide goes home and strips the next round.</summary>
        public void Chamber()
        {
            boltLocked = false;
            if (!chambered && magRounds > 0) { chambered = true; magRounds--; }
        }

        public void PumpBack()
        {
            if (_spent) ImpactFx.Ensure().EjectCase(eject, owner != null ? owner.Velocity : Vector3.zero, true);
            _spent = false;
            Sfx.Play("pump_back", transform.position, 0.9f, 0.04f, 1f, 22f);
        }

        public void PumpForward()
        {
            needsPump = false;
            Chamber();
            Sfx.Play("pump_fwd", transform.position, 0.9f, 0.04f, 1f, 22f);
        }

        // ------------------------------------------------------------------ magazine handling (driven by the reload sequence)
        public void MagOut(Transform hand)
        {
            if (_mag == null) return;
            _outRounds = magRounds;
            magRounds = 0;
            _mag.SetParent(hand, true);
            _magHandPos = _mag.localPosition; _magHandRot = _mag.localRotation; _hasHandPose = true;
            Sfx.Play("mag_out", transform.position, 0.8f, 0.04f, 0.6f, 12f);
        }

        public void MagDrop(Vector3 velocity)
        {
            if (_mag == null) return;
            var copy = Instantiate(_mag.gameObject, _mag.position, _mag.rotation);
            copy.transform.localScale = _mag.lossyScale;
            SetLayer(copy.transform, Layers.Debris);
            var box = copy.AddComponent<BoxCollider>();
            var mf = copy.GetComponent<MeshFilter>();
            if (mf != null) { box.center = mf.sharedMesh.bounds.center; box.size = mf.sharedMesh.bounds.size; }
            var rb = copy.AddComponent<Rigidbody>();
            rb.mass = 0.15f;
            rb.linearVelocity = velocity + Vector3.down * 0.5f;
            rb.angularVelocity = Random.insideUnitSphere * 3f;
            copy.AddComponent<CaseRing>().Arm(true);
            Destroy(copy, 25f);
            _outRounds = 0;
            _mag.gameObject.SetActive(false);
        }

        public void MagStow()
        {
            if (_mag == null) return;
            if (_outRounds > 0) spares.Add(_outRounds);
            _outRounds = 0;
            _mag.gameObject.SetActive(false);
        }

        public void MagFresh(Transform hand)
        {
            if (_mag == null || spares.Count == 0) return;
            int best = 0;
            for (int i = 1; i < spares.Count; i++) if (spares[i] > spares[best]) best = i;
            _freshRounds = spares[best];
            spares.RemoveAt(best);
            _mag.SetParent(hand, false);
            if (_hasHandPose) { _mag.localPosition = _magHandPos; _mag.localRotation = _magHandRot; }
            _mag.gameObject.SetActive(true);
            if (_round) _round.gameObject.SetActive(_freshRounds > 0);
        }

        public void MagIn()
        {
            if (_mag == null) return;
            _mag.SetParent(_magParent, false);
            _mag.localPosition = _magRestPos; _mag.localRotation = _magRestRot;
            _mag.gameObject.SetActive(true);
            magRounds = _freshRounds > 0 ? _freshRounds : _outRounds;
            _freshRounds = _outRounds = 0;
            Sfx.Play("mag_in", transform.position, 0.9f, 0.04f, 0.6f, 14f);
        }

        /// <summary>Put the magazine back if a sequence was cut short (death, weapon swap).</summary>
        public void AbortHandling()
        {
            manualSlide = manualPump = 0f;
            ShellHide();
            if (_mag != null && _mag.parent != _magParent)
            {
                _mag.SetParent(_magParent, false);
                _mag.localPosition = _magRestPos; _mag.localRotation = _magRestRot;
                if (_freshRounds > 0) { magRounds = _freshRounds; _freshRounds = 0; }
                else if (_outRounds > 0) { magRounds = _outRounds; _outRounds = 0; }
            }
            if (_mag != null) _mag.gameObject.SetActive(true);
        }

        /// <summary>A loose shell appears in the loading hand, its middle at the given point.</summary>
        public void ShellShow(Transform hand, Vector3 at)
        {
            if (_round == null || MagazineFed) return;
            _round.gameObject.SetActive(true);
            _round.SetParent(transform, false);
            _round.rotation = transform.rotation;
            _round.position += at - _round.TransformPoint(_roundCentre);
            _round.SetParent(hand, true);
        }

        public void ShellHide()
        {
            if (_round == null || MagazineFed) return;
            _round.SetParent(transform, false);
            _round.gameObject.SetActive(false);
        }

        public void ShellIn()
        {
            ShellHide();
            if (shells <= 0 || magRounds >= spec.magSize) return;
            shells--; magRounds++;
            Sfx.Play("shell_in", transform.position, 0.8f, 0.05f, 0.6f, 12f);
        }

        /// <summary>What a shooter can tell by weight and a glance: never an exact number.</summary>
        public string RoughCount()
        {
            if (!MagazineFed) return magRounds == 0 ? "TUBE EMPTY" : magRounds >= spec.magSize ? "TUBE FULL" : $"TUBE {magRounds}";
            // during a check the magazine is in the hand, not in the weapon
            float f = (float)(magRounds + _outRounds) / spec.magSize;
            return f <= 0f ? "MAG EMPTY" : f < 0.25f ? "MAG LOW" : f < 0.6f ? "MAG ABOUT HALF" : f < 0.9f ? "MAG MOSTLY FULL" : "MAG FULL";
        }

        /// <summary>Move the parts. Called by the holder after the weapon itself has been placed this frame.</summary>
        public void Animate(float dt)
        {
            _cycle = Mathf.Min(1f, _cycle + dt / 0.075f);
            float cyc = _cycle < 1f ? 1f - Mathf.Abs(_cycle * 2f - 1f) : 0f;
            float s = Mathf.Max(Mathf.Max(cyc, manualSlide), boltLocked ? 1f : 0f);
            if (_pump) s = Mathf.Max(s, manualPump);
            if (_slide) _slide.localPosition = _slideRest + Vector3.back * (spec.slideTravel * s);
            if (_pump) _pump.localPosition = _pumpRest + Vector3.back * (spec.pumpTravel * manualPump);
            if (_trigger) _trigger.localRotation = _triggerRest * Quaternion.Euler(-13f * triggerPull, 0f, 0f);
            if (_round && MagazineFed && _mag != null && _mag.parent == _magParent) _round.gameObject.SetActive(magRounds > 0);
        }

        /// <summary>Let go of the weapon: it becomes a loose object on the floor.</summary>
        public void Drop(Vector3 velocity)
        {
            AbortHandling();
            transform.SetParent(null, true);
            SetLayer(transform, Layers.Debris);
            var b = new Bounds(transform.position, Vector3.zero);
            foreach (var r in GetComponentsInChildren<Renderer>()) b.Encapsulate(r.bounds);
            var box = gameObject.AddComponent<BoxCollider>();
            box.center = transform.InverseTransformPoint(b.center);
            Vector3 size = transform.InverseTransformVector(b.size);
            box.size = new Vector3(Mathf.Max(0.03f, Mathf.Abs(size.x)), Mathf.Max(0.05f, Mathf.Abs(size.y)), Mathf.Max(0.1f, Mathf.Abs(size.z)));
            var rb = gameObject.AddComponent<Rigidbody>();
            rb.mass = spec.kind == WeaponKind.Pistol ? 0.9f : 3.2f;
            rb.linearVelocity = velocity;
            rb.angularVelocity = Random.insideUnitSphere * 2f;
            enabled = false;
        }

        static void SetLayer(Transform t, int layer)
        {
            foreach (var c in t.GetComponentsInChildren<Transform>(true)) c.gameObject.layer = layer;
        }
    }
}
