using System.Collections.Generic;
using UnityEngine;

namespace WhosWatching
{
    // Local replicas build identical static terrain from the server's map ID.
    internal sealed class ArenaLayout
    {
        public readonly Transform A, B;
        public readonly Transform[] Zones;
        public readonly CrateSpawnLayout.Point[] Points;
        public readonly Bounds Bounds;
        public readonly float Fall;
        readonly GameObject root;
        readonly ArenaGameplay kit;
        public Transform Root => root ? root.transform : null;
        static readonly Vector3 Origin = new(512, 0, 0);

        public ArenaLayout(ArenaGameplay arena)
        {
            A = arena.SpawnA; B = arena.SpawnB; Zones = arena.Checkpoints;
            Points = arena.Supply.Points; Bounds = arena.Supply.PlayArea; Fall = arena.DeathHeight;
        }

        public ArenaLayout(ArenaMapId id, ArenaGameplay kit)
        {
            bool sky = id == ArenaMapId.Skybreak, factory = id == ArenaMapId.Factory;
            root = new GameObject(Title(id));
            root.transform.position = Origin;
            this.kit = kit;
            float inner = sky ? 3 : 0, outer = factory ? 2 : 0;
            float span = sky ? 10 : factory ? 8 : 6;
            float home = 10 + span;
            float lane = sky ? 14 : factory ? 13 : 11;
            Bounds = new Bounds(Origin, new Vector3(2*home+8, 12, 2*lane+8));
            Fall = sky ? -12 : -8;
            A = Anchor(-home, 1.05f, 0, 90);
            B = Anchor(home, 1.05f, 0, -90);
            Zones = new Transform[5];
            Zones[4] = Anchor(0,inner,0);
            var points = new List<CrateSpawnLayout.Point>();
            Deck(0, inner, 0, 12, 10);
            int n = 0;
            foreach (int s in new[]{-1,1})
            {
                float x = s*home;
                Deck(x,0,0,8,2*lane+8);
                Bridge(s*6,inner,0,s*(home-4),0,sky ? 2.8f : 5);
                points.Add(Point(s*4,inner,0));
                Deck(0,outer,s*lane,12,8);
                Link(s*5,inner,s*(lane-4),outer,sky ? 2.6f : 4);
                foreach (int side in new[]{-1,1})
                {
                    float z = side*lane;
                    Zones[n++] = Anchor(x,0,z);
                    Bridge(s*6,outer,z,s*(home-4),0,sky ? 2.2f : 3.6f);
                    points.Add(Point(s*4,outer,z));
                    points.Add(Point(s*4,inner,side*3));
                    var team = s < 0 ? TeamId.A : TeamId.B;
                    Piece(kit.CoverPanel, new(x,1,side*5), new(3,2,1), Quaternion.identity, team);
                    if (factory)
                    {
                        Piece(kit.FactoryPress, new(s*2,1,side*2.6f), new(1.4f,2,2), Quaternion.identity, team);
                        Piece(kit.FactoryTower, new(x+s*3,2.5f,z+side*2), new(1,5,1), Quaternion.identity, team);
                    }
                }
            }
            Points = points.ToArray();
        }

        static CrateSpawnLayout.Point Point(float x,float y,float z) => new() { Position = Origin + new Vector3(x,y,z) };
        Transform Anchor(float x,float y,float z,float yaw=0)
        {
            var t = new GameObject("Anchor").transform;
            t.SetParent(root.transform,false);
            t.localPosition = new Vector3(x,y,z);
            t.localRotation = Quaternion.Euler(0,yaw,0);
            return t;
        }
        void Deck(float x,float y,float z,float w,float d)
        {
            Piece(kit.FloorTile, new(x,y-.24f,z), new(w,.48f,d), Quaternion.identity,
                x < 0 ? TeamId.A : x > 0 ? TeamId.B : TeamId.None, true);
        }
        void Bridge(float x,float y,float z,float end,float h,float width) =>
            Ramp(new(x,y,z),new(end,h,z),width);
        void Link(float z,float y,float end,float h,float width) =>
            Ramp(new(0,y,z),new(0,h,end),width);
        void Ramp(Vector3 a,Vector3 b,float width)
        {
            var rotation = Quaternion.LookRotation(b-a);
            var mid = (a+b)/2;
            Piece(kit.BridgeTile, mid-rotation*Vector3.up*.2f, new(width,.4f,(b-a).magnitude),
                rotation, mid.x < 0 ? TeamId.A : mid.x > 0 ? TeamId.B : TeamId.None, true);
        }

        // One continuous collision surface per run keeps the controller off decorative seams.
        void Piece(GameObject prefab, Vector3 center, Vector3 size, Quaternion rotation, TeamId team, bool walkable=false)
        {
            var surface = new GameObject(prefab.name).transform;
            surface.SetParent(Root, false);
            surface.localPosition = center;
            var box = surface.gameObject.AddComponent<BoxCollider>();
            box.size = size;
            if (!walkable) Obstacles.Add(box);

            int columns = walkable ? Mathf.Max(1, Mathf.RoundToInt(size.x / 4)) : 1;
            int rows = walkable ? Mathf.Max(1, Mathf.RoundToInt(size.z / 4)) : 1;
            var cell = new Vector3(size.x / columns, size.y, size.z / rows);
            var tile = Object.Instantiate(prefab, surface, false);
            foreach (var collider in tile.GetComponentsInChildren<Collider>()) collider.enabled = false;
            foreach (var tint in tile.GetComponentsInChildren<TeamTint>()) { tint.Team = team; tint.Apply(); }

            // Fit the imported art before rotating the entire run onto its slope.
            var renderers = tile.GetComponentsInChildren<MeshRenderer>();
            var bounds = renderers[0].bounds;
            foreach (var renderer in renderers) bounds.Encapsulate(renderer.bounds);
            var scale = new Vector3(cell.x / bounds.size.x, cell.y / bounds.size.y, cell.z / bounds.size.z);
            var offset = Vector3.Scale(tile.transform.position - bounds.center, scale);
            tile.transform.localScale = Vector3.Scale(tile.transform.localScale, scale);
            for (int i = 0; i < columns; i++)
                for (int j = 0; j < rows; j++)
                {
                    var part = i == 0 && j == 0 ? tile : Object.Instantiate(tile, surface, false);
                    part.transform.localPosition = offset + new Vector3((i+.5f)*cell.x-size.x/2, 0, (j+.5f)*cell.z-size.z/2);
                }
            surface.localRotation = rotation;
        }
        public readonly HashSet<Collider> Obstacles = new();
        public void Remove()
        {
            if (!root) return;
            root.SetActive(false);
            Object.Destroy(root);
        }
        public static string Title(ArenaMapId id) => id switch {
            ArenaMapId.Crossfire => "The Crossfire", ArenaMapId.Factory => "The Factory",
            ArenaMapId.Skybreak => "Skybreak", _ => "Arena"
        };
    }
}
