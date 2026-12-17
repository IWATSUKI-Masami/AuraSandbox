using System;
using NUnit.Framework;
using UnityEngine;

namespace TekkyuAR.Tests
{
    public sealed class MazeTests
    {
        static readonly int[] Sizes = { 2, 3, 4, 5 };
        static readonly int[] Seeds = { 0, 1, 42, 12345 };

        [Test]
        public void Generate_ReachesEveryCell([ValueSource(nameof(Sizes))] int size, [ValueSource(nameof(Seeds))] int seed)
        {
            var maze = Maze.Generate(size, seed);

            Assert.AreEqual(size * size * size, maze.ReachableCellCount());
        }

        [Test]
        public void Generate_HasExactlyOnePathBetweenCells([ValueSource(nameof(Sizes))] int size)
        {
            var maze = Maze.Generate(size, 7);

            // A spanning tree of N cells has N - 1 edges: no loops, nothing cut off
            Assert.AreEqual(size * size * size - 1, maze.PassageCount);
        }

        [Test]
        public void Walls_AreEveryFaceThatIsNotAPassage([ValueSource(nameof(Sizes))] int size)
        {
            var maze = Maze.Generate(size, 3);
            var allFaces = 3 * size * size * (size + 1);

            var walls = 0;
            foreach (var (cell, direction) in maze.Walls())
            {
                walls++;
                Assert.IsFalse(maze.Contains(cell + direction) && maze.IsOpen(cell, cell + direction));
            }

            Assert.AreEqual(allFaces - maze.PassageCount, walls);
        }

        [Test]
        public void Generate_SameSeed_GivesSameMaze()
        {
            var a = Maze.Generate(4, 99);
            var b = Maze.Generate(4, 99);

            Assert.AreEqual(a.Goal, b.Goal);
            CollectionAssert.AreEqual(a.Walls(), b.Walls());
        }

        [Test]
        public void Goal_IsAwayFromTheStart([ValueSource(nameof(Sizes))] int size)
        {
            var maze = Maze.Generate(size, 5);

            Assert.AreEqual(Vector3Int.zero, maze.Start);
            Assert.AreNotEqual(maze.Start, maze.Goal);
            Assert.IsTrue(maze.Contains(maze.Goal));
            // The farthest cell is at least as far as the opposite corner's Manhattan distance
            Assert.GreaterOrEqual(maze.PathLength, 3 * (size - 1) + 1);
        }

        [Test]
        public void Generate_RejectsSizesOutOfRange()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => Maze.Generate(1, 0));
            Assert.Throws<ArgumentOutOfRangeException>(() => Maze.Generate(Maze.MaxSize + 1, 0));
        }

        [Test]
        public void CellCenter_CentresTheCubeOnTheOrigin()
        {
            var maze = Maze.Generate(3, 0);

            Assert.AreEqual(new Vector3(-1f, -1f, -1f), MazeCube.CellCenter(maze, Vector3Int.zero));
            Assert.AreEqual(new Vector3(1f, 1f, 1f), MazeCube.CellCenter(maze, new Vector3Int(2, 2, 2)));
        }

        [Test]
        public void CellAt_FindsTheCellAroundAPoint()
        {
            var maze = Maze.Generate(4, 0);

            Assert.AreEqual(maze.Goal, MazeCube.CellAt(maze, MazeCube.CellCenter(maze, maze.Goal)));
            Assert.AreEqual(new Vector3Int(0, 0, 0), MazeCube.CellAt(maze, new Vector3(-1.9f, -1.6f, -1.1f)));
            Assert.AreEqual(new Vector3Int(3, 1, 2), MazeCube.CellAt(maze, new Vector3(1.4f, -0.6f, 0.6f)));
        }

        [TestCase(4, 2, 3)]
        [TestCase(6, 1, 3)]
        [TestCase(1, 1, 2)]
        public void Generate_Box_ReachesEveryCellWithOnePath(int x, int y, int z)
        {
            var maze = Maze.Generate(new Vector3Int(x, y, z), 11);

            Assert.AreEqual(x * y * z, maze.ReachableCellCount());
            Assert.AreEqual(x * y * z - 1, maze.PassageCount);
            foreach (var (cell, _) in maze.Walls()) Assert.IsTrue(maze.Contains(cell));
        }

        [Test]
        public void Generate_Box_RejectsBadDimensions()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => Maze.Generate(new Vector3Int(1, 1, 1), 0));
            Assert.Throws<ArgumentOutOfRangeException>(() => Maze.Generate(new Vector3Int(0, 3, 3), 0));
            Assert.Throws<ArgumentOutOfRangeException>(() => Maze.Generate(new Vector3Int(Maze.MaxCellsPerAxis + 1, 2, 2), 0));
        }

        [Test]
        public void CellCenter_CentresABoxOnTheOrigin()
        {
            var maze = Maze.Generate(new Vector3Int(4, 2, 3), 0);

            Assert.AreEqual(new Vector3(-1.5f, -0.5f, -1f), MazeCube.CellCenter(maze, Vector3Int.zero));
            Assert.AreEqual(new Vector3Int(3, 1, 2), MazeCube.CellAt(maze, new Vector3(1.5f, 0.5f, 1f)));
        }

        [TestCase(0.20f, 0.12f, 0.08f, 5, 3, 2)]
        [TestCase(0.30f, 0.30f, 0.30f, 8, 8, 8)]
        [TestCase(0.05f, 0.04f, 0.03f, 2, 1, 1)]
        public void BoxDimensions_GivesWholeCellsNearTheTarget(float x, float y, float z, int dx, int dy, int dz)
        {
            Assert.AreEqual(new Vector3Int(dx, dy, dz), TekkyuGame.BoxDimensions(new Vector3(x, y, z), 0.04f));
        }

        [Test]
        public void BoxDimensions_BusinessCardBox_IsATwoLayerMaze()
        {
            Assert.AreEqual(new Vector3Int(5, 3, 2), TekkyuGame.BoxDimensions(new Vector3(0.095f, 0.06f, 0.028f), 0.018f));
        }

        [TestCase(0f, "00:00.00")]
        [TestCase(9.5f, "00:09.50")]
        [TestCase(103.87f, "01:43.87")]
        [TestCase(-1f, "00:00.00")]
        public void FormatTime_ShowsMinutesSecondsAndHundredths(float seconds, string expected)
        {
            Assert.AreEqual(expected, TekkyuHud.FormatTime(seconds));
        }
    }
}
