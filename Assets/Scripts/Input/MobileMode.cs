using UnityEngine;

namespace MinecraftTetris
{
    /// <summary>
    /// 「现在是不是移动端」的唯一判定口。
    ///
    /// 为什么要判好几路：同一份 WebGL 包，电脑浏览器和手机浏览器跑的是同一个二进制，
    /// <c>Application.isMobilePlatform</c> 在手机浏览器上仍然是 false。只认它的话，
    /// 手机上打开网页版会拿到一套键盘操作 —— 一块砖都动不了，还看不出是哪儿错了。
    ///
    /// 所以按可信度从高到低试：
    /// 1. 网址带 mobile=0：明确要桌面版式，直接否掉，别的都不用看；
    /// 2. 真机（Android / iOS）：isMobilePlatform 直接为真；
    /// 3. 命令行 -mobile：桌面版也能拉出触屏界面，方便在电脑上先用鼠标拖一拖；
    /// 4. 网址带 mobile=1 **且这台设备真有触屏**：同一个网址手机电脑都会打开，
    ///    只认参数的话，电脑上用手机那条链接会跑出一套点不动的触屏界面；
    /// 5. 设备类型是 Handheld：兜底，部分手机浏览器认这个。
    ///
    /// 判定只做一次（Detect），结果缓存下来。中途不再变 —— 面板尺寸、控制条高度、
    /// 相机取景都按它算，跑到一半翻脸会让界面跳一下。
    /// </summary>
    public static class MobileMode
    {
        static bool _decided;
        static bool _enabled;

        /// <summary>是不是移动端（含网页版手机浏览器、以及 -mobile 强制开启）。</summary>
        public static bool Enabled
        {
            get
            {
                if (!_decided)
                    Detect();
                return _enabled;
            }
        }

        /// <summary>玩家选的屏幕方向。Auto = 跟着设备实际方向走。</summary>
        public enum ScreenMode { Auto = 0, Landscape = 1, Portrait = 2 }

        const string ScreenKey = "ui.screen";
        static int _screen = -1;

        /// <summary>启动时的窗口尺寸。电脑上切「屏幕方向」时拿它对调宽高，Auto 时还原。</summary>
        static int _nativeW, _nativeH;

        /// <summary>在窗口尺寸定下来之后调用一次（Bootstrap 解析完 -window 再调）。</summary>
        public static void CaptureNativeWindow()
        {
            _nativeW = Screen.width;
            _nativeH = Screen.height;
        }

        /// <summary>
        /// 当前屏幕方向设置。网页版由模板里的 JS 转给浏览器：
        /// 横屏 / 竖屏 会先进全屏、再调 <c>screen.orientation.lock()</c>，让系统真的转屏，
        /// 转完之后窗口尺寸变化、模板把新尺寸写回画布，Unity 就按新方向排版。
        /// 自动 = 解锁，跟着设备走。
        ///
        /// 注意 iOS Safari 和微信内置浏览器没有这个 API，那边选了横屏也不会转 ——
        /// 只能用 <see cref="WantsLandscapeButPortrait"/> 判断出来、提示玩家自己横握。
        /// </summary>
        public static ScreenMode Orientation
        {
            get
            {
                if (_screen < 0)
                    _screen = Mathf.Clamp(PlayerPrefs.GetInt(ScreenKey, 0), 0, 2);
                return (ScreenMode)_screen;
            }
        }

        public static void SetOrientation(ScreenMode mode)
        {
            _screen = (int)mode;
            PlayerPrefs.SetInt(ScreenKey, _screen);
            PlayerPrefs.Save();
            ApplyOrientation();
        }

        /// <summary>
        /// 把选择真正推给设备。网页端走模板里的 JS；安卓走 Unity 自己的
        /// <see cref="Screen.orientation"/>（它落到 Activity 的 requestedOrientation，
        /// 系统会真的转屏）。
        ///
        /// 之前只写了 WebGL 那一支，安卓上是空实现 —— 设置里点「屏幕：横屏」
        /// 只有文字在变，屏幕纹丝不动（真机上就是这个现象）。
        /// </summary>
        public static void ApplyOrientation()
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            MT_SetOrientation(Orientation == ScreenMode.Landscape ? "landscape"
                : Orientation == ScreenMode.Portrait ? "portrait"
                : "auto");
#elif UNITY_STANDALONE || UNITY_EDITOR
            // 电脑上没有「转屏」这回事，不处理的话设置里点「屏幕：横屏」只有文字在变、
            // 画面纹丝不动（用 -mobile 调手机版式时就是这样）。
            // 这里把窗口宽高对调，模拟同一台设备横过来 / 竖过去；尺寸沿用启动时的短边和长边，
            // 所以不会越点越大。
            int shortSide = Mathf.Min(_nativeW, _nativeH);
            int longSide = Mathf.Max(_nativeW, _nativeH);
            if (shortSide <= 0 || longSide <= 0)
            {
                shortSide = Mathf.Min(Screen.width, Screen.height);
                longSide = Mathf.Max(Screen.width, Screen.height);
            }

            switch (Orientation)
            {
                case ScreenMode.Landscape:
                    if (Screen.width < Screen.height)
                        Screen.SetResolution(longSide, shortSide, false);
                    break;
                case ScreenMode.Portrait:
                    if (Screen.width > Screen.height)
                        Screen.SetResolution(shortSide, longSide, false);
                    break;
                default:
                    // 自动：回到启动时的样子
                    if (_nativeW > 0 && _nativeH > 0
                        && (Screen.width != _nativeW || Screen.height != _nativeH))
                        Screen.SetResolution(_nativeW, _nativeH, false);
                    break;
            }
#elif UNITY_ANDROID && !UNITY_EDITOR
            // 必须用「锁定方向」的值（Portrait / LandscapeLeft），不能只靠
            // autorotateToXXX + AutoRotation。
            //
            // 原因：AutoRotation 落到安卓是 fullUser，它会**尊重系统的自动旋转开关**。
            // 玩家把通知栏里的「自动旋转」关掉时（很常见），fullUser 就不转了 ——
            // 表现出来就是「选了横屏，屏幕纹丝不动」。
            // 而 Portrait / LandscapeLeft 对应 SCREEN_ORIENTATION_PORTRAIT / LANDSCAPE，
            // 是强制值，不看系统开关，选了就一定转。
            // 「自动」仍然交回系统，那时才该尊重玩家的旋转开关。
            switch (Orientation)
            {
                case ScreenMode.Landscape:
                    Screen.orientation = ScreenOrientation.LandscapeLeft;
                    break;
                case ScreenMode.Portrait:
                    Screen.orientation = ScreenOrientation.Portrait;
                    break;
                default:
                    Screen.autorotateToLandscapeLeft = true;
                    Screen.autorotateToLandscapeRight = true;
                    Screen.autorotateToPortrait = true;
                    Screen.autorotateToPortraitUpsideDown = false;
                    Screen.orientation = ScreenOrientation.AutoRotation;
                    break;
            }
#endif
        }

#if UNITY_WEBGL && !UNITY_EDITOR
        [System.Runtime.InteropServices.DllImport("__Internal")]
        static extern void MT_SetOrientation(string mode);
#endif

        /// <summary>
        /// 选了「横屏」但屏幕还是竖的。这说明这台设备的浏览器不让网页锁方向
        /// （iOS Safari、微信 / QQ 内置 WebView 都锁不了），只能提示玩家自己横握。
        /// </summary>
        public static bool WantsLandscapeButPortrait
        {
            get
            {
                // 真触屏才提示：电脑上用 -mobile 调布局时，屏幕竖着是玩家自己的选择，
                // 弹一句「请把手机横过来」只会莫名其妙。
                return Enabled && Input.touchSupported
                    && Orientation == ScreenMode.Landscape && Screen.width < Screen.height;
            }
        }

        /// <summary>竖屏。移动端默认竖屏：场地 10×20 本来就是竖长的。</summary>
        public static bool Portrait
        {
            get { return Screen.height >= Screen.width; }
        }

        /// <summary>
        /// 在电脑上被 -mobile 强行拉进移动模式的。此时没有真触屏，
        /// 操作层会把鼠标当成一根手指，方便用鼠标点虚拟键调布局。
        /// </summary>
        public static bool Forced
        {
            get { return Enabled && !Application.isMobilePlatform; }
        }

        public static void Detect()
        {
            _decided = true;

            // mobile=0 是明确的「我就要桌面版」，优先级最高：手机上想用键盘版式、
            // 或者横屏平板想当电脑玩，都靠它。
            if (UrlSays("mobile=0"))
            {
                _enabled = false;
                return;
            }

            _enabled = Application.isMobilePlatform
                       || SystemInfo.deviceType == DeviceType.Handheld
                       || HasArg("-mobile")
                       || UrlSaysMobile();

            if (_enabled)
                Debug.Log("[mobile] 移动端模式：屏幕 " + Screen.width + "x" + Screen.height
                    + "，dpi " + Screen.dpi.ToString("0") + "，触屏 " + Input.touchSupported);
        }

        static bool HasArg(string name)
        {
            string[] argv = System.Environment.GetCommandLineArgs();
            for (int i = 0; i < argv.Length; i++)
            {
                if (argv[i] == name)
                    return true;
            }
            return false;
        }

        static bool UrlSays(string key)
        {
            string url = Application.absoluteURL;
            return !string.IsNullOrEmpty(url) && url.Contains(key);
        }

        static bool UrlSaysMobile()
        {
            // 桌面浏览器想看手机版式：mobileforce=1 直接放行。
            // 正常的 mobile=1 还要验触屏（见下），电脑上验不过就会落回键盘版式，
            // 验收手机界面时总不能真拿手机逐条截图。
            if (UrlSays("mobileforce=1"))
                return true;

            if (!UrlSays("mobile=1"))
                return false;

            // 光有参数不算数。同一个网址在手机和电脑上是一模一样的，从手机那边
            // 复制过来的链接贴到电脑浏览器里打开，参数照样在 —— 只认参数的话
            // 电脑上会跑出一套触屏界面（左侧拖动区 + 8 个虚拟键），占满屏还点不动。
            // 所以再看一眼这台设备到底有没有触屏；没有就还是桌面版式。
            if (Input.touchSupported || SystemInfo.deviceType == DeviceType.Handheld)
                return true;

            // 少数手机内嵌浏览器（某些 App 的 WebView）不报触屏，兜底再看视口：
            // 竖着的窄屏基本就是手机，别让它落到键盘版式里（那种情况一块砖都动不了）
            return Screen.height > Screen.width && Screen.width < 1200;
        }
    }
}
