using System.Collections.Generic;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace WhosWatching.Tests
{
    public class CrateSpawnTests
    {
        [Test]
        public void WorldAndDroppedDeadlinesCannotExpireAnOwnedCrate()
        {
            var c = ArenaCrate.Spawn(4, TeamId.A, Vector3.zero, 1, 60);
            Assert.False(c.Due(59.9));
            Assert.True(c.Due(60));
            Assert.True(c.TryClaim(0, TeamId.A));
            Assert.False(c.Due(100));
            Assert.True(c.TryLock(0));
            Assert.False(c.Due(110));
            Assert.True(c.TryDrop(0, Vector3.one, 130));
            Assert.False(c.Due(129.9));
            Assert.True(c.Due(130));
            Assert.True(c.TryExpire());
            Assert.False(c.Due(131));
        }

        [Test]
        public void ArenaCanFillBothTeamsAndRetryWhenBlocked()
        {
            EditorSceneManager.OpenScene("Assets/_WhosWatching/Scenes/Arena.unity");
            var arena = Object.FindFirstObjectByType<ArenaGameplay>();
            var map = arena.Supply;
            var occupied = new List<Vector3>();
            Physics.SyncTransforms();
            var random = new System.Random(42);
            var starts = new HashSet<Vector3>();
            foreach (var point in map.Points)
                Assert.True(map.TryFloor(point.Position, arena.SpawnA.position, arena.SpawnB.position,
                    arena.Checkpoints, out _), point.Position.ToString());
            bool Select(out Vector3 p) => map.TrySelect(arena.SpawnA.position, arena.SpawnB.position,
                arena.Checkpoints, occupied, random, out p);
            for (int trial=0; trial<20; trial++)
            {
                occupied.Clear();
                for (int i=0; i<map.ActiveLimit; i++)
                {
                    Assert.True(Select(out var p), $"Only {i} usable points in trial {trial}");
                    foreach (var prior in occupied) Assert.GreaterOrEqual(Vector3.Distance(p,prior),map.Separation);
                    occupied.Add(p);
                }
                starts.Add(occupied[0]);
            }
            Assert.Greater(starts.Count,1);
            occupied.Clear();
            foreach(var point in map.Points) occupied.Add(point.Position);
            Assert.False(Select(out _));
            occupied.Clear();
            Assert.True(Select(out _));
        }

        [Test]
        public void RejectsDisabledBlockedOutOfBoundsBaseAndZonePoints()
        {
            var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            var obstacle = GameObject.CreatePrimitive(PrimitiveType.Cube);
            var center = new Vector3(100,0,0);
            floor.transform.position = center - Vector3.up*0.5f;
            floor.transform.localScale = new Vector3(8,1,8);
            obstacle.transform.position = center + Vector3.up*0.5f;
            var map = new CrateSpawnLayout { PlayArea = new Bounds(center, Vector3.one*12),
                Points = new[]{new CrateSpawnLayout.Point {Position = center}} };
            var zones = new Transform[0];
            try
            {
                Physics.SyncTransforms();
                bool Select() => map.TrySelect(Vector3.zero,Vector3.zero,zones,new List<Vector3>(),new System.Random(1),out _);
                Assert.False(Select());
                obstacle.SetActive(false);
                Physics.SyncTransforms();
                Assert.True(Select());
                map.Points[0].Disabled = true;
                Assert.False(Select());
                Assert.False(map.TryFloor(center, center, Vector3.zero, zones,out _));
                Assert.False(map.TryFloor(center, Vector3.zero, Vector3.zero, new[]{obstacle.transform},out _));
                Assert.False(map.TryFloor(center+Vector3.right*5,Vector3.zero,Vector3.zero,zones,out _));
                Assert.False(map.TryFloor(center+Vector3.right*10,Vector3.zero,Vector3.zero,zones,out _));
            }
            finally { Object.DestroyImmediate(obstacle); Object.DestroyImmediate(floor); }
        }
    }
}
