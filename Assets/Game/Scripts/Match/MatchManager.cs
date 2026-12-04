using System.Collections.Generic;
using Game.AI;
using Game.Characters;
using Game.Combat;
using Game.Player;
using Game.Weapons;
using Game.World;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.InputSystem;

namespace Game.Match
{
    public enum MatchState { Menu, Briefing, Live, RoundEnd, MatchEnd }
    public enum GameMode { TeamDeathmatch, Deathmatch, Defuse }

    /// <summary>
    /// Runs a match and owns everyone on the map. Two modes: team deathmatch (five against five, one life per
    /// round, first to three rounds) and deathmatch (ten fighters, everyone hostile, back in after a few seconds,
    /// first to the kill limit or the most kills when the clock runs out).
    /// </summary>
    public sealed class MatchManager : MonoBehaviour
    {
        public static MatchManager Instance { get; private set; }

        public GameObject operatorBlack, operatorGreen, pistol, smg, carbine, shotgun, bombPrefab;
        /// <summary>The other map, by scene name (menu key 6).</summary>
        public string otherScene = "";
        public BodycamRig rig;
        public int roundsToWin = 3;
        public float roundLength = 240f;
        public GameMode mode = GameMode.TeamDeathmatch;
        public int killLimit = 15;
        public float deathmatchLength = 360f;
        public const int Fighters = 10;
        public const int TdmPerTeam = 2;   // team deathmatch: fighters per side (player counts)
        /// <summary>Deathmatch table, by slot (slot 0 is the player).</summary>
        public readonly int[] Kills = new int[Fighters], Deaths = new int[Fighters];
        public static readonly string[] DmNames = { "KILO 1-1", "ALPHA", "BRAVO", "CHARLIE", "DELTA", "FOXTROT", "GOLF", "HOTEL", "INDIA", "JULIET" };
        public float TimeLimit => mode == GameMode.Deathmatch ? deathmatchLength : mode == GameMode.Defuse && Defuse != null ? Defuse.roundLength : roundLength;
        /// <summary>The bomb map this scene is, if it is one, and the bomb mode while it runs.</summary>
        public DefuseMap Map { get; private set; }
        public DefuseMode Defuse { get; private set; }
        public bool BuyOpen => mode == GameMode.Defuse && Defuse != null && Defuse.BuyOpen && (State == MatchState.Briefing || State == MatchState.Live);
        public string Title => Map != null ? Map.title : "HANGAR 7";
        /// <summary>Seconds until the player is put back in (deathmatch), or 0.</summary>
        public float PlayerRespawnIn => mode == GameMode.Deathmatch && _respawnAt[0] > 0f ? Mathf.Max(0f, _respawnAt[0] - Time.time) : 0f;
        public int Leader
        {
            get
            {
                int best = 0;
                for (int i = 1; i < Fighters; i++) if (Kills[i] > Kills[best] || (Kills[i] == Kills[best] && Deaths[i] < Deaths[best])) best = i;
                return best;
            }
        }
        /// <summary>Where a slot stands in the deathmatch table, 1 is first.</summary>
        public int Place(int slot)
        {
            int place = 1;
            for (int i = 0; i < Fighters; i++)
                if (i != slot && (Kills[i] > Kills[slot] || (Kills[i] == Kills[slot] && Deaths[i] < Deaths[slot]))) place++;
            return place;
        }
        public Vector3 overviewPosition = new Vector3(-27f, 6.4f, -14.5f);
        public float overviewYaw = 58f, overviewPitch = 17f;

        public readonly List<Operator> Operators = new List<Operator>();
        public MatchState State { get; private set; } = MatchState.Menu;
        public bool Live => State == MatchState.Live;
        public float RoundTime { get; private set; }
        public float StateTime { get; private set; }
        public int Round { get; internal set; }
        public readonly int[] score = new int[2];
        /// <summary>One line per finished round, for the debrief and for automated runs.</summary>
        public readonly List<string> Log = new List<string>();
        public int LastWinner { get; internal set; } = -1;
        public Operator Player { get; private set; }
        public PlayerController PlayerInput { get; private set; }
        public WeaponKind playerPrimary = WeaponKind.Carbine;
        public bool autoplay;
        public bool Paused { get; private set; }
        public int PlayerKills { get; private set; }
        public int ShotsFired { get; private set; }

        public static readonly string[] SteadyNames = { "GIMBAL", "STEADY", "LOOSE", "RAW" };
        static readonly float[] SteadyValues = { 0.12f, 0.4f, 0.7f, 1f };
        int _steadiness = 1;
        /// <summary>How much of the body's movement the recording camera shows.</summary>
        public int Steadiness
        {
            get => _steadiness;
            set { _steadiness = Mathf.Clamp(value, 0, SteadyValues.Length - 1); Operator.CameraShake = SteadyValues[_steadiness]; PlayerPrefs.SetInt("steadiness", _steadiness); }
        }

        static readonly string[] CallA = { "KILO 1-1", "KILO 1-2", "KILO 1-3", "KILO 1-4", "KILO 1-5" };
        static readonly string[] CallB = { "ECHO 2-1", "ECHO 2-2", "ECHO 2-3", "ECHO 2-4", "ECHO 2-5" };
        static readonly WeaponKind[] Loadout = { WeaponKind.Carbine, WeaponKind.Smg, WeaponKind.Carbine, WeaponKind.Shotgun, WeaponKind.Carbine };
        static readonly float[] LaneZ = { 0f, 11.5f, -11.5f, 6.5f, -6.5f };
        // Upper-level positions on team A's half (team B's are the same points turned by 180 degrees).
        static readonly Vector3[] HighGround = { new Vector3(-4.6f, 2.62f, -4.4f), new Vector3(-19.5f, 2.62f, -7.3f), new Vector3(-2.4f, 2.62f, 7.3f), new Vector3(-4.6f, 2.62f, 2.4f) };

        readonly float[] _respawnAt = new float[Fighters];
        readonly List<Vector3> _dmPoints = new List<Vector3>();
        AudioSource _room, _static;
        BotController _playerBot;
        float _spectateAt = -1f;

        void Awake()
        {
            Instance = this;
            Physics.IgnoreLayerCollision(Layers.Character, Layers.Hitbox, true);
            Physics.IgnoreLayerCollision(Layers.Character, Layers.Debris, true);
            Physics.IgnoreLayerCollision(Layers.Hitbox, Layers.Debris, true);
            Physics.IgnoreLayerCollision(Layers.Debris, Layers.Debris, true);
            if (!Application.isMobilePlatform) Application.targetFrameRate = -1;
            ImpactFx.Ensure();
            Steadiness = PlayerPrefs.GetInt("steadiness", 1);
            Map = FindAnyObjectByType<DefuseMap>();
            // each map has its own pair of modes
            if (Map != null)
            {
                mode = PlayerPrefs.GetInt("mode_town", 0) == 1 ? GameMode.Deathmatch : GameMode.Defuse;
                overviewPosition = Map.overviewPosition; overviewYaw = Map.overviewYaw; overviewPitch = Map.overviewPitch;
            }
            else mode = PlayerPrefs.GetInt("mode", 0) == 1 ? GameMode.Deathmatch : GameMode.TeamDeathmatch;
            PlayerController.SensitivityScale = PlayerPrefs.GetFloat("sensitivity", 1f);
            _room = Map != null ? Loop("wind_tone", 0.3f) : Loop("room_tone", 0.22f);
            _static = Loop("static", 0f);
        }

        AudioSource Loop(string clip, float volume)
        {
            var s = gameObject.AddComponent<AudioSource>();
            s.clip = Sfx.Clip(clip);
            s.loop = true;
            s.spatialBlend = 0f;
            s.volume = volume;
            s.bypassEffects = clip == "static";
            if (s.clip != null) s.Play();
            return s;
        }

        void Start()
        {
            if (rig != null) Overview();
        }

        void Overview()
        {
            rig.SetTarget(null);
            rig.SetMode(ViewMode.Bodycam);
            float sway = Mathf.Sin(Time.unscaledTime * 0.12f) * 14f;
            rig.transform.SetPositionAndRotation(overviewPosition, Quaternion.Euler(overviewPitch, overviewYaw + sway, 0f));
            rig.GetComponent<Camera>().fieldOfView = 78f;
        }

        // ------------------------------------------------------------------ flow
        public void StartMatch(WeaponKind primary)
        {
            playerPrimary = primary;
            Arena.Restore();        // damage carries over from round to round, not from match to match
            score[0] = score[1] = 0;
            Round = 0;
            PlayerKills = 0;
            ShotsFired = 0;
            Log.Clear();
            for (int i = 0; i < Fighters; i++) Kills[i] = Deaths[i] = 0;
            if (Defuse != null) Defuse.Clear();
            Defuse = null;
            if (mode == GameMode.Deathmatch) BeginDeathmatch();
            else if (mode == GameMode.Defuse && Map != null) { Defuse = new DefuseMode(this, Map); Defuse.BeginMatch(); }
            else BeginRound();
        }

        // ------------------------------------------------------------------ deathmatch
        void BeginDeathmatch()
        {
            Clear();
            Round = 1;
            for (int i = 0; i < Fighters; i++) { Kills[i] = Deaths[i] = 0; _respawnAt[i] = -1f; }
            // Places to come back in: the two bases and a spread of open spots on the ground floor.
            _dmPoints.Clear();
            foreach (string side in new[] { "A", "B" })
                for (int i = 1; i <= 5; i++)
                {
                    var sp = GameObject.Find($"Spawn_{side}{i}");
                    if (sp != null) _dmPoints.Add(sp.transform.position);
                }
            if (Map != null)
            {
                _dmPoints.AddRange(Map.attackSpawns);
                _dmPoints.AddRange(Map.defendSpawns);
                for (float x = Map.boundsMin.x + 3f; x <= Map.boundsMax.x - 3f; x += 6f)
                    for (float z = Map.boundsMin.z + 3f; z <= Map.boundsMax.z - 3f; z += 6f)
                        if (NavMesh.SamplePosition(new Vector3(x, 0f, z), out var hit, 2.2f, NavMesh.AllAreas) && hit.position.y < 1.2f
                            && !Physics.CheckSphere(hit.position + Vector3.up * 1.0f, 0.5f, Layers.World, QueryTriggerInteraction.Ignore))
                            _dmPoints.Add(hit.position);
            }
            else
            for (float x = -27f; x <= 27.01f; x += 4.5f)
                for (float z = -15.6f; z <= 15.61f; z += 3.9f)
                    if (NavMesh.SamplePosition(new Vector3(x, 0f, z), out var hit, 1.6f, NavMesh.AllAreas) && hit.position.y < 0.6f
                        && !Physics.CheckSphere(hit.position + Vector3.up * 1.0f, 0.5f, Layers.World, QueryTriggerInteraction.Ignore))
                        _dmPoints.Add(hit.position);
            for (int slot = 0; slot < Fighters; slot++) SpawnDeathmatch(slot);
            rig.SetMode(ViewMode.Bodycam);
            rig.SetTarget(Player);
            RoundTime = 0f;
            _spectateAt = -1f;
            Set(MatchState.Briefing);
            SetPaused(false);
            if (!Application.isEditor || Application.isFocused) LockCursor(true);
        }

        /// <summary>The spot furthest from anyone alive, out of a random handful, and not in anybody's sights.</summary>
        Vector3 DeathmatchPoint()
        {
            Vector3 best = _dmPoints.Count > 0 ? _dmPoints[0] : Vector3.zero;
            float bestScore = float.MinValue;
            for (int k = 0; k < 14 && _dmPoints.Count > 0; k++)
            {
                Vector3 p = _dmPoints[Random.Range(0, _dmPoints.Count)];
                float nearest = 60f;
                bool seen = false;
                foreach (var op in Operators)
                {
                    if (op == null || !op.Alive) continue;
                    float d = Vector3.Distance(op.transform.position, p);
                    nearest = Mathf.Min(nearest, d);
                    if (d < 30f && !Sight.Blocked(op.EyePosition, p + Vector3.up * 1.4f)) seen = true;
                }
                float s = nearest - (seen ? 25f : 0f) + Random.value * 3f;
                if (s > bestScore) { bestScore = s; best = p; }
            }
            return best;
        }

        void SpawnDeathmatch(int slot)
        {
            Vector3 pos = DeathmatchPoint();
            // face the way with the most room
            float yaw = 0f, far = -1f;
            for (int k = 0; k < 8; k++)
            {
                Vector3 dir = Quaternion.Euler(0f, k * 45f, 0f) * Vector3.forward;
                float d = Physics.Raycast(pos + Vector3.up * 1.3f, dir, out var hit, 30f, Layers.World, QueryTriggerInteraction.Ignore) ? hit.distance : 30f;
                if (d > far) { far = d; yaw = k * 45f; }
            }
            WeaponKind primary = slot == 0 ? playerPrimary : Loadout[Random.Range(0, Loadout.Length)];
            // everyone is on a side of their own, so everyone is a target
            var op = Create(DmNames[slot], slot, slot, slot == 0, pos, yaw, slot % 2 == 0 ? operatorBlack : operatorGreen, primary, Random.Range(0.35f, 0.8f));
            if (slot < Operators.Count)
            {
                if (Operators[slot] != null) Destroy(Operators[slot].gameObject, 20f);   // the body stays for a while
                Operators[slot] = op;
            }
            else Operators.Add(op);
        }

        void BeginRound()
        {
            Clear();
            Round++;
            for (int team = 0; team < 2; team++)
                for (int i = 0; i < (mode == GameMode.TeamDeathmatch ? TdmPerTeam : 5); i++)
                    Spawn(team, i);
            rig.SetMode(ViewMode.Bodycam);
            rig.SetTarget(Player);
            RoundTime = 0f;
            _spectateAt = -1f;
            Set(MatchState.Briefing);
            SetPaused(false);
            if (!Application.isEditor || Application.isFocused) LockCursor(true);
        }

        void Spawn(int team, int index)
        {
            var point = GameObject.Find($"Spawn_{(team == 0 ? "A" : "B")}{index + 1}");
            Vector3 pos = point != null ? point.transform.position : new Vector3(team == 0 ? -27f : 27f, 0f, (index - 2) * 1.5f);
            float yaw = point != null ? point.transform.eulerAngles.y : team == 0 ? 90f : 270f;
            bool isPlayer = team == 0 && index == 0;
            WeaponKind primary = isPlayer ? playerPrimary : Loadout[(index + team * 2) % Loadout.Length];
            Operators.Add(Create((team == 0 ? CallA : CallB)[index], team, team * 5 + index, isPlayer, pos, yaw,
                team == 0 ? operatorBlack : operatorGreen, primary, isPlayer ? 0.75f : Random.Range(0.35f, 0.8f)));
        }

        /// <summary>Put a fighter on the map. A primary of Pistol means the sidearm only.</summary>
        internal Operator Create(string callsign, int team, int slot, bool isPlayer, Vector3 pos, float yaw, GameObject model, WeaponKind primary, float skill)
        {
            var go = new GameObject(callsign);
            go.transform.SetPositionAndRotation(pos + Vector3.up * 0.05f, Quaternion.Euler(0f, yaw, 0f));
            go.AddComponent<CharacterController>();
            var op = go.AddComponent<Operator>();
            op.isPlayer = isPlayer;
            op.slot = slot;
            op.Setup(model, team, callsign);
            if (primary != WeaponKind.Pistol) op.Give(0, Prefab(primary), primary);
            else op.active = 1;
            op.Give(1, pistol, WeaponKind.Pistol);
            op.Face(yaw);
            op.Died += OnDied;
            op.Shot += OnShot;

            var bot = go.AddComponent<BotController>();
            bot.Init(op, slot % 5, skill);
            if (isPlayer)
            {
                Player = op;
                PlayerInput = go.AddComponent<PlayerController>();
                PlayerInput.op = op;
                PlayerInput.inputEnabled = State == MatchState.Live && !Paused;
                _playerBot = bot;
                ApplyAutoplay();
            }
            return op;
        }

        internal GameObject Prefab(WeaponKind k) => k == WeaponKind.Carbine ? carbine : k == WeaponKind.Smg ? smg : k == WeaponKind.Shotgun ? shotgun : pistol;

        void ApplyAutoplay()
        {
            if (Player == null) return;
            _playerBot.enabled = autoplay;
            PlayerInput.enabled = !autoplay;
        }

        public void SetAutoplay(bool on) { autoplay = on; ApplyAutoplay(); }

        // ------------------------------------------------------------------ the menu
        public enum MenuRow { Deploy, Mode, Primary, Camera, Mouse, Autoplay, Map, Stages }
        public readonly List<MenuRow> MenuRows = new List<MenuRow>();
        public int MenuIndex;
        /// <summary>Where a menu row is on screen, in 1080p reference units (drawn there, and clicked there).</summary>
        public static Rect MenuRect(int row) => new Rect(100f, 356f + row * 54f, 1180f, 48f);

        static readonly WeaponKind[] Primaries = { WeaponKind.Carbine, WeaponKind.Smg, WeaponKind.Shotgun };

        void BuildMenu()
        {
            MenuRows.Clear();
            MenuRows.Add(MenuRow.Deploy);
            MenuRows.Add(MenuRow.Mode);
            if (mode != GameMode.Defuse) MenuRows.Add(MenuRow.Primary);     // the bomb mode sells weapons instead
            MenuRows.Add(MenuRow.Camera);
            MenuRows.Add(MenuRow.Mouse);
            MenuRows.Add(MenuRow.Autoplay);
            if (otherScene != "") MenuRows.Add(MenuRow.Map);
            if (Game.UI.StageHub.Available) MenuRows.Add(MenuRow.Stages);
            MenuIndex = Mathf.Clamp(MenuIndex, 0, MenuRows.Count - 1);
        }

        public void MenuStep(int by)
        {
            BuildMenu();
            int n = MenuRows.Count;
            MenuIndex = ((MenuIndex + by) % n + n) % n;
        }

        /// <summary>The pointer at a place on screen (1080p reference units). A click on a row does what Enter does;
        /// the right button steps a value back. True if the menu is gone afterwards.</summary>
        public bool MenuPoint(Vector2 at, bool moved, bool left, bool right)
        {
            BuildMenu();
            for (int k = 0; k < MenuRows.Count; k++)
            {
                if (!MenuRect(k).Contains(at)) continue;
                if (moved || left || right) MenuIndex = k;
                if (left) return MenuAct(MenuRows[k], 0);
                if (right) return MenuAct(MenuRows[k], -1);
            }
            return false;
        }

        public string ModeName(GameMode m) => m == GameMode.Deathmatch ? "DEATHMATCH" : m == GameMode.Defuse ? "CHARGE" : "TEAM DEATHMATCH";

        public string MenuLabel(MenuRow row)
        {
            switch (row)
            {
                case MenuRow.Deploy: return "DEPLOY";
                case MenuRow.Mode: return "MODE";
                case MenuRow.Primary: return "PRIMARY";
                case MenuRow.Camera: return "CAMERA";
                case MenuRow.Mouse: return "MOUSE";
                case MenuRow.Autoplay: return "AUTOPLAY";
                case MenuRow.Map: return "MAP";
                default: return "STAGE MENU";
            }
        }

        public string MenuValue(MenuRow row)
        {
            switch (row)
            {
                case MenuRow.Deploy: return "START THE MATCH";
                case MenuRow.Mode: return ModeName(mode);
                case MenuRow.Primary: return WeaponSpec.Get(playerPrimary).title;
                case MenuRow.Camera: return SteadyNames[Steadiness];
                case MenuRow.Mouse: return PlayerController.SensitivityScale.ToString("0.0");
                case MenuRow.Autoplay: return autoplay ? "ON" : "OFF";
                case MenuRow.Map: return Map != null ? "GO TO HANGAR 7" : "GO TO SALT ROAD";
                default: return "BACK TO THE STAGES";
            }
        }

        /// <summary>Change a row's value (dir -1 / +1) or do what it says (dir 0). True if the menu is gone afterwards.</summary>
        public bool MenuAct(MenuRow row, int dir)
        {
            int step = dir == 0 ? 1 : dir;
            switch (row)
            {
                case MenuRow.Deploy:
                    if (dir != 0) return false;
                    StartMatch(playerPrimary);
                    return true;
                case MenuRow.Mode: SetMode(OtherMode); return false;
                case MenuRow.Primary:
                {
                    int k = System.Array.IndexOf(Primaries, playerPrimary);
                    playerPrimary = Primaries[(k + step + Primaries.Length) % Primaries.Length];
                    return false;
                }
                case MenuRow.Camera: Steadiness = (Steadiness + step + SteadyNames.Length) % SteadyNames.Length; return false;
                case MenuRow.Mouse:
                    if (dir == 0) return false;
                    PlayerController.SensitivityScale = Mathf.Clamp(PlayerController.SensitivityScale + 0.1f * dir, 0.2f, 3f);
                    PlayerPrefs.SetFloat("sensitivity", PlayerController.SensitivityScale);
                    return false;
                case MenuRow.Autoplay: autoplay = !autoplay; return false;
                case MenuRow.Map:
                    if (dir != 0 || otherScene == "") return false;
                    UnityEngine.SceneManagement.SceneManager.LoadScene(otherScene);
                    return true;
                default:
                    if (dir != 0 || !Game.UI.StageHub.Available) return false;
                    Game.UI.StageHub.Back();
                    return true;
            }
        }

        public void SetMode(GameMode m)
        {
            mode = m;
            if (Map != null) PlayerPrefs.SetInt("mode_town", m == GameMode.Deathmatch ? 1 : 0);
            else PlayerPrefs.SetInt("mode", m == GameMode.Deathmatch ? 1 : 0);
        }

        /// <summary>The other mode this map offers.</summary>
        public GameMode OtherMode => mode == GameMode.Deathmatch ? (Map != null ? GameMode.Defuse : GameMode.TeamDeathmatch) : GameMode.Deathmatch;

        internal void Clear()
        {
            foreach (var op in Operators) if (op != null) Destroy(op.gameObject);
            Operators.Clear();
            foreach (var f in FindObjectsByType<Firearm>(FindObjectsInactive.Include))
                if (f.transform.parent == null) Destroy(f.gameObject);
            Player = null;
        }

        void Set(MatchState s) { State = s; StateTime = 0f; }
        internal void SetState(MatchState s) => Set(s);
        internal void ResetRoundClock() { RoundTime = 0f; _spectateAt = -1f; }
        internal void AdvanceRoundClock(float dt) => RoundTime += dt;

        public int Alive(int team)
        {
            int n = 0;
            foreach (var op in Operators) if (op != null && op.Alive && op.team == team) n++;
            return n;
        }

        void OnDied(Operator who, HitInfo h)
        {
            if (h.shooter != null && h.shooter.isPlayer && h.shooter != who) PlayerKills++;
            if (mode == GameMode.Defuse && Defuse != null) Defuse.OnDied(who, h);
            if (mode == GameMode.Deathmatch)
            {
                Deaths[who.slot]++;
                if (h.shooter != null && h.shooter != who) Kills[h.shooter.slot]++;
                _respawnAt[who.slot] = Time.time + (who.isPlayer ? 4.5f : Random.Range(3f, 5.5f));
                if (who.Weapon != null) Destroy(who.Weapon.gameObject, 24f);     // dropped weapons do not pile up over a long match
                return;
            }
            if (who == rig.target) _spectateAt = Time.time + 5.5f;
        }

        void OnShot(Operator who)
        {
            if (who == Player) ShotsFired++;
        }

        public void SetPaused(bool on)
        {
            Paused = on;
            Time.timeScale = on ? 0f : 1f;
            AudioListener.pause = on;
            if (PlayerInput != null) PlayerInput.inputEnabled = !on && State == MatchState.Live;
        }

        internal static void LockCursor(bool on)
        {
            Cursor.lockState = on ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !on;
        }

        void Update()
        {
            var kb = Keyboard.current;
            var mouse = Mouse.current;
            StateTime += Time.unscaledDeltaTime;
            if (_static != null) _static.volume = Mathf.Lerp(_static.volume, State == MatchState.Menu ? 0f : (1f - rig.Signal) * 0.35f, 0.2f);

            if (State == MatchState.Menu)
            {
                Overview();
                BuildMenu();
                int rows = MenuRows.Count;
                if (kb != null)
                {
                    if (kb.downArrowKey.wasPressedThisFrame || kb.sKey.wasPressedThisFrame) MenuStep(1);
                    if (kb.upArrowKey.wasPressedThisFrame || kb.wKey.wasPressedThisFrame) MenuStep(-1);
                    var row = MenuRows[MenuIndex];
                    if (kb.rightArrowKey.wasPressedThisFrame || kb.dKey.wasPressedThisFrame) { if (MenuAct(row, 1)) return; }
                    if (kb.leftArrowKey.wasPressedThisFrame || kb.aKey.wasPressedThisFrame) { if (MenuAct(row, -1)) return; }
                    if (kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame || kb.spaceKey.wasPressedThisFrame) { if (MenuAct(row, 0)) return; }
                    // the old direct keys still work
                    if (MenuRows.Contains(MenuRow.Primary))
                    {
                        if (kb.digit1Key.wasPressedThisFrame) playerPrimary = WeaponKind.Carbine;
                        if (kb.digit2Key.wasPressedThisFrame) playerPrimary = WeaponKind.Smg;
                        if (kb.digit3Key.wasPressedThisFrame) playerPrimary = WeaponKind.Shotgun;
                    }
                    if (kb.f9Key.wasPressedThisFrame) autoplay = !autoplay;
                    if (kb.digit4Key.wasPressedThisFrame) MenuAct(MenuRow.Camera, 1);
                    if (kb.digit5Key.wasPressedThisFrame || kb.tabKey.wasPressedThisFrame) MenuAct(MenuRow.Mode, 1);
                    if (kb.digit6Key.wasPressedThisFrame && MenuAct(MenuRow.Map, 0)) return;
                    if (kb.minusKey.wasPressedThisFrame) MenuAct(MenuRow.Mouse, -1);
                    if (kb.equalsKey.wasPressedThisFrame) MenuAct(MenuRow.Mouse, 1);
                }
                if (mouse != null)
                {
                    Vector2 mp = mouse.position.ReadValue();
                    float scale = Screen.height / 1080f;
                    var at = new Vector2(mp.x / scale, (Screen.height - mp.y) / scale);
                    if (MenuPoint(at, mouse.delta.ReadValue().sqrMagnitude > 0.01f, mouse.leftButton.wasPressedThisFrame, mouse.rightButton.wasPressedThisFrame)) return;
                }
                return;
            }

            if (kb != null)
            {
                if (kb.escapeKey.wasPressedThisFrame) { SetPaused(!Paused); LockCursor(!Paused); }
                if (Paused && kb.backspaceKey.wasPressedThisFrame) { SetPaused(false); Clear(); if (Defuse != null) Defuse.Clear(); LockCursor(false); Set(MatchState.Menu); return; }
                if (kb.f9Key.wasPressedThisFrame) SetAutoplay(!autoplay);
                if (kb.f3Key.wasPressedThisFrame) rig.SetMode(rig.mode == ViewMode.Free ? ViewMode.Bodycam : ViewMode.Free);
                if (kb.f4Key.wasPressedThisFrame) rig.SetMode(rig.mode == ViewMode.Chase ? ViewMode.Bodycam : ViewMode.Chase);
            }
            if (Paused)
            {
                if (mouse != null && mouse.leftButton.wasPressedThisFrame) { SetPaused(false); LockCursor(true); }
                return;
            }
            // the pointer can get free without a pause (window switch): the next click takes it back
            if (State != MatchState.MatchEnd && Cursor.lockState != CursorLockMode.Locked && mouse != null && mouse.leftButton.wasPressedThisFrame) LockCursor(true);

            switch (State)
            {
                case MatchState.Briefing when mode == GameMode.Defuse && Defuse != null: Defuse.TickFreeze(); break;
                case MatchState.Live when mode == GameMode.Defuse && Defuse != null: Defuse.TickLive(mouse); break;
                case MatchState.RoundEnd when mode == GameMode.Defuse && Defuse != null: Defuse.TickEnd(mouse); break;

                case MatchState.Briefing:
                    if (PlayerInput != null) PlayerInput.inputEnabled = false;
                    if (StateTime > 3.2f)
                    {
                        Set(MatchState.Live);
                        if (PlayerInput != null) PlayerInput.inputEnabled = true;
                    }
                    break;

                case MatchState.Live when mode == GameMode.Deathmatch:
                    RoundTime += Time.deltaTime;
                    for (int slot = 0; slot < Fighters; slot++)
                    {
                        if (_respawnAt[slot] < 0f || Time.time < _respawnAt[slot]) continue;
                        _respawnAt[slot] = -1f;
                        bool watched = slot < Operators.Count && Operators[slot] == rig.target;
                        SpawnDeathmatch(slot);
                        if (slot == 0 || watched) rig.SetTarget(Operators[slot]);
                    }
                    int lead = Leader;
                    if (Kills[lead] >= killLimit || RoundTime > deathmatchLength)
                    {
                        LastWinner = lead;
                        Log.Add($"deathmatch: {RoundTime:0} s, winner {DmNames[lead]} with {Kills[lead]}, player placed {Place(0)} with {Kills[0]} / {Deaths[0]}");
                        Set(MatchState.MatchEnd);
                        LockCursor(false);
                    }
                    break;

                case MatchState.Live:
                    RoundTime += Time.deltaTime;
                    Spectate(mouse);
                    int a = Alive(0), b = Alive(1);
                    if (a == 0 || b == 0 || RoundTime > roundLength)
                    {
                        LastWinner = a == b ? -1 : a > b ? 0 : 1;
                        if (LastWinner >= 0) score[LastWinner]++;
                        Log.Add($"round {Round}: {RoundTime:0} s, {(LastWinner < 0 ? "draw" : LastWinner == 0 ? "KILO" : "ECHO")}, alive {a} v {b}");
                        Set(MatchState.RoundEnd);
                    }
                    break;

                case MatchState.RoundEnd:
                    Spectate(mouse);
                    if (StateTime > 7f)
                    {
                        if (score[0] >= roundsToWin || score[1] >= roundsToWin) { Set(MatchState.MatchEnd); LockCursor(false); }
                        else BeginRound();
                    }
                    break;

                case MatchState.MatchEnd:
                    if (kb != null && (kb.enterKey.wasPressedThisFrame || kb.spaceKey.wasPressedThisFrame)) { Clear(); if (Defuse != null) Defuse.Clear(); Set(MatchState.Menu); }
                    break;
            }
        }

        /// <summary>Once the wearer is down and the signal has gone, the feed switches to a teammate's camera.</summary>
        internal void Spectate(Mouse mouse)
        {
            var t = rig.target;
            if (t == null || t.Alive) return;
            bool next = _spectateAt > 0f && Time.time > _spectateAt;
            if (!next && mouse != null && mouse.leftButton.wasPressedThisFrame && Time.time - t.DeathTime > 1.5f) next = true;
            if (!next) return;
            _spectateAt = -1f;
            int start = Mathf.Max(0, Operators.IndexOf(t));
            for (int k = 1; k <= Operators.Count; k++)
            {
                var o = Operators[(start + k) % Operators.Count];
                if (o != null && o.Alive && o.team == 0) { rig.SetTarget(o); return; }
            }
        }

        public void NextSpectate()
        {
            _spectateAt = Time.time - 1f;
        }

        // ------------------------------------------------------------------ knowledge of the ground shared with the bots
        /// <summary>A place worth going to next for a fighter of this team working this lane.</summary>
        public Vector3 TacticalPoint(int team, int lane, Vector3 from)
        {
            if (mode == GameMode.Deathmatch && _dmPoints.Count > 0)
            {
                // nobody has a side to push from: roam, mostly to somewhere a fair walk away
                for (int k = 0; k < 6; k++)
                {
                    Vector3 p = _dmPoints[Random.Range(0, _dmPoints.Count)];
                    float d = Vector3.Distance(p, from);
                    if (d > 7f && d < 32f) return p;
                }
                return _dmPoints[Random.Range(0, _dmPoints.Count)];
            }
            float sign = team == 0 ? 1f : -1f;
            float progress = from.x * sign;                 // metres towards the enemy base
            // Late in a round whoever is left closes on the centre building, so the last few find each other.
            if (RoundTime > 70f && Random.value < 0.65f)
                return new Vector3(Random.Range(-8f, 8f), Random.value < 0.3f ? 2.62f : 0f, Random.Range(-8f, 8f));
            if (Random.value < 0.14f)
            {
                var h = HighGround[Random.Range(0, HighGround.Length)];
                // nearest of the two mirrored copies that is still ahead
                Vector3 own = new Vector3(h.x * sign, h.y, h.z * sign), far = new Vector3(-h.x * sign, h.y, -h.z * sign);
                return own.x * sign > progress - 2f ? own : far;
            }
            float z = LaneZ[lane % LaneZ.Length];
            if (progress > 14f || Random.value < 0.12f) z = LaneZ[Random.Range(0, LaneZ.Length)];
            float x = progress > 20f ? Random.Range(6f, 26f) : Mathf.Min(progress + Random.Range(5f, 11f), 25f);
            return new Vector3(x * sign, 0f, (z + Random.Range(-2.5f, 2.5f)) * sign);
        }

        void OnDestroy()
        {
            Time.timeScale = 1f;
            AudioListener.pause = false;
            if (Instance == this) Instance = null;
        }
    }
}
