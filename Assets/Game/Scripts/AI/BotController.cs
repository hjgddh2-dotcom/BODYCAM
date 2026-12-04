using Game.Characters;
using Game.Match;
using Game.Weapons;
using Game.World;
using UnityEngine;
using UnityEngine.AI;

namespace Game.AI
{
    /// <summary>
    /// A bot plays through the same input the player has: it turns the weapon at a human rate, has to see a
    /// target before it reacts, takes time to settle the sights, fires in bursts and reloads behind something.
    /// It is given no information a person in its boots would not have.
    /// </summary>
    /// <summary>What the team wants from one bot right now (the bomb mode gives these out).</summary>
    public struct BotOrder
    {
        public bool valid;
        public Vector3 goal, look;      // where to be, and what to watch from there
        public bool run;                // cross the ground quickly
        public bool hold;               // stay there once arrived
        public bool use;                // work on the charge there (set it, or make it safe)
        public bool crouch;
        public bool strict;             // do not go after contacts: the job comes first
    }

    [DefaultExecutionOrder(-50)]
    public sealed class BotController : MonoBehaviour
    {
        public Operator op;
        public float skill = 0.6f;          // 0 green, 1 veteran
        public BotOrder order;

        /// <summary>For test runs: how often a bot was wedged, and how often it had to be lifted back onto the walkable mesh.</summary>
        public static int StuckEvents, Rescues;
        public static readonly System.Collections.Generic.List<string> StuckLog = new System.Collections.Generic.List<string>();
        public float Travelled { get; private set; }
        public bool Sees => _visible && _target != null && _target.Alive;

        Vector3 _prevPos, _goalAsked, _probePos;
        float _probeAt;
        bool _atPost, _moved;
        int _stuckStage;
        float _sideStep, _sideUntil;

        NavMeshAgent _agent;
        Operator _target;
        Vector3 _lastSeen, _goal, _lookPoint, _aimError;
        float _lastSeenTime = -100f, _seenSince, _nextThink, _nextGoal, _burstLeft, _pauseUntil, _strafe, _strafeUntil, _scanYaw, _nextScan;
        float _holdUntil, _checkedMag, _stuck, _startDelay, _headScan;
        bool _visible, _hasGoal, _crouch;
        int _lane;

        public Operator Target => _target;

        public void Init(Operator o, int lane, float skillLevel)
        {
            op = o; _lane = lane; skill = skillLevel;
            _agent = gameObject.AddComponent<NavMeshAgent>();
            _agent.updatePosition = false;
            _agent.updateRotation = false;
            _agent.updateUpAxis = false;
            _agent.radius = 0.3f;
            _agent.height = 1.8f;
            _agent.speed = 2.5f;
            _agent.acceleration = 30f;
            _agent.stoppingDistance = 0.4f;
            _agent.autoBraking = false;
            _agent.obstacleAvoidanceType = ObstacleAvoidanceType.LowQualityObstacleAvoidance;
            _agent.avoidancePriority = 30 + lane * 7;
            _scanYaw = Random.Range(-40f, 40f);
            // the team does not leave the base as one clump
            _startDelay = Random.Range(0f, 5f) + (lane % 2) * 2.5f;
            var mm = MatchManager.Instance;
            if (mm != null && mm.mode == GameMode.Defuse) _startDelay = Random.Range(0f, 1.8f);     // the clock is running: everyone moves off together
        }

        void OnEnable()
        {
            if (_agent != null && _agent.enabled && _agent.isOnNavMesh) _agent.Warp(transform.position);
            _hasGoal = false;
        }

        void OnDisable()
        {
            if (op != null) op.input = default;
        }

        void Update() { long _pt = Game.Mobile.PerfProbe.Now(); UpdateInner(); Game.Mobile.PerfProbe.Bot += Game.Mobile.PerfProbe.Now() - _pt; }
        void UpdateInner()
        {
            if (op == null || !op.Alive) { if (_agent != null && _agent.enabled) _agent.enabled = false; return; }
            var match = MatchManager.Instance;
            var i = new OperatorInput();
            if (match == null || !match.Live) { op.input = i; return; }
            float dt = Time.deltaTime, now = Time.time;
            var w = op.Weapon;
            if (_moved) Travelled += new Vector2(transform.position.x - _prevPos.x, transform.position.z - _prevPos.z).magnitude;
            _prevPos = transform.position; _moved = true;
            if (_agent.isOnNavMesh) _agent.nextPosition = transform.position;
            else if (NavMesh.SamplePosition(transform.position, out var nh, 2f, NavMesh.AllAreas)) _agent.Warp(nh.position);

            if (now >= _nextThink)
            {
                _nextThink = now + 0.12f;
                Perceive(match, now);
            }

            bool engaged = _target != null && _target.Alive && _visible;
            bool hunting = !engaged && now - _lastSeenTime < 6f;
            op.relaxed = !engaged && !hunting && now - op.LastThreatTime > 8f;
            _headScan = Mathf.Lerp(_headScan, engaged || hunting ? 0f : _scanYaw * 0.9f, 1f - Mathf.Exp(-2.5f * dt));
            op.headScan = _headScan;

            // ---------------------------------------------------------- where to look
            Vector3 eye = op.EyePosition;
            Vector3 aimAt;
            if (engaged)
            {
                // The sights are never dead on: the error is large at first and settles while the target stays in view.
                float dist = Vector3.Distance(eye, _lastSeen);
                float settle = Mathf.Clamp01((now - _seenSince - Reaction(dist)) / (Mathf.Lerp(2.2f, 1.0f, skill) * (_atPost ? 0.65f : 1f)));
                float spread = Mathf.Lerp(0.9f, 0.16f, settle) * (1f + op.Stress * 1.3f) * (1f + op.Velocity.magnitude * 0.25f) * Mathf.Lerp(1.4f, 0.75f, skill);
                spread *= 1f + Mathf.Min(_target.Velocity.magnitude, 4f) * 0.3f;      // a moving figure is harder to hold the sights on
                if (Random.value < dt * 2.5f) _aimError = Random.insideUnitSphere;
                aimAt = _lastSeen + _aimError * (spread * Mathf.Clamp(dist * 0.09f, 0.25f, 2.5f));
            }
            else if (hunting) aimAt = _lastSeen;
            else if (_atPost && order.valid && order.hold)
            {
                // in position: watch the approach it was sent to watch, sweeping a little either side
                if (now > _nextScan) { _nextScan = now + Random.Range(1.2f, 3f); _scanYaw = Random.Range(-28f, 28f); }
                Vector3 dir = order.look - eye;
                dir.y = Mathf.Clamp(dir.y, -1.5f, 1.5f);
                _lookPoint = Vector3.Lerp(_lookPoint, eye + Quaternion.Euler(0f, _scanYaw, 0f) * dir, 1f - Mathf.Exp(-3f * dt));
                aimAt = _lookPoint;
            }
            else
            {
                // Moving up: look along the route, sweeping across openings.
                if (now > _nextScan) { _nextScan = now + Random.Range(0.9f, 2.4f); _scanYaw = Random.Range(-55f, 55f); }
                Vector3 ahead = _agent.hasPath && _agent.desiredVelocity.sqrMagnitude > 0.05f ? _agent.desiredVelocity.normalized : transform.forward;
                // the muzzle covers the way ahead; the head does the looking around
                _lookPoint = Vector3.Lerp(_lookPoint, eye + Quaternion.Euler(0f, _scanYaw * 0.35f, 0f) * ahead * 8f - Vector3.up * 0.25f, 1f - Mathf.Exp(-3f * dt));
                aimAt = _lookPoint;
            }
            Vector3 from = w.muzzle != null && engaged ? Vector3.Lerp(eye, w.muzzle.position, 0.5f) : eye;
            Vector3 to = aimAt - from;
            float wantYaw = Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg;
            float wantPitch = Mathf.Atan2(to.y, new Vector2(to.x, to.z).magnitude) * Mathf.Rad2Deg;
            float turn = Mathf.Lerp(190f, 360f, skill) * (engaged || hunting ? 1f : 0.45f);
            float dyaw = Mathf.DeltaAngle(op.AimYaw, wantYaw), dpitch = wantPitch - op.AimPitch;
            float gain = 1f - Mathf.Exp(-(engaged ? 9f : 5f) * dt);
            i.look = new Vector2(Mathf.Clamp(dyaw * gain, -turn * dt, turn * dt), Mathf.Clamp(dpitch * gain, -turn * dt, turn * dt));

            // ---------------------------------------------------------- weapon
            bool busy = op.Busy;
            if (engaged)
            {
                float dist = Vector3.Distance(eye, _lastSeen);
                i.ads = dist > 4f || w.spec.kind != WeaponKind.Shotgun;
                bool reacted = now - _seenSince > Reaction(dist);
                Vector3 muzzle = w.muzzle.position;
                Vector3 toTarget = _lastSeen - muzzle;
                float off = Vector3.Angle(w.muzzle.forward, toTarget);
                float tolerance = Mathf.Clamp(Mathf.Atan2(0.28f, toTarget.magnitude) * Mathf.Rad2Deg, 0.8f, 9f);
                if (w.spec.kind == WeaponKind.Shotgun) tolerance += 1.5f;
                bool clear = reacted && off < tolerance && !FriendlyInLine(muzzle, toTarget);
                if (w.Empty)
                {
                    // dry in a fight: go to the sidearm if it is close, otherwise reload
                    if (op.active == 0 && op.weapons[1] != null && !op.weapons[1].Empty && dist < 12f) i.select = 2;
                    else if (w.CanReload) i.reload = true;
                }
                else if (clear && now > _pauseUntil && !busy)
                {
                    if (_burstLeft <= 0f) _burstLeft = w.Mode == FireMode.Auto ? Random.Range(2, dist < 10f ? 7 : 4) : 1;
                    i.fire = true;
                    i.firePressed = w.Mode != FireMode.Auto || now - w.LastShotTime > 0.25f;
                    if (now - w.LastShotTime < dt * 1.5f || w.Mode != FireMode.Auto)
                    {
                        _burstLeft -= 1f;
                        if (_burstLeft <= 0f)
                            _pauseUntil = now + (w.Mode == FireMode.Auto ? Random.Range(0.18f, 0.45f) : Random.Range(0.16f, 0.42f)) * Mathf.Lerp(1.5f, 0.8f, skill) * (1f + dist * 0.02f);
                    }
                }
            }
            else
            {
                _burstLeft = 0f;
                i.ads = hunting && now - _lastSeenTime < 3.5f;
                // Shots through chipboard at someone who has just ducked behind it.
                if (hunting && now - _lastSeenTime < 0.9f && _target != null && _target.Alive && !busy && !w.Empty && Random.value < dt * 2.2f * skill)
                {
                    i.fire = true; i.firePressed = true;
                }
                if (!busy)
                {
                    float fill = w.MagazineFed ? (float)w.magRounds / w.spec.magSize : (float)w.magRounds / w.spec.magSize;
                    bool quiet = now - _lastSeenTime > 2.5f;
                    if (w.Empty && w.CanReload) i.reload = true;
                    else if (quiet && fill < 0.45f && w.CanReload) i.reload = true;
                    else if (op.active == 1 && quiet && op.weapons[0] != null && (!op.weapons[0].Empty || op.weapons[0].CanReload)) i.select = 1;
                    else if (quiet && now - _checkedMag > 40f && Random.value < dt * 0.05f) { i.check = true; _checkedMag = now; }
                }
            }

            // ---------------------------------------------------------- where to go
            Vector3 wish = Vector3.zero;
            if (engaged)
            {
                float dist = Vector3.Distance(eye, _lastSeen);
                if (now > _strafeUntil)
                {
                    _strafeUntil = now + Random.Range(0.7f, 1.8f);
                    _strafe = dist > 14f ? 0f : Random.value < 0.4f ? 0f : Random.value < 0.5f ? -1f : 1f;
                    _crouch = dist > 9f && Random.value < 0.45f;
                }
                Vector3 side = Vector3.Cross(Vector3.up, (_lastSeen - transform.position).normalized);
                bool press = match.mode == GameMode.Defuse && order.valid && !_atPost && (dist > 26f || order.strict) && _agent.isOnNavMesh;
                if (press)
                {
                    if (!_hasGoal || (_goalAsked - order.goal).sqrMagnitude > 1f) { SetGoal(order.goal); _goalAsked = order.goal; }
                    Vector3 dv = _agent.desiredVelocity;
                    dv.y = 0f;
                    if (dv.sqrMagnitude > 0.01f) wish = dv.normalized * 0.9f + side * (_strafe * 0.2f);
                    _crouch = false;
                }
                else
                {
                    wish = side * (_strafe * 0.55f);
                    if (_agent.hasPath) _agent.ResetPath();
                    _hasGoal = false;
                }
            }
            else if (match.mode == GameMode.Defuse && order.valid)
            {
                Vector3 pos = transform.position;
                // a contact near the job is worth going after; one across the map is not
                bool chase = hunting && !order.strict && now - _lastSeenTime > Mathf.Lerp(1.8f, 0.8f, skill)
                    && (_lastSeen - pos).sqrMagnitude < 22f * 22f && (_lastSeen - order.goal).sqrMagnitude < 26f * 26f;
                Vector3 dest = chase ? _lastSeen : order.goal;
                if (!_hasGoal || (_goalAsked - dest).sqrMagnitude > 1f || now > _nextGoal) { SetGoal(dest); _goalAsked = dest; }
                float reach = order.use ? 0.75f : order.strict ? 0.45f : order.hold ? 1.0f : 1.6f;
                Vector3 gap = _goal - pos;
                gap.y = 0f;
                bool arrived = _hasGoal && !chase && gap.sqrMagnitude < reach * reach;
                _atPost = arrived;
                bool wait = hunting && !order.strict && now - _lastSeenTime < 0.9f;      // he was just there: hold the angle a moment
                if (!arrived && !wait && _hasGoal && _agent.isOnNavMesh && match.RoundTime > _startDelay)
                {
                    Vector3 dv = _agent.desiredVelocity;
                    dv.y = 0f;
                    if (dv.sqrMagnitude > 0.01f) wish = dv.normalized;
                    else if (gap.sqrMagnitude > 0.01f && gap.sqrMagnitude < 9f) wish = gap.normalized;      // the last step
                    bool calm = now - _lastSeenTime > 4f && now - op.LastThreatTime > 3f;
                    i.sprint = order.run && calm && gap.sqrMagnitude > 36f && wish.sqrMagnitude > 0.25f
                        && Mathf.Abs(Mathf.DeltaAngle(op.AimYaw, Mathf.Atan2(wish.x, wish.z) * Mathf.Rad2Deg)) < 40f;
                }
                _crouch = arrived && (order.crouch || order.use);
                i.use = order.use && arrived;
            }
            else
            {
                _atPost = false;
                if (now >= _holdUntil || hunting) _crouch = false;
                if (hunting && now - _lastSeenTime > Mathf.Lerp(2.2f, 0.9f, skill))
                {
                    // push the place the enemy was last seen
                    if (!_hasGoal || (_goal - _lastSeen).sqrMagnitude > 4f) SetGoal(_lastSeen);
                }
                else if (!hunting && (!_hasGoal || now > _nextGoal || Arrived()))
                {
                    if (Arrived() && now < _holdUntil) { }
                    else if (Arrived() && _holdUntil < now - 0.1f && Random.value < 0.7f) { _holdUntil = now + Random.Range(3f, 10f); _crouch = Random.value < 0.4f; }
                    else PickGoal(match);
                }
                if (_hasGoal && _agent.isOnNavMesh && !(hunting && now - _lastSeenTime < 1.2f) && now >= _holdUntil && (hunting || match.RoundTime > _startDelay))
                {
                    Vector3 dv = _agent.desiredVelocity;
                    dv.y = 0f;
                    // clearing pace, not a jog: quicker only when closing on a known contact
                    if (dv.sqrMagnitude > 0.01f) wish = dv.normalized * (hunting ? 0.85f : 0.55f);
                }
                // open ground at the start of a round is crossed at a run
                i.sprint = !hunting && match.RoundTime < _startDelay + 4f && wish.sqrMagnitude > 0.25f && Mathf.Abs(Mathf.DeltaAngle(op.AimYaw, Mathf.Atan2(wish.x, wish.z) * Mathf.Rad2Deg)) < 35f;
            }
            // Wedged against something. First a hop and a step to the side, then a new route, and as a last resort
            // (counted, so a test run shows it) back onto the nearest walkable ground.
            bool trying = wish.sqrMagnitude > 0.5f && now >= _sideUntil;
            if (!trying) { _probeAt = now + 1.2f; _probePos = transform.position; }
            else if (now >= _probeAt)
            {
                // 1.2 s of trying should have moved him at least half a metre
                if ((transform.position - _probePos).sqrMagnitude < 0.55f * 0.55f) _stuck = _stuck < 0.7f ? 0.71f : _stuck + 1.2f;
                else { _stuck = 0f; _stuckStage = 0; }
                _probeAt = now + 1.2f; _probePos = transform.position;
            }
            if (trying && op.Velocity.sqrMagnitude < 0.09f) _stuck += dt;
            if (_stuck > 0.7f && _stuckStage == 0)
            {
                _stuckStage = 1; StuckEvents++;
                if (StuckLog.Count < 120) StuckLog.Add($"held up {op.callsign} {transform.position.x:0.0} {transform.position.y:0.0} {transform.position.z:0.0} t={match.RoundTime:0}");
                _sideStep = Random.value < 0.5f ? -1f : 1f; _sideUntil = now + 0.7f;
                i.jump = true;
            }
            if (now < _sideUntil && wish.sqrMagnitude > 0.01f) wish = (wish.normalized * 0.5f + Vector3.Cross(Vector3.up, wish.normalized) * _sideStep).normalized;
            if (_stuck > 1.7f && _stuckStage == 1)
            {
                _stuckStage = 2; _hasGoal = false; _holdUntil = 0f;
                _sideStep = -_sideStep; _sideUntil = now + 0.8f;
                if (_agent.isOnNavMesh) _agent.Warp(transform.position);
            }
            if (_stuck > 3.6f)
            {
                _stuck = 0f; _stuckStage = 0; _hasGoal = false; Rescues++;
                StuckLog.Add($"LIFTED {op.callsign} {transform.position.x:0.0} {transform.position.y:0.0} {transform.position.z:0.0} t={match.RoundTime:0}");
                // past whatever it is, if the way on is known; otherwise the nearest walkable ground
                Vector3 past = _agent.isOnNavMesh && _agent.hasPath && (_agent.steeringTarget - transform.position).sqrMagnitude < 5f * 5f ? _agent.steeringTarget : transform.position;
                if (NavMesh.SamplePosition(past, out var free, 3f, NavMesh.AllAreas))
                {
                    var cc = GetComponent<CharacterController>();
                    cc.enabled = false;
                    transform.position = free.position + Vector3.up * 0.05f;
                    cc.enabled = true;
                    _agent.Warp(free.position);
                }
            }
            if (busy && w.spec.kind != WeaponKind.Shotgun && engaged) wish *= 0.4f;
            Vector3 local = transform.InverseTransformDirection(wish);
            i.move = new Vector2(local.x, local.z);
            i.crouch = _crouch;
            op.input = i;
        }

        /// <summary>Time to make out a figure as a target: quick in a doorway, slow far across the hall.</summary>
        float Reaction(float dist) => (Mathf.Lerp(0.6f, 0.25f, skill) + dist * 0.04f) * (_atPost ? 0.6f : 1f);

        bool Arrived() => _hasGoal && (transform.position - _goal).sqrMagnitude < 1.2f;

        void SetGoal(Vector3 p)
        {
            if (!_agent.isOnNavMesh) return;
            if (!NavMesh.SamplePosition(p, out var hit, 3f, NavMesh.AllAreas)) return;
            _goal = hit.position;
            _hasGoal = _agent.SetDestination(_goal);
            _nextGoal = Time.time + 25f;
        }

        void PickGoal(MatchManager match)
        {
            // Work up the map in the bot's own lane, then hunt around the enemy side.
            Vector3 p = match.TacticalPoint(op.team, _lane, transform.position);
            SetGoal(p);
            _holdUntil = 0f;
        }

        void Perceive(MatchManager match, float now)
        {
            Vector3 eye = op.EyePosition;
            Vector3 fwd = Quaternion.Euler(-op.AimPitch, op.AimYaw, 0f) * Vector3.forward;
            Operator best = null;
            float bestScore = float.MaxValue;
            foreach (var e in match.Operators)
            {
                if (e == null || !e.Alive || e.team == op.team) continue;
                Vector3 chest = e.ChestPosition;
                Vector3 d = chest - eye;
                float dist = d.magnitude;
                if (dist > 70f) continue;
                float angle = Vector3.Angle(fwd, d);
                // peripheral vision is wide but short; straight ahead reaches across the hall
                float limit = dist < 6f ? 100f : dist < 20f ? 70f : 48f;
                if (angle > limit) continue;
                if (Sight.Blocked(eye, chest) && Sight.Blocked(eye, e.EyePosition)) continue;
                float score = dist + angle * 0.2f + (e == _target ? -4f : 0f);
                if (score < bestScore) { bestScore = score; best = e; }
            }

            if (best != null)
            {
                if (best != _target || !_visible) { _seenSince = now; _aimError = Random.insideUnitSphere; }
                _target = best;
                _visible = true;
                _lastSeen = best.ChestPosition;
                _lastSeenTime = now;
                // call it out: teammates nearby learn where the contact is
                foreach (var m in match.Operators)
                {
                    if (m == null || m == op || !m.Alive || m.team != op.team) continue;
                    var bot = m.GetComponent<BotController>();
                    if (bot != null && bot.enabled && (m.transform.position - transform.position).sqrMagnitude < 18f * 18f) bot.Hear(_lastSeen, now - 1.5f);
                }
                return;
            }
            _visible = false;

            // Not seeing anyone: react to being shot at or to gunfire close by.
            if (now - op.LastThreatTime < 0.3f && op.LastThreatTime > _lastSeenTime) Hear(op.LastThreat + Vector3.up * 1.2f, now - 0.8f);
            foreach (var e in match.Operators)
            {
                if (e == null || !e.Alive || e.team == op.team) continue;
                if (now - e.Weapon.LastShotTime > 0.4f) continue;
                float d2 = (e.transform.position - transform.position).sqrMagnitude;
                if (d2 < 22f * 22f) Hear(e.ChestPosition + Random.insideUnitSphere * Mathf.Sqrt(d2) * 0.08f, now - 1.2f);
            }
        }

        /// <summary>Second-hand knowledge of a contact: somewhere to turn to and move on, not a target yet.</summary>
        public void Hear(Vector3 where, float asOf)
        {
            if (_visible || asOf < _lastSeenTime) return;
            _lastSeen = where;
            _lastSeenTime = asOf;
        }

        bool FriendlyInLine(Vector3 from, Vector3 dir)
        {
            if (!Physics.Raycast(from, dir.normalized, out var hit, dir.magnitude, Layers.Shot, QueryTriggerInteraction.Ignore)) return false;
            var hb = hit.collider.GetComponent<Hitbox>();
            return hb != null && hb.owner != op && hb.owner.team == op.team && hb.owner.Alive;
        }
    }
}
