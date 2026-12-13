using System.Collections.Generic;
using UnityEngine;

namespace MinecraftTetris
{
    /// <summary>
    /// 水和岩浆：定体积模型（不是"无限蔓延"）。
    ///
    /// 每格流体按"份"记，一格最多 8 份：
    /// - 一满格方块 = 8 份；摊开以后 1 份就是 1/8 高的一层薄水。
    /// - 每 0.1 秒推进一次：能往下落就整格落下去（份数不变），落不下去就在四邻之间均分
    ///   （把两边差的一半分过去），所以总份数始终不变，水不会无中生有。
    /// - 画的时候按份数给高度，8 份满格、1 份就薄薄一层，看起来就是水摊开变浅。
    /// - 水和岩浆相遇会结晶成石头：满格的岩浆是"源"，遇水变黑曜石；不满格的是流动岩浆，
    ///   遇水变原石。反应时参与的那一格水整格被消耗，见 React。
    /// </summary>
    public static class Fluids
    {
        /// <summary>一格最多 8 份（8 份 = 满格）。</summary>
        public const int MaxAmount = 8;

        /// <summary>兼容旧代码：8 份算 level 0，1 份算 level 7。</summary>
        public const int MaxSpread = 7;

        const float TickInterval = 0.1f;

        /// <summary>一次水岩浆反应：岩浆那格变成固体，参与反应的水整格被消耗。</summary>
        public struct Reaction
        {
            /// <summary>产物的位置（原来的岩浆格）。</summary>
            public int X, Y, Z;
            /// <summary>产物方块编号：黑曜石或原石。</summary>
            public int BlockId;
            /// <summary>被消耗掉的那一格水。</summary>
            public int WaterX, WaterY, WaterZ;
        }

        /// <summary>最近一个 tick 里发生的反应。视图层拿它刷格子、撒碎屑。</summary>
        public static readonly List<Reaction> LastReactions = new List<Reaction>();

        /// <summary>被酸腐蚀掉的方块（这个 tick 内）。视图层据此撒碎块。</summary>
        public struct Corrosion
        {
            public int X, Y, Z;
            /// <summary>被吃掉的那块是什么材质（撒碎块用）。</summary>
            public int BlockId;
        }

        /// <summary>最近一个 tick 里被酸吃掉的方块。</summary>
        public static readonly List<Corrosion> LastCorroded = new List<Corrosion>();

        /// <summary>液体之间发生的「没有产物」的反应（稀释、蒸干、燃油烧起来），视图层据此冒烟、撒火星。</summary>
        public struct Flash
        {
            public int X, Y, Z;
            public int BlockId;
        }

        /// <summary>最近一个 tick 里的液体反应特效点。</summary>
        public static readonly List<Flash> LastFlashes = new List<Flash>();

        /// <summary>每一格酸每个 tick 咬掉邻块的几率（tick = 0.1 秒，8% 约等于一块 1.2 秒）。</summary>
        const float CorrodeChance = 0.08f;

        /// <summary>上一 tick 有没有把流体固化成普通方块（GameLoop 据此补一次重力结算）。</summary>
        public static bool LastSolidified;

        static int _waterId = -1;
        static int _lavaId = -1;
        static int _obsidianId = -1;
        static int _cobbleId = -1;
        static int _acidId = -1;
        static int _fuelId = -1;
        static int _basaltId = -1;

        static int[,,] _amount;   // 每格几份（0 表示没有流体）
        static int[,,] _id;       // 每格是哪种流体（0 表示没有）
        static int _sx, _sy, _sz;
        static float _timer;

        // 六向邻居：下、上、左、右、后、前
        static readonly int[] NeighborDx = { 0, 0, -1, 1, 0, 0 };
        static readonly int[] NeighborDy = { -1, 1, 0, 0, 0, 0 };
        static readonly int[] NeighborDz = { 0, 0, 0, 0, -1, 1 };

        public static int WaterId { get { return _waterId; } }
        public static int LavaId { get { return _lavaId; } }
        public static int AcidId { get { return _acidId; } }
        public static int FuelId { get { return _fuelId; } }
        public static int ObsidianId { get { return _obsidianId; } }
        public static int CobbleId { get { return _cobbleId; } }

        public static void Init()
        {
            _waterId = FindByName("water");
            _lavaId = FindByName("lava");
            _obsidianId = FindByName("quenched_steel");
            _cobbleId = FindByName("cobble");
            // 酸和燃料也是液体，走同一套「份数」模型：只是不和岩浆起反应。
            // 以前它们只是普通方块，落定就变成一块死砖，规则页却写着「流动性和水一样」。
            _acidId = FindByName("acid");
            _fuelId = FindByName("fuel");
            _basaltId = FindByName("basalt");   // 岩浆浇酸之后的产物
            Debug.Log("[fluids] water=" + _waterId + " lava=" + _lavaId
                + " acid=" + _acidId + " fuel=" + _fuelId
                + " obsidian=" + _obsidianId + " cobblestone=" + _cobbleId);
        }

        public static bool IsFluid(int blockId)
        {
            if (blockId <= 0)
                return false;
            return blockId == _waterId || blockId == _lavaId
                || blockId == _acidId || blockId == _fuelId;
        }

        public static void Reset()
        {
            _amount = null;
            _id = null;
            _timer = 0f;
            LastReactions.Clear();
            LastCorroded.Clear();
            LastFlashes.Clear();
            LastSolidified = false;
        }

        /// <summary>按当前场地尺寸把流体数组准备好。Reset 之后、往格子里写流体之前要调一次，
        /// 否则数组是空的，SetAmount 会直接返回。</summary>
        public static void Prepare(Grid grid)
        {
            Ensure(grid);
        }

        static void Ensure(Grid grid)
        {
            if (_amount != null && _sx == grid.SizeX && _sy == grid.SizeY && _sz == grid.SizeZ)
                return;

            _sx = grid.SizeX;
            _sy = grid.SizeY;
            _sz = grid.SizeZ;
            _amount = new int[_sx, _sy, _sz];
            _id = new int[_sx, _sy, _sz];
        }

        static bool InBounds(int x, int y, int z)
        {
            return _amount != null && x >= 0 && y >= 0 && z >= 0 && x < _sx && y < _sy && z < _sz;
        }

        /// <summary>这一格有几份流体（0~8）。渲染用。</summary>
        public static int AmountAt(int x, int y, int z)
        {
            if (!InBounds(x, y, z)) return 0;
            return _amount[x, y, z];
        }

        /// <summary>直接设某格的份数（只给自检用，正常流程走 AddSource / Step）。</summary>
        public static void SetAmount(int x, int y, int z, int amount, int id)
        {
            if (_amount == null || x < 0 || y < 0 || z < 0 || x >= _sx || y >= _sy || z >= _sz)
                return;
            if (amount < 0) amount = 0;
            if (amount > MaxAmount) amount = MaxAmount;
            _amount[x, y, z] = amount;
            _id[x, y, z] = amount > 0 ? id : 0;
        }

        /// <summary>
        /// 作弊撤销用：把整张流体表拷出来（前半存份数、后半存编号）。
        /// 水不写网格，光回滚 Grid 的话水会留在原处，跟回滚后的方块对不上。
        /// </summary>
        public static int[] Export()
        {
            if (_amount == null)
                return null;

            int n = _amount.Length;
            var data = new int[n * 2];
            int i = 0;
            for (int z = 0; z < _sz; z++)
                for (int y = 0; y < _sy; y++)
                    for (int x = 0; x < _sx; x++)
                    {
                        data[i] = _amount[x, y, z];
                        data[n + i] = _id[x, y, z];
                        i++;
                    }
            return data;
        }

        /// <summary>作弊撤销用：把 Export 出来的表写回去（尺寸和当前场地对不上就忽略）。</summary>
        public static void Import(Grid grid, int[] data)
        {
            if (grid == null || data == null)
                return;

            Ensure(grid);
            int n = _amount.Length;
            if (data.Length != n * 2)
                return;

            int i = 0;
            for (int z = 0; z < _sz; z++)
                for (int y = 0; y < _sy; y++)
                    for (int x = 0; x < _sx; x++)
                    {
                        _amount[x, y, z] = data[i];
                        _id[x, y, z] = data[n + i];
                        i++;
                    }
        }

        /// <summary>把一格的水直接清掉（消行时用）。</summary>
        public static void ClearCell(int x, int y, int z)
        {
            if (_id == null || x < 0 || y < 0 || z < 0 || x >= _sx || y >= _sy || z >= _sz)
                return;
            _amount[x, y, z] = 0;
            _id[x, y, z] = 0;
        }

        /// <summary>某格是哪种流体（不是流体返回 0）。水不写 grid，渲染要靠这个判断画什么。</summary>
        public static int IdAt(int x, int y, int z)
        {
            if (_id == null || x < 0 || y < 0 || z < 0 || x >= _sx || y >= _sy || z >= _sz)
                return 0;
            return _id[x, y, z];
        }

        /// <summary>旧接口：没流体返回 -1，有的话返回 0~7（8 份算 0，1 份算 7）。</summary>
        public static int DepthAt(int x, int y, int z)
        {
            int a = AmountAt(x, y, z);
            if (a <= 0) return -1;
            return Mathf.Clamp(MaxAmount - a, 0, MaxSpread);
        }

        /// <summary>
        /// 往这一格放一满格流体（8 份）。
        /// 如果这格已经是另一种流体——水方块落进岩浆、或者反过来——就地结晶：
        /// 满格的岩浆变黑曜石、不满的变原石，两种流体一起消失。
        /// 返回产物方块编号，没结晶返回 0。
        /// </summary>
        public static int AddSource(Grid grid, int x, int y, int z, int id)
        {
            Ensure(grid);
            if (!InBounds(x, y, z)) return 0;

            int existing = _id[x, y, z];
            if (_amount[x, y, z] > 0 && existing != 0 && existing != id)
            {
                // 岩浆那格剩几份决定产物；落进来本身就是岩浆时按 8 份水源算
                int lavaAmount = existing == _lavaId ? _amount[x, y, z] : MaxAmount;
                int product = lavaAmount >= MaxAmount ? _obsidianId : _cobbleId;
                if (product > 0)
                {
                    grid.Set(x, y, z, product);
                    _amount[x, y, z] = 0;
                    _id[x, y, z] = 0;
                    return product;
                }
            }

            _amount[x, y, z] = MaxAmount;
            _id[x, y, z] = id;
            return 0;
        }

        /// <summary>每帧调用；真的推进了一步就返回 true（外面据此重画）。</summary>
        public static bool Tick(Grid grid, float dt)
        {
            Ensure(grid);
            if (_amount == null) return false;

            // 先把不准流动的流体固化成普通方块（见 SolidifyStatic）。
            // 要放在下面那个 early return 前面：两种流体都关掉时它直接返回，
            // 固化就永远没机会跑，水会一直僵在原地。
            bool solidified = SolidifyStatic(grid);
            LastSolidified = solidified;

            // 设置里两种流体都关掉了：连计时都不走，省的每隔一段时间白算一遍
            if (!GameSettings.WaterFlows && !GameSettings.LavaFlows
                && !GameSettings.AcidFlows && !GameSettings.FuelFlows)
                return solidified;

            _timer += dt;
            if (_timer < TickInterval) return solidified;
            _timer = 0f;

            LastReactions.Clear();
            LastCorroded.Clear();
            LastFlashes.Clear();

            // 先结晶再流动：这一 tick 新结出来的石头立刻就能挡住水。
            bool changed = React(grid);
            if (ReactChemistry(grid))
                changed = true;
            if (Corrode(grid))
                changed = true;
            if (Step(grid))
                changed = true;
            return changed || solidified;
        }

        /// <summary>
        /// 把「设置里已经不允许流动」的流体固化成同名普通方块。
        ///
        /// 流体平时只存在这个类自己的数组里、不写进网格（见 IdAt 的注释），
        /// 所以场上的水没有碰撞体积，消行时也不会跟着下落 —— 它压根不在网格里。
        /// 以前两种流体都关掉时 Tick 直接 return，灌进去的水就僵在原地：
        /// 看着是一张卡住的贴图，方块能从它身上穿过去，消行也不带它走。
        ///
        /// 现在只要某种流体不再流动，就把它写进网格变成常规方块：
        /// 会挡路、会随消行下落、能凑满行消除，和普通方块完全一样。
        /// 单向降级 —— 重新打开开关不会把它变回流体质（那时它已经是方块了）。
        /// </summary>
        public static bool SolidifyStatic(Grid grid)
        {
            Ensure(grid);
            if (_amount == null)
                return false;

            // 四种流体全都允许流动时不可能有要固化的格子，整趟扫描直接省掉。
            // 这个函数每帧都被 Tick 调（不是只在 0.1s 的流动拍上），默认设置下
            // 玩家开着流动玩，原来等于每帧白扫一遍全场（10×20×10 就是两千格）。
            // 有任一开关关着时照旧全扫，固化语义不变。
            if (GameSettings.WaterFlows && GameSettings.LavaFlows
                && GameSettings.AcidFlows && GameSettings.FuelFlows)
                return false;

            bool any = false;
            for (int y = 0; y < _sy; y++)
            {
                for (int x = 0; x < _sx; x++)
                {
                    for (int z = 0; z < _sz; z++)
                    {
                        int id = _id[x, y, z];
                        if (id <= 0 || _amount[x, y, z] <= 0)
                            continue;
                        if (CanFlow(id))
                            continue;       // 还能流的留着，交给 Step

                        grid.Set(x, y, z, id);
                        ClearCell(x, y, z);
                        any = true;
                    }
                }
            }
            return any;
        }

        /// <summary>这种流体现在允不允许流动（设置页的「水会流动」「岩浆会流动」）。</summary>
        static bool CanFlow(int id)
        {
            if (id == _waterId && _waterId > 0)
                return GameSettings.WaterFlows;
            if (id == _lavaId && _lavaId > 0)
                return GameSettings.LavaFlows;
            if (id == _acidId && _acidId > 0)
                return GameSettings.AcidFlows;
            if (id == _fuelId && _fuelId > 0)
                return GameSettings.FuelFlows;
            return true;
        }

        /// <summary>
        /// 水岩浆成石：岩浆格和六向相邻的水相遇就结晶。
        /// 满 8 份的是岩浆源，变黑曜石；不满的是流动岩浆，变原石。
        /// 产物直接写进网格（固体，会挡路、能凑满行），那格流体清空；
        /// 参与反应的水整格被消耗，这样场地里的水只减不增。
        /// </summary>
        static bool React(Grid grid)
        {
            if (_lavaId <= 0 || _waterId <= 0)
                return false;
            if (_obsidianId <= 0 && _cobbleId <= 0)
                return false;
            // 结晶是水和岩浆两边的规则，只要有一种被关掉，这一对就不成立
            if (!GameSettings.WaterFlows || !GameSettings.LavaFlows)
                return false;

            bool any = false;

            for (int y = 0; y < _sy; y++)
            {
                for (int x = 0; x < _sx; x++)
                {
                    for (int z = 0; z < _sz; z++)
                    {
                        if (_id[x, y, z] != _lavaId || _amount[x, y, z] <= 0)
                            continue;

                        // 六向里找一格水。斜对角不算，和 MC 一致。
                        int wx = -1, wy = -1, wz = -1;
                        for (int k = 0; k < 6; k++)
                        {
                            int nx = x + NeighborDx[k];
                            int ny = y + NeighborDy[k];
                            int nz = z + NeighborDz[k];
                            if (!InBounds(nx, ny, nz))
                                continue;
                            if (_id[nx, ny, nz] != _waterId || _amount[nx, ny, nz] <= 0)
                                continue;
                            wx = nx; wy = ny; wz = nz;
                            break;
                        }

                        if (wx < 0)
                            continue;

                        int product = _amount[x, y, z] >= MaxAmount ? _obsidianId : _cobbleId;
                        if (product <= 0)
                            continue;   // 方块表里没有这个产物，就不反应，别写个空编号进去

                        grid.Set(x, y, z, product);
                        _amount[x, y, z] = 0;
                        _id[x, y, z] = 0;

                        _amount[wx, wy, wz] = 0;
                        _id[wx, wy, wz] = 0;

                        LastReactions.Add(new Reaction
                        {
                            X = x, Y = y, Z = z,
                            BlockId = product,
                            WaterX = wx, WaterY = wy, WaterZ = wz,
                        });
                        any = true;
                    }
                }
            }

            return any;
        }

        /// <summary>
        /// 液体之间的其它反应（水+岩浆那一对不在这里，见 React）：
        ///
        ///   水 + 酸   → 稀释：酸那格变成水，水那格耗掉两份。
        ///   岩浆 + 酸 → 蒸干：酸消失、冒白烟，岩浆凝固成玄武岩。
        ///   岩浆 + 燃料 → 燃料立刻烧起来（岩浆少一份）。
        ///   酸 + 燃料 → 猛烈燃烧：燃料那格烧掉，还会带燃旁边一圈燃料，酸耗两份。
        ///
        /// 只在「流动中」发生：关掉流动开关之后这些格子会被 SolidifyStatic 固化成
        /// 普通方块，液体层里根本没有它们，这些反应自然就停了 —— 这也是设置页那几条
        /// 「会流动」的开关所承诺的行为。
        /// </summary>
        static bool ReactChemistry(Grid grid)
        {
            if (_acidId <= 0 || _fuelId <= 0)
                return false;

            bool any = false;
            for (int y = 0; y < _sy; y++)
            {
                for (int x = 0; x < _sx; x++)
                {
                    for (int z = 0; z < _sz; z++)
                    {
                        int a = _id[x, y, z];
                        if (a <= 0 || _amount[x, y, z] <= 0)
                            continue;

                        for (int k = 0; k < 6; k++)
                        {
                            int nx = x + NeighborDx[k];
                            int ny = y + NeighborDy[k];
                            int nz = z + NeighborDz[k];
                            if (!InBounds(nx, ny, nz))
                                continue;

                            int b = _id[nx, ny, nz];
                            if (b <= 0 || _amount[nx, ny, nz] <= 0 || b == a)
                                continue;
                            // 水 + 岩浆交给 React：那边还分「源」和「流动」两种产物
                            if ((a == _waterId && b == _lavaId) || (a == _lavaId && b == _waterId))
                                continue;

                            bool waterA = a == _waterId, waterB = b == _waterId;
                            bool acidA = a == _acidId, acidB = b == _acidId;
                            bool lavaA = a == _lavaId, lavaB = b == _lavaId;
                            bool fuelA = a == _fuelId, fuelB = b == _fuelId;

                            // 水 + 酸 → 稀释
                            if ((waterA && acidB) || (acidA && waterB))
                            {
                                int ax = acidA ? x : nx, ay = acidA ? y : ny, az = acidA ? z : nz;
                                int wx = acidA ? nx : x, wy = acidA ? ny : y, wz = acidA ? nz : z;
                                _id[ax, ay, az] = _waterId;      // 份数不变，就地变成水
                                LastFlashes.Add(new Flash { X = ax, Y = ay, Z = az, BlockId = _waterId });
                                Drain(wx, wy, wz, 2);
                                any = true;
                                break;
                            }

                            // 岩浆 + 酸 → 蒸干 + 玄武岩
                            if ((lavaA && acidB) || (acidA && lavaB))
                            {
                                int lx = lavaA ? x : nx, ly = lavaA ? y : ny, lz = lavaA ? z : nz;
                                int cx = acidA ? x : nx, cy = acidA ? y : ny, cz = acidA ? z : nz;
                                int product = _basaltId > 0 ? _basaltId : _cobbleId;
                                if (product <= 0)
                                    continue;

                                grid.Set(lx, ly, lz, product);
                                LastReactions.Add(new Reaction
                                {
                                    X = lx, Y = ly, Z = lz, BlockId = product,
                                    WaterX = cx, WaterY = cy, WaterZ = cz,
                                });
                                ClearCell(lx, ly, lz);
                                ClearCell(cx, cy, cz);
                                any = true;
                                break;
                            }

                            // 岩浆 + 燃料 → 立刻烧起来
                            if ((lavaA && fuelB) || (fuelA && lavaB))
                            {
                                int fx = fuelA ? x : nx, fy = fuelA ? y : ny, fz = fuelA ? z : nz;
                                int lx = lavaA ? x : nx, ly = lavaA ? y : ny, lz = lavaA ? z : nz;
                                BurnFuel(fx, fy, fz, 0);
                                Drain(lx, ly, lz, 1);
                                any = true;
                                break;
                            }

                            // 酸 + 燃料 → 猛烈燃烧（连烧一圈）
                            if ((acidA && fuelB) || (fuelA && acidB))
                            {
                                int fx = fuelA ? x : nx, fy = fuelA ? y : ny, fz = fuelA ? z : nz;
                                int ax = acidA ? x : nx, ay = acidA ? y : ny, az = acidA ? z : nz;
                                BurnFuel(fx, fy, fz, 2);
                                Drain(ax, ay, az, 2);
                                any = true;
                                break;
                            }
                        }
                    }
                }
            }
            return any;
        }

        /// <summary>把一格燃料烧掉（连带把周围几格的燃料也点着）。</summary>
        static void BurnFuel(int x, int y, int z, int spread)
        {
            if (!InBounds(x, y, z) || _id[x, y, z] != _fuelId)
                return;

            _id[x, y, z] = 0;
            _amount[x, y, z] = 0;
            LastFlashes.Add(new Flash { X = x, Y = y, Z = z, BlockId = _fuelId });

            if (spread <= 0)
                return;

            for (int k = 0; k < 6; k++)
            {
                int nx = x + NeighborDx[k];
                int ny = y + NeighborDy[k];
                int nz = z + NeighborDz[k];
                if (!InBounds(nx, ny, nz) || _id[nx, ny, nz] != _fuelId)
                    continue;
                if (Random.value > 0.5f)
                    continue;
                _id[nx, ny, nz] = 0;
                _amount[nx, ny, nz] = 0;
                LastFlashes.Add(new Flash { X = nx, Y = ny, Z = nz, BlockId = _fuelId });
            }
        }

        /// <summary>从一格流体里扣掉几份，扣光就把那一格也清掉。</summary>
        static void Drain(int x, int y, int z, int amount)
        {
            if (!InBounds(x, y, z))
                return;
            _amount[x, y, z] -= amount;
            if (_amount[x, y, z] <= 0)
            {
                _amount[x, y, z] = 0;
                _id[x, y, z] = 0;
            }
        }

        /// <summary>
        /// 酸的腐蚀：贴着酸的方块被一点一点吃掉。
        ///
        /// 只咬「扛得住」以外的方块 —— 钢筋混凝土、铆接钢板、淬火钢（锚点与防爆那几样）
        /// 在设定上就是硬材料，酸啃不动。每咬掉一块，那一格酸自己也少一份，
        /// 不然一滴酸能把整座塔吃穿。
        /// </summary>
        static bool Corrode(Grid grid)
        {
            if (_acidId <= 0 || !GameSettings.AcidFlows)
                return false;

            bool any = false;
            for (int y = 0; y < _sy; y++)
            {
                for (int x = 0; x < _sx; x++)
                {
                    for (int z = 0; z < _sz; z++)
                    {
                        if (_id[x, y, z] != _acidId || _amount[x, y, z] <= 0)
                            continue;

                        for (int k = 0; k < 6; k++)
                        {
                            int nx = x + NeighborDx[k];
                            int ny = y + NeighborDy[k];
                            int nz = z + NeighborDz[k];
                            if (!grid.InBounds(nx, ny, nz))
                                continue;

                            int blockId = grid.Get(nx, ny, nz);
                            if (blockId <= 0 || BlockCatalog.IsAcidResistant(blockId))
                                continue;
                            if (Random.value > CorrodeChance)
                                continue;

                            grid.Set(nx, ny, nz, 0);
                            LastCorroded.Add(new Corrosion { X = nx, Y = ny, Z = nz, BlockId = blockId });

                            _amount[x, y, z] -= 1;
                            if (_amount[x, y, z] <= 0)
                            {
                                _amount[x, y, z] = 0;
                                _id[x, y, z] = 0;
                            }

                            any = true;
                            break;          // 这一格酸这一 tick 只咬一口
                        }
                    }
                }
            }
            return any;
        }

        static bool Step(Grid grid)
        {
            bool changed = false;

            // 从下往上扫：先把能落下去的都落下去，落不下去的再往两边分
            for (int y = 0; y < _sy; y++)
            {
                for (int x = 0; x < _sx; x++)
                {
                    for (int z = 0; z < _sz; z++)
                    {
                        int a = _amount[x, y, z];
                        if (a <= 0)
                            continue;
                        // 设置里关掉的流体停在原地，既不往下灌也不往两边分
                        if (!CanFlow(_id[x, y, z]))
                            continue;

                        // 1) 正下方不是方块：把水往下面灌，灌满后剩下的才留在这格。
                        //    这样上下叠着的几个 1/8 会自己并成一柱（3 个 1/8 就是 3/8 高），
                        //    而不是每层各留一片 1/8 的薄水。
                        if (y > 0 && grid.Get(x, y - 1, z) == 0)
                        {
                            int room = MaxAmount - _amount[x, y - 1, z];
                            if (room > 0)
                            {
                                int move = a < room ? a : room;
                                _amount[x, y - 1, z] += move;
                                _id[x, y - 1, z] = _id[x, y, z];
                                _amount[x, y, z] -= move;
                                if (_amount[x, y, z] <= 0)
                                {
                                    _amount[x, y, z] = 0;
                                    _id[x, y, z] = 0;
                                }
                                changed = true;
                                continue;
                            }
                        }

                        // 2) 横向只从「已经落到底」的水往外铺：下方是方块、或者已经是最底层。
                        //    这样叠着的水只有最底那一层会往旁边散，上面几层靠往下落来补。
                        bool resting = (y == 0) || grid.Get(x, y - 1, z) != 0;
                        if (!resting)
                            continue;

                        // 3) 吸附：邻居最多涨到本格的一半。挑最少、且比一半还少的那个邻居，
                        //    一个 tick 只给 1 份 —— 水是慢慢渗开的，不是一下摊平。
                        //    1 份的水一半是 0，谁都满足不了，所以边上的薄水就停在那儿了。
                        int half = a / 2;
                        if (half <= 0)
                            continue;

                        int bestX = -1, bestZ = -1, best = half;
                        for (int k = 0; k < 4; k++)
                        {
                            int nx = x + (k == 0 ? -1 : k == 1 ? 1 : 0);
                            int nz = z + (k == 2 ? -1 : k == 3 ? 1 : 0);
                            if (!InBounds(nx, y, nz))
                                continue;
                            int cell = grid.Get(nx, y, nz);
                            if (cell != 0 && cell != _id[x, y, z])
                                continue;   // 那边是方块，进不去
                            int na = _amount[nx, y, nz];
                            if (na < best)
                            {
                                best = na;
                                bestX = nx;
                                bestZ = nz;
                            }
                        }

                        if (bestX >= 0)
                        {
                            _amount[bestX, y, bestZ] += 1;
                            _id[bestX, y, bestZ] = _id[x, y, z];
                            _amount[x, y, z] = a - 1;
                            if (_amount[x, y, z] <= 0)
                            {
                                _amount[x, y, z] = 0;
                                _id[x, y, z] = 0;
                            }
                            changed = true;
                        }
                    }
                }
            }

            return changed;
        }

        /// <summary>
        /// 方块落定在某一格：水不占格子，方块落下来就直接占住这一格，
        /// 原来那格水被搬到上方去 —— 先和正上方原有的水合成一滴，装满一格再往上一格；
        /// 上面全满才试四个侧面，都满才丢掉。
        /// </summary>
        public static void OnSolidPlaced(Grid grid, int x, int y, int z)
        {
            Ensure(grid);
            if (!InBounds(x, y, z)) return;

            if (_amount[x, y, z] > 0)
            {
                int a = _amount[x, y, z];
                int ftype = _id[x, y, z];
                _amount[x, y, z] = 0;
                _id[x, y, z] = 0;

                // 把这一格的水往上搬：和上方原本的水合成一滴（一格最多 8 份），
                // 装满一格就再往上找一格。竖着落下来的方块（I 形、转过的 L）自己占着上面几格，
                // 所以只认「网格里是空的」那格，等于把水送到方块堆的最上面。
                int left = a;
                for (int ty = y + 1; ty < _sy && left > 0; ty++)
                {
                    if (grid.Get(x, ty, z) != 0)
                        continue;
                    left = PushInto(grid, x, ty, z, ftype, left);
                }

                // 上面全满了，再试四个侧面
                if (left > 0)
                {
                    left = PushInto(grid, x + 1, y, z, ftype, left);
                    left = PushInto(grid, x - 1, y, z, ftype, left);
                    left = PushInto(grid, x, y, z + 1, ftype, left);
                    left = PushInto(grid, x, y, z - 1, ftype, left);
                }

                if (left > 0)
                    Debug.Log("[fluids] 方块压住水，四处都满了，丢掉 " + left + " 份: " + x + "," + y + "," + z);

            }
        }

        /// <summary>往那一格塞最多 a 份流体，返回还剩几份没塞进去。</summary>
        static int PushInto(Grid grid, int x, int y, int z, int id, int a)
        {
            if (a <= 0) return 0;
            if (!InBounds(x, y, z)) return a;
            int cell = grid.Get(x, y, z);
            if (cell != 0 && cell != id) return a;
            int room = MaxAmount - _amount[x, y, z];
            if (room <= 0) return a;

            int put = a < room ? a : room;
            _amount[x, y, z] += put;
            _id[x, y, z] = id;
            return a - put;
        }

        static int FindByName(string name)
        {
            var blocks = BlockCatalog.Blocks;
            for (int i = 0; i < blocks.Length; i++)
            {
                if (blocks[i].Name == name)
                    return i + 1;
            }
            return -1;
        }
    }
}
