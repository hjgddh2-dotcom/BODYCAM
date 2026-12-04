using Game.Characters;
using Game.Demo;
using Game.Rendering;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Game.Player
{
    public enum ViewMode { Bodycam, Chase, Free }

    /// <summary>
    /// The recording camera. It is clipped to the chest of whoever is being watched, so it sees what the torso
    /// points at, shakes with every step and shot, and goes down with the body when its wearer is killed.
    /// </summary>
    [DefaultExecutionOrder(100)]
    [RequireComponent(typeof(Camera))]
    public sealed class BodycamRig : MonoBehaviour
    {
        public Operator target;
        public float fov = 100f, adsFov = 84f;
        public ViewMode mode = ViewMode.Bodycam;
        public Vector3 chaseOffset = new Vector3(0.9f, 0.35f, -2.4f);
        public float chaseYaw;
        public bool chaseCollide = true;

        /// <summary>1 while the picture is clean, falls to 0 after the wearer dies.</summary>
        public float Signal { get; private set; } = 1f;

        Camera _cam;
        BodycamLens _lens;
        FlyCamera _fly;
        AudioLowPassFilter _lowPass;
        Volume _volume;
        ColorAdjustments _color;
        Vignette _vignette;
        MotionBlur _blur;
        Bloom _bloom;
        float _grain0, _compression0, _hurt, _lastHealth = 100f;
        bool _snap = true;

        void Awake()
        {
            _cam = GetComponent<Camera>();
            _lens = GetComponent<BodycamLens>();
            _fly = GetComponent<FlyCamera>();
            if (_fly != null) _fly.enabled = false;
            _lowPass = GetComponent<AudioLowPassFilter>();
            if (_lowPass == null) _lowPass = gameObject.AddComponent<AudioLowPassFilter>();
            _lowPass.cutoffFrequency = 22000f;
            if (_lens != null) { _grain0 = _lens.grainAmount; _compression0 = _lens.compressionAmount; }

            // A second volume on top of the scene grade carries what the wearer goes through.
            var go = new GameObject("Wearer Volume");
            go.transform.SetParent(transform, false);
            _volume = go.AddComponent<Volume>();
            _volume.isGlobal = true;
            _volume.priority = 30;
            var profile = ScriptableObject.CreateInstance<VolumeProfile>();
            _color = profile.Add<ColorAdjustments>();
            _color.saturation.overrideState = true;
            _color.colorFilter.overrideState = true;
            _vignette = profile.Add<Vignette>();
            _vignette.intensity.overrideState = true;
            _vignette.smoothness.overrideState = true;
            _vignette.smoothness.value = 0.5f;
            // smear on fast pans is part of what makes a wide lens tiring to watch: it follows the stabilisation setting
            _blur = profile.Add<MotionBlur>();
            _blur.intensity.overrideState = true;
            // phone EFFECTS setting: this volume outranks the scene grade, so a zero here switches bloom off
            _bloom = profile.Add<Bloom>();
            _bloom.intensity.overrideState = true;
            _bloom.intensity.value = 0f;
            _bloom.active = false;
            _volume.profile = profile;
        }

        public void SetTarget(Operator op)
        {
            if (target != null) target.IsViewed = false;
            target = op;
            _snap = true;
            _hurt = 0f;
            if (op != null) { op.IsViewed = true; _lastHealth = op.health; }
        }

        public void SetMode(ViewMode m)
        {
            mode = m;
            if (_fly != null)
            {
                _fly.enabled = m == ViewMode.Free;
                if (m == ViewMode.Free) _fly.Teleport(transform.position, transform.eulerAngles.y, Mathf.DeltaAngle(0f, transform.eulerAngles.x));
            }
            if (_lens != null) _lens.enabled = m == ViewMode.Bodycam;
            _snap = true;
        }

        void LateUpdate()
        {
            float dt = Time.deltaTime;
            _blur.intensity.value = Game.Mobile.MobileSettings.NoBlur ? 0f : Mathf.Lerp(0.06f, 0.3f, Operator.CameraShake);
            _bloom.active = Game.Mobile.MobileSettings.NoBloom;
            if (target == null || target.cameraMount == null) return;

            // --- what the wearer feels
            if (target.health < _lastHealth - 0.5f) _hurt = 1f;
            _lastHealth = target.health;
            _hurt = Mathf.MoveTowards(_hurt, 0f, dt * 0.9f);
            float dead = target.Alive ? 0f : Mathf.Clamp01((Time.time - target.DeathTime) / 3.5f);
            Signal = Mathf.MoveTowards(Signal, target.Alive ? 1f : 1f - dead, dt * 4f);
            float wounded = target.Alive ? Mathf.Clamp01(1f - target.health / 100f) : 1f;
            float stress = target.Alive ? target.Stress : 0f;
            // what the wearer goes through belongs to the wearer's own camera, not to the free or outside view
            if (mode != ViewMode.Bodycam) { wounded = 0f; stress = 0f; dead = 0f; _hurt = 0f; }
            _color.saturation.value = -Mathf.Max(55f * wounded, 100f * dead) - 18f * stress;
            _color.colorFilter.value = Color.Lerp(Color.white, new Color(1f, 0.72f, 0.7f), _hurt * 0.6f) * Mathf.Lerp(1f, 0.45f, dead);
            _vignette.intensity.value = Mathf.Clamp01(0.26f * stress + 0.34f * _hurt + 0.2f * wounded + 0.3f * dead);
            float cutoff = Mathf.Lerp(22000f, 1500f, Mathf.Max(stress * 0.75f, _hurt)) * Mathf.Lerp(1f, 0.25f, dead);
            _lowPass.cutoffFrequency = Mathf.Lerp(_lowPass.cutoffFrequency, cutoff, 1f - Mathf.Exp(-6f * dt));
            if (_lens != null)
            {
                _lens.grainAmount = _grain0 + 0.11f * dead + 0.03f * _hurt;
                _lens.compressionAmount = Mathf.Clamp01(_compression0 + 0.3f * dead);
            }

            if (mode == ViewMode.Free) return;
            Transform m = target.cameraMount;
            if (mode == ViewMode.Chase)
            {
                // Outside view for checking poses and for showing off the animation.
                Quaternion yaw = Quaternion.Euler(0f, target.AimYaw + chaseYaw, 0f);
                Vector3 focus = target.ChestPosition;
                Vector3 pos = focus + yaw * chaseOffset;
                if (chaseCollide && Physics.Linecast(focus, pos, out var hit, Layers.World)) pos = hit.point + (focus - pos).normalized * 0.15f;
                transform.SetPositionAndRotation(pos, Quaternion.LookRotation(focus + yaw * Vector3.forward * 1.5f - pos));
                _cam.fieldOfView = 62f;
                return;
            }

            // The mount is strapped on, not bolted: it lags the torso by a hair.
            Quaternion rot = _snap ? m.rotation : Quaternion.Slerp(transform.rotation, m.rotation, 1f - Mathf.Exp(-38f * dt));
            _snap = false;
            transform.SetPositionAndRotation(m.position, rot);
            _cam.fieldOfView = Mathf.Lerp(fov, adsFov, target.Alive ? Mathf.SmoothStep(0f, 1f, target.AdsAmount) : 0f);
        }
    }
}
