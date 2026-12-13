using UnityEngine;

namespace MinecraftTetris
{
    /// <summary>
    /// 全局设置：场地尺寸与消除模式（都存 PlayerPrefs）。
    /// </summary>
    public static class GameSettings
    {
        const string SizeXKey = "size.x";
        const string SizeYKey = "size.y";
        const string SizeZKey = "size.z";
        const string ElimModeKey = "elim.mode";
        const string FallSpeedKey = "fall.speed";
        const string MusicVolumeKey = "music.volume";
        const string GhostKey = "ghost.piece";
        const string KeyLayoutKey = "keys.layout";
        const string MoveStyleKey = "move.style";
        const string CheatUndoKey = "cheat.undo";

        public const int MinSizeX = 5;
        public const int MaxSizeX = 20;
        public const int MinSizeY = 10;
        public const int MaxSizeY = 40;
        public const int MinSizeZ = 1;
        public const int MaxSizeZ = 10;

        /// <summary>行消：每个 (y, z) 的 x 方向一行填满就消。</summary>
        public const int ElimRows = 0;
        /// <summary>层消：整个 x × z 平面填满才消。</summary>
        public const int ElimLayer = 1;

        /// <summary>
        /// 下限取 0.01 而不是 0：0 意味着永远掉不下来，没意义；(0, 2] 里最小的两位小数就是 0.01。
        /// </summary>
        public const float MinFallSpeed = 0.01f;
        /// <summary>上限 2 倍速（0.4 秒一格）。</summary>
        public const float MaxFallSpeed = 2f;
        public const float DefaultFallSpeed = 1f;

        public static int SizeX
        {
            get { return Mathf.Clamp(PlayerPrefs.GetInt(SizeXKey, 10), MinSizeX, MaxSizeX); }
        }

        public static int SizeY
        {
            get { return Mathf.Clamp(PlayerPrefs.GetInt(SizeYKey, 20), MinSizeY, MaxSizeY); }
        }

        public static int SizeZ
        {
            get { return Mathf.Clamp(PlayerPrefs.GetInt(SizeZKey, 1), MinSizeZ, MaxSizeZ); }
        }

        public static int ElimMode
        {
            get { return ResolveElimMode(SizeZ, PlayerPrefs.GetInt(ElimModeKey, ElimRows)); }
        }

        /// <summary>
        /// 按深度定下真正生效的消除模式：z = 1 时一层就是一行，层消和行消在这里完全等价，
        /// 一律按行消处理，免得界面上写着「层消」实际干的是行消的事。
        /// 抽成纯函数是为了自检能直接验，不用去动玩家存档。
        /// </summary>
        public static int ResolveElimMode(int sizeZ, int stored)
        {
            if (sizeZ <= 1)
                return ElimRows;
            return Mathf.Clamp(stored, ElimRows, ElimLayer);
        }

        /// <summary>当前尺寸能不能选层消（深度 1 只能行消）。设置页据此把按钮置灰。</summary>
        public static bool CanUseLayerMode
        {
            get { return SizeZ > 1; }
        }

        /// <summary>
        /// 作弊：允许撤销上一步放置。
        ///
        /// 默认关 —— 它会把整张网格回滚到上一次落定之前，属于破坏平衡的功能，
        /// 只给「摆错了想反悔」的场合用。开着的时候暂停键左边会多一颗「撤销」。
        /// </summary>
        public static bool CheatUndo
        {
            get { return PlayerPrefs.GetInt(CheatUndoKey, 0) != 0; }
            set
            {
                PlayerPrefs.SetInt(CheatUndoKey, value ? 1 : 0);
                PlayerPrefs.Save();
            }
        }

        /// <summary>
        /// 下落速度倍率，范围 (0, 2]，两位小数。1 = 标准（0.8 秒一格），越大掉得越快。
        /// 3D 场地要前后看落点，1 倍速经常来不及，所以做成可调。
        /// </summary>
        public static float FallSpeed
        {
            get { return ClampFallSpeed(PlayerPrefs.GetFloat(FallSpeedKey, DefaultFallSpeed)); }
        }

        /// <summary>夹到 (0, 2] 上并四舍五入到两位小数。</summary>
        public static float ClampFallSpeed(float v)
        {
            if (float.IsNaN(v))
                return DefaultFallSpeed;
            v = Mathf.Clamp(v, MinFallSpeed, MaxFallSpeed);
            return Mathf.Round(v * 100f) / 100f;
        }

        /// <summary>
        /// 改下落速度。不清存档——它不影响已有局面的合法性，中途改了立刻生效就行。
        /// </summary>
        public static void SetFallSpeed(float v)
        {
            PlayerPrefs.SetFloat(FallSpeedKey, ClampFallSpeed(v));
            PlayerPrefs.Save();
        }

        /// <summary>背景音乐音量上限（1 = 满）。默认 0.45：音乐是垫底的，不能盖过放置音。</summary>
        public const float DefaultMusicVolume = 0.50f;

        /// <summary>背景音乐音量 0 ~ 1，0 = 关。两位小数。</summary>
        public static float MusicVolume
        {
            get { return ClampMusicVolume(PlayerPrefs.GetFloat(MusicVolumeKey, DefaultMusicVolume)); }
        }

        public static float ClampMusicVolume(float v)
        {
            if (float.IsNaN(v))
                return DefaultMusicVolume;
            v = Mathf.Clamp01(v);
            return Mathf.Round(v * 100f) / 100f;
        }

        /// <summary>改音乐音量。和下落速度一样不清存档——纯听感，和局面无关。</summary>
        public static void SetMusicVolume(float v)
        {
            PlayerPrefs.SetFloat(MusicVolumeKey, ClampMusicVolume(v));
            PlayerPrefs.Save();
        }

        /// <summary>
        /// 落点提示：下落时把「直接落下去会停在哪」用高亮方框标出来。
        /// 3D 场地里方块能往深处挪，光靠自己看很难估落点，所以默认开着。
        /// 觉得碍眼可以在设置里关掉，不影响任何玩法。
        /// </summary>
        /// <summary>手机移动方式：滑动 / 十字方向键。和键位布局是两件独立的事。</summary>
        public const int MoveSwipe = 0;
        public const int MoveDpad = 1;

        static int _moveOverride = -1;

        public static int MoveStyle
        {
            get
            {
                if (_moveOverride >= 0)
                    return _moveOverride;
                // 默认给十字键：新玩家进来就能看到四个方向键，比「拖一下才知道能拖」直观。
                // 老存档里已经存过 swipe 的照旧，不会被改掉。
                return PlayerPrefs.GetInt(MoveStyleKey, MoveDpad) == MoveDpad ? MoveDpad : MoveSwipe;
            }
        }

        public static void SetMoveStyle(int style)
        {
            PlayerPrefs.SetInt(MoveStyleKey, style == MoveDpad ? MoveDpad : MoveSwipe);
            PlayerPrefs.Save();
        }

        /// <summary>只影响本次运行（-move dpad|swipe 调试用）。</summary>
        public static void OverrideMoveStyle(int style)
        {
            _moveOverride = style == MoveDpad ? MoveDpad : MoveSwipe;
        }

        /// <summary>手机按键布局：初级四键 / 高级九键（3x3，正中留空）。默认初级。</summary>
        public const int KeysBasic = 0;
        public const int KeysAdvanced = 1;

        /// <summary>本次运行临时覆盖（-keys basic|advanced 调试用），-1 = 照存档。</summary>
        static int _layoutOverride = -1;

        public static int KeyLayout
        {
            get
            {
                if (_layoutOverride >= 0)
                    return _layoutOverride;
                return PlayerPrefs.GetInt(KeyLayoutKey, KeysBasic) == KeysAdvanced ? KeysAdvanced : KeysBasic;
            }
        }

        public static void SetKeyLayout(int layout)
        {
            PlayerPrefs.SetInt(KeyLayoutKey, layout == KeysAdvanced ? KeysAdvanced : KeysBasic);
            PlayerPrefs.Save();
        }

        /// <summary>只影响本次运行，不写存档（截图核对用，和 -theme 一个路子）。</summary>
        public static void OverrideKeyLayout(int layout)
        {
            _layoutOverride = layout == KeysAdvanced ? KeysAdvanced : KeysBasic;
        }

        public static bool GhostPiece
        {
            get { return PlayerPrefs.GetInt(GhostKey, 1) != 0; }
        }

        public static void SetGhostPiece(bool on)
        {
            PlayerPrefs.SetInt(GhostKey, on ? 1 : 0);
            PlayerPrefs.Save();
        }

        public static void SetSize(int x, int y, int z)
        {
            int cx = Mathf.Clamp(x, MinSizeX, MaxSizeX);
            int cy = Mathf.Clamp(y, MinSizeY, MaxSizeY);
            int cz = Mathf.Clamp(z, MinSizeZ, MaxSizeZ);
            PlayerPrefs.SetInt(SizeXKey, cx);
            PlayerPrefs.SetInt(SizeYKey, cy);
            PlayerPrefs.SetInt(SizeZKey, cz);
            // 深度缩到 1 就把消除模式一并落成行消。只靠 getter 兜着的话，
            // 存档里还留着「层消」，等玩家把深度再调大时会莫名其妙跳回层消。
            if (cz <= 1)
                PlayerPrefs.SetInt(ElimModeKey, ElimRows);
            PlayerPrefs.Save();
            // 尺寸变了，旧存档的格子数对不上，直接清掉
            GameSave.Clear();
        }

        public static void SetElimMode(int mode)
        {
            // 走一遍 Resolve：深度 1 时传进来的层消会被按行消存下，界面和存档不会对不上
            PlayerPrefs.SetInt(ElimModeKey, ResolveElimMode(SizeZ, mode));
            PlayerPrefs.Save();
            // 消除规则变了，旧存档里的局面按新规则继续容易出错，清掉
            GameSave.Clear();
        }

        // ---------- 特殊方块机制开关 ----------

        /// <summary>
        /// 特殊方块各机制的开关。默认全开。
        ///
        /// 关掉的含义是「这块砖不再按特殊规则动」，方块本身照常进池：
        /// TNT 关掉就成一块普通砖，沙子关掉就不下落，玻璃关掉就压不碎。
        /// 这样玩家想玩哪种规则自己挑，池子里也不会突然少一批方块。
        /// </summary>
        public enum MechKind
        {
            // 顺序就是设置页里的顺序，改这里要同步改 MechKeys / MechLabels / 图标表
            TntExplode = 0,
            /// <summary>岩浆 / 火焰挨着可燃方块就点着（原版接触点燃）。</summary>
            ContactIgnite = 1,
            /// <summary>沙类、混凝土粉末受重力下落（2026-11-30 合并成一个开关）。</summary>
            SandFall = 2,
            /// <summary>水会往低处和两边流。</summary>
            WaterFlow = 3,
            /// <summary>岩浆会流动（比水慢）。</summary>
            LavaFlow = 4,
            /// <summary>酸会流动，并且贴着方块就一点一点把它吃掉。</summary>
            AcidFlow = 5,
            /// <summary>燃料会流动（火会顺着液面蔓延）。</summary>
            FuelFlow = 6,
            StructureRestore = 7,
            BedrockAnchor = 8,
            BlastProof = 9,
            GlassCrush = 10,
            SnowMelt = 11,
            FireBurn = 12,
        }

        public const int MechCount = 13;

        static readonly string[] MechKeys =
        {
            "mech.tnt", "mech.ignite", "mech.sand", "mech.water",
            "mech.lava", "mech.acid", "mech.fuel", "mech.structure", "mech.bedrock",
            "mech.blastproof", "mech.glass", "mech.melt", "mech.fire",
        };

        static readonly string[] MechLabels =
        {
            "炸药爆炸", "接触点火", "重力方块下落", "水会流动",
            "岩浆会流动", "酸会流动", "燃料会流动", "结构方块还原", "锚点钉住不动",
            "防爆方块炸不掉", "玻璃被压碎", "雪与冰遇岩浆融化", "易燃物会着火",
        };

        public static string MechLabel(MechKind kind)
        {
            int i = (int)kind;
            return i >= 0 && i < MechLabels.Length ? MechLabels[i] : "";
        }

        // 机制开关的内存缓存。这些 getter 在每帧的 Tick 路径上被读十几次
        // （Fluids/Fire/Melt/Tnt/Gravity 各自问一遍），PlayerPrefs.GetInt 在安卓上
        // 每次都要过一遍 JNI 查 map，90fps 下叠起来是白烧的 CPU。
        // 所有写入都走 SetMech / SetAllMech（全项目没有绕过它们直接写 mech.* 的地方），
        // 写时同步缓存即可；-1 = 还没读过，第一次读时落到 PlayerPrefs。
        static readonly int[] _mechCache = new int[MechKeys.Length];
        static bool _mechCacheInit;

        public static bool Mech(MechKind kind)
        {
            int i = (int)kind;
            if (i < 0 || i >= MechKeys.Length)
                return true;
            if (!_mechCacheInit)
            {
                for (int k = 0; k < MechKeys.Length; k++)
                    _mechCache[k] = PlayerPrefs.GetInt(MechKeys[k], 0);
                _mechCacheInit = true;
            }
            // 默认关：新玩家进来就是纯俄罗斯方块，机制留到「设置 → 玩法」里自己开。
            // 老玩家存过 1 的（键存在）照旧按存的走。
            return _mechCache[i] != 0;
        }

        /// <summary>
        /// 一次性把机制全部关掉（老存档迁移用）。
        ///
        /// 默认值从「全开」改成「全关」只影响新装的机器 —— 老机器上每个键都存过 1，
        /// 读的时候走存档，改了默认值它们还是开着。新手教程要在纯俄罗斯方块的状态下
        /// 讲基础玩法，所以这里刷一次，之后玩家自己开的就留在存档里不再动。
        /// </summary>
        public static void MigrateMechOffOnce()
        {
            const string key = "mech.defaultOff.v1";
            if (PlayerPrefs.GetInt(key, 0) != 0)
                return;
            PlayerPrefs.SetInt(key, 1);
            SetAllMech(false);
            PlayerPrefs.Save();
        }

        /// <summary>十六项是不是全开着（一键开关按钮靠它决定显示「一键开启」还是「一键关闭」）。</summary>
        public static bool AllMechOn()
        {
            for (int i = 0; i < MechCount; i++)
                if (!Mech((MechKind)i))
                    return false;
            return true;
        }

        /// <summary>
        /// 一键全开 / 全关。
        /// 不循环调 SetMech：那个每调一次就 PlayerPrefs.Save() 一次，十四次就是十四次落盘。
        /// </summary>
        public static void SetAllMech(bool on)
        {
            for (int i = 0; i < MechKeys.Length; i++)
            {
                PlayerPrefs.SetInt(MechKeys[i], on ? 1 : 0);
                _mechCache[i] = on ? 1 : 0;
            }
            _mechCacheInit = true;
            PlayerPrefs.Save();
        }

        public static void SetMech(MechKind kind, bool on)
        {
            int i = (int)kind;
            if (i < 0 || i >= MechKeys.Length)
                return;
            PlayerPrefs.SetInt(MechKeys[i], on ? 1 : 0);
            _mechCache[i] = on ? 1 : 0;
            _mechCacheInit = true;
            PlayerPrefs.Save();
            // 机制开关不影响已经摆好的局面，也不影响池子里有什么，所以不清存档、不重建池
        }

        public static bool TntExplodes { get { return Mech(MechKind.TntExplode); } }
        public static bool ContactIgnites { get { return Mech(MechKind.ContactIgnite); } }
        public static bool SandFalls { get { return Mech(MechKind.SandFall); } }
        /// <summary>
        /// 混凝土粉末和沙类是同一个开关（2026-11-30 合并）。
        /// 保留这个属性名，调用方（Gravity / 自检）不用改写法，
        /// 但存储上只有 mech.sand 一个键了。
        /// </summary>
        public static bool ConcreteFalls { get { return SandFalls; } }
        public static bool WaterFlows { get { return Mech(MechKind.WaterFlow); } }
        public static bool LavaFlows { get { return Mech(MechKind.LavaFlow); } }
        public static bool StructureRestores { get { return Mech(MechKind.StructureRestore); } }
        public static bool BedrockAnchors { get { return Mech(MechKind.BedrockAnchor); } }
        public static bool BlastProofOn { get { return Mech(MechKind.BlastProof); } }
        public static bool GlassCrushes { get { return Mech(MechKind.GlassCrush); } }
        public static bool SnowMelts { get { return Mech(MechKind.SnowMelt); } }
        public static bool FireBurns { get { return Mech(MechKind.FireBurn); } }
        /// <summary>酸会流动、也会腐蚀（两件事绑在一个开关上：不流动的酸也啃不到东西）。</summary>
        public static bool AcidFlows { get { return Mech(MechKind.AcidFlow); } }
        public static bool FuelFlows { get { return Mech(MechKind.FuelFlow); } }
    }
}
