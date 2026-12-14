using System.Collections.Generic;
using UnityEngine;

namespace MinecraftTetris
{
    /// <summary>
    /// 方块被打掉 / 被消掉时炸开的碎屑，照原版 MC 的破坏粒子做：
    ///
    /// 原版的做法（ParticleManager#addBlockBreakParticles / BlockParticle）：
    ///   · 一个方块位置撒 4×4×4 = 64 颗，初速就是「在方块内的归一化偏移 - 0.5」，
    ///     也就是朝外散开、速度很小；
    ///   · 每颗是一张**面向摄像机的面片**，贴图取该方块贴图里随机一块 4×4 像素，
    ///     所以碎屑花色和方块本身完全一致，但没有立方体的厚度；
    ///   · 面片不翻滚、只有位移，受重力，寿命不到一秒。
    ///
    /// 这里按同一套来做，只有两处让步：
    ///   · 每格不是 64 颗，默认 6 颗（消一行 20 格也有百来颗，够密）；
    ///   · 面片边长 0.12 个方块（原版约 0.1），远看才不至于糊成一片。
    ///
    /// 以前这里是「缩小版方块 mesh」：带厚度、会翻滚，看着像一堆小方块在飞，
    /// 而不是原版那种贴图碎片。2026-12-01 按原版重做。
    /// </summary>
    public class ParticleBurst : MonoBehaviour
    {
        /// <summary>面片从方块贴图里取多少像素见方（原版是 4×4）。</summary>
        const int Patch = 4;

        /// <summary>面片边长（方块为单位）。</summary>
        const float Size = 0.12f;

        /// <summary>重力。原版碎屑比沙飘，这里取 9，落地感刚好。</summary>
        const float Gravity = 9f;

        class Particle
        {
            public GameObject Go;
            public Mesh Mesh;
            public MeshRenderer Renderer;
            public Vector3 Vel;
            public float Life;
            public float MaxLife;
        }

        readonly List<Particle> _live = new List<Particle>();
        readonly Stack<Particle> _pool = new Stack<Particle>();
        GridView _view;
        Transform _root;
        Camera _cam;

        public void Init(GridView view)
        {
            _view = view;
            var rootGo = new GameObject("Particles");
            rootGo.transform.SetParent(transform, false);
            _root = rootGo.transform;
        }

        /// <summary>在某个格子上炸出一撮碎屑。count 是每格的数量。</summary>
        public void EmitCell(int x, int y, int z, int blockId, int count = 6)
        {
            if (_view == null || blockId <= 0)
                return;

            Material mat = _view.GetMaterial(blockId);
            if (mat == null)
                return;

            if (_cam == null)
                _cam = Camera.main;

            BlockDef def = BlockCatalog.Of(blockId);
            Quaternion face = _cam != null ? _cam.transform.rotation : Quaternion.identity;

            for (int i = 0; i < count; i++)
            {
                Particle p = Rent();

                // 出生点在格子内部随机一处：原版也是先把整个方块填满再散开
                // Start just beyond the front of the block so a collapsing column cannot bury the burst.
                Vector3 origin = new Vector3(x,y,z) + face * new Vector3(
                    Random.Range(-.43f,.43f), Random.Range(-.36f,.36f), Random.Range(-.79f,-.60f));
                Vector3 vel = face * new Vector3(
                    Random.Range(-1.7f,1.7f), Random.Range(.45f,2.35f), Random.Range(-.85f,-.25f));
                SetPatchUv(p.Mesh, PickTile(def));

                Transform t = p.Go.transform;
                t.position = origin;
                t.localScale = Vector3.one * Size;
                t.rotation = face;
                p.Go.SetActive(true);
                p.Renderer.sharedMaterial = mat;

                p.Vel = vel;
                p.MaxLife = Random.Range(0.55f, 1.05f);
                p.Life = p.MaxLife;
                _live.Add(p);
            }
        }

        /// <summary>从方块六个面里随便挑一面（原版碎屑取的也是模型上任意一面的贴图）。</summary>
        static Tile PickTile(BlockDef def)
        {
            switch (Random.Range(0, 4))
            {
                case 0: return def.Up;
                case 1: return def.North;
                case 2: return def.South;
                default: return def.East;
            }
        }

        /// <summary>
        /// 把面片的 UV 指到「某一面贴图里的随机 4×4 像素」。
        /// 图集是行优先、Unity 的 UV 原点在左下，所以竖直方向要翻过来算。
        /// </summary>
        static void SetPatchUv(Mesh mesh, Tile tile)
        {
            int cell = BlockCatalog.CellPixels;      // 18 = 16 贴图 + 两侧各 1 空白
            int pad = BlockCatalog.TilePadding;      // 1
            int tilePx = BlockCatalog.TilePixels;    // 16
            float aw = BlockCatalog.AtlasColumns * cell;
            float ah = BlockCatalog.AtlasRows * cell;

            int ox = Random.Range(0, tilePx - Patch + 1);
            int oy = Random.Range(0, tilePx - Patch + 1);

            float u0 = (tile.Col * cell + pad + ox) / aw;
            float v1 = 1f - (tile.Row * cell + pad + oy) / ah;   // 上边
            float u1 = u0 + (float)Patch / aw;
            float v0 = v1 - (float)Patch / ah;                   // 下边

            // 顶点顺序要和 MakeQuad 一致：左下、右下、右上、左上
            mesh.uv = new[]
            {
                new Vector2(u0, v0),
                new Vector2(u1, v0),
                new Vector2(u1, v1),
                new Vector2(u0, v1),
            };
        }

        void Update()
        {
            float dt = Time.deltaTime;
            Quaternion face = _cam != null ? _cam.transform.rotation : Quaternion.identity;

            for (int i = _live.Count - 1; i >= 0; i--)
            {
                Particle p = _live[i];
                p.Life -= dt;
                if (p.Life <= 0f)
                {
                    p.Go.SetActive(false);
                    _pool.Push(p);
                    _live.RemoveAt(i);
                    continue;
                }

                p.Vel.y -= Gravity * dt;
                Transform t = p.Go.transform;
                t.position += p.Vel * dt;
                // 面片永远朝摄像机 —— 原版粒子也是 billboard，不跟着翻滚
                t.rotation = face;
            }
        }

        Particle Rent()
        {
            if (_pool.Count > 0)
                return _pool.Pop();

            var go = new GameObject("Particle");
            go.transform.SetParent(_root, false);

            var mf = go.AddComponent<MeshFilter>();
            var mr = go.AddComponent<MeshRenderer>();
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;

            Mesh mesh = MakeQuad();
            mf.sharedMesh = mesh;

            return new Particle { Go = go, Mesh = mesh, Renderer = mr };
        }

        static Mesh MakeQuad()
        {
            var m = new Mesh();
            m.vertices = new[]
            {
                new Vector3(-0.5f, -0.5f, 0f),   // 左下
                new Vector3(0.5f, -0.5f, 0f),    // 右下
                new Vector3(0.5f, 0.5f, 0f),     // 右上
                new Vector3(-0.5f, 0.5f, 0f),    // 左上
            };
            m.uv = new Vector2[4];
            // The billboard copies the camera rotation. Its visible side must face local -Z.
            m.triangles = new[] { 0, 2, 1, 0, 3, 2 };
            m.RecalculateBounds();
            return m;
        }

        /// <summary>重开一局时把场上剩下的碎屑收掉。</summary>
        public void Clear()
        {
            for (int i = 0; i < _live.Count; i++)
            {
                _live[i].Go.SetActive(false);
                _pool.Push(_live[i]);
            }
            _live.Clear();
        }
    }
}
