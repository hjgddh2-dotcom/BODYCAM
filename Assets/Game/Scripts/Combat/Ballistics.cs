using Game.Characters;
using Game.Weapons;
using Game.World;
using UnityEngine;

namespace Game.Combat
{
    public struct HitInfo
    {
        public Operator shooter;
        public WeaponSpec weapon;
        public BodyZone zone;
        public Vector3 point, direction;
        public float damage;
        public Rigidbody body;
    }

    /// <summary>Hitscan bullets that go through chipboard, lose energy on the way, and scare whoever they pass.</summary>
    public static class Ballistics
    {
        const float Range = 160f;

        public static void Fire(Operator shooter, WeaponSpec spec, Vector3 origin, Vector3 direction)
        {
            for (int p = 0; p < spec.pellets; p++)
            {
                Vector2 s = Random.insideUnitCircle * spec.spread;
                Vector3 dir = Quaternion.LookRotation(direction) * Quaternion.Euler(s.y, s.x, 0f) * Vector3.forward;
                Trace(shooter, spec, origin, dir, p == 0);
            }
        }

        static void Trace(Operator shooter, WeaponSpec spec, Vector3 origin, Vector3 dir, bool audible)
        {
            float energy = 1f;
            Vector3 from = origin;
            Vector3 end = origin + dir * Range;
            var fx = ImpactFx.Ensure();
            for (int guard = 0; guard < 12 && energy > 0.2f; guard++)
            {
                if (!Physics.Raycast(from, dir, out var hit, Range, Layers.Shot, QueryTriggerInteraction.Ignore)) break;
                end = hit.point;
                var hb = hit.collider.GetComponent<Hitbox>();
                if (hb != null)
                {
                    if (hb.owner == shooter) { from = hit.point + dir * 0.04f; continue; }
                    fx.Impact(hit.point, -dir, Surface.Body, null);
                    hb.owner.TakeHit(new HitInfo
                    {
                        shooter = shooter, weapon = spec, zone = hb.zone, point = hit.point, direction = dir,
                        damage = spec.damage * energy, body = hb.body,
                    });
                    break;
                }

                // Chipboard panels: a hole that is already there lets the round through untouched;
                // solid board is drilled or, when it has taken enough, knocked out.
                var wall = hit.collider.GetComponent<DestructibleWall>();
                if (wall != null)
                {
                    var what = wall.Classify(hit.point);
                    if (what == SheetHit.Open) { from = hit.point + dir * wall.PassDistance(dir); continue; }
                    if (what == SheetHit.Solid)
                    {
                        bool backed = wall.BackedByFrame(hit.point);
                        // what a round does to board is not what it does to a body: a rifle bullet blows a crater out of the far side
                        float bite = spec.kind == WeaponKind.Carbine ? 1.6f : spec.kind == WeaponKind.Shotgun ? 2.6f : 1.15f;
                        bool broke = wall.Damage(hit.point, dir, spec.damage * bite * energy * (backed ? 0.6f : 1f));
                        float pass = wall.PassDistance(dir);
                        if (!broke)
                        {
                            fx.Impact(hit.point, hit.normal, Surface.Wood, null);
                            if (!backed) fx.Impact(hit.point + dir * pass, -hit.normal, Surface.Wood, null, true);
                        }
                        energy *= Surfaces.Penetration(Surface.Wood) * spec.penetration * (backed ? 0.55f : 1f);   // a stud behind the sheet is real cover
                        from = hit.point + dir * (pass + (backed ? 0.075f : 0f));
                        continue;
                    }
                }

                var prop = hit.collider.GetComponent<IShootable>();
                if (prop != null) prop.Shot(hit.point, dir, spec.damage * energy);

                Surface surface = Surfaces.Of(hit.collider, hit.point);
                if (hit.collider.enabled) fx.Impact(hit.point, hit.normal, surface, null);
                float through = Surfaces.Penetration(surface) * spec.penetration * (wall != null ? 0.6f : 1f);
                if (through <= 0f) break;
                energy *= through;

                // Find where the bullet leaves the piece it just entered.
                Vector3 beyond = hit.point + dir * 0.35f;
                if (hit.collider.enabled && hit.collider.Raycast(new Ray(beyond, -dir), out var back, 0.35f))
                {
                    fx.Impact(back.point, back.normal, surface, null, true);
                    from = back.point + dir * 0.01f;
                }
                else from = hit.point + dir * 0.12f;
            }
            if (audible) NearMiss(shooter, origin, end);
        }

        /// <summary>A round passing close snaps in the air and suppresses whoever is under it.</summary>
        static void NearMiss(Operator shooter, Vector3 a, Vector3 b)
        {
            var match = Game.Match.MatchManager.Instance;
            if (match == null) return;
            Vector3 ab = b - a;
            float len2 = ab.sqrMagnitude;
            if (len2 < 9f) return;
            foreach (var op in match.Operators)
            {
                if (op == null || !op.Alive || op == shooter) continue;
                Vector3 head = op.EyePosition;
                float t = Mathf.Clamp01(Vector3.Dot(head - a, ab) / len2);
                if (t < 0.08f) continue;
                Vector3 closest = a + ab * t;
                float d = Vector3.Distance(head, closest);
                if (d > 2.2f) continue;
                op.Suppress(Mathf.InverseLerp(2.2f, 0.2f, d), a);
                if (op.IsViewed) Sfx.Play("crack", closest, 0.9f, 0.1f, 1.2f, 12f);
            }
        }
    }
}
