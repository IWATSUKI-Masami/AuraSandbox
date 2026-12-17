using System;
using System.Collections.Generic;
using UnityEngine;

namespace TekkyuAR
{
    /// <summary>
    /// A perfect 3D maze in a box of Dimensions.x × y × z cells: every cell is reachable from every
    /// other by exactly one path. Passages are open faces between neighbouring cells; every other
    /// face is a wall. The start is a corner cell and the goal is the cell farthest from it.
    /// </summary>
    public sealed class Maze
    {
        public const int MinSize = 2;   // cubes
        public const int MaxSize = 6;   // cubes
        public const int MaxCellsPerAxis = 8;

        static readonly Vector3Int[] Directions =
        {
            Vector3Int.right, Vector3Int.left, Vector3Int.up, Vector3Int.down, new Vector3Int(0, 0, 1), new Vector3Int(0, 0, -1),
        };

        readonly HashSet<(Vector3Int, Vector3Int)> passages;

        public Vector3Int Dimensions { get; }
        public int CellCount => Dimensions.x * Dimensions.y * Dimensions.z;
        public Vector3Int Start { get; }
        public Vector3Int Goal { get; }
        /// <summary>Number of cells on the path from the start to the goal, both included.</summary>
        public int PathLength { get; }
        public int PassageCount => passages.Count;

        Maze(Vector3Int dimensions, HashSet<(Vector3Int, Vector3Int)> passages, Vector3Int start)
        {
            Dimensions = dimensions;
            this.passages = passages;
            Start = start;
            (Goal, PathLength) = Farthest(start);
        }

        /// <summary>A cube of size × size × size cells.</summary>
        public static Maze Generate(int size, int seed)
        {
            if (size < MinSize || size > MaxSize)
                throw new ArgumentOutOfRangeException(nameof(size), size, $"The maze size must be {MinSize}..{MaxSize}.");
            return Generate(Vector3Int.one * size, seed);
        }

        /// <summary>Carves a maze with a randomized depth-first search. The same seed gives the same maze.</summary>
        public static Maze Generate(Vector3Int dimensions, int seed)
        {
            if (!ValidDimensions(dimensions))
                throw new ArgumentOutOfRangeException(nameof(dimensions), dimensions,
                    $"Each axis must have 1..{MaxCellsPerAxis} cells, and the maze at least 2 cells.");
            var size = dimensions;

            var random = new System.Random(seed);
            var visited = new HashSet<Vector3Int>();
            var passages = new HashSet<(Vector3Int, Vector3Int)>();
            var stack = new Stack<Vector3Int>();
            var start = Vector3Int.zero;
            visited.Add(start);
            stack.Push(start);
            var candidates = new List<Vector3Int>(Directions.Length);

            while (stack.Count > 0)
            {
                var cell = stack.Peek();
                candidates.Clear();
                foreach (var d in Directions)
                {
                    var next = cell + d;
                    if (InBounds(next, size) && !visited.Contains(next)) candidates.Add(next);
                }
                if (candidates.Count == 0) { stack.Pop(); continue; }

                var chosen = candidates[random.Next(candidates.Count)];
                passages.Add(Key(cell, chosen));
                visited.Add(chosen);
                stack.Push(chosen);
            }
            return new Maze(dimensions, passages, start);
        }

        public static bool ValidDimensions(Vector3Int d) =>
            d.x >= 1 && d.y >= 1 && d.z >= 1
            && d.x <= MaxCellsPerAxis && d.y <= MaxCellsPerAxis && d.z <= MaxCellsPerAxis
            && d.x * d.y * d.z >= 2;

        public bool Contains(Vector3Int cell) => InBounds(cell, Dimensions);

        /// <summary>True when the face between two neighbouring cells is open.</summary>
        public bool IsOpen(Vector3Int a, Vector3Int b) => passages.Contains(Key(a, b));

        /// <summary>Every closed face, inside and on the outside of the cube, as (cell, direction to the other side).</summary>
        public IEnumerable<(Vector3Int cell, Vector3Int direction)> Walls()
        {
            for (var x = 0; x < Dimensions.x; x++)
            for (var y = 0; y < Dimensions.y; y++)
            for (var z = 0; z < Dimensions.z; z++)
            {
                var cell = new Vector3Int(x, y, z);
                foreach (var d in Directions)
                {
                    var other = cell + d;
                    var isOuter = !Contains(other);
                    // Inner faces are shared: report each once, from the cell on the negative side
                    if (!isOuter && (d.x < 0 || d.y < 0 || d.z < 0)) continue;
                    if (isOuter || !IsOpen(cell, other)) yield return (cell, d);
                }
            }
        }

        public bool IsOuter(Vector3Int cell, Vector3Int direction) => !Contains(cell + direction);

        (Vector3Int, int) Farthest(Vector3Int from)
        {
            var distance = new Dictionary<Vector3Int, int> { [from] = 1 };
            var queue = new Queue<Vector3Int>();
            queue.Enqueue(from);
            var farthest = from;
            while (queue.Count > 0)
            {
                var cell = queue.Dequeue();
                if (distance[cell] > distance[farthest]) farthest = cell;
                foreach (var d in Directions)
                {
                    var next = cell + d;
                    if (!Contains(next) || distance.ContainsKey(next) || !IsOpen(cell, next)) continue;
                    distance[next] = distance[cell] + 1;
                    queue.Enqueue(next);
                }
            }
            return (farthest, distance[farthest]);
        }

        /// <summary>Number of cells reachable from the start (all of them in a valid maze).</summary>
        public int ReachableCellCount()
        {
            var seen = new HashSet<Vector3Int> { Start };
            var queue = new Queue<Vector3Int>();
            queue.Enqueue(Start);
            while (queue.Count > 0)
            {
                var cell = queue.Dequeue();
                foreach (var d in Directions)
                {
                    var next = cell + d;
                    if (Contains(next) && IsOpen(cell, next) && seen.Add(next)) queue.Enqueue(next);
                }
            }
            return seen.Count;
        }

        static bool InBounds(Vector3Int c, Vector3Int size) =>
            c.x >= 0 && c.y >= 0 && c.z >= 0 && c.x < size.x && c.y < size.y && c.z < size.z;

        static (Vector3Int, Vector3Int) Key(Vector3Int a, Vector3Int b) =>
            Compare(a, b) <= 0 ? (a, b) : (b, a);

        static int Compare(Vector3Int a, Vector3Int b)
        {
            if (a.x != b.x) return a.x.CompareTo(b.x);
            if (a.y != b.y) return a.y.CompareTo(b.y);
            return a.z.CompareTo(b.z);
        }
    }
}
