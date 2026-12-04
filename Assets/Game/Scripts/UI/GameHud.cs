using Game.Characters;
using Game.Match;
using Game.Player;
using Game.Weapons;
using UnityEngine;

namespace Game.UI
{
    /// <summary>
    /// What the camera burns into the picture, and nothing else: no crosshair, no ammunition counter, no hit
    /// markers, no kill feed. Ammunition is something the operator has to check by hand.
    /// </summary>
    public sealed class GameHud : MonoBehaviour
    {
        public BodycamRig rig;
        public string deviceName = "HX-7 UNIT CAM";

        Camera _cam;
        Game.Rendering.BodycamLens _lens;
        Firearm _lastWeapon;
        FireMode _lastMode;
        float _infoUntil;
        string _info = "";

        void Start()
        {
            _cam = rig.GetComponent<Camera>();
            _lens = rig.GetComponent<Game.Rendering.BodycamLens>();
        }

        void Update()
        {
            var t = rig.target;
            if (t == null || !t.Alive) { _lastWeapon = null; return; }
            var w = t.Weapon;
            if (w != _lastWeapon || w.Mode != _lastMode)
            {
                if (_lastWeapon != null || Time.timeSinceLevelLoad > 1f)
                {
                    _info = $"{w.spec.title}  {(w.Mode == FireMode.Auto ? "AUTO" : w.Mode == FireMode.Semi ? "SEMI" : "PUMP")}";
                    _infoUntil = Time.time + 2.6f;
                }
                _lastWeapon = w; _lastMode = w.Mode;
            }
        }

        void OnGUI() { long _pt = Game.Mobile.PerfProbe.Now(); OnGUIInner(); Game.Mobile.PerfProbe.Gui += Game.Mobile.PerfProbe.Now() - _pt; }
        void OnGUIInner()
        {
            var m = MatchManager.Instance;
            if (m == null || rig == null) return;
            float w = Osd.Width;
            if (m.State == MatchState.Menu) { Menu(m, w); return; }

            var t = rig.target;
            bool blink = Time.unscaledTime % 1f < 0.6f;

            // --- recorder overlay
            if (rig.mode == ViewMode.Bodycam)
            {
                if (blink) Osd.Box(new Rect(60, 52, 18, 18), Osd.Red);
                Osd.Label(new Rect(90, 44, 400, 34), "REC", Osd.White, 28);
                Osd.Label(new Rect(170, 44, 700, 34), deviceName, Osd.Dim, 24);
                Osd.Label(new Rect(60, 80, 900, 30), System.DateTime.Now.ToString("yyyy-MM-dd  HH:mm:ss"), Osd.White, 24);
                if (t != null) Osd.Label(new Rect(60, 112, 900, 30), t.callsign + (t.isPlayer ? "" : "  // REMOTE FEED"), Osd.Green, 24);
            }
            else
                Osd.Label(new Rect(60, 44, 900, 34), rig.mode == ViewMode.Free ? "FREE CAMERA  [F3] BACK" : "OUTSIDE VIEW  [F4] BACK", Osd.White, 26);

            bool dm = m.mode == GameMode.Deathmatch;
            var df = m.mode == GameMode.Defuse ? m.Defuse : null;
            float left = Mathf.Max(0f, m.TimeLimit - m.RoundTime);
            if (df != null)
            {
                // the buy period counts down first; an armed charge shows no clock, only that it is armed
                bool freeze = m.State == MatchState.Briefing;
                string clock = freeze ? $"BUY {(int)df.FreezeLeft / 60:00}:{Mathf.CeilToInt(df.FreezeLeft) % 60:00}" : df.Planted ? "CHARGE ARMED" : $"{(int)left / 60:00}:{(int)left % 60:00}";
                bool hot = df.Planted ? blink : left < 30f && blink && !freeze;
                Osd.Label(new Rect(w - 660, 44, 600, 34), clock, hot ? Osd.Red : Osd.White, 28, TextAnchor.UpperRight);
                Osd.Label(new Rect(w - 760, 80, 700, 30), $"RND {m.Round:00}   KILO {m.score[0]} : {m.score[1]} ECHO", Osd.White, 24, TextAnchor.UpperRight);
                Osd.Label(new Rect(w - 760, 112, 700, 30), $"{(df.AttackingPlayer ? "ATTACK" : "DEFEND")}   TEAM {m.Alive(0)}/5", Osd.Green, 24, TextAnchor.UpperRight);
                Defuse(m, df, t, w, blink);
            }
            else
            {
            Osd.Label(new Rect(w - 660, 44, 600, 34), $"{(int)left / 60:00}:{(int)left % 60:00}", left < 30f && blink ? Osd.Red : Osd.White, 28, TextAnchor.UpperRight);
            }
            if (df != null) { }
            else if (dm)
            {
                int lead = m.Leader;
                Osd.Label(new Rect(w - 760, 80, 700, 30), $"DOWN {m.Kills[0]}   LOST {m.Deaths[0]}   PLACE {m.Place(0)}/{MatchManager.Fighters}", Osd.White, 24, TextAnchor.UpperRight);
                Osd.Label(new Rect(w - 760, 112, 700, 30), $"LEAD  {MatchManager.DmNames[lead]}  {m.Kills[lead]}/{m.killLimit}", lead == 0 ? Osd.Green : Osd.Dim, 24, TextAnchor.UpperRight);
            }
            else
            {
                Osd.Label(new Rect(w - 660, 80, 600, 30), $"RND {m.Round:00}   KILO {m.score[0]} : {m.score[1]} ECHO", Osd.White, 24, TextAnchor.UpperRight);
                Osd.Label(new Rect(w - 660, 112, 600, 30), $"TEAM {m.Alive(0)}/5", Osd.Green, 24, TextAnchor.UpperRight);
            }
            if (m.autoplay) Osd.Label(new Rect(w * 0.5f - 300, 44, 600, 30), "AUTOPLAY  [F9]", Osd.Dim, 22, TextAnchor.UpperCenter);

            // --- friendly tags, only on people actually in sight
            if (t != null && rig.mode != ViewMode.Free)
            {
                foreach (var op in m.Operators)
                {
                    if (dm || op == null || op == t || !op.Alive || op.team != 0) continue;
                    Vector3 head = op.EyePosition + Vector3.up * 0.28f;
                    Vector3 sp = _cam.WorldToScreenPoint(head);
                    if (sp.z < 0.5f || sp.z > 45f) continue;
                    // the lens bends the picture, so the overlay is bent the same way
                    Vector2 top = Through(sp, w), bottom = Through(_cam.WorldToScreenPoint(op.transform.position), w);
                    float x = top.x, y = top.y;
                    if (x < 40f || x > w - 40f || y < 40f || y > 1040f) continue;
                    if (Game.World.Sight.Blocked(_cam.transform.position, op.EyePosition)) continue;
                    var c = new Color(Osd.Green.r, Osd.Green.g, Osd.Green.b, Mathf.InverseLerp(45f, 25f, sp.z));
                    // detector frame around the figure, sized from its distance
                    float h = Mathf.Clamp(Mathf.Abs(bottom.y - y), 24f, 700f);
                    float fw = h * 0.42f;
                    Osd.Frame(new Rect(x - fw * 0.5f, y, fw, h), c, 2f);
                    Osd.Label(new Rect(x - 150, y - 30, 300, 26), op.callsign, c, 18, TextAnchor.UpperCenter);
                }
            }

            // --- what the operator found out by hand
            if (t != null && t.Alive)
            {
                if (Time.time - t.ReportTime < 2.8f)
                    Osd.Label(new Rect(w * 0.5f - 400, 880, 800, 34), t.Report, Osd.White, 28, TextAnchor.UpperCenter);
                if (Time.time < _infoUntil)
                    Osd.Label(new Rect(60, 1000, 800, 34), _info, Osd.White, 26);
            }

            // --- the wearer is down
            if (t != null && !t.Alive && rig.mode == ViewMode.Bodycam)
            {
                float lost = 1f - rig.Signal;
                Osd.Box(new Rect(0, 0, w, 1080), new Color(0f, 0f, 0f, lost * 0.55f));
                // tearing: a few bright horizontal bars jumping around
                for (int k = 0; k < 5; k++)
                {
                    float y = Mathf.Repeat(Mathf.Sin(Time.unscaledTime * (7f + k * 3.1f) + k) * 43758.5f, 1f) * 1080f;
                    Osd.Box(new Rect(0, y, w, 2f + 5f * lost), new Color(1f, 1f, 1f, 0.05f + 0.1f * lost));
                }
                if (lost > 0.35f && blink)
                    Osd.Label(new Rect(w * 0.5f - 500, 470, 1000, 80), "SIGNAL LOST", Osd.White, 64, TextAnchor.UpperCenter);
                if (lost > 0.35f)
                    Osd.Label(new Rect(w * 0.5f - 500, 560, 1000, 30), t.callsign + "  NO VITAL SIGNS", Osd.Red, 24, TextAnchor.UpperCenter);
                if (dm && m.State == MatchState.Live)
                    Osd.Label(new Rect(w * 0.5f - 500, 1000, 1000, 30), $"NEW UNIT GOING IN  {m.PlayerRespawnIn:0.0}", Osd.Green, 24, TextAnchor.UpperCenter);
                else if (m.Alive(0) > 0 && m.State == MatchState.Live)
                    Osd.Label(new Rect(w * 0.5f - 500, 1000, 1000, 30), "[LMB] SWITCH TO TEAM FEED", Osd.Dim, 22, TextAnchor.UpperCenter);
            }

            // --- round flow
            if (df != null && m.State == MatchState.Briefing)
            {
                if (m.StateTime < 6f)
                {
                    Osd.Label(new Rect(w * 0.5f - 600, 200, 1200, 80), $"ROUND {m.Round:00}", Osd.White, 64, TextAnchor.UpperCenter);
                    Osd.Label(new Rect(w * 0.5f - 800, 284, 1600, 34), df.AttackingPlayer ? "ATTACK  //  SET THE CHARGE ON SITE A OR B  //  ONE LIFE" : "DEFEND  //  KEEP THE CHARGE OFF BOTH SITES, OR MAKE IT SAFE", Osd.Green, 26, TextAnchor.UpperCenter);
                }
            }
            else if (df != null && m.State == MatchState.RoundEnd && m.StateTime > 1.0f)
            {
                bool won = m.LastWinner == 0;
                Osd.Label(new Rect(w * 0.5f - 700, 300, 1400, 80), df.Result, won ? Osd.White : Osd.Red, 64, TextAnchor.UpperCenter);
                Osd.Label(new Rect(w * 0.5f - 600, 384, 1200, 34), $"{(won ? "ROUND WON" : "ROUND LOST")}   //   KILO {m.score[0]} : {m.score[1]} ECHO", Osd.Green, 30, TextAnchor.UpperCenter);
            }
            else if (df != null && m.State != MatchState.MatchEnd) { }
            else if (m.State == MatchState.Briefing)
            {
                Osd.Label(new Rect(w * 0.5f - 600, 300, 1200, 80), dm ? "DEATHMATCH" : $"ROUND {m.Round:00}", Osd.White, 64, TextAnchor.UpperCenter);
                Osd.Label(new Rect(w * 0.5f - 700, 384, 1400, 34), dm ? $"EVERYONE IS HOSTILE  //  FIRST TO {m.killLimit}  //  NO FRIENDLY TAGS" : "CLEAR HANGAR 7  //  ONE LIFE  //  CHECK YOUR FIRE", Osd.Green, 26, TextAnchor.UpperCenter);
                Osd.Label(new Rect(w * 0.5f - 600, 426, 1200, 34), $"GO IN {Mathf.Max(0f, 3.2f - m.StateTime):0.0}", Osd.Dim, 26, TextAnchor.UpperCenter);
            }
            else if (m.State == MatchState.RoundEnd && m.StateTime > 1.2f)
            {
                string msg = m.LastWinner < 0 ? "TIME  //  DRAW" : m.LastWinner == 0 ? "HANGAR CLEAR" : "TEAM DOWN";
                Osd.Label(new Rect(w * 0.5f - 600, 300, 1200, 80), msg, m.LastWinner == 1 ? Osd.Red : Osd.White, 64, TextAnchor.UpperCenter);
                Osd.Label(new Rect(w * 0.5f - 600, 384, 1200, 34), $"KILO {m.score[0]} : {m.score[1]} ECHO", Osd.Green, 30, TextAnchor.UpperCenter);
            }
            else if (m.State == MatchState.MatchEnd && dm)
            {
                Osd.Box(new Rect(0, 0, w, 1080), new Color(0f, 0f, 0f, 0.66f));
                int place = m.Place(0);
                Osd.Label(new Rect(w * 0.5f - 700, 120, 1400, 90), place == 1 ? "LAST ONE STANDING" : "MATCH OVER", place == 1 ? Osd.White : Osd.Red, 72, TextAnchor.UpperCenter);
                Osd.Label(new Rect(w * 0.5f - 600, 214, 1200, 34), $"PLACED {place} OF {MatchManager.Fighters}     ROUNDS FIRED {m.ShotsFired}", Osd.Green, 28, TextAnchor.UpperCenter);
                Table(m, w, 290);
                Osd.Label(new Rect(w * 0.5f - 600, 290 + 44 * (MatchManager.Fighters + 1) + 30, 1200, 30), "[ENTER] MATCH MENU", Osd.Dim, 24, TextAnchor.UpperCenter);
            }
            else if (m.State == MatchState.MatchEnd)
            {
                Osd.Box(new Rect(0, 0, w, 1080), new Color(0f, 0f, 0f, 0.6f));
                bool won = m.score[0] > m.score[1];
                Osd.Label(new Rect(w * 0.5f - 700, 300, 1400, 90), won ? "MISSION COMPLETE" : "MISSION FAILED", won ? Osd.White : Osd.Red, 72, TextAnchor.UpperCenter);
                Osd.Label(new Rect(w * 0.5f - 600, 400, 1200, 34), $"KILO {m.score[0]} : {m.score[1]} ECHO", Osd.Green, 30, TextAnchor.UpperCenter);
                Osd.Label(new Rect(w * 0.5f - 600, 470, 1200, 30), $"ROUNDS FIRED {m.ShotsFired}     CONFIRMED DOWN {m.PlayerKills}", Osd.White, 24, TextAnchor.UpperCenter);
                Osd.Label(new Rect(w * 0.5f - 600, 560, 1200, 30), "[ENTER] MATCH MENU", Osd.Dim, 24, TextAnchor.UpperCenter);
            }

            // --- the table, while Tab is held
            var kb = UnityEngine.InputSystem.Keyboard.current;
            if (df != null && (m.State == MatchState.Live || m.State == MatchState.Briefing || m.State == MatchState.RoundEnd) && kb != null && kb.tabKey.isPressed)
            {
                Osd.Box(new Rect(w * 0.5f - 470, 220, 940, 44 * 12 + 60), new Color(0f, 0f, 0f, 0.62f));
                TeamTable(m, df, w, 240);
            }
            if (dm && m.State == MatchState.Live && kb != null && kb.tabKey.isPressed)
            {
                Osd.Box(new Rect(w * 0.5f - 420, 250, 840, 44 * (MatchManager.Fighters + 1) + 40), new Color(0f, 0f, 0f, 0.6f));
                Table(m, w, 270);
            }

            if (m.Paused)
            {
                Osd.Box(new Rect(0, 0, w, 1080), new Color(0f, 0f, 0f, 0.6f));
                Osd.Label(new Rect(w * 0.5f - 600, 380, 1200, 70), "RECORDING PAUSED", Osd.White, 56, TextAnchor.UpperCenter);
                Osd.Label(new Rect(w * 0.5f - 700, 470, 1400, 30), StageHub.Available ? "[CLICK] RESUME     [BACKSPACE] MATCH MENU     [F1] STAGE MENU" : "[CLICK] RESUME     [BACKSPACE] LEAVE", Osd.Dim, 24, TextAnchor.UpperCenter);
                Controls(w * 0.5f - 330, 560);
            }
        }

        static readonly int[] Order = new int[MatchManager.Fighters];

        // ------------------------------------------------------------------ the bomb mode
        void Defuse(MatchManager m, DefuseMode df, Operator t, float w, bool blink)
        {
            var bomb = df.bomb;
            // what the wearer carries, bottom left, like a status line of the recorder
            if (t != null && t.Alive && t.team == 0 && rig.mode == ViewMode.Bodycam)
            {
                string kit = t.armour >= 2 ? "PLATES+HELMET" : t.armour == 1 ? "PLATES" : "NO ARMOUR";
                if (t.defuseKit) kit += "   KIT";
                Osd.Label(new Rect(60, 944, 900, 30), $"$ {df.money[t.slot]}   {kit}", Osd.White, 24);
                string where = df.map.PlaceName(t.transform.position);
                int site = df.map.SiteAt(t.transform.position);
                Osd.Label(new Rect(60, 912, 900, 30), site >= 0 ? $"LOC  SITE {df.map.sites[site].name}" : $"LOC  {where}", site >= 0 ? Osd.Green : Osd.Dim, 22);
                if (bomb != null && bomb.carrier == t) Osd.Label(new Rect(60, 880, 900, 30), "CARRYING THE CHARGE", blink ? Osd.Red : Osd.White, 24);
            }
            if (Time.time < df.BannerUntil && df.Banner != "")
                Osd.Label(new Rect(w * 0.5f - 700, 150, 1400, 40), df.Banner, Osd.White, 32, TextAnchor.UpperCenter);
            if (m.State == MatchState.Briefing && df.AttackingPlayer)
                Osd.Label(new Rect(w * 0.5f - 700, 110, 1400, 30), $"TEAM PLAN  //  SITE {df.map.sites[df.planSite].name} BY THE {df.planRoute}", Osd.Dim, 22, TextAnchor.UpperCenter);

            // prompts and progress for the charge
            if (t != null && t.Alive && t.isPlayer && bomb != null && m.State == MatchState.Live)
            {
                string prompt = null;
                if (bomb.carrier == t && df.map.SiteAt(t.transform.position, 0.2f) >= 0 && df.PlantProgress <= 0f) prompt = "HOLD [F] TO SET THE CHARGE";
                else if (bomb.carrier == t && RoundClock(m) > 20f && df.map.SiteAt(t.transform.position) < 0) prompt = null;
                else if (bomb.state == BombState.Planted && t.team != df.attackTeam && df.DefuseProgress <= 0f
                    && (t.transform.position - bomb.transform.position).sqrMagnitude < 1.6f * 1.6f) prompt = t.defuseKit ? "HOLD [F] TO MAKE SAFE  (KIT)" : "HOLD [F] TO MAKE SAFE";
                else if (bomb.state == BombState.Dropped && t.team == df.attackTeam) prompt = "CHARGE IS DOWN  //  WALK OVER IT TO PICK IT UP";
                if (prompt != null) Osd.Label(new Rect(w * 0.5f - 600, 820, 1200, 30), prompt, Osd.Green, 24, TextAnchor.UpperCenter);
            }
            float prog = t != null && df.Planter == t ? df.PlantProgress : t != null && df.Defuser == t ? df.DefuseProgress : 0f;
            if (prog > 0f)
            {
                Osd.Label(new Rect(w * 0.5f - 400, 760, 800, 30), df.Planter == t ? "SETTING THE CHARGE" : "MAKING SAFE", Osd.White, 24, TextAnchor.UpperCenter);
                Osd.Frame(new Rect(w * 0.5f - 302, 798, 604, 18), Osd.White, 2f);
                Osd.Box(new Rect(w * 0.5f - 298, 802, 596 * Mathf.Clamp01(prog), 10), Osd.Green);
            }

            // the buy list
            var p = m.Player;
            if (m.BuyOpen && p != null && p.Alive)
            {
                float x = 110, y = 300;
                Osd.Box(new Rect(x - 30, y - 30, 900, 420), new Color(0f, 0f, 0f, 0.6f));
                Osd.Label(new Rect(x, y, 800, 34), $"ARMOURY          $ {df.money[p.slot]}", Osd.White, 30);
                for (int k = 0; k < DefuseMode.ItemName.Length; k++)
                {
                    var item = (BuyItem)k;
                    string no = df.Refusal(p, item);
                    string line = $"[{k + 1}]  {DefuseMode.ItemName[k],-24} $ {df.Cost(p, item),5}";
                    if (no != null && no != "NOT ENOUGH MONEY") line += "   " + no;
                    Osd.Label(new Rect(x, y + 52 + k * 42, 880, 34), line, no == null ? Osd.White : Osd.Dim, 26);
                }
                Osd.Label(new Rect(x, y + 52 + 6 * 42 + 14, 880, 30), "SIDEARM P9-C IS ISSUED   //   WHAT YOU CARRY OUT ALIVE YOU KEEP   //   [B] CLOSE", Osd.Dim, 20);
            }
            else if (p != null && p.Alive && df.CanBuy(p) && rig.target == p && Time.time >= _infoUntil)
                Osd.Label(new Rect(60, 1000, 800, 30), "[B] ARMOURY", Osd.Green, 24);
        }

        static float RoundClock(MatchManager m) => m.RoundTime;

        static void TeamTable(MatchManager m, DefuseMode df, float w, float y)
        {
            float x = w * 0.5f - 430;
            Osd.Label(new Rect(x, y, 860, 30), "UNIT           DOWN  LOST    MONEY   KIT", Osd.Dim, 24);
            int row = 1;
            for (int team = 0; team < 2; team++)
            {
                Osd.Label(new Rect(x, y + 44 * row++, 860, 30), team == 0 ? $"KILO  {(df.attackTeam == 0 ? "ATTACK" : "DEFEND")}  {m.score[0]}" : $"ECHO  {(df.attackTeam == 1 ? "ATTACK" : "DEFEND")}  {m.score[1]}", Osd.Green, 24);
                for (int k = 0; k < 5; k++)
                {
                    int s = team * 5 + k;
                    var op = s < m.Operators.Count ? m.Operators[s] : null;
                    bool alive = op != null && op.Alive;
                    string gun = op != null && op.weapons[0] != null ? op.weapons[0].spec.title : "P9-C";
                    // the other side's purse and kit are not ours to read
                    string own = team == 0 ? $"{df.money[s],6}   {gun}{(op != null && op.armour > 0 ? " +ARM" : "")}{(op != null && op.defuseKit ? " +KIT" : "")}" : "     -";
                    Osd.Label(new Rect(x, y + 44 * row++, 860, 34), $"{(op != null ? op.callsign : "-"),-12}   {m.Kills[s],3}   {m.Deaths[s],3}   {own}", !alive ? Osd.Dim : s == 0 ? Osd.Green : Osd.White, 26);
                }
            }
        }

        /// <summary>Deathmatch standings: most kills first, fewer deaths breaking ties.</summary>
        static void Table(MatchManager m, float w, float y)
        {
            for (int i = 0; i < Order.Length; i++) Order[i] = i;
            System.Array.Sort(Order, (a, b) => m.Kills[a] != m.Kills[b] ? m.Kills[b].CompareTo(m.Kills[a]) : m.Deaths[a].CompareTo(m.Deaths[b]));
            float x = w * 0.5f - 360;
            Osd.Label(new Rect(x, y, 720, 30), "     UNIT              DOWN    LOST", Osd.Dim, 24);
            for (int i = 0; i < Order.Length; i++)
            {
                int s = Order[i];
                Osd.Label(new Rect(x, y + 44 * (i + 1), 720, 34), $"{i + 1,2}   {MatchManager.DmNames[s],-14}    {m.Kills[s],3}     {m.Deaths[s],3}", s == 0 ? Osd.Green : Osd.White, 26);
            }
        }

        /// <summary>Where a point of the undistorted render ends up on screen after the fisheye, in 1080p reference units.</summary>
        Vector2 Through(Vector3 screenPoint, float w)
        {
            float nx = screenPoint.x / Screen.width - 0.5f, ny = screenPoint.y / Screen.height - 0.5f;
            if (_lens != null && _lens.enabled && _lens.fisheye && _lens.fisheyeAmount > 0.01f)
            {
                // same mapping as the lens shader: the frame corner is radius 1
                float aspect = (float)Screen.width / Screen.height, norm = Mathf.Sqrt(1f + aspect * aspect);
                float dx = nx * 2f * aspect / norm, dy = ny * 2f / norm;
                float r = Mathf.Sqrt(dx * dx + dy * dy), k = _lens.fisheyeAmount;
                if (r > 1e-4f)
                {
                    float s = Mathf.Atan(r * Mathf.Tan(k)) / (k * r);
                    nx *= s; ny *= s;
                }
            }
            return new Vector2((0.5f + nx) * w, (0.5f - ny) * 1080f);
        }

        void Menu(MatchManager m, float w)
        {
            Osd.Box(new Rect(0, 0, w, 1080), new Color(0f, 0f, 0f, 0.42f));
            for (int k = 0; k < 6; k++) Osd.Box(new Rect(0, 0, 1380f * (1f - k / 9f), 1080), new Color(0f, 0f, 0f, 0.07f));
            bool blink = Time.unscaledTime % 1f < 0.6f;
            Osd.Label(new Rect(104, 96, 900, 30), "CAM 04  //  STANDBY", Osd.Dim, 22);
            Osd.Label(new Rect(100, 132, 1400, 110), m.Title, Osd.White, 96);
            bool ffa = m.mode == GameMode.Deathmatch, bombMode = m.mode == GameMode.Defuse;
            Osd.Label(new Rect(104, 250, 1700, 34), ffa ? $"DEATHMATCH   //   {MatchManager.Fighters} UNITS, EVERYONE HOSTILE   //   FIRST TO {m.killLimit}"
                : bombMode ? "CHARGE   //   5 V 5   //   BUY, THEN SET OR STOP THE CHARGE ON SITE A OR B   //   FIRST TO 7"
                : "TEAM DEATHMATCH   //   5 V 5   //   ONE LIFE PER ROUND   //   FIRST TO 3", Osd.Green, 26);

            // the rows: one is under the cursor, values change left and right
            string[] keys = { "ENTER", "5", "1 2 3", "4", "- =", "F9", "6", "F1" };
            for (int i = 0; i < m.MenuRows.Count; i++)
            {
                var row = m.MenuRows[i];
                var r = MatchManager.MenuRect(i);
                bool sel = i == m.MenuIndex;
                bool action = row == MatchManager.MenuRow.Deploy || row == MatchManager.MenuRow.Map || row == MatchManager.MenuRow.Stages;
                if (sel)
                {
                    Osd.Box(r, new Color(1f, 1f, 1f, 0.08f));
                    Osd.Box(new Rect(r.x, r.y, 6f, r.height), Osd.Green);
                }
                bool deploy = row == MatchManager.MenuRow.Deploy;
                Osd.Label(new Rect(r.x + 28, r.y + 7, 360, 36), m.MenuLabel(row), sel ? Osd.White : Osd.Dim, deploy ? 30 : 26);
                string value = m.MenuValue(row);
                if (sel && !action) value = "<  " + value + "  >";
                Osd.Label(new Rect(r.x + 380, r.y + 7, 640, 36), value, sel ? (deploy && !blink ? Osd.White : Osd.Green) : Osd.Dim, deploy ? 30 : 26);
                Osd.Label(new Rect(r.xMax - 190, r.y + 11, 170, 28), "[" + keys[(int)row] + "]", new Color(1f, 1f, 1f, 0.3f), 20, TextAnchor.UpperRight);
            }

            // what the chosen mode is, beside the rows
            string[] notes = bombMode
                ? new[] { "EVERY ROUND", "15 S HELD AT THE START TO BUY", "BUYING STAYS OPEN 5 S MORE", "ROUND 1:55     CHARGE 40 S", "3 S TO SET     10 S TO MAKE SAFE", "(5 S WITH A KIT)", "$ 800 TO START", "KIT IS KEPT IF YOU LIVE", "SIDES CHANGE AFTER ROUND 6", "", "[B] ARMOURY", "[F] SET / MAKE SAFE (HOLD)", "[TAB] TEAM TABLE" }
                : ffa ? new[] { "DEATHMATCH", "NO TEAMS, NO FRIENDLY TAGS", "BACK IN AFTER 4 S", $"FIRST TO {m.killLimit}, OR 6 MINUTES", "", "SIDEARM  P9-C  9 MM  17 RND", "", "[TAB] TABLE" }
                : new[] { "TEAM DEATHMATCH", "KILO AGAINST ECHO", "ONE LIFE PER ROUND", "FIRST TEAM TO 3 ROUNDS", "", "SIDEARM  P9-C  9 MM  17 RND", "", "CHECK YOUR FIRE" };
            for (int i = 0; i < notes.Length; i++)
                Osd.Label(new Rect(1340, 362 + i * 34, 560, 30), notes[i], i == 0 ? Osd.Green : Osd.Dim, 22);

            Controls(104, 826);
            Osd.Label(new Rect(104, 968, 1700, 28), m.Map != null ? "GATES, DOORS, SHUTTERS, FENCES, CRATES, CASKS, POTS AND STALLS BREAK. THE BLAST TAKES THE REST."
                                                               : "PANELS, CRATES, PALLETS AND LAMPS BREAK. DAMAGE STAYS FOR THE WHOLE MATCH.", new Color(1f, 1f, 1f, 0.4f), 20);
            Osd.Label(new Rect(104, 1010, 1700, 28), "[UP] [DOWN] SELECT      [LEFT] [RIGHT] CHANGE      [ENTER] OK      OR USE THE MOUSE", Osd.White, 22);
        }

        static void Controls(float x, float y)
        {
            string[] lines =
            {
                "[WASD] MOVE   [SHIFT] RUN   [SPACE] JUMP   [C] CROUCH   [Q][E] LEAN",
                "[LMB] FIRE       [RMB] SHOULDER   [V] FIRE MODE   [1][2] WEAPON",
                "[R] RELOAD       HOLD [R] CHECK MAGAZINE          [T] INSPECT",
                "[F3] FREE CAM    [F4] OUTSIDE VIEW   [TAB] TABLE  [ESC] PAUSE",
            };
            foreach (var l in lines) { Osd.Label(new Rect(x, y, 1400, 28), l, Osd.Dim, 22); y += 32; }
        }
    }
}
