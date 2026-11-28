using UnityEngine;

namespace MinecraftTetris
{
    /// <summary>
    /// 开屏动画：深色底上图标浮出、字标跟上，然后整体淡出进标题页。
    ///
    /// 为什么自己做：Unity 免费版的启动画面（黑底 + Unity logo）去不掉，
    /// 但可以在它之后立刻接这一段 —— 用户看到的顺序就变成
    /// 「Unity logo → 我们的开屏 → 标题页」，品牌感是从这里开始的。
    ///
    /// 用 IMGUI 画，和项目里其它界面同一套做法（不需要额外的 UI 系统）；
    /// 时间用 unscaledDeltaTime，暂停时也能正常走完。
    /// 2.2 秒自动结束，中途任意按键/点击可以跳过。
    /// </summary>
    public class SplashOverlay : MonoBehaviour
    {
        public System.Action OnDone;

        const float Total = 2.2f;
        const float FadeOut = 0.45f;

        Texture2D _icon;
        Texture2D _wordmark;
        Texture2D _white;
        float _t;
        bool _closed;

        void Awake()
        {
            _icon = Resources.Load<Texture2D>("splash_icon");
            _wordmark = Resources.Load<Texture2D>("title");
            _white = new Texture2D(1, 1, TextureFormat.RGBA32, false);
            _white.SetPixel(0, 0, Color.white);
            _white.Apply();
        }

        void OnDestroy()
        {
            if (_white != null)
                Destroy(_white);
        }

        void Update()
        {
            // 单帧增量限幅：启动时要加载音频/图集，会有几秒的长帧。
            // 不限的话一个长帧就能把 _t 直接推过 Total，动画一帧都没播就结束了
            // （第一次做的时候就是这样，截图里直接是标题页）。
            _t += Mathf.Min(Time.unscaledDeltaTime, 0.05f);

            // 0.6 秒之后允许跳过：太早按可能是无意的
            bool skip = _t > 0.6f && (Input.anyKeyDown || Input.GetMouseButtonDown(0));
            if (!_closed && (_t >= Total || skip))
                Close();
        }

        void Close()
        {
            _closed = true;
            if (OnDone != null)
                OnDone();
            Destroy(this);
        }

        void OnGUI()
        {
            if (_closed || Event.current == null || Event.current.type != EventType.Repaint)
                return;

            float w = Screen.width;
            float h = Screen.height;

            // 整体淡出
            float outK = Mathf.Clamp01((_t - (Total - FadeOut)) / FadeOut);
            float alpha = 1f - outK;

            // 底色：黑 → 深蓝，快速淡入
            float bg = Mathf.Clamp01(_t / 0.35f);
            DrawRect(new Rect(0, 0, w, h),
                new Color(0.043f, 0.055f, 0.082f, bg * alpha));

            float unit = Mathf.Min(w, h);

            // 图标：0.15s 起，从 0.72 倍放大到 1.0，同步淡入
            float ik = Mathf.Clamp01((_t - 0.15f) / 0.55f);
            if (ik > 0f && _icon != null)
            {
                float ease = 1f - Mathf.Pow(1f - ik, 3f);          // EaseOutCubic
                float size = unit * 0.30f * (0.72f + 0.28f * ease);
                float cy = h * 0.43f;
                var rect = new Rect((w - size) * 0.5f, cy - size * 0.5f, size, size);
                GUI.color = new Color(1f, 1f, 1f, ik * alpha);
                GUI.DrawTexture(rect, _icon, ScaleMode.ScaleToFit, true);
            }

            // 字标：0.55s 起淡入并上浮 18px
            float wk = Mathf.Clamp01((_t - 0.55f) / 0.55f);
            if (wk > 0f && _wordmark != null)
            {
                float ease = 1f - Mathf.Pow(1f - wk, 3f);
                float tw = unit * 0.56f;
                float th = tw * _wordmark.height / _wordmark.width;
                float ty = h * 0.63f + (1f - ease) * unit * 0.03f;

                // 字标是白色 alpha 图，直接乘白色即可
                GUI.color = new Color(0.95f, 0.97f, 1f, wk * alpha);
                GUI.DrawTexture(new Rect((w - tw) * 0.5f, ty, tw, th), _wordmark,
                    ScaleMode.ScaleToFit, true);
            }

            GUI.color = Color.white;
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
