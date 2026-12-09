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
    /// </summary>
    public class RenderScale : MonoBehaviour
    {
        public Camera Cam;

        /// <summary>3D 渲染分辨率比例。0.6 时像素量降到 36%。</summary>
        public float Scale = 0.6f;

        RenderTexture _rt;
        int _w, _h;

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
            // 手机不会变，桌面拖窗口验证时会变，重建一下免得画面被拉变形
            if (Screen.width != _w || Screen.height != _h)
                Rebuild();
        }

        void Rebuild()
        {
            if (Cam == null)
                return;

            _w = Screen.width;
            _h = Screen.height;

            int w = Mathf.Max(320, Mathf.RoundToInt(_w * Scale));
            int h = Mathf.Max(180, Mathf.RoundToInt(_h * Scale));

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
            if (_rt == null)
                Rebuild();
            if (Cam != null && _rt != null)
                Cam.targetTexture = _rt;
        }

        void OnPostRender()
        {
            if (_rt == null || Cam == null)
                return;
            Cam.targetTexture = null;
            Graphics.Blit(_rt, null as RenderTexture);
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
