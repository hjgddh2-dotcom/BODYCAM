using UnityEngine;

namespace Game
{
    public static class Layers
    {
        public const int Default = 0, Character = 8, Hitbox = 9, Debris = 10;
        /// <summary>What a bullet can hit: the world and body parts (never the movement capsule).</summary>
        public static readonly int Shot = (1 << Default) | (1 << Hitbox);
        public static readonly int World = 1 << Default;
    }

    public enum Surface { Concrete, Wood, Metal, Rubber, Plastic, Body }

    public static class Surfaces
    {
        /// <summary>Surface type from the object that was hit (the arena kit uses one prefab per kind of piece).</summary>
        public static Surface Of(Collider c, Vector3 point)
        {
            string n = c.name;
            if (n == "Walls") return point.y < 2.6f ? Surface.Concrete : Surface.Metal;
            if (n.StartsWith("Container") || n == "Rack" || n == "WallUtilities") return Surface.Metal;
            if (n == "IBC") return Surface.Plastic;
            // the town: boards, and what is laid in stone, clay or packed sand
            if (n.StartsWith("Crate") || n == "GateLeaf" || n == "TownDoor" || n == "DoorDecor" || n == "Shutters" || n == "PlankFence" || n == "ShedWall"
                || n == "Cask" || n == "Stall" || n == "Cart" || n == "Shed") return Surface.Wood;
            if (n == "CableSpool" || n == "TargetStand" || n == "Bench" || n == "Table" || n == "Barricade" || n == "SheetStack" || n == "LeaningSheets") return Surface.Wood;
            if (n.StartsWith("Wall") || n == "Deck" || n == "Stairs" || n == "Pallet" || n == "Crate" || n == "Post" || n == "DoorLeaf") return Surface.Wood;
            if (n == "Tyre") return Surface.Rubber;
            if (n == "Drum") return Surface.Plastic;
            if (n == "Floor") return Surface.Concrete;
            if (n == "Walls") return point.y < 2.6f ? Surface.Concrete : Surface.Metal;
            if (n == "Roof" || n == "Structure") return Surface.Metal;
            return Surface.Concrete;
        }

        /// <summary>Fraction of the bullet's energy that survives the material; 0 stops it.</summary>
        public static float Penetration(Surface s)
        {
            switch (s)
            {
                case Surface.Wood: return 0.7f;      // 18 mm chipboard is concealment, not cover
                case Surface.Plastic: return 0.6f;
                case Surface.Rubber: return 0.25f;
                default: return 0f;
            }
        }
    }
}
