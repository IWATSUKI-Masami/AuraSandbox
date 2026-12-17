using System.Collections.Generic;
using UnityEngine;

namespace TekkyuAR
{
    /// <summary>Materials of the cube, made as assets by the scene builder so their shader variants are in the build.</summary>
    [System.Serializable]
    public sealed class MazeMaterials
    {
        public Material innerWall;
        public Material outerWall;
        public Material edge;
        public Material ball;
        public Material start;
        public Material goal;
    }

    /// <summary>
    /// Builds the geometry of a maze twice: a visible copy under the grabbable cube (meshes only)
    /// and an invisible physics copy that never moves (colliders only, one unit per cell).
    /// The ball rolls in the physics copy under gravity turned into the cube's frame, and its
    /// position is shown in the visible copy. Walls that never move cannot pass through the
    /// ball, however fast the hand turns the cube.
    /// </summary>
    public static class MazeCube
    {
        public const float WallThickness = 0.08f; // in cells
        public const float BallRadius = 0.28f;    // in cells
        const float EdgeThickness = 0.025f;       // in cells
        const float MarkerRadius = 0.3f;          // in cells

        /// <summary>Centre of a cell, in cells, with the cube centred on the origin.</summary>
        public static Vector3 CellCenter(Maze maze, Vector3Int cell) =>
            (Vector3)cell - Offset(maze);

        /// <summary>The cell that contains a point given in cells from the cube centre.</summary>
        public static Vector3Int CellAt(Maze maze, Vector3 local) =>
            Vector3Int.RoundToInt(local + Offset(maze));

        /// <summary>Half the size of the maze in cells, on each axis.</summary>
        public static Vector3 HalfExtents(Maze maze) => (Vector3)maze.Dimensions * 0.5f;

        static Vector3 Offset(Maze maze) => ((Vector3)maze.Dimensions - Vector3.one) * 0.5f;

        /// <summary>Creates the visible walls, edges and markers under the parent, whose scale is one cell. Returns the goal marker.</summary>
        public static Transform BuildVisual(Maze maze, Transform parent, MazeMaterials materials)
        {
            foreach (var (cell, direction) in maze.Walls())
            {
                var material = maze.IsOuter(cell, direction) ? materials.outerWall : materials.innerWall;
                var (center, size) = WallBox(maze, cell, direction);
                CreateBox("Wall", parent, center, size, material);
            }
            foreach (var (center, size) in Edges(maze.Dimensions))
                CreateBox("Edge", parent, center, size, materials.edge);

            CreateMarker("Start", parent, CellCenter(maze, maze.Start), materials.start);
            return CreateMarker("Goal", parent, CellCenter(maze, maze.Goal), materials.goal);
        }

        /// <summary>Creates the wall colliders under the parent, whose scale is one cell.</summary>
        public static void BuildPhysics(Maze maze, Transform parent, PhysicsMaterial surface, int layer)
        {
            foreach (var (cell, direction) in maze.Walls())
            {
                var (center, size) = WallBox(maze, cell, direction);
                var go = new GameObject("Wall Collider") { layer = layer };
                go.transform.SetParent(parent, false);
                go.transform.localPosition = center;
                var box = go.AddComponent<BoxCollider>();
                box.size = size;
                box.sharedMaterial = surface;
            }
        }

        static (Vector3 center, Vector3 size) WallBox(Maze maze, Vector3Int cell, Vector3Int direction)
        {
            var center = CellCenter(maze, cell) + (Vector3)direction * 0.5f;
            // Slightly larger than the face so the walls close the corners where they meet
            var span = 1f + WallThickness;
            var size = new Vector3(
                direction.x != 0 ? WallThickness : span,
                direction.y != 0 ? WallThickness : span,
                direction.z != 0 ? WallThickness : span);
            return (center, size);
        }

        /// <summary>The 12 edges of the box, drawn brighter so its shape reads on see-through glasses.</summary>
        static IEnumerable<(Vector3, Vector3)> Edges(Vector3Int dimensions)
        {
            var h = (Vector3)dimensions * 0.5f + Vector3.one * (WallThickness * 0.5f);
            for (var axis = 0; axis < 3; axis++)
            for (var a = -1; a <= 1; a += 2)
            for (var b = -1; b <= 1; b += 2)
            {
                var center = axis switch
                {
                    0 => new Vector3(0, a * h.y, b * h.z),
                    1 => new Vector3(a * h.x, 0, b * h.z),
                    _ => new Vector3(a * h.x, b * h.y, 0),
                };
                var extent = Vector3.one * EdgeThickness;
                extent[axis] = dimensions[axis] + WallThickness + EdgeThickness;
                yield return (center, extent);
            }
        }

        static Transform CreateMarker(string name, Transform parent, Vector3 center, Material material)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            go.name = name;
            // Removed at once: the grab interactable must only see the cube's own collider
            Object.DestroyImmediate(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = center;
            go.transform.localScale = Vector3.one * (MarkerRadius * 2f);
            go.GetComponent<MeshRenderer>().sharedMaterial = material;
            return go.transform;
        }

        static void CreateBox(string name, Transform parent, Vector3 center, Vector3 size, Material material)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            Object.DestroyImmediate(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = center;
            go.transform.localScale = size;
            var renderer = go.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
        }
    }
}
