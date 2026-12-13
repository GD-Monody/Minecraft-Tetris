using System.Text;
using UnityEngine;

namespace MinecraftTetris
{
    /// <summary>
    /// 屏幕角上的性能角标（调试用）：帧率 / 帧间隔 / 卡顿帧数 + 各段耗时。
    ///
    /// 手机上「动画不丝滑」有两种完全不同的成因，得分开看：
    ///   · 帧率本来就不够 —— 要砍开销；
    ///   · 帧率够但帧间隔忽长忽短 —— 出帧节奏的问题，砍开销没用。
    /// 所以第一行给 FPS、平均帧间隔、以及最近一秒里超过 20ms 的帧数
    /// （20ms≈50fps，超过就会漏刷新，肉眼能看出顿）。
    ///
    /// 第二行把一帧拆成几段（见 PerfCounters）：逻辑 / 视图 / 界面 / 按键 / 俯视，
    /// 「其余」= 帧时间减掉这些，也就是渲染 + 引擎本身 —— 它大就是 GPU 扛不住，
    /// 界面那几项大就是 IMGUI 拖的，两种情况的解法完全不同。
    ///
    /// 手机上默认开着；桌面上带 -fps 参数才开（截图核对用）。
    /// </summary>
    public class PerfOverlay : MonoBehaviour
    {
        /// <summary>是否显示。桌面用 -fps 启动打开，手机在「设置 → 屏幕」里手动打开，
        /// 三击角标本体可以收起（不想为了关掉它重打一个包）。</summary>
        public static bool Enabled;

        int _frames;
        float _elapsed;
        int _slow;

        float _fpsShown;
        float _msShown;
        int _slowShown;
        float _loop, _view, _hud, _ctl, _map;
        string _hzInfo = "";

        /// <summary>GPU / CPU 帧时间（毫秒）。手机上分不清「渲染扛不住」和「逻辑扛不住」时，
        /// 这两个数是唯一能直接回答问题的：GPU 高就是填充率/贴图，CPU 高就往下看各段。</summary>
        float _gpuMs, _gpuSum;
        float _cpuMs, _cpuSum;
        int _timingSamples;
        int _taps;
        readonly FrameTiming[] _timings = new FrameTiming[1];

        // ── 空等探针 ────────────────────────────────────────────────
        // 「CPU 67ms / 其余 65ms」不能直接读成耗时：targetFrameRate 的锁帧等待、
        // 呈现队列的阻塞全都算在 CPU 帧时间里。要分清「真干活」和「空等」，
        // 得量出一帧里脚本段之外的引擎时间在等什么：
        //   脚本尾（LastUpdate 后）→ 渲染完（EndOfFrame）之间隔了多久 = 渲染提交+呈现等待；
        //   上一帧 EndOfFrame → 这一帧第一支 Update 之间隔了多久 = 锁帧空转。
        // 两段都大 → 在等（节流/呈现），两段都小但帧间隔大 → 引擎内部真有活。
        float _tailGapMs, _tailGapSum;   // Update 尾 → EndOfFrame
        float _headGapMs, _headGapSum;   // 上帧 EndOfFrame → 本帧 Update 头
        long _updateEndStamp;            // 本帧最后一支 Update 结束的时刻
        long _eofStamp;                  // 上一帧 EndOfFrame 的时刻
        bool _sawUpdate;
        int _probeSamples;

        GUIStyle _style;
        readonly StringBuilder _sb = new StringBuilder(160);

        void Awake()
        {
            // 平时不显示：手机上一直挂着太碍事。桌面用 -fps 启动；手机在设置里打开。
            // 计时本身几乎不花钱，留着随时能用。
            Enabled = System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-fps") >= 0;
        }

        void Update()
        {
            if (!Enabled)
                return;

            // 空等探针：本帧第一支 Update 距上一帧 EndOfFrame 的间隔。
            // PerfOverlay 挂在 Bootstrap 上、执行顺序默认，这里量的是「帧头等待」的近似
            // （别的脚本 Update 排在前面时它们的耗时也会计进来，但那些已单独计时，可对照）。
            if (_eofStamp != 0)
            {
                _headGapSum += (float)PerfCounters.Ms(_eofStamp);
                _probeSamples++;
            }

            float dt = Time.unscaledDeltaTime;
            _frames++;
            _elapsed += dt;
            // 阈值跟着目标帧率走：原来固定 20ms，在「目标 45」时每帧都是 22ms，
            // 于是每秒报 45 次「卡顿」，看着像整局都在卡，其实一帧没漏。
            // 现在按目标帧间隔的 1.5 倍算，漏掉一整拍才算一次。
            // vsync 开着时 targetFrameRate 是 -1，目标就是屏幕刷新率
            int target = Application.targetFrameRate > 0
                ? Application.targetFrameRate
                : Mathf.RoundToInt(Screen.currentResolution.refreshRateRatio.value > 0
                    ? (float)Screen.currentResolution.refreshRateRatio.value
                    : Screen.currentResolution.refreshRate);
            float cap = target > 0 ? 1.5f / target : 0.02f;
            if (dt > Mathf.Max(0.02f, cap))
                _slow++;

            // GPU/CPU 帧时间：部分设备前几秒还没数据，拿不到就当 0 用，不影响其它数字
            FrameTimingManager.CaptureFrameTimings();
            if (FrameTimingManager.GetLatestTimings(1, _timings) > 0)
            {
                _gpuSum += (float)_timings[0].gpuFrameTime;
                _cpuSum += (float)_timings[0].cpuFrameTime;
                _timingSamples++;
            }

            if (_elapsed >= 1f)
            {
                _fpsShown = _frames / _elapsed;
                _msShown = _elapsed * 1000f / _frames;
                _slowShown = _slow;

                float n = Mathf.Max(1, _frames);
                _loop = (float)(PerfCounters.LoopMs / n);
                _view = (float)(PerfCounters.ViewMs / n);
                _hud = (float)(PerfCounters.HudMs / n);
                _ctl = (float)(PerfCounters.CtlMs / n);
                _map = (float)(PerfCounters.MapMs / n);
                PerfCounters.Reset();

                if (_timingSamples > 0)
                {
                    _gpuMs = _gpuSum / _timingSamples;
                    _cpuMs = _cpuSum / _timingSamples;
                }
                _gpuSum = 0f;
                _cpuSum = 0f;
                _timingSamples = 0;

                if (_probeSamples > 0)
                {
                    _headGapMs = _headGapSum / _probeSamples;
                    _tailGapMs = _tailGapSum / _probeSamples;
                }
                _headGapSum = _tailGapSum = 0f;
                _probeSamples = 0;

                // 屏幕刷新率 vs 我们锁的目标帧率：90Hz 屏锁 60 会退成 45，这个对照一眼能看出来
                int tgt = Application.targetFrameRate > 0 ? Application.targetFrameRate
                    : Mathf.RoundToInt((float)Screen.currentResolution.refreshRateRatio.value);
                _hzInfo = "屏" + Mathf.RoundToInt(Screen.currentResolution.refreshRate)
                          + " / 目标" + (QualitySettings.vSyncCount > 0 ? tgt + "(vsync)" : tgt.ToString());

                _frames = 0;
                _slow = 0;
                _elapsed = 0f;
            }
        }

        // 所有 Update / LateUpdate 都跑完之后：记下脚本段的收尾时刻。
        // 到 EndOfFrame 之间的间隔就是「渲染提交 + 呈现 + 锁帧」在脚本之外的等待。
        // 协程只启动一次、常驻循环：每帧 StartCoroutine 会白分配一个协程对象。
        void Start()
        {
            StartCoroutine(EndOfFrameProbe());
        }

        void LateUpdate()
        {
            if (!Enabled)
                return;
            _updateEndStamp = PerfCounters.Now;
            _sawUpdate = true;
        }

        System.Collections.IEnumerator EndOfFrameProbe()
        {
            var eof = new WaitForEndOfFrame();
            while (true)
            {
                yield return eof;
                if (!Enabled)
                    continue;
                if (_sawUpdate)
                {
                    _tailGapSum += (float)PerfCounters.Ms(_updateEndStamp);
                    _sawUpdate = false;
                }
                _eofStamp = PerfCounters.Now;
            }
        }

        void OnGUI()
        {
            if (!Enabled)
                return;

            if (_style == null)
            {
                _style = new GUIStyle(GUI.skin.label);
                _style.alignment = TextAnchor.MiddleCenter;
                _style.wordWrap = false;
                _style.normal.textColor = new Color(1f, 1f, 1f, 0.92f);
            }

            // 字号按**宽度**定。之前按高度算：竖屏 1316×2832 上得到 53px，
            // 一行四十来个字根本放不下，折成五行、又被 3.6 行高的底条裁掉，
            // 手机上只能看见后半截。按宽度 0.026 算，1316 → 34px，一行刚好放得下。
            int fs = Mathf.Clamp(Mathf.RoundToInt(Screen.width * 0.026f), 16,
                                 Mathf.Max(16, Mathf.RoundToInt(Screen.height * 0.019f)));
            _style.fontSize = fs;

            float rest = Mathf.Max(0f, _msShown - (_loop + _view + _hud + _ctl + _map));

            _sb.Length = 0;
            _sb.Append(Mathf.RoundToInt(_fpsShown)).Append(" fps  ")
               .Append(_msShown.ToString("0.0")).Append(" ms  卡顿 ").Append(_slowShown)
               .Append("   ").Append(_hzInfo)
               .Append('\n')
               .Append("逻辑 ").Append(_loop.ToString("0.0"))
               .Append("  视图 ").Append(_view.ToString("0.0"))
               .Append("  界面 ").Append(_hud.ToString("0.0"))
               .Append("  按键 ").Append(_ctl.ToString("0.0"))
               .Append("  俯视 ").Append(_map.ToString("0.0"))
               .Append("  其余 ").Append(rest.ToString("0.0"))
               .Append('\n')
               .Append("有效 ").Append((_loop + _view + _hud + _ctl + _map).ToString("0.0"))
               .Append("  GPU ").Append(_gpuMs.ToString("0.0"))
               .Append("  CPU ").Append(_cpuMs.ToString("0.0"))
               .Append("  ").Append(Screen.width).Append('×').Append(Screen.height)
               .Append('\n')
               // 空等探针：头 = 上帧收尾到本帧脚本开跑（锁帧空转），
               // 尾 = 脚本收尾到帧结束（渲染提交+呈现等待）。两段加起来 ≈「其余」里的等待部分。
               .Append("等待: 头 ").Append(_headGapMs.ToString("0.0"))
               .Append("  尾 ").Append(_tailGapMs.ToString("0.0"))
               .Append("  vsync ").Append(QualitySettings.vSyncCount)
               .Append("  目标 ").Append(Application.targetFrameRate);

            float w = Mathf.Min(Screen.width * 0.98f, fs * 40f);
            // 盒高按行数 × 实际行高算：label 行高含 padding ≈ 1.33×fontSize，
            // 四行要 ~5.4fs。之前写死 4.9fs，最后一行下半截被裁（真机反馈）。
            // 不用 CalcHeight：那要每帧 new GUIContent + 量文本，探针自己不能变成开销。
            float h = fs * 1.36f * 4 + fs * 0.3f;
            // 手机上往下让开顶部统计条（分数 / 撤销 / 暂停）：角标是后挂的，
            // 画在统计条下面，不然第一行的 fps 正好被分数面板压住。
            float top = MobileMode.Enabled
                ? Hud.MobileBarHeight + fs * 0.25f
                : Screen.height * 0.008f;
            var box = new Rect((Screen.width - w) * 0.5f, top, w, h);

            // 手机上点三下收起：诊断完不想再挡画面，又不想为此重打一个包
            if (Event.current != null && Event.current.type == EventType.MouseDown)
            {
                if (box.Contains(Event.current.mousePosition))
                {
                    _taps++;
                    if (_taps >= 3)
                    {
                        Enabled = false;
                        return;
                    }
                }
                else
                {
                    _taps = 0;
                }
            }

            var old = GUI.color;
            GUI.color = new Color(0f, 0f, 0f, 0.55f);
            GUI.DrawTexture(box, Texture2D.whiteTexture);
            GUI.color = old;
            GUI.Label(box, _sb.ToString(), _style);
        }
    }
}
