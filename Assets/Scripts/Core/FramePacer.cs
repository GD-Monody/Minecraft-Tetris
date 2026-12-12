using System.Text;
using UnityEngine;

namespace MinecraftTetris
{
    /// <summary>
    /// 手机上的帧率管家：先按屏幕刷新率跑，跟不上就降一档。
    ///
    /// 为什么需要：原来只写了「目标帧率 = 屏幕刷新率」，在 120Hz 手机上等于要求每帧
    /// 8.3ms。这个游戏在中端机上跑不满，帧时间忽长忽短，看起来就是「一卡一卡」。
    /// 与其硬撑 120，不如降到 90 / 60 / 45 里能稳住的那一档 ——
    /// 稳定 60 比抖动 90 舒服得多。
    ///
    /// 只降不升：来回升降会让节奏一直在变，比低一档更难受。
    /// 用 unscaledDeltaTime 采样，暂停 / 缩放冻结（timeScale = 0）那段时间不计入。
    /// </summary>
    public class FramePacer : MonoBehaviour
    {
        /// <summary>
        /// 帧率档位：**必须是屏幕刷新率的整数分频**（hz、hz/2、hz/3…），而且按屏幕现算，
        /// 不能写死 { 120, 90, 60, 45 }。
        ///
        /// 踩过的坑：手机 90Hz，降档降到 60 —— 90÷60=1.5，不是整数。
        /// 安卓的合成器仍按 90Hz 出画面（vSyncCount=0 也拦不住 SurfaceFlinger），
        /// 60 帧对齐下来就变成 45，而且帧间隔一长一短，看起来就是「库库掉帧」。
        /// 所以档位只能取 90 / 45 / 30，宁可直接锁 45，也不要 60。
        /// </summary>
        int[] _steps = { 60 };

        /// <summary>3D 降采样器（可选）。降档时一起把 3D 画粗一点。</summary>
        public RenderScale Render;

        int _target;
        int _index;
        float _elapsed;
        int _frames;
        int _rounds;
        int _badRounds;
        int _goodRounds;

        /// <summary>启动后先空跑几秒：加载、编译着色器那些卡顿不算「性能不够」。</summary>
        float _warmup = 5f;

        /// <summary>按屏幕刷新率生成分频档位，从高到低。</summary>
        public void Setup(int hz)
        {
            _steps = BuildSteps(hz);
            _index = 0;
            _target = _steps[0];
            Application.targetFrameRate = _target;
            ApplyRenderLevel();
            StringBuilder sb = new StringBuilder(32);
            for (int i = 0; i < _steps.Length; i++)
            {
                if (i > 0) sb.Append(" / ");
                sb.Append(_steps[i]);
            }
            Debug.Log("[pacer] 屏幕 " + hz + "Hz，档位 " + sb + "，起步 " + _target + "fps");
        }

        void ApplyRenderLevel()
        {
            if (Render != null)
                Render.ApplyLevel(_index, _steps.Length);
        }

        /// <summary>只取能整除的档：hz、hz/2、hz/3、hz/4，低于 30 就不要了。</summary>
        static int[] BuildSteps(int hz)
        {
            if (hz <= 0)
                hz = 60;
            var list = new System.Collections.Generic.List<int>(4);
            for (int div = 1; div <= 4; div++)
            {
                if (hz % div != 0)
                    continue;           // 不整除的一律不要，否则系统会再对齐一次
                int v = hz / div;
                if (v < 30)
                    break;
                list.Add(v);
            }
            if (list.Count == 0)
                list.Add(Mathf.Max(30, hz));
            return list.ToArray();
        }

        void Update()
        {
            // 暂停 / 冻住的时候不采样，否则会被算成「性能不够」
            if (Time.timeScale <= 0.01f)
            {
                _elapsed = 0f;
                _frames = 0;
                return;
            }

            // 开着性能角标时锁在最高档：角标本来就是拿来量「这台机器能跑多少」的，
            // 自动降档会把它按在低档上，看到的数字全是节流后的假象（90Hz 屏上
            // 目标 60 实际出 45fps，那是 2 个刷新周期凑出来的，不是 GPU 只跑得到 45）。
            if (PerfOverlay.Enabled)
            {
                if (_index != 0)
                {
                    _index = 0;
                    _target = _steps[0];
                    Application.targetFrameRate = _target;
                    ApplyRenderLevel();
                }
                _frames = 0;
                _elapsed = 0f;
                return;
            }

            if (_warmup > 0f)
            {
                _warmup -= Time.unscaledDeltaTime;
                return;
            }

            _elapsed += Time.unscaledDeltaTime;
            _frames++;
            if (_elapsed < 2.0f)
                return;

            float fps = _frames / _elapsed;
            bool enough = _frames >= 32;    // 2 秒至少 32 帧才算有效采样
            _frames = 0;
            _elapsed = 0f;

            // 后台 / 窗口最小化时 Unity 会大幅降频，这时候采到的「0 fps」不是性能问题
            if (!enough)
            {
                _badRounds = 0;
                return;
            }

            // 不再「跑满 20 轮就停手」：那样一旦在开局（着色器还在编译）被误降，
            // 后面就永远锁在低档 —— 实测过 90Hz 的机器被锁死在 30 帧。
            _rounds++;

            // 留 15% 余量：贴着目标帧率来回抖的机器，其实已经撑不住了。
            // 要连续两轮不达标才降 —— 单轮通常是切场景、读盘这种一次性卡顿。
            if (fps < _target * 0.85f)
            {
                _badRounds++;
                _goodRounds = 0;
            }
            else
            {
                _badRounds = 0;
                // 跑到目标的 95% 以上才算「有余量」，可以往上试（留点 vsync 抖动余地）
                if (fps >= _target * 0.95f)
                    _goodRounds++;
                else
                    _goodRounds = 0;
            }

            // 掉得离谱（连目标六成都不到）就别等第二轮：这不是一次性卡顿，
            // 再撑两秒只是让人多卡一会儿。
            bool severe = fps < _target * 0.60f;

            if ((_badRounds >= 2 || severe) && _index + 1 < _steps.Length)
            {
                _badRounds = 0;
                _goodRounds = 0;
                _index++;
                _target = _steps[_index];
                Application.targetFrameRate = _target;
                ApplyRenderLevel();
                Debug.Log("[pacer] 实测 " + fps.ToString("0") + "fps，降档到 " + _target);
                return;
            }

            // 升档：连续三轮都贴着目标跑满，说明还有余量。只降不升的话，
            // 开局那次误降会一直跟着玩家，直到重开游戏。
            if (_goodRounds >= 3 && _index > 0)
            {
                _goodRounds = 0;
                _index--;
                _target = _steps[_index];
                Application.targetFrameRate = _target;
                ApplyRenderLevel();
                Debug.Log("[pacer] 跑得动，升档到 " + _target);
            }
        }
    }
}
