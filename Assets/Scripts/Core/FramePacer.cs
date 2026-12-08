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
        /// <summary>可选的帧率档位，从高到低。</summary>
        static readonly int[] Steps = { 120, 90, 60, 45 };

        int _target;
        int _index;
        float _elapsed;
        int _frames;
        int _rounds;
        int _badRounds;

        /// <summary>启动后先空跑几秒：加载、编译着色器那些卡顿不算「性能不够」。</summary>
        float _warmup = 3f;

        /// <summary>按屏幕刷新率挑一个不超过它的档位起步。</summary>
        public void Setup(int hz)
        {
            _index = Steps.Length - 1;
            for (int i = 0; i < Steps.Length; i++)
            {
                if (Steps[i] <= hz)
                {
                    _index = i;
                    break;
                }
            }
            _target = Steps[_index];
            Application.targetFrameRate = _target;
            Debug.Log("[pacer] 屏幕 " + hz + "Hz，起步目标 " + _target + "fps");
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

            // 只看前 30 秒左右（12 轮 × 2.5s）：跑起来之后状态基本稳定，再调也没意义
            _rounds++;
            if (_rounds > 20)
            {
                enabled = false;
                return;
            }

            // 留 15% 余量：贴着目标帧率来回抖的机器，其实已经撑不住了。
            // 要连续两轮不达标才降 —— 单轮通常是切场景、读盘这种一次性卡顿。
            if (fps < _target * 0.85f)
                _badRounds++;
            else
                _badRounds = 0;

            // 掉得离谱（连目标六成都不到）就别等第二轮：这不是一次性卡顿，
            // 再撑两秒只是让人多卡一会儿。
            bool severe = fps < _target * 0.60f;

            if ((_badRounds >= 2 || severe) && _index + 1 < Steps.Length)
            {
                _badRounds = 0;
                _index++;
                _target = Steps[_index];
                Application.targetFrameRate = _target;
                Debug.Log("[pacer] 实测 " + fps.ToString("0") + "fps，降档到 " + _target);
            }
        }
    }
}
