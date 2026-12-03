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
    public enum BuyItem { Smg, Shotgun, Carbine, Armour, ArmourHelmet, Kit }

    /// <summary>
    /// The bomb mode: five attackers have one charge to set on either of two sites, five defenders have to stop
    /// them or make it safe. Every round starts held in place with time to buy; money comes from rounds and
    /// kills; kit is kept by whoever lives. Sides change after the first half. It also runs the bots as a team:
    /// which site, who goes which way, who holds what, who rotates, who sets and who cuts.
    /// </summary>
    public sealed class DefuseMode
    {
        public const int StartMoney = 800, MaxMoney = 16000;
        public static readonly int[] Price = { 1250, 1300, 2900, 650, 1000, 400 };
        public static readonly string[] ItemName = { "MK-9      9 MM SMG", "M12       12 GA PUMP", "CR-556    5.56 CARBINE", "PLATES", "PLATES + HELMET", "DEFUSE KIT" };

        public float freezeTime = 15f, buyTime = 20f, roundLength = 115f, bombTime = 40f, plantTime = 3.2f, defuseTime = 10f, kitDefuseTime = 5f, endTime = 6f;
        public int roundsToWin = 7, halfLength = 6;

        public readonly int[] money = new int[MatchManager.Fighters];
        public int attackTeam;
        public Bomb bomb;
        public readonly DefuseMap map;
        public int planSite;
        public string planRoute = "";
        public bool BuyOpen;
        public string Banner = "";
        public float BannerUntil;
        public string Result = "";
        public float PlantProgress, DefuseProgress;
        public Operator Planter, Defuser;
        /// <summary>For automated runs: how each round ended, and how much the bots moved.</summary>
        public readonly int[] Outcomes = new int[5];     // attackers eliminated, defenders eliminated, time, exploded, defused
        public int Plants;
        public float PlantedAt = -1f;                    // round time of the last plant
        /// <summary>Test hook: send every attacker down one named route.</summary>
        public static string ForceRoute = "";

        public bool Planted => bomb != null && bomb.state == BombState.Planted;
        public bool AttackingPlayer => attackTeam == 0;
        public float FreezeLeft => Mathf.Max(0f, freezeTime - _m.StateTime);
        public float RoundLeft => Mathf.Max(0f, roundLength - _m.RoundTime);

        readonly MatchManager _m;
        readonly WeaponKind[] _keptPrimary = new WeaponKind[MatchManager.Fighters];
        readonly int[] _keptArmour = new int[MatchManager.Fighters];
        readonly bool[] _keptKit = new bool[MatchManager.Fighters];
        readonly float[] _skill = new float[MatchManager.Fighters];
        readonly int[] _lossStreak = new int[2];
        readonly BotController[] _bots = new BotController[MatchManager.Fighters];
        readonly DefuseMap.Route[] _route = new DefuseMap.Route[MatchManager.Fighters];
        readonly int[] _routeIndex = new int[MatchManager.Fighters];
        readonly DefuseMap.Post[] _post = new DefuseMap.Post[MatchManager.Fighters], _rotPost = new DefuseMap.Post[MatchManager.Fighters], _afterPost = new DefuseMap.Post[MatchManager.Fighters];
        readonly bool[] _rotates = new bool[MatchManager.Fighters];
        Vector3 _plantSpot;
        int _rotateTo = -1, _defuserSlot = -1, _lastPlan = -1, _afterSite = -1;
        float _rotateAt, _nextCoach;
        bool _lastPlanWon = true, _ended;

        static readonly string[] CallA = { "KILO 1-1", "KILO 1-2", "KILO 1-3", "KILO 1-4", "KILO 1-5" };
        static readonly string[] CallB = { "ECHO 2-1", "ECHO 2-2", "ECHO 2-3", "ECHO 2-4", "ECHO 2-5" };

        public DefuseMode(MatchManager match, DefuseMap m)
        {
            _m = match; map = m;
        }

        public void Say(string text, float seconds = 4f)
        {
            Banner = text; BannerUntil = Time.time + seconds;
        }

        // ------------------------------------------------------------------ match and round
        public void BeginMatch()
        {
            attackTeam = 0;
            _lossStreak[0] = _lossStreak[1] = 0;
            for (int i = 0; i < money.Length; i++)
            {
                money[i] = StartMoney;
                _keptPrimary[i] = WeaponKind.Pistol; _keptArmour[i] = 0; _keptKit[i] = false;
                _skill[i] = i == 0 ? 0.75f : Random.Range(0.4f, 0.82f);
                _m.Kills[i] = _m.Deaths[i] = 0;
            }
            for (int i = 0; i < Outcomes.Length; i++) Outcomes[i] = 0;
            Plants = 0;
            BotController.StuckEvents = BotController.Rescues = 0;
            BotController.StuckLog.Clear();
            BeginRound();
        }

        public void BeginRound()
        {
            _m.Clear();
            Arena.Restore();            // every round starts on an untouched map
            _m.Round++;
            if (_m.Round == halfLength + 1)
            {
                // half time: the sides change over and everyone starts from nothing again
                attackTeam = 1 - attackTeam;
                _lossStreak[0] = _lossStreak[1] = 0;
                for (int i = 0; i < money.Length; i++) { money[i] = StartMoney; _keptPrimary[i] = WeaponKind.Pistol; _keptArmour[i] = 0; _keptKit[i] = false; }
                Say("HALF TIME  //  SIDES CHANGE", 6f);
            }
            for (int team = 0; team < 2; team++)
                for (int k = 0; k < 5; k++)
                {
                    int slot = team * 5 + k;
                    bool attack = team == attackTeam;
                    var spawns = attack ? map.attackSpawns : map.defendSpawns;
                    Vector3 pos = spawns[k % spawns.Length];
                    if (NavMesh.SamplePosition(pos, out var hit, 2f, NavMesh.AllAreas)) pos = hit.position;
                    var op = _m.Create((team == 0 ? CallA : CallB)[k], team, slot, slot == 0, pos, attack ? map.attackYaw : map.defendYaw,
                        team == 0 ? _m.operatorBlack : _m.operatorGreen, _keptPrimary[slot], _skill[slot]);
                    op.armour = _keptArmour[slot];
                    op.defuseKit = _keptKit[slot] && !attack;
                    op.frozen = true;
                    _m.Operators.Add(op);
                    _bots[slot] = op.GetComponent<BotController>();
                }
            if (bomb != null) Object.Destroy(bomb.gameObject);
            bomb = Bomb.Create(_m.bombPrefab);
            bomb.Attach(_m.Operators[attackTeam * 5 + Random.Range(0, 5)]);
            PlantProgress = DefuseProgress = 0f;
            Planter = Defuser = null;
            PlantedAt = -1f;
            _ended = false;
            _m.ResetRoundClock();
            _m.SetState(MatchState.Briefing);       // the armoury is open from here
            for (int team = 0; team < 2; team++) _saving[team] = Saving(team);
            for (int slot = 0; slot < MatchManager.Fighters; slot++)
                if (slot != 0 || _m.autoplay) BotBuy(slot);
            if (_saving[0] && !_m.autoplay) Say("TEAM CALL  //  SAVE THIS ROUND, BUY THE NEXT", 6f);
            Plan();
            _m.rig.SetMode(ViewMode.Bodycam);
            _m.rig.SetTarget(_m.Player);
            _m.SetPaused(false);
            BuyOpen = !_m.autoplay;
            if (!Application.isEditor || Application.isFocused) MatchManager.LockCursor(true);
        }

        public void Clear()
        {
            if (bomb != null) Object.Destroy(bomb.gameObject);
            bomb = null;
        }

        // ------------------------------------------------------------------ buying
        public bool CanBuy(Operator op)
        {
            if (op == null || !op.Alive) return false;
            bool inTime = _m.State == MatchState.Briefing || (_m.State == MatchState.Live && _m.RoundTime < buyTime - freezeTime);
            if (!inTime) return false;
            var spawns = op.team == attackTeam ? map.attackSpawns : map.defendSpawns;
            return (op.transform.position - spawns[2 % spawns.Length]).sqrMagnitude < 16f * 16f;
        }

        /// <summary>Why this cannot be bought right now, or null if it can.</summary>
        public string Refusal(Operator op, BuyItem item)
        {
            if (!CanBuy(op)) return "BUY PERIOD OVER";
            if (item == BuyItem.Kit && op.team == attackTeam) return "DEFENDERS ONLY";
            if (item == BuyItem.Kit && op.defuseKit) return "ALREADY CARRIED";
            if (item == BuyItem.Armour && op.armour >= 1) return "ALREADY WORN";
            if (item == BuyItem.ArmourHelmet && op.armour >= 2) return "ALREADY WORN";
            var have = op.weapons[0] != null ? op.weapons[0].spec.kind : WeaponKind.Pistol;
            if (item <= BuyItem.Carbine && have == Kind(item)) return "ALREADY CARRIED";
            if (money[op.slot] < Cost(op, item)) return "NOT ENOUGH MONEY";
            return null;
        }

        public int Cost(Operator op, BuyItem item) => item == BuyItem.ArmourHelmet && op.armour == 1 ? Price[(int)BuyItem.ArmourHelmet] - Price[(int)BuyItem.Armour] : Price[(int)item];

        static WeaponKind Kind(BuyItem item) => item == BuyItem.Smg ? WeaponKind.Smg : item == BuyItem.Shotgun ? WeaponKind.Shotgun : WeaponKind.Carbine;

        public bool Buy(Operator op, BuyItem item)
        {
            if (Refusal(op, item) != null) return false;
            money[op.slot] -= Cost(op, item);
            switch (item)
            {
                case BuyItem.Armour: op.armour = 1; break;
                case BuyItem.ArmourHelmet: op.armour = 2; break;
                case BuyItem.Kit: op.defuseKit = true; break;
                default: op.Replace(0, _m.Prefab(Kind(item)), Kind(item), true); break;
            }
            if (op.isPlayer) Sfx.Play("buy", op.ChestPosition, 0.7f, 0.05f, 1f, 10f);
            return true;
        }

        readonly bool[] _saving = new bool[2];

        bool LastChance => _m.Round == halfLength || _m.score[0] == roundsToWin - 1 || _m.score[1] == roundsToWin - 1;

        /// <summary>A team that cannot buy rifles now but could next round, if it spends nothing, keeps its money.</summary>
        bool Saving(int team)
        {
            if (LastChance || _m.Round == 1 || _m.Round == halfLength + 1) return false;
            int sum = 0, guns = 0;
            for (int k = 0; k < 5; k++)
            {
                sum += money[team * 5 + k];
                if (_keptPrimary[team * 5 + k] != WeaponKind.Pistol) guns++;
            }
            float average = sum / 5f;
            int next = Mathf.Min(1400 + 500 * _lossStreak[team], 3400);
            return guns < 2 && average < 3300f && average + next >= 3500f;
        }

        void BotBuy(int slot)
        {
            if (_saving[slot / 5]) return;
            var op = _m.Operators[slot];
            bool defend = op.team != attackTeam;
            bool hasGun = op.weapons[0] != null;
            int cash = money[slot];
            // the last round of a half is worth nothing to save for
            bool spendAll = LastChance;
            if (!hasGun)
            {
                if (cash >= 3550) Buy(op, BuyItem.Carbine);
                else if (cash >= 1900 || (spendAll && cash >= 1250)) Buy(op, Random.value < 0.22f ? BuyItem.Shotgun : BuyItem.Smg);
            }
            else if (op.weapons[0].spec.kind != WeaponKind.Carbine && cash >= 4600) Buy(op, BuyItem.Carbine);
            cash = money[slot];
            if (op.armour < 2 && cash >= Cost(op, BuyItem.ArmourHelmet) && (op.weapons[0] != null || cash < 1900)) Buy(op, BuyItem.ArmourHelmet);
            else if (op.armour < 1 && cash >= Price[(int)BuyItem.Armour] && (op.weapons[0] != null || Random.value < 0.6f || spendAll)) Buy(op, BuyItem.Armour);
            if (defend && !op.defuseKit && money[slot] >= 400 && (op.weapons[0] != null || spendAll) && Random.value < 0.7f) Buy(op, BuyItem.Kit);
        }

        // ------------------------------------------------------------------ the plan for the round
        void Plan()
        {
            // go back where it worked, more often than not; somewhere else after a failure
            if (_lastPlan < 0) planSite = Random.Range(0, map.sites.Length);
            else planSite = Random.value < (_lastPlanWon ? 0.55f : 0.3f) ? _lastPlan : 1 - _lastPlan;
            _lastPlan = planSite;
            var forced = ForceRoute != "" ? System.Array.Find(map.routes, r => r.name == ForceRoute) : null;
            if (forced != null) { planSite = forced.site; _lastPlan = planSite; }
            var ways = new List<DefuseMap.Route>();
            foreach (var r in map.routes) if (r.site == planSite) ways.Add(r);
            Shuffle(ways);
            if (forced != null) { ways.Clear(); ways.Add(forced); }
            // two go one way, two another, one takes the third; the charge travels with the first pair
            int[] share = { 0, 0, 1, 1, 2 };
            var attackers = new List<int>();
            for (int k = 0; k < 5; k++) attackers.Add(attackTeam * 5 + k);
            Shuffle(attackers);
            int carrier = bomb.carrier != null ? bomb.carrier.slot : -1;
            if (carrier >= 0) { attackers.Remove(carrier); attackers.Insert(0, carrier); }
            for (int k = 0; k < attackers.Count; k++)
            {
                _route[attackers[k]] = ways[share[k] % ways.Count];
                _routeIndex[attackers[k]] = 1;
            }
            planRoute = ways.Count > 0 ? ways[0].name.Substring(ways[0].name.IndexOf('_') + 1).ToUpperInvariant() : "";
            AssignAfter(planSite);
            var site = map.sites[planSite];
            _plantSpot = site.Centre;
            for (int tries = 0; tries < 12; tries++)
            {
                Vector3 p = new Vector3(Random.Range(site.min.x + 1.6f, site.max.x - 1.6f), site.y, Random.Range(site.min.y + 1.6f, site.max.y - 1.6f));
                if (NavMesh.SamplePosition(p, out var hit, 1.2f, NavMesh.AllAreas) && site.Contains(hit.position, 1f)
                    && !Physics.CheckSphere(hit.position + Vector3.up * 0.9f, 0.45f, Layers.World, QueryTriggerInteraction.Ignore))
                { _plantSpot = hit.position; break; }
            }

            // defenders: two on each site, one in the middle
            var defenders = new List<int>();
            for (int k = 0; k < 5; k++) defenders.Add((1 - attackTeam) * 5 + k);
            Shuffle(defenders);
            string[] groups = { map.sites[0].name, map.sites[0].name, map.sites[1].name, map.sites[1].name, "MID" };
            var used = new HashSet<DefuseMap.Post>();
            for (int k = 0; k < defenders.Count; k++)
            {
                _post[defenders[k]] = PickPost(map.holds, groups[k], used, Vector3.zero, false);
                _rotPost[defenders[k]] = null;
                _rotates[defenders[k]] = false;
            }
            _rotateTo = -1; _rotateAt = 0f; _defuserSlot = -1; _afterSite = -1;
        }

        void AssignAfter(int site)
        {
            var used = new HashSet<DefuseMap.Post>();
            for (int k = 0; k < 5; k++)
            {
                int slot = attackTeam * 5 + k;
                var op = slot < _m.Operators.Count ? _m.Operators[slot] : null;
                _afterPost[slot] = PickPost(map.after, map.sites[site].name, used, op != null ? op.transform.position : Vector3.zero, _afterSite >= 0 || bomb.state == BombState.Planted);
            }
        }

        static DefuseMap.Post PickPost(DefuseMap.Post[] posts, string group, HashSet<DefuseMap.Post> used, Vector3 from, bool nearest)
        {
            DefuseMap.Post best = null;
            float bestScore = float.MaxValue;
            foreach (var p in posts)
            {
                if (p.group != group || used.Contains(p)) continue;
                float s = nearest ? (p.position - from).sqrMagnitude : Random.value;
                if (s < bestScore) { bestScore = s; best = p; }
            }
            if (best == null) foreach (var p in posts) if (p.group == group) { best = p; break; }
            if (best != null) used.Add(best);
            return best;
        }

        static void Shuffle<T>(List<T> list)
        {
            for (int i = list.Count - 1; i > 0; i--)
            {
                int j = Random.Range(0, i + 1);
                (list[i], list[j]) = (list[j], list[i]);
            }
        }

        // ------------------------------------------------------------------ every frame
        public void TickFreeze()
        {
            var kb = Keyboard.current;
            if (_m.PlayerInput != null) _m.PlayerInput.inputEnabled = !_m.Paused;
            BuyKeys(kb);
            if (_m.StateTime < freezeTime) return;
            foreach (var op in _m.Operators) if (op != null) op.frozen = false;
            _m.SetState(MatchState.Live);
            Say(attackTeam == 0 ? "GO  //  SET THE CHARGE" : "GO  //  HOLD THE SITES", 3f);
        }

        void BuyKeys(Keyboard kb)
        {
            var p = _m.Player;
            if (kb == null || p == null || _m.autoplay) { if (_m.autoplay) BuyOpen = false; return; }
            if (!CanBuy(p)) { BuyOpen = false; return; }
            if (kb.bKey.wasPressedThisFrame) BuyOpen = !BuyOpen;
            if (!BuyOpen) return;
            Key[] keys = { Key.Digit1, Key.Digit2, Key.Digit3, Key.Digit4, Key.Digit5, Key.Digit6 };
            for (int k = 0; k < keys.Length; k++)
            {
                if (!kb[keys[k]].wasPressedThisFrame) continue;
                string no = Refusal(p, (BuyItem)k);
                if (no != null) Say(no, 1.6f);
                else Buy(p, (BuyItem)k);
            }
        }

        public void TickLive(Mouse mouse)
        {
            float dt = Time.deltaTime;
            _m.AdvanceRoundClock(dt);
            _m.Spectate(mouse);
            BuyKeys(Keyboard.current);
            TickBomb(dt);
            if (_ended) return;

            int atk = _m.Alive(attackTeam), def = _m.Alive(1 - attackTeam);
            if (bomb.state == BombState.Planted)
            {
                if (def == 0) End(attackTeam, "DEFENDERS DOWN", 1);
            }
            else if (bomb.state != BombState.Exploded && bomb.state != BombState.Defused)
            {
                if (atk == 0) End(1 - attackTeam, "ATTACKERS DOWN", 0);
                else if (def == 0) End(attackTeam, "DEFENDERS DOWN", 1);
                else if (_m.RoundTime > roundLength) End(1 - attackTeam, "OUT OF TIME", 2);
            }
            if (!_ended && Time.time >= _nextCoach)
            {
                _nextCoach = Time.time + 0.3f;
                Coach();
            }
        }

        public void TickEnd(Mouse mouse)
        {
            _m.Spectate(mouse);
            // a charge still counting when the round was decided goes off all the same
            TickBomb(Time.deltaTime);
            if (_m.StateTime < endTime) return;
            if (_m.score[0] >= roundsToWin || _m.score[1] >= roundsToWin) { _m.SetState(MatchState.MatchEnd); MatchManager.LockCursor(false); }
            else BeginRound();
        }

        void TickBomb(float dt)
        {
            foreach (var op in _m.Operators) if (op != null) op.busyHands = false;
            switch (bomb.state)
            {
                case BombState.Carried:
                {
                    var c = bomb.carrier;
                    int s = c != null && c.Alive ? map.SiteAt(c.transform.position, 0.2f) : -1;
                    bool still = c != null && new Vector2(c.Velocity.x, c.Velocity.z).sqrMagnitude < 0.5f;
                    if (!_ended && s >= 0 && c.input.use && still)
                    {
                        Planter = c;
                        c.busyHands = true;
                        PlantProgress += dt / plantTime;
                        if (PlantProgress >= 1f)
                        {
                            Vector3 at = c.transform.position + c.transform.forward * 0.45f;
                            bomb.Plant(at, c.transform.eulerAngles.y + Random.Range(-25f, 25f), s, bombTime);
                            money[c.slot] = Mathf.Min(MaxMoney, money[c.slot] + 300);
                            Plants++;
                            PlantedAt = _m.RoundTime;
                            PlantProgress = 0f; Planter = null;
                            Say($"CHARGE SET  //  SITE {map.sites[s].name}", 5f);
                            _afterSite = s;
                            AssignAfter(s);
                            _defuserSlot = -1;
                        }
                    }
                    else { PlantProgress = 0f; Planter = null; }
                    break;
                }
                case BombState.Dropped:
                {
                    if (_ended) break;
                    foreach (var op in _m.Operators)
                    {
                        if (op == null || !op.Alive || op.team != attackTeam) continue;
                        Vector3 d = op.transform.position - bomb.transform.position;
                        if (Mathf.Abs(d.y) > 1.6f || d.x * d.x + d.z * d.z > 1.4f * 1.4f || Time.time - bomb.droppedAt < 0.4f) continue;
                        bomb.Attach(op);
                        Say(op.team == 0 ? $"CHARGE RECOVERED  //  {op.callsign}" : "", 3f);
                        break;
                    }
                    break;
                }
                case BombState.Planted:
                {
                    if (bomb.Left <= 0f)
                    {
                        bomb.Explode();
                        Defuser = null; DefuseProgress = 0f;
                        if (!_ended) End(attackTeam, "CHARGE DETONATED", 3);
                        break;
                    }
                    if (_ended) break;
                    Operator who = null;
                    float best = 1.6f * 1.6f;
                    foreach (var op in _m.Operators)
                    {
                        if (op == null || !op.Alive || op.team == attackTeam || !op.input.use) continue;
                        Vector3 d = op.transform.position - bomb.transform.position;
                        float d2 = d.x * d.x + d.z * d.z;
                        if (Mathf.Abs(d.y) > 1.6f || d2 > best || new Vector2(op.Velocity.x, op.Velocity.z).sqrMagnitude > 0.5f) continue;
                        if (op == Defuser) { who = op; break; }     // whoever has started keeps the job
                        best = d2; who = op;
                    }
                    if (who != Defuser) { Defuser = who; DefuseProgress = 0f; if (who != null) Sfx.Play("selector", bomb.transform.position, 0.8f, 0.05f, 1.5f, 18f); }
                    if (Defuser != null)
                    {
                        Defuser.busyHands = true;
                        DefuseProgress += dt / (Defuser.defuseKit ? kitDefuseTime : defuseTime);
                        if (DefuseProgress >= 1f)
                        {
                            bomb.MakeSafe();
                            money[Defuser.slot] = Mathf.Min(MaxMoney, money[Defuser.slot] + 300);
                            Defuser = null; DefuseProgress = 0f;
                            End(1 - attackTeam, "CHARGE MADE SAFE", 4);
                        }
                    }
                    else DefuseProgress = 0f;
                    break;
                }
            }
        }

        public void OnDied(Operator who, HitInfo h)
        {
            _m.Deaths[who.slot]++;
            if (h.shooter != null && h.shooter != who && h.shooter.team != who.team)
            {
                _m.Kills[h.shooter.slot]++;
                var kind = h.weapon != null ? h.weapon.kind : WeaponKind.Carbine;
                int reward = kind == WeaponKind.Smg ? 600 : kind == WeaponKind.Shotgun ? 900 : 300;
                money[h.shooter.slot] = Mathf.Min(MaxMoney, money[h.shooter.slot] + reward);
            }
            if (bomb != null && bomb.carrier == who)
            {
                bomb.Drop(who.ChestPosition);
                PlantProgress = 0f; Planter = null;
                if (!_ended) Say("CHARGE DROPPED", 3f);
            }
        }

        void End(int winner, string reason, int outcome)
        {
            if (_ended) return;
            _ended = true;
            Outcomes[outcome]++;
            _m.LastWinner = winner;
            _m.score[winner]++;
            bool planted = bomb.state == BombState.Planted || bomb.state == BombState.Exploded || bomb.state == BombState.Defused;
            _lastPlanWon = winner == attackTeam;
            for (int slot = 0; slot < MatchManager.Fighters; slot++)
            {
                int team = slot / 5;
                int gain;
                if (team == winner) gain = outcome >= 3 ? 3500 : 3250;
                else gain = Mathf.Min(1400 + 500 * _lossStreak[team], 3400) + (team == attackTeam && planted ? 800 : 0);
                money[slot] = Mathf.Min(MaxMoney, money[slot] + gain);
                var op = slot < _m.Operators.Count ? _m.Operators[slot] : null;
                bool alive = op != null && op.Alive;
                // whoever walks away keeps what he carries
                _keptPrimary[slot] = alive && op.weapons[0] != null ? op.weapons[0].spec.kind : WeaponKind.Pistol;
                _keptArmour[slot] = alive ? op.armour : 0;
                _keptKit[slot] = alive && op.defuseKit;
            }
            _lossStreak[1 - winner]++;
            _lossStreak[winner] = 0;
            Result = reason;
            string siteName = bomb.site >= 0 ? map.sites[bomb.site].name : "-";
            _m.Log.Add($"round {_m.Round}: {_m.RoundTime:0} s, {(winner == 0 ? "KILO" : "ECHO")} ({(winner == attackTeam ? "attack" : "defence")}) {reason}, plan {map.sites[planSite].name}/{planRoute}, planted {siteName}{(PlantedAt >= 0f ? $" at {PlantedAt:0} s" : "")}, alive {_m.Alive(0)} v {_m.Alive(1)}");
            foreach (var op in _m.Operators) if (op != null) op.busyHands = false;
            BuyOpen = false;
            _m.SetState(MatchState.RoundEnd);
        }

        // ------------------------------------------------------------------ the bots, run as two teams
        void Coach()
        {
            Scout();
            if (bomb.state == BombState.Planted && (_defuserSlot < 0 || !Usable(_defuserSlot)))
            {
                // nearest man with a kit, or just the nearest
                float best = float.MaxValue;
                _defuserSlot = -1;
                for (int k = 0; k < 5; k++)
                {
                    int slot = (1 - attackTeam) * 5 + k;
                    if (!Usable(slot)) continue;
                    var op = _m.Operators[slot];
                    float d = Vector3.Distance(op.transform.position, bomb.transform.position) * (op.defuseKit ? 0.7f : 1f);
                    if (d < best) { best = d; _defuserSlot = slot; }
                }
            }
            int fetcher = -1;
            if (bomb.state == BombState.Dropped)
            {
                float best = float.MaxValue;
                for (int k = 0; k < 5; k++)
                {
                    int slot = attackTeam * 5 + k;
                    if (!Usable(slot)) continue;
                    float d = (_m.Operators[slot].transform.position - bomb.transform.position).sqrMagnitude;
                    if (d < best) { best = d; fetcher = slot; }
                }
            }
            for (int slot = 0; slot < MatchManager.Fighters && slot < _m.Operators.Count; slot++)
            {
                if (!Usable(slot)) continue;
                var op = _m.Operators[slot];
                _bots[slot].order = op.team == attackTeam ? AttackOrder(op, slot, slot == fetcher) : DefendOrder(op, slot);
            }
        }

        bool Usable(int slot)
        {
            var op = slot < _m.Operators.Count ? _m.Operators[slot] : null;
            return op != null && op.Alive && _bots[slot] != null && _bots[slot].enabled;
        }

        /// <summary>What the defence knows: attackers in somebody's sights or giving themselves away by firing.</summary>
        void Scout()
        {
            if (bomb.state == BombState.Planted || Time.time < _rotateAt) return;
            int[] seen = new int[map.sites.Length];
            for (int k = 0; k < 5; k++)
            {
                var a = _m.Operators[attackTeam * 5 + k];
                if (a == null || !a.Alive) continue;
                bool known = Time.time - a.Weapon.LastShotTime < 1.5f;
                for (int j = 0; j < 5 && !known; j++)
                {
                    int ds = (1 - attackTeam) * 5 + j;
                    if (Usable(ds) && _bots[ds].Target == a && _bots[ds].Sees) known = true;
                }
                if (!known) continue;
                // which site is he nearer to, by the ground he is on
                float best = 34f;
                int near = -1;
                for (int s = 0; s < map.sites.Length; s++)
                {
                    float d = Vector3.Distance(a.transform.position, map.sites[s].Centre);
                    if (d < best) { best = d; near = s; }
                }
                if (near >= 0) seen[near] += a == bomb.carrier ? 2 : 1;
            }
            for (int s = 0; s < seen.Length; s++)
            {
                if (seen[s] < 2 || s == _rotateTo) continue;
                _rotateTo = s;
                _rotateAt = Time.time + 12f;
                // the middle man goes, and one from the other site
                var used = new HashSet<DefuseMap.Post>();
                bool sent = false;
                for (int k = 0; k < 5; k++)
                {
                    int slot = (1 - attackTeam) * 5 + k;
                    var post = _post[slot];
                    _rotates[slot] = false;
                    if (post == null) continue;
                    if (post.group == map.sites[s].name) { used.Add(post); continue; }
                    if (post.group != "MID" && sent) continue;
                    if (post.group != "MID") sent = true;
                    _rotates[slot] = true;
                }
                for (int k = 0; k < 5; k++)
                {
                    int slot = (1 - attackTeam) * 5 + k;
                    if (_rotates[slot]) _rotPost[slot] = PickPost(map.holds, map.sites[s].name, used, Vector3.zero, false);
                }
            }
        }

        BotOrder AttackOrder(Operator op, int slot, bool fetch)
        {
            var o = new BotOrder { valid = true };
            Vector3 pos = op.transform.position;
            bool late = RoundLeft < 45f;
            if (bomb.state == BombState.Planted)
            {
                var post = _afterPost[slot];
                if (bomb.Left < 8f && DefuseProgress <= 0f)
                {
                    // the job is done: nobody stays to watch it go off
                    o.goal = Away(pos, _route[slot]); o.look = o.goal + Vector3.up; o.run = true; o.strict = true;
                    return o;
                }
                if (DefuseProgress > 0f || post == null)
                {
                    // someone is on the charge: get eyes on it
                    o.goal = bomb.transform.position; o.look = bomb.transform.position + Vector3.up; o.run = true;
                    return o;
                }
                o.goal = post.position; o.look = post.look; o.hold = true; o.crouch = slot % 2 == 0;
                o.run = (pos - post.position).sqrMagnitude > 100f;
                return o;
            }
            if (fetch)
            {
                o.goal = bomb.transform.position; o.look = o.goal; o.run = true; o.strict = true;
                return o;
            }
            var route = _route[slot];
            bool carrier = bomb.carrier == op;
            int last = route.points.Length - 1;
            int i = Mathf.Clamp(_routeIndex[slot], 0, last);
            // a node is passed once it is close, or once the next one is closer than it is
            while (i < last && (Flat(pos, route.points[i]) < 3.2f || Flat(pos, route.points[i + 1]) < Flat(route.points[i], route.points[i + 1]) * 0.8f)) i++;
            _routeIndex[slot] = i;
            if (i < last)
            {
                o.goal = route.points[i];
                o.look = route.points[Mathf.Min(i + 1, last)] + Vector3.up * 1.4f;
                // own ground is crossed at a run; the last stretch is taken weapon up
                o.run = late || i < last - 2;
                return o;
            }
            if (carrier)
            {
                o.goal = _plantSpot; o.look = map.sites[planSite].Centre + Vector3.up; o.use = true; o.strict = true; o.run = late;
                return o;
            }
            var hold = _afterPost[slot];
            if (hold == null || bomb.state == BombState.Dropped) { o.goal = route.points[last]; o.look = o.goal + Vector3.up; o.hold = true; return o; }
            // on the site, waiting for the charge: cover the ways the defence comes from
            o.goal = hold.position; o.look = hold.look; o.hold = true; o.crouch = slot % 2 == 1; o.run = late;
            return o;
        }

        BotOrder DefendOrder(Operator op, int slot)
        {
            var o = new BotOrder { valid = true };
            Vector3 pos = op.transform.position;
            if (bomb.state == BombState.Planted)
            {
                Vector3 b = bomb.transform.position;
                float d = Vector3.Distance(pos, b);
                bool playerOnIt = Defuser != null && Defuser.slot != slot;
                // too late to cut it, or not the one cutting: get clear of the blast
                float cut = op.defuseKit ? kitDefuseTime : defuseTime;
                float still = Defuser == op ? cut * (1f - DefuseProgress) : cut + Mathf.Max(0f, d - 1.2f) / 4.5f;
                bool hopeless = bomb.Left < still - 0.2f;
                if ((slot == _defuserSlot && !playerOnIt && hopeless) || ((slot != _defuserSlot || playerOnIt) && bomb.Left < 6f))
                {
                    var home = map.defendSpawns[slot % map.defendSpawns.Length];
                    o.goal = (home - b).sqrMagnitude > 22f * 22f ? home : map.attackSpawns[0];
                    o.look = o.goal + Vector3.up; o.run = true; o.strict = true;
                    return o;
                }
                if (slot == _defuserSlot && !playerOnIt)
                {
                    float need = (op.defuseKit ? kitDefuseTime : defuseTime) + d / 4.2f;
                    o.goal = b; o.look = b + Vector3.up * 0.3f; o.use = true; o.run = d > 8f;
                    // with no time to spare, or nobody left to stop him, he goes straight for it
                    o.strict = bomb.Left < need + 6f || _m.Alive(attackTeam) == 0;
                    return o;
                }
                // the rest close on the site and cover the man on the charge
                var cover = NearestPost(map.holds, map.sites[bomb.site].name, pos, slot);
                o.goal = cover != null && d < 30f ? cover.position : b;
                o.look = b + Vector3.up; o.hold = true; o.run = d > 14f;
                return o;
            }
            var post = _rotates[slot] && _rotPost[slot] != null ? _rotPost[slot] : _post[slot];
            if (post == null) { o.valid = false; return o; }
            o.goal = post.position; o.look = post.look; o.hold = true; o.crouch = (slot + _m.Round) % 3 == 0;
            o.run = (pos - post.position).sqrMagnitude > 64f;
            return o;
        }

        /// <summary>Somewhere back along the way he came that the blast does not reach.</summary>
        Vector3 Away(Vector3 from, DefuseMap.Route route)
        {
            Vector3 b = bomb.transform.position;
            if (route != null)
                for (int i = route.points.Length - 2; i >= 0; i--)
                    if ((route.points[i] - b).sqrMagnitude > 24f * 24f) return route.points[i];
            return map.attackSpawns[0];
        }

        DefuseMap.Post NearestPost(DefuseMap.Post[] posts, string group, Vector3 from, int salt)
        {
            // each man takes a different one of the posts on that site
            var list = new List<DefuseMap.Post>();
            foreach (var p in posts) if (p.group == group) list.Add(p);
            if (list.Count == 0) return null;
            return list[salt % list.Count];
        }

        static float Flat(Vector3 a, Vector3 b) => new Vector2(a.x - b.x, a.z - b.z).magnitude;
    }
}
