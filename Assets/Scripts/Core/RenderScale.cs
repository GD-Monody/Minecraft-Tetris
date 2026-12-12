using UnityEngine;

namespace MinecraftTetris
{
    /// <summary>
    /// 3D 渲染降采样：主相机先画到一张按比例缩小的小缓冲，再整张拉回屏幕。
    ///
    /// 为什么需要：手机上实测 2832×1316（372 万像素）的屏，逻辑 0.2ms、视图 0.2ms、
    /// 界面 0.4ms，而「其余」53.6ms —— 全部时间都花在把像素涂上去。
    /// 这种时候改代码、砍对象都没用，唯一的办法是少涂点像素。
    ///
    /// 为什么不用 Screen.SetResolution：那会把 Screen.width 也改掉，
    /// IMGUI 的布局全按 Screen 尺寸算，界面会整体放大、按钮挤在一起。
    /// 这里只有 3D 走小缓冲，IMGUI 是在相机之后画的，仍拿原生分辨率，字不会糊。
    ///
    /// **缓冲必须按相机的视口（Camera.rect）算，不能按整屏算**：
    /// 手机上主相机只占中间那块（上下被统计条和操作条切掉），如果缓冲按整屏建，
    /// 相机在缓冲里仍按 rect 画在中间一条，最后整张缓冲又被拉回屏幕 ——
    /// 于是那条画面被再压一次，场地就成了扁的（v0.1 手机竖屏实测：格子 31 宽 21 高）。
    /// 正确做法是：缓冲 = 视口尺寸 × Scale，渲染时把 rect 临时置满，
    /// 画完再拉回视口那一块，几何比例就一比一了。
    /// </summary>
    public class RenderScale : MonoBehaviour
    {
        public Camera Cam;

        /// <summary>3D 渲染分辨率比例。0.6 时像素量降到 36%。</summary>
        public float Scale = 0.6f;

        /// <summary>满档时的比例。分辨率越高给得越低（像素数超过 240 万时 0.5）。</summary>
        public float Base = 0.6f;

        /// <summary>按帧率档位调比例：掉一档就把 3D 再画粗一点，稳住 60 比模糊一点更值。</summary>
        public void ApplyLevel(int index, int count)
        {
            float t = count <= 1 ? 0f : Mathf.Clamp01((float)index / (count - 1));
            SetScale(Mathf.Lerp(Base, Base * 0.85f, t));
        }

        public void SetScale(float s)
        {
            if (Mathf.Abs(s - Scale) < 0.001f)
                return;
            Scale = s;
            Rebuild();
        }

        RenderTexture _rt;
        int _w, _h;
        Rect _rect;         // 上一帧的视口，变了要重建
        Rect _renderRect;   // 渲染中临时置满之前的视口
        bool _direct;       // 满分辨率：直接画到屏幕，不过缓冲

        void OnEnable()
        {
            Rebuild();
        }

        void Update()
        {
            // 相机是 Bootstrap 后面才建出来的，等它出现再接手
            if (Cam == null)
            {
                Cam = Camera.main;
                if (Cam == null)
                    return;
                Rebuild();
            }
            // 手机不会变，桌面拖窗口验证时会变；视口也会变（上下让出操作条时）
            if (Screen.width != _w || Screen.height != _h || Cam.rect != _rect)
                Rebuild();
        }

        void Rebuild()
        {
            if (Cam == null)
                return;

            _w = Screen.width;
            _h = Screen.height;
            _rect = Cam.rect;

            // 比例到 1 就不降采样了：直接按相机视口画到屏幕，省掉一次全屏 Blit。
            // 这时候那条「缓冲按视口建」的补丁也就不需要了 —— 直接渲染本来就走 rect。
            if (Scale >= 0.99f)
            {
                if (_rt != null)
                {
                    Cam.targetTexture = null;
                    _rt.Release();
                    Destroy(_rt);
                    _rt = null;
                }
                _direct = true;
                return;
            }
            _direct = false;

            // 只给视口那块分配像素：rect 之外的区域反正是 IMGUI 在盖
            float vw = Mathf.Max(1f, _w * _rect.width);
            float vh = Mathf.Max(1f, _h * _rect.height);

            int w = Mathf.Max(160, Mathf.RoundToInt(vw * Scale));
            int h = Mathf.Max(90, Mathf.RoundToInt(vh * Scale));

            if (_rt != null)
            {
                Cam.targetTexture = null;
                _rt.Release();
                Destroy(_rt);
            }

            _rt = new RenderTexture(w, h, 16, RenderTextureFormat.Default);
            _rt.filterMode = FilterMode.Bilinear;   // 放大时做双线性，边缘不会太硬
            _rt.useMipMap = false;
            _rt.Create();
            Cam.targetTexture = _rt;
        }

        void OnPreRender()
        {
            if (_direct)
                return;
            if (_rt == null)
                Rebuild();
            if (Cam == null || _rt == null)
                return;

            // 缓冲已经是视口大小了，渲染时要把它当整块用：rect 临时置满，
            // 否则相机还会在缓冲里给操作条留一条黑边，等于又缩了一次。
            _renderRect = Cam.rect;
            Cam.rect = new Rect(0f, 0f, 1f, 1f);
            Cam.targetTexture = _rt;
        }

        void OnPostRender()
        {
            if (_direct || _rt == null || Cam == null)
                return;

            Cam.targetTexture = null;
            Cam.rect = _renderRect;

            // 拉回屏幕时只铺视口那一块（像素坐标，左下原点），别铺满整屏
            Rect r = _renderRect;
            Rect px = new Rect(r.x * Screen.width, r.y * Screen.height,
                               r.width * Screen.width, r.height * Screen.height);
            GL.Viewport(px);
            Graphics.Blit(_rt, null as RenderTexture);
            GL.Viewport(new Rect(0f, 0f, Screen.width, Screen.height));
        }

        void OnDisable()
        {
            if (Cam != null)
                Cam.targetTexture = null;
            if (_rt != null)
            {
                _rt.Release();
                Destroy(_rt);
                _rt = null;
            }
        }
    }
}
