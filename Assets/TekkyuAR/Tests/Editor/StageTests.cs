using NUnit.Framework;
using TekkyuAR.Box;
using UnityEngine;

namespace TekkyuAR.Tests
{
    /// <summary>Goals, falls and checkpoints; the lid maze; the ramps; the stage messages.</summary>
    public sealed class StageTests
    {
        static StageLayout Layout()
        {
            var layout = new StageLayout
            {
                Start = new Vector3(10f, 3f, -9f),
                Goal = new Vector3(0f, 12f, 0f),
                GoalHalfExtents = Vector3.one * 1.5f,
                BallRadius = 0.9f,
            };
            layout.Space.SetMinMax(new Vector3(-14f, 1f, -12f), new Vector3(14f, 43f, 12f));
            layout.Checkpoints.Add(new Vector3(-6f, 5f, -6f));
            layout.Checkpoints.Add(new Vector3(-6f, 8f, 4f));
            return layout;
        }

        [Test]
        public void Ball_OffThePlate_HasFallen_OnItHasNot()
        {
            var layout = Layout();
            Assert.IsFalse(layout.HasFallen(layout.RestingCentre(layout.Start)));
            Assert.IsTrue(layout.HasFallen(new Vector3(16f, 2f, 0f)), "beside the box");
            Assert.IsTrue(layout.HasFallen(new Vector3(0f, 50f, 0f)), "thrown up and away");
        }

        [Test]
        public void Ball_DownOffTheTierOfItsCheckpoint_HasFallen()
        {
            var layout = Layout();
            var tierBelow = new Vector3(0f, 5f + 0.95f, 0f); // on the tier of checkpoint 1, under checkpoint 2's
            Assert.IsFalse(layout.HasFallen(tierBelow, 0), "checkpoint 1 is on that tier");
            Assert.IsTrue(layout.HasFallen(tierBelow, 1), "checkpoint 2 is a tier higher");
            Assert.IsFalse(layout.HasFallen(layout.RestingCentre(layout.Checkpoints[1]), 1), "resting on it");
        }

        [Test]
        public void Checkpoints_AreReachedInOrder_AndNeverLost()
        {
            var layout = Layout();
            var near1 = layout.RestingCentre(layout.Checkpoints[0]) + Vector3.right;
            var near2 = layout.RestingCentre(layout.Checkpoints[1]);
            Assert.AreEqual(-1, layout.CheckpointReached(Vector3.zero, -1));
            Assert.AreEqual(0, layout.CheckpointReached(near1, -1));
            Assert.AreEqual(1, layout.CheckpointReached(near2, 0));
            Assert.AreEqual(1, layout.CheckpointReached(near1, 1), "going back does not lose the later one");
        }

        [Test]
        public void Respawn_IsOnTheLastCheckpoint_OrTheStart()
        {
            var layout = Layout();
            Assert.AreEqual(layout.RestingCentre(layout.Start), layout.RespawnCentre(-1));
            Assert.AreEqual(new Vector3(-6f, 8f + 0.95f, 4f), layout.RespawnCentre(1));
        }

        [Test]
        public void Goal_IsTheSpaceAroundIt()
        {
            var layout = Layout();
            Assert.IsTrue(layout.IsAtGoal(new Vector3(1f, 11f, -1f)));
            Assert.IsFalse(layout.IsAtGoal(new Vector3(2f, 12f, 0f)));
        }

        [Test]
        public void LidMaze_OnATissueBox_Is5By3()
        {
            Assert.AreEqual(new Vector3Int(5, 1, 3), Stages.LidDimensions(BoxLayout.Tissue.size / Stages.UnitMetres));
        }

        [Test]
        public void Path_RunsFromStartToGoalThroughOpenings()
        {
            var maze = Maze.Generate(new Vector3Int(5, 1, 3), 7);
            var path = Stages.Path(maze);
            Assert.AreEqual(maze.Start, path[0]);
            Assert.AreEqual(maze.Goal, path[path.Count - 1]);
            Assert.AreEqual(maze.PathLength, path.Count);
            for (var i = 1; i < path.Count; i++) Assert.IsTrue(maze.IsOpen(path[i - 1], path[i]));
        }

        [Test]
        public void RampSlab_HasBothEndsOnItsTop()
        {
            var low = new Vector3(8f, 3f, -9.5f);
            var high = new Vector3(-6f, 5.5f, -9.5f);
            var (center, rotation, size) = Diorama.RampSlab(low, high, 2.6f, 0.5f);
            foreach (var end in new[] { low, high })
            {
                var local = Quaternion.Inverse(rotation) * (end - center);
                Assert.AreEqual(size.y * 0.5f, local.y, 1e-4f, "on the top face");
                Assert.LessOrEqual(Mathf.Abs(local.z), size.z * 0.5f + 1e-4f, "within its length");
            }
            Assert.Greater((rotation * Vector3.up).y, 0f, "its top faces up");
        }

        [Test]
        public void Ball_InACorner_IsHeldByBothWalls()
        {
            // Tilted down and to the left into a floor and a wall: nothing is left to roll it
            var push = new Vector3(-3f, -9f, 0f);
            var free = BallSimulation.FreeAcceleration(push, new[] { Vector3.up, Vector3.right });
            Assert.AreEqual(0f, free.magnitude, 1e-5f);
        }

        [Test]
        public void Ball_OnASlope_KeepsTheSlopesPush()
        {
            var push = new Vector3(-3f, -9f, 0f);
            var free = BallSimulation.FreeAcceleration(push, new[] { Vector3.up });
            Assert.AreEqual(new Vector3(-3f, 0f, 0f), free);
        }

        [Test]
        public void Wall_LeantOnInTheStepBefore_IsNotAHit()
        {
            var wall = Vector3.right;
            Assert.IsTrue(BallContacts.WasTouching(wall, new[] { Vector3.up, new Vector3(0.98f, 0.2f, 0f).normalized }));
            Assert.IsFalse(BallContacts.WasTouching(wall, new[] { Vector3.up }));
        }

        [Test]
        public void Rim_LeavesTheWayUpOpen()
        {
            var pieces = Diorama.Segments(-10f, 10f, new[] { (-8.5f, -3.5f) });
            Assert.AreEqual(2, pieces.Count);
            Assert.AreEqual((-10f, -8.5f), pieces[0]);
            Assert.AreEqual((-3.5f, 10f), pieces[1]);
            Assert.AreEqual(1, Diorama.Segments(-5f, 5f, new[] { (1.2f, 5f) }).Count, "a gap at the end");
        }

        [Test]
        public void Lip_RisesOutwardsFromTheFloor()
        {
            var a = new Vector3(-5f, 2f, 3f);
            var b = new Vector3(5f, 2f, 3f);
            var (center, rotation, size) = Diorama.LipSlab(a, b, Vector3.forward, Vector3.up, 0.45f, 1.2f);
            var top = rotation * Vector3.up;
            Assert.Greater(top.y, 0.9f, "a gentle slope");
            Assert.Less(top.z, 0f, "it faces back inwards, so a ball rolls back");
            var surface = center + top * (size.y * 0.5f);
            Assert.AreEqual(0f, Vector3.Dot((a + b) * 0.5f - surface, top), 1e-4f, "the foot is on the top face");
            var crest = (a + b) * 0.5f + new Vector3(0f, 0.45f, 1.2f);
            Assert.AreEqual(0f, Vector3.Dot(crest - surface, top), 1e-4f, "so is the crest");
        }

        [Test]
        public void GoalMarker_StaysRound_InCellsThatAreNotCubes()
        {
            var cell = new Vector3(0.0377f, 0.052f, 0.0387f);
            var world = Vector3.Scale(MazeCube.RoundIn(cell), cell);
            Assert.AreEqual(world.x, world.y, 1e-6f);
            Assert.AreEqual(world.x, world.z, 1e-6f);
        }

        [Test]
        public void StageMessages_AreInJapanese()
        {
            Assert.AreEqual("ステージ 3/3 ピラミッド：箱を傾けて玉を転がそう",
                Loc.ToJapanese("STAGE 3/3: Pyramid - Tilt the box to roll the ball"));
            Assert.AreEqual("全ステージクリア！ 合計 01:02.50", Loc.ToJapanese("ALL CLEAR!  TOTAL 01:02.50"));
            Assert.AreEqual("落ちた！ チェックポイントから", Loc.ToJapanese("Fell! Back to the checkpoint"));
        }
    }
}
