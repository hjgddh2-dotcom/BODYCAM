using System.Collections;
using System.Collections.Generic;
using Game.Combat;
using UnityEngine;
using UnityEngine.Rendering;

namespace Game.World
{
    /// <summary>Something in the arena that reacts to being shot.</summary>
    public interface IShootable
    {
        void Shot(Vector3 point, Vector3 direction, float damage);
    }

    /// <summary>One switch for putting the whole arena back.</summary>
    public static class Arena
    {
        public static void Restore()
        {
            DestructibleWall.RestoreAll();
            PhysicalProp.RestoreAll();
            BreakableProp.RestoreAll();
            ShootableLamp.RestoreAll();
            SwingDoor.RestoreAll();
            if (ImpactFx.Instance != null) ImpactFx.Instance.ClearAll();
        }
    }
}
