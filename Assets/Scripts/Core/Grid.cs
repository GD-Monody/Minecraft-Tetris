using UnityEngine;

namespace MinecraftTetris
{
    /// <summary>
    /// 三维网格。初版只用 z = 1，但数据层按三个轴存，后面开深度不用改结构。
    /// </summary>
    public class Grid
    {
        public readonly int SizeX;
        public readonly int SizeY;
        public readonly int SizeZ;

        /// <summary>
        /// 满行判定里"这一格算不算满"的额外来源。水不写进网格，
        /// 但攒满一格的应该能凑成一行，所以由 Bootstrap 注入一条判断。
        /// </summary>
        public static System.Func<int, int, int, bool> CountsAsFilled;

        /// <summary>某格被消掉时通知一声（用来把那一格的水也清掉）。</summary>
        public static System.Action<int, int, int> OnCellCleared;

        /// <summary>一次消除里被清掉的一格：位置 + 当时那格的材质。</summary>
        public struct ClearedCell
        {
            public int X, Y, Z, BlockId;
        }

        /// <summary>
        /// 最近一次 ClearFullRows / ClearFullLayers 清掉的格子，带材质编号。
        ///
        /// 为什么记在这里：消行时网格是先清空再发事件的，等视图层收到通知，
        /// 那几格已经是 0 了，拿不到该用什么材质炸碎块。记在清除的当下最省事。
        /// </summary>
        public readonly System.Collections.Generic.List<ClearedCell> LastCleared =
            new System.Collections.Generic.List<ClearedCell>();

        // Accumulate the distance actually moved, including repeated clears at the
        // same height. Only moved blocks participate, so anchors and other Z rows stay put.
        int[,,] _drop;
        bool _hasDrops;

        public int CollapseDistance(int x,int y,int z) => _hasDrops ? _drop[x,y,z] : 0;

        void ResetDrops()
        {
            if (_hasDrops) System.Array.Clear(_drop,0,_drop.Length);
            _hasDrops = false;
        }

        void RecordDrop(int x,int y,int z)
        {
            if (_drop == null) _drop = new int[SizeX,SizeY,SizeZ];
            _hasDrops = true;
            _drop[x,y-1,z] = _drop[x,y,z]+1;
            _drop[x,y,z] = 0;
        }

        bool Filled(int x, int y, int z)
        {
            if (_cells[x, y, z] != 0)
                return true;
            return CountsAsFilled != null && CountsAsFilled(x, y, z);
        }

        // 0 表示空，>0 是方块类型索引 + 1（存 int 方便以后加方块种类）
        readonly int[,,] _cells;

        /// <summary>
        /// 每格最后一次被写入的先后序号，0 = 空格 / 读档进来的。玻璃靠它判断「上面那块是不是后来才压上来的」，
        /// 不然玻璃一落定就会被自己上方本来就有的方块判成「被压着」而当场碎掉。
        /// 只存在内存里，不进存档：读档之后一律当 0，也就是「谁也没压谁」，不会自己炸一片。
        /// </summary>
        readonly int[,,] _stamp;
        int _stampSeq;

        /// <summary>
        /// 每格方块的朝向，存 PieceRotation.Code（三进制压成的整数）。
        ///
        /// 为什么放在网格里而不是视图层：方块下落、消行、重力搬格子时，朝向必须跟着**方块**走。
        /// 视图层的 GameObject 是按格位复用的，朝向要是也按格位存，一块幽匿催化剂掉下来就会
        /// 继承上一任的朝向 —— 它的顶面和侧面差得很远，看起来就是「材质变了」。
        /// 只存在内存里，不进存档：读档之后一律摆正（和 _stamp 一个待遇）。
        /// </summary>
        readonly int[,,] _rot;

        /// <summary>不转的朝向。PieceRotation.Identity 的编码，不是 0。</summary>
        static readonly int IdentityRot = PieceRotation.Identity.Code;

        public Grid(int sizeX, int sizeY, int sizeZ)
        {
            SizeX = Mathf.Max(1, sizeX);
            SizeY = Mathf.Max(1, sizeY);
            SizeZ = Mathf.Max(1, sizeZ);
            _cells = new int[SizeX, SizeY, SizeZ];
            _stamp = new int[SizeX, SizeY, SizeZ];
            _rot = new int[SizeX, SizeY, SizeZ];
            FillIdentityRot();
        }

        void FillIdentityRot()
        {
            for (int x = 0; x < SizeX; x++)
                for (int y = 0; y < SizeY; y++)
                    for (int z = 0; z < SizeZ; z++)
                        _rot[x, y, z] = IdentityRot;
        }

        public bool InBounds(int x, int y, int z)
        {
            return x >= 0 && x < SizeX && y >= 0 && y < SizeY && z >= 0 && z < SizeZ;
        }

        public bool IsFree(int x, int y, int z)
        {
            if (x < 0 || x >= SizeX || z < 0 || z >= SizeZ || y < 0)
                return false;

            // 场地顶部以上算空：新方块在框外生成、往下掉进来的时候要能穿过这一段。
            if (y >= SizeY)
                return true;

            return _cells[x, y, z] == 0;
        }

        public int Get(int x, int y, int z)
        {
            return _cells[x, y, z];
        }

        /// <summary>这一格最后一次写入的序号（越大越新，0 = 空格或读档进来的）。</summary>
        public int Stamp(int x, int y, int z)
        {
            return _stamp[x, y, z];
        }

        /// <summary>按固定顺序导出所有格子，存档用。</summary>
        public int[] Export()
        {
            var data = new int[SizeX * SizeY * SizeZ];
            int i = 0;
            for (int z = 0; z < SizeZ; z++)
                for (int y = 0; y < SizeY; y++)
                    for (int x = 0; x < SizeX; x++)
                        data[i++] = _cells[x, y, z];
            return data;
        }

        /// <summary>导入存档格子，长度不对就忽略。</summary>
        public void Import(int[] data)
        {
            if (data == null || data.Length != _cells.Length)
                return;
            int i = 0;
            for (int z = 0; z < SizeZ; z++)
                for (int y = 0; y < SizeY; y++)
                    for (int x = 0; x < SizeX; x++)
                        _cells[x, y, z] = data[i++];
            // 读档进来的格子没有先后可言，全部归零，免得玻璃以为上面压着「后来的」方块
            System.Array.Clear(_stamp, 0, _stamp.Length);
            _stampSeq = 0;
            // 存档不带朝向：读档之后一律摆正
            FillIdentityRot();
        }

        public void Set(int x, int y, int z, int block)
        {
            int old = _cells[x, y, z];
            _cells[x, y, z] = block;
            // 写一块就盖一个更晚的序号；清空则归零
            _stamp[x, y, z] = block == 0 ? 0 : ++_stampSeq;
            // 新写进来的一块还没有朝向，先摆正；落定的方块由 GameLoop 紧接着写真正的朝向
            _rot[x, y, z] = IdentityRot;

            // 方块被清掉时，这一格可能残留的流体份数要跟着清。
            // 正常情况下方块格子里没有份数（落定时 OnSolidPlaced 会把流体挤走），
            // 但清格子的路径有十来处——爆炸、烧掉、玻璃碎、融化、傀儡退场、重力挪走……
            // 只有消行那条挂了 OnCellCleared，其余都是直接 Set 0。哪条漏了，
            // 那格就剩一份看不见的岩浆，隔空把旁边的可燃方块点着，
            // 火烧起来的时候岩浆早就没了，玩家看到的就是「凭空冒火」。
            // 与其给每条路径挨个打补丁，不如在唯一的写入口把住：
            // 旧格子非空、新格子为空，就算「这一格被清掉了」，通知出去
            // （Bootstrap 把这个事件接到 Fluids.ClearCell；ClearCell 幂等，
            // 消行路径先手动调一次再从这里触发一次，清两遍无害）。
            if (old != 0 && block == 0 && OnCellCleared != null)
                OnCellCleared(x, y, z);
        }

        public void Clear()
        {
            ResetDrops();
            System.Array.Clear(_cells, 0, _cells.Length);
            System.Array.Clear(_stamp, 0, _stamp.Length);
            _stampSeq = 0;
            FillIdentityRot();
        }

        /// <summary>这一格的方块朝向（PieceRotation.Code）。空格 / 读档进来的都是单位朝向。</summary>
        public int RotationCode(int x, int y, int z)
        {
            return _rot[x, y, z];
        }

        /// <summary>记下这一格的朝向。落定的方块由 GameLoop 写进来，之后跟着方块一起搬。</summary>
        public void SetRotationCode(int x, int y, int z, int code)
        {
            _rot[x, y, z] = code;
        }

        /// <summary>
        /// 把一格整体搬到另一格：编号、先后序号、朝向一起走。
        /// 消行 / 层消 / 重力都走这里，省得每加一份"跟着方块的数据"就得记得改三处搬移。
        /// </summary>
        /// <summary>
        /// 把这一格的写入序号刷成最新（方块本身不动）。
        ///
        /// 给「位置没变、但语义上算刚放下」的场景用：玻璃碎掉后整列塌陷，
        /// 塌下来的方块序号还是旧的，压在下面另一块玻璃上就不会触发压碎。
        /// </summary>
        public void Touch(int x, int y, int z)
        {
            if (x < 0 || x >= SizeX || y < 0 || y >= SizeY || z < 0 || z >= SizeZ)
                return;
            if (_cells[x, y, z] == 0)
                return;
            _stamp[x, y, z] = ++_stampSeq;
        }

        public void Move(int fx, int fy, int fz, int tx, int ty, int tz)
        {
            int id = _cells[fx, fy, fz];
            int stamp = _stamp[fx, fy, fz];
            int rot = _rot[fx, fy, fz];

            // 走唯一的写入口：清空时的流体清理照旧会触发
            Set(tx, ty, tz, id);
            // Set 会给新格子盖一个新序号、把朝向抹正，这里再还原成方块自己的
            _stamp[tx, ty, tz] = stamp;
            _rot[tx, ty, tz] = rot;
            Set(fx, fy, fz, 0);
        }

        /// <summary>
        /// 检测并消除满行。z = 1 时一层就是一行，直接按层处理；
        /// z > 1 时按 (y, z) 逐行检查（行消模式）。
        /// </summary>
        public int ClearFullLines()
        {
            return ClearFullLinesDetailed().Count;
        }

        /// <summary>消除满行，返回被清掉的行号列表（粒子效果要按行炸）。</summary>
        public System.Collections.Generic.List<int> ClearFullLinesDetailed()
        {
            ResetDrops();
            var rows = new System.Collections.Generic.List<int>();
            for (int y = 0; y < SizeY; y++)
            {
                while (IsLayerFull(y))
                {
                    DropLayerAbove(y);
                    rows.Add(y);
                }
            }
            return rows;
        }

        /// <summary>行消：某个 (y, z) 上 x 方向一行是否填满。</summary>
        public bool IsRowFullPublic(int y, int z)
        {
            for (int x = 0; x < SizeX; x++)
                if (!Filled(x, y, z))
                    return false;
            return true;
        }

        /// <summary>取这一行里第一个非空方块的编号，没有则返回 0。</summary>
        public int FirstBlockInRow(int y, int z)
        {
            for (int x = 0; x < SizeX; x++)
                if (_cells[x, y, z] != 0)
                    return _cells[x, y, z];
            return 0;
        }

        /// <summary>
        /// 行消模式：把所有填满的 (y, z) 行清掉，上方同 z 的格子下落。返回清除行数。
        /// </summary>
        public int ClearFullRows()
        {
            ResetDrops();
            int cleared = 0;
            LastCleared.Clear();
            for (int z = 0; z < SizeZ; z++)
                for (int y = 0; y < SizeY; y++)
                    while (IsRowFull(y, z))
                    {
                        if (OnCellCleared != null)
                            for (int x = 0; x < SizeX; x++)
                                OnCellCleared(x, y, z);
                        // 记下每格自己的材质：粒子要按各自的贴图炸，不能整行用第一块的
                        for (int x = 0; x < SizeX; x++)
                            LastCleared.Add(new ClearedCell { X = x, Y = y + CollapseDistance(x,y,z), Z = z, BlockId = _cells[x, y, z] });
                        // 结构方块被这一行带走了 → 排一次还原。
                        // 放在搬移之前：搬完之后那一格已经不是它了，读不到就没法判断。
                        for (int x = 0; x < SizeX; x++)
                            Structure.NotifyCleared(this, x, y, z);
                        DropRowAbove(y, z);
                        cleared++;
                    }
            return cleared;
        }

        /// <summary>
        /// 行消：把 y 上方同一 z 的方块整体下落一格，但基岩留在原位。
        ///
        /// 原来是「整行往上搬一格」，碰到基岩有两个问题：基岩被一起搬走（它该钉住），
        /// 基岩上方的方块又会直接穿过它落下来（它该被托住）。
        /// 改成逐格判断「下面那格空不空」：基岩自己不落（它占着格子），
        /// 上方的方块就自然停在它上面。
        /// 从下往上扫：先落低的，高的那一格才看得见刚空出来的位置。
        /// </summary>
        void DropRowAbove(int y, int z)
        {
            // 先把被消的这一行清掉。原来的写法是「把上一行整体搬下来覆盖它」，
            // 换成逐格下落之后没有东西覆盖了，得自己清 —— 不清的话这一行还是满的，
            // 调用方的 while (IsRowFull(y)) 会永远转下去。
            for (int x = 0; x < SizeX; x++)
            {
                if (_hasDrops) _drop[x,y,z] = 0;
                _cells[x, y, z] = 0;
                _stamp[x, y, z] = 0;
                _rot[x, y, z] = IdentityRot;
            }

            for (int yy = y + 1; yy < SizeY; yy++)
            {
                for (int x = 0; x < SizeX; x++)
                {
                    int id = _cells[x, yy, z];
                    if (id == 0 || BlockCatalog.IsAnchor(id))
                        continue;

                    // 下面是基岩或别的方块就落不下去，这一格和它上面的一摞都停住
                    if (_cells[x, yy - 1, z] != 0)
                        continue;

                    RecordDrop(x,yy,z);
                    _cells[x, yy - 1, z] = id;
                    // 序号跟着方块一起走：整列平移只是换了个位置，谁先谁后没变，
                    // 所以玻璃不会因为「被搬下来的旧方块压到」而碎（真正新落下的走 Set，会拿到新序号）
                    _stamp[x, yy - 1, z] = _stamp[x, yy, z];
                    // 朝向也得跟着走，不然掉下来的方块会换一张脸
                    _rot[x, yy - 1, z] = _rot[x, yy, z];
                    _cells[x, yy, z] = 0;
                    _stamp[x, yy, z] = 0;
                    _rot[x, yy, z] = IdentityRot;
                }
            }
        }

        bool IsRowFull(int y, int z)
        {
            for (int x = 0; x < SizeX; x++)
                if (!Filled(x, y, z))
                    return false;
            return true;
        }

        /// <summary>
        /// 层消：整个 x × z 平面填满。
        /// </summary>
        public int ClearFullLayers()
        {
            ResetDrops();
            int cleared = 0;
            LastCleared.Clear();
            for (int y = 0; y < SizeY; y++)
            {
                while (IsLayerFull(y))
                {
                    if (OnCellCleared != null)
                        for (int x = 0; x < SizeX; x++)
                            for (int z = 0; z < SizeZ; z++)
                                OnCellCleared(x, y, z);
                    for (int x = 0; x < SizeX; x++)
                        for (int z = 0; z < SizeZ; z++)
                            LastCleared.Add(new ClearedCell { X = x, Y = y + CollapseDistance(x,y,z), Z = z, BlockId = _cells[x, y, z] });
                    // 同上：搬移之前先看这一层里有没有结构方块
                    for (int x = 0; x < SizeX; x++)
                        for (int z = 0; z < SizeZ; z++)
                            Structure.NotifyCleared(this, x, y, z);
                    DropLayerAbove(y);
                    cleared++;
                }
            }
            return cleared;
        }

        bool IsLayerFull(int y)
        {
            for (int x = 0; x < SizeX; x++)
                for (int z = 0; z < SizeZ; z++)
                    if (!Filled(x, y, z))
                        return false;
            return true;
        }

        /// <summary>这一层（y 高度上的 x × z 平面）是否填满。</summary>
        public bool IsLayerFullPublic(int y)
        {
            return IsLayerFull(y);
        }

        /// <summary>这一格算不算「填满」：有方块，或水攒满一格。俯视图和自检要用这个判断。</summary>
        public bool IsFilledPublic(int x, int y, int z)
        {
            return Filled(x, y, z);
        }

        /// <summary>取这一层里第一个非空方块的编号，没有则返回 0。</summary>
        public int FirstBlockInLayer(int y)
        {
            for (int x = 0; x < SizeX; x++)
                for (int z = 0; z < SizeZ; z++)
                    if (_cells[x, y, z] != 0)
                        return _cells[x, y, z];
            return 0;
        }

        /// <summary>层消版的下落，规则和 DropRowAbove 一样：基岩钉住，上面的一摞停在它上面。</summary>
        void DropLayerAbove(int y)
        {
            // 同 DropRowAbove：被消的这一层要先自己清空
            for (int x = 0; x < SizeX; x++)
                for (int z = 0; z < SizeZ; z++)
                {
                    if (_hasDrops) _drop[x,y,z] = 0;
                    _cells[x, y, z] = 0;
                    _stamp[x, y, z] = 0;
                    _rot[x, y, z] = IdentityRot;
                }

            for (int yy = y + 1; yy < SizeY; yy++)
            {
                for (int x = 0; x < SizeX; x++)
                {
                    for (int z = 0; z < SizeZ; z++)
                    {
                        int id = _cells[x, yy, z];
                        if (id == 0 || BlockCatalog.IsAnchor(id))
                            continue;
                        if (_cells[x, yy - 1, z] != 0)
                            continue;

                        RecordDrop(x,yy,z);
                        _cells[x, yy - 1, z] = id;
                        _stamp[x, yy - 1, z] = _stamp[x, yy, z];
                        _rot[x, yy - 1, z] = _rot[x, yy, z];
                        _cells[x, yy, z] = 0;
                        _stamp[x, yy, z] = 0;
                        _rot[x, yy, z] = IdentityRot;
                    }
                }
            }
        }
    }
}
