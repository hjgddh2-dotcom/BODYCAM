using System.Collections.Generic;
using Game.Combat;
using UnityEngine;
using UnityEngine.Rendering;

namespace Game.World
{
    /// <summary>What a module of the arena kit is made of, worked out once from its mesh when the scene is built.</summary>
    public sealed class SheetProfile : ScriptableObject
    {
        public Mesh frameMesh;          // the module without its chipboard: what is left when the sheet is gone
        public Material sheetMaterial;
        public Rect[] pieces;           // the chipboard, as rectangles in the module's own x-y plane
        public Rect[] supports;         // where the timber frame backs the sheet (where it is nailed on)
        public float front, back;       // local z of the two faces of the sheet
        public float toughness = 1f;    // boards take more than chipboard
        public Vector3 uvU, uvV;        // texture coordinates as a function of local x, y
    }
}
