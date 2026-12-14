using System;
using System.Collections.Generic;
using UnityEngine;

namespace MinecraftTetris
{
    /// <summary>
    /// 新手教程。
    ///
    /// 第一次进游戏先问一句「游戏小白还是游戏达人」：达人直接跳过，小白走一遍完整流程。
    /// 教学方式是**遮罩挖洞 + 说明面板**：把要讲的那块界面亮出来，其余压暗，
    /// 底部（或顶部）给一块说明板；需要玩家动手的步骤不给按钮，等他真的做到那件事
    /// （开始游戏、打开游戏规则、把 z 调到 2…）就自动进下一步。
    ///
    /// 为什么进度存 PlayerPrefs 而不是字段：场地尺寸点「应用」会重载场景，
    /// 组件会被重建，只有 PlayerPrefs 能跨过去（静态字段在下一次编辑器重编译时也会丢）。
    ///
    /// 调试参数：-tutorial 强制重新问一遍；-tutostep N 直接跳到第 N 步（截图核对用）。
    /// </summary>
    public class Tutorial : MonoBehaviour
    {
        /// <summary>开场动画结束之后再等这么久，让画面静一下再弹问句。</summary>
        const float AskSettleDelay = 0.35f;

        /// <summary>问句面板的入场用时（从下往上推 + 淡入）。</summary>
        const float AskEnterTime = 0.42f;

        const string PrefAsked = "tutorial.asked";
        const string PrefDone = "tutorial.done";
        const string PrefStep = "tutorial.step";

        /// <summary>一步：说什么、亮哪块、什么时候算完成。</summary>
        class Step
        {
            public string Title;
            public string Body;

            /// <summary>
            /// 按当前画面现算正文（手机竖屏 / 横屏文案不同时用）。
            /// 不能在建步骤时判断朝向：BuildSteps 跑在 Start 里，那时 -window 还没生效，
            /// Screen 还是默认尺寸，判断出来一律是横屏。
            /// </summary>
            public System.Func<string> BodyOf;
            /// <summary>高亮的矩形（GUI 坐标）；返回零矩形表示不挖洞、整屏压暗。</summary>
            public Func<Rect> Hole;
            /// <summary>满足就自动进下一步；null 表示只能点按钮。</summary>
            public Func<bool> Auto;
            /// <summary>进入这一步时要做的事（比如自动暂停、切页面）。</summary>
            public Action Enter;
            /// <summary>
            /// 说明板强制放底部。默认是「挡住高亮就翻到顶部」，但按键设置页的要切的那个
            /// 「初级 / 高级」在最上面，面板压上去就没法操作了，这种步骤单独指定。
            /// </summary>
            public bool PanelBottom;
            /// <summary>说明板贴屏幕左上角（讲整页时用：放中间会压住页面标题和页签）。</summary>
            public bool PanelCorner;
            /// <summary>
            /// 贴页面**最底边**，不让开底部那行按钮。创意工坊页内容长，
            /// 让开 80px 会把说明板顶到三维建造台上面去。
            /// </summary>
            public bool BottomEdge;
            /// <summary>紧凑版说明板：字号、内边距、按钮都矮一档，少挡点内容。</summary>
            public bool Compact;
            /// <summary>这一步不给「上一步」——前面那块屏幕已经回不去了（比如从游戏退回主界面之后）。</summary>
            public bool NoBack;
            /// <summary>说明板上除了「下一步」之外的自定义动作（比如「退出到主界面」）。</summary>
            public Action Action;
            public string ActionLabel;
            /// <summary>
            /// 这一步允许点击的按钮文字。null = 什么都不许点（默认把界面锁死，防止穿帮）；
            /// 只有需要玩家自己操作的按钮才放进白名单。
            /// </summary>
            public string[] Allow;
            /// <summary>
            /// 允许「返回」。只给带子页面的那几组用：音乐页点进「音乐音量」之后，
            /// 返回得能退回音乐页（还在同一步的讲解范围里，不会穿帮）。
            /// 其它页面返回会跳到别的页，仍然锁着。
            /// </summary>
            public bool AllowBack;
            public string Button = "下一步";
        }

        Bootstrap _game;
        TitleScreen _title;
        Hud _hud;
        MobileControls _mobile;
        LayerMap _layerMap;

        readonly List<Step> _steps = new List<Step>();
        bool _asking;
        bool _running;

        /// <summary>
        /// 「是要先问小白 / 达人」，但还在等开场动画（开屏 + 标题页砸字 + 按钮弹完）。
        /// 以前 Start 里直接 _asking = true，手机上开屏还没播完，遮罩和问句就压在动画上了。
        /// </summary>
        bool _askPending;

        /// <summary>等待条件满足之后又过了多久（再留一点点呼吸时间）。</summary>
        float _askReadyT;

        /// <summary>挂起之后总共等了多久（用来判断「玩家是不是已经开局了」）。</summary>
        float _askPendingAge;

        /// <summary>
        /// 上次没走完的教程进度，等开场结束再恢复（-1 = 没有要恢复的）。
        ///
        /// 以前在 Start 里直接 EnterStep：教程的遮罩会立刻盖在开屏动画上面 ——
        /// 开屏的声音照播、画面却全黑；EnterStep 里的 Enter 还会当场把界面切走，
        /// 玩家看到的就是「每次启动都回到开始界面、设置全被重置」。
        /// </summary>
        int _resumeStep = -1;

        /// <summary>挂起的恢复等了多久（判「玩家是不是已经自己开局了」）。</summary>
        float _resumeAge;

        /// <summary>问句面板的入场动画计时（秒）：从下往上推、同时淡入。</summary>
        float _askAnim;
        int _step = -1;
        float _stepT;

        /// <summary>
        /// 进入这一步时自动条件就已经满足了（点「上一步」退回来的情况）。
        /// 这时候不要立刻往下跳，否则退回去的那一步会「弹」回来，看着像点不动。
        /// 等条件先变成不满足（玩家真的重做一遍），再放行。
        /// </summary>
        bool _autoWas;

        /// <summary>教程里点过「应用」（场地尺寸那一步）。</summary>
        bool _sizeApplied;

        /// <summary>
        /// 这一步进入时打开的是哪一页（-1 = 主界面）。
        /// 「返回」要不要锁，就看玩家是不是还停在这一页上：
        /// 还在 → 锁住（点回去会离开讲解范围）；已经点进子页 → 放行（退回上一层）。
        /// </summary>
        static int _enterPage = -1;

        GUIStyle _hStyle, _bStyle, _skipStyle, _optTitle, _optBody;
        GUIStyle _hintStyle, _toastStyle;
        bool _styles;
        float _guideScale;

        /// <summary>建样式时用的是哪个主题（切了主题要重建）。</summary>
        UiSkin.Theme _styleTheme;


        Rect _hole;
        bool _hasHole;

        public bool Running { get { return _asking || _running; } }

        /// <summary>当前步骤（给「按钮锁」查白名单用）。</summary>
        static Step _cur;

        /// <summary>
        /// 这个按钮现在能不能点。教程没跑 = 全放行；跑着的时候只有白名单里的能点，
        /// 其余一律锁死 —— 否则玩家能在教程讲 A 的时候跑去点「返回」，界面和文字就对不上了。
        /// </summary>
        /// <summary>
        /// 教程期间一律锁掉的「导航键」：点它们会离开当前页面，文字和界面对不上。
        /// 页面里的开关、滑条、页签都不在这个名单里 —— 那些让玩家随便点才是对的。
        /// </summary>
        static readonly string[] NavLabels =
        {
            "返回", "新手教程", "关闭", "继续游戏", "重新开始",
            "退出到主界面", "退出", "保存", "取消",
        };

        public static bool Allows(string label)
        {
            if (_cur == null)
                return true;

            // 步骤自己声明了白名单：只有名单里的能点（开始游戏 / 应用 / 键位：初级·高级）
            if (_cur.Allow != null)
            {
                for (int i = 0; i < _cur.Allow.Length; i++)
                    if (_cur.Allow[i] == label)
                        return true;
                return false;
            }

            // 「返回」单独判断：玩家已经点进子页（页面变了）才放行，
            // 让他在子页里能退回上一层；还停在这一步讲的那一页上就锁住。
            if (label == "返回")
            {
                if (_enterPage < 0 || _titleRef == null)
                    return false;
                return _titleRef.CurrentPage != _enterPage;
            }

            // 否则只挡导航键，页面里的控件照常能点
            for (int i = 0; i < NavLabels.Length; i++)
                if (NavLabels[i] == label)
                    return false;
            return true;
        }

        /// <summary>被锁的按钮被点了：弹一条提示，别让玩家以为自己点坏了。</summary>
        public static void NotifyLocked()
        {
            if (_instance == null)
                return;
            _instance.Toast("先按提示操作，这一步的其他按钮先别点");
        }

        static Tutorial _instance;

        /// <summary>标题页的静态引用：Allows 是静态方法，查「当前在哪一页」要用它。</summary>
        static TitleScreen _titleRef;

        string _toast;
        float _toastUntil;

        public void Bind(Bootstrap game, TitleScreen title, Hud hud,
            MobileControls mobile, LayerMap layerMap)
        {
            _game = game;
            _title = title;
            _titleRef = title;
            _hud = hud;
            _mobile = mobile;
            _layerMap = layerMap;
            BuildSteps();

            // -dumptuto：把步骤表打出来（核对每一步会切到哪个界面、能不能后退）
            if (System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-dumptuto") >= 0)
            {
                for (int i = 0; i < _steps.Count; i++)
                {
                    Step st = _steps[i];
                    Debug.Log("[tuto] " + i + " 「" + st.Title + "」"
                        + (st.Enter != null ? " enter" : " —")
                        + (st.Auto != null ? " auto" : " —")
                        + (st.NoBack ? " noback" : "")
                        + (st.PanelCorner ? " corner" : "")
                        + (st.Action != null ? " action=" + st.ActionLabel : ""));
                }
            }
        }

        void Start()
        {
            string[] argv = System.Environment.GetCommandLineArgs();

            // -notutorial：自动化截图 / 跑测试时别让教程挡着
            if (System.Array.IndexOf(argv, "-notutorial") >= 0)
            {
                PlayerPrefs.SetInt(PrefAsked, 1);
                PlayerPrefs.SetInt(PrefDone, 1);
                PlayerPrefs.Save();
                return;
            }

            // -tutorial：清掉标记，重新问一遍（自己调试 / 录屏用）
            // 网页版没有命令行，用 URL 上的 ?resettutorial=1 重置。
            // 参数特意叫得这么长：之前叫 tutorial=1，结果那一页每次刷新都会重置，
            // 玩家会以为「每次进来都问一遍」。
            bool reset = System.Array.IndexOf(argv, "-tutorial") >= 0;
            string url = Application.absoluteURL;
            if (!reset && !string.IsNullOrEmpty(url) && url.Contains("resettutorial=1"))
                reset = true;

            if (reset)
            {
                PlayerPrefs.DeleteKey(PrefAsked);
                PlayerPrefs.DeleteKey(PrefDone);
                PlayerPrefs.DeleteKey(PrefStep);
                PlayerPrefs.Save();
            }

            // -tutostep N：跳过询问，直接落到第 N 步（必须排在「首次询问」之前，
            // 否则新机器上问询分支直接 return，压根跳不过去）
            int at = System.Array.IndexOf(argv, "-tutostep");
            if (at >= 0 && at + 1 < argv.Length && int.TryParse(argv[at + 1], out int n))
            {
                _asking = false;
                _running = true;
                PlayerPrefs.SetInt(PrefAsked, 1);
                PlayerPrefs.SetInt(PrefDone, 0);
                int target = Mathf.Clamp(n, 0, _steps.Count - 1);
                // 把前面每一步的 Enter 依次跑一遍：不跑的话界面还停在初始状态
                // （比如第 7 步的规则页是第 6 步打开的），截图核对会以为界面错了
                for (int i = 0; i <= target; i++)
                {
                    if (i < target && _steps[i].Enter != null)
                        _steps[i].Enter();
                }
                EnterStep(target);
                return;
            }

            if (PlayerPrefs.GetInt(PrefAsked, 0) == 0)
            {
                // 不当场弹：先挂起，等开屏动画和标题页入场动画都放完再问（见 Update）
                _askPending = true;
                _askReadyT = 0f;
                return;
            }
            if (PlayerPrefs.GetInt(PrefDone, 0) != 0)
                return;

            int saved = PlayerPrefs.GetInt(PrefStep, -1);
            if (saved >= 0 && saved < _steps.Count)
            {
                // 不在这里立刻恢复：开屏动画期间标题页是藏着的，这时挂上遮罩就是
                // 「有声音没画面」，EnterStep 还会把界面切回那一步。先记下来，
                // 等标题页露面、入场动画播完再接着讲（见 TickResumePending）。
                _resumeStep = saved;
                _resumeAge = 0f;
            }
        }

        void Awake()
        {
            _instance = this;
        }

        /// <summary>
        /// 恢复上次没走完的教程。和首次询问一样，必须等开屏和标题页入场都结束：
        /// 开屏期间标题页是藏着的，那时候挂遮罩会盖住开屏（只有声音没有画面），
        /// EnterStep 还会当场把界面切到那一步，看起来像「界面被重置」。
        /// </summary>
        void TickResumePending()
        {
            _resumeAge += Time.unscaledDeltaTime;

            bool settled = _title != null && _title.Visible && _title.IntroSettled;
            if (!settled)
            {
                // 开场还没放完玩家就自己开了局：这条恢复作废，别再把他拽回教程。
                // 记成「已完成」，不然下次启动又会恢复一遍。
                if (_title != null && !_title.Visible && _resumeAge > 8f)
                {
                    _resumeStep = -1;
                    PlayerPrefs.SetInt(PrefDone, 1);
                    PlayerPrefs.DeleteKey(PrefStep);
                    PlayerPrefs.Save();
                }
                return;
            }

            int step = _resumeStep;
            _resumeStep = -1;
            _running = true;
            EnterStep(step);
        }

        /// <summary>问句要等开场动画播完，否则遮罩会压在开屏 / 标题砸字上。</summary>
        void TickAskPending()
        {
            _askPendingAge += Time.unscaledDeltaTime;

            // 标题页露面、并且入场动画播完才算「开场结束」。
            // 开屏动画期间标题页是藏着的（Show(false)），所以这里天然也会等它播完 ——
            // 不用再去问 Bootstrap 要开屏状态，两个分支的代码也就一致了。
            bool settled = _title != null && _title.Visible && _title.IntroSettled;

            if (!settled)
            {
                // 标题页迟迟不露面：多半是玩家已经点了「开始游戏」（标题页会被藏起来）。
                // 那就把这条询问作废，不然玩到一半退回主界面会被突然问一句。
                if (_title != null && !_title.Visible && _askPendingAge > 8f)
                {
                    _askPending = false;
                    PlayerPrefs.SetInt(PrefAsked, 1);
                    PlayerPrefs.Save();
                }
                _askReadyT = 0f;
                return;
            }

            _askReadyT += Time.unscaledDeltaTime;
            if (_askReadyT < AskSettleDelay)
                return;

            _askPending = false;
            _asking = true;
            _askAnim = 0f;
        }

        void Update()
        {
            // 教程期间暂停不弹「已暂停」那块面板：讲解时它盖住半个场地，
            // 而且四颗按钮都能点，玩家一按就穿帮
            if (_hud != null)
                _hud.HidePausePanel = Running;

            // 拖尾要在教程的遮罩之上：每帧先声明一次，HUD / 标题页那些早先的调用就都会让开，
            // 最后由本脚本 OnGUI 末尾的 DrawTop 统一画一遍（见 CursorTrail.DeferNextDraw）
            CursorTrail.DeferNextDraw(Running);

            // 挂起中的询问：等开场静下来再弹
            if (_askPending)
                TickAskPending();

            // 上次没走完的教程：同样等开场静下来再恢复
            if (_resumeStep >= 0)
                TickResumePending();

            if (!Running)
            {
                TutorialBlocker.ClearRects();   // 教程结束 / 没在跑：别留着挡板吃点击
                return;
            }

            if (_asking)
                _askAnim += Time.unscaledDeltaTime;
            if (!_running || _step < 0 || _step >= _steps.Count)
                return;

            Step s = _steps[_step];
            if (s.Auto == null)
                return;

            bool ok = s.Auto();
            if (ok && !_autoWas)
                Advance();
            else if (!ok)
                _autoWas = false;
        }

        // ── 步骤表 ────────────────────────────────────────────────────

        void BuildSteps()
        {
            _steps.Clear();

            // 1. 开始游戏
            _steps.Add(new Step
            {
                Title = "开始第一局",
                Body = "点「开始游戏」进场地。\n方块从上面一块块落下来，目标是把一整排横向填满。",
                Hole = () => MenuRect("开始游戏"),
                Allow = new[] { "开始游戏" },
                // 从第 2 步退回来时人还在场地里，这一步讲的却是主界面上的按钮：
                // 先把人送回主界面，界面才和文字对得上
                Enter = () =>
                {
                    if (_game != null && _game.InGame)
                        _game.GameToTitle();
                    GoMenu();
                },
                Auto = () => _game != null && _game.InGame,
            });

            // 2. 基础玩法（进来先自动暂停，方便看字）
            _steps.Add(new Step
            {
                Title = "填满一排就能消除",
                Body = MobileMode.Enabled
                    ? "用左手移动方块，右手旋转。橙色双箭头让方块直接落到底。\n"
                        + "一整排填满就消掉，上面的方块会落下来。\n"
                        + "现在场地只有一格深（z = 1），先只管左右，熟悉一下手感。"
                    : "A / D 左右移动，E 顺时针旋转、Q 逆时针旋转。\n"
                        + "空格直接落到底，左 Shift 加速下落。\n"
                        + "一整排填满就消掉，上面的方块会落下来。\n"
                        + "现在场地只有一格深（z = 1），先只管左右，熟悉一下手感。",
                Enter = () => _game.SetPaused(true),   // 讲的时候把局面停住，别一边看一边掉
            });

            // 3. 分数界面
            _steps.Add(new Step
            {
                Title = "分数界面",
                Body = MobileMode.Enabled
                    ? "顶部那一条是分数、已消除的行数和最高分。\n"
                        + "一次消掉越多排，分数涨得越快。\n最右边那颗是暂停键，随时能停下来。"
                    : "左上角是分数、已消除的行数和最高分。\n"
                        + "一次消掉越多排，分数涨得越快。\n按 Esc 暂停，随时能停下来。",
                Hole = ScoreRect,
                Enter = () => _game.SetPaused(true),   // 回来时确保还是暂停
            });

            // 4. 操作界面
            _steps.Add(new Step
            {
                Title = "操作界面",
                Body = MobileMode.Enabled
                    ? "左侧可用方向键或滑动区移动。右侧的环形箭头负责旋转，空心三角加速下落，橙色双箭头直接落底。\n"
                        + "键位可以在「设置 → 操作」里切初级（四键）和高级（八键）。"
                    : "电脑上直接用键盘：A / D 左右，W / S 前后，\n"
                        + "E 顺时针旋转、Q 逆时针旋转，空格硬降、左 Shift 软降。\n"
                        + "键位可以在「设置 → 操作」里改，也能一键恢复默认。",
                Hole = ControlsRect,
                // 讲操作时把暂停放开：方块正常下落，玩家可以当场试
                Enter = () => _game.SetPaused(false),
            });

            // 5. 退出到主界面
            _steps.Add(new Step
            {
                Title = "先回主界面",
                // 教程里的暂停不弹「已暂停」那块面板（用户要求：教程期间不出现那个界面），
                // 所以退出这一步由说明板上这颗按钮代劳
                Body = "规则和设置都在主界面上，先回主界面。\n点下面这颗按钮就行。",
                Enter = () => _game.SetPaused(true),
                Action = () => _game.GameToTitle(),
                ActionLabel = "退出到主界面",
                Auto = () => _game != null && !_game.InGame && _title != null && _title.Visible,
            });

            // 6. 游戏规则（教程直接把页面切过来，界面和文字必须对得上）
            _steps.Add(new Step
            {
                Title = "游戏规则",
                // 手机上「按键」那一栏是隐藏的（没有键盘），标签数得按端说
                Body = MobileMode.Enabled
                    ? "上面两个标签是「玩法 / 特殊方块」，内容多的时候右侧可以滚动。"
                    : "上面三个标签是「玩法 / 按键 / 特殊方块」，内容多的时候右侧可以滚动。",
                Hole = () => PageRect(),
                Enter = () => GoRules(0),
                NoBack = true,      // 前一步在游戏里，回不去了，别给「上一步」
                PanelCorner = true,
                Button = "看完了，下一步",
            });

            // 8. 设置主页（同样由教程切过去）
            _steps.Add(new Step
            {
                Title = "进设置看看",
                Body = "设置分四组：音乐、操作、屏幕、玩法。下面一组一组看，"
                    + "跟着「下一步」走就行。",
                Hole = () => PageRect(),
                PanelCorner = true,
                Allow = new string[0],   // 四个入口全锁：点进去会打乱讲解顺序
                Enter = () => GoPage(TitleScreen.PageMain),
            });

            // 9~12. 四个分组逐个介绍
            _steps.Add(new Step
            {
                Title = "设置 · 音乐",
                Body = "这里是背景音乐和音效的音量，音量大小可以拖滑动条调节。",
                Hole = () => PageRect(),
                PanelCorner = true,
                Enter = () => GoPage(TitleScreen.PageSound),
            });
            _steps.Add(new Step
            {
                Title = "设置 · 操作",
                Body = MobileMode.Enabled
                    ? "最上面切「移动」用滑动还是十字键；\n"
                        + "下面是键位：初级四个键，高级九宫格。"
                    : "这里可以给每个动作单独改键，也能一键恢复默认。\n"
                        + "下面那行是落点提示开关。",
                Hole = () => PageRect(),
                PanelCorner = true,
                Enter = () => GoPage(TitleScreen.PageControl),
            });
            _steps.Add(new Step
            {
                Title = "设置 · 屏幕",
                Body = MobileMode.Enabled
                    ? "最上面切屏幕方向：自动 / 横屏 / 竖屏；\n"
                        + "下面是亮色 / 暗色主题。"
                    : "这里是亮色 / 暗色主题。",
                Hole = () => PageRect(),
                PanelCorner = true,
                Enter = () => GoPage(TitleScreen.PageScreen),
            });
            _steps.Add(new Step
            {
                Title = "设置 · 玩法",
                Body = MobileMode.Enabled
                    ? "场地尺寸、下落速度、消除方式（行消 / 层消）、特殊方块机制开关都在这里。\n"
                        + "刚上手时机制是关着的，熟了再一项项打开。\n"
                        + "这里还有一行「作弊」：打开后右上角暂停键旁边会多一颗「撤销」，"
                        + "能把上一块摆错的方块拿走。"
                    : "场地尺寸、下落速度、消除方式（行消 / 层消）、特殊方块机制开关都在这里。\n"
                        + "刚上手时机制是关着的，熟了再一项项打开。\n"
                        + "这里还有一行「作弊」：打开后按退格，就能把上一块摆错的方块拿走。",
                Hole = () => PageRect(),
                PanelCorner = true,
                Enter = () => GoPage(TitleScreen.PagePlay),
            });

            // 13. 创意工坊（切过去）
            _steps.Add(new Step
            {
                Title = "最后是创意工坊",
                BottomEdge = true,      // 工坊内容长，说明板直接贴页面底边
                Compact = true,         // 再扁一档，尽量少挡下面的选项
                Body = "这里可以自己做方块模具，做好的模具会混进平时的出块池。",
                Hole = () => PageRect(),
                PanelCorner = true,
                Enter = () => GoPage(TitleScreen.PageWorkshop),
            });

            // 14. 工坊说明
            _steps.Add(new Step
            {
                Title = "创意工坊怎么用",
                BottomEdge = true,
                Compact = true,
                // 三端布局不一样：电脑左右分栏、手机竖屏上下叠、手机横屏左右分。
                // 操作也不一样：电脑右键擦，手机得先开「擦除」开关再点。
                // 朝向每帧现算，见 Step.BodyOf 的注释。
                BodyOf = () =>
                {
                    if (!MobileMode.Enabled)
                        return "左边是模具列表，右面是三维建造台：点一格放一块，右键点一下擦掉。\n"
                            + "下面的按钮管选层、镜像、清空这些，做好保存、启用，它就会进游戏。";

                    if (Screen.width <= Screen.height)
                        return "最上面是模具列表，用「←」「→」翻页；中间是三维建造台："
                            + "点一格放一块，要删先打开下面的「擦除」再点那一格。\n"
                            + "再往下是选层、镜像、清空这些按键，做好保存、启用，它就会进游戏。";

                    return "左边是三维建造台，右边一列是模具翻页、选层、镜像、清空；"
                        + "点一格放一块，要删先打开「擦除」再点那一格。\n"
                        + "做好保存、启用，它就会进游戏。";
                },
                Hole = () => PageRect(),
                PanelCorner = true,
                Enter = () => GoPage(TitleScreen.PageWorkshop),
            });

            // 15. 场地调深
            _steps.Add(new Step
            {
                Title = "把场地调深一点",
                Body = "把「深度 Z」拖到 2 以上的某个值，然后点「应用」。\n"
                    + "两层之后才有前后移动、层消，也才有层次图。",
                Hole = () => PageRect(),
                PanelCorner = true,
                Allow = new[] { "应用" },      // 只有「应用」能点，返回之类的全锁
                Enter = () =>
                {
                    GoPage(TitleScreen.PageSize);
                    // 刚点过「应用」→ 场景重载回来，这一步已经完成了
                    if (PlayerPrefs.GetInt("tutorial.sizeApplied", 0) != 0)
                    {
                        PlayerPrefs.DeleteKey("tutorial.sizeApplied");
                        _sizeApplied = true;
                        _autoWas = false;
                    }
                },
                // 用「点过应用」判断而不是 z 的值：玩家的场地可能本来就是两层以上，
                // 按值判断会在进入这一步的瞬间自动跳过（用户遇到的就是这个）
                Auto = () => _sizeApplied,
            });

            // 16. 高级键位（手机上这开关在「操作」页；电脑上没有这个概念）
            if (MobileMode.Enabled)
            {
                _steps.Add(new Step
                {
                    Title = "开高级键位",
                    Body = "应用之后场地会重建成两层（会先回到主界面）。\n"
                        + "把「键位」这一行点成「高级」—— 高级键位多出前后移动和俯视旋转，"
                        + "两层的场地才玩得转。",
                    Hole = () => PageRect(),
                    PanelCorner = true,
                    PanelBottom = true,     // 开关在页面上面几行，别盖住
                    Allow = new[] { "键位：初级", "键位：高级" },
                    Enter = () => GoPage(TitleScreen.PageControl),
                    Auto = () => GameSettings.KeyLayout == GameSettings.KeysAdvanced,
                });
            }
            else
            {
                _steps.Add(new Step
                {
                    Title = "按键设置",
                    Body = "电脑上的操作都在「按键设置」里：A / D 左右、W / S 前后、空格硬降。\n"
                        + "想改就进去改，不想动直接下一步。",
                    Hole = () => PageRect(),
                    PanelCorner = true,
                    // 停在「操作」页而不是按键页：下一页要讲按键页，
                    // 两步都停在同一个屏幕上，点「上一步」会像卡住了
                    Enter = () => GoPage(TitleScreen.PageControl),
                });
            }

            // 17. 高级键位怎么用
            _steps.Add(new Step
            {
                Title = "高级键位怎么用",
                // 点「上一步」回来时要回到键位页（不然停在上一步的页面上）
                Enter = () => GoPage(MobileMode.Enabled
                    ? TitleScreen.PageControl : TitleScreen.PageKeys),
                Body = MobileMode.Enabled
                    ? "九宫格三排：\n"
                        + "上排左右两个折箭头控制俯视旋转，中间的折箭头向上翻转。\n"
                        + "中排左边面内左转、右边面内右转，正中空着；\n"
                        + "下排是软降、下翻、硬降。\n"
                        + "切到「移动：十字键」之后，左下角还会多出四颗方向键：左右移动、前后推拉。"
                    : "电脑上是全功能键位：\n"
                        + "A / D 左右，W / S 前后；E / Q 面内顺逆时针；空格硬降、左 Shift 软降。\n"
                        + "C / Z 是从上往下看顺时针 / 逆时针旋转；R / V 是把方块往上 / 往下翻面。\n"
                        + "两层场地要靠 W / S、C / Z 或 R / V 才玩得开。",
            });

            // 18. 回主界面、开局
            _steps.Add(new Step
            {
                Title = "进场地看看",
                Body = "两层深的场地长什么样，进去看看。\n点「开始游戏」。",
                Hole = () => MenuRect("开始游戏"),
                Allow = new[] { "开始游戏" },
                // 这一步讲的是主界面上的「开始游戏」，从下一步退回来时人还在场地里，
                // 必须真的退到主界面，界面才和文字对得上（用户要求）
                Enter = () => GoMenu(),
                Auto = () => _game != null && _game.InGame,
            });

            // 19. 层次图
            _steps.Add(new Step
            {
                Title = "层次图",
                Body = MobileMode.Enabled
                    ? "场地两层深以后，右上角会多一个「层次图」折叠键。点开它：能看到每一层的填充情况，"
                        + "滑条选层，缺口一目了然。\n在层次图上拖动不会带动视角，放心滑。"
                    : "右上角这块就是「层次图」：每一层的填充情况一目了然，滑条选层。\n"
                        + "它一直开着，不影响操作；想看哪一层就拖滑条。",
                Hole = () =>
                {
                    if (_layerMap == null)
                        return ZeroRect();
                    if (_layerMap.TabRect.width > 4f)
                        return _layerMap.TabRect;          // 手机：折叠键
                    return _layerMap.PanelRect;             // 电脑：面板本身
                },
                // 电脑上没有折叠键，教程直接把它打开，给一颗「下一步」往下走；
                // 手机必须自己点开折叠键，所以留 Auto
                Enter = () =>
                {
                    if (!MobileMode.Enabled && _layerMap != null)
                        _layerMap.Open = true;
                },
                Auto = MobileMode.Enabled
                    ? (Func<bool>)(() => _layerMap != null && _layerMap.IsOpen)
                    : null,
            });

            // 18. 收尾
            _steps.Add(new Step
            {
                Title = "教程到这里",
                Body = "剩下的就自己摸索吧。特殊方块机制在「设置 → 玩法 → 特殊方块机制」里，"
                    + "十四项随时可以开。\n玩得开心。",
                Button = "开始玩",
            });
        }

        // ── 界面复原 ─────────────────────────────────────────────────
        //
        // 「上一步」只回退步骤是不够的 —— 步骤讲的是某一块界面，回退时必须把界面也复原，
        // 否则人停在 A 页面、文字讲 B 页面，或者根本还留在游戏里（用户反复踩的坑）。
        // 所以每一步都声明 Enter，由下面这几个助手统一负责「把界面摆成这一步要的样子」。

        /// <summary>摆到「主界面」（不带任何设置面板），并跳过开场动画。</summary>
        void GoMenu()
        {
            _enterPage = -1;
            if (_title == null)
                return;
            _title.Show(true);
            _title.SkipIntro();
        }

        /// <summary>摆到某个设置页（会先退出游戏界面回到主界面，再打开那一页）。</summary>
        void GoPage(int page)
        {
            _enterPage = page;
            if (_title == null)
                return;
            _title.Show(true);
            _title.SkipIntro();
            _title.OpenSettingsPage(page);
        }

        /// <summary>摆到游戏规则的某一栏。</summary>
        void GoRules(int tab)
        {
            _enterPage = TitleScreen.PageGuide;
            if (_title == null)
                return;
            _title.Show(true);
            _title.SkipIntro();
            _title.OpenRulesPage(tab);
        }

        // ── 状态推进 ─────────────────────────────────────────────────

        void EnterStep(int index)
        {
            _step = index;
            _sizeApplied = false;
            // 进来时条件就成立的话先别跳：说明玩家早就做过这件事（老存档 / 重播教程），
            // 这一步该讲的话还没讲。等他真的做一遍（条件变成成立）再放行。
            _autoWas = _steps[index].Auto != null && _steps[index].Auto();
            _cur = index >= 0 && index < _steps.Count ? _steps[index] : null;
            _stepT = Time.unscaledTime;
            _bodyScroll = 0;
            _dragBody = false;
            PlayerPrefs.SetInt(PrefStep, index);
            PlayerPrefs.Save();

            if (_steps[index].Enter != null)
                _steps[index].Enter();
        }

        void Advance()
        {
            if (_step + 1 >= _steps.Count)
            {
                Finish();
                return;
            }
            EnterStep(_step + 1);
        }

        void Finish()
        {
            _running = false;
            _step = -1;
            _cur = null;
            if (_hud != null)
                _hud.HidePausePanel = false;
            TutorialBlocker.ClearRects();
            PlayerPrefs.SetInt(PrefDone, 1);
            PlayerPrefs.DeleteKey(PrefStep);
            PlayerPrefs.Save();
        }

        /// <summary>
        /// 重新走一遍教程（「游戏规则」页里的「新手教程」按钮走这里）。
        /// 不清 asked 标记：这只是重播，不算第一次进来的询问。
        /// </summary>
        public void Restart()
        {
            PlayerPrefs.SetInt(PrefAsked, 1);
            PlayerPrefs.SetInt(PrefDone, 0);
            PlayerPrefs.DeleteKey(PrefStep);
            PlayerPrefs.Save();

            _asking = false;
            _askPending = false;
            _running = true;
            if (_title != null)
            {
                _title.Show(true);      // 收起设置，让第 1 步的「开始游戏」露出来
                _title.SkipIntro();     // 已经看过一次了，别再播开场
            }
            EnterStep(0);
        }

        void Choose(bool beginner)
        {
            _asking = false;
            PlayerPrefs.SetInt(PrefAsked, 1);
            if (!beginner)
            {
                PlayerPrefs.SetInt(PrefDone, 1);
                PlayerPrefs.Save();
                return;
            }
            PlayerPrefs.SetInt(PrefDone, 0);
            _running = true;
            EnterStep(0);
        }

        // ── 高亮区域 ─────────────────────────────────────────────────

        static Rect ZeroRect()
        {
            return new Rect(0f, 0f, 0f, 0f);
        }

        Rect MenuRect(string label)
        {
            // 只在主菜单真的画着的时候算数：设置一开，菜单就不画了，
            // 里面存的是上一帧的旧矩形，照着框会指到空白处
            if (_title == null || !_title.Visible || _title.ShowSettings)
                return ZeroRect();

            Rect r;
            return _title.TryMenuRect(label, out r) ? r : ZeroRect();
        }

        Rect PageRect()
        {
            if (_title == null || !_title.ShowSettings)
                return ZeroRect();
            return _title.PageRect;
        }

        /// <summary>设置主页那四个入口按钮（音乐 / 操作 / 屏幕 / 玩法）。</summary>
        Rect SettingsEntryRect(string name)
        {
            if (_title == null || !_title.ShowSettings || _title.CurrentPage != TitleScreen.PageMain)
                return ZeroRect();
            Rect r;
            return _title.TryMenuRect("设置/" + name, out r) ? r : ZeroRect();
        }

        /// <summary>左上角的统计面板（分数 / 消除 / 最高），用 HUD 实际画出来的那块。</summary>
        Rect ScoreRect()
        {
            // 不在游戏里就没有这两块界面，别框一片空白
            if (_game != null && !_game.InGame)
                return ZeroRect();

            if (_hud != null && _hud.StatsRect.width > 4f)
                return _hud.StatsRect;

            return new Rect(UiSkin.P(14f), UiSkin.P(14f), UiSkin.P(246f), UiSkin.P(158f));
        }

        /// <summary>底部操作区：手机是整条操作带，电脑没有屏幕按键，框住右下角示意。</summary>
        Rect ControlsRect()
        {
            if (_game != null && !_game.InGame)
                return ZeroRect();

            if (_mobile != null && _mobile.StripHeight<=0 && _mobile.ContentBottom>0)
                return new Rect(0,_mobile.ContentBottom,Screen.width,Screen.height-_mobile.ContentBottom);
            if (_mobile != null && _mobile.StripHeight > 0f)
                return new Rect(0f, Screen.height - _mobile.StripHeight, Screen.width, _mobile.StripHeight);

            // 电脑上操作全在键盘上，屏幕上没有对应的一块：不框，留给文字说明
            return ZeroRect();
        }

        // ── 绘制 ─────────────────────────────────────────────────────

        void EnsureStyles()
        {
            // 主题换了必须重建：样式里的颜色是初始化那一刻从 UiSkin 取的固定值，
            // 只建一次的话，切到暗色后标题还是近黑色 —— 压在深色说明板上几乎看不见
            // （用户截图里的「深色模式文字辨认不清」就是这个）。
            float scale = Mathf.Min(UiSkin.TextScale, GuideArea().height/310f, GuideArea().width/315f);
            if (_styles && _styleTheme == UiSkin.Current && Mathf.Approximately(scale,_guideScale))
                return;
            _guideScale = scale;
            _styleTheme = UiSkin.Current;
            _styles = true;

            _hStyle = new GUIStyle();
            _hStyle.font = UiSkin.Font;
            _hStyle.fontSize = FontPx(21);
            _hStyle.fontStyle = FontStyle.Bold;
            _hStyle.alignment = TextAnchor.UpperLeft;
            _hStyle.wordWrap = true;    // 窄屏（手机竖屏）标题要能折成两行，不能裁掉
            _hStyle.normal.textColor = UiSkin.TextPrimary;

            _bStyle = new GUIStyle();
            _bStyle.font = UiSkin.Font;
            _bStyle.fontSize = FontPx(16);
            _bStyle.alignment = TextAnchor.UpperLeft;
            _bStyle.wordWrap = true;
            _bStyle.normal.textColor = UiSkin.TextSecondary;

            _skipStyle = new GUIStyle();
            _skipStyle.font = UiSkin.Font;
            _skipStyle.fontSize = FontPx(14);
            _skipStyle.alignment = TextAnchor.MiddleCenter;
            _skipStyle.normal.textColor = new Color(1f, 1f, 1f, 0.75f);

            _optTitle = new GUIStyle();
            _optTitle.font = UiSkin.Font;
            _optTitle.fontSize = FontPx(21);
            _optTitle.fontStyle = FontStyle.Bold;
            _optTitle.alignment = TextAnchor.MiddleCenter;
            _optTitle.normal.textColor = UiSkin.TextPrimary;

            _hintStyle = new GUIStyle();
            _hintStyle.font = UiSkin.Font;
            _hintStyle.fontSize = FontPx(15);
            _hintStyle.alignment = TextAnchor.MiddleCenter;
            _hintStyle.wordWrap = true;
            _hintStyle.normal.textColor = new Color(UiSkin.Accent.r, UiSkin.Accent.g, UiSkin.Accent.b, 0.95f);

            _toastStyle = new GUIStyle();
            _toastStyle.font = UiSkin.Font;
            _toastStyle.fontSize = FontPx(15);
            _toastStyle.alignment = TextAnchor.MiddleCenter;
            _toastStyle.normal.textColor = Color.white;

            _optBody = new GUIStyle();
            _optBody.font = UiSkin.Font;
            _optBody.fontSize = FontPx(15);
            _optBody.alignment = TextAnchor.UpperCenter;
            _optBody.wordWrap = true;
            _optBody.normal.textColor = UiSkin.TextSecondary;
        }

        static void Fill(Rect r, Color c)
        {
            Color prev = GUI.color;
            GUI.color = prev*c;
            GUI.DrawTexture(r, Texture2D.whiteTexture);
            GUI.color = prev;
        }

        void OnGUI()
        {
            if (!Running)
                return;

            EnsureStyles();
            UiSkin.Apply();
            GUI.depth = -1000;      // 压在标题页 / HUD 上面，按钮也优先吃到点击

            if (_asking)
            {
                DrawAsk();
                CursorTrail.DrawTop();
                return;
            }

            DrawStep();
            CursorTrail.DrawTop();     // 光斑压在遮罩和说明板之上
        }

        static Rect GuideArea()
        {
            var a = Screen.safeArea;
            if (!MobileMode.Enabled || a.width<1 || a.height<1)
                return new Rect(0,0,Screen.width,Screen.height);
            return new Rect(a.x,Screen.height-a.yMax,a.width,a.height);
        }

        float Unit(float value) => _guideScale*value;
        int FontPx(int size) => Mathf.RoundToInt(_guideScale*size);

        bool GuideButton(Rect r,string label,bool primary)
        {
            bool hot = !MobileMode.Enabled && r.Contains(Event.current.mousePosition);
            int size = Mathf.Min(FontPx(17),Mathf.FloorToInt((r.width-Unit(12))/Mathf.Max(1,label.Length)));
            return PixelUi.Button(r,label,Mathf.Max(10,size),primary,hot ? 1 : 0);
        }

        // Little falling piece above a matching gap in the stack.
        static void Emblem(Vector2 center,float t,float unit)
        {
            float x = Mathf.Round(center.x-4*unit);
            float y = Mathf.Round(center.y-3*unit);
            float gap = Mathf.Max(1,Mathf.Round(unit*.12f));
            Color accent = UiSkin.Accent;
            for (int i=0;i<8;i++)
            {
                int n = i==0 || i==7 ? 2 : (i>=3 && i<=5 ? 0 : 1);
                for (int j=0;j<n;j++)
                    PixelUi.Fill(new Rect(x+i*unit,y+(5-j)*unit,unit-gap,unit-gap),UiSkin.AccentSoft);
            }
            float offset = (1-t)*unit*1.5f;
            for (int i=0;i<4;i++)
            {
                float left = x+(i==3 ? 4 : i+3)*unit;
                float top = y+(i==3 ? 1 : 2)*unit-offset;
                PixelUi.Fill(new Rect(left,top,unit-gap,unit-gap),accent);
                PixelUi.Fill(new Rect(left,top,unit-gap,gap),new Color(1,1,1,.36f));
            }
        }

        void DrawAsk()
        {
            Rect area = GuideArea();
            float t = PixelUi.Arrival(_askAnim/AskEnterTime);
            PixelUi.Fill(new Rect(0,0,Screen.width,Screen.height),new Color(.015f,.035f,.085f,.58f*t));
            bool stack = area.height>area.width;
            float scale = Mathf.Min(UiSkin.TextScale,area.width/(stack ? 350f : 570f),area.height/(stack ? 372f : 300f));
            float w = Mathf.Min(area.width*.93f,scale*(stack ? 410 : 610));
            float h = (stack ? 344 : 278)*scale;
            Rect card = new Rect(area.center.x-w*.5f,area.center.y-h*.5f+(1-t)*scale*14,w,h);
            Color before = GUI.color;
            GUI.color *= new Color(1,1,1,t);
            PixelUi.Panel(card,UiSkin.PanelSolid);
            Emblem(new Vector2(card.center.x,card.y+50*scale),t,Mathf.Max(3,Mathf.Round(10*scale)));
            _optTitle.fontSize = Mathf.RoundToInt(scale*24);
            _optBody.fontSize = Mathf.RoundToInt(scale*15);
            GUI.Label(new Rect(card.x,card.y+88*scale,w,38*scale),"要先试试新手教程吗？",_optTitle);
            GUI.Label(new Rect(card.x,card.y+132*scale,w,52*scale),
                "跟着高亮提示，学会移动、旋转和消行。\n以后也能从「游戏规则」重新开始教程。",_optBody);
            float pad = scale*24, gap = scale*14;
            float bw = stack ? w-2*pad : (w-2*pad-gap)*.5f;
            var yes = new Rect(card.x+pad,card.y+198*scale,bw,52*scale);
            var no = new Rect(stack ? yes.x : yes.xMax+gap,stack ? yes.yMax+gap : yes.y,bw,yes.height);
            bool start = GuideButton(yes,"开始教程",true);
            bool skip = GuideButton(no,"直接进主菜单",false);
            GUI.color = before;
            if (start || skip) { TutorialBlocker.ClearRects(); Choose(start); }
            else UpdateBlockers(card);
        }

        float _bodyScroll;
        bool _dragBody;
        void GuideBody(Rect box,string text,float height)
        {
            float max = Mathf.Max(0,height-box.height);
            if (max<=1) { GUI.Label(box,text,_bStyle); return; }
            Event e = Event.current;
            if (e.type==EventType.MouseDown) _dragBody = box.Contains(e.mousePosition);
            if (e.type==EventType.MouseUp) _dragBody = false;
            if (e.type==EventType.ScrollWheel && box.Contains(e.mousePosition))
            {
                _bodyScroll += e.delta.y*Unit(16);
                e.Use();
            }
            if (_dragBody && e.type==EventType.MouseDrag)
            {
                _bodyScroll -= e.delta.y;
                e.Use();
            }
            _bodyScroll = Mathf.Clamp(_bodyScroll,0,max);
            GUI.BeginGroup(box);
            GUI.Label(new Rect(0,-_bodyScroll,box.width,height),text,_bStyle);
            GUI.EndGroup();
            float h = box.height*box.height/height;
            PixelUi.Fill(new Rect(box.xMax+Unit(3),box.y+_bodyScroll/max*(box.height-h),Unit(3),h),UiSkin.Accent);
        }


        void DrawStep()
        {
            if (_step < 0 || _step >= _steps.Count)
                return;

            Step s = _steps[_step];

            // 高亮区域：这一步有就挖洞，没有就整屏压暗
            _hole = s.Hole != null ? s.Hole() : ZeroRect();
            _hasHole = _hole.width > 4f && _hole.height > 4f;

            float t = PixelUi.Arrival((Time.unscaledTime-_stepT)/.22f);
            Rect area = GuideArea();
            bool portrait = area.width<=area.height;
            bool compact = s.Compact || area.height<Unit(450);
            float margin = Mathf.Min(Unit(16),area.width*.034f);
            float pad = Unit(compact ? 14 : 19);
            Rect page = _title != null && _title.ShowSettings ? _title.PageRect : ZeroRect();
            bool onPage = portrait && page.width>Unit(180);
            float pw = Mathf.Min(area.width-2*margin,Unit(s.PanelCorner ? 540 : 640));
            if (!portrait && s.PanelCorner) pw = Mathf.Min(pw,Mathf.Max(area.width*.44f,Unit(320)));
            if (onPage) pw = Mathf.Min(pw,page.width-Unit(14));
            float innerW = pw-2*pad;
            _hStyle.fontSize = FontPx(compact ? 18 : 21);
            _bStyle.fontSize = FontPx(compact ? 14 : 16);
            string body = s.BodyOf != null ? (s.BodyOf() ?? "") : (s.Body ?? "");
            string wrapped = CjkWrap.Wrap(body,_bStyle,innerW,false);
            float titleH = _hStyle.CalcHeight(new GUIContent(s.Title),innerW)+Unit(3);
            float bodyH = _bStyle.CalcHeight(new GUIContent(wrapped),innerW)+Unit(4);
            float btnH = Unit(compact ? 41 : 47);
            float header = Unit(compact ? 36 : 42);
            float fixedH = 2*pad+header+titleH+Unit(18)+btnH;
            float available = area.height-2*margin;
            if (_hasHole && !s.PanelCorner)
            {
                float free = Mathf.Max(_hole.y-area.y,area.yMax-_hole.yMax)-2*margin;
                if (free>=fixedH+Unit(52)) available = Mathf.Min(available,free);
            }
            float ph = Mathf.Min(available,fixedH+bodyH);
            float x = s.PanelCorner && !portrait ? area.x+margin : area.center.x-pw*.5f;
            float top = area.y+margin, bottom = area.yMax-margin-ph;
            Rect panel = new Rect(x,bottom,pw,ph);
            if (onPage)
            {
                panel.x = Mathf.Clamp(page.center.x-pw*.5f,area.x+margin,area.xMax-margin-pw);
                panel.y = Mathf.Clamp(page.yMax-(s.BottomEdge ? 0 : Unit(80))-ph,top,bottom);
            }
            else if (_hasHole && !s.PanelCorner && panel.Overlaps(_hole) &&
                     (!s.PanelBottom || top+ph<=_hole.y)) panel.y = top;
            panel.y = Mathf.Clamp(panel.y+(1-t)*Unit(9),top,bottom+margin*.45f);
            DrawScrim(new Color(.012f,.026f,.065f,.53f));
            PixelUi.Panel(panel,UiSkin.PanelSolid);
            float left = panel.x+pad;
            float headY = panel.y+pad;
            float skipW = Unit(86);
            var skipBox = new Rect(panel.xMax-pad-skipW,headY-Unit(7),skipW,Unit(35));
            _skipStyle.alignment = TextAnchor.MiddleLeft;
            _skipStyle.normal.textColor = UiSkin.Accent;
            GUI.Label(new Rect(left,headY,innerW-skipW,Unit(22)),
                "新手教程   "+(_step+1).ToString("00")+" / "+_steps.Count,_skipStyle);
            if (GuideButton(skipBox,"跳过教程",false)) { Finish(); return; }
            float trackY = headY+header-Unit(10);
            float thick = Mathf.Max(2,Unit(3));
            PixelUi.Fill(new Rect(left,trackY,innerW,thick),UiSkin.PanelBorder);
            PixelUi.Fill(new Rect(left,trackY,innerW*(_step+t)/_steps.Count,thick),UiSkin.Accent);
            GUI.Label(new Rect(left,headY+header,innerW,titleH),s.Title,_hStyle);
            float ty = headY+header+titleH+Unit(5);
            float by = panel.yMax-pad-btnH;
            GuideBody(new Rect(left,ty,innerW,Mathf.Max(1,ph-fixedH)),wrapped,bodyH);
            bool canBack = _step>0 && !s.NoBack;
            bool hasPrimary = s.Auto==null || s.Action!=null || _autoWas;
            float gap = Unit(12);
            float backW = canBack ? Mathf.Min(innerW*.33f,Unit(122)) : 0;
            if (canBack && GuideButton(new Rect(left,by,backW,btnH),"上一步",false))
            {
                Back();
                return;
            }
            float actionX = left + (canBack ? backW+gap : 0);
            var action = new Rect(actionX,by,left+innerW-actionX,btnH);
            if (hasPrimary)
            {
                string label = s.Action!=null ? s.ActionLabel ?? "继续" : s.Button;
                if (GuideButton(action,label,true))
                {
                    if (s.Action!=null) s.Action();
                    else Advance();
                    return;
                }
            }
            else GUI.Label(action,"按高亮提示操作",_hintStyle);
            UpdateBlockers(_hasHole ? _hole : ZeroRect(),panel);
            DrawToast();
        }


        /// <summary>压暗全屏，只把当前高亮那块留出来（带一圈呼吸的框线）。</summary>
        void DrawScrim(Color scrim)
        {
            if (!_hasHole)
            {
                Fill(new Rect(0f, 0f, Screen.width, Screen.height), scrim);
                return;
            }

            // 边界取整：小数坐标下相邻两块遮罩会各盖住同一个像素 40%，
            // 叠出来的 alpha 比周围深，屏幕上就是一条横贯全屏的黑线
            Rect hole = new Rect(Mathf.Round(_hole.x), Mathf.Round(_hole.y),
                Mathf.Round(_hole.width), Mathf.Round(_hole.height));
            Fill(new Rect(0f, 0f, Screen.width, Mathf.Max(0f, hole.y)), scrim);
            Fill(new Rect(0f, hole.yMax, Screen.width, Mathf.Max(0f, Screen.height - hole.yMax)), scrim);
            Fill(new Rect(0f, hole.y, Mathf.Max(0f, hole.x), hole.height), scrim);
            Fill(new Rect(hole.xMax, hole.y, Mathf.Max(0f, Screen.width - hole.xMax), hole.height), scrim);

            float a = 0.65f + 0.25f * Mathf.Sin(Time.unscaledTime * 3f);
            Color line = new Color(UiSkin.Accent.r, UiSkin.Accent.g, UiSkin.Accent.b, a);
            float t = Mathf.Max(2,Unit(2));
            float arm = Mathf.Min(Unit(17),Mathf.Min(hole.width,hole.height)*.25f);
            for (int i=0;i<4;i++)
            {
                bool right = (i&1)!=0, bottom = i>1;
                float x = right ? hole.xMax : hole.x;
                float y = bottom ? hole.yMax : hole.y;
                Fill(new Rect(right ? x-arm : x,bottom ? y-2*t : y,arm,2*t),UiSkin.Accent);
                Fill(new Rect(right ? x-2*t : x,bottom ? y-arm : y,2*t,arm),UiSkin.Accent);
            }
            Fill(new Rect(hole.x, hole.y, hole.width, t), line);
            Fill(new Rect(hole.x, hole.yMax - t, hole.width, t), line);
            Fill(new Rect(hole.x, hole.y, t, hole.height), line);
            Fill(new Rect(hole.xMax - t, hole.y, t, hole.height), line);
        }

        void Back()
        {
            if (_step <= 0)
                return;
            EnterStep(_step - 1);
            // 退回来的这一步，自动条件大概率已经满足（比如场地已经是 z=2），
            // 不挡一下就会立刻弹回原步骤，看起来像「上一步没反应」
            _autoWas = true;
        }

        void Toast(string text)
        {
            _toast = text;
            _toastUntil = Time.unscaledTime + 1.6f;
        }

        void DrawToast()
        {
            if (_toast == null || Time.unscaledTime > _toastUntil)
                return;

            float w = Mathf.Min(Screen.width * 0.8f, Unit(520f));
            float h = Unit(44f);
            float a = Mathf.Clamp01((_toastUntil - Time.unscaledTime) / 0.4f);
            var r = new Rect((Screen.width - w) * 0.5f, Screen.height * 0.12f, w, h);
            var previous = GUI.color;
            GUI.color *= new Color(1,1,1,a);
            PixelUi.Panel(r,UiSkin.PanelSolid);
            _toastStyle.normal.textColor = UiSkin.TextPrimary;
            GUI.Label(r,_toast,_toastStyle);
            GUI.color = previous;
        }

        static readonly List<Rect> _blockers = new List<Rect>();

        /// <summary>
        /// 算出「哪些区域要吃掉点击」：整屏减去要高亮的、说明板、跳过键。
        /// 结果交给 TutorialBlocker（它比标题页先画，所以能抢在菜单按钮之前吃掉事件）。
        /// </summary>
        void UpdateBlockers(params Rect[] keep)
        {
            _blockers.Clear();

            var ys = new List<float> { 0f, Screen.height };
            for (int i = 0; i < keep.Length; i++)
            {
                if (keep[i].width < 4f || keep[i].height < 4f)
                    continue;
                ys.Add(Mathf.Clamp(keep[i].y, 0f, Screen.height));
                ys.Add(Mathf.Clamp(keep[i].yMax, 0f, Screen.height));
            }
            ys.Sort();

            for (int i = 0; i + 1 < ys.Count; i++)
            {
                float y0 = ys[i];
                float y1 = ys[i + 1];
                if (y1 - y0 < 1f)
                    continue;

                // 这一条横向带子被哪些「保留区」占着（按左边界排序）
                var spans = new List<Rect>();
                for (int k = 0; k < keep.Length; k++)
                {
                    Rect r = keep[k];
                    if (r.width < 4f || r.height < 4f)
                        continue;
                    if (r.y <= y0 + 0.5f && r.yMax >= y1 - 0.5f)
                        spans.Add(r);
                }
                spans.Sort((a, b) => a.x.CompareTo(b.x));

                float cursor = 0f;
                for (int k = 0; k < spans.Count; k++)
                {
                    float left = Mathf.Max(0f, spans[k].x);
                    if (left - cursor > 1f)
                        _blockers.Add(new Rect(cursor, y0, left - cursor, y1 - y0));
                    cursor = Mathf.Max(cursor, Mathf.Min(Screen.width, spans[k].xMax));
                }
                if (Screen.width - cursor > 1f)
                    _blockers.Add(new Rect(cursor, y0, Screen.width - cursor, y1 - y0));
            }

            TutorialBlocker.SetRects(_blockers);
        }

    }
}
