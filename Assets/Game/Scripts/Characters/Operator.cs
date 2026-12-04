using System;
using Game.Combat;
using Game.Weapons;
using UnityEngine;
using Pose = Game.Weapons.Pose;

namespace Game.Characters
{
    /// <summary>What a pilot (human or AI) asks of the body this frame.</summary>
    public struct OperatorInput
    {
        public Vector2 move;        // x strafe, y forward, -1..1
        public Vector2 look;        // degrees this frame, x yaw, y pitch (up is positive)
        public bool sprint, crouch, ads, fire, firePressed, reload, check, inspect, mode, leanLeft, leanRight, jump, use;
        public int select;          // 1 primary, 2 sidearm, 0 no change
    }

    /// <summary>
    /// A fighter. The same component runs the player and the bots: movement, the procedurally animated body,
    /// weapon handling, wounds and death. There are no animation clips. Every frame the pose is solved from
    /// the state: feet are planted by the gait solver, the pelvis rides over them, the spine carries the aim,
    /// the weapon is a mass on springs held by two IK arms, and the head looks where the muzzle goes.
    /// The weapon is aimed directly by the pilot inside a free-aim zone; the torso, and the body camera
    /// clipped to it, only follows once the weapon reaches the edge of that zone.
    /// </summary>
    [RequireComponent(typeof(CharacterController))]
    public sealed class Operator : MonoBehaviour
    {
        /// <summary>How much of the body's motion reaches the recording camera: 0 gimbal-steady, 1 raw.</summary>
        public static float CameraShake = 0.4f;

        public int team;
        /// <summary>Place in the match's table; survives being killed and put back in.</summary>
        public int slot;
        public string callsign = "UNIT";
        public bool isPlayer;
        public float health = 100f;
        /// <summary>0 none, 1 plates, 2 plates and helmet. Everyone has plates unless the mode sells them.</summary>
        public int armour = 1;
        public bool defuseKit;
        /// <summary>Held in place (the buy period): can look and handle the weapon, cannot move or fire.</summary>
        public bool frozen;
        /// <summary>Kneeling over the charge: weapon down, no shooting.</summary>
        public bool busyHands;
        bool _wasBusy;
        public OperatorInput input;
        /// <summary>Set by an AI pilot: extra head turn while scanning, and a relaxed low carry between contacts.</summary>
        public float headScan;
        public bool relaxed;

        public OperatorRig rig;
        public Ragdoll ragdoll;
        public readonly Firearm[] weapons = new Firearm[2];
        public int active;
        public Transform cameraMount;

        public float AimYaw, AimPitch;
        public float Stress { get; private set; }
        public Vector3 Velocity { get; private set; }
        public bool Alive => !_dead;
        public bool IsViewed { get; set; }
        public Firearm Weapon => weapons[active];
        public float AdsAmount => _adsT;
        public bool Sprinting => _sprintT > 0.5f;
        public bool Busy => _seq != null || _swPhase != 0;
        public string SequenceName => _seq != null ? _seq.name : _swPhase != 0 ? "SWITCH" : null;
        public Vector3 EyePosition => rig.head.position + Vector3.up * 0.1f;
        public Vector3 ChestPosition => rig.chest.position + Vector3.up * 0.12f;
        public Operator LastAttacker { get; private set; }
        public Vector3 LastThreat { get; private set; }
        public float LastThreatTime { get; private set; } = -100f;
        public float LastHitTime { get; private set; } = -100f;
        public string Report { get; private set; }
        public float ReportTime { get; private set; } = -100f;
        public float DeathTime { get; private set; }
        public HitInfo KillingHit { get; private set; }
        public Locomotion Gait => _loco;

        public event Action<Operator, HitInfo> Died;
        public event Action<Operator> Shot;

        CharacterController _cc;
        readonly Locomotion _loco = new Locomotion();
        bool _dead;
        int _shellStage;            // pump shotgun loading: 0 none, 1 turning the gun over, 2 feeding shells, 3 turning it back
        float _bodyYaw, _bodyPitch, _wYaw, _wPitch;
        float _air, _rawYaw, _rawPitch, _hipYaw, _yawVel, _pitchVel, _hipVel, _leanVel, _seed;
        Quaternion _headRot = Quaternion.identity;
        bool _headSet;
        float _crouchT, _leanT, _adsT, _sprintT, _blockT, _relaxT, _fatigue, _breath, _vy, _limp, _flinch;
        Vector3 _vel, _accel, _flinchDir, _leftPalm;
        Vector2 _aimRate;
        HandlingSequence _seq;
        float _seqT;

        // switching: 1 put the weapon away, 2 move the firing hand across, 3 bring the other one up
        int _swPhase, _swTo;
        float _rhT, _lhHold = 1f, _lhFree;
        readonly float[] _stowT = { 0f, 1f };

        // things with weight
        Spring3 _poseP, _poseE, _seqP, _seqE;   // weapon pose in the aim frame (metres, degrees)
        Spring3 _recoilS, _camS, _shoveS, _slingS, _lhS;
        Spring _recoilBack, _rootY;
        FingerPose _fr, _fl;

        Vector3 _anchorChest, _camChest, _pouchChest, _beltHips, _slingPos, _holsterPos;
        Quaternion _slingRot, _holsterRot, _deathCam = Quaternion.identity;

        // ------------------------------------------------------------------ setup
        public void Setup(GameObject modelPrefab, int team, string callsign)
        {
            this.team = team; this.callsign = callsign;
            gameObject.layer = Layers.Character;
            _cc = GetComponent<CharacterController>();
            _cc.height = 1.8f; _cc.radius = 0.28f; _cc.center = new Vector3(0, 0.9f, 0);
            _cc.stepOffset = 0.32f; _cc.slopeLimit = 50f; _cc.skinWidth = 0.03f;

            var model = Instantiate(modelPrefab, transform);
            model.transform.localPosition = Vector3.zero;
            model.transform.localRotation = Quaternion.identity;
            Transform holster = null;
            foreach (var smr in model.GetComponentsInChildren<SkinnedMeshRenderer>())
            {
                smr.updateWhenOffscreen = true;
                if (smr.name == "Holster") holster = smr.transform;
            }
            rig = new OperatorRig(transform, model.transform);
            ragdoll = Ragdoll.Build(this, rig);

            Quaternion toChest = Quaternion.Inverse(rig.chest.rotation) * transform.rotation;
            Quaternion toHips = Quaternion.Inverse(rig.hips.rotation) * transform.rotation;
            _anchorChest = rig.chest.InverseTransformPoint(transform.TransformPoint(0f, 1.46f, 0f));
            _camChest = rig.chest.InverseTransformPoint(transform.TransformPoint(0f, 1.475f, 0.19f));
            _pouchChest = rig.chest.InverseTransformPoint(transform.TransformPoint(0.0f, 1.19f, 0.24f));
            _beltHips = rig.hips.InverseTransformPoint(transform.TransformPoint(-0.21f, 1.03f, 0.08f));
            // A long gun put away hangs on its sling across the front, muzzle down by the left thigh.
            _slingPos = rig.chest.InverseTransformPoint(transform.TransformPoint(0.13f, 1.21f, 0.185f));
            _slingRot = toChest * Quaternion.LookRotation(new Vector3(-0.50f, -0.84f, 0.16f), new Vector3(0.25f, 0.1f, 0.96f));
            // The pistol rides in the holster on the right hip: muzzle down, grip to the rear.
            Vector3 hip = new Vector3(0.235f, 0.98f, 0.0f);
            if (holster != null)
            {
                var b = holster.GetComponent<SkinnedMeshRenderer>().bounds;
                hip = transform.InverseTransformPoint(b.center) + new Vector3(0.012f, 0.085f, 0.0f);
            }
            _holsterPos = rig.hips.InverseTransformPoint(transform.TransformPoint(hip));
            _holsterRot = toHips * Quaternion.LookRotation(new Vector3(0f, -1f, 0.14f), new Vector3(0f, 0.14f, 1f));

            cameraMount = new GameObject("CameraMount").transform;
            cameraMount.SetParent(transform, false);
            _bodyYaw = AimYaw = _wYaw = _rawYaw = _hipYaw = transform.eulerAngles.y;
            _seed = UnityEngine.Random.value * 100f;
            var mm = Game.Match.MatchManager.Instance;
            if (modelPrefab.name.Contains("Black") && (mm == null || mm.Map == null))
            {
                // black kit under white skylights reads as grey clay: take it back down
                var dark = new MaterialPropertyBlock();
                dark.SetColor("_BaseColor", new Color(0.66f, 0.66f, 0.68f, 1f));
                foreach (var smr in model.GetComponentsInChildren<SkinnedMeshRenderer>()) smr.SetPropertyBlock(dark);
            }
            _loco.Footfall = Footfall;
            _loco.Reset(transform.position, _bodyYaw);
            _rootY.x = transform.position.y;
            _fr = _fl = FingerPose.Relaxed;
            if (Application.isMobilePlatform)
                foreach (var smrL in model.GetComponentsInChildren<SkinnedMeshRenderer>()) smrL.meshLodSelectionBias = 1f;
            if (Application.isMobilePlatform)
                foreach (var smr in model.GetComponentsInChildren<SkinnedMeshRenderer>())
                { smr.updateWhenOffscreen = false; smr.localBounds = new Bounds(Vector3.zero, new Vector3(4f, 4f, 4f)); }
        }

        public void Give(int slot, GameObject prefab, WeaponKind kind)
        {
            var go = Instantiate(prefab, transform);
            if (Application.isMobilePlatform)
                foreach (var mrL in go.GetComponentsInChildren<UnityEngine.Renderer>()) mrL.meshLodSelectionBias = 1f;
            var f = go.AddComponent<Firearm>();
            f.Init(WeaponSpec.Get(kind), this);
            weapons[slot] = f;
            _stowT[slot] = slot == active ? 0f : 1f;
            if (slot == active) { _poseP.Snap(f.spec.hip.pos); _poseE.Snap(f.spec.hip.euler); }
        }

        /// <summary>Hand over a weapon on the spot (bought, or picked up): what was in that slot is gone.</summary>
        public void Replace(int slot, GameObject prefab, WeaponKind kind, bool makeActive)
        {
            if (weapons[slot] != null) Destroy(weapons[slot].gameObject);
            weapons[slot] = null;
            _seq = null; _swPhase = 0; _shellStage = 0;
            if (makeActive) active = slot;
            Give(slot, prefab, kind);
            for (int i = 0; i < weapons.Length; i++) _stowT[i] = i == active ? 0f : 1f;
        }

        public void Face(float yaw)
        {
            _bodyYaw = AimYaw = _wYaw = _rawYaw = _hipYaw = yaw;
            AimPitch = _bodyPitch = _wPitch = _rawPitch = 0f;
            _yawVel = _pitchVel = _hipVel = 0f;
            _headSet = false;
            transform.rotation = Quaternion.Euler(0, yaw, 0);
            _loco.Reset(transform.position, yaw);
            _rootY.x = transform.position.y; _rootY.v = 0f;
        }

        // ------------------------------------------------------------------ frame
        void Update() { long _pt = Game.Mobile.PerfProbe.Now(); UpdateInner(); Game.Mobile.PerfProbe.OpUpd += Game.Mobile.PerfProbe.Now() - _pt; }
        void UpdateInner()
        {
            if (rig == null) return;
            if (_dead) { ragdoll.Tick(); return; }
            float dt = Time.deltaTime;
            var w = Weapon;
            if (frozen) { input.move = Vector2.zero; input.jump = input.sprint = input.fire = input.firePressed = false; }
            if (busyHands)
            {
                input.crouch = true; input.ads = input.fire = input.firePressed = input.sprint = input.jump = false; input.select = 0;
                relaxed = true; _wasBusy = true;
            }
            else if (_wasBusy) { _wasBusy = false; if (isPlayer) relaxed = false; }

            // --- the weapon is aimed directly; the torso follows at the edge of the free-aim zone
            AimYaw += input.look.x;
            AimPitch = Mathf.Clamp(AimPitch + input.look.y, -68f, 68f);
            if (dt > 1e-5f) _aimRate = Vector2.Lerp(_aimRate, input.look / dt, 1f - Mathf.Exp(-16f * dt));
            bool moving = input.move.sqrMagnitude > 0.04f;
            bool wantSprint = input.sprint && input.move.y > 0.5f && !input.crouch && !input.ads && _seq == null && _swPhase == 0 && _cc.isGrounded;
            float zoneYaw = wantSprint ? 1.5f : Mathf.Lerp(7f, 2.5f, _adsT), zonePitch = wantSprint ? 1.5f : Mathf.Lerp(5f, 2f, _adsT);
            float dy = Mathf.DeltaAngle(_rawYaw, AimYaw);
            if (Mathf.Abs(dy) > zoneYaw) _rawYaw += dy - Mathf.Sign(dy) * zoneYaw;
            float dp = AimPitch - _rawPitch;
            if (Mathf.Abs(dp) > zonePitch) _rawPitch += dp - Mathf.Sign(dp) * zonePitch;
            if (moving)
            {
                float k = 1f - Mathf.Exp(-1.8f * dt);
                _rawYaw = Mathf.LerpAngle(_rawYaw, AimYaw, k);
                _rawPitch = Mathf.Lerp(_rawPitch, AimPitch, k);
            }
            // A torso has mass too: it eases into a turn instead of snapping to the edge of the zone,
            // and the pelvis comes round after it, the feet last of all.
            _bodyYaw = Mathf.SmoothDampAngle(_bodyYaw, _rawYaw, ref _yawVel, 0.06f, 1500f, dt);
            _bodyPitch = Mathf.SmoothDamp(_bodyPitch, _rawPitch, ref _pitchVel, 0.06f, 1500f, dt);
            _hipYaw = Mathf.SmoothDampAngle(_hipYaw, _bodyYaw, ref _hipVel, moving ? 0.13f : 0.3f, 700f, dt);
            float wound = Mathf.DeltaAngle(_bodyYaw, _hipYaw);
            if (Mathf.Abs(wound) > 36f) _hipYaw = _bodyYaw + Mathf.Sign(wound) * 36f;
            transform.rotation = Quaternion.Euler(0f, _bodyYaw, 0f);

            // the weapon has mass: it trails the aim
            float follow = 1f - Mathf.Exp(-w.spec.inertia * dt);
            _wYaw = Mathf.LerpAngle(_wYaw, AimYaw, follow);
            _wPitch = Mathf.Lerp(_wPitch, AimPitch, follow);

            // --- stance blends
            Vector3 anchor = rig.chest.TransformPoint(_anchorChest);
            Quaternion aim = Quaternion.Euler(-_wPitch, _wYaw, 0f);
            float need = w.spec.length + 0.12f;
            float block = Physics.Raycast(anchor, aim * Vector3.forward, out var wall, need, Layers.World, QueryTriggerInteraction.Ignore)
                ? Mathf.Clamp01((need - wall.distance) / 0.28f) : 0f;
            _blockT = Mathf.MoveTowards(_blockT, block, dt * 5f);
            bool wantAds = input.ads && !wantSprint && _blockT < 0.3f && _swPhase == 0 && (_seq == null || !_seq.blocksFire);
            _adsT = Mathf.MoveTowards(_adsT, wantAds ? 1f : 0f, dt / w.spec.adsTime);
            _sprintT = Mathf.MoveTowards(_sprintT, wantSprint ? 1f : 0f, dt * 4.5f);
            _crouchT = Mathf.MoveTowards(_crouchT, input.crouch ? 1f : 0f, dt * 3.6f);
            bool easy = relaxed && !input.ads && !input.fire && _seq == null && Time.time - w.LastShotTime > 1.5f;
            _relaxT = Mathf.MoveTowards(_relaxT, easy ? 1f : 0f, dt * (easy ? 1.6f : 5f));
            float lean = (input.leanRight ? 1f : 0f) - (input.leanLeft ? 1f : 0f);
            _leanT = Mathf.SmoothDamp(_leanT, wantSprint ? 0f : lean, ref _leanVel, 0.13f, 12f, dt);
            _fatigue = Mathf.MoveTowards(_fatigue, wantSprint ? 1f : 0f, dt * (wantSprint ? 0.22f : 0.14f));
            _breath += dt * Mathf.Lerp(0.24f, 0.7f, _fatigue) * Mathf.PI * 2f;
            Stress = Mathf.MoveTowards(Stress, 0f, dt * 0.22f);
            _flinch = Mathf.MoveTowards(_flinch, 0f, dt * 3.2f);

            // --- movement
            float speed = wantSprint ? 4.7f : input.crouch ? 1.3f : _adsT > 0.5f ? 1.5f : 2.2f;
            speed *= Mathf.Lerp(1f, 0.55f, _limp) * Mathf.Lerp(0.8f, 1f, Mathf.Clamp01(health / 60f));
            Vector3 wish = transform.right * input.move.x + transform.forward * input.move.y;
            wish = Vector3.ClampMagnitude(wish, 1f) * speed;
            // getting up to speed and stopping take a moment, more so at a run
            bool grounded = _cc.isGrounded;
            if (grounded && _air > 0.22f)
            {
                // coming down: the knees take it, the kit and the weapon keep going for a moment
                float impact = Mathf.Clamp01(-_vy / 6f);
                _rootY.v -= 1.6f * impact;
                _poseP.v += new Vector3(0f, -0.9f, 0f) * impact;
                _poseE.v += new Vector3(160f, 0f, UnityEngine.Random.Range(-60f, 60f)) * impact;
                _slingS.v += new Vector3(60f, 0f, 0f) * impact;
                if (isPlayer || IsViewed) Kick(new Vector3(2.6f, 0f, UnityEngine.Random.Range(-0.8f, 0.8f)) * impact * Mathf.Lerp(0.5f, 1f, CameraShake));
                Sfx.Play("rattle", ChestPosition, 0.5f * impact, 0.1f, 0.8f, 12f);
            }
            _air = grounded ? 0f : _air + dt;
            if (input.jump && grounded && _crouchT < 0.3f && _seq == null && _swPhase == 0)
            {
                _vy = 3.5f;
                Sfx.Play("cloth", ChestPosition, 0.5f, 0.1f, 0.6f, 8f);
            }
            else if (grounded && _vy <= 0f) _vy = -1.5f;
            else _vy -= 9.81f * dt;
            _cc.height = Mathf.Lerp(1.8f, 1.25f, _crouchT);
            _cc.center = new Vector3(0f, _cc.height * 0.5f, 0f);
            Vector3 before = _vel;
            _vel = Vector3.Lerp(_vel, wish, 1f - Mathf.Exp(-(wish.sqrMagnitude > _vel.sqrMagnitude ? 6.5f : 8.5f) * dt));
            _cc.Move((_vel + Vector3.up * _vy) * dt);
            Velocity = _cc.velocity;
            if (dt > 1e-5f)
            {
                // from the commanded velocity, which is smooth; the measured one jitters with the frame time
                Vector3 a = transform.InverseTransformDirection((_vel - before) / dt);
                a.y = 0f;
                _accel = Vector3.Lerp(_accel, Vector3.ClampMagnitude(a, 14f), 1f - Mathf.Exp(-9f * dt));
            }
            _loco.Tick(dt, transform.position, _hipYaw, Velocity, _crouchT, _limp, _air > 0.12f);
            _rootY.Step(transform.position.y, 16f, 1f, dt);

            WeaponLogic(dt);

            // --- everything with weight settles
            _recoilS.Step(Vector3.zero, w.spec.recover * 2.1f, 0.62f, dt);
            _recoilBack.Step(0f, w.spec.recover * 2.4f, 0.7f, dt);
            _camS.Step(Vector3.zero, 30f, 0.5f, dt);
            _shoveS.Step(Vector3.zero, 17f, 0.55f, dt);
            Vector3 swing = new Vector3(-_accel.z * 1.1f, 0f, _accel.x * 1.1f);
            _slingS.Step(swing, 7.5f, 0.22f, dt);
            _slingS.x = Vector3.ClampMagnitude(_slingS.x, 16f);
        }

        void Footfall(Locomotion.Foot foot, float atSpeed)
        {
            Vector3 p = foot.pos + Vector3.up * 0.3f;
            Surface s = Physics.Raycast(p, Vector3.down, out var hit, 1f, Layers.World) ? Surfaces.Of(hit.collider, hit.point) : Surface.Concrete;
            float k = Mathf.InverseLerp(0.4f, 4.9f, atSpeed);
            float vol = Mathf.Lerp(0.14f, 0.85f, k) * Mathf.Lerp(1f, 0.5f, _crouchT);
            Sfx.Play(s == Surface.Wood ? "step_wood" : "step_concrete", foot.pos, vol, 0.08f, 1f, Mathf.Lerp(12f, 26f, k), 160);
            if (k > 0.45f && UnityEngine.Random.value < 0.6f) Sfx.Play("rattle", ChestPosition, 0.22f * k, 0.12f, 0.6f, 9f, 180);
            // the step goes up through the body: the weapon dips, a slung rifle swings, the camera gets a nudge
            _poseP.v += new Vector3(foot.sign * 0.05f, -0.22f, 0f) * (0.35f + k) * Mathf.Lerp(1f, 0.3f, _adsT);
            _poseE.v += new Vector3(55f, foot.sign * 35f, foot.sign * 60f) * (0.3f + k) * Mathf.Lerp(1f, 0.2f, _adsT);
            _slingS.v += new Vector3(UnityEngine.Random.Range(8f, 20f), 0f, foot.sign * 16f) * k;
            if (isPlayer || IsViewed) Kick(new Vector3(0.9f, foot.sign * 0.25f, foot.sign * 0.7f) * (0.25f + k) * CameraShake);
        }

        /// <summary>Knock the body camera (degrees of pitch, yaw, roll, roughly the peak excursion).</summary>
        public void Kick(Vector3 impulse) => _camS.v += impulse * 30f;

        // ------------------------------------------------------------------ weapon handling
        void WeaponLogic(float dt)
        {
            var w = Weapon;
            w.triggerPull = Mathf.MoveTowards(w.triggerPull, input.fire ? 1f : 0f, dt * 18f);

            if (_swPhase != 0) { SwitchTick(dt); return; }

            // looking the weapon over is dropped the moment it is needed
            if (_seq != null && _seq.name == "INSPECT" && (input.fire || input.ads || input.reload || input.sprint)) _seq = null;
            // a reload can be abandoned for the other weapon: the magazine goes back wherever it was heading
            bool swap = input.select != 0 && input.select - 1 != active && weapons[input.select - 1] != null;
            if (_seq != null && swap)
            {
                w.AbortHandling();
                _seq = null;
                _shellStage = 0;
            }

            if (_seq != null)
            {
                float before = _seqT;
                _seqT += dt * (1f + 0.22f * Stress);
                foreach (var a in _seq.actions) if (a.t > before && a.t <= _seqT) Act(a);
                w.manualSlide = HandlingSequence.Curve(_seq.slide, _seqT);
                w.manualPump = HandlingSequence.Curve(_seq.pump, _seqT);
                if (_seqT >= _seq.duration) EndSequence();
                return;
            }

            if (swap)
            {
                _swTo = input.select - 1; _swPhase = 1;
                Sfx.Play("cloth", ChestPosition, 0.45f, 0.1f, 0.6f, 8f);
                return;
            }
            if (input.mode) { w.CycleMode(); _poseE.v += new Vector3(0f, 0f, -90f); }
            if (w.needsPump) { Begin(Handling.PumpAction()); return; }
            if (input.reload && w.CanReload) { StartReload(); return; }
            if (input.check) { Begin(Handling.Check(w.spec)); return; }
            if (input.inspect) { Begin(Handling.Inspect(w.spec)); return; }

            bool ready = _sprintT < 0.25f && _blockT < 0.35f && _relaxT < 0.5f;
            bool pull = w.Mode == FireMode.Auto ? input.fire : input.firePressed;
            if (pull && ready)
            {
                var r = w.Fire();
                if (r == FireResult.Fired) OnShot(w);
                else if (r == FireResult.Dry) _poseE.v += new Vector3(-70f, 0f, 0f);
            }
        }

        void SwitchTick(float dt)
        {
            var a = weapons[active];
            bool pistol = a.spec.kind == WeaponKind.Pistol;
            switch (_swPhase)
            {
                case 1:
                    _stowT[active] = Mathf.MoveTowards(_stowT[active], 1f, dt / (pistol ? 0.30f : 0.42f));
                    if (_stowT[active] >= 1f)
                    {
                        _swPhase = 2; _rhT = 0f;
                        Sfx.Play(pistol ? "holster" : "cloth", a.transform.position, 0.6f, 0.08f, 0.6f, 8f);
                    }
                    break;
                case 2:
                    _rhT = Mathf.MoveTowards(_rhT, 1f, dt / 0.24f);
                    if (_rhT >= 1f)
                    {
                        active = _swTo; _rhT = 0f; _swPhase = 3;
                        var b = weapons[active];
                        _poseP.Snap(b.spec.hip.pos); _poseE.Snap(b.spec.hip.euler);
                        _seqP.Snap(Vector3.zero); _seqE.Snap(Vector3.zero);
                        Sfx.Play(b.spec.kind == WeaponKind.Pistol ? "holster" : "cloth", b.transform.position, 0.6f, 0.08f, 0.6f, 8f);
                    }
                    break;
                default:
                    _stowT[active] = Mathf.MoveTowards(_stowT[active], 0f, dt / (pistol ? 0.30f : 0.44f));
                    if (_stowT[active] <= 0f) _swPhase = 0;
                    break;
            }
        }

        public void StartReload()
        {
            var w = Weapon;
            if (_seq != null || _swPhase != 0 || !w.CanReload) return;
            if (w.MagazineFed) Begin(Handling.Reload(w.spec, w.Empty || w.magRounds == 0));
            else { _shellStage = 1; Begin(Handling.ShotgunStart()); }
        }

        void Begin(HandlingSequence s)
        {
            if (s == null) return;
            _seq = s; _seqT = 0f;
        }

        void EndSequence()
        {
            var w = Weapon;
            _seq = null;
            w.manualSlide = w.manualPump = 0f;
            if (_shellStage == 0) return;
            // Shells go in one at a time until the tube is full or the shooter needs the gun back.
            if (_shellStage < 3 && w.CanReload && !input.fire && !_dead)
            {
                _shellStage = 2;
                Begin(Handling.ShotgunShell());
            }
            else if (_shellStage < 3)
            {
                _shellStage = 3;
                Begin(Handling.ShotgunEnd());
            }
            else
            {
                _shellStage = 0;
                if (!w.chambered && w.magRounds > 0) w.needsPump = true;
            }
        }

        // Every manipulation is felt through the weapon: parts seating, springs slamming, the hand tugging.
        void Act(ActionKey a)
        {
            var w = Weapon;
            Transform hand = rig.L.hand;
            switch (a.action)
            {
                case HandlingAction.MagOut: w.MagOut(hand); Jolt(new Vector3(0f, -0.10f, 0f), new Vector3(8f, 0f, -10f)); break;
                case HandlingAction.MagDrop: w.MagDrop(Velocity); break;
                case HandlingAction.MagStow: w.MagStow(); Sfx.Play("cloth", hand.position, 0.4f, 0.1f, 0.5f, 6f); break;
                case HandlingAction.MagFresh: w.MagFresh(hand); Sfx.Play("cloth", hand.position, 0.3f, 0.1f, 0.5f, 6f); break;
                case HandlingAction.MagIn: w.MagIn(); Jolt(new Vector3(0f, 0.22f, 0f), new Vector3(-22f, 0f, 14f)); break;
                case HandlingAction.BoltHome:
                    w.Chamber(); Sfx.Play("bolt", w.transform.position, 0.9f, 0.04f, 0.8f, 18f);
                    Jolt(new Vector3(0f, 0f, 0.20f), new Vector3(14f, 0f, 0f));
                    break;
                case HandlingAction.ShellShow: w.ShellShow(hand, _leftPalm); break;
                case HandlingAction.ShellIn: w.ShellIn(); Jolt(new Vector3(0f, 0.05f, 0.12f), new Vector3(-6f, 0f, 0f)); break;
                case HandlingAction.PumpBack: w.PumpBack(); Jolt(new Vector3(0f, -0.03f, -0.30f), new Vector3(18f, 0f, 6f)); break;
                case HandlingAction.PumpForward: w.PumpForward(); Jolt(new Vector3(0f, 0.02f, 0.34f), new Vector3(-16f, 0f, -4f)); break;
                case HandlingAction.Report: Report = w.RoughCount(); ReportTime = Time.time; break;
                case HandlingAction.Sound: Sfx.Play(a.arg, w.transform.position, 0.8f); break;
            }
        }

        void Jolt(Vector3 metresPerSecond, Vector3 degreesPerSecond)
        {
            _seqP.v += metresPerSecond * 2.5f;
            _seqE.v += degreesPerSecond * 4f;
        }

        void OnShot(Firearm w)
        {
            var s = w.spec;
            float brace = Mathf.Lerp(1f, 0.72f, _adsT) * Mathf.Lerp(1f, 0.85f, _crouchT) * (1f + 0.5f * Stress);
            float kick = s.recover * 2.1f / 0.62f;      // impulse that makes the spring peak at the specified angle
            _recoilS.v += new Vector3(s.kickPitch * UnityEngine.Random.Range(0.8f, 1.2f), UnityEngine.Random.Range(-s.kickYaw, s.kickYaw),
                                      UnityEngine.Random.Range(-s.kickRoll, s.kickRoll)) * (kick * brace);
            _recoilBack.v += s.kickBack * s.recover * 2.4f / 0.6f;
            AimPitch += s.kickPitch * s.climb * brace;
            AimYaw += UnityEngine.Random.Range(-s.kickYaw, s.kickYaw) * 0.35f * brace;
            // the stock comes back into the shoulder: the torso rocks and the firing shoulder is pushed round
            _shoveS.v += new Vector3(s.camKick * 26f, s.camKick * 20f, 0f) * brace;
            Kick(new Vector3(-s.camKick, UnityEngine.Random.Range(-0.5f, 0.5f) * s.camKick, UnityEngine.Random.Range(-0.8f, 0.8f) * s.camKick));
            Shot?.Invoke(this);
        }

        // ------------------------------------------------------------------ wounds
        public void Suppress(float amount, Vector3 from)
        {
            Stress = Mathf.Max(Stress, amount);
            LastThreat = from; LastThreatTime = Time.time;
            if (IsViewed) Kick(UnityEngine.Random.insideUnitSphere * (2.2f * amount));
            _shoveS.v += new Vector3(-30f, UnityEngine.Random.Range(-20f, 20f), 0f) * amount;     // duck
        }

        public void TakeHit(HitInfo h)
        {
            if (_dead)
            {
                // a body on the floor still takes the round
                if (h.body != null) h.body.AddForceAtPosition(h.direction * 9f, h.point, ForceMode.Impulse);
                return;
            }
            if (h.shooter != null && h.shooter != this && h.shooter.team == team) return;
            bool rifle = h.weapon != null && h.weapon.kind == WeaponKind.Carbine;
            float mult;
            switch (h.zone)
            {
                case BodyZone.Head: mult = (rifle ? 5f : 3.6f) * (armour >= 2 ? (rifle ? 0.85f : 0.6f) : 1f); break;    // a helmet does not stop much
                case BodyZone.Chest: mult = armour == 0 ? (rifle ? 1.25f : 1.0f) : rifle ? 1.0f : 0.55f; break;         // plates stop pistol calibres
                case BodyZone.Abdomen: mult = 1.0f; break;
                case BodyZone.Arm: mult = 0.5f; break;
                default: mult = 0.6f; break;
            }
            health -= h.damage * mult;
            Stress = 1f;
            // the body gives with the hit, and a leg that has taken a round does not carry weight as before
            _flinch = 1f;
            _flinchDir = h.direction;
            if (h.zone == BodyZone.Leg) _limp = Mathf.Min(1f, _limp + 0.6f);
            LastAttacker = h.shooter;
            LastHitTime = Time.time;
            if (h.shooter != null) { LastThreat = h.shooter.transform.position; LastThreatTime = Time.time; }
            AimPitch += UnityEngine.Random.Range(-3f, 3f);
            AimYaw += UnityEngine.Random.Range(-4f, 4f);
            _poseE.v += UnityEngine.Random.insideUnitSphere * 220f;
            Kick(new Vector3(UnityEngine.Random.Range(-3f, 3f), UnityEngine.Random.Range(-3f, 3f), UnityEngine.Random.Range(-4f, 4f)));
            ImpactFx.Ensure().Blood(h.point, h.direction, health <= 0f);
            if (health <= 0f) Die(h);
            else if (UnityEngine.Random.value < 0.6f) Sfx.Play("grunt", EyePosition, 0.7f, 0.1f, 1f, 20f);
        }

        void Die(HitInfo h)
        {
            _dead = true;
            health = 0f;
            DeathTime = Time.time;
            KillingHit = h;
            var w = Weapon;
            _seq = null;
            _shellStage = 0;
            // from here on the camera rides the chest wherever physics takes it
            _deathCam = Quaternion.Inverse(rig.chest.rotation) * cameraMount.rotation;
            Vector3 v = Velocity;
            _cc.enabled = false;
            // what was slung or holstered stays on the body
            for (int i = 0; i < weapons.Length; i++)
                if (i != active && weapons[i] != null)
                    weapons[i].transform.SetParent(weapons[i].spec.kind == WeaponKind.Pistol ? rig.hips : rig.chest, true);
            // A hit to the head switches everything off at once; otherwise the body sags as tone fades.
            ragdoll.Activate(v, h.zone == BodyZone.Head ? 0.12f : 1f);
            // a bullet carries a few newton-seconds: enough to twist the part it hits, not to throw a person
            if (h.body != null) h.body.AddForceAtPosition(h.direction * (h.weapon != null && h.weapon.kind == WeaponKind.Carbine ? 7f : 5f), h.point, ForceMode.Impulse);
            if (w != null) w.Drop(v + transform.forward * 0.6f + Vector3.up * 0.4f);
            Sfx.Play("body_fall", transform.position + Vector3.up * 0.4f, 0.8f, 0.08f, 1.2f, 22f);
            ImpactFx.Ensure().BloodPool(rig.chest, 1.2f);
            Died?.Invoke(this, h);
        }

        // moving bodies shove loose things out of the way
        void OnControllerColliderHit(ControllerColliderHit hit)
        {
            var rb = hit.rigidbody;
            if (rb == null || rb.isKinematic) return;
            Vector3 push = hit.moveDirection;
            push.y = 0f;
            rb.AddForceAtPosition(push * 2.2f, hit.point, ForceMode.Impulse);
        }

        // ------------------------------------------------------------------ pose
        void LateUpdate() { long _pt = Game.Mobile.PerfProbe.Now(); LateUpdateInner(); Game.Mobile.PerfProbe.OpLate += Game.Mobile.PerfProbe.Now() - _pt; }
        void LateUpdateInner()
        {
            if (rig == null) return;
            if (_dead)
            {
                cameraMount.SetPositionAndRotation(rig.chest.TransformPoint(_camChest), rig.chest.rotation * _deathCam);
                return;
            }
            float dt = Time.deltaTime;
            rig.ResetPose();
            Transform tr = transform;
            Vector3 up = Vector3.up, fwd = tr.forward, right = tr.right;
            float runK = _loco.runK, amp = _loco.amp;
            var w = Weapon;
            bool longGun = w.spec.kind != WeaponKind.Pistol;
            float breath = Mathf.Sin(_breath), breathAmp = 0.35f + 1.1f * _fatigue;

            // --- pelvis rides over the feet
            float drop = 0.03f + 0.035f * amp * (1f - _sprintT) + 0.40f * Smooth(_crouchT);
            Vector3 hips = tr.TransformPoint(rig.hipsRestRoot);
            hips.y += _rootY.x - tr.position.y;                      // steps and stairs are taken up by the legs, not jolted through
            hips += up * (_loco.bob - drop) + right * (_loco.lateral + _leanT * 0.08f) - fwd * (0.05f * _crouchT);
            hips += tr.TransformDirection(new Vector3(_accel.x, 0f, _accel.z)) * -0.004f;   // the body trails its own acceleration
            // nobody stands like a statue: weight drifts from foot to foot
            float still = 1f - amp, drift = Time.time * 0.19f + _seed;
            hips += (right * (Mathf.PerlinNoise(drift, 1.7f) - 0.5f) * 0.034f + fwd * (Mathf.PerlinNoise(3.3f, drift) - 0.5f) * 0.02f) * still;
            float hipTwist = Mathf.DeltaAngle(_bodyYaw, _hipYaw);
            float aimYawOff = Mathf.DeltaAngle(_bodyYaw, _wYaw) * 0.5f, aimPitchOff = (_wPitch - _bodyPitch) * 0.5f;
            float idleRoll = (Mathf.PerlinNoise(drift * 1.3f, 9.1f) - 0.5f) * 3.2f * still;
            rig.hips.position = hips;

            // --- spine: bladed stance, aim pitch, crouch and sprint lean, side lean, counter-rotation against the hips
            float blade = (longGun ? 17f : 7f) * (1f - _sprintT) * (1f - 0.5f * _relaxT);
            OperatorRig.Twist(rig.hips, up, blade * 0.35f + _loco.pelvisYaw + hipTwist);
            OperatorRig.Twist(rig.hips, fwd, _loco.pelvisRoll);
            // the shoulders stay on the aim while the hips lag, and they lean into wherever the muzzle has gone in its zone
            OperatorRig.Twist(rig.spine, up, blade * 0.3f - _loco.pelvisYaw * 0.55f + _shoveS.x.y * 0.4f - hipTwist * 0.5f + aimYawOff * 0.4f);
            OperatorRig.Twist(rig.chest, up, blade * 0.35f - _loco.pelvisYaw * 0.4f + _shoveS.x.y * 0.6f - hipTwist * 0.5f + aimYawOff * 0.6f);
            float forwardLean = 9f * _crouchT + 12f * _sprintT + 5f * amp + Mathf.Clamp(_accel.z, -8f, 8f) * 0.7f;
            OperatorRig.Twist(rig.spine, right, -(_bodyPitch + aimPitchOff) * 0.38f + forwardLean * 0.6f - _shoveS.x.x * 0.4f);
            OperatorRig.Twist(rig.chest, right, -(_bodyPitch + aimPitchOff) * 0.42f + forwardLean * 0.4f - _shoveS.x.x * 0.6f - breath * breathAmp);
            float sideLean = -_leanT * 8f - _loco.pelvisRoll * 0.6f - Mathf.Clamp(_accel.x, -8f, 8f) * 0.45f;
            OperatorRig.Twist(rig.spine, fwd, sideLean + idleRoll);
            OperatorRig.Twist(rig.chest, fwd, -_leanT * 8f);
            if (_flinch > 0f)
            {
                Vector3 axis = Vector3.Cross(up, _flinchDir);
                if (axis.sqrMagnitude > 1e-4f)
                {
                    float deg = 11f * _flinch * _flinch;
                    OperatorRig.Twist(rig.spine, axis.normalized, deg * 0.5f);
                    OperatorRig.Twist(rig.chest, axis.normalized, deg * 0.5f);
                }
            }

            // --- head: the eyes go where the muzzle goes (and a little ahead of a turn); cheek on the stock when shouldered
            float headYaw = Mathf.Clamp(Mathf.DeltaAngle(_bodyYaw, AimYaw + headScan) + Mathf.Clamp(_aimRate.x * 0.06f, -18f, 18f), -72f, 72f);
            float cheek = longGun ? _adsT : 0f;
            Quaternion look = Quaternion.Euler(-AimPitch * 0.85f + 7f * cheek + 4f * _crouchT, _bodyYaw + headYaw, -9f * cheek - _leanT * 5f);
            _headRot = _headSet ? Quaternion.Slerp(_headRot, look, 1f - Mathf.Exp(-11f * dt)) : look;
            _headSet = true;
            rig.LookHead(_headRot);

            // --- legs: each foot where the gait solver put it
            Vector3 hipDrop = Vector3.zero;
            for (int pass = 0; pass < 2; pass++)
            {
                float worst = 0f;
                for (int i = 0; i < 2; i++)
                {
                    var leg = i == 0 ? rig.legR : rig.legL;
                    var foot = i == 0 ? _loco.R : _loco.L;
                    float heelUp = Mathf.Max(0f, Mathf.Sin(foot.pitch * Mathf.Deg2Rad));
                    Quaternion heading = Quaternion.Euler(0f, foot.yaw, 0f);
                    Vector3 ankle = foot.pos + up * (leg.footRestRoot.y + heelUp * 0.10f) + heading * Vector3.forward * (heelUp * 0.03f);
                    if (pass == 0)
                    {
                        worst = Mathf.Max(worst, Vector3.Distance(leg.upper.position, ankle) - leg.length * 0.985f);
                        continue;
                    }
                    Vector3 pole = Quaternion.Euler(0f, Mathf.LerpAngle(_hipYaw, foot.yaw, 0.5f), 0f) * Vector3.forward + right * (leg.sign * (0.22f + 0.5f * _crouchT));
                    rig.SolveLeg(leg, ankle, pole, Quaternion.Euler(foot.pitch, foot.yaw, 0f), Mathf.Max(0f, foot.pitch) * 0.6f);
                }
                // a leg is never stretched past straight: the pelvis comes down instead
                if (pass == 0 && worst > 0f) rig.hips.position -= up * Mathf.Min(worst * 1.2f, 0.25f);
            }

            // --- weapons: the one in the hands, and whatever hangs on the body
            PlaceWeapons(w, dt);
            SolveArms(w, dt);

            // --- body camera: clipped to the chest. It goes where the torso goes; how much of the walk
            // reaches the picture is the stabilisation setting.
            float shake = CameraShake, t = Time.time;
            float ph = _loco.phase * Mathf.PI * 2f;
            Vector3 sway = new Vector3(
                Mathf.Sin(ph * 2f) * Mathf.Lerp(0.45f, 1.0f, runK) * amp + (Mathf.PerlinNoise(t * 0.8f, 3.1f) - 0.5f) * 0.9f,
                Mathf.Sin(ph) * Mathf.Lerp(0.35f, 0.7f, runK) * amp + (Mathf.PerlinNoise(5.3f, t * 0.7f) - 0.5f) * 0.9f,
                Mathf.Cos(ph) * Mathf.Lerp(0.9f, 1.8f, runK) * amp + (Mathf.PerlinNoise(t * 0.5f, 9.7f) - 0.5f) * 1.0f) * shake;
            sway.x += -breath * breathAmp * 0.35f;
            sway *= 1f + Stress * 0.5f;
            Quaternion mount = Quaternion.Euler(-_bodyPitch + sway.x + _camS.x.x, _bodyYaw + sway.y + _camS.x.y, -_leanT * 13f + sway.z + _camS.x.z);
            Vector3 lens = rig.chest.TransformPoint(_camChest);
            lens -= (up * _loco.bob + right * _loco.lateral) * (1f - shake);
            cameraMount.SetPositionAndRotation(lens, mount);
        }

        // Where a stowed weapon sits on the body right now.
        void StowPose(Firearm f, out Vector3 pos, out Quaternion rot)
        {
            if (f.spec.kind == WeaponKind.Pistol)
            {
                pos = rig.hips.TransformPoint(_holsterPos);
                rot = rig.hips.rotation * _holsterRot;
                return;
            }
            pos = rig.chest.TransformPoint(_slingPos);
            // it hangs: every step and every start or stop sets it swinging
            rot = Quaternion.AngleAxis(_slingS.x.x, transform.right) * Quaternion.AngleAxis(_slingS.x.z, transform.forward) * (rig.chest.rotation * _slingRot);
        }

        void PlaceWeapons(Firearm w, float dt)
        {
            for (int i = 0; i < weapons.Length; i++)
            {
                var f = weapons[i];
                if (f == null) continue;
                StowPose(f, out var sp, out var sr);
                if (f == w)
                {
                    ReadyPose(f, dt, out var rp, out var rr);
                    float k = Smooth(_stowT[i]);
                    // drawn and put away along an arc, not through the body
                    sp = Vector3.Lerp(rp, sp, k) + (transform.forward * 0.07f + Vector3.up * 0.04f) * Mathf.Sin(k * Mathf.PI);
                    sr = Quaternion.Slerp(rr, sr, k);
                }
                f.transform.SetPositionAndRotation(sp, sr);
                f.Animate(dt);
            }
        }

        void ReadyPose(Firearm w, float dt, out Vector3 pos, out Quaternion rot)
        {
            var sp = w.spec;
            Pose p = Pose.Lerp(sp.hip, sp.ads, Smooth(_adsT));
            p = Pose.Lerp(p, sp.low, Mathf.Max(Smooth(_sprintT), Smooth(_relaxT) * 0.7f));
            p = Pose.Lerp(p, sp.blocked, Smooth(_blockT));
            float t = Time.time, steady = Mathf.Lerp(1f, 0.25f, _adsT);
            float ph = _loco.phase * Mathf.PI * 2f, amp = _loco.amp, runK = _loco.runK;

            // carried at a run, the weapon pumps with the arms
            p.pos += new Vector3(Mathf.Sin(ph) * 0.022f, Mathf.Abs(Mathf.Sin(ph)) * 0.012f, Mathf.Cos(ph) * 0.02f) * (_sprintT * amp);
            p.euler += new Vector3(Mathf.Sin(ph * 2f) * 3f, Mathf.Sin(ph) * 6f, Mathf.Sin(ph) * 5f) * (_sprintT * amp);
            // inertia: it lags a turn and rolls into it, hangs back when the body accelerates, cants when strafing
            Vector2 rate = Vector2.ClampMagnitude(_aimRate, 420f);
            p.euler += new Vector3(rate.y * 0.010f, -rate.x * 0.014f, -rate.x * 0.022f) * steady;
            p.pos += new Vector3(-rate.x * 0.00006f, -rate.y * 0.00004f, 0f) * steady;
            p.pos += new Vector3(-_accel.x, 0f, -_accel.z) * (0.0022f * steady);
            p.euler.z += -Mathf.Clamp(_accel.x, -8f, 8f) * 0.5f * steady - _leanT * 6f;
            // breathing lifts and lowers the muzzle
            p.euler.x += -Mathf.Sin(_breath) * (0.12f + 0.5f * _fatigue) * Mathf.Lerp(1f, 0.55f, _adsT);
            p.pos.y += Mathf.Sin(_breath) * 0.0015f * (1f + 2f * _fatigue);

            float om = sp.inertia, zeta = 0.68f;
            _poseP.Step(p.pos, om, zeta, dt);
            _poseE.Step(p.euler, om, zeta, dt);
            Pose seq = _seq != null ? _seq.GunAt(_seqT) : default;
            _seqP.Step(seq.pos, 15f, 0.62f, dt);
            _seqE.Step(seq.euler, 15f, 0.62f, dt);

            // hands are never perfectly still
            float swayAmp = Mathf.Lerp(0.55f, 0.2f, _adsT) * (1f + Stress * 1.6f + _fatigue * 1.3f) * Mathf.Lerp(1f, 0.75f, _crouchT) * (1f + amp * Mathf.Lerp(0.5f, 0.2f, _adsT));
            Vector3 swayE = new Vector3((Mathf.PerlinNoise(t * 0.7f, 1.3f) - 0.5f) * 2f, (Mathf.PerlinNoise(2.1f, t * 0.6f) - 0.5f) * 2f, Mathf.PerlinNoise(t * 0.5f, 7.7f) - 0.5f) * swayAmp;

            Quaternion aim = Quaternion.Euler(-_wPitch, _wYaw, 0f);
            // Shouldered, the sights are brought up in front of the lens, wherever the torso has carried it.
            Vector3 anchor = Vector3.Lerp(rig.chest.TransformPoint(_anchorChest),
                rig.chest.TransformPoint(_camChest) - aim * new Vector3(0f, 0.015f, 0.19f), Smooth(_adsT));
            Vector3 rec = _recoilS.x;
            rot = aim * Quaternion.Euler(_poseE.x) * Quaternion.Euler(_seqE.x) * Quaternion.Euler(swayE) * Quaternion.Euler(-rec.x, rec.y, rec.z);
            pos = anchor + aim * (_poseP.x + _seqP.x) + rot * Vector3.back * _recoilBack.x;
        }

        void GripFrame(Firearm f, out Vector3 wrist, out Vector3 dir, out Vector3 palm)
        {
            Transform wt = f.transform;
            dir = wt.TransformDirection(f.spec.right.dir);
            palm = wt.TransformDirection(f.spec.right.palm);
            wrist = wt.TransformPoint(f.spec.right.pos) - dir * 0.085f - palm * 0.03f;
        }

        void SolveArms(Firearm w, float dt)
        {
            var sp = w.spec;
            Transform tr = transform;
            float fk = 1f - Mathf.Exp(-16f * dt);

            // --- firing hand: on the grip; between weapons it travels from one grip to the other
            GripFrame(w, out var rw, out var rd, out var rp);
            float onGrip = 1f;
            if (_swPhase == 2 && weapons[_swTo] != null)
            {
                GripFrame(weapons[_swTo], out var bw, out var bd, out var bp);
                float k = Smooth(_rhT);
                rw = Vector3.Lerp(rw, bw, k) + (tr.right * 0.05f + tr.forward * 0.04f) * Mathf.Sin(k * Mathf.PI);
                rd = Vector3.Slerp(rd, bd, k); rp = Vector3.Slerp(rp, bp, k);
                onGrip = Mathf.Abs(k - 0.5f) * 2f;
            }
            Vector3 elbowR = new Vector3(0.55f, -0.8f, -0.25f + 0.2f * _adsT);
            rig.SolveArm(rig.R, rw, rd, rp, tr.TransformDirection(elbowR), 0.3f + 0.15f * _adsT);
            var fr = sp.right.fingers;
            bool onTrigger = (_adsT > 0.4f || input.fire || Time.time - w.LastShotTime < 1.5f) && _seq == null && _swPhase == 0;
            fr.index = (onTrigger ? 0.42f : 0.1f) + w.triggerPull * 0.22f;   // trigger discipline: indexed along the frame
            if (_seq != null && _seq.index.Count > 0) fr.index = HandlingSequence.Curve(_seq.index, _seqT);
            fr = FingerPose.Lerp(FingerPose.Relaxed, fr, onGrip);
            _fr = FingerPose.Lerp(_fr, fr, fk);
            rig.SetFingers(rig.R, _fr);

            // --- support hand: on its grip, wherever the current manipulation needs it, or off the weapon
            Resolve(new HandKey { space = HandSpace.Grip }, w, out var lp, out var ld, out var lpalm, out float curl);
            FingerPose fl = sp.left.fingers;
            bool free = false;
            if (_seq != null && _seq.HandSpan(_seqT, out var k0, out var k1, out var k2, out var k3, out float u))
            {
                Resolve(k0, w, out var p0, out _, out _, out _);
                Resolve(k1, w, out var p1, out var d1, out var n1, out float c1);
                Resolve(k2, w, out var p2, out var d2, out var n2, out float c2);
                Resolve(k3, w, out var p3, out _, out _, out _);
                // hands move along curves and sag a little on a long reach, never in straight lines
                Vector3 line = Vector3.Lerp(p1, p2, u);
                Vector3 curve = 0.5f * (2f * p1 + (p2 - p0) * u + (2f * p0 - 5f * p1 + 4f * p2 - p3) * (u * u) + (3f * p1 - p0 - 3f * p2 + p3) * (u * u * u));
                float reach = Vector3.Distance(p1, p2);
                lp = Vector3.Lerp(line, curve, 0.6f) + Vector3.down * (0.05f * Mathf.Clamp01(reach / 0.45f) * Mathf.Sin(u * Mathf.PI));
                ld = Vector3.Slerp(d1, d2, u).normalized;
                lpalm = Vector3.Slerp(n1, n2, u).normalized;
                curl = Mathf.Lerp(c1, c2, u);
                fl = new FingerPose(curl, curl, curl * 0.7f);
                free = k1.space != HandSpace.Grip || k2.space != HandSpace.Grip;
            }
            // while the hand is travelling it trails and settles; clamped on the weapon it does not
            _lhFree = Mathf.MoveTowards(_lhFree, free ? 1f : 0f, dt * 7f);
            Vector3 local = rig.chest.InverseTransformPoint(lp);
            if (_lhFree <= 0f) _lhS.Snap(local);
            else lp = Vector3.Lerp(lp, rig.chest.TransformPoint(_lhS.Step(local, 17f, 0.85f, dt)), _lhFree);

            float hold = _swPhase == 0 || _swPhase == 3 ? 1f - _stowT[active] : 0f;
            _lhHold = Mathf.MoveTowards(_lhHold, hold, dt * 4.5f);
            if (_lhHold < 0.999f)
            {
                // off the weapon the hand hangs ready by the belt
                float k = Smooth(_lhHold);
                Quaternion q = tr.rotation;
                lp = Vector3.Lerp(tr.TransformPoint(new Vector3(-0.23f, 0.99f, 0.15f)), lp, k);
                ld = Vector3.Slerp(q * new Vector3(0.15f, -0.85f, 0.5f).normalized, ld, k);
                lpalm = Vector3.Slerp(q * new Vector3(0.95f, 0f, -0.3f).normalized, lpalm, k);
                fl = FingerPose.Lerp(FingerPose.Relaxed, fl, k);
            }
            _leftPalm = lp;
            Vector3 lw = lp - ld * 0.085f - lpalm * 0.03f;
            rig.SolveArm(rig.L, lw, ld, lpalm, tr.TransformDirection(new Vector3(-0.5f, -0.85f, -0.15f)), 0.3f);
            _fl = FingerPose.Lerp(_fl, fl, fk);
            rig.SetFingers(rig.L, _fl);
        }

        void Resolve(HandKey key, Firearm w, out Vector3 pos, out Vector3 dir, out Vector3 palm, out float curl)
        {
            var sp = w.spec;
            curl = key.curl;
            switch (key.space)
            {
                case HandSpace.Grip:
                    pos = w.LeftGripPart.TransformPoint(w.LeftGripLocal);
                    dir = w.transform.TransformDirection(sp.left.dir);
                    palm = w.transform.TransformDirection(sp.left.palm);
                    curl = sp.left.fingers.grip;
                    break;
                case HandSpace.Weapon:
                    pos = w.transform.TransformPoint(key.pos);
                    dir = w.transform.TransformDirection(key.dir);
                    palm = w.transform.TransformDirection(key.palm);
                    break;
                case HandSpace.Chest:
                    pos = rig.chest.TransformPoint(_pouchChest) + transform.rotation * key.pos;
                    dir = transform.rotation * key.dir; palm = transform.rotation * key.palm;
                    break;
                default:
                    pos = rig.hips.TransformPoint(_beltHips) + transform.rotation * key.pos;
                    dir = transform.rotation * key.dir; palm = transform.rotation * key.palm;
                    break;
            }
        }

        static float Smooth(float k) => k * k * (3f - 2f * k);
    }
}
