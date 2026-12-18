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
        public Material wallEdge;
        public Material star;
        public Material stone; // what stands on the box: plates, tiers
        public Material ramp;  // the slopes up them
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
        public const float BallDiameter = 0.018f; // metres: a steel ball of 18 mm, whatever the cells
        const float MaxBallRadius = 0.4f;         // in cells: room to pass the walls in a small cell
        const float EdgeThickness = 0.025f;       // in cells
        const float WallEdgeThickness = 0.03f;    // in cells: the bright outline of an inner wall
        public const float GoalMarkerSize = 0.4f; // in cells
        const float GoalFrameInset = 0.1f;        // in cells, inside the walls of the goal cell
        const float GoalFrameThickness = 0.04f;   // in cells

        /// <summary>The ball's radius in cells: 18 mm across, smaller only when the thinnest cell is too small for it.</summary>
        public static float BallRadiusCells(Vector3 cellSize) =>
            Mathf.Min(MaxBallRadius, BallDiameter * 0.5f / Mathf.Min(cellSize.x, cellSize.y, cellSize.z));

        /// <summary>Centre of a cell, in cells, with the cube centred on the origin.</summary>
        public static Vector3 CellCenter(Maze maze, Vector3Int cell) =>
            (Vector3)cell - Offset(maze);

        /// <summary>The cell that contains a point given in cells from the cube centre.</summary>
        public static Vector3Int CellAt(Maze maze, Vector3 local) =>
            Vector3Int.RoundToInt(local + Offset(maze));

        /// <summary>Half the size of the maze in cells, on each axis.</summary>
        public static Vector3 HalfExtents(Maze maze) => (Vector3)maze.Dimensions * 0.5f;

        static Vector3 Offset(Maze maze) => ((Vector3)maze.Dimensions - Vector3.one) * 0.5f;

        /// <summary>
        /// Creates the visible walls, edges and goal under the parent, whose scale is one cell. Returns the goal marker.
        /// The inner walls get a bright outline, so a wall reads as a wall on see-through glasses; the
        /// goal cell gets a glowing frame around a glowing ball. The start is not marked: the ball is there.
        /// </summary>
        public static Transform BuildVisual(Maze maze, Transform parent, MazeMaterials materials)
        {
            foreach (var (cell, direction) in maze.Walls())
            {
                var outer = maze.IsOuter(cell, direction);
                var (center, size) = WallBox(maze, cell, direction);
                CreateBox("Wall", parent, center, size, outer ? materials.outerWall : materials.innerWall);
                if (outer || materials.wallEdge == null) continue;
                foreach (var (edgeCenter, edgeSize) in Outline(center, size, WallEdgeThickness))
                    CreateBox("Wall Edge", parent, edgeCenter, edgeSize, materials.wallEdge);
            }
            foreach (var (center, size) in Edges(maze.Dimensions))
                CreateBox("Edge", parent, center, size, materials.edge);

            var goal = CellCenter(maze, maze.Goal);
            var frame = Vector3.one * (1f - 2f * GoalFrameInset);
            foreach (var (center, size) in BoxEdges(goal, frame, GoalFrameThickness))
                CreateBox("Goal Frame", parent, center, size, materials.goal);
            return CreateMarker("Goal", parent, goal, materials.goal);
        }

        /// <summary>The four edges around a flat wall box (thin on one axis).</summary>
        public static IEnumerable<(Vector3, Vector3)> Outline(Vector3 center, Vector3 size, float thickness)
        {
            var thin = size.x <= size.y && size.x <= size.z ? 0 : size.y <= size.z ? 1 : 2;
            var a = (thin + 1) % 3;
            var b = (thin + 2) % 3;
            for (var side = -1; side <= 1; side += 2)
            {
                // Along axis a, at both ends of axis b; then along b at both ends of a
                var alongA = center;
                alongA[b] += side * (size[b] - thickness) * 0.5f;
                var sizeA = Vector3.one * thickness;
                sizeA[a] = size[a];
                sizeA[thin] = size[thin] + thickness;
                yield return (alongA, sizeA);

                var alongB = center;
                alongB[a] += side * (size[a] - thickness) * 0.5f;
                var sizeB = Vector3.one * thickness;
                sizeB[b] = size[b];
                sizeB[thin] = size[thin] + thickness;
                yield return (alongB, sizeB);
            }
        }

        /// <summary>The 12 edges of a box of the given size around a centre.</summary>
        public static IEnumerable<(Vector3, Vector3)> BoxEdges(Vector3 center, Vector3 size, float thickness)
        {
            var h = size * 0.5f;
            for (var axis = 0; axis < 3; axis++)
            for (var a = -1; a <= 1; a += 2)
            for (var b = -1; b <= 1; b += 2)
            {
                var offset = axis switch
                {
                    0 => new Vector3(0, a * h.y, b * h.z),
                    1 => new Vector3(a * h.x, 0, b * h.z),
                    _ => new Vector3(a * h.x, b * h.y, 0),
                };
                var extent = Vector3.one * thickness;
                extent[axis] = size[axis] + thickness;
                yield return (center + offset, extent);
            }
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
        static IEnumerable<(Vector3, Vector3)> Edges(Vector3Int dimensions) =>
            BoxEdges(Vector3.zero, (Vector3)dimensions + Vector3.one * WallThickness, EdgeThickness);

        /// <summary>
        /// The local scale that keeps a child round under a parent scaled by cellSize: cells of a box
        /// are not cubes, so a sphere scaled alike on every axis would come out as an ellipsoid.
        /// </summary>
        public static Vector3 RoundIn(Vector3 cellSize)
        {
            var k = Mathf.Min(cellSize.x, cellSize.y, cellSize.z);
            return new Vector3(k / cellSize.x, k / cellSize.y, k / cellSize.z);
        }

        static Transform CreateMarker(string name, Transform parent, Vector3 center, Material material)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            go.name = name;
            // Removed at once: the grab interactable must only see the cube's own collider
            Object.DestroyImmediate(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = center;
            go.transform.localScale = Vector3.one * GoalMarkerSize;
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
