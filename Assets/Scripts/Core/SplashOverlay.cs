using UnityEngine;

namespace MinecraftTetris
{
    /// <summary>
    /// 开屏动画：三块方块从上方落下 → 落地撞碎成九片 → 碎片飞到字标位置 →
    /// 各自在原地变成字母 → 拼成 SUBSTRATA → 副标题淡入、整体淡出。
    ///
    /// 为什么要自己做：Unity 免费版的启动画面（黑底 + logo）去不掉，
    /// 只能在它之后接一段自己的过场，品牌感从这里开始。
    ///
    /// 这一版换掉了原来的「图标放大 + 字标淡入」——两段式太静，和游戏本身没关系。
    /// 现在整套动作都在讲同一件事：方块碎了，变成名字。
    ///
    /// 素材全部是现成的：
    ///   · 方块面 —— 方块图集（Resources/atlas），取 4×4 像素当碎屑；
    ///   · 字母   —— 标题字标 title.png，140×16 里正好九段等宽（每段 10px + 4px 间隔），
    ///               按 UV 切第 i 段即可，不用另做九张图。
    ///
    /// 用 IMGUI 画，和项目其它界面同一套做法；时间走 unscaledDeltaTime，暂停也照常播。
    /// 3 秒自动结束，0.6 秒后任意按键可跳过。
    /// </summary>
    public class SplashOverlay : MonoBehaviour
    {
        public System.Action OnDone;

        /// <summary>落地闷响和拼合的“叮”都借它播。可以为 null（自检里没有音频）。</summary>
        public SfxPlayer Sfx;

        // ---------- 时间轴（秒）：调观感只改这一段 ----------
        const float Total = 3.05f;
        const float FadeOut = 0.40f;
        const float DropDur = 0.62f;      // 单块下落用时
        const float HoldAfterLand = 0.10f; // 落地后停一下，让人看清是方块
        const float FlyDur = 0.72f;       // 碎片飞向字母
        const float MorphDur = 0.40f;     // 方块碎片 → 字母的交叉淡入
        const float PopDur = 0.45f;       // 字母落定的弹一下
        const float SubStart = 2.15f;     // 副标题
        const float FadeOutSafe = 0.6f;   // 这段时间之后才允许按键跳过

        /// <summary>三块方块的错峰（越往后越晚落地，听觉上是一串）。</summary>
        static readonly float[] LandGap = { 0f, 0.06f, 0.12f };

        const int ChipCount = 9;

        struct Chip
        {
            public Rect Uv;        // 这一片在方块贴图上的位置（4×4 像素）
            public float Spin;     // 飞行中的旋转方向与速度（度）
            public float Delay;    // 组内起飞延迟
        }

        Texture2D _atlas;
        Texture2D _wordmark;
        Texture2D _white;
        float _t;
        bool _closed;
        int _sfxLanded;
        bool _sfxDing;

        int _grassId, _plankId, _stoneId;
        float _freezeAt = -1f;   // -splashat N：冻结在 N 秒，截图核对用
        Chip[] _chips;
        bool _built;

        void Awake()
        {
            _atlas = Resources.Load<Texture2D>("atlas");
            _wordmark = Resources.Load<Texture2D>("title");
            _white = new Texture2D(1, 1, TextureFormat.RGBA32, false);
            _white.SetPixel(0, 0, Color.white);
            _white.Apply();

            // 调试用：-splashat 1.2 把开屏冻在 1.2 秒。截图时启动开销会把 -shotat
            // 和动画时间错开，靠这个才能精确抓到某一拍。
            string[] argv = System.Environment.GetCommandLineArgs();
            int at = System.Array.IndexOf(argv, "-splashat");
            if (at >= 0 && at + 1 < argv.Length
                && float.TryParse(argv[at + 1], System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture, out float want))
            {
                _freezeAt = Mathf.Clamp(want, 0f, Total);
                Debug.Log("[splash] 冻结在 " + _freezeAt + " 秒");
            }
        }

        void OnDestroy()
        {
            if (_white != null)
                Destroy(_white);
        }

        /// <summary>
        /// 方块表要等 Bootstrap 初始化完才好查，这里延后到第一帧再建。
        /// 碎片的花色和旋转是随机的，必须固定下来 —— 每帧重随机会闪成雪花。
        /// </summary>
        void EnsureBuilt()
        {
            if (_built)
                return;

            _grassId = BlockCatalog.FindId("grass");
            if (_grassId <= 0) _grassId = 1;
            _plankId = BlockCatalog.FindId("plank");
            if (_plankId <= 0) _plankId = _grassId;
            _stoneId = BlockCatalog.FindId("stone");
            if (_stoneId <= 0) _stoneId = _grassId;

            _chips = new Chip[ChipCount];
            for (int i = 0; i < ChipCount; i++)
            {
                _chips[i] = new Chip
                {
                    Uv = PatchUv(TileOf(BlockIdOfGroup(i / 3))),
                    Spin = (i % 2 == 0 ? -1f : 1f) * Random.Range(40f, 95f),
                    Delay = (i % 3) * 0.045f,
                };
            }

            _built = true;
        }

        int BlockIdOfGroup(int g)
        {
            return g == 0 ? _grassId : (g == 1 ? _plankId : _stoneId);
        }

        static Tile TileOf(int blockId)
        {
            BlockDef def = BlockCatalog.Of(blockId);
            return def.North;
        }

        void Update()
        {
            // 单帧增量限幅：启动时要加载图集/音频，会有长帧；
            // 不限的话一个长帧就能把 _t 直接推过 Total，动画一帧都不播就结束了
            if (_freezeAt >= 0f)
            {
                _t = _freezeAt;
                return;                     // 冻结状态下不推进、也不自动关闭
            }

            _t += Mathf.Min(Time.unscaledDeltaTime, 0.05f);

            if (!_closed && _t >= FadeOutSafe && (Input.anyKeyDown || Input.GetMouseButtonDown(0)))
                Close();

            if (_t >= Total)
            {
                if (!_closed)
                    Close();
                return;
            }

            // 音效跟着时间轴走。放在 Update 里而不是 OnGUI：
            // OnGUI 一帧要跑好几趟，放里面会连响好几声。
            EnsureBuilt();
            float landBase = DropDur;
            if (Sfx != null && _sfxLanded < 3 && _t >= landBase + LandGap[_sfxLanded])
            {
                Sfx.PlayPlace(BlockCatalog.Of(BlockIdOfGroup(_sfxLanded)), 0, 10);
                _sfxLanded++;
            }

            // 九块碎片都到位、开始变字母的那一刻给一声“叮”
            float dingAt = landBase + LandGap[2] + 0.04f + 0.09f + FlyDur * 0.92f;
            if (Sfx != null && !_sfxDing && _t >= dingAt)
            {
                Sfx.PlayClear(1);
                _sfxDing = true;
            }
        }

        void Close()
        {
            if (_closed)
                return;
            _closed = true;
            if (OnDone != null)
                OnDone();
            Destroy(this);
        }

        void OnGUI()
        {
            if (_closed || Event.current == null || Event.current.type != EventType.Repaint)
                return;

            // 压在一切界面之上：教程 / 标题页 / HUD 谁在这时候画了全屏遮罩，
            // 都不能把开屏盖掉。之前教程的遮罩（GUI.depth = -1000）会盖在开屏上，
            // 表现就是「开屏有声音、画面全黑」。
            GUI.depth = -2000;

            EnsureBuilt();

            float w = Screen.width;
            float h = Screen.height;
            float unit = Mathf.Min(w, h);

            float outK = Mathf.Clamp01((_t - (Total - FadeOut)) / FadeOut);
            float alpha = 1f - outK;

            // 底色：黑 → 深蓝，快速淡入
            DrawRect(new Rect(0, 0, w, h),
                new Color(0.043f, 0.055f, 0.082f, Mathf.Clamp01(_t / 0.35f) * alpha));

            // ---------- 字标几何：九段等宽，整体居中的一条 ----------
            float tw = Mathf.Min(w * 0.86f, unit * 1.15f);
            float letterW = tw * 10f / 140f;
            float letterGap = tw * 4f / 140f;
            float letterH = letterW * 16f / 10f;
            float left = (w - tw) * 0.5f + tw * 9f / 140f;
            // 竖屏按 0.46 排（整屏高，字标放中间偏上），横屏 0.50 —— 同一组比例下，
            // 竖屏照搬横屏的 0.5 会显得整体压在下半屏
            float top = h * (w > h ? 0.50f : 0.46f);

            // 落地那一下整屏轻震，0.22 秒内衰减完
            float landBase = DropDur;
            float shakeK = Mathf.Clamp01((_t - landBase) / 0.22f);
            float shakeAmp = (1f - shakeK) * unit * 0.010f;
            var shake = new Vector2(
                Mathf.Sin(_t * 78f) * shakeAmp,
                Mathf.Cos(_t * 63f) * shakeAmp * 0.7f);

            GUI.BeginGroup(new Rect(shake.x, shake.y, w, h));

            // ---------- 一、三块方块下落 ----------
            for (int g = 0; g < 3; g++)
            {
                float k = Mathf.Clamp01((_t - LandGap[g]) / DropDur);
                // 落地后不要立刻消失：留 HoldAfterLand 让人看清是块方块，
                // 碎片也是那时候才起飞 —— 早一帧消失就会空一拍，看着像方块凭空没了
                if (_t >= landBase + LandGap[g] + HoldAfterLand)
                    continue;

                float size = letterW * 1.85f;
                Vector2 land = LandPos(g, letterW, letterGap, left, top, letterH);
                Vector2 from = new Vector2(land.x, -size * 0.8f);
                float eased = k * k;                       // 加速下落，像被重力拽下来
                Vector2 p = Vector2.Lerp(from, land, eased);

                var rect = new Rect(p.x - size * 0.5f, p.y - size * 0.5f, size, size);
                DrawBlockFace(rect, BlockIdOfGroup(g), alpha, (g - 1) * 11f * (1f - k));
            }

            // ---------- 二、碎片飞向字母，并在原地变成字母 ----------
            for (int i = 0; i < ChipCount; i++)
            {
                int g = i / 3;
                float flyStart = landBase + LandGap[g] + HoldAfterLand + _chips[i].Delay;
                float k = Mathf.Clamp01((_t - flyStart) / FlyDur);
                if (k <= 0f)
                    continue;

                Rect letter = LetterRect(i, letterW, letterGap, left, top, letterH);

                Vector2 from = LandPos(g, letterW, letterGap, left, top, letterH);
                // 三片从方块中心往三个方向炸开，中间那个控制点就是“炸开”的那一下：
                // 直接 lerp 到字母会像平移，加了控制点才有抛物线
                float ang = (i % 3) * Mathf.PI * 2f / 3f + 0.5f;
                Vector2 ctrl = from + new Vector2(Mathf.Cos(ang), Mathf.Sin(ang)) * letterW * 1.6f
                             - new Vector2(0f, letterW * 1.4f);

                float e = EaseOutCubic(k);
                Vector2 p = Bezier(from, ctrl, letter.center, e);

                // 到位后：方块贴图淡出、字母淡入（同一位置交叉），看着就是“这块碎块长成了字母”
                float morph = Mathf.Clamp01((_t - (flyStart + FlyDur * 0.92f)) / MorphDur);

                if (morph < 1f)
                {
                    float cs = Mathf.Lerp(letterW * 0.95f, letter.width * 1.06f, e);
                    var r = new Rect(p.x - cs * 0.5f, p.y - cs * 0.5f, cs, cs);
                    float spin = _chips[i].Spin * (1f - e);
                    // 淡出用平方曲线：后期碎块几乎看不见，字母才是主角
                    float fade = 1f - morph;
                    DrawChip(r, _chips[i].Uv, spin, alpha * fade * fade);
                }

                if (morph > 0f)
                {
                    // 落定后各自错峰弹一下
                    float pop = Mathf.Clamp01((_t - (flyStart + FlyDur * 0.92f + MorphDur * 0.6f)) / PopDur);
                    float sc = 1f + 0.12f * Mathf.Sin(pop * Mathf.PI);
                    Rect r = ScaleAround(letter, sc * (0.88f + 0.12f * morph));
                    DrawLetter(i, r, alpha * morph);
                }
            }

            // ---------- 三、副标题 ----------
            float sk = Mathf.Clamp01((_t - SubStart) / 0.45f);
            if (sk > 0f)
            {
                var style = new GUIStyle(GUI.skin.label);
                style.font = UiSkin.Font;
                style.fontSize = Mathf.Max(12, Mathf.RoundToInt(unit * 0.030f));
                style.alignment = TextAnchor.MiddleCenter;
                style.normal.textColor = new Color(0.62f, 0.70f, 0.82f, sk * alpha);
                GUI.Label(new Rect(0f, top + letterH + unit * 0.075f, w, unit * 0.06f),
                    "Made by Monody", style);
            }

            GUI.EndGroup();
            GUI.color = Color.white;
        }

        // ---------- 几何 ----------

        static Rect LetterRect(int i, float lw, float gap, float left, float top, float lh)
        {
            return new Rect(left + i * (lw + gap), top, lw, lh);
        }

        /// <summary>第 g 组方块落地时停在哪：正对它所负责的三个字母中间，略高一点。</summary>
        static Vector2 LandPos(int g, float lw, float gap, float left, float top, float lh)
        {
            Rect a = LetterRect(g * 3, lw, gap, left, top, lh);
            Rect b = LetterRect(g * 3 + 2, lw, gap, left, top, lh);
            return new Vector2((a.xMin + b.xMax) * 0.5f, top - lh * 0.9f);
        }

        static Rect ScaleAround(Rect r, float s)
        {
            float w = r.width * s;
            float h = r.height * s;
            return new Rect(r.center.x - w * 0.5f, r.center.y - h * 0.5f, w, h);
        }

        static Vector2 Bezier(Vector2 a, Vector2 b, Vector2 c, float k)
        {
            float u = 1f - k;
            return u * u * a + 2f * u * k * b + k * k * c;
        }

        static float EaseOutCubic(float k)
        {
            return 1f - Mathf.Pow(1f - k, 3f);
        }

        // ---------- 绘制 ----------

        void DrawBlockFace(Rect r, int blockId, float alpha, float tilt)
        {
            var prev = GUI.matrix;
            if (Mathf.Abs(tilt) > 0.01f)
                GUIUtility.RotateAroundPivot(tilt, r.center);

            // 外圈一层深色，方块才有厚度、不像贴纸
            DrawRect(new Rect(r.x - 1f, r.y - 1f, r.width + 2f, r.height + 2f),
                new Color(0f, 0f, 0f, 0.55f * alpha));
            DrawAtlas(r, TileUv(TileOf(blockId)), alpha);

            GUI.matrix = prev;
        }

        void DrawChip(Rect r, Rect uv, float spin, float alpha)
        {
            var prev = GUI.matrix;
            GUIUtility.RotateAroundPivot(spin, r.center);
            DrawRect(new Rect(r.x - 1f, r.y - 1f, r.width + 2f, r.height + 2f),
                new Color(0f, 0f, 0f, 0.5f * alpha));
            DrawAtlas(r, uv, alpha);
            GUI.matrix = prev;
        }

        void DrawLetter(int index, Rect r, float alpha)
        {
            if (_wordmark == null)
            {
                DrawRect(r, new Color(1f, 1f, 1f, 0.25f * alpha));
                return;
            }

            // title.png 是 140×16 的白色 alpha 字标，九段各 10px、间隔 4px
            var uv = new Rect((9f + index * 14f) / 140f, 0f, 10f / 140f, 1f);
            Color prev = GUI.color;
            GUI.color = new Color(0.95f, 0.97f, 1f, alpha);
            GUI.DrawTextureWithTexCoords(r, _wordmark, uv);
            GUI.color = prev;
        }

        void DrawAtlas(Rect r, Rect uv, float alpha)
        {
            if (_atlas == null)
            {
                DrawRect(r, new Color(0.75f, 0.78f, 0.84f, 0.9f * alpha));
                return;
            }

            Color prev = GUI.color;
            GUI.color = new Color(1f, 1f, 1f, alpha);
            GUI.DrawTextureWithTexCoords(r, _atlas, uv);
            GUI.color = prev;
        }

        /// <summary>整块方块面在图集里的 UV。</summary>
        static Rect TileUv(Tile tile)
        {
            int cell = BlockCatalog.CellPixels;
            int pad = BlockCatalog.TilePadding;
            float aw = (float)BlockCatalog.AtlasColumns * cell;
            float ah = (float)BlockCatalog.AtlasRows * cell;
            float x0 = tile.Col * cell + pad;
            float yTop = tile.Row * cell + pad;
            return new Rect(
                x0 / aw,
                1f - (yTop + BlockCatalog.TilePixels) / ah,
                (float)BlockCatalog.TilePixels / aw,
                (float)BlockCatalog.TilePixels / ah);
        }

        /// <summary>某个面里的随机 4×4 像素，当碎片的贴图。</summary>
        static Rect PatchUv(Tile tile)
        {
            int cell = BlockCatalog.CellPixels;
            int pad = BlockCatalog.TilePadding;
            int tilePx = BlockCatalog.TilePixels;
            float aw = (float)BlockCatalog.AtlasColumns * cell;
            float ah = (float)BlockCatalog.AtlasRows * cell;

            int ox = Random.Range(0, tilePx - 4);
            int oy = Random.Range(0, tilePx - 4);
            float x0 = tile.Col * cell + pad + ox;
            float yTop = tile.Row * cell + pad + oy;
            return new Rect(
                x0 / aw,
                1f - (yTop + 4f) / ah,
                4f / aw,
                4f / ah);
        }

        void DrawRect(Rect r, Color c)
        {
            Color prev = GUI.color;
            GUI.color = c;
            GUI.DrawTexture(r, _white);
            GUI.color = prev;
        }
    }
}
