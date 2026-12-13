using System.Collections.Generic;
using UnityEngine;

namespace MinecraftTetris
{
    public partial class GridView
    {
        // Signed id: solid, empty (0), or fluid (-id). Detail is rotation or fluid level.
        struct CellStamp { public int Id, Detail; }
        CellStamp[,,] _stamp;
        bool[,,] _solid;
        const int Edge = 8; // at most 12,288 vertices even without face culling
        sealed class Chunk
        {
            public Vector3Int Origin;
            public Mesh Mesh;
            public MeshRenderer Renderer;
            public bool Dirty;
        }
        Chunk[,,] _chunks;
        readonly List<Chunk> _dirty = new List<Chunk>();
        readonly List<Vector3> _verts = new List<Vector3>();
        readonly List<Vector3> _normals = new List<Vector3>();
        readonly List<Vector2> _tex = new List<Vector2>();
        readonly List<int> _indices = new List<int>();
        Vector3[] _corners;
        Vector2[][] _tiles;
        static readonly Vector3Int[] Directions = {
            Vector3Int.up, Vector3Int.down, Vector3Int.forward,
            Vector3Int.back, Vector3Int.right, Vector3Int.left
        };

        void InitChunks()
        {
            if (!MobileMode.Enabled) return;
            int w = Grid.SizeX, h = Grid.SizeY, d = Grid.SizeZ;
            _stamp = new CellStamp[w,h,d];
            _solid = new bool[w,h,d];
            _chunks = new Chunk[(w+Edge-1)/Edge,(h+Edge-1)/Edge,(d+Edge-1)/Edge];
            _corners = _meshes[0].vertices;
            _tiles = new Vector2[_meshes.Length][];
            for (int i = 0; i < _tiles.Length; i++)
                if (_materials[i] == BlockMesh.AtlasMaterial && !Fluids.IsFluid(i+1))
                    _tiles[i] = _meshes[i].uv;
        }

        void OnDestroy()
        {
            if (_chunks == null) return;
            foreach (Chunk c in _chunks)
                if (c != null && c.Mesh != null)
                {
                    if (Application.isPlaying) Destroy(c.Mesh);
                    else DestroyImmediate(c.Mesh);
                }
        }

        bool Unchanged(int x, int y, int z, int id, int amount)
        {
            if (_stamp == null) return false;
            int key = id > 0 ? id : amount > 0 ? -Fluids.IdAt(x,y,z) : 0;
            int detail = id > 0 ? Grid.RotationCode(x,y,z) : amount;
            CellStamp old = _stamp[x,y,z];
            if (old.Id == key && old.Detail == detail && !_queued[x,y,z]) return true;
            _stamp[x,y,z] = new CellStamp { Id = key, Detail = detail };
            if (_solid[x,y,z]) DirtyAt(x,y,z); // same occupancy, new texture or orientation
            return false;
        }

        // 每格的 MeshRenderer 缓存。SyncChunk 在落定 / 移动 / 刷新路径上被高频调用，
        // GetComponent 是 native 调用，安卓上一次几百纳秒，乘上每帧的调用数就出来了。
        // 格子对象建好就不再换组件，缓存一次即可（Setup 时随 _cells 一起重建）。
        MeshRenderer[,,] _cellRend;

        void SyncChunk(int x, int y, int z)
        {
            if (_chunks == null) return;
            int id = _stamp[x,y,z].Id;
            bool solid = id > 0 && _tiles[id-1] != null && !_queued[x,y,z]
                && !_flashing[x,y,z] && (_focusZ < 0 || z == _focusZ);
            GameObject cell = _cells[x,y,z];
            if (cell != null)
            {
                MeshRenderer mr = _cellRend[x,y,z];
                if (mr == null)
                {
                    mr = cell.GetComponent<MeshRenderer>();
                    _cellRend[x,y,z] = mr;
                }
                if (mr != null && mr.enabled == solid) mr.enabled = !solid;
            }
            if (solid == _solid[x,y,z]) return;
            _solid[x,y,z] = solid;
            DirtyAt(x,y,z);
            foreach (var n in Directions)
            {
                int a=x+n.x, b=y+n.y, c=z+n.z;
                if (InCells(a,b,c) && _solid[a,b,c]) DirtyAt(a,b,c);
            }
        }

        void DirtyAt(int x, int y, int z)
        {
            int i=x/Edge, j=y/Edge, k=z/Edge;
            Chunk c = _chunks[i,j,k];
            if (c == null)
            {
                var go = new GameObject("Settled");
                go.transform.SetParent(transform, false);
                c = new Chunk { Origin = new Vector3Int(i*Edge,j*Edge,k*Edge),
                    Mesh = new Mesh { name = "Settled" }, Renderer = go.AddComponent<MeshRenderer>() };
                c.Mesh.MarkDynamic();
                go.AddComponent<MeshFilter>().sharedMesh = c.Mesh;
                c.Renderer.sharedMaterial = BlockMesh.AtlasMaterial;
                c.Renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                c.Renderer.receiveShadows = false;
                _chunks[i,j,k] = c;
            }
            if (c.Dirty) return;
            c.Dirty = true;
            _dirty.Add(c);
        }

        void LateUpdate()
        {
            foreach (Chunk chunk in _dirty)
            {
                Rebuild(chunk);
                chunk.Dirty = false;
            }
            _dirty.Clear();
        }

        void Rebuild(Chunk chunk)
        {
            _verts.Clear();
            _normals.Clear();
            _tex.Clear();
            _indices.Clear();
            var o = chunk.Origin;
            int xmax=Mathf.Min(o.x+Edge,Grid.SizeX), ymax=Mathf.Min(o.y+Edge,Grid.SizeY);
            int zmax=Mathf.Min(o.z+Edge,Grid.SizeZ);
            for (int x=o.x; x<xmax; x++)
                for (int y=o.y; y<ymax; y++)
                    for (int z=o.z; z<zmax; z++)
                    {
                        if (!_solid[x,y,z]) continue;
                        CellStamp stamp = _stamp[x,y,z];
                        Quaternion q = QuaternionOf(stamp.Detail);
                        Vector2[] uv = _tiles[stamp.Id-1];
                        var pos = new Vector3(x,y,z);
                        // BlockMesh.Build stores four consecutive vertices per local face.
                        for (int f=0; f<6; f++)
                        {
                            Vector3Int n = Vector3Int.RoundToInt(q * (Vector3)Directions[f]);
                            int a=x+n.x, b=y+n.y, c=z+n.z;
                            if (InCells(a,b,c) && _solid[a,b,c]) continue;
                            int start = _verts.Count;
                            for (int v=f*4; v<f*4+4; v++)
                            {
                                _verts.Add(pos + q * _corners[v]);
                                _normals.Add(n);
                                _tex.Add(uv[v]);
                            }
                            _indices.Add(start); _indices.Add(start+1); _indices.Add(start+2);
                            _indices.Add(start); _indices.Add(start+2); _indices.Add(start+3);
                        }
                    }
            Mesh mesh = chunk.Mesh;
            mesh.Clear();
            chunk.Renderer.enabled = _verts.Count != 0;
            if (_verts.Count == 0) return;
            mesh.SetVertices(_verts);
            mesh.SetNormals(_normals);
            mesh.SetUVs(0,_tex);
            mesh.SetTriangles(_indices,0);
        }
    }
}

