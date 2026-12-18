using System.Collections.Generic;
using UnityEngine;

namespace TekkyuAR
{
    /// <summary>
    /// The stages, easiest first. The first is the maze inside the box; the others stand on the box,
    /// which is their base: the box is held the same way in every stage. Dioramas are in centimetres,
    /// with the box centred on the origin and +y up out of its top.
    /// </summary>
    public static class Stages
    {
        public const int Count = 3;
        public const float UnitMetres = 0.01f; // a diorama unit: one centimetre

        static readonly string[] Names = { "Maze in the box", "Maze on the lid", "Pyramid" };

        public static string Name(int stage) => Names[Mathf.Clamp(stage, 0, Count - 1)];

        public static bool IsDiorama(int stage) => stage > 0;

        // On the lid
        const float LidCellTarget = 4.5f;  // cm
        const float LidWallHeight = 1.6f;
        const float LidWallThickness = 0.5f;
        const float FallMargin = 1.5f;     // cm out of the footprint
        const float FallDepth = 2.5f;      // cm under the floor
        const float Ceiling = 40f;         // cm above the floor: a ball thrown up and away has gone
        // The edges slope up outwards, about 20 degrees: a slow ball rolls back, but tilt the box
        // more than that towards the edge, or roll at it fast, and it goes over
        const float LipRise = 0.45f;       // cm
        const float LipRun = 1.2f;         // cm inwards from the edge
        const float GoalFrame = 3f;        // cm: the green box round the goal

        // The pyramid
        const float PlateThickness = 0.6f;
        static readonly Vector2 PlateSize = new Vector2(26f, 22f);
        const float TierHeight = 2.2f;
        const float RampWidth = 2.6f;
        // The top tier stands lower over the second than the others do, so the last ramp is gentle.
        // It runs along the back of the top tier, against it, and ends level with its top; a flat
        // landing goes on from there along the tier's back, the way in, and a little past its corner
        const float TopStep = 1.2f;
        const float LandingLength = 5f;

        /// <summary>The maze in the box, in cells; the ball rests on a cell's floor.</summary>
        public static StageLayout InTheBox(Maze maze, float ballRadius, Transform goalMarker)
        {
            var layout = new StageLayout
            {
                Name = Names[0],
                BallRadius = ballRadius,
                Goal = MazeCube.CellCenter(maze, maze.Goal),
                GoalHalfExtents = Vector3.one * 0.5f,
                LeaveDistance = 0.5f,
                Space = new Bounds(Vector3.zero, (Vector3)maze.Dimensions + Vector3.one),
                GoalMarker = goalMarker,
                GoalMarkerSize = MazeCube.GoalMarkerSize,
            };
            layout.Start = MazeCube.CellCenter(maze, maze.Start) - Vector3.up * (ballRadius + 0.05f);
            return layout;
        }

        /// <summary>The cells of a lid maze: about 4.5 cm, a whole number along each side.</summary>
        public static Vector3Int LidDimensions(Vector3 boxCm) => new Vector3Int(
            Mathf.Clamp(Mathf.RoundToInt(boxCm.x / LidCellTarget), 2, Maze.MaxCellsPerAxis), 1,
            Mathf.Clamp(Mathf.RoundToInt(boxCm.z / LidCellTarget), 1, Maze.MaxCellsPerAxis));

        /// <summary>
        /// A low maze on the lid with a low rim round it: a slow ball stops at the edge, a fast one may
        /// jump it. A checkpoint marks the middle of the way.
        /// </summary>
        public static StageLayout OnTheLid(Diorama d, Vector3 boxCm, int seed, MazeMaterials m)
        {
            var top = boxCm.y * 0.5f;
            var dimensions = LidDimensions(boxCm);
            var maze = Maze.Generate(dimensions, seed);
            var cell = new Vector3(boxCm.x / dimensions.x, 1f, boxCm.z / dimensions.z);
            Vector3 Floor(Vector3Int c) => new Vector3(
                (c.x - (dimensions.x - 1) * 0.5f) * cell.x, top, (c.z - (dimensions.z - 1) * 0.5f) * cell.z);

            d.Block("Box", Vector3.zero, boxCm, m.outerWall, m.edge, 0.2f);
            d.Rim("Rim", top, new Vector2(boxCm.x, boxCm.z), LipRise, LipRun, m.innerWall, m.wallEdge);
            foreach (var (c, direction) in maze.Walls())
            {
                if (maze.IsOuter(c, direction) || direction.y != 0) continue;
                var center = Floor(c) + Vector3.Scale(direction, cell) * 0.5f + Vector3.up * (LidWallHeight * 0.5f);
                var size = direction.x != 0
                    ? new Vector3(LidWallThickness, LidWallHeight, cell.z + LidWallThickness)
                    : new Vector3(cell.x + LidWallThickness, LidWallHeight, LidWallThickness);
                d.Block("Wall", center, size, m.innerWall, m.wallEdge, 0.12f);
            }

            var layout = Diorama(Names[1], boxCm, new Vector2(boxCm.x, boxCm.z), top, LidWallHeight);
            layout.Start = Floor(maze.Start);
            var path = Path(maze);
            if (path.Count >= 5) AddCheckpoint(d, layout, Floor(path[path.Count / 2]), m);
            SetGoal(d, layout, Floor(maze.Goal), m);
            return layout;
        }

        /// <summary>
        /// A stepped pyramid on a plate laid on the box. Ramps climb it, turning at each tier: along
        /// the front of the plate, up the left of the first tier, along the back of the second. The
        /// ramps have kerbs, and the plate and every tier a rim, open only where a ramp comes up.
        /// </summary>
        public static StageLayout Pyramid(Diorama d, Vector3 boxCm, MazeMaterials m)
        {
            var top = boxCm.y * 0.5f;
            var floor = top + PlateThickness;
            var h = TierHeight;
            d.Block("Box", Vector3.zero, boxCm, m.outerWall, m.edge, 0.2f);
            d.Block("Plate", new Vector3(0f, top + PlateThickness * 0.5f, 0f),
                new Vector3(PlateSize.x, PlateThickness, PlateSize.y), m.stone, m.edge);
            d.Rim("Plate Rim", floor, PlateSize, LipRise, LipRun, m.stone, m.edge);
            var tiers = new[] { new Vector2(10f, 8f), new Vector2(7f, 5f), new Vector2(4f, 2f) }; // half sizes
            // Where each ramp comes up onto the tier above it
            var ways = new[] { (Side.Front, -8.5f, -3.5f), (Side.Left, 1.2f, 5f), (Side.Back, 0f, 4f) };
            var heights = new[] { h, 2 * h, 2 * h + TopStep };
            var summit = floor + heights[2];
            for (var k = 0; k < tiers.Length; k++)
            {
                var height = heights[k];
                d.Block($"Tier {k + 1}", new Vector3(0f, floor + height * 0.5f, 0f),
                    new Vector3(tiers[k].x * 2f, height, tiers[k].y * 2f), m.stone, m.edge);
                d.Rim($"Tier {k + 1} Rim", floor + height, tiers[k] * 2f, LipRise, LipRun, m.stone, m.edge, ways[k]);
            }
            // The kerb on the tier's side would block the way off the top of the ramp: only the outer one
            d.Ramp("Ramp 1", new Vector3(8f, floor, -9.5f), new Vector3(-6f, floor + h, -9.5f), RampWidth, m.ramp,
                lipRise: LipRise, lipRun: LipRun, outerOnly: true);
            d.Ramp("Ramp 2", new Vector3(-8.5f, floor + h, -7f), new Vector3(-8.5f, floor + 2 * h, 4f), RampWidth, m.ramp,
                lipRise: LipRise, lipRun: LipRun, outerOnly: true);
            // Its inner side against the back of the top tier, so it meets the tier with no gap
            var backLane = tiers[2].y + RampWidth * 0.5f;
            d.Ramp("Ramp 3", new Vector3(-6.2f, floor + 2 * h, backLane), new Vector3(0f, summit, backLane), RampWidth, m.ramp,
                lipRise: LipRise, lipRun: LipRun, outerOnly: true);
            Landing(d, new Vector3(0f, summit, backLane), m);

            var layout = Diorama(Names[2], boxCm, PlateSize, floor, heights[2] + 4f);
            layout.Start = new Vector3(10.8f, floor, -9.5f);
            AddCheckpoint(d, layout, new Vector3(-6f, floor + h, -6.5f), m);
            AddCheckpoint(d, layout, new Vector3(-6.5f, floor + 2 * h, backLane), m);
            SetGoal(d, layout, new Vector3(0f, summit, 0f), m);
            return layout;
        }

        /// <summary>
        /// A level stretch on from the top of the last ramp (going +x) with lips at its far end and
        /// outer side: a ball that comes up fast stops there instead of falling off the end.
        /// </summary>
        static void Landing(Diorama d, Vector3 rampTop, MazeMaterials m)
        {
            const float Thickness = 0.5f;
            var half = RampWidth * 0.5f;
            var end = rampTop.x + LandingLength;
            d.Block("Landing", rampTop + new Vector3(LandingLength * 0.5f, -Thickness * 0.5f, 0f),
                new Vector3(LandingLength, Thickness, RampWidth), m.ramp);
            var y = rampTop.y;
            d.Lip("Landing End", new Vector3(end - LipRun, y, rampTop.z - half), new Vector3(end - LipRun, y, rampTop.z + half),
                Vector3.right, Vector3.up, LipRise, LipRun, m.ramp, m.edge);
            d.Lip("Landing Side", new Vector3(rampTop.x, y, rampTop.z + half - LipRun), new Vector3(end, y, rampTop.z + half - LipRun),
                Vector3.forward, Vector3.up, LipRise, LipRun, m.ramp, m.edge);
        }

        static StageLayout Diorama(string name, Vector3 boxCm, Vector2 footprint, float floor, float height)
        {
            var min = new Vector3(-footprint.x * 0.5f - FallMargin, floor - FallDepth, -footprint.y * 0.5f - FallMargin);
            var max = new Vector3(footprint.x * 0.5f + FallMargin, floor + Ceiling, footprint.y * 0.5f + FallMargin);
            var space = new Bounds();
            space.SetMinMax(min, max);
            return new StageLayout
            {
                Name = name,
                BallRadius = MazeCube.BallDiameter * 0.5f / UnitMetres,
                Space = space,
                HeightAboveBox = (floor - boxCm.y * 0.5f + height) * UnitMetres,
            };
        }

        static void AddCheckpoint(Diorama d, StageLayout layout, Vector3 floorPoint, MazeMaterials m)
        {
            layout.Checkpoints.Add(floorPoint);
            layout.CheckpointMarkers.Add(d.Disc("Checkpoint", floorPoint, 2.2f, m.wallEdge));
        }

        static void SetGoal(Diorama d, StageLayout layout, Vector3 floorPoint, MazeMaterials m)
        {
            // In the green box is in: more than half the ball inside it, not its centre at the middle
            var frame = Vector3.one * GoalFrame;
            layout.Goal = floorPoint + Vector3.up * (GoalFrame * 0.5f);
            layout.GoalHalfExtents = frame * 0.5f + Vector3.one * (layout.BallRadius * 0.5f);
            layout.GoalMarker = d.Sphere("Goal", floorPoint + Vector3.up * 1.4f, layout.GoalMarkerSize, m.goal);
            d.Frame("Goal Frame", layout.Goal, frame, 0.12f, m.goal);
        }

        /// <summary>The cells from the start to the goal, both included.</summary>
        public static List<Vector3Int> Path(Maze maze)
        {
            var from = new Dictionary<Vector3Int, Vector3Int> { [maze.Start] = maze.Start };
            var queue = new Queue<Vector3Int>();
            queue.Enqueue(maze.Start);
            var steps = new[] { Vector3Int.right, Vector3Int.left, Vector3Int.up, Vector3Int.down, Vector3Int.forward, Vector3Int.back };
            while (queue.Count > 0)
            {
                var c = queue.Dequeue();
                if (c == maze.Goal) break;
                foreach (var s in steps)
                {
                    var n = c + s;
                    if (!maze.Contains(n) || from.ContainsKey(n) || !maze.IsOpen(c, n)) continue;
                    from[n] = c;
                    queue.Enqueue(n);
                }
            }
            var path = new List<Vector3Int>();
            if (!from.ContainsKey(maze.Goal)) return path;
            for (var c = maze.Goal; c != maze.Start; c = from[c]) path.Add(c);
            path.Add(maze.Start);
            path.Reverse();
            return path;
        }
    }
}
