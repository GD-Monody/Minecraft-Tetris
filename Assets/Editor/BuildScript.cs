using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace MinecraftTetris.EditorTools
{
    /// <summary>批处理构建 Windows 版，产物在 Build/MinecraftTetris.exe。</summary>
    public static class BuildScript
    {
        [MenuItem("MinecraftTetris/构建 Windows 版")]
        public static void BuildWindows()
        {
            SetupPlayer();
            SetupTextures();
            AudioImportSettings.ReimportAll();
            // 桌面的 exe 图标：任务栏、桌面快捷方式、安装后的开始菜单都取它。
            // 之前只给安卓设过图标，Windows 版一直是 Unity 的默认图标。
            SetupIcons(BuildTargetGroup.Standalone, "Windows");

            // original 分支是独立的 Substrata 游戏：输出目录、exe 名都和 MC 版分开，
            // 两个游戏互不覆盖（MC 版在 main 分支，照旧输出到 Build/）。
            string outDir = "BuildSubstrata";
            if (!Directory.Exists(outDir))
                Directory.CreateDirectory(outDir);

            var options = new BuildPlayerOptions
            {
                scenes = new[] { "Assets/Scenes/Game.unity" },
                locationPathName = Path.Combine(outDir, "Substrata.exe"),
                target = BuildTarget.StandaloneWindows64,
                // -dev：编成开发版（带符号，运行时栈里有行号）。排查「Start 里空引用」这种
                // 只报方法名的问题时靠它，平时不带这个参数，包小一些。
                options = System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-dev") >= 0
                    ? BuildOptions.Development | BuildOptions.AllowDebugging
                    : BuildOptions.None,
            };

            BuildReport report = BuildPipeline.BuildPlayer(options);
            BuildSummary summary = report.summary;

            Debug.Log("[MinecraftTetris] 构建结果: " + summary.result
                      + " 大小: " + summary.totalSize + " 字节"
                      + " 错误: " + summary.totalErrors);

            ExitIfBatch(summary.result == BuildResult.Succeeded ? 0 : 1);
        }

        /// <summary>
        /// 批处理构建 WebGL 版，产物在 BuildWebGL/。
        ///
        /// 压缩先关掉：本地用 http.server 起服务时它不会带 Content-Encoding 头，
        /// 压缩过的包会被浏览器当成坏文件（Unity 会报 Unable to parse build/*.gz）。
        /// 真上线时再改成 Gzip 或 Brotli，让服务器带上对应的响应头。
        /// </summary>
        [MenuItem("MinecraftTetris/构建 WebGL 版")]
        public static void BuildWebGL()
        {
            SetupPlayer();
            SetupTextures();
            AudioImportSettings.ReimportAll();

            string outDir = "BuildSubstrataWeb";
            if (!Directory.Exists(outDir))
                Directory.CreateDirectory(outDir);

            // 压缩用 Gzip，并且打开「解压兜底」：
            // · 不压缩时 .data 有 56MB，itch / 任何静态托管都要整包传；
            // · Gzip 靠 .gz 后缀 + 响应头 Content-Encoding 生效，而静态托管（itch 可以，
            //   但我们自己的预览服务不一定）不一定给这个头 —— 开了兜底以后，Unity 的 loader
            //   在收到没解压的字节时自己解，两种服务器都能跑。
            PlayerSettings.WebGL.compressionFormat = WebGLCompressionFormat.Gzip;
            PlayerSettings.WebGL.decompressionFallback = true;
            PlayerSettings.WebGL.memorySize = 512;
            // 自带模板带一条 Unity 页脚，手机上白占高度；这个模板是满屏画布 + 触控禁缩放
            PlayerSettings.WebGL.template = "PROJECT:MinecraftMobile";
            SetupAudioForWebGL();
            // 手机浏览器切到后台再回来，Unity 的 WebGL 会自动暂停，这里不用额外处理
            PlayerSettings.runInBackground = true;

            var options = new BuildPlayerOptions
            {
                scenes = new[] { "Assets/Scenes/Game.unity" },
                locationPathName = outDir,
                target = BuildTarget.WebGL,
                options = BuildOptions.None,
            };

            BuildReport report = BuildPipeline.BuildPlayer(options);
            BuildSummary summary = report.summary;

            Debug.Log("[MinecraftTetris] WebGL 构建结果: " + summary.result
                      + " 大小: " + summary.totalSize + " 字节"
                      + " 错误: " + summary.totalErrors);

            ExitIfBatch(summary.result == BuildResult.Succeeded ? 0 : 1);
        }

        /// <summary>
        /// 批处理构建 Android APK，产物在 BuildAndroid/MinecraftTetris.apk。
        ///
        /// 脚本后端用 IL2CPP、只出 ARM64：32 位包在现代手机上跑的是兼容层，真机上帧数
        /// 掉得厉害（2026-11-25 反馈）。IL2CPP 要 NDK，用 -androidNdkPath 指进来。
        /// SDK / JDK / NDK 都用本机现成的那套（D:\DeepSeek-Harness\tools\android），
        /// 构建时通过命令行 -androidSdkPath / -androidJdkPath / -androidNdkPath 指过来。
        /// </summary>
        [MenuItem("MinecraftTetris/构建 Android 版")]
        public static void BuildAndroid()
        {
            SetupPlayer();
            SetupTextures();
            AudioImportSettings.ReimportAll();
            SetupIcons(BuildTargetGroup.Android, "Android");
            ApplyAndroidToolPaths();

            // 先切平台：贴图会被重新按 Android 的压缩格式导一遍，不切的话
            // 构建器会用桌面那套设置，偶尔会卡在导入阶段
            if (!EditorUserBuildSettings.SwitchActiveBuildTarget(BuildTargetGroup.Android, BuildTarget.Android))
            {
                Debug.LogError("[MinecraftTetris] 切不到 Android 平台：缺 Android Build Support 模块？");
                ExitIfBatch(1);
                return;
            }

            // 包名必须和 MC 版（com.monody.minecrafttetris）区分开：
            // 同名会被系统当成同一个应用的升级，装 Substrata 就会把 MC 版顶掉。
            // 换成独立包名之后两个游戏能并存在同一台手机上，存档也各存各的
            // （Android 按包名分数据目录）。
            PlayerSettings.SetApplicationIdentifier(BuildTargetGroup.Android, "com.monody.substrata");
            PlayerSettings.Android.minSdkVersion = AndroidSdkVersions.AndroidApiLevel22;
            PlayerSettings.Android.targetSdkVersion = AndroidSdkVersions.AndroidApiLevelAuto;

            // 只出 ARM64：Mono 后端根本出不了 64 位包，32 位（ARMv7）在现代手机上跑的是
            // 兼容层，实测帧数明显低一截。IL2CPP + ARM64 是原生跑，也是 Google Play 的硬性要求。
            // 代价是编译从 1 分钟变成十几分钟、包体也大一点。
            PlayerSettings.SetScriptingBackend(BuildTargetGroup.Android, ScriptingImplementation.IL2CPP);
            PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
            // 存档格式是自己写的、没有反射取类型的地方，Low 够用；再往上裁容易把用到的东西裁掉
            PlayerSettings.SetManagedStrippingLevel(BuildTargetGroup.Android, ManagedStrippingLevel.Low);

            // 没配自己的 keystore 就用 Unity 的 debug key，装得上、但上不了架
            PlayerSettings.Android.useCustomKeystore = false;
            EditorUserBuildSettings.buildAppBundle = false;

            // 关掉 Swappy（Unity 的安卓帧率平滑层）。真机探针读数：脚本 1.2ms、
            // GPU 2ms，但「脚本收尾→帧结束」等了 31~65ms —— Swappy 为了「平滑」
            // 会按自己的节奏攒帧/推迟呈现，把 90Hz 屏压到 30 甚至 15fps，
            // 而且 targetFrameRate 的降档判定被它的等待时间骗着越降越低。
            // 这游戏逻辑极轻，直接按屏幕刷新率出帧（vSyncCount=1）最顺。
            PlayerSettings.Android.optimizedFramePacing = false;

            // 三端布局都做了，横竖都放开；倒着拿手机那种不放开
            PlayerSettings.defaultInterfaceOrientation = UIOrientation.AutoRotation;
            PlayerSettings.allowedAutorotateToPortrait = true;
            PlayerSettings.allowedAutorotateToLandscapeLeft = true;
            PlayerSettings.allowedAutorotateToLandscapeRight = true;
            PlayerSettings.allowedAutorotateToPortraitUpsideDown = false;

            string outDir = "BuildSubstrataAndroid";
            if (!Directory.Exists(outDir))
                Directory.CreateDirectory(outDir);

            var options = new BuildPlayerOptions
            {
                scenes = new[] { "Assets/Scenes/Game.unity" },
                locationPathName = Path.Combine(outDir, "Substrata.apk"),
                target = BuildTarget.Android,
                options = BuildOptions.None,
            };

            BuildReport report = BuildPipeline.BuildPlayer(options);
            BuildSummary summary = report.summary;

            Debug.Log("[MinecraftTetris] Android 构建结果: " + summary.result
                      + " 大小: " + summary.totalSize + " 字节"
                      + " 错误: " + summary.totalErrors);

            ExitIfBatch(summary.result == BuildResult.Succeeded ? 0 : 1);
        }

        /// <summary>
        /// 把命令行传进来的 SDK / JDK 路径写进 EditorPrefs（Preferences → External Tools 里那三个框）。
        ///
        /// 直接命令行给 -androidSdkPath / -androidJdkPath 参数是不够的：批处理里 Unity 也照样
        /// 只认 EditorPrefs 里存的值，第一次跑直接报 "JDK not found"。
        /// 路径不写死在这里：每台机器的 SDK 放在哪儿都不一样，仓库里只留参数名。
        /// </summary>
        /// <summary>
        /// 只有批处理（-batchmode）才退出编辑器。
        /// 在编辑器里点菜单构建时退出整个 Unity 太吓人 —— 而且构建结果还没看清就没了。
        /// </summary>
        static void ExitIfBatch(int code)
        {
            if (Application.isBatchMode)
                EditorApplication.Exit(code);
        }

        /// <summary>
        /// 本机现成的那套安卓工具链。命令行没传 -android*Path 时退到这里。
        ///
        /// 以前只认命令行参数：手动点菜单构建时没有参数，就去用 EditorPrefs 里存的旧路径。
        /// D:\DeepSeek-Harness\tools\android 被删掉之后，那里永远指着一个不存在的目录，
        /// 表现就是 JDK not found。现在命令行 > 环境变量 MT_ANDROID_TOOLS > 这个默认值，逐级兜底。
        /// </summary>
        const string AndroidToolsFallback = "D:/DeepSeek-Harness/tools/android";

        static void ApplyAndroidToolPaths()
        {
            string[] argv = System.Environment.GetCommandLineArgs();

            string tools = System.Environment.GetEnvironmentVariable("MT_ANDROID_TOOLS");
            if (string.IsNullOrEmpty(tools))
                tools = AndroidToolsFallback;

            ApplyToolPath(argv, "-androidSdkPath", "sdkRootPath", tools + "/sdk");
            ApplyToolPath(argv, "-androidJdkPath", "jdkRootPath", tools + "/jdk11");
            ApplyToolPath(argv, "-androidNdkPath", "ndkRootPath", tools + "/sdk/ndk/23.1.7779620");
        }

        static void ApplyToolPath(string[] argv, string arg, string prop, string fallback)
        {
            int at = System.Array.IndexOf(argv, arg);
            string raw = (at >= 0 && at + 1 < argv.Length) ? argv[at + 1] : fallback;
            if (string.IsNullOrEmpty(raw))
                return;
            if (!System.IO.Directory.Exists(raw.Replace('\\', '/')))
            {
                // 兜底目录不在就别写：宁可让 Unity 用界面里配的，也别指到一个空目录
                if (at < 0)
                    return;
            }

            string path = raw.Replace('\\', '/');

            // 老键名也写一份：Unity 2022.3 里真正决定子进程 JAVA_HOME / adb 路径的
            // 是这几条 EditorPrefs，光设置 AndroidExternalToolsSettings 的属性不够 ——
            // 属性只影响界面显示，构建时子进程还是按 EditorPrefs 走（实测 JAVA_HOME 仍是旧值）。
            if (prop == "sdkRootPath")
            {
                EditorPrefs.SetString("AndroidSdkRoot", path);
                EditorPrefs.SetString("AndroidSDKRoot", path);
            }
            else if (prop == "jdkRootPath")
            {
                EditorPrefs.SetString("JdkPath", path);
                EditorPrefs.SetString("JDKPath", path);
            }
            else if (prop == "ndkRootPath")
            {
                EditorPrefs.SetString("AndroidNdkRoot", path);
                EditorPrefs.SetString("AndroidNDKRoot", path);
            }

            System.Type t = null;
            foreach (var asm in System.AppDomain.CurrentDomain.GetAssemblies())
            {
                t = asm.GetType("UnityEditor.Android.AndroidExternalToolsSettings");
                if (t != null)
                    break;
            }
            if (t == null)
            {
                Debug.LogWarning("[MinecraftTetris] 没装上 Android 模块，SDK/JDK 路径写不进去");
                return;
            }

            var p = t.GetProperty(prop,
                System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static);
            if (p == null || !p.CanWrite)
            {
                Debug.LogWarning("[MinecraftTetris] " + prop + " 拿不到，路径没写进去");
                return;
            }

            // 这个 setter 顺带会去扫一遍插着的安卓设备，扫不到就抛（批处理里没设备很正常）。
            // 路径本身在抛之前已经写进去了，所以这里吃掉异常、继续构建。
            try
            {
                p.SetValue(null, path);
            }
            catch (System.Exception e)
            {
                Debug.LogWarning("[MinecraftTetris] 设置 " + prop + " 时抛了异常（路径已写入）: " + e.Message);
            }

            Debug.Log("[MinecraftTetris] " + prop + " = " + path);        }

        /// <summary>
        /// 把 Assets/Art/AppIcon 里那几张 PNG 按 Unity 要的尺寸塞进图标槽。
        ///
        /// **必须是精确尺寸**：Unity 对尺寸不匹配的图标会直接跳过（Windows 版实测：
        /// 用 512 去填 256 的槽，最后 exe 的图标一个都没换，大小跟播放器模板一模一样）。
        /// 所以这里先找同名精确的，找不到才退而求其次拿更大的缩。
        /// </summary>
        static void SetupIcons(BuildTargetGroup group, string label)
        {
            int[] sizes = PlayerSettings.GetIconSizesForTargetGroup(group);
            var icons = new Texture2D[sizes.Length];
            int[] have = { 16, 32, 48, 64, 72, 96, 128, 144, 192, 256, 512, 1024 };

            for (int i = 0; i < sizes.Length; i++)
            {
                int pick = have[have.Length - 1];
                foreach (int s in have)
                {
                    if (s >= sizes[i])
                    {
                        pick = s;
                        break;
                    }
                }

                string path = "Assets/Art/AppIcon/app_icon_" + pick + ".png";
                icons[i] = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
                if (icons[i] == null)
                    Debug.LogWarning("[MinecraftTetris] 图标缺失: " + path);
                else if (pick != sizes[i])
                    Debug.LogWarning("[MinecraftTetris] 图标尺寸不匹配: 槽位 " + sizes[i]
                                     + " 用了 " + pick + "（Unity 可能会跳过这一槽）");
            }

            PlayerSettings.SetIconsForTargetGroup(group, icons);
            Debug.Log("[MinecraftTetris] " + label + " 图标尺寸: " + string.Join(",", sizes));
        }

        /// <summary>
        /// 音乐在 WebGL 上不能用 Streaming（浏览器没法对 ogg 随机读取），要改成「压缩进内存」。
        ///
        /// 光在 AssetPostprocessor 里写平台覆盖是不够的：后处理只在资源**被导入**时跑，
        /// 改完后处理代码并不会让已经导入过的 ogg 重新导入，包里的 loadType 还是旧的。
        /// 所以这里显式查一遍覆盖设置，不对才 SaveAndReimport（十几首歌重导一次要等一会儿，
        /// 每次构建都白刷一遍没必要）。
        /// </summary>
        static void SetupAudioForWebGL()
        {
            string dir = "Assets/Resources/Music";
            if (!Directory.Exists(dir))
                return;

            int changed = 0;
            foreach (string file in Directory.GetFiles(dir, "*.ogg"))
            {
                string path = file.Replace('\\', '/');
                var importer = AssetImporter.GetAtPath(path) as AudioImporter;
                if (importer == null)
                    continue;

                // 直接改默认设置（平台覆盖实测写不进 .meta），质量或载入方式不对就重导
                var cur = importer.defaultSampleSettings;
                if (cur.loadType == AudioClipLoadType.CompressedInMemory
                    && Mathf.Abs(cur.quality - AudioImportSettings.WebGLMusicQuality) < 0.01f
                    && cur.sampleRateSetting == AudioSampleRateSetting.OverrideSampleRate
                    && cur.sampleRateOverride == 22050)
                    continue;

                var settings = cur;
                settings.loadType = AudioClipLoadType.CompressedInMemory;
                settings.compressionFormat = AudioCompressionFormat.Vorbis;
                settings.quality = AudioImportSettings.WebGLMusicQuality;
                settings.sampleRateSetting = AudioSampleRateSetting.OverrideSampleRate;
                settings.sampleRateOverride = 22050;
                settings.preloadAudioData = false;
                importer.defaultSampleSettings = settings;
                importer.SaveAndReimport();
                changed++;
            }

            if (changed > 0)
                Debug.Log("[MinecraftTetris] WebGL 音频平台覆盖已更新 " + changed + " 首");
        }

        /// <summary>窗口模式 + 可缩放 + 标准窗口按钮。</summary>
        static void SetupPlayer()
        {
            PlayerSettings.fullScreenMode = FullScreenMode.Windowed;
            PlayerSettings.resizableWindow = true;
            PlayerSettings.defaultScreenWidth = 1440;
            PlayerSettings.defaultScreenHeight = 900;
            PlayerSettings.runInBackground = true;
            // original 分支是去 IP 版：窗口标题、存档注册表键、包名都换成 Substrata。
            // 注册表键带产品名（PlayerPrefs 前缀），不改的话两个游戏会共用一份存档。
            PlayerSettings.companyName = "monody";
            PlayerSettings.productName = "Substrata";

            // 打开帧耗时统计：不开的话 FrameTimingManager 永远返回 0，
            // 手机上分不清「渲染扛不住」还是「被节流」，只能靠猜（踩过：角标里 GPU 一直 0.0）。
            PlayerSettings.enableFrameTimingStats = true;
        }

        /// <summary>像素风必须用 Point 过滤、不压缩、无 mipmap，否则小尺寸贴图会被拉糊。</summary>
        static void SetupTextures()
        {
            // 图集尺寸不是 2 的幂（144×126），Unity 默认会把它缩成 128×128，
            // 而 UV 是按 144×126 算的，一缩放就整体错位、边缘串到相邻格子。
            // 标题图同理（140×16），缩放会直接把点阵搞歪。
            string[] paths = { "Assets/Resources/atlas.png", "Assets/Resources/title.png" };
            foreach (string path in paths)
            {
                var importer = AssetImporter.GetAtPath(path) as TextureImporter;
                if (importer == null)
                {
                    Debug.LogWarning("[MinecraftTetris] 没找到 " + path);
                    continue;
                }

                importer.filterMode = FilterMode.Point;
                importer.textureCompression = TextureImporterCompression.Uncompressed;
                importer.mipmapEnabled = false;
                importer.alphaIsTransparency = true;
                importer.wrapMode = TextureWrapMode.Clamp;
                importer.npotScale = TextureImporterNPOTScale.None;
                importer.SaveAndReimport();
                Debug.Log("[MinecraftTetris] 纹理导入设置: Point / 不压缩 / 无 mipmap / 不缩放 " + path);
            }
        }
    }
}
