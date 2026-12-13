using UnityEngine;

namespace MinecraftTetris
{
    /// <summary>按屏幕整分频取目标，持续监测负载，升档失败时延长冷却。</summary>
    public class FramePacer : MonoBehaviour
    {
        int[] _steps;
        int _index, _frames, _badWindows, _goodWindows;
        float _elapsed, _warmup, _retryAfter;
        float _cooldown = 20f;
        float _lastPromotion = -100;
        public RenderScale Render;
        public void Setup(int hz)
        {
            _steps = BuildSteps(hz);
            _warmup = 2f;
            SetLevel(0);
        }

        static int[] BuildSteps(int hz)
        {
            if (hz < 30) hz = 60;
            var steps = new System.Collections.Generic.List<int>(4);
            // 120 Hz 先跑 60，144 Hz 先跑 72。90 Hz 保留原生档，避免直接降至 45。
            for (int div = 1; div <= hz / 30; div++)
                if (hz % div == 0 && hz / div <= 90)
                    steps.Add(hz / div);
            if (steps.Count == 0) steps.Add(60);
            return steps.ToArray();
        }

        void SetLevel(int index)
        {
            _index = index;
            _badWindows = _goodWindows = 0;
            Application.targetFrameRate = _steps[index];
            // 降帧率不再连带降 3D 分辨率：实测 GPU 3~4ms（预算 11ms），瓶颈不在填充率。
            // 每次改 Scale 都要销毁/重建 RenderTexture（GPU 同步点，整帧卡一下），
            // 升降档来回振荡时就是周期性的顿挫。分辨率保持 Base，切档只改目标帧率。
            Debug.Log("[pacer] 目标 " + _steps[index] + " fps");
        }

        void OnApplicationPause(bool paused)
        {
            _warmup = 2f;
            ResetSample();
        }

        void ResetSample()
        {
            _elapsed = 0;
            _frames = _badWindows = _goodWindows = 0;
        }

        void Update()
        {
            if (_steps == null || _steps.Length < 2) return;
            float dt = Time.unscaledDeltaTime;
            if (Time.timeScale <= .01f || dt > .75f)
            {
                ResetSample();
                return;
            }
            if (_warmup > 0)
            {
                _warmup -= dt;
                return;
            }
            _elapsed += dt;
            _frames++;
            if (_elapsed < 2f) return;

            float ratio = _frames / (_elapsed * _steps[_index]);
            _frames = 0;
            _elapsed = 0;
            _badWindows = ratio < .86f ? _badWindows + 1 : 0;
            _goodWindows = ratio >= .97f ? _goodWindows + 1 : 0;
            float now = Time.unscaledTime;
            if ((_badWindows >= 2 || ratio < .62f) && _index+1 < _steps.Length)
            {
                // 升档后 30s 内又掉下来 = 这一档撑不住，冷却翻倍（20→40→80→120s 封顶）。
                // 原来只判 10s：升档后要攒 8 个好窗口（16s）才判失败，冷却永远重置回 20s，
                // 于是每 ~36s 振荡一轮，玩家看到的就是一阵一阵地顿。
                _cooldown = now-_lastPromotion < 30f ? Mathf.Min(120f,_cooldown*2) : 20f;
                _retryAfter = now+_cooldown;
                SetLevel(_index+1);
            }
            else if (_index > 0 && _goodWindows >= 15 && now >= _retryAfter)
            {
                // 好窗口从 8 提到 15（30s 稳定才试升档）：宁可慢一点升，也别来回跳
                _lastPromotion = now;
                _retryAfter = now+20;
                SetLevel(_index-1);
            }
        }
    }
}
