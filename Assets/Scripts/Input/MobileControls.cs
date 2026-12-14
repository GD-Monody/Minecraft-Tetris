using UnityEngine;

namespace MinecraftTetris
{
    /// <summary>
    /// 手机上的操作层：左边一块拖动区移动方块，右边一组虚拟键做旋转和降落。
    ///
    /// 为什么不直接摆 IMGUI 按钮：Unity 只把**第一根手指**当鼠标喂给 IMGUI，第二根手指
    /// 它根本收不到。而俄罗斯方块最常用的操作恰恰是「按住方向的同时点一下旋转」——
    /// 用 GUI.Button 做，这个组合是一按就哑。所以这里自己读 Input.touches：
    ///
    /// - 每个手指进来先认领一个角色（某个按键 / 拖动区），之后一直归它，直到抬起；
    /// - 按键判定和绘制都用同一份 Rect，画在哪儿就只能点哪儿；
    /// - 按键可以有多个同时按着，互不干扰（这是 IMGUI 做不到的那部分）。
    ///
    /// 键位分两套（设置里选，默认初级）：
    /// - 初级：四键。左上/右上两个旋转键**循环**切换轴（面内 → 俯视 → 前后翻），
    ///   左下软降、右下硬降。
    /// - 高级：3x3 九宫格，正中留空，八个键各管一件事。
    /// 按键上一律画符号、不写文字；符号全是程序生成的贴图 —— 字体里没有这些形状，
    /// WebGL 又没有字体回退，缺字会直接画成空白。
    /// </summary>
    public class MobileControls : MonoBehaviour
    {
        /// <summary>一个键能做的事。</summary>
        enum Act
        {
            None,
            InL, InR,            // 面内旋转（绕屏幕法线）
            YawL, YawR,          // 俯视旋转（绕竖直轴）
            PitchUp, PitchDown,  // 往背面 / 往正面翻（绕水平轴）
            MoveL, MoveR,        // 左右平移
            MoveAway, MoveNear,  // 上下游：往远处 / 往近处
            Soft, Hard,
        }

        /// <summary>键位区槽位数（3x3，初级只用前四个）。</summary>
        const int GridSlots = 9;

        /// <summary>再加上「移动：十字键」那四颗（9 上 / 10 下 / 11 左 / 12 右）。</summary>
        const int Slots = 13;

        const int DirUp = 9, DirDown = 10, DirLeft = 11, DirRight = 12;

        /// <summary>软降按住后的连发间隔（秒）。松手就停。</summary>
        const float SoftRepeat = 0.055f;

        /// <summary>平移键按住后的连发间隔。比软降慢一点，不然一碰就滑出去好几格。</summary>
        const float MoveRepeat = 0.10f;

        /// <summary>平移键按下到第一次连发的等待（秒）。</summary>
        const float MoveFirstDelay = 0.22f;

        /// <summary>竖屏底部操作条占屏高的比例。</summary>
        public const float StripRatio = 0.18f;

        /// <summary>横屏时操作条占屏高的比例。横屏高度本来就少，再按 0.34 切会把场地压扁。</summary>
        public const float WideStripRatio = 0.23f;

        /// <summary>
        /// 拖动区攒够多远走一格（**拖动区自身**宽高的倍数，不是屏宽的）。
        /// 原来按屏宽算，横屏拖动区窄、同样距离换来的格数少，手感发涩。
        /// </summary>
        const float StepX = 0.18f;
        const float StepZ = 0.22f;

        public bool Visible = true;

        /// <summary>亮色主题。配色分支都走它，省得每处都写全名。</summary>
        static bool Light { get { return UiSkin.Current == UiSkin.Theme.Light; } }

        /// <summary>当前是不是暂停着。只影响那颗键上的字（暂停 / 继续）。</summary>
        public bool Paused;

        /// <summary>
        /// 这一局已经结束。按键照旧画出来（画面不重排），但一个都不接，
        /// 连右上角那颗也不响应 —— 结束面板上本来就有「再来一局」。
        /// </summary>
        public bool Over;

        /// <summary>暂停或结束：按键画着但不接输入。</summary>
        bool Locked { get { return Paused || Over; } }

        /// <summary>
        /// 场上实际深度（Bootstrap 每帧给）。0 = 还不知道，退回读设置值。
        /// 不能直接用 GameSettings.SizeZ：命令行 -size 会把运行时场地改掉，而设置值不变，
        /// 结果 z = 1 的局里还挂着俯视/前后翻那四个按不动的键。
        /// </summary>
        public int Depth;

        /// <summary>点了右上角的暂停键。</summary>
        public System.Action OnPause;

        readonly Rect[] _slot = new Rect[Slots];
        readonly Act[] _act = new Act[Slots];
        readonly int[] _finger = new int[Slots];
        readonly float[] _next = new float[Slots];
        readonly bool[] _enabled = new bool[Slots];

        int _rows = 2, _cols = 2;
        /// <summary>右边网格算出来的圆钮直径，左边的按键按它对齐大小。</summary>
        float _btnDia = 40f;
        Rect _pad;
        Rect _pauseRect;
        /// <summary>暂停键旁边那颗「撤销」（作弊关着时宽高为 0，不画不接）。</summary>
        Rect _undoRect;
        /// <summary>上一次算撤销键用的层次图折叠键矩形，变了才重排。</summary>
        Rect _lastTab;

        /// <summary>层俯视图（手机上那颗「层次图 / 收起」折叠键）。撤销键要贴着它摆。</summary>
        public LayerMap Layer;

        /// <summary>现在能不能撤（作弊开着、有上一步）。由 Bootstrap 注入。</summary>
        public System.Func<bool> CanUndo;
        /// <summary>点了「撤销」。</summary>
        public System.Action OnUndoClick;
        float _stripH;

        int _padFinger = -1;
        Vector2 _padLast;
        Vector2 _mousePrev;
        float _accX, _accY;

        GUIStyle _labelStyle;
        GUIStyle _pauseStyle;
        int _styleSize = -1;
        int _lastW, _lastH;
        int _lastDepth = -1;
        int _lastLayout = -1;
        int _lastMove = -1;
        /// <summary>上一次排版时作弊开关的状态。它变了只需重算右上角，不用整屏重排。</summary>
        bool _lastCheat;
        int _styleTheme = -1;
        bool _styleWide;

        InputState _out;

        /// <summary>控制条的高度（像素）。相机用它算可视区。</summary>
        public float StripHeight { get { return _stripH; } }

        /// <summary>
        /// 暂停键的矩形（GUI 坐标）。层次图旁边那颗「只亮 z 面」按钮要跟它同一行、贴在它左边。
        /// </summary>
        public Rect PauseRect { get { return _pauseRect; } }

        /// <summary>
        /// 控制区的最上沿（像素 y）。上方的面板（俯视图）按它收尾，别压在按键上。
        /// 竖屏是底部通栏的顶边，横屏是右下角那堆按键的顶边。
        /// </summary>
        public float ContentBottom { get; private set; }

        void Awake()
        {
            for (int i = 0; i < Slots; i++)
                _finger[i] = -1;
            Layout();
            for (int i=0;i<Slots;i++) Cap((Act)i,Light);
        }

        void Update()
        {
            if (Screen.width != _lastW || Screen.height != _lastH || CurrentDepth != _lastDepth
                || KeyLayout != _lastLayout || GameSettings.MoveStyle != _lastMove)
                Layout();

            // 作弊开关单独处理：只重算右上角那两块，不动按键布局（正在按的手指不能被踢掉）
            if (GameSettings.CheatUndo != _lastCheat)
            {
                _lastCheat = GameSettings.CheatUndo;
                LayoutTopKeys();
            }

            // 层次图折叠键的位置是它自己 OnGUI 里算的（横屏左上、竖屏右边一条），
            // 撤销键贴着它摆，所以它一变就得跟着挪 —— 否则横屏下两颗键会叠在一起。
            if (Layer != null)
            {
                Rect tab = Layer.TabRect;
                if (tab != _lastTab)
                {
                    _lastTab = tab;
                    LayoutTopKeys();
                }
            }

            _out = default(InputState);

            if (!Visible)
            {
                ReleaseAll();
                return;
            }

            TickTouches();

            if (Locked)
                return;

            // 软降按住连发：按下那一帧已经发过一次，之后靠这里续
            float now = Time.unscaledTime;
            for (int i = 0; i < Slots; i++)
            {
                if (!_enabled[i] || _finger[i] < 0)
                    continue;

                bool softKey = _act[i] == Act.Soft;
                if (!softKey && !IsRepeatAct(_act[i]))
                    continue;

                while (now >= _next[i])
                {
                    if (softKey)
                    {
                        _out.SoftDrop = true;
                        _next[i] += SoftRepeat;
                    }
                    else
                    {
                        Fire(i);
                        _next[i] += MoveRepeat;
                    }
                }
            }
        }

        // ── 键位表 ────────────────────────────────────────────────────────

        /// <summary>0 = 初级（四键），1 = 高级（九键，正中留空）。</summary>
        static int KeyLayout { get { return GameSettings.KeyLayout; } }

        /// <summary>这一局画不画俯视 / 前后翻（z = 1 时转不过去，按了也是白按）。</summary>
        bool CanDepth { get { return CurrentDepth > 1; } }

        void BuildSlots()
        {
            for (int i = 0; i < Slots; i++)
            {
                _act[i] = Act.None;
                _enabled[i] = false;
            }

            BuildDpadSlots();

            _rows = 2;
            _cols = 2;

            if (KeyLayout == GameSettings.KeysBasic)
            {
                // 初级就是「按左就往左转、按右就往右转」，固定面内旋转。
                // 之前做过「每按一次轮换一根轴」，结果第二下开始就转到别的轴上去了，
                // 连转两下等于没转 —— 用户直接当成 bug 报了，撤掉。
                _act[0] = Act.InL;
                _act[1] = Act.InR;
                _act[2] = Act.Soft;
                _act[3] = Act.Hard;
                for (int i = 0; i < 4; i++)
                    _enabled[i] = true;
                return;
            }

            // 高级：按行优先摆进 3x3，正中（下标 4）空着。
            // 十字那四个位置（1/2/3/8）**功能仍是旋转**，只是图标画成箭头
            // （用户明确要求：图标换箭头，但别改动作）。
            _rows = 3;
            _cols = 3;
            _act[0] = Act.YawL;       // 1 俯视左（←）
            _act[1] = Act.PitchUp;    // 2 上翻（↑）
            _act[2] = Act.YawR;       // 3 俯视右（→）
            _act[3] = Act.InL;        // 4 面内左
            _act[4] = Act.None;       // 5（空）
            _act[5] = Act.InR;        // 6 面内右
            _act[6] = Act.Soft;       // 7 软降
            _act[7] = Act.PitchDown;  // 8 下翻（↓）
            _act[8] = Act.Hard;       // 9 硬降

            for (int i = 0; i < GridSlots; i++)
            {
                if (_act[i] == Act.None)
                    continue;
                // z = 1 时俯视和前后翻没有意义，画成灰的、不接输入
                _enabled[i] = IsDepthAct(_act[i]) ? CanDepth : true;
            }
        }

        /// <summary>「移动：十字键」时补上那四颗方向键（滑动模式下不出现）。</summary>
        void BuildDpadSlots()
        {
            bool on = GameSettings.MoveStyle == GameSettings.MoveDpad;
            _act[DirUp] = Act.MoveAway;
            _act[DirDown] = Act.MoveNear;
            _act[DirLeft] = Act.MoveL;
            _act[DirRight] = Act.MoveR;

            _enabled[DirUp] = on && CanDepth;   // 深度 1 没有前后可言
            _enabled[DirDown] = on && CanDepth;
            _enabled[DirLeft] = on;
            _enabled[DirRight] = on;
        }

        /// <summary>没有深度（z = 1）就做不了的动作：绕竖直轴转、前后翻、上下游。</summary>
        static bool IsDepthAct(Act a)
        {
            return a == Act.YawL || a == Act.YawR || a == Act.PitchUp || a == Act.PitchDown
                   || a == Act.MoveAway || a == Act.MoveNear;
        }

        /// <summary>按住会连发的动作：平移和软降。</summary>
        static bool IsRepeatAct(Act a)
        {
            return a == Act.MoveL || a == Act.MoveR || a == Act.MoveAway || a == Act.MoveNear;
        }

        /// <summary>某个动作当前占的槽位，没有就 -1。</summary>
        int SlotOf(Act a)
        {
            for (int i = 0; i < Slots; i++)
            {
                if (_act[i] == a && _enabled[i])
                    return i;
            }
            return -1;
        }

        /// <summary>场地深度：优先用 Bootstrap 传来的真实值，拿不到再看设置。</summary>
        int CurrentDepth
        {
            get { return Depth > 0 ? Depth : GameSettings.SizeZ; }
        }

        // ── 布局 ──────────────────────────────────────────────────────────

        void Layout()
        {
            _lastW = Screen.width;
            _lastH = Screen.height;
            _lastDepth = CurrentDepth;
            _lastLayout = KeyLayout;
            _lastMove = GameSettings.MoveStyle;
            _lastCheat = GameSettings.CheatUndo;

            BuildSlots();

            float w = Screen.width;
            float h = Screen.height;
            bool wide = w > h;
            bool basic = KeyLayout == GameSettings.KeysBasic;

            // 安全区：刘海、挖孔、手势条都在这儿让开。竖屏只看上下，横屏再看左右。
            Rect safe = Screen.safeArea;
            float safeBottom = Mathf.Max(0f, safe.y);
            float safeLeft = Mathf.Max(0f, safe.x);
            float safeRight = Mathf.Max(0f, w - (safe.x + safe.width));

            float pad = Mathf.Max(6f, w * 0.016f);

            // 暂停键 & 撤销键（Hud.MobilePauseSize 是唯一的尺寸来源）
            float ps = Hud.MobilePauseSize;
            float m = UiSkin.P(wide ? 6f : 8f);
            float topInset = Screen.height - (safe.y + safe.height);
            LayoutTopKeys();

            if (wide)
            {
                // 横屏不要底部通栏：横屏高度本来就紧张，一条通栏吃掉四分之一，
                // 场地被压成一条缝。改成左右分边 —— 左边拖动，右边按键。
                _stripH = 0f;

                float topY = Mathf.Max(topInset + ps + m, Hud.MobileBarHeight);
                float availH = Mathf.Max(1f, h - topY - safeBottom - pad);

                // 右边按键区：贴着右下角
                float btnW = (basic ? 0.20f : 0.26f) * w - pad;
                float btnLeft = w - safeRight - pad - btnW;
                float btnTop = topY + availH * (basic ? 0.52f : 0.40f);
                float btnH = Mathf.Max(1f, h - safeBottom - pad - btnTop);

                // 先排右边的网格 —— 它会算出「标准圆钮直径」，左边按这个尺寸对齐
                LayoutGrid(new Rect(btnLeft, btnTop, btnW, btnH), pad * 0.5f);

                // 左边：拖动区 / 十字键区。宽度按十字的实际占位倒推，
                // 免得圆钮放大之后挤出这块区域
                float d = _btnDia;
                float need = d * 2.95f;                       // 十字的外接边长（两臂 + 钮）
                float padW = Mathf.Clamp(Mathf.Max(w * 0.24f, need), 1f, w * 0.38f) - pad;
                float padH = Mathf.Clamp(Mathf.Max(availH * 0.58f, need), 1f, availH);
                _pad = new Rect(safeLeft + pad, topY + availH - padH, padW, padH);

                LayoutDpad();
                ContentBottom = btnTop;
                return;
            }

            // 竖屏：底部一条通栏，左边拖动、右边按钮。
            // 九键要摆 3 行，18% 的通栏只够每个键 33 像素，符号糊成一团；
            // 加高到 26%（相机取景按 ContentBottom 让位，不会压住方块）
            _stripH = Mathf.Clamp(h * (basic ? StripRatio : 0.26f), 1f, h * 0.5f);
            float top = h - _stripH;

            // 竖屏拖动区别占太宽：初级 0.40 时右边只剩 58%，四个键被压得比拖动框还小；
            // 高级 0.30 时十字键被挤到 30 像素，基本点不中。两边各让一步。
            float vPadW = (w - safeLeft - safeRight) * (basic ? 0.34f : 0.36f);
            _pad = new Rect(safeLeft + pad, top + pad,
                vPadW - pad * 1.5f, _stripH - pad * 2f - safeBottom);

            // 注意别和上面横屏分支的 btnLeft / btnW 重名，C# 会报 CS0136
            float keysLeft = _pad.xMax + pad;
            float keysW = w - safeRight - pad - keysLeft;

            // 四键 2x2、九键 3x3 都铺在通栏里，通栏高度已经按键位数调过
            LayoutGrid(new Rect(keysLeft, _pad.y, keysW, _pad.height), pad * 0.8f);
            LayoutDpad();
            ContentBottom = top;
        }

        /// <summary>
        /// 只算右上角那对「撤销 / 暂停」。单独抽出来是因为撤销键的存在与否跟着
        /// 设置里的作弊开关走：开关一拨，按钮就得当场出现或消失，不能等下一次
        /// 整屏重排 —— 以前整屏 Layout 只在尺寸 / 深度 / 键位变化时跑，玩家在
        /// 设置里关掉作弊再回游戏，那颗撤销键会一直挂在那儿。
        /// </summary>
        void LayoutTopKeys()
        {
            float w = Screen.width;
            bool wide = w > Screen.height;
            Rect safe = Screen.safeArea;
            float safeRight = Mathf.Max(0f, w - (safe.x + safe.width));
            float topInset = Screen.height - (safe.y + safe.height);
            float ps = Hud.MobilePauseSize;
            float m = UiSkin.P(wide ? 6f : 8f);

            _pauseRect = new Rect(w - safeRight - m - ps, topInset + m, ps, ps);

            // 「撤销」在横屏时贴到层次图折叠键下面，竖屏保持原来的位置。
            //
            // 横屏的冲突是：撤销原来挂在暂停键左边，而右上正好是层次图面板，展开后压住它。
            // 竖屏没有这个冲突 —— 折叠键是屏幕右边那条竖键、暂停键在右上角，撤销夹在
            // 暂停键左边的空档里本来就合适，硬塞到竖键下面反而挤。
            // 没有层次图（场地只有一层深、或用的是桌面键盘）时也退回老位置。
            float uw = Hud.MobileUndoWidth;
            Rect pill = Layer != null ? Layer.TabRect : new Rect(0f, 0f, 0f, 0f);
            if (uw <= 0f)
                _undoRect = new Rect(0f, 0f, 0f, 0f);
            else if (wide && pill.width > 0f)
                _undoRect = new Rect(pill.x, pill.yMax + m, pill.width, pill.height);
            else
                _undoRect = new Rect(_pauseRect.x - m - uw, _pauseRect.y, uw, ps);
        }

        /// <summary>把在用的槽位铺成 rows x cols 的网格。</summary>
        void LayoutGrid(Rect block, float gap)
        {
            float bw = (block.width - gap * (_cols - 1)) / _cols;
            float bh = (block.height - gap * (_rows - 1)) / _rows;
            // 左侧十字键以右侧键位的短边为基准
            _btnDia = Mathf.Min(bw, bh) * 0.94f;

            for (int i = 0; i < GridSlots; i++)
            {
                if (!_enabled[i])
                {
                    _finger[i] = -1;
                    continue;
                }
                int row = i / _cols;
                int col = i % _cols;
                _slot[i] = new Rect(block.x + col * (bw + gap), block.y + row * (bh + gap), bw, bh);
            }
        }

        /// <summary>十字移动键摆在拖动区正中：四个方向键，正中留空。</summary>
        void LayoutDpad()
        {
            if (GameSettings.MoveStyle != GameSettings.MoveDpad)
                return;

            bool wide = Screen.width > Screen.height;
            float m = Mathf.Min(_pad.width, _pad.height);

            // 横屏：和右边按键一样大（用户要求两边齐）；竖屏沿用原来那档，
            // 竖屏拖动区窄，直接用标准直径会顶出去。
            float side = wide ? _btnDia : m * 0.46f;
            float arm = wide ? side * 0.95f : m * 0.34f;

            if (wide && !CanDepth)
            {
                // 只有左右两颗（z = 1）：摆到左下角、并排，不再吊在左侧中间
                float gap = side * 0.30f;
                float y = _pad.yMax - side;
                _slot[DirLeft] = new Rect(_pad.x, y, side, side);
                _slot[DirRight] = new Rect(_pad.x + side + gap, y, side, side);
                return;
            }

            float cx = _pad.x + _pad.width * 0.5f;
            float cy = _pad.y + _pad.height * 0.5f;
            _slot[DirUp] = new Rect(cx - side * 0.5f, cy - arm - side * 0.5f, side, side);
            _slot[DirDown] = new Rect(cx - side * 0.5f, cy + arm - side * 0.5f, side, side);
            _slot[DirLeft] = new Rect(cx - arm - side * 0.5f, cy - side * 0.5f, side, side);
            _slot[DirRight] = new Rect(cx + arm - side * 0.5f, cy - side * 0.5f, side, side);
        }

        // ── 触摸 ──────────────────────────────────────────────────────────

        void TickTouches()
        {
            if (MobileMode.Forced && Input.touchCount == 0)
            {
                TickMouseAsFinger();
                return;
            }

            int n = Input.touchCount;
            for (int i = 0; i < n; i++)
            {
                Touch t = Input.GetTouch(i);
                Vector2 p = ToGui(t.position);

                if (t.phase == TouchPhase.Began)
                    Begin(t.fingerId, p);
                else if (t.phase == TouchPhase.Moved || t.phase == TouchPhase.Stationary)
                    Drag(t.fingerId, p);
                else if (t.phase == TouchPhase.Ended || t.phase == TouchPhase.Canceled)
                    End(t.fingerId);
            }
        }

        /// <summary>
        /// 电脑上用 -mobile 跑的时候把鼠标当一根手指：按下 = Began，拖动 = Moved，松开 = Ended。
        /// 真机上这一段不参与（touchCount 不为 0，或者根本不是 Forced）。
        /// </summary>
        void TickMouseAsFinger()
        {
            const int MouseFinger = 999;
            Vector2 p = ToGui(Input.mousePosition);

            if (Input.GetMouseButtonDown(0))
            {
                _mousePrev = p;
                Begin(MouseFinger, p);
            }
            else if (Input.GetMouseButton(0))
            {
                if (_mousePrev != p)
                {
                    Drag(MouseFinger, p);
                    _mousePrev = p;
                }
            }
            else if (Input.GetMouseButtonUp(0))
            {
                End(MouseFinger);
            }
        }

        void Begin(int finger, Vector2 p)
        {
            if (_undoRect.width > 0f && _undoRect.Contains(p))
            {
                // 和暂停键一样按下即响应；没得撤、或者暂停 / 结算锁着时点了不做事（键是灰的）
                if (!Locked && OnUndoClick != null && CanUndo != null && CanUndo())
                    OnUndoClick();
                return;
            }

            if (_pauseRect.Contains(p))
            {
                // 暂停键按下即响应：等抬手指再响应的话，手指划出去就点不动了
                if (!Over && OnPause != null)
                    OnPause();
                return;
            }

            if (Locked)
                return;   // 暂停 / 已结束：按键照旧画着（画面不重排），但不接输入

            // Keep the generous touch rectangles. At a shared corner, use
            // the nearest key, independent of which finger arrived first.
            int hit = -1;
            float nearest = float.PositiveInfinity;
            for (int i=0; i<Slots; i++)
            {
                if (!_enabled[i] || !_slot[i].Contains(p)) continue;
                float distance = (_slot[i].center-p).sqrMagnitude;
                if (distance>=nearest) continue;
                nearest = distance;
                hit = i;
            }
            if (hit>=0)
            {
                if (_finger[hit]>=0) return;
                _finger[hit] = finger;
                _pressUntil[hit] = Time.unscaledTime + .075f;
                _next[hit] = Time.unscaledTime
                    + (IsRepeatAct(_act[hit]) ? MoveFirstDelay : SoftRepeat);
                Fire(hit);
                return;
            }

            // 选了「移动：十字键」就只认按钮，拖动不再移动方块（两套方式是分开的）
            if (GameSettings.MoveStyle == GameSettings.MoveSwipe && _pad.Contains(p))
            {
                _padFinger = finger;
                _padLast = p;
                _accX = 0f;
                _accY = 0f;
            }
        }

        void Drag(int finger, Vector2 p)
        {
            if (finger != _padFinger || GameSettings.MoveStyle != GameSettings.MoveSwipe)
                return;

            float dx = p.x - _padLast.x;
            float dy = p.y - _padLast.y;   // GUI 坐标：往下是正，往上划 dy 为负
            _padLast = p;
            _accX += dx;
            // 取反之后「往上划 = 正数」。往上划是把方块往远处推：相机在 z 负半轴，
            // 远离镜头是 z 变大，对应的是 Down 那条指令（Up / Down 是按 z 减 / z 增定义的）。
            _accY -= dy;

            float stepX = Mathf.Max(8f, _pad.width * StepX);
            float stepZ = Mathf.Max(8f, _pad.height * StepZ);

            while (_accX >= stepX)
            {
                _out.Right = true;
                _accX -= stepX;
            }
            while (_accX <= -stepX)
            {
                _out.Left = true;
                _accX += stepX;
            }
            while (_accY >= stepZ)
            {
                _out.Down = true;          // 上划 → 远离镜头（z 变大）
                _accY -= stepZ;
            }
            while (_accY <= -stepZ)
            {
                _out.Up = true;            // 下划 → 靠近镜头（z 变小）
                _accY += stepZ;
            }
        }

        void End(int finger)
        {
            if (finger == _padFinger)
            {
                _padFinger = -1;
                _accX = 0f;
                _accY = 0f;
            }
            for (int i = 0; i < Slots; i++)
            {
                if (_finger[i] == finger)
                    _finger[i] = -1;
            }
        }

        void ReleaseAll()
        {
            _padFinger = -1;
            for (int i = 0; i < Slots; i++)
                _finger[i] = -1;
        }

        /// <summary>
        /// 按下某个槽位：发指令。初级那两个旋转键按完还要轮换一档
        /// （左：面内左 → 俯视左 → 上翻；右：面内右 → 俯视右 → 下翻）。
        /// </summary>
        void Fire(int slot)
        {
            switch (_act[slot])
            {
                case Act.InL: _out.RotateCCW = true; break;
                case Act.InR: _out.RotateCW = true; break;
                case Act.YawL: _out.RotateYawCCW = true; break;
                case Act.YawR: _out.RotateYawCW = true; break;
                case Act.PitchUp: _out.RotatePitchCW = true; break;
                case Act.PitchDown: _out.RotatePitchCCW = true; break;
                case Act.MoveL: _out.Left = true; break;
                case Act.MoveR: _out.Right = true; break;
                // 屏幕上「上」是把方块往远处推：InputState 里那是 Down（z 增大）
                case Act.MoveAway: _out.Down = true; break;
                case Act.MoveNear: _out.Up = true; break;
                case Act.Soft: _out.SoftDrop = true; break;
                case Act.Hard: _out.HardDrop = true; break;
            }

        }

        /// <summary>把这一帧的触屏操作交给玩法层。和键盘的输入按位或，两边同时生效。</summary>
        public InputState Read()
        {
            return _out;
        }

        /// <summary>这个手指是不是正按在控制区里（相机手势据此避让，免得转视角时把方块也拖走）。</summary>
        public bool Claims(int finger)
        {
            if (finger == _padFinger)
                return true;
            for (int i = 0; i < Slots; i++)
            {
                if (_finger[i] == finger)
                    return true;
            }
            return false;
        }

        static Vector2 ToGui(Vector2 screen)
        {
            return new Vector2(screen.x, Screen.height - screen.y);
        }

        // ── 绘制 ──────────────────────────────────────────────────────────

        void OnGUI()
        {
            long t0 = PerfCounters.Now;
            DrawControls();
            PerfCounters.CtlMs += PerfCounters.Ms(t0);
        }

        void DrawControls()
        {
            // 输入在 Read 中独立处理，固定坐标的触控图形不需要 Layout 或鼠标事件。
            if (!Visible || Event.current.type != EventType.Repaint)
                return;

            UiSkin.Apply();
            EnsureStyles();

            // 暂停时整条操作栏都不画：按钮收起来之后，那条底比背景亮一档，
            // 会在屏幕下方留下一块很显眼的矩形（竖屏截图里就是一条白白的大条）。
            // 只跳过绘制 —— 布局、相机让出的那一条都不动，否则取消暂停时场地会跳一下。
            if (!Paused)
            {
                Rect strip = new Rect(0f, Screen.height - _stripH, Screen.width, _stripH);
                if (_stripH>0)
                {
                    Fill(strip, UiSkin.StripFill);
                    Fill(new Rect(0f, strip.y, Screen.width, 1f), UiSkin.AccentSoft);
                }

                DrawPad();

                for (int i = 0; i < Slots; i++)
                {
                    if (_enabled[i])
                        DrawSlot(i);
                }

                // 结算界面按键照样画着，只是压暗
                if (Locked)
                    Fill(strip, UiSkin.FreezeOverlay);
            }

            DrawPause();
            DrawUndo();
        }

        // One small cached sprite per action and theme. The same sprite follows
        // the finger vertically, leaving hit testing and repeat timing untouched.
        const int CapSize = 40;
        static readonly Texture2D[,] Caps = new Texture2D[2, 13];
        readonly float[] _travel = new float[Slots];
        readonly float[] _pressUntil = new float[Slots];
        static Color Brand { get { return new Color(.39f,.92f,.59f); } }

        static Texture2D Cap(Act a, bool light)
        {
            int theme = light ? 1 : 0;
            var cached = Caps[theme,(int)a];
            if (cached != null) return cached;
            bool hard = a == Act.Hard;
            bool move = a >= Act.MoveL && a <= Act.MoveNear;
            bool roll = a == Act.InL || a == Act.InR;
            Color tint = hard ? new Color(1,.66f,.27f) :
                a == Act.Soft ? new Color(.36f,.81f,1) :
                roll ? new Color(1,.85f,.43f) : Brand;
            Color surface = light ? new Color(.98f,.99f,1) : new Color(.08f,.14f,.15f);
            Color face = hard ? tint : Color.Lerp(surface,tint,move ? .32f : a == Act.None ? .03f : .12f);
            Color rim = Color.Lerp(face,tint,.62f) * (light ? .68f : .88f);
            rim.a = 1;
            Color shadow = Color.Lerp(rim,new Color(.025f,.055f,.11f),.46f);
            Color ink = hard ? new Color(.25f,.115f,.035f) :
                light ? Color.Lerp(new Color(.025f,.065f,.15f),tint,.24f) : Color.Lerp(tint,Color.white,.46f);
            var px = new Color32[CapSize*CapSize];
            for (int y=0; y<CapSize; y++)
                for (int x=0; x<CapSize; x++)
                {
                    int dx = Mathf.Min(x,39-x);
                    int dy = Mathf.Min(y,39-y);
                    if (dx+dy<3) continue;
                    Color col = y>=35 ? shadow : rim;
                    int edge = Mathf.Min(y,35-y);
                    if (dx>=2 && edge>=2 && dx+edge>=3+1)
                    {
                        col = Color.Lerp(face,shadow,.075f*y/35);
                        if (y<=3 || x==2) col = Color.Lerp(col,Color.white,light ? .52f : .22f);
                        if (y>=32 || x==37) col = Color.Lerp(col,rim,.38f);
                    }
                    px[(39-y)*40+x] = col;
                }

            // Pixel strokes in top-left coordinates. Each path is rasterized only once.
            void Line(int x0,int y0,int x1,int y1)
            {
                int steps = Mathf.Max(Mathf.Abs(x1-x0),Mathf.Abs(y1-y0));
                for (int i=0;i<=steps;i++)
                {
                    int x = Mathf.RoundToInt(Mathf.Lerp(x0,x1,(float)i/steps));
                    int y = Mathf.RoundToInt(Mathf.Lerp(y0,y1,(float)i/steps));
                    for (int v=-1;v<=2;v++)
                        for (int u=-1;u<=2;u++)
                            px[(39-y-v)*40+x+u] = ink;
                }
            }
            if (move || a==Act.PitchUp || a==Act.PitchDown || a==Act.YawL || a==Act.YawR)
            {
                bool vert = a==Act.MoveAway || a==Act.MoveNear || a==Act.PitchUp || a==Act.PitchDown;
                int sign = a==Act.MoveL || a==Act.MoveAway || a==Act.YawL || a==Act.PitchUp ? -1 : 1;
                void Axis(int x,int y,int u,int v)
                {
                    if (vert) Line(19+y,17+x*sign,19+v,17+u*sign);
                    else Line(19+x*sign,17+y,19+u*sign,17+v);
                }
                if (move) Axis(-9,0,8,0);
                else
                {
                    Axis(-9,6,-9,1);
                    Axis(-9,1,-5,-3);
                    Axis(-5,-3,9,-3);
                }
                int h = move ? 0 : -3;
                Axis(9,h,3,h-6);
                Axis(9,h,3,h+6);
            }
            else if (roll)
            {
                int X(int x) => a==Act.InL ? x : 38-x;
                Line(X(10),15,X(16),9);
                Line(X(16),9,X(24),9);
                Line(X(24),9,X(29),14);
                Line(X(29),14,X(29),21);
                Line(X(29),21,X(24),26);
                Line(X(24),26,X(16),26);
                Line(X(10),9,X(10),16);
                Line(X(10),16,X(17),16);
            }
            else if (a==Act.Soft || hard)
            {
                void Chevron(int y)
                {
                    Line(10,y,19,y+7);
                    Line(19,y+7,28,y);
                }
                if (hard) { Chevron(8); Chevron(17); Line(10,29,28,29); }
                else { Line(9,10,29,10); Line(9,10,19,25); Line(29,10,19,25); }
            }
            var tex = new Texture2D(40,40,TextureFormat.RGBA32,false)
                { name="Touch "+a, filterMode=FilterMode.Point, wrapMode=TextureWrapMode.Clamp,
                  hideFlags=HideFlags.HideAndDontSave };
            tex.SetPixels32(px);
            tex.Apply(false,!Application.isEditor);
            return Caps[theme,(int)a] = tex;
        }

        void DrawPad()
        {
            if (GameSettings.MoveStyle == GameSettings.MoveDpad) return;
            bool active = _padFinger >= 0;
            float d = Mathf.Min(_pad.width,_pad.height);
            Color ink = Light ? new Color(.1f,.31f,.43f) : Brand;
            var old = GUI.color;
            GUI.color = new Color(1,1,1,active ? .94f : .74f);
            GUI.DrawTexture(_pad,Cap(Act.None,Light));
            GUI.color = old;
            Vector2 c = _pad.center;
            float s = Mathf.Max(1,Mathf.Round(d*.027f));
            ink.a = active ? .85f : .5f;
            for (int i=-2; i<=2; i++)
            {
                float reach = d*.285f-Mathf.Abs(i)*s;
                for (int sign=-1;sign<=1;sign+=2)
                {
                    Fill(new Rect(c.x+sign*reach-s*.5f,c.y+(i-.5f)*s,s,s),ink);
                    if (CanDepth) Fill(new Rect(c.x+(i-.5f)*s,c.y+sign*reach-s*.5f,s,s),ink);
                }
            }
            Vector2 pos = active ? c+Vector2.ClampMagnitude(_padLast-c,d*.34f) : c;
            Fill(new Rect(pos.x-2*s,pos.y-2*s,4*s,4*s),ink);
        }

        void DrawSlot(int i)
        {
            bool held = _finger[i]>=0 || Time.unscaledTime<_pressUntil[i];
            float k = _travel[i] = Mathf.MoveTowards(_travel[i],held ? 1 : 0,
                Time.unscaledDeltaTime*(held ? 25 : 10));
            Rect cell = _slot[i];
            if (i>=GridSlots && _enabled[DirUp])
            {
                // A square cap must fit between adjacent arms of the cross.
                Vector2 arm = cell.center-_pad.center;
                Vector2 center = _pad.center+arm*1.03f;
                float side = Mathf.Min(cell.width,Mathf.Max(Mathf.Abs(arm.x),Mathf.Abs(arm.y))*.99f);
                cell = new Rect(center.x-side*.5f,center.y-side*.5f,side,side);
            }
            float d = Mathf.Min(cell.width,cell.height)*.96f;
            float h = d*(1-.085f*k);
            float w = Mathf.Min(cell.width*.96f,d*1.15f)*(1-.025f*k);
            var box = new Rect(Mathf.Round(cell.center.x-w*.5f),Mathf.Round(cell.center.y+d*.5f-h),
                Mathf.Round(w),Mathf.Round(h));
            Color old = GUI.color;
            GUI.color = Color.Lerp(old,new Color(.74f,.9f,1),k);
            GUI.DrawTexture(box,Cap(_act[i],Light));
            GUI.color = old;
        }

        void TopKey(Rect r,string label,bool enabled,bool lit)
        {
            Color old = GUI.color;
            GUI.color = new Color(1,1,1,enabled ? 1 : .48f);
            GUI.DrawTexture(r,Cap(Act.None,Light));
            if (lit) Fill(new Rect(r.x+r.width*.22f,r.y+r.height*.75f,r.width*.56f,r.height*.05f),Brand);
            r.y -= r.height*.045f;
            GUI.Label(r,label,_pauseStyle);
            GUI.color = old;
        }

        void DrawUndo()
        {
            if (_undoRect.width<=0) return;
            TopKey(_undoRect,"撤销",CanUndo!=null && CanUndo() && !Locked,false);
        }

        void DrawPause()
        {
            TopKey(_pauseRect,Paused ? "继续" : "暂停",true,Paused);
        }


        void EnsureStyles()
        {
            bool wide = Screen.width > Screen.height;
            int size = Mathf.RoundToInt(Mathf.Clamp(_pad.height * 0.11f, 13f, 30f));
            if (_labelStyle != null && size == _styleSize && _styleTheme == (int)UiSkin.Current
                && _styleWide == wide)
                return;

            _styleSize = size;
            _styleTheme = (int)UiSkin.Current;
            _styleWide = wide;

            _labelStyle = new GUIStyle(GUI.skin.label);
            _labelStyle.font = UiSkin.Font;
            _labelStyle.fontSize = size;
            _labelStyle.alignment = TextAnchor.MiddleCenter;

            // 暂停键上的「暂停 / 继续」、撤销键上的「撤销」：字号统一取 Hud.MobileKeyFontSize，
            // 免得和层次图那几颗键各画各的
            _pauseStyle = new GUIStyle(_labelStyle);
            _pauseStyle.fontSize = Hud.MobileKeyFontSize;
            _pauseStyle.normal.textColor = Light
                ? new Color(0.10f, 0.12f, 0.16f, 0.95f)
                : new Color(0.88f, 0.94f, 1f, 0.95f);
        }

        static void Fill(Rect r, Color c)
        {
            Color old = GUI.color;
            GUI.color = c;
            GUI.DrawTexture(r, Texture2D.whiteTexture);
            GUI.color = old;
        }
    }
}
